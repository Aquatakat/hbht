using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;
using Numerics = System.Numerics;

namespace HBHT.Editor;

/// <summary>
/// Draws models' pictures, each in a small world of its own that's drawn once. All that can be done on another thread is: reading the model, posing it and choosing where to look from. What's left for
/// the window's own thread, putting it in the world and drawing it, is for one model a frame.
/// </summary>
/// <param name="turn">Waits for a moment to do a model's share of a frame in.</param>
internal sealed partial class PictureStudio(Func<Task> turn) : Node
{
    /// <summary>What's behind a model.</summary>
    public static readonly Color Behind = new(0.235f, 0.25f, 0.29f);

    // What's behind a spell's light, which shows little by day.
    private static readonly Color Dark = new(0.075f, 0.08f, 0.1f);

    // As much of a picture, of 1, as is nothing to see, and as is enough not to look for a better one.
    private const float Nothing = 0.0005f, Enough = 0.05f;

    // By how large they draw.
    private readonly Dictionary<int, Stack<Stand>> _free = [];

    public PictureStudio() : this(() => Task.CompletedTask)
    {
    }

    private sealed class Stand
    {
        public required SubViewport World { get; init; }
        public required Camera3D Camera { get; init; }
        public required Godot.Environment Sky { get; init; }
    }

    /// <summary>A model that's been read and posed, out of the tree.</summary>
    private sealed class Model
    {
        public required Node3D Node { get; init; }
        public required GlbScene File { get; init; }
        public GlbScene? Head { get; init; }
        public ActorAnimator? Animator { get; init; }
        public required List<PictureTriangle> Triangles { get; set; }
        public required List<Node3D> Facings { get; init; }
        public Camera3D? Camera { get; init; }
        public MirroredMeshes? Mirrored { get; init; }
    }

    /// <summary>Draws a model. Null is for one with nothing to see.</summary>
    /// <param name="scene">Its file, read.</param>
    /// <param name="size">The picture's width and height, in pixels.</param>
    /// <exception cref="InvalidDataException">It can't be drawn, in words for whoever looks at the list.</exception>
    public async Task<Image?> DrawAsync(ModelPicture what, PluginSet plugins, byte[] scene, byte[]? head, int size)
    {
        var model = await Task.Run(() => Read(what, scene, head));
        try
        {
            // Its own camera may look at nothing as its animation starts, and a spell's light has yet to come then, or is all sparks.
            var (best, most) = ((Image?)null, 0f);
            foreach (var way in Ways(what, model))
            {
                var (image, seen) = await ShotAsync(what, plugins, model, way, size);
                if (seen > most)
                    (best, most) = (image, seen);
                if (most >= Enough)
                    break;
            }
            return best;
        }
        finally
        {
            model.Node.QueueFree();
            model.File.Dispose();
            model.Head?.Dispose();
        }
    }

    private enum Way { OwnCamera, Plain, Midway, Late }

    private static IEnumerable<Way> Ways(ModelPicture what, Model model)
    {
        if (what.HasCamera && model.Camera is not null)
            yield return Way.OwnCamera;
        if (model.Triangles.Count > 0)
            yield return Way.Plain;
        if (model.Animator is null || what.IsSomeone)
            yield break;
        yield return Way.Midway;
        yield return Way.Late;
    }

    // ---- On another thread -----------------------------------------------------------------------------------------------

    private static Model Read(ModelPicture what, byte[] scene, byte[]? head)
    {
        // A spell's light may go on to another of its animations to have something to show.
        var file = GlbScene.Parse(what.IsSomeone || what.Actor is null ? GlbTrim.OneAnimation(scene, what.Animation) : scene);
        var node = file.HasBinaryChunk ? GlbFile.Load(file, what.Textures, out var error) ?? throw new InvalidDataException($"Godot can't read it ({error}).") : GlbFile.LoadNodes(file, "scene");
        GlbScene? headFile = null;
        if (head is not null)
        {
            headFile = GlbScene.Parse(head);
            if (GlbFile.Load(headFile, what.Textures, out _) is { } headNode)
                Models.PutHead(node, new ActorHead(what.Scene, what.Locator), headNode);
        }
        var animator = what.Actor is { } actor && file.HasAnimator ? ActorAnimator.Create(node, actor, file, new Lcg(0)) : null;
        // As its animations and its author leave it: nobody's told to smile for a picture.
        if (file.Face is { Shapes.Count: > 0 } face && ShapedMeshes.For(node, face.Shapes) is { } shaped)
        {
            var weights = new float[face.Shapes.Count];
            face.At(what.Animation is { } played && SceneNames.TryAnimation(played, out var id) ? id : null, 0, weights);
            shaped.Set(weights);
        }
        if (animator is not null)
            animator.Driven = true;
        var player = Nodes.FindAll<AnimationPlayer>(node).FirstOrDefault();
        if (player is not null)
        {
            player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            if (animator is null && player.GetAnimationList().FirstOrDefault(n => n != "RESET") is { } first)
            {
                player.Play(what.Animation is { } own && player.HasAnimation(own) ? own : first);
                player.Seek(0, update: true);
                TransformTracks.Apply(player, file.Driven);
                SkinnedMeshes.For(node, file.Extras)?.Update();
            }
        }
        N64Material.SetLighting(node, N64Material.Lighting.Own);
        var facings = Billboards.Facings(node);
        foreach (var facing in facings)
            facing.TopLevel = true;
        return new Model
        {
            Node = node, File = file, Head = headFile, Animator = animator, Triangles = TrianglesOf(node, file, headFile), Facings = facings, Camera = Nodes.FindAll<Camera3D>(node).FirstOrDefault(),
            Mirrored = animator is null ? MirroredMeshes.For(node, file.Extras) : null,
        };
    }

    private static List<PictureTriangle> TrianglesOf(Node3D node, params ReadOnlySpan<GlbScene?> files)
    {
        var triangles = new List<PictureTriangle>();
        foreach (var file in files)
        {
            if (file is not null)
                TrianglesOf(file.Reader, node, triangles);
        }
        return triangles;
    }

    /// <summary>The triangles of a file's meshes, where the nodes that have them stand. They're read from the file, as Godot would fetch them from the graphics card.</summary>
    private static void TrianglesOf(GlbReader file, Node3D root, List<PictureTriangle> into)
    {
        if (!file.Root.TryGetProperty("nodes", out var nodes) || !file.Root.TryGetProperty("meshes", out var meshes))
            return;
        var byName = new Dictionary<string, int>();
        foreach (var node in nodes.EnumerateArray())
        {
            if (node.TryGetProperty("mesh", out var mesh) && node.TryGetProperty("name", out var name))
                byName.TryAdd(name.GetString()!, mesh.GetInt32());
        }
        var read = new Dictionary<int, List<PictureTriangle>>();
        Walk(root, Transform3D.Identity);

        void Walk(Node node, Transform3D at)
        {
            if (node is Node3D n)
            {
                if (!n.Visible)
                    return;
                if (n.Transform.Basis.Determinant() == 0)
                    return;
                // A card that turns to whoever looks at it is taken as facing the front, at its size.
                at = n.TopLevel ? new Transform3D(Basis.FromScale(at.Basis.Scale), at.Origin) : at * n.Transform;
                if (n is MeshInstance3D && byName.TryGetValue(n.Name.ToString(), out var mesh))
                {
                    if (!read.TryGetValue(mesh, out var own))
                        read[mesh] = own = Mesh(meshes[mesh]);
                    foreach (var t in own)
                        into.Add(new PictureTriangle((at * t.A.ToGodot()).ToNumerics(), (at * t.B.ToGodot()).ToNumerics(), (at * t.C.ToGodot()).ToNumerics(), t.IsTwoSided));
                }
            }
            foreach (var child in node.GetChildren())
                Walk(child, at);
        }

        List<PictureTriangle> Mesh(System.Text.Json.JsonElement mesh)
        {
            var found = new List<PictureTriangle>();
            foreach (var primitive in mesh.GetProperty("primitives").EnumerateArray())
            {
                if (primitive.TryGetProperty("mode", out var mode) && mode.GetInt32() != 4)
                    continue;
                var p = file.Floats(primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32());
                var indices = primitive.TryGetProperty("indices", out var ix) ? file.Indices(ix.GetInt32()) : null;
                var isTwoSided = primitive.TryGetProperty("material", out var m) && file.Root.GetProperty("materials")[m.GetInt32()].TryGetProperty("doubleSided", out var two) && two.GetBoolean();
                var count = indices?.Length ?? p.Length / 3;
                Numerics.Vector3 At(int i) => indices is null ? new(p[3 * i], p[3 * i + 1], p[3 * i + 2]) : new(p[3 * indices[i]], p[3 * indices[i] + 1], p[3 * indices[i] + 2]);
                for (var i = 0; i + 2 < count; i += 3)
                    found.Add(new PictureTriangle(At(i), At(i + 1), At(i + 2), isTwoSided));
            }
            return found;
        }
    }

    // ---- On the window's -------------------------------------------------------------------------------------------------

    private async Task<(Image? Image, float Seen)> ShotAsync(ModelPicture what, PluginSet plugins, Model model, Way way, int size)
    {
        await turn();
        if (!_free.TryGetValue(size, out var free))
            _free[size] = free = [];
        var stand = free.Count > 0 ? free.Pop() : NewStand(size);
        ParticlesView? particles = null;
        try
        {
            var points = new List<Numerics.Vector3>();
            stand.World.AddChild(model.Node);
            model.Mirrored?.Update();
            if (way is Way.Midway or Way.Late)
                points.AddRange(GoOn(what, plugins, model, stand, way, out particles));
            var camera = stand.Camera;
            if (way == Way.OwnCamera)
            {
                camera = model.Camera!;
            }
            else if (PictureAngle.Of(model.Triangles, points, what.IsSomeone) is { } angle)
            {
                camera.Quaternion = new Basis(Vector3.Up, angle.Yaw).GetRotationQuaternion() * new Quaternion(Vector3.Right, angle.Pitch);
                camera.Position = angle.Eye.ToGodot();
                var depth = Math.Max(angle.Far - angle.Near, angle.Near * 0.01f);
                (camera.Near, camera.Far) = (Math.Max(angle.Near - depth * 0.05f, angle.Far / 5000), angle.Far + depth * 0.1f);
            }
            else
            {
                return (null, 0);
            }
            camera.MakeCurrent();
            var behind = way is Way.Midway or Way.Late ? Dark : Behind;
            stand.Sky.BackgroundColor = behind;
            // From over the shoulder of whoever looks, wherever that is.
            N64Material.SetOwnLights(model.Node, new Color(0.5f, 0.5f, 0.5f), (new Color(0.6f, 0.6f, 0.58f), camera.GlobalBasis * new Vector3(-0.5f, 0.8f, 0.7f)), (new Color(0.12f, 0.12f, 0.15f), camera.GlobalBasis * new Vector3(0.9f, -0.1f, 0.3f)));
            Billboards.Face(model.Facings, camera.GlobalPosition);
            particles?._Process(0);
            stand.World.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var image = await ReadAsync(stand.World);
            var seen = await Task.Run(() =>
            {
                var seen = Seen(image, behind);
                // What's behind has no alpha as it's read, and it's part of the picture.
                image.Convert(Image.Format.Rgb8);
                return seen;
            });
            return (image, seen >= Nothing ? seen : 0);
        }
        finally
        {
            if (model.Node.GetParent() is { } parent)
                parent.RemoveChild(model.Node);
            particles?.QueueFree();
            free.Push(stand);
        }
    }

    /// <summary>Lets an actor go on, part of the way through what it does or most of it, with what it gives off, and says where that is.</summary>
    private static List<Numerics.Vector3> GoOn(ModelPicture what, PluginSet plugins, Model model, Stand stand, Way way, out ParticlesView? particles)
    {
        var animator = model.Animator!;
        var view = particles = what.Emitters is null ? null : new ParticlesView(plugins) { TickFraction = () => 0 };
        if (view is not null)
        {
            stand.World.AddChild(view);
            animator.Particles = view.For(what.Actor!, model.Node);
        }
        // What it's asked for first that something comes of: an emitter waits for its own request.
        int[] requests = [.. (what.Emitters?.Emitters ?? []).Select(e => e.Request).OfType<RecordId>().Select(Requests.Number).Distinct().Order()];
        foreach (var request in requests.Length == 0 ? [0] : requests)
        {
            animator.Request = request;
            animator.Particles?.Entered(request);
            var ticks = Math.Clamp(animator.StateLength * (way == Way.Midway ? 4 : 8) / 10, way == Way.Midway ? 24 : 60, 240);
            for (var tick = 0; tick < ticks; tick++)
            {
                animator.TickMotion(request);
                view?.Step();
            }
            if (view is null || view.Head.Sprites.Count > 0)
                break;
        }
        animator.Particles = null;
        model.Triangles = TrianglesOf(model.Node, model.File, model.Head);
        var points = new List<Numerics.Vector3>();
        foreach (var s in view?.Head.Sprites ?? [])
        {
            var half = Math.Max(s.Size.X, s.Size.Y) / 2;
            points.Add(s.Position + new Numerics.Vector3(half));
            points.Add(s.Position - new Numerics.Vector3(half));
        }
        return points;
    }

    private Stand NewStand(int size)
    {
        var world = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, Size = new Vector2I(size, size), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, HandleInputLocally = false, GuiDisableInput = true };
        var sky = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color };
        world.AddChild(new WorldEnvironment { Environment = sky });
        // The project's physics interpolation would have the camera still on its way from the model before.
        world.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        var camera = new Camera3D { Fov = PictureAngle.Fov, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
        world.AddChild(camera);
        AddChild(world);
        return new Stand { World = world, Camera = camera, Sky = sky };
    }

    /// <summary>What was drawn, once the graphics card has it ready: waiting on it there and then would hold the frame up.</summary>
    private static Task<Image> ReadAsync(SubViewport world)
    {
        var (texture, size) = (world.GetTexture(), world.Size);
        if (RenderingServer.GetRenderingDevice() is not { } device)
            return Task.FromResult(texture.GetImage());
        var read = new TaskCompletionSource<Image>(TaskCreationOptions.RunContinuationsAsynchronously);
        var error = device.TextureGetDataAsync(RenderingServer.TextureGetRdTexture(texture.GetRid()), 0, Callable.From((byte[] data) =>
        {
            if (data.Length == size.X * size.Y * 4)
                read.TrySetResult(Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgba8, data));
            else
                read.TrySetException(new InvalidDataException($"The picture came as {data.Length} bytes."));
        }));
        return error == Error.Ok ? read.Task : Task.FromResult(texture.GetImage());
    }

    /// <summary>How much there is in a picture, of 1: how much of it stands out from what's behind it, and how far. A bubble that can hardly be told is little, however large.</summary>
    private static float Seen(Image image, Color behind)
    {
        var data = image.GetData();
        var (r, g, b) = (behind.R8, behind.G8, behind.B8);
        var seen = 0f;
        for (var i = 0; i + 3 < data.Length; i += 4)
        {
            var apart = Math.Abs(data[i] - r) + Math.Abs(data[i + 1] - g) + Math.Abs(data[i + 2] - b);
            if (apart > 9)
                seen += Math.Min(apart / 80f, 1);
        }
        return seen / (image.GetWidth() * image.GetHeight());
    }
}
