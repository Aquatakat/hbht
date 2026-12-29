namespace HBHT.Plugins.Assets;

/// <summary>
/// A scene's glTF binary, parsed once for what Godot's importer doesn't keep: its <see cref="SceneExtras"/>, the actor clips of
/// a root transform, its transforms (<see cref="SceneSkeleton"/>) and what its animations drive (<see cref="DrivenNodes"/>), each
/// read once as it's first asked for. The core's <c>ActorScenes</c> holds one per scene for a plugin set, and the views'
/// <c>GlbScene</c> is one. Safe across threads. The owner disposes it.
/// </summary>
public class SceneAsset : IDisposable
{
    private readonly Dictionary<int, ActorClips> _clips = [];
    private SceneSkeleton? _skeleton;
    private DrivenNodes? _driven;
    private SceneJoints? _joints;
    private (SceneFace? Face, bool IsRead) _face;

    protected SceneAsset(byte[] glb)
    {
        // A mod's model may be anyone's glTF.
        Bytes = glb = OrdinaryModel.Read(glb);
        Reader = GlbReader.Parse(glb);
        Extras = SceneExtras.Read(Reader);
    }

    /// <summary>Parses a binary glTF. Throws <see cref="InvalidDataException"/> if it isn't one, or is a mod's that can't be drawn (<see cref="OrdinaryModel"/>).</summary>
    public static SceneAsset Parse(byte[] glb) => new(glb);

    /// <summary>The binary, for Godot's own glTF import: the file's, or what <see cref="OrdinaryModel"/> made of it.</summary>
    public byte[] Bytes { get; }

    /// <summary>The binary's JSON and accessors.</summary>
    public GlbReader Reader { get; }

    /// <summary>What the importer keeps in the scene's extras.</summary>
    public SceneExtras Extras { get; }

    /// <summary>Whether the binary has geometry, which a scene with none doesn't (and Godot's reader warns about).</summary>
    public bool HasBinaryChunk => Reader.HasBinaryChunk;

    /// <summary>
    /// Whether an actor of the scene has an animator in the views, and so a motion in the core: the scene has a glTF animation,
    /// which Godot gives an animation player, or still animations.
    /// </summary>
    public bool HasAnimator =>
        Extras.StillAnimations.Count > 0 || Reader.Root.TryGetProperty("animations", out var animations) && animations.GetArrayLength() > 0;

    /// <summary>The scene's animations by their records, moving or still.</summary>
    public IEnumerable<RecordId> Animations => (Reader.Root.TryGetProperty("animations", out var animations) ? animations.EnumerateArray().Select(GlbReader.AnimationOf).OfType<RecordId>() : [])
        .Concat(Extras.StillAnimations.Select(a => a.Animation));

    /// <summary>Refuses, as an <see cref="InvalidDataException"/>, a file with an image that can't be drawn.</summary>
    internal void CheckImages()
    {
        var count = Reader.Root.TryGetProperty("images", out var images) ? images.GetArrayLength() : 0;
        for (var i = 0; i < count; i++)
        {
            if (ImageHeader.Problem(Reader.Image(i)) is { } problem)
                throw new InvalidDataException($"Its image {i}: {problem}");
        }
    }

    /// <summary>The scene's animations for an actor rooted at <paramref name="rootTransform"/>, read once.</summary>
    public ActorClips Clips(int rootTransform)
    {
        // Under a lock, as scenery is built off the main thread too, and battles' bodies side by side.
        lock (_clips)
        {
            if (!_clips.TryGetValue(rootTransform, out var clips))
                _clips[rootTransform] = clips = ActorClips.Read(Reader, Extras, rootTransform);
            return clips;
        }
    }

    /// <summary>The scene's transforms, which the core poses a locator by, read once.</summary>
    public SceneSkeleton Skeleton
    {
        get
        {
            lock (_clips)
                return _skeleton ??= SceneSkeleton.Read(Reader);
        }
    }

    /// <summary>The scene's transforms as joints, with its hands, read once.</summary>
    public SceneJoints Joints
    {
        get
        {
            lock (_clips)
                return _joints ??= SceneJoints.Read(Reader);
        }
    }

    /// <summary>The scene's shape keys and the poses of its face, read once, or null for one with none, as all of the game's are.</summary>
    public SceneFace? Face
    {
        get
        {
            lock (_clips)
            {
                if (!_face.IsRead)
                    _face = (SceneFace.Read(Reader), true);
                return _face.Face;
            }
        }
    }

    /// <summary>What each of the scene's animations drives, with the nodes' rest values, read once (the views' <c>TransformTracks</c>).</summary>
    public DrivenNodes Driven
    {
        get
        {
            lock (_clips)
                return _driven ??= DrivenNodes.Read(Reader);
        }
    }

    public void Dispose()
    {
        Reader.Dispose();
        GC.SuppressFinalize(this);
    }
}
