using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>The 3D scenes of one menu's (<see cref="MenuShownScene"/>), each posed as the menu says and drawn on a viewport of its own, as large as its element is on the screen (docs/systems/menus.md#scenes).</summary>
internal sealed class MenuSceneViews(Node holder, PluginSet plugins, Func<Models> models, Func<Vector2> pixels, Func<float> scale) : IMenuScenes
{
    private readonly Dictionary<(string Element, int Copy), (MenuScene Of, MenuSceneView? View)> _views = [];

    /// <summary>An element's as it is now, or null for one that there's no scene for.</summary>
    public MenuSceneView? Of(MenuShownScene scene)
    {
        // Where a part is can't be told until then.
        if (!holder.IsInsideTree())
            return null;
        if (!_views.TryGetValue((scene.Element, scene.Copy), out var known) || known.Of != scene.Record)
        {
            known.View?.Free();
            known = _views[(scene.Element, scene.Copy)] = (scene.Record, MenuSceneView.Make(plugins, models(), scene));
            if (known.View is { } made)
                holder.AddChild(made.Port);
        }
        known.View?.Show(scene, pixels(), scale());
        return known.View;
    }

    public System.Numerics.Vector2? PlaceOf(MenuShownScene scene, string part) => Of(scene)?.PlaceOf(scene.PartOf(part)) is { } at ? new(at.X, at.Y) : null;

    /// <summary>Lets go of the copies that an element had as it changed, once it has. Each element keeps its own, there or not, as another takes a while to make.</summary>
    public void LetGo(IReadOnlyList<MenuPiece> pieces)
    {
        foreach (var (key, (_, view)) in _views)
        {
            if (key.Copy == 0 || pieces.Any(p => p.Scene is { } scene && scene.Element == key.Element && scene.Copy == key.Copy))
                continue;
            view?.Free();
            _views.Remove(key);
        }
    }
}

/// <summary>An element's scene: a copy of it, posed at any time of what it plays, and the viewport and camera that draw it.</summary>
internal sealed class MenuSceneView
{
    private const int MostPixels = 4096;

    private readonly PosedScene _scene;
    private readonly Camera3D _camera;
    private readonly Dictionary<string, List<MeshInstance3D>> _parts = new(StringComparer.Ordinal);
    private Vector3 _from, _aim;
    private readonly Aabb _all;
    private (RecordId? Animation, float Frame, float X, float Turn, MenuRect Room, Vector2 Pixels, float Scale)? _shown;
    private Vector2 _perUnit = Vector2.One, _corner;

    private MenuSceneView(PosedScene scene, MenuShownScene shown, SceneExtras extras, Func<string, string> nodeOf)
    {
        _scene = scene;
        var environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, BackgroundColor = Colors.Transparent };
        OnScreenOutput.Apply(environment);
        // It's posed to be drawn as it is. Interpolated, it would be a tick behind.
        Port = new SubViewport { OwnWorld3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off };
        // A scene's own camera is the original's export of it.
        foreach (var camera in Nodes.FindAll<Camera3D>(scene.Node))
            camera.Free();
        Light(scene.Node, extras, shown.Record.Light);
        if (shown.Shows is { } shows)
        {
            List<string> names = [.. shows.Select(nodeOf)];
            foreach (var mesh in Nodes.FindAll<MeshInstance3D>(scene.Node))
                mesh.Visible = names.Exists(n => IsUnder(mesh, n));
        }
        NodeOf = nodeOf;
        _camera = new Camera3D { Environment = environment };
        Port.AddChild(scene.Node);
        Port.AddChild(_camera);
        _camera.Current = true;
        (_from, _aim) = shown.Record.Camera is { } its ? (ToGodot(its.At), ToGodot(its.Aim ?? default)) : default;
        _all = Measured();
    }

    private Func<string, string> NodeOf { get; }

    /// <summary>The viewport.</summary>
    public SubViewport Port { get; }

    /// <summary>How large the picture is, in the menu's units.</summary>
    public Vector2 Size => Port.Size / _perUnit;

    /// <summary>How far the picture is drawn out to the side of its element, in the menu's units, as its camera has gone with a part.</summary>
    public float Shift { get; private set; }

    /// <summary>A copy of a menu's scene, or null where there's none to be had.</summary>
    public static MenuSceneView? Make(PluginSet plugins, Models models, MenuShownScene shown)
    {
        if (shown.Scene is not { } id || PosedScene.Of(models, id) is not { } scene || models.Glb(id) is not { } glb)
            return null;
        if (shown.Head is { } head && models.Instantiate(head.Scene) is { } headNode)
            Models.PutHead(scene.Node, head, headNode);
        N64Material.SetLighting(scene.Node, N64Material.Lighting.Own);
        // What a mod's author called a bone is a transform by its number in the scene.
        return new MenuSceneView(scene, shown, glb.Extras, name => SceneJoints.For(plugins, id)?.Named(name) is { } joint ? SceneNames.Transform(joint.Transform) : name);
    }

    public void Free()
    {
        Port.GetParent()?.RemoveChild(Port);
        Port.QueueFree();
    }

    /// <summary>Poses it and aims its camera, and has it drawn, where it's otherwise than it was.</summary>
    /// <param name="pixels">How many of the screen's pixels one of the menu's units is.</param>
    /// <param name="scale">How many of the menu's units a pixel of a screen of its style's lines is.</param>
    public void Show(MenuShownScene shown, Vector2 pixels, float scale)
    {
        var now = (shown.Animation, shown.Frame, shown.X, shown.Turn, shown.Room, pixels, scale);
        if (now == _shown)
            return;
        _shown = now;
        var room = shown.Room;
        // One that's looked at so closely that it would be larger than a viewport can be is drawn coarser.
        pixels *= Math.Min(1, MostPixels / Math.Max(Math.Max(room.Width * pixels.X, room.Height * pixels.Y), 1));
        var size = new Vector2I(Math.Clamp(Mathf.CeilToInt(room.Width * pixels.X - 0.001f), 1, MostPixels), Math.Clamp(Mathf.CeilToInt(room.Height * pixels.Y - 0.001f), 1, MostPixels));
        if (Port.Size != size)
            Port.Size = size;
        _corner = new Vector2(room.Left, room.Top);
        _perUnit = pixels;
        _scene.Node.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(shown.Turn)), new Vector3(shown.X, 0, 0));
        _scene.Pose(shown.Animation, FrameOf(shown));
        Aim(shown, size, scale);
        Port.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    /// <summary>The frame of its animation: no further than its last, or for one that goes on, over from its first.</summary>
    private double FrameOf(MenuShownScene shown)
    {
        if (shown.Animation is not { } animation || _scene.LengthOf(animation) is not (> 0 and var length))
            return 1;
        return shown.Loops ? 1 + (shown.Frame - 1) % length : Math.Clamp(shown.Frame, 1, length);
    }

    private void Aim(MenuShownScene shown, Vector2I size, float scale)
    {
        var camera = shown.Record.Camera;
        if (camera is null)
            (_from, _aim) = AllInSight(shown.Turn, size);
        var fov = Math.Clamp(camera?.Fov ?? DefaultFov, 1, 170);
        // How many pixels a unit is across, one unit away, which is the same however tall the element is.
        var tall = camera?.Tall is { } own ? own * scale * _perUnit.Y : size.Y;
        var across = tall / (2 * MathF.Tan(Mathf.DegToRad(fov / 2)));
        var away = Math.Max((_aim - _from).Length(), 0.001f);
        (_camera.Fov, _camera.Near, _camera.Far) = (Math.Clamp(Mathf.RadToDeg(2 * MathF.Atan(size.Y / 2f / across)), 1, 179), away / 27, away / 27 * 256);
        _camera.Transform = Looking(_from, _aim);
        Shift = 0;
        if (camera?.Follow is not { } follow || Middle(shown.PartOf(follow.Part)) is not { } part)
            return;
        // Along the scene's own side, as the scene is moved.
        var beyond = Math.Min(0, part.X - follow.Left ?? 0) + Math.Max(0, part.X - follow.Right ?? 0);
        var depth = Math.Max((part - _from).Dot((_aim - _from).Normalized()), 0.001f);
        _camera.Position = _from + new Vector3(beyond, 0, 0);
        Shift = beyond * (follow.Scale * scale ?? across / depth / _perUnit.X);
    }

    /// <summary>A camera that looks at a point, upright, or looking straight down, with the scene's back at the top.</summary>
    private static Transform3D Looking(Vector3 from, Vector3 to)
    {
        if (from.X == to.X && from.Z == to.Z)
            return new Transform3D(from.Y >= to.Y ? new Basis(Vector3.Right, Vector3.Forward, Vector3.Up) : new Basis(Vector3.Right, Vector3.Back, Vector3.Down), from);
        return new Transform3D(Basis.LookingAt(to - from, Vector3.Up), from);
    }

    private const float DefaultFov = 45;

    /// <summary>What shows of it, as it stands to begin with.</summary>
    private Aabb Measured()
    {
        Aabb? all = null;
        foreach (var mesh in Nodes.FindAll<MeshInstance3D>(_scene.Node).Where(m => m.Visible && m.Mesh is not null))
        {
            var its = Within(mesh, _scene.Node) * mesh.GetAabb();
            all = all?.Merge(its) ?? its;
        }
        return all ?? new Aabb(-Vector3.One, Vector3.One * 2);
    }

    /// <summary>Where a camera in front of it is to have all of it in sight in an element of this shape. It's as far off whichever way it's turned, so one that spins stays the size it is.</summary>
    private (Vector3 From, Vector3 To) AllInSight(float turn, Vector2I size)
    {
        var (middle, round) = (_all.GetCenter().Rotated(Vector3.Up, Mathf.DegToRad(turn)), new Vector2(_all.Size.X, _all.Size.Z).Length() / 2);
        var reach = Math.Max(Math.Max(_all.Size.Y / 2, round * size.Y / size.X), 0.01f) * 1.05f;
        return (middle + new Vector3(0, 0, reach / MathF.Tan(Mathf.DegToRad(DefaultFov / 2)) + round), middle);
    }

    /// <summary>Where a part's middle is drawn, in the menu's units on its screen, or null for one it hasn't got.</summary>
    public Vector2? PlaceOf(string part) => Middle(part) is { } at ? _corner + _camera.UnprojectPosition(at) / _perUnit + new Vector2(Shift, 0) : null;

    /// <summary>A part's middle in the scene: of what's drawn of it, or of one that draws nothing by itself, as a bone, where it is.</summary>
    private Vector3? Middle(string part)
    {
        var name = NodeOf(part);
        if (!_parts.TryGetValue(name, out var meshes))
            _parts[name] = meshes = [.. Nodes.FindAll<MeshInstance3D>(_scene.Node).Where(m => m.Mesh is not null && IsUnder(m, name))];
        if (meshes.Count == 0)
            return Nodes.FindAll<Node3D>(_scene.Node).FirstOrDefault(n => n.Name == name) is { } node ? node.GlobalPosition : null;
        if (meshes is [var only])
            return only.GlobalTransform * only.GetAabb().GetCenter();
        return meshes.Select(m => m.GlobalTransform * m.GetAabb()).Aggregate((a, b) => a.Merge(b)).GetCenter();
    }

    private static bool IsUnder(Node node, string name) => node.Name == name || node.GetParent() is { } parent and not Godot.Viewport && IsUnder(parent, name);

    private static Transform3D Within(Node3D node, Node3D root) => node == root || node.GetParent() is not Node3D parent ? root == node ? Transform3D.Identity : node.Transform : Within(parent, root) * node.Transform;

    private static Vector3 ToGodot(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>What lights one that says nothing of it: something from everywhere, and a lamp in front of it, over its left.</summary>
    private static readonly MenuLight FromTheFront = new(Ambient: new Rgba(130, 130, 130, 255), Lamps: [new(new Rgba(140, 140, 140, 255), new(-0.5f, 0.8f, 1))]);

    /// <summary>Lights it by what the menu says, with its scene's own lights where that says so, each of which shines along its node's −Z. Godot's are dropped, as the material lights it.</summary>
    private static void Light(Node3D scene, SceneExtras extras, MenuLight? by)
    {
        var there = Nodes.FindAll<Light3D>(scene);
        List<(Color, Vector3)> own = [];
        foreach (var (color, i) in extras.LightColors.Select((c, i) => (c, i)))
        {
            if (there.FirstOrDefault(l => l.Name == SceneNames.Light(i)) is { } light)
                own.Add((new Color(color.X, color.Y, color.Z), light.Transform.Basis.Z));
        }
        foreach (var light in there)
            light.Free();
        by ??= FromTheFront;
        if (!by.Own)
            own.Clear();
        N64Material.SetOwnLights(scene, by.Ambient is { } ambient ? UiPainter.Color8(ambient) : Colors.Black,
            [.. own.Concat((by.Lamps ?? []).Select(l => (UiPainter.Color8(l.Color), ToGodot(l.From)))).Take(N64Material.MaxLights)]);
    }
}
