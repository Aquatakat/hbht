using System.Globalization;
using HBHT.Core.Actors;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>What of one of a composed shot's cast something on their lane is.</summary>
public enum ShotCastPart
{
    /// <summary>They themselves.</summary>
    Member,

    /// <summary>A key of where they are or which way they face.</summary>
    Mark,

    /// <summary>An animation they play.</summary>
    Cue,

    /// <summary>What they hold.</summary>
    Hold,

    /// <summary>Of the camera, not of anyone: the move it goes by in place of its keys.</summary>
    Move,

    /// <summary>Of a shot, not of anyone: its dissolving in from the one before.</summary>
    Dissolve,

    /// <summary>Of the weather, not of anyone: a stroke of lightning.</summary>
    Lightning,
}

/// <summary>Why a cue doesn't play as it says.</summary>
public enum ShotCueFault
{
    None,

    /// <summary>It's after the shot's last picture.</summary>
    Past,

    /// <summary>They've no such animation.</summary>
    Lacks,

    /// <summary>The next begins before it's over.</summary>
    Short,

    /// <summary>They're on the way somewhere while it plays, so they glide.</summary>
    OnTheWay,

    /// <summary>It carries them as the time of a mark they were to be at comes, so they don't get there.</summary>
    Misses,
}

/// <summary>A key of where someone is, as their lane has it.</summary>
/// <param name="Walk">The way they come to it on foot, or null for none.</param>
/// <param name="IsPast">Whether it's after the shot's last picture.</param>
/// <param name="Missed">The tick of the cue that carries them as they were to be there, so that they aren't, or null.</param>
public sealed record ShotMark(ShotPathKey Key, ShotWalk? Walk, bool IsPast, int? Missed = null)
{
    public int Tick => Key.Tick;
}

/// <summary>A cue, as their lane has it.</summary>
/// <param name="Length">How many ticks it plays for, once through: 0 for standing again, or null for one they haven't got.</param>
/// <param name="End">The tick it's over by, or where the next takes over.</param>
/// <param name="By">What's in its way: the tick of the next cue, of the mark they set off from, or of the one they miss.</param>
/// <param name="Carry">Where it takes them, or null where it's played on the spot.</param>
public sealed record ShotCueBar(ShotCue Cue, int? Length, int End, ShotCueFault Fault, int? By = null, ShotCarry? Carry = null)
{
    public int Tick => Cue.Tick;
}

/// <summary>What they hold from a tick to another.</summary>
public sealed record ShotHoldBar(ShotHold Hold, int End, bool IsPast)
{
    public int Tick => Hold.Tick;
}

/// <summary>One of a composed shot's cast as a lane of its cinematic's timeline.</summary>
public sealed class ShotCastLane
{
    internal ShotCastLane(ShotActor actor, int last)
    {
        (Actor, Last) = (actor, last);
        var walks = Walks = actor.Walks;
        var carries = actor.Carries(last);
        var path = actor.Member.Path.OrderBy(k => k.Tick).ToList();
        Marks = [.. path.Select(k => new ShotMark(k, walks.FirstOrDefault(w => w.To == k.Tick && w.Goal == k.Tick && k.Position is not null), k.Tick > last, MissedBy(k)))];
        var cues = (actor.Member.Cues ?? []).OrderBy(c => c.Tick).ToList();
        Cues = [.. cues.Select((c, i) => BarOf(c, i + 1 < cues.Count ? cues[i + 1].Tick : null))];
        var holds = (actor.Member.Holds ?? []).OrderBy(h => h.Tick).ToList();
        Holds = [.. holds.Select((h, i) => new ShotHoldBar(h, Math.Max(h.Tick + 1, i + 1 < holds.Count ? holds[i + 1].Tick : last + 1), h.Tick > last))];

        // They don't get to a mark that's somewhere else than the one before if they're being carried as its time comes.
        int? MissedBy(ShotPathKey key) => key is { Position: { } at, Cut: false } && actor.OnFoot && path.LastOrDefault(k => k.Tick < key.Tick && k.Position is not null)?.Position is { } from
            && ShotActor.IsApart(from, at) && carries.FirstOrDefault(c => c.From < key.Tick && key.Tick <= c.To && !walks.Any(w => w.To == key.Tick)) is { } by ? by.From : null;

        ShotCueBar BarOf(ShotCue cue, int? next)
        {
            var bar = PlainBarOf(cue, next);
            if (carries.FirstOrDefault(c => c.From == cue.Tick) is not { } carry)
                return bar;
            // What carries them stops them walking till it's over. One that's held after goes on over a walk as any does.
            if (bar.Fault == ShotCueFault.OnTheWay)
                bar = cue.Mode == ShotCueMode.Held && walks.FirstOrDefault(w => w.From >= carry.To && w.From < bar.End) is { } walk ? bar with { By = walk.From } : 
                    next < cue.Tick + bar.Length && cue.Mode != ShotCueMode.Repeated ? bar with { Fault = ShotCueFault.Short, By = next } : bar with { Fault = ShotCueFault.None, By = null };
            if (Marks.FirstOrDefault(m => m.Missed == cue.Tick) is { } mark)
                bar = bar with { Fault = ShotCueFault.Misses, By = mark.Tick };
            // Over and over, it's over once they've somewhere to go.
            return bar with { Carry = carry, End = cue.Mode == ShotCueMode.Repeated && carry.HoldsUp ? Math.Min(bar.End, Math.Max(cue.Tick + 1, carry.To + 1)) : bar.End };
        }

        ShotCueBar PlainBarOf(ShotCue cue, int? next)
        {
            var length = actor.LengthOf(cue);
            // Standing again is a moment, as they stand till something else anyway.
            var goesOn = cue.Mode != ShotCueMode.Once && length > 0;
            var end = Math.Max(cue.Tick + 1, Math.Min(Math.Min(next ?? int.MaxValue, Math.Max(last, cue.Tick) + 1), goesOn ? int.MaxValue : cue.Tick + (length ?? 0)));
            if (length is null && actor.IsThere)
                return new ShotCueBar(cue, length, end, ShotCueFault.Lacks);
            if (cue.Tick > last)
                return new ShotCueBar(cue, length, end, ShotCueFault.Past);
            if (length > 0 && walks.FirstOrDefault(w => w.From < end && w.To > cue.Tick) is { } walk)
                return new ShotCueBar(cue, length, end, ShotCueFault.OnTheWay, walk.From);
            return next < cue.Tick + length && cue.Mode != ShotCueMode.Repeated ? new ShotCueBar(cue, length, end, ShotCueFault.Short, next) : new ShotCueBar(cue, length, end, ShotCueFault.None);
        }
    }

    internal ShotActor Actor { get; }

    /// <summary>The tick of the shot's last picture.</summary>
    public int Last { get; }

    public ShotMember Member => Actor.Member;

    public string Key => Actor.Key;

    /// <summary>Whether they're there with the party as it is: not where it's a place that no one has.</summary>
    public bool IsThere => Actor.IsThere;

    /// <summary>Whether they go over the ground.</summary>
    public bool OnFoot => Actor.OnFoot;

    public IReadOnlyList<ShotMark> Marks { get; }

    /// <summary>The ways they walk, those that something carries them off among them.</summary>
    public IReadOnlyList<ShotWalk> Walks { get; }

    public IReadOnlyList<ShotCueBar> Cues { get; }

    public IReadOnlyList<ShotHoldBar> Holds { get; }

    /// <summary>Whether something they might do would carry them.</summary>
    public bool IsCarriedBy(ShotCue cue) => Actor.GoesBy(cue) is not null;

    /// <summary>The ticks that one of its lists has keys at, in order.</summary>
    public IReadOnlyList<int> TicksOf(ShotCastPart part) => part switch
    {
        ShotCastPart.Mark => [.. Marks.Select(m => m.Tick)],
        ShotCastPart.Cue => [.. Cues.Select(c => c.Tick)],
        ShotCastPart.Hold => [.. Holds.Select(h => h.Tick)],
        _ => [],
    };

    /// <summary>What there is on it, in order, for going from one to the next.</summary>
    public IEnumerable<(ShotCastPart Part, int Tick)> All => new[] { ShotCastPart.Mark, ShotCastPart.Cue, ShotCastPart.Hold }.SelectMany(p => TicksOf(p).Select(t => (p, t))).OrderBy(k => k.t).ThenBy(k => k.p);

    public ShotMark? Mark(int tick) => Marks.FirstOrDefault(m => m.Tick == tick);

    public ShotCueBar? Cue(int tick) => Cues.FirstOrDefault(c => c.Tick == tick);

    public ShotHoldBar? Hold(int tick) => Holds.FirstOrDefault(h => h.Tick == tick);

    /// <summary>The nearest tick to one that nothing else on the same list has (<see cref="ShotKeys.Free(IEnumerable{int}, int, int, int)"/>).</summary>
    public int Free(ShotCastPart part, int tick, int moved) => ShotKeys.Free(TicksOf(part), Last, tick, moved);

    /// <summary>Where something on it goes that's moved on or back by so many ticks (<see cref="ShotKeys.Nudged(IReadOnlyList{int}, int, int, int)"/>).</summary>
    public int Nudged(ShotCastPart part, int tick, int by) => ShotKeys.Nudged(TicksOf(part), Last, tick, by);

    /// <summary>
    /// The mark that has them where they are on a tick, which is what's moved by moving them there: the last they've come to, or while they're on their way, the one they're going to. Null where none says a place.
    /// </summary>
    public ShotMark? MarkAt(int tick) => Marks.FirstOrDefault(m => m.Key.Position is not null && m.Missed is null && m.Tick >= tick && Walks.Any(w => w.Goal == m.Tick && w.From < tick)) ?? Marks.LastOrDefault(m => m.Key.Position is not null && m.Tick <= Math.Max(tick, 0))
        ?? Marks.FirstOrDefault(m => m.Key.Position is not null);

    /// <summary>
    /// The marks that go with one that's moved, itself among them: those before and after it that have them stay in the one place, as someone who waits before they set off is there by two.
    /// </summary>
    public IReadOnlyList<int> StandsBy(int tick)
    {
        var places = Marks.Where(m => m.Key.Position is not null).ToList();
        var at = places.FindIndex(m => m.Tick == tick);
        if (at < 0)
            return [];
        var (from, to) = (at, at);
        while (from > 0 && places[from - 1].Key.Position == places[at].Key.Position)
            from--;
        while (to + 1 < places.Count && places[to + 1].Key.Position == places[at].Key.Position)
            to++;
        return [.. places[from..(to + 1)].Select(m => m.Tick)];
    }

    /// <summary>What there is to say of something on it, and whether something's wrong.</summary>
    /// <param name="name">What they're called.</param>
    /// <param name="nameOf">What a request, an animation or an item is called.</param>
    public (string Text, bool IsWrong) Says(ShotCastPart part, int tick, string name, Func<RecordId, string> nameOf)
    {
        var at = CinematicTimeline.Seconds(tick);
        var past = $" The shot is over by then: it's {CinematicTimeline.Seconds(tick - Last)} after its last picture.";
        switch (part)
        {
            case ShotCastPart.Mark when Mark(tick) is { } mark:
                var says = $"{name} at {at}: {(mark.Key.Position is null ? "turns" : mark.Key.Cut ? "is there at once" : mark.Walk is null ? Marks.FirstOrDefault(m => m.Key.Position is not null) == mark || OnFoot ? "is there" : "comes to it" : "gets there")}"
                    + $"{(mark.Key is { Position: not null, Facing: not null } ? ", and turns to face a way" : "")}.";
                if (mark.Missed is { } by)
                    return ($"{name} doesn't get to their mark at {at}: what they do at {CinematicTimeline.Seconds(by)} carries them then. Move one or the other.{(mark.IsPast ? past : "")}", true);
                return ($"{says}{(mark.Walk is { } walk ? $" {walk.Says(name)}" : "")}{(mark.IsPast ? past : "")}", mark.IsPast || mark.Walk is { Fit: not ShotPace.Own });
            case ShotCastPart.Cue when Cue(tick) is { } cue:
                var what = (cue.Cue.Request ?? cue.Cue.Animation) is { } id ? nameOf(id) : "nothing";
                if (cue.Length == 0)
                    return ($"{name} stands again at {at}, or walks on.{(cue.Fault == ShotCueFault.Past ? past : "")}", cue.Fault == ShotCueFault.Past);
                var plays = $"{name} at {at}: {what}, {(cue.Length is { } length ? CinematicTimeline.Seconds(length) : "")}{cue.Cue.Mode switch { ShotCueMode.Repeated => ", over and over", ShotCueMode.Held => ", and stays as it ends", _ => "" }}.{(cue is { Fault: ShotCueFault.None, Cue.Mode: not ShotCueMode.Repeated } && cue.Tick + cue.Length - Last - 1 is > 0 and var more ? $" The shot ends {CinematicTimeline.Seconds(more)} before it's over." : "")}{(cue.Carry is { } carry ? SaysCarried(carry) : "")}";
                return cue.Fault switch
                {
                    ShotCueFault.Lacks => ($"{name} at {at}: {what}, which {name} has no animation for, so nothing's seen of it.", true),
                    ShotCueFault.Past => (plays + past, true),
                    ShotCueFault.Short => ($"{plays} The next begins at {CinematicTimeline.Seconds(cue.By!.Value)}, {CinematicTimeline.Seconds(cue.Tick + cue.Length!.Value - cue.By.Value)} before it's over.", true),
                    ShotCueFault.OnTheWay => (cue.By <= cue.Tick ? $"{plays} {name} is on the way somewhere by then, and glides along till it's over." : $"{plays} It goes on over the walk that begins at {CinematicTimeline.Seconds(cue.By!.Value)}, so {name} glides along till it's over.", true),
                    ShotCueFault.Misses => ($"{plays} So {name} doesn't get to the mark at {CinematicTimeline.Seconds(cue.By!.Value)}.", true),
                    _ => (plays, false),
                };

                string SaysCarried(ShotCarry carry) => $" It takes {name} {ShotCues.SaysWay(carry.Goes)}{(cue.Cue.Mode == ShotCueMode.Repeated ? " by the end" : "")}{(cue.Fault == ShotCueFault.Misses ? "" : carry.BreaksOff ? ", stopping on the way, to go on from there" : carry.HoldsUp ? ", before setting off" : "")}.";
            case ShotCastPart.Hold when Hold(tick) is { } hold:
                return ($"{(hold.Hold.Item is { } item ? $"{name} holds {nameOf(item)}{(hold.Hold.Scale is { } scale and not 1 ? $", at {scale:0.##} times its size," : "")} from {at}" : $"{name} puts away what they had at {at}")}.{(hold.IsPast ? past : "")}", hold.IsPast);
            default:
                return (IsThere ? "" : $"{name} isn't in this party, so no one's seen there.", !IsThere);
        }
    }
}

/// <summary>
/// A composed shot's cast as lanes of its cinematic's timeline (docs/systems/editor.md#a-composed-shots-cast), one for each: where they are and when, the ways they walk between, what they do and for how long, and what they
/// hold. It needs no stage, so it's there before the shot has been made, and while something's dragged only who that changes is worked out again.
/// </summary>
public sealed class ShotCast
{
    /// <param name="shot">Which of the cinematic's shots it is.</param>
    /// <param name="last">The tick of its last picture there.</param>
    /// <param name="party">Who has the places in the party.</param>
    /// <param name="assets">Where the actors' scenes are read from: what they were read from last, while no file has changed.</param>
    /// <param name="before">The lanes as they were, for those whom nothing has changed.</param>
    public ShotCast(PluginSet plugins, ShotRecord record, int shot, int last, ScriptCast party, PluginSet? assets = null, ShotCast? before = null)
    {
        (Record, Shot, Last, _party, _assets) = (record, shot, last, party, assets ?? plugins);
        var isLike = before is not null && before._party == party && before._assets == _assets;
        Lanes = [.. record.Cast.Select((m, i) =>
        {
            var was = isLike ? before!.Lanes.FirstOrDefault(l => l.Key == m.Key && IsSame(l.Member, m)) : null;
            return was is not null && was.Last == last ? was : new ShotCastLane(was?.Actor ?? new ShotActor(plugins, m, party, _ => null, default, ShotPlay.SeedOf(i), _assets), last);
        })];
    }

    private readonly ScriptCast _party;
    private readonly PluginSet _assets;

    public ShotRecord Record { get; }

    /// <summary>Which of the cinematic's shots it is.</summary>
    public int Shot { get; }

    /// <summary>The tick of its last picture.</summary>
    public int Last { get; }

    /// <summary>One for each of the cast, in the record's order.</summary>
    public IReadOnlyList<ShotCastLane> Lanes { get; }

    /// <summary>What else is moved as someone's mark is: where they stay in the one place all of the marks that have them there, and the same of whoever goes with them, by the mark they're at on its tick or on the way to.</summary>
    public IReadOnlyList<(string Who, int Tick)> MovedWith(string who, int tick, IEnumerable<string> others) =>
        [.. others.Where(o => o != who).Prepend(who).Select(w => (Lane: Of(w), Tick: w == who ? tick : Of(w)?.MarkAt(tick)?.Tick)).Where(m => m is { Lane: not null, Tick: not null })
            .SelectMany(m => m.Lane!.StandsBy(m.Tick!.Value).Select(t => (m.Lane.Key, t))).Where(m => m != (who, tick))];

    public ShotCastLane? Of(string? who) => Lanes.FirstOrDefault(l => l.Key == who);

    /// <summary>
    /// What one of a cast is called where it's shown: whoever it is, while the shot's own name for them is one made of that and no one else is the same, and otherwise that name.
    /// </summary>
    public static string NameOf(PluginCatalog catalog, IReadOnlyList<ShotMember> cast, string key)
    {
        var its = key[(key.IndexOf(':', StringComparison.Ordinal) + 1)..];
        if (cast.FirstOrDefault(m => m.Key == key) is not { Entity: { } entity } || cast.Count(m => m.Entity == entity) > 1)
            return its;
        var name = RecordNames.Of(catalog, entity);
        return its == ShotEdits.KeyOf(catalog, entity) ? name : its;
    }

    /// <summary>Reads what an actor or a scene does, for whoever is to have it in a cast: it's kept, and it can be on another thread.</summary>
    public static void Warm(PluginSet plugins, RecordId look)
    {
        if ((look.Type == RecordTypes.Actor ? plugins.TryGet<ActorRecord>(look)?.Scene : look) is { } scene)
            ActorScenes.Of(plugins).Get(scene);
    }

    /// <summary>Whether two of a cast are the same in all that they say.</summary>
    public static bool IsSame(ShotMember a, ShotMember b) => ReferenceEquals(a, b) || a.Key == b.Key && a.Entity == b.Entity && a.Model == b.Model && a.Scale == b.Scale && a.Flies == b.Flies && a.Silent == b.Silent && a.Path.SequenceEqual(b.Path)
        && (a.Cues ?? []).SequenceEqual(b.Cues ?? []) && (a.Holds ?? []).SequenceEqual(b.Holds ?? []) && (a.Looks ?? []).SequenceEqual(b.Looks ?? []) && (a.Expressions ?? []).SequenceEqual(b.Expressions ?? []);

    /// <summary>The ticks that the camera is aimed at someone from, in words: "1.0 s and 3.5 s"; or null for none.</summary>
    public static string? AimedAt(ShotCamera camera, string who)
    {
        var at = camera.Path.Where(k => k.AimAt == who).Select(k => CinematicTimeline.Seconds(k.Tick)).ToList();
        return at.Count switch { 0 => null, 1 => at[0], _ => string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", at.SkipLast(1))} and {at[^1]}") };
    }
}
