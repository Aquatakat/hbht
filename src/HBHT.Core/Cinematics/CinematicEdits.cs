using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A shot to put in a cinematic: one that some cinematic has, or a composed one that none plays yet.</summary>
/// <param name="Cinematic">The cinematic that has it, and <paramref name="Shot"/> its place there; null for one that none has.</param>
/// <param name="Name">What it's called: its cinematic's name and its number there, from 1, or a composed shot's own name.</param>
/// <param name="Said">The first of its captions, or null for one that says nothing.</param>
public sealed record CinematicSource(RecordId? Cinematic, int Shot, string Name, string? Said, CinematicShot Record);

/// <summary>When something on a timeline is to be: its shot, and its times by that shot's clock.</summary>
/// <param name="Length">How long a caption is up, how long a fade takes to come to its colour, or how long a sound goes on, with 0 for one that plays once.</param>
/// <param name="Hold">How much longer a fade's colour stays.</param>
public readonly record struct CinematicTiming(int Shot, int Start, int Length, int Hold = 0);

/// <summary>
/// Each thing that's done to a cinematic on its timeline (docs/systems/editor.md#a-cinematics-timeline), as one step of the session's to undo. A static one of the same name says what it does to the record's
/// JSON, for a drag to be seen before it's let go. What can't be done is a <see cref="ModEditException"/>, and changes nothing.
/// </summary>
/// <remarks>The game reads a shot's captions and fades in order, each once the one before has come on, so a list is kept in the order of its starts, and the sounds' with them.</remarks>
public sealed class CinematicEdits(ModSession session, RecordId cinematic)
{
    /// <summary>How long a new caption and a new fade are.</summary>
    public const int CaptionLength = 120, FadeLength = 60;

    /// <summary>How long a new dissolve is, where there are pictures enough on both sides of it.</summary>
    public const int DissolveLength = 60;

    /// <summary>The least that a composed shot is long as it's first put in a cinematic.</summary>
    public const int ShotLength = 300;

    private readonly RecordForm _form = new(session, cinematic);

    public ModSession Session => session;

    public RecordId Cinematic => cinematic;

    /// <summary>Why nothing can be changed, in words, or null where it can.</summary>
    public string? WhyNot => _form.WhyNot;

    /// <summary>The record as it is, the plugins' own: read it, don't change it.</summary>
    public JsonObject? Json => _form.Json;

    private string Name => RecordNames.Of(session.Catalog, cinematic);

    // ---- Reading it ----------------------------------------------------------------------------------------------------------

    /// <summary>A cinematic from its JSON, one that has no done flag yet among them, as a new one hasn't, or null for one that can't be read.</summary>
    public static CinematicRecord? Read(JsonObject? json)
    {
        if (json is null)
            return null;
        try
        {
            var whole = (JsonObject)json.DeepClone();
            whole["done"] ??= $"{RecordId.BaseNamespace}:{RecordTypes.Flag}/0";
            whole["shots"] ??= new JsonArray();
            return whole.Deserialize<CinematicRecord>(PluginJson.Options);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or FormatException)
        {
            return null;
        }
    }

    /// <summary>What the record would be with something done to it, or null where it couldn't be read.</summary>
    public CinematicRecord? Try(Action<JsonObject> change)
    {
        if (Json is not { } json)
            return null;
        var copy = (JsonObject)json.DeepClone();
        change(copy);
        return Read(copy);
    }

    /// <summary>
    /// Every shot there is to use, the game's first, each scene with an animation once, whichever cinematics have it, and each composed shot once, those that none has yet at the end.
    /// </summary>
    public static IReadOnlyList<CinematicSource> Sources(PluginCatalog catalog)
    {
        var sources = new List<CinematicSource>();
        var had = new HashSet<(RecordId?, RecordId?, RecordId?)>();
        foreach (var id in catalog.Entries.Where(e => e.Id.Type == RecordTypes.Cinematic).Select(e => e.Id).OrderBy(id => id.Namespace == RecordId.BaseNamespace ? 0 : 1))
        {
            if (Read(catalog.Plugins.GetJson(id)) is not { } record)
                continue;
            for (var i = 0; i < record.Shots.Count; i++)
            {
                if (had.Add((record.Shots[i].Scene, record.Shots[i].Animation, record.Shots[i].Shot)))
                    sources.Add(new CinematicSource(id, i, NameOf(catalog, id, i), record.Shots[i].Captions.FirstOrDefault()?.Text, record.Shots[i]));
            }
        }
        foreach (var id in catalog.Entries.Where(e => e.Id.Type == RecordTypes.Shot).Select(e => e.Id))
        {
            if (had.Add((null, null, id)))
                sources.Add(new CinematicSource(null, 0, RecordNames.Of(catalog, id), null, new CinematicShot(null, null, LengthFor(catalog.Plugins.GetJson(id)), null, 0, 0, [], [], Shot: id)));
        }
        return sources;
    }

    /// <summary>How long a composed shot that nothing plays yet is to be: to its last key, and never less than <see cref="ShotLength"/>.</summary>
    private static int LengthFor(JsonObject? shot)
    {
        var last = ShotLength;
        Look(shot);
        return last;

        void Look(JsonNode? node)
        {
            foreach (var value in node is JsonObject o ? o.Select(f => f.Value) : node as JsonArray ?? [])
                Look(value);
            if (node?.GetValueKind() == JsonValueKind.Object && node["tick"] is JsonValue tick && tick.TryGetValue(out int at))
                last = Math.Max(last, at);
        }
    }

    private static string NameOf(PluginCatalog catalog, RecordId id, int shot) => string.Create(CultureInfo.InvariantCulture, $"Shot {shot + 1} of {RecordNames.Of(catalog, id)}");

    // ---- Shots -----------------------------------------------------------------------------------------------------------------

    /// <summary>Puts a shot before another, or after them all, by where it is among them now.</summary>
    /// <returns>Where it is then.</returns>
    public int MoveShot(int shot, int before)
    {
        var to = 0;
        if (before == shot || before == shot + 1)
            return shot;
        Edit($"Move shot {shot + 1} of {Name}", r => to = MoveShot(r, shot, before));
        return to;
    }

    public static int MoveShot(JsonObject record, int shot, int before) => Arrange(record, shots => MoveShot(shots, shot, before));

    private static int MoveShot(JsonArray shots, int shot, int before)
    {
        var moved = Shot(shots, shot);
        // Which shots its music was heard over, and what that was: it stays one of them while it's beside one.
        var (with, heard) = (Run(shots, shot), Heard(shots, shot));
        TakeOut(shots, shot);
        var to = Math.Clamp(before > shot ? before - 1 : before, 0, shots.Count);
        PutIn(shots, to, moved, to > 0 && with.Contains(shots[to - 1]!), heard);
        return to;
    }

    /// <summary>What moving a shot costs, in words, or null for nothing: another's shots can't be put in order but by writing them all.</summary>
    public string? CostOfMoving(int shot) => _form.CostOfMoving(FieldPath.Root.Field("shots").Item(shot));

    public void RemoveShot(int shot) => Edit($"Take shot {shot + 1} out of {Name}", r => Arrange(r, shots =>
    {
        TakeOut(shots, shot);
        return 0;
    }));

    /// <summary>
    /// Puts in a shot that some cinematic has: its scene and animation, with its length, how far its camera sees and what's heard over it there, unless music goes on where it's put. What it says there and its
    /// fades are that cinematic's own.
    /// </summary>
    /// <returns>Where it is.</returns>
    public int AddShot(int before, CinematicSource source)
    {
        JsonObject json;
        if (source.Cinematic is { } from)
        {
            json = session.Plugins.GetJson(from)?["shots"]?[source.Shot]?.DeepClone() as JsonObject ?? throw new ModEditException($"There's no {source.Name}.");
            SetMusic(json, Heard((JsonArray)session.Plugins.GetJson(from)!["shots"]!, source.Shot));
            json.Remove("captions");
            json.Remove("fades");
            json.Remove("sounds");
            json.Remove("dissolve");
        }
        else
        {
            json = new JsonObject { ["shot"] = source.Record.Shot!.Value.ToString(), ["length"] = source.Record.Length };
        }
        var at = 0;
        Edit($"Add {source.Name}, to {Name}", r => at = Arrange(r, shots => PutIn(shots, Math.Clamp(before, 0, shots.Count), json)));
        return at;
    }

    /// <summary>
    /// Makes a composed shot, with no one in it yet, and puts it in: a record of the mod's own, as long as <see cref="ShotLength"/>, in one step.
    /// </summary>
    /// <param name="place">The chunk it's in, or the scene it is by itself.</param>
    /// <param name="opening">What its camera sees, in its own coordinates (<see cref="ShotOpening"/>).</param>
    /// <returns>Where it is, and the shot.</returns>
    public (int At, RecordId Shot) NewShot(int before, RecordId place, ShotView opening)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        var name = $"{Name}, {RecordNames.Of(session.Catalog, place)}";
        var shot = RecordId.Parse($"{session.Mod!.Id}:{RecordTypes.Shot}/{RecordNames.KeyFor(session.Catalog, session.Mod.Id, RecordTypes.Shot, name, cinematic)}");
        var key = new JsonObject { ["tick"] = 1, ["position"] = ShotEdits.Place(opening.Eye), ["aim"] = ShotEdits.Place(opening.Aim) };
        var json = new JsonObject
        {
            ["id"] = shot.ToString(),
            ["label"] = name,
            ["place"] = new JsonObject { [place.Type == RecordTypes.Scene ? "scene" : "chunk"] = place.ToString() },
            ["cast"] = new JsonArray(),
            ["camera"] = new JsonObject { ["path"] = new JsonArray { key } },
        };
        var at = 0;
        session.Edit($"Add a shot in {RecordNames.Of(session.Catalog, place)} to {Name}", mod =>
        {
            mod.Set(shot, json);
            mod.Change(cinematic, r => at = Arrange(r, shots => PutIn(shots, Math.Clamp(before, 0, shots.Count), new JsonObject { ["shot"] = shot.ToString(), ["length"] = ShotLength })));
        });
        return (at, shot);
    }

    /// <summary>Puts a copy of a shot after it, with what it says and its fades. It cuts in, as how the shot itself comes in is about the one before that.</summary>
    /// <returns>Where the copy is.</returns>
    public int CopyShot(int shot)
    {
        Edit($"Copy shot {shot + 1} of {Name}", r => Arrange(r, shots =>
        {
            var copy = (JsonObject)Shot(shots, shot).DeepClone();
            copy.Remove("dissolve");
            return PutIn(shots, shot + 1, copy);
        }));
        return shot + 1;
    }

    // ---- Dissolves ---------------------------------------------------------------------------------------------------------------

    /// <summary>Has a shot dissolve in from the one before it over so many ticks, or the first from the game as it was; or with none, cut in.</summary>
    /// <returns>How many it does over, which is no more than there are pictures for on either side.</returns>
    public int SetDissolve(int shot, int ticks)
    {
        if (Read(Json) is not { } record || shot < 0 || shot >= record.Shots.Count)
            throw new ModEditException($"There's no shot {shot + 1}.");
        var most = MostDissolve(record.Shots, shot);
        if (ticks > 0 && most <= 0)
            throw new ModEditException($"There aren't the pictures for shot {shot + 1} to dissolve in: it {(shot == 0 ? "is" : "or the one before it is")} too short, or has other dissolves over all of it.");
        ticks = Math.Clamp(ticks, 0, Math.Max(0, most));
        if (record.Shots[shot].Dissolve != ticks)
            Edit(ticks == 0 ? $"Have shot {shot + 1} of {Name} cut in" : $"Have shot {shot + 1} of {Name} dissolve in over {CinematicTimeline.Seconds(ticks)}", r => SetDissolve(r, shot, ticks));
        return ticks;
    }

    public static void SetDissolve(JsonObject record, int shot, int ticks) => SetDissolve(Shot(Shots(record), shot), ticks);

    private static void SetDissolve(JsonObject shot, int ticks)
    {
        if (ticks > 0)
            shot["dissolve"] = ticks;
        else
            shot.Remove("dissolve");
    }

    /// <summary>The most ticks that a shot can dissolve in over with the dissolves on either side of it left as they are.</summary>
    public static int MostDissolve(IReadOnlyList<CinematicShot> shots, int shot)
    {
        var its = CinematicShot.Dissolves(shots);
        var own = shots[shot].Pictures() - (shot + 1 < shots.Count ? its[shot + 1] : 0);
        return shot == 0 ? own : Math.Min(own, shots[shot - 1].Pictures() - Math.Max(1, its[shot - 1]));
    }

    private static int DissolveOf(JsonNode? shot) => shot?["dissolve"] is JsonValue value && value.TryGetValue(out int ticks) ? ticks : 0;

    /// <summary>
    /// Changes which shots there are, or their order. A dissolve goes with the shot it brings in, from whichever is before that by then, but for the one from the game as it was, which stays the cinematic's beginning. One that
    /// there aren't the pictures for any more is shorter.
    /// </summary>
    private static int Arrange(JsonObject record, Func<JsonArray, int> change)
    {
        var shots = Shots(record);
        var begins = DissolveOf(shots.FirstOrDefault());
        if (shots.FirstOrDefault() is JsonObject first)
            first.Remove("dissolve");
        var were = TooLong();
        var at = change(shots);
        if (shots.FirstOrDefault() is JsonObject now)
            SetDissolve(now, begins);
        foreach (var (shot, ticks) in TooLong())
        {
            if (!were.ContainsKey(shot))
                SetDissolve((JsonObject)shot, ticks);
        }
        return at;

        // Those that say more than they can be played over, with how many that is.
        Dictionary<JsonNode, int> TooLong()
        {
            var all = new Dictionary<JsonNode, int>(ReferenceEqualityComparer.Instance);
            if (Read(record) is not { } read)
                return all;
            var plays = CinematicShot.Dissolves(read.Shots);
            for (var i = 0; i < plays.Count; i++)
            {
                if (read.Shots[i].Dissolve > plays[i])
                    all[shots[i]!] = plays[i];
            }
            return all;
        }
    }

    // ---- Music -------------------------------------------------------------------------------------------------------------------

    /// <summary>Has a shot start a piece of music, or with null, have none.</summary>
    public void SetMusic(int shot, RecordId? sequence)
    {
        var what = sequence is { } piece ? $"Have {RecordNames.Of(session.Catalog, piece)} play from shot {shot + 1} of {Name}" : $"Have no music in shot {shot + 1} of {Name}";
        if (Read(Json) is { } record && shot >= 0 && shot < record.Shots.Count && record.Shots[shot] is { MusicGoesOn: false } its && its.Music == sequence)
            return;
        Edit(what, r => SetMusic(Shot(Shots(r), shot), sequence?.ToString()));
    }

    /// <summary>Has the music of the shot before go on into a shot, or not, when that starts the same piece over.</summary>
    public void SetGoesOn(int shot, bool goesOn)
    {
        if (goesOn && shot == 0)
            throw new ModEditException("The first shot has none before it whose music could go on.");
        Edit(goesOn ? $"Have the music go on into shot {shot + 1} of {Name}" : $"Have shot {shot + 1} of {Name} start its music", r =>
        {
            var its = Shot(Shots(r), shot);
            if (goesOn)
                GoOn(its);
            else
                SetMusic(its, Heard(Shots(r), shot));
        });
    }

    private static bool GoesOn(JsonNode? shot) => shot is JsonObject { } its && its["music"] is null && its["musicGoesOn"] is JsonValue value && value.TryGetValue(out bool on) && on;

    private static void GoOn(JsonObject shot)
    {
        shot.Remove("music");
        shot["musicGoesOn"] = true;
    }

    private static void SetMusic(JsonObject shot, string? sequence)
    {
        shot.Remove("musicGoesOn");
        if (sequence is null)
            shot.Remove("music");
        else
            shot["music"] = sequence;
    }

    /// <summary>What's heard over a shot, its own or what goes on into it, or null for nothing.</summary>
    private static string? Heard(JsonArray shots, int shot)
    {
        while (shot > 0 && GoesOn(shots[shot]))
            shot--;
        return (string?)shots[shot]?["music"];
    }

    /// <summary>The shots that one piece plays through, this one among them.</summary>
    private static HashSet<JsonNode> Run(JsonArray shots, int shot)
    {
        var run = new HashSet<JsonNode>(ReferenceEqualityComparer.Instance) { shots[shot]! };
        for (var i = shot; i > 0 && GoesOn(shots[i]); i--)
            run.Add(shots[i - 1]!);
        for (var i = shot + 1; i < shots.Count && GoesOn(shots[i]); i++)
            run.Add(shots[i]!);
        return run;
    }

    /// <summary>Takes out a shot. Where the music it starts goes on into the next, that starts it.</summary>
    private static void TakeOut(JsonArray shots, int shot)
    {
        var its = Shot(shots, shot);
        if (!GoesOn(its) && shot + 1 < shots.Count && GoesOn(shots[shot + 1]))
            SetMusic((JsonObject)shots[shot + 1]!, (string?)its["music"]);
        shots.RemoveAt(shot);
    }

    /// <summary>Puts in a shot. Among those that one piece plays through it's another of them; at the start it has nothing to go on from, so it starts what was heard over it.</summary>
    /// <param name="isOfRun">Whether it was one of those that the shot before plays its music with.</param>
    /// <param name="heard">What was heard over it.</param>
    /// <returns>Where it is.</returns>
    private static int PutIn(JsonArray shots, int at, JsonObject shot, bool isOfRun = false, string? heard = null)
    {
        if (at > 0 && (isOfRun || at < shots.Count && GoesOn(shots[at])))
            GoOn(shot);
        else if (at == 0 && GoesOn(shot))
            SetMusic(shot, heard);
        shots.Insert(at, shot);
        return at;
    }

    // ---- Captions, fades and sounds ------------------------------------------------------------------------------------------------------

    /// <summary>When a caption, a fade or a sound is, by its shot's clock.</summary>
    public static CinematicTiming TimingOf(CinematicRecord record, CinematicPick pick)
    {
        if (pick.Lane == CinematicLane.Fades)
            return record.Shots[pick.Shot].Fades[pick.At] is var f ? new CinematicTiming(pick.Shot, f.Start, f.Length, f.Hold) : default;
        if (pick.Lane == CinematicLane.Sounds)
            return record.Shots[pick.Shot].Sounds![pick.At] is var s ? new CinematicTiming(pick.Shot, s.Start, s.Length ?? 0) : default;
        return record.Shots[pick.Shot].Captions[pick.At] is var c ? new CinematicTiming(pick.Shot, c.Start, c.End - c.Start) : default;
    }

    /// <summary>Has a caption, a fade or a sound come at another time, or go on longer, in whichever shot that's in.</summary>
    /// <returns>Where it is then.</returns>
    public CinematicPick Retime(CinematicPick pick, CinematicTiming to)
    {
        if (Read(Json) is { } record && Has(record, pick) && TimingOf(record, pick) == to)
            return pick;
        var now = pick;
        Edit($"{(to.Shot != pick.Shot || Read(Json) is { } was && TimingOf(was, pick).Start != to.Start && TimingOf(was, pick).Length == to.Length ? "Move" : "Stretch")} {Called(pick)}", r => now = Retime(r, pick, to));
        return now;
    }

    public static CinematicPick Retime(JsonObject record, CinematicPick pick, CinematicTiming to)
    {
        var list = List(record, pick.Shot, pick.Lane);
        var item = Item(list, pick.At);
        list.RemoveAt(pick.At);
        Tidy(record, pick.Shot, pick.Lane);
        item["start"] = Math.Max(0, to.Start);
        if (pick.Lane == CinematicLane.Sounds)
        {
            if (to.Length > 0)
                item["length"] = to.Length;
            else
                item.Remove("length");
            // Those of another shot aren't there, and its place is another.
            if (to.Shot != pick.Shot && Of(pick.Shot) != Of(to.Shot))
            {
                item.Remove("on");
                item.Remove("position");
            }
        }
        else if (pick.Lane == CinematicLane.Captions)
        {
            item["end"] = Math.Max(0, to.Start) + Math.Max(1, to.Length);
        }
        else
        {
            item["length"] = Math.Max(1, to.Length);
            if (to.Hold > 0)
                item["hold"] = to.Hold;
            else
                item.Remove("hold");
        }
        return Insert(record, pick.Lane, to.Shot, item);

        string? Of(int shot) => (string?)Shot(Shots(record), shot)["shot"];
    }

    /// <summary>Adds a caption, which is up for a length or until the shot's next.</summary>
    /// <returns>Where it is.</returns>
    public CinematicPick AddCaption(int shot, int start, string text, int length = CaptionLength)
    {
        var at = default(CinematicPick);
        var said = GameText.Plain(text.Trim());
        if (said.Length == 0)
            throw new ModEditException("A caption needs something to say.");
        Edit($"Add “{PluginCatalog.Truncate(said, 40)}” to {Name}", r => at = AddCaption(r, shot, start, said, length));
        return at;
    }

    public static CinematicPick AddCaption(JsonObject record, int shot, int start, string text, int length = CaptionLength)
    {
        // One that's there already goes on till this comes, and this till the next, if there's time to read it.
        if (Next(record, shot, CinematicLane.Captions, start) is { } next && next - start is >= CaptionLength / 4 and var room)
            length = Math.Min(length, room);
        return Insert(record, CinematicLane.Captions, shot, new JsonObject { ["start"] = start, ["end"] = start + length, ["text"] = text });
    }

    /// <summary>Adds a fade to a colour, or with <see cref="CinematicFadeColor.Clear"/>, from the one that's showing back to the picture.</summary>
    /// <returns>Where it is.</returns>
    public CinematicPick AddFade(int shot, int start, CinematicFadeColor color, int length = FadeLength)
    {
        var at = default(CinematicPick);
        Edit($"Add a fade to {Name}", r => at = Insert(r, CinematicLane.Fades, shot, new JsonObject { ["color"] = color.ToString(), ["start"] = start, ["length"] = length }));
        return at;
    }

    // ---- Sounds -------------------------------------------------------------------------------------------------------------------

    /// <summary>Puts in a sound.</summary>
    /// <param name="name">What it's called.</param>
    /// <returns>Where it is.</returns>
    public CinematicPick AddSound(int shot, CinematicSound sound, string name)
    {
        var at = default(CinematicPick);
        Edit($"Put {name} in {Name}", r => at = AddSound(r, shot, sound));
        return at;
    }

    public static CinematicPick AddSound(JsonObject record, int shot, CinematicSound sound) => Insert(record, CinematicLane.Sounds, shot, JsonSerializer.SerializeToNode(sound, PluginJson.Options)!.AsObject());

    /// <summary>Has one be another sound, when, where and as loud as it is.</summary>
    /// <param name="length">How long it goes on, or null to play once.</param>
    public void ChangeSound(CinematicPick pick, RecordId sound, string name, int? length)
    {
        if (SoundAt(pick) is not { } was || was.Sound == sound && was.Length == length)
            return;
        EditSound(pick, $"Have {Called(pick)} be {name}", s =>
        {
            s["sound"] = sound.ToString();
            Set(s, "length", length);
        });
    }

    /// <summary>Has one be so loud, a share of all it can be.</summary>
    public void SetVolume(CinematicPick pick, float volume)
    {
        volume = MathF.Round(Math.Clamp(volume, 0, 1), 2);
        if (SoundAt(pick) is { } was && (was.Volume ?? 1) != volume)
            EditSound(pick, $"Have {Called(pick)} be {(volume > (was.Volume ?? 1) ? "louder" : "softer")}", s => Set(s, "volume", volume == 1 ? null : ShotEdits.Number(volume)));
    }

    /// <summary>Has one come in and die away over so many ticks.</summary>
    public void SetSoundFades(CinematicPick pick, int fadeIn, int fadeOut)
    {
        (fadeIn, fadeOut) = (Math.Max(0, fadeIn), Math.Max(0, fadeOut));
        if (SoundAt(pick) is { } was && (was.FadeIn, was.FadeOut) != (fadeIn, fadeOut))
            EditSound(pick, fadeIn + fadeOut == 0 ? $"Have {Called(pick)} come and go at once" : $"Have {Called(pick)} come in and die away", s =>
            {
                Set(s, "fadeIn", fadeIn == 0 ? null : fadeIn);
                Set(s, "fadeOut", fadeOut == 0 ? null : fadeOut);
            });
    }

    /// <summary>Has one be heard from someone of its shot's cast, or from a place in it, or with neither, everywhere the same.</summary>
    public void SetFrom(CinematicPick pick, string? on, Vector3? position, string from)
    {
        if (SoundAt(pick) is { } was && (was.On, was.Position) != (on, position))
            EditSound(pick, $"Have {Called(pick)} be heard {from}", s =>
            {
                Set(s, "on", on);
                Set(s, "position", position is { } at ? ShotEdits.Place(at) : null);
            });
    }

    /// <summary>Puts a copy of one at another time.</summary>
    /// <returns>Where the copy is.</returns>
    public CinematicPick CopySound(CinematicPick pick, int shot, int start)
    {
        var at = pick;
        Edit($"Copy {Called(pick)}", r =>
        {
            var copy = Insert(r, CinematicLane.Sounds, pick.Shot, (JsonObject)Item(List(r, pick.Shot, CinematicLane.Sounds), pick.At).DeepClone());
            at = Retime(r, copy, TimingOf(Read(r)!, copy) with { Shot = shot, Start = start });
        });
        return at;
    }

    /// <summary>One of its sounds, or null where there's none.</summary>
    public CinematicSound? SoundAt(CinematicPick pick) => pick.Lane == CinematicLane.Sounds && Read(Json) is { } record && Has(record, pick) ? record.Shots[pick.Shot].Sounds![pick.At] : null;

    private void EditSound(CinematicPick pick, string what, Action<JsonObject> change) => Edit(what, r => change(Item(List(r, pick.Shot, CinematicLane.Sounds), pick.At)));

    private static void Set(JsonObject item, string field, JsonNode? value)
    {
        if (value is null)
            item.Remove(field);
        else
            item[field] = value;
    }

    /// <summary>Has a caption say something else. With nothing to say, it's taken out.</summary>
    public void SetText(CinematicPick caption, string text)
    {
        var said = GameText.Plain(text.Trim());
        if (said.Length == 0)
            Remove(caption);
        else if ((string?)Json?["shots"]?[caption.Shot]?["captions"]?[caption.At]?["text"] != said)
            Edit($"Write “{PluginCatalog.Truncate(said, 40)}” in {Name}", r => Item(List(r, caption.Shot, CinematicLane.Captions), caption.At)["text"] = said);
    }

    public void SetColor(CinematicPick fade, CinematicFadeColor color)
    {
        if (Read(Json) is { } record && Has(record, fade) && record.Shots[fade.Shot].Fades[fade.At].Color == color)
            return;
        Edit($"Set the colour of {Called(fade)}", r => Item(List(r, fade.Shot, CinematicLane.Fades), fade.At)["color"] = color.ToString());
    }

    /// <summary>Takes out a shot, a dissolve, a caption, a fade or a sound.</summary>
    public void Remove(CinematicPick pick)
    {
        if (pick.IsDissolve)
        {
            SetDissolve(pick.Shot, 0);
            return;
        }
        if (pick.Lane == CinematicLane.Shots)
        {
            RemoveShot(pick.Shot);
            return;
        }
        Edit($"Take out {Called(pick)}", r =>
        {
            var list = List(r, pick.Shot, pick.Lane);
            _ = Item(list, pick.At);
            list.RemoveAt(pick.At);
            Tidy(r, pick.Shot, pick.Lane);
        });
    }

    // ---- A new one ---------------------------------------------------------------------------------------------------------------

    /// <summary>Makes the flag that a cinematic sets as it's over, and has it set that, as one step.</summary>
    /// <returns>The flag.</returns>
    public RecordId MakeFlag()
    {
        var mod = session.Mod?.Id ?? throw new ModEditException(WhyNot!);
        var name = $"{Name} has been seen";
        var flag = RecordId.Parse($"{mod}:{RecordTypes.Flag}/{RecordNames.KeyFor(session.Catalog, mod, RecordTypes.Flag, name, cinematic)}");
        _form.Link(FieldPath.Root.Field("done"), new LinkPick(flag, name));
        return flag;
    }

    public void SetName(string name) => _form.Set(FieldPath.Root.Field("name"), name.Trim().Length == 0 ? null : name.Trim());

    // ---- What it's made of -------------------------------------------------------------------------------------------------------

    /// <summary>Whether there's such a thing in a cinematic.</summary>
    public static bool Has(CinematicRecord record, CinematicPick pick) => pick.Shot >= 0 && pick.Shot < record.Shots.Count && pick.At >= 0 && pick.Lane switch
    {
        CinematicLane.Captions => pick.At < record.Shots[pick.Shot].Captions.Count,
        CinematicLane.Fades => pick.At < record.Shots[pick.Shot].Fades.Count,
        CinematicLane.Sounds => pick.At < (record.Shots[pick.Shot].Sounds?.Count ?? 0),
        CinematicLane.Shots when pick.IsDissolve => record.Shots[pick.Shot].Dissolve > 0,
        // Its keys and its cast are in the shot's own record.
        CinematicLane.Camera or CinematicLane.Cast => false,
        _ => pick.At == 0,
    };

    /// <summary>Where something is in the record, for its fields.</summary>
    public static FieldPath PathOf(CinematicPick pick)
    {
        var shot = FieldPath.Root.Field("shots").Item(pick.Shot);
        return pick.Lane is CinematicLane.Captions or CinematicLane.Fades or CinematicLane.Sounds ? shot.Field(FieldOf(pick.Lane)).Item(pick.At) : shot;
    }

    /// <summary>What a field of the record is part of, or null for the record's own.</summary>
    public static CinematicPick? PickOf(FieldPath path)
    {
        var steps = new List<FieldPath>();
        for (var at = path; !at.IsRoot; at = at.Parent!)
            steps.Insert(0, at);
        if (steps.Count < 2 || steps[0].Name != "shots" || steps[1].At is not { } shot)
            return null;
        return steps.Count > 3 && steps[2].Name is ("captions" or "fades" or "sounds") && steps[3].At is { } its
            ? new CinematicPick(steps[2].Name switch { "captions" => CinematicLane.Captions, "fades" => CinematicLane.Fades, _ => CinematicLane.Sounds }, shot, its) : new CinematicPick(CinematicLane.Shots, shot);
    }

    /// <summary>What a step calls a caption, a fade or a sound.</summary>
    private string Called(CinematicPick pick)
    {
        var what = pick.Lane == CinematicLane.Captions && (string?)Json?["shots"]?[pick.Shot]?["captions"]?[pick.At]?["text"] is { } text ? $"“{PluginCatalog.Truncate(text.Trim(), 40)}”" : pick.Lane == CinematicLane.Sounds ? "a sound" : "a fade";
        return $"{what} in shot {pick.Shot + 1} of {Name}";
    }

    private void Edit(string what, Action<JsonObject> change)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        session.Edit(what, mod => mod.Change(cinematic, change));
    }

    private static string FieldOf(CinematicLane lane) => lane switch { CinematicLane.Captions => "captions", CinematicLane.Sounds => "sounds", _ => "fades" };

    private static JsonArray Shots(JsonObject record)
    {
        if (record["shots"] is JsonArray shots)
            return shots;
        record["shots"] = shots = [];
        return shots;
    }

    private static JsonObject Shot(JsonArray shots, int shot) => shot >= 0 && shot < shots.Count && shots[shot] is JsonObject its ? its : throw new ModEditException($"There's no shot {shot + 1}.");

    private static JsonArray List(JsonObject record, int shot, CinematicLane lane)
    {
        var its = Shot(Shots(record), shot);
        if (its[FieldOf(lane)] is JsonArray list)
            return list;
        its[FieldOf(lane)] = list = [];
        return list;
    }

    // A shot with none leaves the list out, as the game's own do.
    private static void Tidy(JsonObject record, int shot, CinematicLane lane)
    {
        if (List(record, shot, lane).Count == 0)
            Shot(Shots(record), shot).Remove(FieldOf(lane));
    }

    private static JsonObject Item(JsonArray list, int at) => at >= 0 && at < list.Count && list[at] is JsonObject item ? item : throw new ModEditException("It isn't there any more.");

    private static int StartOf(JsonNode? item) => item?["start"] is JsonValue value && value.TryGetValue(out int start) ? start : 0;

    private static CinematicPick Insert(JsonObject record, CinematicLane lane, int shot, JsonObject item)
    {
        var list = List(record, shot, lane);
        var at = 0;
        while (at < list.Count && StartOf(list[at]) <= StartOf(item))
            at++;
        list.Insert(at, item);
        return new CinematicPick(lane, shot, at);
    }

    private static int? Next(JsonObject record, int shot, CinematicLane lane, int start) =>
        (Shot(Shots(record), shot)[FieldOf(lane)] as JsonArray)?.Select(StartOf).Where(s => s > start).Select(s => (int?)s).Min();
}
