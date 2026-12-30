using HBHT.Core.Scenes;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A chunk's scenery as nodes, at the chunk's origin: its scene, its see-through scene, and the
/// levels of detail of its scene objects, hidden until <see cref="Fade"/> or
/// <see cref="Level.Show"/> shows them. The runtime draws the 3×3 around the player the core's
/// <see cref="Core.Chunks.ChunkStreamer"/> keeps with it, and the editor a map set's.
/// </summary>
/// <remarks>
/// It can be built on any thread, its nodes outside the tree, which only the main thread adds its <see cref="Root"/> to
/// (docs/adr/0025-chunks-load-off-the-main-thread.md).
/// </remarks>
public sealed class ChunkScenery
{
    private ChunkScenery(ChunkRecord chunk, Node3D root)
    {
        Chunk = chunk;
        Root = root;
    }

    /// <summary>The node its scene objects are under.</summary>
    private readonly Node3D _placed = new() { Name = "Scenery" };

    public ChunkRecord Chunk { get; }

    /// <summary>The chunk's node, at its origin in the map set.</summary>
    public Node3D Root { get; }

    /// <summary>The chunk's own scenes, its scenery and its see-through scenery.</summary>
    public List<Node3D> Scenes { get; } = [];

    /// <summary>The chunk's own scenes that scroll textures, which are drawn when the chunk is.</summary>
    public List<ScrollingScene> Own { get; } = [];

    /// <summary>Its scene objects.</summary>
    public List<PlacedObject> Objects { get; } = [];

    /// <summary>Its billboards' facing nodes (<see cref="Billboards"/>).</summary>
    public List<Node3D> Billboards { get; private set; } = [];

    /// <summary>
    /// Builds a chunk's scenery. Its scene objects are placed if <paramref name="placed"/> says so,
    /// which the runtime decides as the chunk loads, as the original does
    /// (<c>VoxelObjects_Activate</c>), not every frame.
    /// </summary>
    /// <param name="model">
    /// What an object's nearest level shows: its own first model, or a container's opened or destroyed one
    /// (<c>replace_container_voxel</c>). Its own if not given.
    /// </param>
    /// <param name="particles">Whether its actors' emitters start (<see cref="Models.Particles"/>).</param>
    /// <param name="undrawn">Where it isn't drawn, in its coordinates (<see cref="Core.Chunks.ChunkStreamer.Undrawn"/>).</param>
    public static ChunkScenery Load(PluginSet plugins, Models models, MapSetRecord set, ChunkRecord chunk, Func<SceneObject, bool> placed,
        Func<SceneObject, SceneModel>? model = null, bool particles = true, IReadOnlyList<OpeningBox>? undrawn = null)
    {
        var scenery = new ChunkScenery(chunk, new Node3D { Name = chunk.Name, Position = set.Origin(chunk.Row, chunk.Column).ToGodot() });
        scenery.Undrawn = undrawn ?? [];
        foreach (var scene in new[] { chunk.Scene, chunk.AlternateScene, chunk.Fill }.OfType<RecordId>())
        {
            if (models.Instantiate(scene) is not { } node)
                continue;
            scenery._opened.Cut(node, node.Transform, scenery.Undrawn);
            scenery.Root.AddChild(node);
            scenery.Scenes.Add(node);
            if (models.Scrolls.Attach(scene, node) is { } scrolling)
                scenery.Own.Add(scrolling);
        }

        scenery.Root.AddChild(scenery._placed);
        foreach (var o in chunk.Objects.OfType<SceneObject>())
        {
            if (placed(o))
                scenery._placed.AddChild(scenery.Place(plugins, models, o, model?.Invoke(o) ?? o.Nearest(opened: false, destroyed: false), particles).Node);
        }
        scenery.Billboards = global::HBHT.Views.Billboards.Facings(scenery.Root);
        return scenery;
    }

    /// <summary>Where it isn't drawn, in its coordinates.</summary>
    public IReadOnlyList<OpeningBox> Undrawn { get; private set; } = [];

    private readonly OpenedScenery _opened = new();

    /// <summary>Has what it draws cut where it's not to be drawn now, in place of where it wasn't, and nothing else of it changed.</summary>
    public void Open(IReadOnlyList<OpeningBox> undrawn)
    {
        if (undrawn.SequenceEqual(Undrawn))
            return;
        Undrawn = undrawn;
        _opened.Mend();
        foreach (var scene in Scenes)
            _opened.Cut(scene, scene.Transform, undrawn);
        foreach (var placed in Objects)
        {
            for (var i = 0; i < placed.Levels.Length; i++)
            {
                if (placed.Levels[i] is { } level)
                    CutPlaced(placed.Object, placed.Node, level.Node, level.Animator is not null);
            }
        }
    }

    private void CutPlaced(SceneObject o, Node3D node, Node3D level, bool isActor)
    {
        if (!isActor && OpeningBox.Opens(o))
            _opened.Cut(level, node.Transform * level.Transform, Undrawn);
    }

    /// <summary>
    /// Shows the levels of detail of each scene object that the original would draw from this
    /// view, faded as it fades them (<see cref="SceneObjectFade"/>). Godot draws a faded one
    /// blended, after the opaque scenery, without writing depth, as the original does, and its
    /// cut-outs blended rather than cut (<see cref="N64Material.Faded"/>).
    /// </summary>
    public void Fade(in SceneView view, ObjectDistance range)
    {
        Span<byte> alphas = stackalloc byte[3];
        foreach (var placed in Objects)
        {
            SceneObjectFade.Alphas(placed.Object, placed.Origin, view, alphas, range);
            for (var i = 0; i < placed.Levels.Length; i++)
            {
                if (placed.Levels[i] is { } level && level.Alpha != alphas[i])
                    level.Show(alphas[i]);
            }
        }
    }

    /// <summary>The scenes that scroll textures and are drawn with the chunk: its own, and the levels of detail last shown.</summary>
    public IEnumerable<ScrollingScene> Scrolling()
    {
        foreach (var scene in Own)
            yield return scene;
        foreach (var placed in Objects)
        {
            foreach (var level in placed.Levels)
            {
                if (level is { Alpha: > 0, Scrolling: { } scrolling })
                    yield return scrolling;
            }
        }
    }

    /// <summary>Takes a placed scene object out of the scenery, as one that's no longer active, such as a path light put out.</summary>
    public void Remove(int index)
    {
        if (Find(index) is { } placed)
            Remove(placed);
    }

    /// <summary>Takes a placed scene object out of the scenery, whatever its index is by now, as after an edit to the chunk.</summary>
    public void Remove(PlacedObject placed)
    {
        Objects.Remove(placed);
        Billboards.RemoveAll(placed.Node.IsAncestorOf);
        placed.Node.QueueFree();
    }

    /// <summary>Places a scene object that has come since the scenery was built, its nearest level showing <paramref name="first"/>, hidden until <see cref="Fade"/> shows it.</summary>
    public void Add(PluginSet plugins, Models models, SceneObject o, SceneModel first, bool particles = true)
    {
        var placed = Place(plugins, models, o, first, particles);
        _placed.AddChild(placed.Node);
        Billboards.AddRange(global::HBHT.Views.Billboards.Facings(placed.Node));
    }

    /// <summary>The placed scene object at an index in the chunk's map, if it's placed.</summary>
    public PlacedObject? Find(int index) => Objects.FirstOrDefault(p => p.Object.Index == index);

    /// <summary>
    /// A scene object's levels of detail, each hidden, the nearest showing <paramref name="first"/>. The core's
    /// <see cref="Core.Chunks.ChunkSurfaces"/>, which rain lands on, places the nearest level the same way.
    /// </summary>
    private PlacedObject Place(PluginSet plugins, Models models, SceneObject o, SceneModel first, bool particles)
    {
        var q = o.Orientation();
        var node = new Node3D
        {
            Name = $"Object {o.Index}",
            Transform = new Transform3D(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)) * Basis.FromScale(o.Scale.ToGodot()),
                o.Position.ToGodot()),
        };
        var levels = new Level?[o.Models.Count];
        for (var i = 0; i < levels.Length; i++)
        {
            var model = i == 0 ? first : o.Models[i];
            if (Instantiate(plugins, models, model.Model, o.Flags, particles) is not ({ } instance, var animator))
                continue;
            // The original averages a tinted object's tint with the scenery's (SetSceneColors).
            // Actors are lit instead.
            if (o.Flags.HasFlag(SceneObjectFlags.Tint) && o.Tint != default && model.Model.Type != RecordTypes.Actor)
                N64Material.SetObjectTint(instance, Color.Color8(o.Tint.R, o.Tint.G, o.Tint.B));
            instance.Visible = false;
            node.AddChild(instance);
            CutPlaced(o, node, instance, model.Model.Type == RecordTypes.Actor);
            var scene = model.Model.Type == RecordTypes.Actor ? plugins.Get<ActorRecord>(model.Model).Scene : model.Model;
            levels[i] = new Level(instance, models.Scrolls.Attach(scene, instance)) { Animator = animator };
        }
        var placed = new PlacedObject(o, node, Root.Position, levels);
        Objects.Add(placed);
        return placed;
    }

    /// <summary>
    /// A scene object's model. Its actors are lit by the tint and the sun, unless they're
    /// fullbright, when they're tinted like scenery (<c>set_sun_light</c>).
    /// </summary>
    private static (Node3D Node, ActorAnimator? Animator)? Instantiate(PluginSet plugins, Models models, RecordId model, SceneObjectFlags flags,
        bool particles)
    {
        if (model.Type != RecordTypes.Actor)
            return models.Instantiate(model) is { } node ? (node, null) : null;
        var lighting = flags.HasFlag(SceneObjectFlags.Fullbright) ? N64Material.Lighting.Scenery : N64Material.Lighting.SceneObject;
        return models.InstantiateActor(plugins.Get<ActorRecord>(model), lighting, particles: particles);
    }

    /// <summary>
    /// The assets a chunk's scenery copies: its scenes and the models of its scene objects, actors as they are. For parsing
    /// them ahead of time (<see cref="Models.Warm"/>).
    /// </summary>
    public static IEnumerable<RecordId> Assets(ChunkRecord chunk)
    {
        foreach (var scene in chunk.AllScenes)
            yield return scene;
        foreach (var model in chunk.Objects.OfType<SceneObject>().SelectMany(o => o.Models).Select(m => m.Model).Distinct())
            yield return model;
    }
}

/// <summary>A scene object's node and its levels of detail, nearest first.</summary>
public sealed class PlacedObject(SceneObject o, Node3D node, Vector3 origin, Level?[] levels)
{
    public SceneObject Object { get; } = o;

    /// <summary>The object's node, under its chunk's, which holds a node per level.</summary>
    public Node3D Node { get; } = node;

    /// <summary>Its chunk's origin.</summary>
    public System.Numerics.Vector3 Origin { get; } = origin.ToNumerics();

    /// <summary>Null where the model has no asset.</summary>
    public Level?[] Levels { get; } = levels;
}

/// <summary>A level of detail's model, and the alpha it was last drawn at.</summary>
public sealed class Level(Node3D node, ScrollingScene? scrolling)
{
    public Node3D Node { get; } = node;
    public GeometryInstance3D[] Meshes { get; } = [.. Nodes.FindAll<GeometryInstance3D>(node)];
    public ScrollingScene? Scrolling { get; } = scrolling;

    /// <summary>An actor's state machine, which a trigger can ask for an animation.</summary>
    public ActorAnimator? Animator { get; init; }

    public byte Alpha { get; private set; }

    /// <summary>Whether <see cref="Show"/> has drawn it at <see cref="Alpha"/> yet.</summary>
    private bool _shown;

    /// <summary>Where it's drawn as one thing while it's faded, or 0 for each of its surfaces blended (<see cref="N64Material.LayerAt"/>).</summary>
    public int Layer { get; private set; }

    /// <summary>
    /// Shows the model at an alpha, hiding it at 0, and its actor's particles with it: drawn at that alpha, and not at all
    /// at 0 (<see cref="HBHT.Core.Particles.IParticleAnchor.Alpha"/>, the user's choice).
    /// </summary>
    /// <param name="layer">Where it's drawn as one thing while it's faded (<see cref="N64Material.LayerAt"/>), or 0 to blend each of its surfaces, as the original does.</param>
    public void Show(byte alpha, int layer = 0)
    {
        if (Animator?.Particles is { } particles)
            particles.Alpha = alpha;
        // Shown at this alpha already: its meshes are as they were. Each change is a call into Godot a mesh.
        var faded = alpha is > 0 and < 0xFF;
        layer = faded ? layer : 0;
        if (_shown && alpha == Alpha && layer == Layer)
            return;
        _shown = true;
        if (faded != (Alpha is > 0 and < 0xFF) || layer != Layer)
        {
            // Its opaque surfaces and cut-outs are drawn through their faded copies (N64Material.Faded).
            foreach (var mesh in Meshes)
            {
                if (mesh is MeshInstance3D instance)
                    N64Material.SetFaded(instance, faded, layer);
            }
        }
        Node.Visible = alpha != 0;
        (Alpha, Layer) = (alpha, layer);
        N64Material.SetFade(Meshes, faded ? alpha / 255f : 1);
    }
}
