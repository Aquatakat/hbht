using System.Globalization;
using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>Something that one of a composed shot's cast can do.</summary>
/// <param name="Id">The request, or for a scene its animation.</param>
/// <param name="Name">What it's called.</param>
/// <param name="What">What it's for, in words.</param>
/// <param name="Length">How many ticks it plays for, or 0 for standing again.</param>
/// <param name="Mode">What's best after it, unless the author says otherwise.</param>
/// <param name="Goes">How far ahead it takes them over the ground, or back for less than nothing; null for one that's played on the spot.</param>
public sealed record ShotCueChoice(RecordId Id, string Name, string What, int Length, ShotCueMode Mode = ShotCueMode.Once, float? Goes = null);

/// <summary>What someone in a composed shot can do, for picking a cue by what it's for (docs/systems/editor.md#what-they-do).</summary>
public static class ShotCues
{
    /// <summary>What the engine asks each of its own requests for (docs/formats/actors.md), in the order that a scene's likeliest to want them.</summary>
    private static readonly (int Request, string What)[] Known =
    [
        (4, "talks, as in a conversation"), (6, "a gesture, as they talk"), (20, "another gesture"), (21, "another gesture"), (22, "another gesture"), (23, "another gesture"),
        (19, "uses something, as a potion"), (11, "opens a chest, or reaches down"), (10, "is healed or helped"), (5, "casts a spell"),
        (9, "falls, and stays down if it's held"), (7, "is struck"), (8, "gets out of a blow's way"),
        (12, "swings a weapon"), (13, "thrusts a weapon"), (14, "shoots a bow"), (15, "throws something"), (16, "bites"), (17, "breathes at someone"), (18, "attacks another way"),
        (25, "sneaks on the spot"), (2, "walks on the spot"), (3, "runs on the spot"),
    ];

    private const int Dying = 9;

    /// <summary>All that someone can do: what their actor has an animation for, or for a scene, its animations. Standing again comes last, as it ends what goes on.</summary>
    public static IReadOnlyList<ShotCueChoice> Of(PluginCatalog catalog, ShotCastLane lane)
    {
        var (plugins, actor) = (catalog.Plugins, lane.Actor);
        if (actor.Scene is not null)
            return [.. actor.Animations.Select(a => new ShotCueChoice(a, RecordNames.Of(catalog, a), "one of its animations", actor.LengthOf(new ShotCue(0, Animation: a)) ?? 0))];
        if (actor.Motion is null)
            return [];
        var ranks = Known.Select((k, i) => (k.Request, i)).ToDictionary(k => k.Request, k => k.i);
        var choices = new List<(int Rank, ShotCueChoice Choice)>();
        foreach (var id in plugins.IdsOf(RecordTypes.Request).OrderBy(r => r.ToString(), StringComparer.Ordinal))
        {
            var number = Requests.Number(id);
            if (actor.LengthOf(new ShotCue(0, id)) is not { } length)
                continue;
            if (number == 0)
            {
                choices.Add((int.MaxValue, new ShotCueChoice(id, "Stand again", "ends what goes on or is held", 0)));
                continue;
            }
            var known = ranks.TryGetValue(number, out var rank);
            // A mod's own come first of all, as it has them for something.
            choices.Add((known ? rank : -1, new ShotCueChoice(id, RecordNames.Of(catalog, id), known ? Known[rank].What : "", length, number == Dying ? ShotCueMode.Held : ShotCueMode.Once, actor.GoesBy(new ShotCue(0, id)))));
        }
        return [.. choices.OrderBy(c => c.Rank).Select(c => c.Choice)];
    }

    /// <summary>One in words, for a list: "0.8 s · talks, as in a conversation".</summary>
    public static string Says(ShotCueChoice choice) => string.Join(" · ", new[] { choice.Length > 0 ? string.Create(CultureInfo.InvariantCulture, $"{CinematicTimeline.Seconds(choice.Length)}") : "", choice.What, choice.Goes is { } goes ? $"goes {SaysWay(goes)}" : "" }.Where(w => w.Length > 0));

    /// <summary>How far something takes someone, in words: "0.8 back".</summary>
    public static string SaysWay(float goes) => MathF.Abs(goes) < 0.05f ? "out and back" : string.Create(CultureInfo.InvariantCulture, $"{MathF.Abs(goes):0.0#} {(goes < 0 ? "back" : "ahead")}");

    /// <summary>A view of someone from in front, for seeing what they'd do where the shot's camera doesn't show them: as they stand on a tick, and clear of what's behind the view.</summary>
    /// <param name="goes">How far ahead of them it takes them, all of which is to be in it.</param>
    public static ShotView InFront(ShotPlay play, string who, int tick, float goes = 0)
    {
        var actor = play.Cast.First(a => a.Key == who);
        var (at, pose) = (actor.AimAt(tick), actor.At(tick));
        var middle = Vector3.Lerp(pose.Feet, at, 0.6f) + new Vector3(pose.Heading.X, 0, pose.Heading.Y) * (goes / 2);
        var size = Math.Max(0.8f, Vector3.Distance(pose.Feet, at)) + MathF.Abs(goes) / 2;
        var far = size / 2 / MathF.Tan(ShotPlay.UsualFov / 2 * MathF.PI / 180) * 1.9f;
        var ahead = new Vector3(pose.Heading.X, 0, pose.Heading.Y);
        var side = new Vector3(ahead.Z, 0, -ahead.X);
        var best = (Worth: -1f, Room: far, Way: ahead);
        // From in front, a little to a side, or wherever there's most room.
        foreach (var way in new[] { ahead + side * 0.35f, ahead - side * 0.35f, ahead + side, ahead - side, side, -side, -ahead })
        {
            var to = Vector3.Normalize(way + new Vector3(0, 0.15f, 0));
            var room = Math.Min(far, (play.Stage.HitFrom(middle, to) ?? far + 1) - 0.15f);
            // What's between is seen from there though it wasn't from here, as a table's side is, that has only an outside.
            var worth = play.Stage.HitFrom(middle + to * room, -to) < room - 0.05f ? room / 4 : room;
            if (worth > best.Worth + 0.3f)
                best = (worth, room, to);
        }
        return new ShotView(middle + best.Way * Math.Max(0.5f, best.Room), middle, ShotPlay.UsualFov, 0);
    }
}
