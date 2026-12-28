using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>How a camera comes to a key.</summary>
public enum ShotKeyWay
{
    /// <summary>Gently, setting off and coming to rest.</summary>
    Eased,

    /// <summary>In a straight line at one speed, with no easing.</summary>
    Even,

    /// <summary>At once.</summary>
    Cut,
}

/// <summary>Why a key doesn't do what it says.</summary>
public enum ShotKeyFault
{
    None,

    /// <summary>It's after the shot's last picture, so the camera never comes to it.</summary>
    Past,

    /// <summary>It's aimed at someone who isn't there, so the camera goes by the keys about it.</summary>
    PassedOver,

    /// <summary>It's aimed at someone the cast doesn't have.</summary>
    Unknown,
}

/// <summary>A key of a composed shot's camera, as its lane has it.</summary>
/// <param name="Way">How the camera comes to it from the one before, which means nothing for the first.</param>
/// <param name="IsFirst">Whether nothing leads up to it, as it's the first the camera goes by.</param>
public sealed record ShotKeyMark(ShotCameraKey Key, ShotKeyWay Way, bool IsFirst, ShotKeyFault Fault)
{
    public int Tick => Key.Tick;
}

/// <summary>A move that a composed shot's camera goes by in place of its keys, as its lane has it.</summary>
/// <param name="Start">The tick of the shot it begins on, which may be before its first picture.</param>
/// <param name="Length">How many ticks it lasts, or 0 for one that can't be read.</param>
public sealed record ShotMoveMark(RecordId Id, int Start, int Length)
{
    /// <summary>The tick it's come to its end on.</summary>
    public int End => Start + Math.Max(1, Length) - 1;

    /// <summary>What there is to say of it: its name, how long it is, and how that goes with the shot.</summary>
    /// <param name="last">The tick of the shot's last picture.</param>
    public string Says(int last) => Length == 0 ? $"{Id} can't be read, so the camera has nothing to go by: Problems says why."
        : $"{ShotEdits.NameOf(Id)}, a move of {CinematicTimeline.Seconds(Length)} from Blender{(Start > last ? $", begins {CinematicTimeline.Seconds(Start - last)} after the shot's last picture, so the camera only stands where it begins." : ShotEdits.Fits(Start, Length, last) is { } fits ? $". {fits}" : ".")}";
}

/// <summary>
/// A composed shot's camera as a lane of its cinematic's timeline (docs/systems/editor.md#a-composed-shots-camera): its keys, how it comes to each, and which of them do nothing.
/// </summary>
/// <remarks>A shot's pictures are its ticks 1 to <see cref="Last"/>, so a key at 0 or before is where the first of them is come to from.</remarks>
public sealed class ShotKeys
{
    /// <param name="shot">Which of the cinematic's shots it is.</param>
    /// <param name="last">The tick of its last picture there.</param>
    /// <param name="isThere">Whether one of the cast is there, by their key, as a companion may not be.</param>
    /// <param name="move">The move its camera names, or null for none, or for one that can't be read.</param>
    public ShotKeys(ShotRecord record, int shot, int last, Func<string, bool> isThere, CameraMove? move = null)
    {
        (Record, Shot, Last) = (record, shot, last);
        if (record.Camera.Move is { } id)
        {
            Move = new ShotMoveMark(id, record.Camera.MoveStart ?? move?.Begins ?? 1, move?.Length ?? 0);
            return;
        }
        var keys = record.Camera.Path.OrderBy(k => k.Tick).ToList();
        var followed = ShotPlay.FollowedOf(keys, who => record.Cast.All(m => m.Key != who) || isThere(who));
        Marks = [.. keys.Select(k => new ShotKeyMark(k, WayOf(k), k == followed.FirstOrDefault(), k.AimAt is { } who && record.Cast.All(m => m.Key != who) ? ShotKeyFault.Unknown
            : !followed.Contains(k) ? ShotKeyFault.PassedOver : k.Tick > last ? ShotKeyFault.Past : ShotKeyFault.None))];
    }

    public ShotRecord Record { get; }

    /// <summary>Which of the cinematic's shots it is.</summary>
    public int Shot { get; }

    /// <summary>The tick of its last picture.</summary>
    public int Last { get; }

    /// <summary>The move it goes by, or null where it goes by its keys.</summary>
    public ShotMoveMark? Move { get; }

    /// <summary>Its keys, in order; none while it goes by a move, as they wait till that's gone.</summary>
    public IReadOnlyList<ShotKeyMark> Marks { get; } = [];

    public ShotKeyMark? At(int tick) => Marks.FirstOrDefault(m => m.Tick == tick);

    /// <summary>The key before a tick, or after it, or null for none.</summary>
    public ShotKeyMark? Beside(int tick, int way) => way < 0 ? Marks.LastOrDefault(m => m.Tick < tick) : Marks.FirstOrDefault(m => m.Tick > tick);

    /// <summary>The key that's at a tick that's shown: on it, or for the first picture, where the shot starts, which no picture shows.</summary>
    public static ShotCameraKey? KeyAt(IReadOnlyList<ShotCameraKey> keys, int tick) => keys.FirstOrDefault(k => k.Tick == tick) ?? (tick == 1 ? keys.FirstOrDefault(k => k.Tick == 0) : null);

    /// <summary>The nearest tick to one that no other key has, of the shot's pictures; the earlier of two.</summary>
    /// <param name="moved">The key that's to go there, whose own is free.</param>
    public int Free(int tick, int moved) => Free(Marks.Select(m => m.Tick), Last, tick, moved);

    /// <summary>The nearest tick to one that no other key of a list has, of a shot's pictures; the earlier of two.</summary>
    /// <param name="ticks">Those of the list, the one that's moved among them.</param>
    /// <param name="last">The tick of the shot's last picture.</param>
    public static int Free(IEnumerable<int> ticks, int last, int tick, int moved)
    {
        var taken = ticks.Where(t => t != moved).ToHashSet();
        // Where the first picture is taken by a key at 0, which it's as good as.
        if (taken.Contains(0))
            taken.Add(1);
        var most = Math.Max(1, last);
        tick = Math.Clamp(tick, 1, most);
        for (var off = 0; off <= most; off++)
        {
            if (tick - off >= 1 && !taken.Contains(tick - off))
                return tick - off;
            if (tick + off <= most && !taken.Contains(tick + off))
                return tick + off;
        }
        return moved;
    }

    /// <summary>Where a key goes that's moved on by so many ticks, or back for less than nothing: past any that are in its way, and no further than the shot's pictures.</summary>
    public int Nudged(int tick, int by) => Nudged([.. Marks.Select(m => m.Tick)], Last, tick, by);

    /// <summary>The same for a key of any list.</summary>
    public static int Nudged(IReadOnlyList<int> ticks, int last, int tick, int by)
    {
        var to = Free(ticks, last, tick + by, tick);
        // Beside one that's in its way it's no further on, so on past that.
        for (var more = tick + by + Math.Sign(by); Math.Sign(to - tick) != Math.Sign(by) && more >= 1 && more <= last; more += Math.Sign(by))
            to = Free(ticks, last, more, tick);
        return Math.Sign(to - tick) == Math.Sign(by) || tick > last || tick < 1 ? to : tick;
    }

    public static ShotKeyWay WayOf(ShotCameraKey key) => key.Cut ? ShotKeyWay.Cut : key.Easing == ShotEasing.None ? ShotKeyWay.Even : ShotKeyWay.Eased;

    /// <summary>What a key says, in words: "place, aimed at Oriana, lens 30°".</summary>
    /// <param name="nameOf">What one of the cast is called, by their key.</param>
    public static string Says(ShotCameraKey key, Func<string, string> nameOf)
    {
        List<string> says = [];
        if (key.Position is not null)
            says.Add("place");
        if (key.AimAt is { } who)
            says.Add($"aimed at {nameOf(who)}");
        else if (key.Aim is not null)
            says.Add("aimed at a spot");
        if (key.Fov is { } fov)
            says.Add(string.Create(CultureInfo.InvariantCulture, $"lens {fov:0.#}°"));
        if (key.Roll is { } roll)
            says.Add(string.Create(CultureInfo.InvariantCulture, $"lean {roll:0.#}°"));
        return says.Count == 0 ? "nothing" : string.Join(", ", says);
    }

    /// <summary>Why a key does nothing, in words, or null for one that does.</summary>
    public string? Why(int tick, Func<string, string> nameOf) => At(tick) is not { } mark ? null : mark.Fault switch
    {
        ShotKeyFault.Past => $"The camera never comes to it: it's {CinematicTimeline.Seconds(mark.Tick - Last)} after the shot's last picture. What leads up to it is still seen.",
        ShotKeyFault.PassedOver => $"It's passed over, as it's aimed at {nameOf(mark.Key.AimAt!)}, who isn't there in this party. The camera goes by the keys about it.",
        ShotKeyFault.Unknown => $"It's aimed at “{mark.Key.AimAt}”, and there's no one of that name in the cast.",
        _ => null,
    };
}
