using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>Where a composed shot is played: which of a cinematic's shots it is.</summary>
public readonly record struct ShotUse(RecordId Cinematic, int Shot);

/// <summary>
/// Each thing that's done to a composed shot's camera and its cast (docs/systems/editor.md#a-composed-shots-camera), as one step of the session's to undo. A static one of the same name says what it does to the shot's JSON, for a drag to
/// be seen before it's let go. What can't be done is a <see cref="ModEditException"/>, and changes nothing.
/// </summary>
/// <param name="own">
/// Where the shot is to have a record of its own, made in the same step as the edit, so that whatever else plays it is left alone; or null to change it wherever it's played.
/// </param>
public sealed partial class ShotEdits(ModSession session, RecordId shot, ShotUse? own = null)
{
    private readonly RecordForm _form = new(session, shot);
    private ShotUse? _own = own;

    /// <summary>The shot, which is the copy once one has been made.</summary>
    public RecordId Shot { get; private set; } = shot;

    /// <summary>Why nothing can be changed, in words, or null where it can.</summary>
    public string? WhyNot => _own is null ? _form.WhyNot : new RecordForm(session, _own.Value.Cinematic).WhyNot;

    /// <summary>The record as it is, the plugins' own: read it, don't change it.</summary>
    public JsonObject? Json => session.Plugins.GetJson(Shot);

    private string Name => RecordNames.Of(session.Catalog, Shot);

    /// <summary>A shot from its JSON, or null for one that can't be read.</summary>
    public static ShotRecord? Read(JsonObject? json)
    {
        try
        {
            return json.Deserialize<ShotRecord>(PluginJson.Options);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or FormatException)
        {
            return null;
        }
    }

    /// <summary>What the camera would be with something done to the record, or null where it couldn't be read.</summary>
    public ShotCamera? Try(Action<JsonObject> change)
    {
        // Only what a camera's edit touches, as the cast's keys may be many.
        if (Json?["camera"] is not { } camera)
            return null;
        var part = new JsonObject { ["camera"] = camera.DeepClone() };
        change(part);
        try
        {
            return part["camera"].Deserialize<ShotCamera>(PluginJson.Options);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or FormatException)
        {
            return null;
        }
    }

    // ---- Who else plays it -----------------------------------------------------------------------------------------------------

    /// <summary>Everywhere a shot is played.</summary>
    public static IReadOnlyList<ShotUse> UsesOf(PluginSet plugins, RecordId shot)
    {
        var (uses, text) = (new List<ShotUse>(), shot.ToString());
        foreach (var id in plugins.IdsOf(RecordTypes.Cinematic))
        {
            var shots = plugins.GetJson(id)?["shots"] as JsonArray ?? [];
            for (var i = 0; i < shots.Count; i++)
            {
                if (shots[i] is JsonObject its && its["shot"] is JsonValue named && named.TryGetValue(out string? its_) && its_ == text)
                    uses.Add(new ShotUse(id, i));
            }
        }
        return uses;
    }

    /// <summary>Where else a shot is played than in one place, in words: "shot 2 of The arrival"; or null for nowhere.</summary>
    public static string? Others(PluginCatalog catalog, RecordId shot, ShotUse here)
    {
        var others = UsesOf(catalog.Plugins, shot).Where(u => u != here).Select(u => u.Cinematic == here.Cinematic ? $"shot {u.Shot + 1} here" : $"shot {u.Shot + 1} of {RecordNames.Of(catalog, u.Cinematic)}").ToList();
        return others.Count switch { 0 => null, 1 => others[0], 2 => $"{others[0]} and {others[1]}", _ => $"{others[0]}, {others[1]} and {others.Count - 2} more" };
    }

    /// <summary>Gives the place it's played at a record of its own, a copy, with nothing else changed.</summary>
    public RecordId MakeOwn()
    {
        if (_own is null)
            throw new ModEditException("It's to be said where it's to have its own.");
        Edit($"Give {RecordNames.Of(session.Catalog, _own.Value.Cinematic)} a copy of {Name}", _ => { });
        return Shot;
    }

    // ---- Its keys ----------------------------------------------------------------------------------------------------------------

    /// <summary>Sets the camera on a tick (<see cref="ShotSight.PlanOf"/>).</summary>
    public void Set(ShotKeyPlan plan)
    {
        if (plan.IsChange)
            Edit($"{(plan.Was is null ? "Add a key to" : "Set")} the camera at {At(plan.Tick)} of {Name}", r => Set(r, plan));
    }

    public static void Set(JsonObject record, ShotKeyPlan plan)
    {
        var path = Path(record);
        var key = plan.Was is { } was ? Key(path, was) : plan.Steady ? new JsonObject { ["tick"] = plan.Tick, ["easing"] = nameof(ShotEasing.None) } : new JsonObject { ["tick"] = plan.Tick };
        path.Remove(key);
        key["tick"] = plan.Tick;
        if (plan.Position is { } at)
            key["position"] = Place(at);
        if (plan.Aim is { } spot)
        {
            key["aim"] = Place(spot);
            key.Remove("aimAt");
        }
        else if (plan.AimAt is { } who)
        {
            key["aimAt"] = who;
            key.Remove("aim");
        }
        if (plan.Fov is { } fov)
            key["fov"] = Number(fov);
        if (plan.Roll is { } roll)
            key["roll"] = Number(roll);
        PutIn(path, key);
    }

    /// <summary>Has a key at another tick.</summary>
    public void Move(int tick, int to)
    {
        if (tick != to)
            Edit($"Move a key of the camera to {At(to)} of {Name}", r => Move(r, tick, to));
    }

    public static void Move(JsonObject record, int tick, int to)
    {
        var path = Path(record);
        var key = Key(path, tick);
        path.Remove(key);
        PutIn(path, key, to);
    }

    /// <summary>Puts a copy of a key at another tick.</summary>
    public void Copy(int tick, int to) => Edit($"Copy a key of the camera to {At(to)} of {Name}", r => PutIn(Path(r), (JsonObject)Key(Path(r), tick).DeepClone(), to));

    public void Remove(int tick) => Edit($"Take out a key of the camera at {At(tick)} of {Name}", r =>
    {
        var path = Path(r);
        path.Remove(Key(path, tick));
        if (!path.Any(k => k?["position"] is not null))
            throw new ModEditException("It's the only key that says where the camera is, so the shot would have none. Set it from another view, or move it.");
        if (!path.Any(k => k?["aim"] is not null || k?["aimAt"] is not null))
            throw new ModEditException("It's the only key that says what the camera is aimed at, and the shot has to have one. Set it from another view, or move it.");
    });

    /// <summary>Has the camera come to a key another way.</summary>
    public void SetWay(int tick, ShotKeyWay way)
    {
        if (Read(Json)?.Camera.Path.FirstOrDefault(k => k.Tick == tick) is { } key && ShotKeys.WayOf(key) == way && !(key.Cut && key.Easing == ShotEasing.None))
            return;
        Edit($"{way switch { ShotKeyWay.Cut => "Cut", ShotKeyWay.Even => "Go without easing", _ => "Ease" }} to the camera's key at {At(tick)} of {Name}", r =>
        {
            var its = Key(Path(r), tick);
            its.Remove("cut");
            its.Remove("easing");
            if (way == ShotKeyWay.Cut)
                its["cut"] = true;
            else if (way == ShotKeyWay.Even)
                its["easing"] = nameof(ShotEasing.None);
        });
    }

    /// <summary>Puts a key somewhere else.</summary>
    /// <param name="to">Where, in the shot's coordinates.</param>
    public void Put(int tick, Vector3 to) => Edit($"Move the camera at {At(tick)} of {Name}", r => Put(r, tick, to));

    public static void Put(JsonObject record, int tick, Vector3 to) => Key(Path(record), tick)["position"] = Place(to);

    // ---- What it's made of ---------------------------------------------------------------------------------------------------------

    /// <summary>Where a key is in the record, for its fields.</summary>
    public static FieldPath PathOf(int tick) => FieldPath.Root.Field("camera").Field("path").Element(tick.ToString(System.Globalization.CultureInfo.InvariantCulture), RecordSchema.Find(typeof(ShotCamera), "path")!.Keyed!);

    private static string At(int tick) => CinematicTimeline.Seconds(tick);

    /// <param name="also">What's done to the mod besides, in the same step.</param>
    private void Edit(string what, Action<JsonObject> change, Action<ModProject>? also = null)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        if (_own is not { } own)
        {
            session.Edit(what, mod =>
            {
                also?.Invoke(mod);
                mod.Change(Shot, change);
            });
            return;
        }
        var json = (JsonObject?)Json?.DeepClone() ?? throw new ModEditException($"There's no {Shot}.");
        change(json);
        var (mod, name) = (session.Mod!.Id, $"{RecordNames.Given(session.Catalog, Shot) ?? Shot.Key}, for {RecordNames.Of(session.Catalog, own.Cinematic)}");
        var copy = RecordId.Parse($"{mod}:{RecordTypes.Shot}/{RecordNames.KeyFor(session.Catalog, mod, RecordTypes.Shot, name, Shot)}");
        json.Remove("id");
        json.Insert(0, "id", copy.ToString());
        json["label"] = name;
        session.Edit(what, m =>
        {
            also?.Invoke(m);
            m.Set(copy, json);
            m.Change(own.Cinematic, r =>
            {
                if (r["shots"]?[own.Shot] is not JsonObject its || (string?)its["shot"] != Shot.ToString())
                    throw new ModEditException("It isn't there any more.");
                its["shot"] = copy.ToString();
            });
        });
        (Shot, _own) = (copy, null);
    }

    private static JsonArray Path(JsonObject record)
    {
        if (record["camera"] is not JsonObject camera)
            record["camera"] = camera = [];
        if (camera["path"] is not JsonArray path)
            camera["path"] = path = [];
        return path;
    }

    private static int TickOf(JsonNode? key) => key?["tick"] is JsonValue value && value.TryGetValue(out int tick) ? tick : 0;

    private static JsonObject Key(JsonArray path, int tick) => path.OfType<JsonObject>().FirstOrDefault(k => TickOf(k) == tick) ?? throw new ModEditException("That key isn't there any more.");

    private static void PutIn(JsonArray path, JsonObject key, int? to = null)
    {
        if (to is { } other)
            key["tick"] = other;
        var tick = TickOf(key);
        if (path.Any(k => TickOf(k) == tick))
            throw new ModEditException($"There's one at {At(tick)} already, and there can be only one on a tick.");
        var at = 0;
        while (at < path.Count && TickOf(path[at]) < tick)
            at++;
        path.Insert(at, key);
    }

    /// <summary>A place as a record has it.</summary>
    internal static JsonArray Place(Vector3 at) => [Number(at.X), Number(at.Y), Number(at.Z)];

    internal static JsonNode Number(float n) => Math.Round((double)n, 4) + 0.0;
}
