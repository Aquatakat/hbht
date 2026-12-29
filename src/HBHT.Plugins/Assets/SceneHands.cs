using System.Numerics;
using System.Text.Json;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>Where something is held on a scene: how it lies under one of its transforms, a node of its own there.</summary>
/// <param name="Transform">The transform it moves with.</param>
/// <param name="Position">Where its origin is, in that transform's coordinates.</param>
public readonly record struct HandPlace(int Transform, Vector3 Position, Quaternion Rotation, Vector3 Scale)
{
    public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);
}

/// <summary>
/// The hands of a scene (docs/formats/actors.md#hands). Most townsfolk's models have no locator 0, which marks one, so theirs are found: the original's artists drew everyone with their arms held out to the
/// sides, and the joints still stand so, whatever its animations do. An arm is three joints going outward, a shoulder, an elbow and a hand, with the other arm its mirror image.
/// </summary>
public sealed class SceneHands
{
    /// <summary>The locators that mark them: what the right holds, and the bow in the left.</summary>
    public const int Right = ModelWords.Hand, Left = ModelWords.BowHand;

    /// <summary>The locator of a shield, on the left arm.</summary>
    public const int Arm = ModelWords.ShieldArm;

    // Of the model's height by its joints: joints nearer than Same are one, and arms no further off being mirrored than Even are a pair. How much of a limb goes outward, for an arm, and how alike an arm's two halves are.
    private const float Same = 0.02f, Even = 0.05f, Outward = 0.7f, Halves = 0.5f;

    internal static readonly SceneHands None = new([], [], false);

    private readonly Dictionary<int, HandPlace> _marked, _found;

    // Every joint's, for one an author names.
    private readonly Dictionary<int, HandPlace> _onto = [];

    private SceneHands(Dictionary<int, HandPlace> marked, Dictionary<int, HandPlace> found, bool isDrawnOut) => (_marked, _found, IsDrawnOut) = (marked, found, isDrawnOut);

    /// <summary>Whether it was drawn with its arms out, as the importer's scenes were, whose joints say so. A model of a mod's own stands as its author left it.</summary>
    private bool IsDrawnOut { get; }

    /// <summary>Where the scene itself has the hand, by its locator.</summary>
    public HandPlace? Marked(int hand) => _marked.TryGetValue(hand, out var place) ? place : null;

    /// <summary>Where a hand it doesn't mark is found to be, if anywhere.</summary>
    public HandPlace? Found(int hand) => _found.TryGetValue(hand, out var place) ? place : null;

    /// <summary>
    /// Where an actor holds something at <paramref name="locator"/>, where that isn't the scene's own locator: null has it there, or nowhere for a scene without. What its record says comes first.
    /// </summary>
    /// <param name="finds">Whether a hand that nobody marked will do, as it wouldn't for what the original doesn't draw.</param>
    public static HandPlace? For(ActorRecord actor, SceneJoints? joints, int locator, bool finds = true)
    {
        if (joints is null || locator is not (Right or Left))
            return null;
        var hands = joints.Hands;
        var said = locator == Right ? actor.Hands?.Right : actor.Hands?.Left;
        if (said is null)
            return hands.Marked(locator) is null && finds ? hands.Found(locator) : null;
        var from = said.Joint is { } name ? joints.Named(name) is { } joint ? hands.Onto(joint, locator) : null : hands.Marked(locator) ?? hands.Found(locator);
        if (from is not { } place)
            return null;
        var turn = (said.Turn ?? Vector3.Zero) * (MathF.PI / 180);
        return place with
        {
            Position = Vector3.Transform((said.Offset ?? Vector3.Zero) * place.Scale, place.Rotation) + place.Position,
            Rotation = Quaternion.Normalize(place.Rotation * Quaternion.CreateFromYawPitchRoll(turn.Y, turn.X, turn.Z)),
        };
    }

    /// <summary>Whether an actor has a hand to hold something at <paramref name="locator"/>, marked, said or found.</summary>
    public static bool Has(ActorRecord actor, SceneJoints joints, int locator) => joints.Hands.Marked(locator) is not null || For(actor, joints, locator) is not null;

    /// <summary>
    /// How something is held by one who stands facing Z, for a model whose arms could be anywhere: a weapon pointing ahead, a shield facing out, a bow upright.
    /// </summary>
    internal static Matrix4x4 Standing(int locator)
    {
        var (up, front) = locator switch
        {
            ModelWords.Hand => (new Vector3(0, 0.26f, 0.97f), new Vector3(0, -0.97f, 0.26f)),
            ModelWords.BowHand => (new Vector3(0, 0.71f, 0.71f), new Vector3(0, -0.71f, 0.71f)),
            ModelWords.ShieldArm => (new Vector3(0, 0.97f, 0.26f), new Vector3(1, 0, 0)),
            _ => (Vector3.UnitY, Vector3.UnitZ),
        };
        return Basis(Vector3.Normalize(up), Vector3.Normalize(front));
    }

    private static Matrix4x4 Basis(Vector3 up, Vector3 front)
    {
        var side = Vector3.Cross(up, front);
        return new Matrix4x4(side.X, side.Y, side.Z, 0, up.X, up.Y, up.Z, 0, front.X, front.Y, front.Z, 0, 0, 0, 0, 1);
    }

    private HandPlace? Onto(SceneJoint joint, int hand)
    {
        if (!_onto.TryGetValue(joint.Transform, out var place))
            return null;
        // Between the two sides, it's the hand's own.
        return IsDrawnOut ? place with { Rotation = Out(joint.Pivot.X == 0 ? hand == Left : joint.Pivot.X > 0) }
            : hand == Left && Matrix4x4.Decompose(Standing(Left) * Undo(Standing(Right)), out _, out var over, out _) ? place with { Rotation = Quaternion.Normalize(place.Rotation * over) } : place;
    }

    private static Matrix4x4 Undo(Matrix4x4 turned) => Matrix4x4.Transpose(turned);

    /// <summary>As the original's marks have it on an arm held out to the side, palm down: up ahead past the thumb, and its front out along the fingers.</summary>
    private static Quaternion Out(bool isLeft) => Quaternion.CreateFromRotationMatrix(Basis(Vector3.UnitZ, isLeft ? Vector3.UnitX : -Vector3.UnitX));

    internal static SceneHands Read(GlbReader file, IReadOnlyDictionary<int, SceneJoint> joints, IReadOnlyDictionary<int, int> parents)
    {
        if (joints.Count == 0)
            return None;
        var nodes = file.Root.GetProperty("nodes");
        var transforms = joints.Values.ToDictionary(j => j.Node, j => j.Transform);
        var isDrawnOut = joints.Values.Any(j => j.Pivot != Vector3.Zero);
        var found = isDrawnOut ? Arms(joints, t => IsDrawn(nodes[joints[t].Node])) : [];
        var hands = new SceneHands(Marks(nodes, transforms, parents), found.ToDictionary(f => f.Key, f => new HandPlace(f.Value, Middle(file, nodes[joints[f.Value].Node]) ?? joints[f.Value].Pivot, Out(f.Key == Left), Vector3.One)), isDrawnOut);
        foreach (var joint in joints.Values)
        {
            var place = Middle(file, nodes[joint.Node]) ?? joint.Pivot;
            hands._onto[joint.Transform] = isDrawnOut ? new HandPlace(joint.Transform, place, Quaternion.Identity, Vector3.One) : Stood(joint, place);
        }
        return hands;

        // In a model of a mod's own a part may be turned and sized by all it's under.
        HandPlace Stood(SceneJoint joint, Vector3 place)
        {
            var world = Matrix4x4.Identity;
            for (var n = joint.Node; ; n = parents[n])
            {
                var rest = GlbReader.Rest(nodes[n]);
                world *= Matrix4x4.CreateScale(rest.Scale) * Matrix4x4.CreateFromQuaternion(rest.Rotation) * Matrix4x4.CreateTranslation(rest.Translation);
                if (!parents.ContainsKey(n))
                    break;
            }
            world.Translation = Vector3.Zero;
            return Matrix4x4.Invert(world, out var back) && Matrix4x4.Decompose(Standing(Right) * back, out var scale, out var turn, out _)
                ? new HandPlace(joint.Transform, place, turn, scale) : new HandPlace(joint.Transform, place, Quaternion.Identity, Vector3.One);
        }
    }

    /// <summary>The scene's own marks: each locator, turned as what hangs there is (<see cref="SceneNames.Attachment"/>).</summary>
    private static Dictionary<int, HandPlace> Marks(JsonElement nodes, Dictionary<int, int> transforms, IReadOnlyDictionary<int, int> parents)
    {
        var marked = new Dictionary<int, HandPlace>();
        for (var i = 0; i < nodes.GetArrayLength(); i++)
        {
            if (!nodes[i].TryGetProperty("name", out var name) || !SceneNames.TryLocator(name.GetString() ?? "", out var locator) || !parents.TryGetValue(i, out var under) || !transforms.TryGetValue(under, out var transform))
                continue;
            var rest = GlbReader.Rest(nodes[i]);
            var turn = nodes[i].TryGetProperty("children", out var children) ? children.EnumerateArray().Select(c => nodes[c.GetInt32()])
                .Where(c => c.TryGetProperty("name", out var n) && n.GetString() == SceneNames.Attachment(locator)).Select(c => GlbReader.Rest(c).Rotation).DefaultIfEmpty(Quaternion.Identity).First() : Quaternion.Identity;
            marked.TryAdd(locator, new HandPlace(transform, rest.Translation, rest.Rotation * turn, rest.Scale));
        }
        return marked;
    }

    /// <summary>
    /// The transform that's the hand at the end of each arm, by the locator that would mark it. Of several pairs it's the longest arms, those whose two halves are alike before the rest, which a hand's fingers or claws
    /// aren't. Someone drawn with one hand apart from its forearm and the other not (Cradawgh) has the one.
    /// </summary>
    private static Dictionary<int, int> Arms(IReadOnlyDictionary<int, SceneJoint> joints, Func<int, bool> isDrawn)
    {
        var heights = joints.Values.Where(j => j.Pivot != Vector3.Zero).Select(j => j.Pivot.Y).ToList();
        var tall = heights.Max() - heights.Min();
        var arms = joints.Keys.Where(isDrawn).Select(h => Limb(h)).OfType<(int Shoulder, int Elbow, int Hand)>().ToList();
        var pairs = from r in arms
                    from l in arms
                    where joints[r.Hand].Pivot.X < 0 && joints[l.Hand].Pivot.X > 0 && Mirrored(r.Shoulder, l.Shoulder) && Mirrored(r.Elbow, l.Elbow) && Mirrored(r.Hand, l.Hand)
                    orderby Length(r) descending
                    select (r, l);
        if (pairs.Select(p => ((int, int)?)(p.r.Hand, p.l.Hand)).FirstOrDefault() is var (right, left))
            return new() { [Right] = right, [Left] = left };
        var one = arms.Where(a => joints.Keys.Any(e => isDrawn(e) && Mirrored(a.Elbow, e) && Above(e) is { } s && Mirrored(a.Shoulder, s))).OrderByDescending(Length).Take(1).ToList();
        return one.ToDictionary(a => joints[a.Hand].Pivot.X < 0 ? Right : Left, a => a.Hand);

        (int, int, int)? Limb(int hand) => Above(hand) is { } elbow && Above(elbow) is { } shoulder && MathF.Sign(joints[hand].Pivot.X) is not 0 and var way && joints[shoulder].Pivot.X * way > 0
            && GoesOut(shoulder, elbow, way) && GoesOut(elbow, hand, way) ? (shoulder, elbow, hand) : null;

        // The next joint up that stands anywhere else: some are there only to group others, and have no place of their own.
        int? Above(int joint)
        {
            for (var at = joints[joint].Parent; at is { } up; at = joints[up].Parent)
            {
                if (joints[up].Pivot != Vector3.Zero && Vector3.Distance(joints[up].Pivot, joints[joint].Pivot) > Same * tall)
                    return up;
            }
            return null;
        }

        bool GoesOut(int from, int to, int way) => (joints[to].Pivot.X - joints[from].Pivot.X) * way >= Outward * Vector3.Distance(joints[to].Pivot, joints[from].Pivot);
        bool Mirrored(int a, int b) => Vector3.Distance(joints[a].Pivot with { X = -joints[a].Pivot.X }, joints[b].Pivot) <= Even * tall;

        float Length((int Shoulder, int Elbow, int Hand) arm)
        {
            var (upper, fore) = (Vector3.Distance(joints[arm.Shoulder].Pivot, joints[arm.Elbow].Pivot), Vector3.Distance(joints[arm.Elbow].Pivot, joints[arm.Hand].Pivot));
            return MathF.Min(upper, fore) >= Halves * MathF.Max(upper, fore) ? upper + fore : (upper + fore) / 4;
        }
    }

    private static bool IsDrawn(JsonElement node) => node.TryGetProperty("mesh", out _);

    /// <summary>The middle of what a node draws, in its own coordinates, which for a hand is the fist, where its joint is the wrist. Null for one that draws nothing.</summary>
    private static Vector3? Middle(GlbReader file, JsonElement node)
    {
        if (!node.TryGetProperty("mesh", out var mesh))
            return null;
        var (sum, count) = (Vector3.Zero, 0);
        foreach (var primitive in file.Root.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
        {
            var positions = file.Floats(primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32());
            for (var i = 0; i + 2 < positions.Length; i += 3, count++)
                sum += new Vector3(positions[i], positions[i + 1], positions[i + 2]);
        }
        return count == 0 ? null : sum / count;
    }
}
