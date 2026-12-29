using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>The fingers of one hand: every joint under it that bends with them, each after what it's under.</summary>
/// <param name="Hand">The transform that's the hand.</param>
public sealed record HandFingers(bool IsRight, int Hand, IReadOnlyList<SceneJoint> Joints)
{
    /// <summary>The joints' nodes in the scene.</summary>
    public IReadOnlySet<string> Nodes { get; } = Joints.Select(j => SceneNames.Transform(j.Transform)).ToHashSet();
}

/// <summary>
/// The fingers of a model of a mod's own (docs/formats/actors.md#grips), which are what's under the bones that are its hands. The game's own models have none, their hands being all of one piece.
/// </summary>
internal sealed class SceneFingers
{
    // How far a closed finger bends at each of its joints from the knuckle on, and a thumb, in degrees.
    private static readonly float[] Bends = [62, 75, 50], Folds = [12, 30, 40];

    private readonly SceneJoints _joints;
    private readonly Dictionary<int, Matrix4x4> _rest = [];

    private SceneFingers(SceneJoints joints) => _joints = joints;

    /// <summary>The right hand's and the left's, or null for one that has none that can be told.</summary>
    public HandFingers? Right { get; private init; }

    public HandFingers? Left { get; private init; }

    public IEnumerable<HandFingers> Hands => new[] { Right, Left }.OfType<HandFingers>();

    /// <param name="actor">Whose model it is, whose record may say which part is a hand, or null for the model alone.</param>
    public static SceneFingers? Of(SceneJoints joints, ActorRecord? actor = null)
    {
        if (!joints.HasBones)
            return null;
        // What holds things doesn't bend with the fingers, nor does what that's on.
        var holds = Enumerable.Range(0, SceneSkeleton.Locators).Select(l => joints.Hands.Marked(l)?.Transform)
            .Concat([Said(true)?.Transform, Said(false)?.Transform]).OfType<int>().SelectMany(t => Line(joints, t)).ToHashSet();
        var found = new SceneFingers(joints) { Right = Find(true), Left = Find(false) };
        return found.Right is null && found.Left is null ? null : found;

        SceneJoint? Said(bool isRight) => (isRight ? actor?.Hands?.Right : actor?.Hands?.Left)?.Joint is { } name ? joints.Named(name) : null;

        // By its record's word, by its name, and else by where it's marked to hold something, which may be an empty on it.
        HandFingers? Find(bool isRight)
        {
            var locator = isRight ? SceneHands.Right : SceneHands.Left;
            var named = joints.All.Values.Where(j => j.Bone is { } bone && ModelWords.Places(bone, isEmpty: false).Contains(locator)).OrderBy(j => Line(joints, j.Transform).Count()).FirstOrDefault();
            foreach (var hand in new[] { Said(isRight)?.Transform, named?.Transform, joints.Hands.Marked(locator)?.Transform }.OfType<int>().SelectMany(t => Line(joints, t).Take(2)))
            {
                var under = joints.All.Values.Where(j => j.Transform != hand && !holds.Contains(j.Transform) && Line(joints, j.Transform).Contains(hand)).ToList();
                if (under.Any(IsFinger))
                    under = [.. under.Where(IsFinger)];
                // One that isn't an arm, by how the rest are named.
                if (under.Count > 0 && !under.Any(j => ModelWords.Places(j.Name, isEmpty: false).Count > 0))
                    return new HandFingers(isRight, hand, [.. under.OrderBy(j => Line(joints, j.Transform).Count())]);
            }
            return null;
        }

        static bool IsFinger(SceneJoint joint) => ModelWords.IsFinger(joint.Name);
    }

    /// <summary>A transform and those it's under, itself first.</summary>
    internal static IEnumerable<int> Line(SceneJoints joints, int transform)
    {
        for (int? t = transform; t is { } at && joints.All.TryGetValue(at, out var joint); t = joint.Parent)
            yield return at;
    }

    /// <summary>The hand that's closed on what's held on a transform: the one that's on, or is itself, or for a shield on a forearm the one at its end. Null for what's in no hand.</summary>
    public HandFingers? On(int transform) => Hands.FirstOrDefault(h => Line(_joints, transform).Contains(h.Hand)) ?? (Hands.Where(h => Line(_joints, h.Hand).Contains(transform)).ToList() is [var only] ? only : null);

    // ---- A closed hand -------------------------------------------------------------------------------------------------

    /// <summary>A finger's joints from the knuckle on, each with the way to the next as the model rests, or for the last the way it came.</summary>
    private sealed record Finger(IReadOnlyList<(SceneJoint Joint, Vector3 Way)> Bones, bool IsThumb);

    private Matrix4x4 At(int transform)
    {
        if (_rest.TryGetValue(transform, out var known))
            return known;
        var joint = _joints.All[transform];
        return _rest[transform] = Matrix4x4.CreateScale(joint.Scale) * Matrix4x4.CreateFromQuaternion(joint.Rotation) * Matrix4x4.CreateTranslation(joint.Place) * (joint.Parent is { } parent ? At(parent) : Matrix4x4.Identity);
    }

    /// <summary>A hand's fingers, which way they go, which way is from the least of them to the first, and which way the palm faces, or null where that can't be told: it takes a thumb and two others by name.</summary>
    private (IReadOnlyList<Finger> Fingers, Vector3 Along, Vector3 Across, Vector3 Palm)? Shape(HandFingers hand)
    {
        var isIn = hand.Joints.Select(j => j.Transform).ToHashSet();
        var fingers = new List<Finger>();
        var knuckles = new Dictionary<string, Vector3>();
        foreach (var first in hand.Joints.Where(j => !IsPalm(j) && (j.Parent is not { } p || !isIn.Contains(p) || IsPalm(_joints.All[p]))))
        {
            var line = new List<SceneJoint>();
            for (var at = first; at is not null; at = hand.Joints.FirstOrDefault(j => j.Parent == at.Transform))
                line.Add(at);
            var places = line.Select(j => At(j.Transform).Translation).ToList();
            var bones = new List<(SceneJoint, Vector3)>();
            for (var i = 0; i < line.Count; i++)
            {
                var way = i + 1 < line.Count ? places[i + 1] - places[i] : bones.Count > 0 ? bones[^1].Item2 : places[i] - At(hand.Hand).Translation;
                bones.Add((line[i], way.LengthSquared() > 0 ? Vector3.Normalize(way) : Vector3.Zero));
            }
            var words = ModelWords.Of(first.Name);
            var kind = words.FirstOrDefault(w => w is "thumb" or "index" or "middle" or "ring" or "little" or "pinky" or "pinkie");
            fingers.Add(new Finger(bones, kind == "thumb"));
            if (kind is not null)
                knuckles.TryAdd(kind is "pinky" or "pinkie" ? "little" : kind, places[0]);
        }
        string[] order = ["index", "middle", "ring", "little"];
        var there = order.Where(knuckles.ContainsKey).ToList();
        if (!knuckles.ContainsKey("thumb") || there.Count < 2)
            return null;
        var along = there.Aggregate(Vector3.Zero, (sum, f) => sum + knuckles[f]) / there.Count - At(hand.Hand).Translation;
        var across = knuckles[there[0]] - knuckles[there[^1]];
        if (along.LengthSquared() == 0 || across.LengthSquared() == 0)
            return null;
        along = Vector3.Normalize(along);
        across -= along * Vector3.Dot(across, along);
        if (across.LengthSquared() < 1e-12f)
            return null;
        across = Vector3.Normalize(across);
        // Which way a palm faces goes by which hand it is, whichever way that was drawn.
        return (fingers, along, across, hand.IsRight ? Vector3.Cross(across, along) : Vector3.Cross(along, across));

        static bool IsPalm(SceneJoint joint) => ModelWords.Of(joint.Name).Any(w => w is "palm" or "metacarpal" or "carpal");
    }

    /// <summary>How each joint is turned in a closed hand, in what it's under, or null where the hand can't be closed for want of knowing which way.</summary>
    public IReadOnlyDictionary<string, Quaternion>? Close(HandFingers hand)
    {
        if (Shape(hand) is not var (fingers, along, across, palm))
            return null;
        var turns = new Dictionary<string, Quaternion>();
        foreach (var finger in fingers)
        {
            // A thumb goes over the fingers, and a finger round to the palm.
            var way = finger.Bones[0].Way;
            var to = Vector3.Normalize(finger.IsThumb ? palm * 0.6f - across : palm);
            var about = Vector3.Cross(finger.IsThumb ? way : along, to);
            if (about.LengthSquared() < 1e-6f)
                continue;
            about = Vector3.Normalize(about);
            var (bends, before) = (finger.IsThumb ? Folds : Bends, finger.IsThumb ? way : along);
            for (var i = 0; i < Math.Min(bends.Length, finger.Bones.Count); i++)
            {
                var (joint, its) = finger.Bones[i];
                // As it's drawn it may be bent some of the way already.
                var bent = MathF.Atan2(Vector3.Dot(Vector3.Cross(before, its), about), Vector3.Dot(before, its));
                before = its;
                var by = MathF.Max(0, bends[i] * MathF.PI / 180 - bent);
                turns[SceneNames.Transform(joint.Transform)] = Bent(joint, Quaternion.CreateFromAxisAngle(about, by));
            }
        }
        return turns;
    }

    /// <summary>A joint's turn in what it's under, with one more in the scene's space as it rests.</summary>
    private Quaternion Bent(SceneJoint joint, Quaternion by)
    {
        var under = joint.Parent is { } parent && Matrix4x4.Decompose(At(parent), out _, out var turn, out _) ? turn : Quaternion.Identity;
        return Quaternion.Normalize(Quaternion.Inverse(under) * by * under * joint.Rotation);
    }

    /// <summary>Whether a hand is as good as closed with its joints turned so: its fingers, but for the thumb, bend by half of what a closed one's do, from the palm on.</summary>
    public bool IsClosed(HandFingers hand, IReadOnlyDictionary<int, Quaternion> turns)
    {
        if (Shape(hand) is not { } shape)
            return false;
        var ends = new List<float>();
        foreach (var finger in shape.Fingers.Where(f => !f.IsThumb && f.Bones.Count > 1))
        {
            var sum = 0f;
            foreach (var (joint, _) in finger.Bones)
            {
                var by = Quaternion.Normalize(turns.GetValueOrDefault(joint.Transform, joint.Rotation) * Quaternion.Inverse(joint.Rotation));
                sum += 2 * MathF.Acos(Math.Clamp(MathF.Abs(by.W), 0, 1)) * 180 / MathF.PI;
            }
            // And as it was drawn, from the way the palm goes.
            ends.Add(sum + MathF.Acos(Math.Clamp(Vector3.Dot(shape.Along, finger.Bones[^1].Way), -1, 1)) * 180 / MathF.PI);
        }
        return ends.Count > 0 && ends.Average() > Bends.Sum() / 2;
    }
}
