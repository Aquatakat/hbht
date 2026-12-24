using System.Numerics;
using System.Text.Json;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>
/// What a new composed shot's camera sees before anyone has set it (docs/systems/editor.md#a-composed-shots-camera): in a chunk, from a man's eye level somewhere on its floors, whichever way has most to see that's neither up
/// against it nor nothing at all; and of a scene by itself, all of it.
/// </summary>
public static class ShotOpening
{
    private const float Eyes = 1.7f, Headroom = 2.1f;

    // How many places on the floors are tried, and how many ways to look from each.
    private const int Places = 70, Ways = 12;

    /// <summary>What it sees, in the shot's coordinates.</summary>
    /// <param name="place">The chunk or the scene. One that isn't there has it look along from the middle.</param>
    public static ShotView Of(PluginSet plugins, RecordId place)
    {
        var view = place.Type == RecordTypes.Scene ? OfScene(plugins, place) : OfChunk(plugins, place);
        return view with { Eye = ShotSight.Round(view.Eye), Aim = ShotSight.Round(view.Aim) };
    }

    private static ShotView Usual(Vector3 eye, Vector3 aim) => new(eye, aim, ShotPlay.UsualFov, 0);

    // ---- A chunk -----------------------------------------------------------------------------------------------------------------

    private static ShotView OfChunk(PluginSet plugins, RecordId id)
    {
        if (ChunkPlace.Of(plugins, id) is not { } place)
            return Usual(new Vector3(0, 2, 0), new Vector3(0, 2, 5));
        var (set, chunk) = (place.Set, place.Chunk);
        var origin = set.Origin(chunk.Row, chunk.Column);
        var ground = new MapGround(plugins, set);
        ground.AddAbout(origin + new Vector3(set.CellSize / 2, 0, set.CellSize / 2));
        // Where its own collision is, as a house fills only a corner of its cell.
        var corners = (CollisionMesh.For(plugins, chunk) ?? []).SelectMany(t => new[] { t.A, t.B, t.C }).Where(v => v.X >= 0 && v.Z >= 0 && v.X <= set.CellSize && v.Z <= set.CellSize).ToList();
        if (corners.Count == 0)
            return Usual(origin with { Y = 2 } - origin, new Vector3(5, 2, 5));
        var (least, most) = (corners.Aggregate(Vector3.Min), corners.Aggregate(Vector3.Max));
        const int Across = 14;
        var stands = new List<Vector3>();
        for (var i = 0; i < Across * Across; i++)
        {
            var at = origin + new Vector3(least.X + (most.X - least.X) * (i % Across + 0.5f) / Across, 0, least.Z + (most.Z - least.Z) * (i / Across + 0.5f) / Across);
            foreach (var height in ground.HeightsAt(at))
            {
                var floor = at with { Y = height };
                if (!Hits(ground.World, floor + new Vector3(0, 0.2f, 0), Vector3.UnitY, Headroom, out _))
                    stands.Add(floor + new Vector3(0, Eyes, 0));
            }
        }
        var best = (Score: float.MinValue, View: Usual(new Vector3(least.X, most.Y + Eyes, least.Z), (least + most) / 2));
        for (var i = 0; i < stands.Count; i += Math.Max(1, stands.Count / Places))
        {
            for (var w = 0; w < Ways; w++)
            {
                var (sin, cos) = MathF.SinCos(2 * MathF.PI * w / Ways);
                var ahead = Vector3.Normalize(new Vector3(sin, -0.12f, cos));
                var score = Score(ground.World, stands[i], ahead);
                if (score > best.Score)
                    best = (score, Usual(stands[i] - origin, stands[i] - origin + ahead * (Hits(ground.World, stands[i], ahead, 30, out var off) ? Math.Max(1, off) : 12)));
            }
        }
        return best.View;
    }

    /// <summary>How much there is to see from somewhere: things a room's length or a field's away, rather than a wall in the face or where the world stops.</summary>
    private static float Score(CollisionWorld world, Vector3 eye, Vector3 ahead)
    {
        const int Wide = 7, High = 5;
        var right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY));
        var up = Vector3.Cross(right, ahead);
        var score = 0f;
        // Under the sky it's the sky that's wanted over the ground, rather than a cliff or the back of a house.
        var isOut = !Hits(world, eye, Vector3.UnitY, 200, out _);
        for (var i = 0; i < Wide * High; i++)
        {
            var (x, y) = ((i % Wide / (Wide - 1f) - 0.5f) * 1.05f, (0.5f - i / Wide / (High - 1f)) * 0.8f);
            if (Hits(world, eye, Vector3.Normalize(ahead + right * x + up * y), 60, out var far))
                score += far < 1.2f ? -2 : far < 2.5f ? 0.2f : isOut && y > 0 && far < 15 ? -0.3f : far < 25 ? 1 : 0.6f;
            else
                score += y > 0 ? isOut ? 0.8f : 0.4f : -1.5f;
        }
        return score;
    }

    private static bool Hits(CollisionWorld world, Vector3 from, Vector3 way, float far, out float off)
    {
        var isHit = SpherePhysics.SweepNearest(world, from, from + way * far, 0.02f, false, -1, out var at, out _);
        off = isHit ? Vector3.Distance(from, at) : far;
        return isHit;
    }

    // ---- A scene by itself ---------------------------------------------------------------------------------------------------------

    private static ShotView OfScene(PluginSet plugins, RecordId id)
    {
        var (least, most) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        if (plugins.SceneFile(id) is { } file)
        {
            try
            {
                using var asset = SceneAsset.Parse(file.Read());
                foreach (var corner in Corners(asset.Reader.Root))
                    (least, most) = (Vector3.Min(least, corner), Vector3.Max(most, corner));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                // Its file is a problem of its own, and it's looked at as if it were as big as someone is.
            }
        }
        if (least.X > most.X)
            (least, most) = (new Vector3(-1, 0, -1), new Vector3(1, 2, 1));
        var (middle, radius) = ((least + most) / 2, Math.Max(0.1f, Vector3.Distance(least, most) / 2));
        var from = Vector3.Normalize(new Vector3(0.55f, 0.45f, 1));
        return Usual(middle + from * Math.Clamp(radius / MathF.Sin(ShotPlay.UsualFov / 2 * MathF.PI / 180), 0.5f, ShotPlay.Far * 0.5f), middle);
    }

    /// <summary>The corners of what each of a scene's meshes is in, as it is at rest.</summary>
    private static IEnumerable<Vector3> Corners(JsonElement root)
    {
        if (!root.TryGetProperty("nodes", out var nodes) || !root.TryGetProperty("meshes", out var meshes))
            yield break;
        var parents = Enumerable.Repeat(-1, nodes.GetArrayLength()).ToArray();
        for (var i = 0; i < parents.Length; i++)
        {
            if (!nodes[i].TryGetProperty("children", out var children))
                continue;
            foreach (var child in children.EnumerateArray())
                parents[child.GetInt32()] = i;
        }
        for (var i = 0; i < parents.Length; i++)
        {
            if (!nodes[i].TryGetProperty("mesh", out var mesh))
                continue;
            var to = Matrix4x4.Identity;
            for (var at = i; at >= 0; at = parents[at])
            {
                var rest = GlbReader.Rest(nodes[at]);
                to *= Matrix4x4.CreateScale(rest.Scale) * Matrix4x4.CreateFromQuaternion(rest.Rotation) * Matrix4x4.CreateTranslation(rest.Translation);
            }
            foreach (var part in meshes[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                var accessor = root.GetProperty("accessors")[part.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
                if (!accessor.TryGetProperty("min", out var min) || !accessor.TryGetProperty("max", out var max))
                    continue;
                for (var c = 0; c < 8; c++)
                    yield return Vector3.Transform(new Vector3(((c & 1) == 0 ? min : max)[0].GetSingle(), ((c & 2) == 0 ? min : max)[1].GetSingle(), ((c & 4) == 0 ? min : max)[2].GetSingle()), to);
            }
        }
    }
}
