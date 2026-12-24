using HBHT.Plugins.Assets;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Bends the meshes that an armature moves, which only a mod's own models have (docs/formats/animation.md#a-mods-actors). Its bones are nodes as any of the game's transforms are, so whatever poses an actor poses them; what
/// bends the mesh is a <see cref="Skeleton3D"/> of the same bones beside it, which takes each one's pose from its node as the scene is posed. A scene without one costs nothing.
/// </summary>
public sealed class SkinnedMeshes
{
    private const string SkeletonName = "Skeleton";
    private readonly Skeleton3D _skeleton;
    private readonly Node3D[] _nodes;

    private SkinnedMeshes(Skeleton3D skeleton, Node3D[] nodes) => (_skeleton, _nodes) = (skeleton, nodes);

    /// <summary>Gives a scene that was just loaded its skeleton, and has its meshes bent by it, before it's packed to be copied.</summary>
    internal static void Build(Node3D scene, SceneExtras extras)
    {
        if (extras.Skins.Count == 0)
            return;
        var skeleton = new Skeleton3D { Name = SkeletonName };
        var bones = new Dictionary<Node, int>();
        foreach (var node in Joints(scene))
        {
            var bone = skeleton.AddBone(node.Name);
            bones[node] = bone;
            if (node.GetParent() is { } parent && bones.TryGetValue(parent, out var under))
                skeleton.SetBoneParent(bone, under);
            skeleton.SetBoneRest(bone, node.Transform);
            Pose(skeleton, bone, node);
        }
        scene.AddChild(skeleton);
        var byName = bones.ToDictionary(b => b.Key.Name.ToString(), b => b.Value);
        var meshes = Nodes.FindAll<MeshInstance3D>(scene).ToDictionary(m => m.Name.ToString());
        foreach (var skin in extras.Skins)
        {
            if (!meshes.TryGetValue(skin.Node, out var mesh))
                continue;
            var binds = new Skin();
            for (var i = 0; i < skin.Joints.Count; i++)
            {
                var b = skin.Binds[i];
                binds.AddBind(byName[SceneNames.Transform(skin.Joints[i])], new Transform3D(new Vector3(b.M11, b.M12, b.M13), new Vector3(b.M21, b.M22, b.M23), new Vector3(b.M31, b.M32, b.M33), new Vector3(b.M41, b.M42, b.M43)));
            }
            mesh.Skin = binds;
            mesh.Skeleton = mesh.GetPathTo(skeleton);
        }
    }

    /// <summary>The bender of an instance of a scene, or null for one with nothing that bends.</summary>
    public static SkinnedMeshes? For(Node root, SceneExtras extras)
    {
        if (extras.Skins.Count == 0 || Nodes.FindAll<Skeleton3D>(root).FirstOrDefault(s => s.Name == SkeletonName) is not { } skeleton)
            return null;
        var byName = Joints(root).ToDictionary(n => n.Name.ToString());
        return new SkinnedMeshes(skeleton, [.. Enumerable.Range(0, skeleton.GetBoneCount()).Select(b => byName[skeleton.GetBoneName(b)])]);
    }

    /// <summary>Has the meshes follow their bones, where they've been posed.</summary>
    public void Update()
    {
        for (var i = 0; i < _nodes.Length; i++)
            Pose(_skeleton, i, _nodes[i]);
    }

    private static void Pose(Skeleton3D skeleton, int bone, Node3D node)
    {
        skeleton.SetBonePosePosition(bone, node.Position);
        skeleton.SetBonePoseRotation(bone, node.Quaternion);
        skeleton.SetBonePoseScale(bone, node.Scale);
    }

    /// <summary>The scene's transforms, each after what it's under, but not those of a head or something held, which are scenes of their own.</summary>
    private static List<Node3D> Joints(Node root)
    {
        var found = new List<Node3D>();
        Look(root);
        return found;

        void Look(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is not Node3D joint || !SceneNames.TryTransform(joint.Name.ToString(), out _))
                    continue;
                found.Add(joint);
                Look(joint);
            }
        }
    }
}
