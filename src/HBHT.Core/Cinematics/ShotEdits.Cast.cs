using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A key of someone's path put somewhere else.</summary>
/// <param name="To">Where, in the shot's coordinates.</param>
public readonly record struct ShotPut(string Who, int Tick, Vector3 To);

/// <summary>A key of someone's path that says which way they face.</summary>
/// <param name="Way">Across the ground.</param>
public readonly record struct ShotTurn(string Who, int Tick, Vector2 Way);

// What's done to a composed shot's cast (docs/systems/editor.md#a-composed-shots-cast).
public sealed partial class ShotEdits
{
    /// <summary>What the shot would be with something done to its cast or its camera, or null where it couldn't be read.</summary>
    public ShotRecord? TryAll(Action<JsonObject> change)
    {
        if (Json?.DeepClone() is not JsonObject json)
            return null;
        change(json);
        return Read(json);
    }

    // ---- Who's in it ---------------------------------------------------------------------------------------------------------------

    /// <summary>Puts someone or something in, from the shot's first picture on.</summary>
    /// <param name="what">An entity, a place in the party, an actor or a scene.</param>
    /// <param name="at">Where, in the shot's coordinates.</param>
    /// <param name="facing">The way they face across the ground.</param>
    /// <returns>What the shot calls them.</returns>
    public string Add(RecordId what, Vector3 at, Vector2 facing)
    {
        var key = NameFor(Read(Json)?.Cast ?? [], what);
        Edit($"Put {RecordNames.Of(session.Catalog, what)} in {Name}", r => Add(r, key, what, at, facing));
        return key;
    }

    public static void Add(JsonObject record, string key, RecordId what, Vector3 at, Vector2 facing)
    {
        if (record["cast"] is not JsonArray cast)
            record["cast"] = cast = [];
        cast.Add((JsonNode)new JsonObject
        {
            ["key"] = key,
            [what.Type is RecordTypes.Entity or RecordTypes.Who ? "entity" : "model"] = what.ToString(),
            ["path"] = new JsonArray(new JsonObject { ["tick"] = 1, ["position"] = Place(at), ["facing"] = Facing(facing) }),
        });
    }

    /// <summary>What to call someone new: their name, or a thing's type, with a number after it where there's one of that name. In another's shot it's in the mod's namespace, as any mod may put someone in.</summary>
    private string NameFor(IReadOnlyList<ShotMember> cast, RecordId what)
    {
        return Free(cast, KeyOf(session.Catalog, what), _own is not null || Shot.Namespace == session.Mod?.Id ? "" : $"{session.Mod?.Id}:");
    }

    /// <summary>The name that's made for someone, of what they're called.</summary>
    internal static string KeyOf(PluginCatalog catalog, RecordId what)
    {
        var name = ModSession.IdFor(Who.Is(what) ? what.Key.Replace('/', '_') : RecordNames.Given(catalog, what) ?? (AssetUses.IsFor(what.Type) ? AssetUses.Of(catalog)[what].What : ""));
        // Of a long one the first few words do.
        if (name.Length > 20 && name.LastIndexOf('_', 20) is > 0 and var end)
            name = name[..end];
        return name.Length == 0 ? FieldWords.TypeName(what.Type) : name;
    }

    private static string Free(IReadOnlyList<ShotMember> cast, string name, string before)
    {
        var free = $"{before}{name}";
        for (var n = 2; cast.Any(m => m.Key == free); n++)
            free = $"{before}{name}_{n}";
        return free;
    }

    /// <summary>Calls someone something else, with the camera's aims at them.</summary>
    /// <returns>What they're called then.</returns>
    public string Rename(string who, string typed)
    {
        var name = ModSession.IdFor(typed);
        if (name.Length == 0)
            throw new ModEditException("A name has letters or digits in it.");
        if (_own is null && Shot.Namespace != session.Mod?.Id)
        {
            var beneath = session.Mod?.GetJsonBeneath(Shot)?["cast"] as JsonArray;
            if (beneath?.Any(m => (string?)m?["key"] == who) == true)
                throw new ModEditException("Another plugin put them in, and what other mods change of them goes by their name, so it stays.");
            name = $"{session.Mod!.Id}:{name}";
        }
        if (name == who)
            return who;
        if (Read(Json)?.Cast.Any(m => m.Key == name) == true)
            throw new ModEditException($"There's already someone called {name}.");
        Edit($"Call {who} {name} in {Name}", r =>
        {
            Member(r, who)["key"] = name;
            ShotNames.Follow(r, who, name);
        }, HeardOf([who], name));
        return name;
    }

    /// <summary>Takes someone out. What the camera was aimed at them for, or anyone looked at them for, is where they were instead.</summary>
    /// <param name="eyesAt">Where the camera looks to look at them on a tick, in the shot's coordinates.</param>
    /// <param name="effectAt">Where an effect that's on them is as it begins, in the same, where it's left: with null, those are taken out with them.</param>
    public void TakeOut(IReadOnlyList<string> whos, Func<string, int, Vector3> eyesAt, Func<string, Vector3>? effectAt = null) => Edit($"Take {(whos.Count == 1 ? Called(whos[0]) : $"{whos.Count} of the cast")} out of {Name}", r =>
    {
        foreach (var who in whos)
        {
            foreach (var key in Path(r).OfType<JsonObject>().Where(k => (string?)k["aimAt"] == who))
            {
                key["aim"] = Place(eyesAt(who, TickOf(key)));
                key.Remove("aimAt");
            }
            foreach (var look in Cast(r).OfType<JsonObject>().SelectMany(m => m["looks"] as JsonArray ?? []).OfType<JsonObject>().Where(l => (string?)l["at"] == who))
            {
                look["position"] = Place(eyesAt(who, TickOf(look)));
                look.Remove("at");
            }
            foreach (var effect in (r["effects"] as JsonArray ?? []).OfType<JsonObject>().ToList())
            {
                if ((string?)effect["toward"] == who)
                    effect.Remove("toward");
                if ((string?)effect["on"] != who || (string?)effect["key"] is not { } key)
                    continue;
                if (effectAt is null)
                    TakeEffect(r, key);
                else
                    GiveEffect(r, key, null, effectAt(key));
            }
            Cast(r).Remove(Member(r, who));
        }
    }, HeardOf(whos, null));

    /// <summary>Has the sounds that are heard from some of the cast, which are the cinematics' that play the shot, go on being so once they're called something else, or with null, be heard everywhere the same once they're gone.</summary>
    private Action<ModProject>? HeardOf(IReadOnlyList<string> whos, string? now)
    {
        var uses = (_own is { } its ? [its] : UsesOf(session.Plugins, Shot)).Where(u => SoundsOf(session.Plugins.GetJson(u.Cinematic), u.Shot).Any(IsTheirs)).ToList();
        return uses.Count == 0 ? null : mod =>
        {
            foreach (var use in uses)
            {
                mod.Change(use.Cinematic, r =>
                {
                    foreach (var sound in SoundsOf(r, use.Shot).Where(IsTheirs).ToList())
                    {
                        if (now is not null)
                        {
                            sound["on"] = now;
                            continue;
                        }
                        sound.Remove("on");
                        sound.Remove("position");
                    }
                });
            }
        };

        static IEnumerable<JsonObject> SoundsOf(JsonObject? cinematic, int shot) => (cinematic?["shots"]?[shot]?["sounds"] as JsonArray ?? []).OfType<JsonObject>();
        bool IsTheirs(JsonObject sound) => (string?)sound["on"] is { } on && whos.Contains(on);
    }

    // ---- Where they are ---------------------------------------------------------------------------------------------------------------

    /// <summary>Sends them somewhere, or puts them there (<see cref="ShotGo.PlanOf(ShotPlay, string, int, Vector3, ShotGoWay, int)"/>).</summary>
    public void Go(IReadOnlyList<ShotGoPlan> plans)
    {
        if (plans.Any(p => p.IsChange))
            Edit($"{(plans[0].Way == ShotGoWay.AtOnce || plans[0].IsStart ? "Put" : "Send")} {Whom([.. plans.Select(p => p.Who)])} somewhere at {At(plans[0].Tick)} of {Name}", r => Go(r, plans));
    }

    public static void Go(JsonObject record, IReadOnlyList<ShotGoPlan> plans)
    {
        foreach (var plan in plans.Where(p => p.IsChange))
        {
            var path = List(record, plan.Who, ShotCastPart.Mark);
            foreach (var tick in plan.Gone)
                path.Remove(Key(path, tick));
            foreach (var key in plan.Keys)
            {
                if (path.OfType<JsonObject>().FirstOrDefault(k => TickOf(k) == key.Tick) is not { } its)
                    PutIn(path, its = new JsonObject { ["tick"] = key.Tick });
                its["position"] = Place(key.Position!.Value);
                its.Remove("cut");
                if (key.Cut)
                    its["cut"] = true;
            }
        }
    }

    /// <summary>Puts marks somewhere else, one or several at once.</summary>
    public void Put(IReadOnlyList<ShotPut> puts) => Edit($"Move {Whom([.. puts.Select(p => p.Who).Distinct()])}{(puts.Count == 1 ? $" at {At(puts[0].Tick)}" : "")} of {Name}", r => Put(r, puts));

    public static void Put(JsonObject record, IReadOnlyList<ShotPut> puts)
    {
        foreach (var put in puts)
            Key(List(record, put.Who, ShotCastPart.Mark), put.Tick)["position"] = Place(put.To);
    }

    /// <summary>Has marks say which way they face, or where there's none on a tick, has them turn there.</summary>
    public void Turn(IReadOnlyList<ShotTurn> turns) => Edit($"Turn {Whom([.. turns.Select(p => p.Who).Distinct()])}{(turns.Count == 1 ? $" at {At(turns[0].Tick)}" : "")} of {Name}", r => Turn(r, turns));

    public static void Turn(JsonObject record, IReadOnlyList<ShotTurn> turns)
    {
        foreach (var turn in turns)
        {
            var path = List(record, turn.Who, ShotCastPart.Mark);
            if (path.OfType<JsonObject>().FirstOrDefault(k => TickOf(k) == turn.Tick) is not { } key)
                PutIn(path, key = new JsonObject { ["tick"] = turn.Tick });
            key["facing"] = Facing(turn.Way);
        }
    }

    /// <summary>Has someone come to a mark another way. On foot they only walk or are there at once.</summary>
    public void SetWay(string who, int tick, ShotKeyWay way)
    {
        if (MemberOf(who)?.Path.FirstOrDefault(k => k.Tick == tick) is not { } key || key.Cut == (way == ShotKeyWay.Cut) && (key.Easing == ShotEasing.None) == (way == ShotKeyWay.Even))
            return;
        Edit($"{way switch { ShotKeyWay.Cut => "Cut", ShotKeyWay.Even => "Go without easing", _ => "Go" }} to {Called(who)}'s mark at {At(tick)} of {Name}", r =>
        {
            var its = Key(List(r, who, ShotCastPart.Mark), tick);
            its.Remove("cut");
            its.Remove("easing");
            if (way == ShotKeyWay.Cut)
                its["cut"] = true;
            else if (way == ShotKeyWay.Even)
                its["easing"] = nameof(ShotEasing.None);
        });
    }

    /// <summary>Has a walk take as long as it takes them at a pace, with what they do from then on as much sooner or later.</summary>
    /// <param name="pace">How far they go in a second.</param>
    public int SetPace(string who, ShotWalk walk, float pace)
    {
        var to = walk.From + walk.TicksAt(pace);
        if (to != walk.To)
            Edit($"Have {Called(who)} take {CinematicTimeline.Seconds(to - walk.From)} over their way at {At(walk.From)} of {Name}", r => SetPace(r, who, walk, to));
        return to;
    }

    public static void SetPace(JsonObject record, string who, ShotWalk walk, int to)
    {
        foreach (var its in new[] { ListOf(ShotCastPart.Mark), ListOf(ShotCastPart.Cue), ListOf(ShotCastPart.Hold), "looks", "expressions" })
        {
            if (Member(record, who)[its] is not JsonArray list)
                continue;
            // Those on the way stay, and one after them that would come on another's tick goes just after it.
            var later = list.OfType<JsonObject>().Where(k => TickOf(k) >= walk.To).OrderBy(TickOf).ToList();
            var taken = list.OfType<JsonObject>().Except(later).Select(TickOf).ToHashSet();
            foreach (var key in later)
            {
                var tick = TickOf(key) + to - walk.To;
                while (!taken.Add(tick))
                    tick++;
                list.Remove(key);
                key["tick"] = tick;
            }
            foreach (var key in later)
                PutIn(list, key);
        }
    }

    // ---- What they do and hold ---------------------------------------------------------------------------------------------------------

    /// <summary>Has someone play an animation from a tick, or another than they did from there.</summary>
    /// <param name="what">The request, or for a scene its animation.</param>
    public void SetCue(string who, int tick, RecordId what, ShotCueMode mode) => Edit($"Have {Called(who)} do something at {At(tick)} of {Name}", r => SetCue(r, who, tick, what, mode));

    public static void SetCue(JsonObject record, string who, int tick, RecordId what, ShotCueMode mode)
    {
        var cues = List(record, who, ShotCastPart.Cue);
        if (cues.OfType<JsonObject>().FirstOrDefault(k => TickOf(k) == tick) is not { } cue)
            PutIn(cues, cue = new JsonObject { ["tick"] = tick });
        var field = what.Type == RecordTypes.Request ? "request" : "animation";
        // Whether it was to carry them was said of the one that it was.
        if ((string?)cue[field] != what.ToString())
            cue.Remove("carries");
        cue.Remove("request");
        cue.Remove("animation");
        cue[field] = what.ToString();
        SetMode(cue, mode);
    }

    private static void SetMode(JsonObject cue, ShotCueMode mode)
    {
        cue.Remove("mode");
        if (mode != ShotCueMode.Once)
            cue["mode"] = mode.ToString();
    }

    /// <summary>Has something else come once a cue has played.</summary>
    public void SetMode(string who, int tick, ShotCueMode mode)
    {
        if (MemberOf(who)?.Cues?.FirstOrDefault(c => c.Tick == tick) is { } cue && cue.Mode != mode)
            Edit($"Have {Called(who)} {mode switch { ShotCueMode.Repeated => "do it over and over", ShotCueMode.Held => "stay as it ends", _ => "do it once" }} at {At(tick)} of {Name}", r => SetMode(Key(List(r, who, ShotCastPart.Cue), tick), mode));
    }

    /// <summary>Has a cue carry them over the ground, or be played where they stand; or with null, whichever its animation is for.</summary>
    public void SetCarries(string who, int tick, ShotCarries? carries)
    {
        if (MemberOf(who)?.Cues?.FirstOrDefault(c => c.Tick == tick) is not { } cue || cue.Carries == carries)
            return;
        Edit($"Have what {Called(who)} does at {At(tick)} of {Name} {carries switch { ShotCarries.Always => "carry them", ShotCarries.Never => "be on the spot", _ => "carry them if it goes anywhere" }}", r =>
        {
            var its = Key(List(r, who, ShotCastPart.Cue), tick);
            its.Remove("carries");
            if (carries is not null)
                its["carries"] = carries.ToString();
        });
    }

    /// <summary>Puts something in someone's hand from a tick, or with null, has them put away what's there.</summary>
    public void SetHold(string who, int tick, RecordId? item) => Edit(item is { } its ? $"Give {Called(who)} {RecordNames.Of(session.Catalog, its)} at {At(tick)} of {Name}" : $"Have {Called(who)} put away what they hold at {At(tick)} of {Name}",
        r => SetHold(r, who, tick, item));

    public static void SetHold(JsonObject record, string who, int tick, RecordId? item)
    {
        var holds = List(record, who, ShotCastPart.Hold);
        if (holds.OfType<JsonObject>().FirstOrDefault(k => TickOf(k) == tick) is not { } hold)
            PutIn(holds, hold = new JsonObject { ["tick"] = tick });
        hold.Remove("item");
        if (item is { } its)
            hold["item"] = its.ToString();
        else
            hold.Remove("scale");
    }

    // ---- Any of these ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Has something on someone's lane at another tick.</summary>
    public void Move(string who, ShotCastPart part, int tick, int to)
    {
        if (tick != to)
            Edit($"Move {Called(who)}'s {WordOf(part)} to {At(to)} of {Name}", r => Move(r, who, part, tick, to));
    }

    public static void Move(JsonObject record, string who, ShotCastPart part, int tick, int to)
    {
        var list = List(record, who, part);
        var key = Key(list, tick);
        list.Remove(key);
        PutIn(list, key, to);
    }

    /// <summary>Puts a copy of something on someone's lane at another tick.</summary>
    public void Copy(string who, ShotCastPart part, int tick, int to) => Edit($"Copy {Called(who)}'s {WordOf(part)} to {At(to)} of {Name}", r => PutIn(List(r, who, part), (JsonObject)Key(List(r, who, part), tick).DeepClone(), to));

    public void Remove(string who, ShotCastPart part, int tick) => Edit($"Take out {Called(who)}'s {WordOf(part)} at {At(tick)} of {Name}", r =>
    {
        var list = List(r, who, part);
        list.Remove(Key(list, tick));
        if (part == ShotCastPart.Mark && !list.Any(k => k?["position"] is not null))
            throw new ModEditException($"It's the only mark that says where {Called(who)} is. Move it, or take them out of the shot.");
        if (part != ShotCastPart.Mark && list.Count == 0)
            Member(r, who).Remove(ListOf(part));
    });

    /// <summary>Has something on someone's lane not be there.</summary>
    public static void TakeOff(JsonObject record, string who, ShotCastPart part, int tick)
    {
        var list = List(record, who, part);
        list.Remove(Key(list, tick));
    }

    /// <summary>What part of a lane something is on, in a word.</summary>
    public static string WordOf(ShotCastPart part) => part switch { ShotCastPart.Mark => "mark", ShotCastPart.Cue => "cue", ShotCastPart.Hold => "what they hold", _ => "lane" };

    /// <summary>Where someone, or something on their lane, is in the record, for its fields.</summary>
    public static FieldPath PathOf(string who, ShotCastPart part, int tick)
    {
        var member = FieldPath.Root.Field("cast").Element(who, RecordSchema.Find(typeof(ShotRecord), "cast")!.Keyed!);
        return part == ShotCastPart.Member ? member
            : member.Field(ListOf(part)).Element(tick.ToString(System.Globalization.CultureInfo.InvariantCulture), RecordSchema.Find(typeof(ShotMember), ListOf(part))!.Keyed!);
    }

    private static string ListOf(ShotCastPart part) => part switch { ShotCastPart.Mark => "path", ShotCastPart.Cue => "cues", ShotCastPart.Hold => "holds", _ => throw new ArgumentOutOfRangeException(nameof(part)) };

    private ShotMember? MemberOf(string who) => Read(Json)?.Cast.FirstOrDefault(m => m.Key == who);

    /// <summary>What someone's called in a step's words.</summary>
    private string Called(string who) => ShotCast.NameOf(session.Catalog, Read(Json)?.Cast ?? [], who);

    private string Whom(IReadOnlyList<string> whos) => whos.Count == 1 ? Called(whos[0]) : $"{whos.Count} of the cast";

    private static JsonArray Cast(JsonObject record) => record["cast"] as JsonArray ?? [];

    private static JsonObject Member(JsonObject record, string who) => Cast(record).OfType<JsonObject>().FirstOrDefault(m => (string?)m["key"] == who) ?? throw new ModEditException($"There's no one called {who} in the cast any more.");

    private static JsonArray List(JsonObject record, string who, ShotCastPart part)
    {
        var member = Member(record, who);
        if (member[ListOf(part)] is not JsonArray list)
            member[ListOf(part)] = list = [];
        return list;
    }

    private static JsonArray Facing(Vector2 way) => way.LengthSquared() < 1e-9f ? Place(Vector3.UnitZ) : Vector2.Normalize(way) is var one ? Place(new Vector3(one.X, 0, one.Y)) : null!;
}
