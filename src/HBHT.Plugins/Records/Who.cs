using System.Collections.Frozen;

namespace HBHT.Plugins.Records;

/// <summary>
/// Whom a script means by a place rather than by name, which it can write wherever it names an entity (docs/systems/scripts.md#places-in-the-party): the party's leader,
/// one of the up to three companions, or whoever a called script is about. Each is an ID in the engine's own namespace, <c>hbht:who/companion/1</c>, with no record.
/// </summary>
/// <remarks>
/// Who has each place in the party is settled as a script starts and holds until it ends, through whatever it calls: someone who leaves on the way keeps theirs, and someone who joins has none.
/// </remarks>
public static class Who
{
    /// <summary>The party's leader, who is the player.</summary>
    public static RecordId Leader { get; }
    /// <summary>The first of those with the leader.</summary>
    public static RecordId Companion1 { get; }
    public static RecordId Companion2 { get; }
    public static RecordId Companion3 { get; }
    /// <summary>Whom a called script is about, as the call said, and whoever does a wander node's errand.</summary>
    public static RecordId Subject { get; }

    /// <summary>What the IDs' keys may be, in <see cref="All"/>'s order.</summary>
    public static IReadOnlyList<string> Keys { get; } = ["leader", "companion/1", "companion/2", "companion/3", "subject"];

    /// <summary>Every one there is.</summary>
    public static IReadOnlyList<RecordId> All { get; }

    /// <summary>What stands for their names in a script's text, beside <c>{player}</c> for the leader's.</summary>
    public static IReadOnlyList<(string Token, RecordId Who)> Tokens { get; }

    private static readonly FrozenDictionary<string, string> Names;

    static Who()
    {
        // IDs are read against Keys, which is set by now.
        All = [.. Keys.Select(k => RecordId.Parse($"{RecordId.EngineNamespace}:{RecordTypes.Who}/{k}"))];
        (Leader, Companion1, Companion2, Companion3, Subject) = (All[0], All[1], All[2], All[3], All[4]);
        Tokens = [("{companion1}", Companion1), ("{companion2}", Companion2), ("{companion3}", Companion3), ("{subject}", Subject)];
        Names = new Dictionary<string, string>
        {
            ["leader"] = "The party's leader", ["companion/1"] = "Companion 1", ["companion/2"] = "Companion 2", ["companion/3"] = "Companion 3", ["subject"] = "Whoever it's about",
        }.ToFrozenDictionary();
    }

    /// <summary>Whether an ID is one of these, rather than an entity's.</summary>
    public static bool Is(RecordId id) => id.Type == RecordTypes.Who;

    /// <summary>What stands for one's name in a text.</summary>
    public static string TokenOf(RecordId who) => who == Leader ? "{player}" : Tokens.First(t => t.Who == who).Token;

    /// <summary>What one is called.</summary>
    public static string NameOf(RecordId who) => Names[who.Key];

    /// <summary>What one means, for whoever picks it.</summary>
    public static string Means(RecordId who) => who == Leader ? "Whoever leads the party as the script starts, who is the player."
        : who == Subject ? "Whom the call that runs this script says it's about. No one, in a script that isn't called. At a wander node, whoever comes there."
        : "Whoever has this place in the party as the script starts. They keep it if they leave on the way. Where there's no one, what they'd say or do is passed over.";
}

public partial record ScriptOp
{
    /// <summary>
    /// The op with the entities it means where it names them by a place (<see cref="Who"/>), or null where no one has one of the places: it then does nothing, and as a condition is 0. The
    /// same op where it names none.
    /// </summary>
    /// <param name="who">Who has a place, or null for no one.</param>
    public ScriptOp? With(Func<RecordId, RecordId?> who)
    {
        var isEmpty = false;
        var op = this switch
        {
            CameraAim { And: { } and } o when Who.Is(and) || o.Entity is { } first && Who.Is(first) => Two(o, and),
            CameraMove { Entity: { } e } o => At(e) is var x && x == e ? o : o with { Entity = x },
            CameraFollow o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ActorSpawn o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ActorFace o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ActorFade o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ActorLook { At: { } at } o when Who.Is(at) || Who.Is(o.Entity) => o with { Entity = At(o.Entity), At = At(at) },
            ActorExpress o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ActorLook o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            BattleAddEnemy o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            CheckMember o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            CheckStat o => At(o.Member) is var x && x == o.Member ? o : o with { Member = x },
            ActorWalkTo o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ActorRunTo o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ActorAnimate o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ActorHold o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            BodySize { Entity: { } e } o => At(e) is var x && x == e ? o : o with { Entity = x },
            ActorPutAway o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            ShopOpen o => At(o.Keeper) is var x && x == o.Keeper ? o : o with { Keeper = x },
            TrainingOpen o => At(o.Trainer) is var x && x == o.Trainer ? o : o with { Trainer = x },
            PartyAddMember o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            PartyRemoveMember o => At(o.Entity) is var x && x == o.Entity ? o : o with { Entity = x },
            PartyAddExperience { Member: { } e } o => At(e) is var x && x == e ? o : o with { Member = x },
            CharacterRaise { Entity: { } e } o => At(e) is var x && x == e ? o : o with { Entity = x },
            ScriptCall { About: { } e } o => At(e) is var x && x == e ? o : o with { About = x },
            TrackStart { About: { } e } o => At(e) is var x && x == e ? o : o with { About = x },
            Lua o when Named(o).Any() => o with
            {
                Reads = o.Reads is null ? null : [.. o.Reads.Select(At)],
                Writes = o.Writes is null ? null : [.. o.Writes.Select(At)],
                Args = o.Args?.ToDictionary(a => a.Key, a => RecordId.TryParse(a.Value, out var id) && Who.Is(id) ? At(id).ToString() : a.Value),
            },
            _ => this,
        };
        return isEmpty ? null : op;

        RecordId At(RecordId id)
        {
            if (!Who.Is(id))
                return id;
            var there = who(id);
            isEmpty |= there is null;
            return there ?? id;
        }

        // Of two that the camera's aimed at, one whose place no one has leaves the other.
        CameraAim Two(CameraAim o, RecordId and)
        {
            var (one, other) = (o.Entity is { } e ? Whoever(e) : null, Whoever(and));
            isEmpty |= other is null && one is null;
            return o.Entity is not null && one is null ? o with { Entity = other, And = null } : o with { Entity = one, And = other };
        }

        RecordId? Whoever(RecordId id) => Who.Is(id) ? who(id) : id;

        static IEnumerable<RecordId> Named(Lua o) => (o.Reads ?? []).Concat(o.Writes ?? [])
            .Concat((o.Args?.Values ?? []).Select(v => RecordId.TryParse(v, out var id) ? id : default)).Where(id => id != default && Who.Is(id));
    }

    /// <summary>The first place it names someone by, or null where it names none.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public RecordId? NamedByPlace
    {
        get
        {
            RecordId? found = null;
            With(id => found ??= id);
            return found;
        }
    }
}
