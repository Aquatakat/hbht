namespace HBHT.Plugins.Assets;

/// <summary>
/// The keys the importer's <c>SceneGltf</c> writes in its glTFs' extras (docs/formats/scenes.md), which the readers
/// look for: <see cref="SceneExtras"/> reads the scene's, <see cref="SceneMesh"/> and <see cref="ActorClips"/> and
/// the runtime's materials read the nodes', animations' and materials'.
/// </summary>
public static class ExtrasKeys
{
    /// <summary>The scene's extras: its scrolling textures.</summary>
    public const string ScrollingTextures = "scrollingTextures";
    /// <summary>The scene's extras: its ambient light's colour.</summary>
    public const string AmbientLight = "ambientLight";
    /// <summary>The scene's extras: its animations with nothing to move.</summary>
    public const string StillAnimations = "stillAnimations";
    /// <summary>The scene's extras: set when a model's transform mirrors it.</summary>
    public const string Mirrors = "mirrors";

    /// <summary>A node's extras: the transform it is, or belongs to.</summary>
    public const string Transform = "transform";
    /// <summary>A node's extras: a transform's pivot, when it has one.</summary>
    public const string Pivot = "pivot";
    /// <summary>A node's extras: whether the transform is a billboard.</summary>
    public const string Billboard = "billboard";
    /// <summary>A node's extras: set on a billboard's facing node.</summary>
    public const string Facing = "facing";

    /// <summary>A node's extras in a model of a mod's own: what its author called the bone or the part that the transform is.</summary>
    public const string Bone = "bone";
    /// <summary>The extras of a node whose mesh an armature moves, in a model of a mod's own: the transforms its vertices are bound to, by their numbers.</summary>
    public const string Joints = "joints";
    /// <summary>The extras of a node whose mesh an armature moves: what takes a vertex to each of its <see cref="Joints"/>, as twelve numbers, three of each row.</summary>
    public const string Binds = "binds";

    /// <summary>The extras of a node whose mesh has shape keys, in a model of a mod's own: what its author called each, in their order. An animation's: the values of each that it moves, by its name, as an accessor's number.</summary>
    public const string Shapes = "shapes";
    /// <summary>The extras of a node whose mesh has shape keys: how much of each there is where nothing says.</summary>
    public const string ShapeRest = "shapeRest";
    /// <summary>The scene's extras, in a model of a mod's own: the poses of its face that its author made as animations, by their names (<see cref="SceneFace"/>).</summary>
    public const string FacePoses = "facePoses";

    /// <summary>An animation's, or a still animation's, extras: the Borg6's archive index.</summary>
    public const string Borg6 = "borg6";
    /// <summary>A mod's animation's extras, in place of a Borg6: its ID.</summary>
    public const string Animation = "animation";
    /// <summary>An animation's, or a still animation's, extras: its length in ticks.</summary>
    public const string Length = "length";

    /// <summary>A material's extras: the texture's Borg1 archive index.</summary>
    public const string Borg1 = "borg1";
    /// <summary>A material's extras: its Borg2 material flags.</summary>
    public const string Borg2Flags = "borg2Flags";

    /// <summary>A scrolling texture's keys, in the scene's <see cref="ScrollingTextures"/>.</summary>
    public const string Width = "width", Move = "move", Loads = "loads";
}
