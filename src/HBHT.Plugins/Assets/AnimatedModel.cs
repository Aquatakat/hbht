using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>
/// One of the game's models written out for an artist's program to animate (docs/formats/animation.md#a-mods-animations): its parts by their transforms' names, each standing at the joint it turns about,
/// under an empty called by the scene's ID, with the animations it has. <see cref="AnimationReader"/> takes a new one back out of what's saved.
/// </summary>
/// <remarks>It holds the game's mesh and textures, so it's for the author's own machine, and never goes in a mod.</remarks>
public static class AnimatedModel
{
    /// <summary>What it signs its files with.</summary>
    public const string Generator = "hbht model to animate";

    /// <summary>The scene of a record that has a model: the scene itself, an actor's, or an entity's body's. Null for anything else.</summary>
    public static RecordId? SceneOf(PluginSet plugins, RecordId id) => id.Type switch
    {
        RecordTypes.Scene => id,
        RecordTypes.Actor => plugins.TryGet<ActorRecord>(id)?.Scene,
        RecordTypes.Entity => plugins.TryGet<DbRecord>(id)?.Body is { } body ? SceneOf(plugins, body.Actor) : null,
        RecordTypes.Animation => ModClip.For(plugins, id)?.Scene,
        _ => null,
    };

    /// <summary>A model by a scene, an actor or an entity, with each animation named for what it's played for where an actor says so.</summary>
    /// <param name="labelOf">What a request is called.</param>
    /// <exception cref="InvalidDataException">There's no model there, or none with parts to move.</exception>
    public static byte[] Write(PluginSet plugins, RecordId id, Func<RecordId, string> labelOf)
    {
        if (SceneOf(plugins, id) is not { } scene || plugins.SceneFile(scene) is not { } file)
            throw new InvalidDataException($"{id} has no model to write out: name a scene, an actor or an entity with a body.");
        // By an entity or a scene, whichever actor has it says what its animations are for.
        var actor = id.Type == RecordTypes.Actor ? plugins.TryGet<ActorRecord>(id) : id.Type == RecordTypes.Entity ? plugins.TryGet<ActorRecord>(plugins.TryGet<DbRecord>(id)!.Body!.Actor)
            : plugins.All<ActorRecord>(RecordTypes.Actor).FirstOrDefault(a => a.Scene == scene);
        var uses = new Dictionary<RecordId, string>();
        if (actor?.StateAt(actor.InitialState) is { } start)
        {
            uses[start.Animation] = "standing";
            foreach (var branch in start.Branches)
            {
                if (branch.Request is { } request && actor.StateAt(branch.State) is { } state)
                    uses.TryAdd(state.Animation, labelOf(request).ToLowerInvariant());
            }
        }
        return Write(file.Read(), scene, a => uses.GetValueOrDefault(a));
    }

    /// <summary>Whether an animation's name is one this gave it: one of the model's own, which nobody has made again under it.</summary>
    internal static bool IsGiven(string name) => name.StartsWith("borg6 ", StringComparison.Ordinal) && !AnimationReader.IsCopy(name)
        || name.Split(' ')[0] is var first && RecordId.TryParse(first, out var id) && id.Type == RecordTypes.Animation && !AnimationReader.IsCopy(name);

    internal static byte[] Write(byte[] glb, RecordId scene, Func<RecordId, string?> usedFor)
    {
        using var file = GlbReader.Parse(OrdinaryModel.Read(glb));
        var joints = SceneJoints.Read(file);
        if (joints.All.Values.Any(j => j.Bone is not null))
            throw new InvalidDataException($"{scene} is a mod's own model: animate it in the file it was made in, and bring that in again.");
        if (joints.All.Count == 0)
            throw new InvalidDataException($"{scene} has no parts to move: only the game's own models can be animated so.");
        var made = new GlbParts(glb);
        var root = made.Root;
        var old = root["nodes"]!.AsArray();
        var at = joints.All.Keys.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i + 1);

        // What a billboard draws is on a node of its own, which has no place to be here but the transform's.
        var cards = old.Where(n => n!["mesh"] is not null && n["extras"]?["card"] is not null).ToDictionary(n => (int)n!["extras"]![ExtrasKeys.Transform]!, n => (int)n!["mesh"]!);
        var nodes = new JsonArray { new JsonObject { ["name"] = scene.ToString(), ["children"] = Children(null) } };
        foreach (var joint in joints.All.Values)
        {
            var node = new JsonObject { ["name"] = SceneNames.Transform(joint.Transform), ["translation"] = GlbParts.Json(joint.Place), ["rotation"] = GlbParts.Json(joint.Rotation), ["scale"] = GlbParts.Json(joint.Scale) };
            if (Children(joint.Transform) is { Count: > 0 } children)
                node["children"] = children;
            if ((int?)old[joint.Node]!["mesh"] is { } mesh)
            {
                node["mesh"] = mesh;
                Move(root["meshes"]![mesh]!.AsObject(), -joint.Pivot, joint.Transform);
            }
            else if (cards.TryGetValue(joint.Transform, out var card))
                node["mesh"] = card;
            nodes.Add(node);
        }

        var animations = new JsonArray();
        foreach (var animation in root["animations"] as JsonArray ?? [])
        {
            if (Moved(animation!.AsObject()) is { } moved)
                animations.Add(moved);
        }
        root["asset"]!["generator"] = Generator;
        root["nodes"] = nodes;
        root["scene"] = 0;
        root["scenes"] = new JsonArray(new JsonObject { ["name"] = "Scene", ["nodes"] = new JsonArray(0) });
        foreach (var gone in new[] { "animations", "cameras", "extensions", "extensionsUsed" })
            root.Remove(gone);
        if (animations.Count > 0)
            root["animations"] = animations;
        if ((root["materials"] as JsonArray)?.Any(m => m!["extensions"] is not null) == true)
            root["extensionsUsed"] = new JsonArray([.. root["materials"]!.AsArray().SelectMany(m => (m!["extensions"] as JsonObject)?.Select(e => e.Key) ?? []).Distinct().Select(e => (JsonNode)e)]);
        return made.Bytes();

        JsonArray Children(int? of) => new([.. joints.All.Values.Where(j => j.Parent == of).Select(j => (JsonNode)at[j.Transform])]);

        // What a part draws, from the joint rather than from the model's feet.
        void Move(JsonObject mesh, Vector3 by, int transform)
        {
            mesh["name"] = SceneNames.Transform(transform);
            foreach (var primitive in mesh["primitives"]!.AsArray())
            {
                var attributes = primitive!["attributes"]!.AsObject();
                var places = file.Floats((int)attributes["POSITION"]!);
                for (var i = 0; i < places.Length; i += 3)
                    (places[i], places[i + 1], places[i + 2]) = (places[i] + by.X, places[i + 1] + by.Y, places[i + 2] + by.Z);
                attributes["POSITION"] = made.Add(places, 3, bounded: true);
            }
        }

        JsonObject? Moved(JsonObject animation)
        {
            var byNode = joints.All.Values.ToDictionary(j => j.Node);
            var (channels, samplers) = (animation["channels"]!.AsArray(), animation["samplers"]!.AsArray());
            var kept = new JsonObject { ["name"] = NameOf(animation), ["channels"] = new JsonArray(), ["samplers"] = new JsonArray() };
            foreach (var driven in channels.GroupBy(c => (int)c!["target"]!["node"]!))
            {
                if (!byNode.TryGetValue(driven.Key, out var joint))
                    continue;
                var by = driven.ToDictionary(c => (string)c!["target"]!["path"]!, c => samplers[(int)c!["sampler"]!]!);
                foreach (var (path, sampler) in by)
                {
                    var values = (int)sampler["output"]!;
                    if (path == GlbReader.Translation)
                        values = made.Add(GlbParts.Floats(Places(joint, by)), 3);
                    GlbParts.AddChannel(kept, at[joint.Transform], path, (int)sampler["input"]!, values);
                }
            }
            return kept["channels"]!.AsArray().Count > 0 ? kept : null;
        }

        Vector3[] Places(SceneJoint joint, Dictionary<string, JsonNode> by)
        {
            float[]? Of(string path) => by.TryGetValue(path, out var sampler) ? file.Floats((int)sampler["output"]!) : null;
            var (t, r, s) = (Of(GlbReader.Translation)!, Of(GlbReader.Rotation), Of(GlbReader.Scale));
            var places = new Vector3[t.Length / 3];
            for (var i = 0; i < places.Length; i++)
            {
                var (ri, si) = (4 * Math.Min(i, (r?.Length ?? 4) / 4 - 1), 3 * Math.Min(i, (s?.Length ?? 3) / 3 - 1));
                places[i] = joint.PlaceAt(new Vector3(t[3 * i], t[3 * i + 1], t[3 * i + 2]), r is null ? joint.Rotation : new Quaternion(r[ri], r[ri + 1], r[ri + 2], r[ri + 3]),
                    s is null ? joint.Scale : new Vector3(s[si], s[si + 1], s[si + 2]), joints.ParentPivot(joint));
            }
            return places;
        }

        string NameOf(JsonObject animation)
        {
            var extras = animation["extras"]!;
            var id = (int?)extras[ExtrasKeys.Borg6] is { } borg6 ? RecordId.Hex(RecordTypes.Animation, borg6) : RecordId.Parse((string)extras[ExtrasKeys.Animation]!);
            var name = id.Namespace == RecordId.BaseNamespace ? string.Create(CultureInfo.InvariantCulture, $"borg6 {id.HexValue}") : id.ToString();
            return usedFor(id) is { } use ? $"{name} {use}" : name;
        }
    }
}
