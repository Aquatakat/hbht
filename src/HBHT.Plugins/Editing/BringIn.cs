using System.Text;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Editing;

/// <summary>What was brought in: the assets, each with its file, and the actor of a model that moves.</summary>
/// <param name="Made">Its assets' and its actor's IDs, what was brought in first.</param>
/// <param name="Says">What was made of it, a sentence each.</param>
public sealed record Brought(SessionChange Change, IReadOnlyList<RecordId> Made, IReadOnlyList<string> Says)
{
    public void Deconstruct(out SessionChange change, out IReadOnlyList<RecordId> made) => (change, made) = (Change, Made);
}

/// <summary>Brings a picture, a model or an animation from anywhere on the computer into the mod that's open (docs/systems/mod-writer.md#assets), for the editor and the command line.</summary>
public static class BringIn
{
    /// <summary>The kinds of file that can be brought in, by extension, without the point.</summary>
    public static IReadOnlyList<string> Extensions { get; } = ["png", "glb", "gltf"];

    /// <summary>
    /// The types an asset from a file may be, its first the usual one, or a <see cref="ModEditException"/> that says why there's none. A glTF with the parts of one of the game's models in it, as
    /// <see cref="AnimatedModel"/> wrote it out, is an animation and never a model, as the model in it isn't the mod's to have; and so is one with a shot's place in it, as <see cref="ShotModel"/> wrote that, a camera's move.
    /// </summary>
    public static IReadOnlyList<string> TypesFor(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant() switch
    {
        "png" => [RecordTypes.Image, RecordTypes.Texture],
        "glb" or "gltf" => IsMove(path) ? [RecordTypes.CameraMove] : IsAnimation(path) ? [RecordTypes.Animation] : [RecordTypes.Scene],
        "jpg" or "jpeg" or "webp" or "gif" or "bmp" or "tga" or "psd" or "kra" or "xcf" or "svg" => throw new ModEditException($"{Path.GetFileName(path)} isn't a PNG, which a mod's pictures are. Save it as one in an image editor."),
        "blend" or "obj" or "fbx" or "dae" or "stl" or "ply" or "usd" or "usdz" => throw new ModEditException($"{Path.GetFileName(path)} isn't a glTF, which a mod's models are. Open it in Blender and export it as glTF 2.0 (.glb)."),
        "wav" or "ogg" or "mp3" or "flac" or "mid" => throw new ModEditException("Sounds and music can't be brought in yet."),
        _ => throw new ModEditException($"{Path.GetFileName(path)} is nothing a mod can use: a picture is a .png, and a model a .glb or .gltf."),
    };

    private static bool IsAnimation(string path) => Whole(path) is { } file && AnimationReader.SceneIn(Packed(path, file, isWhole: false)) is not null;

    private static bool IsMove(string path) => Whole(path) is { } file && CameraMoveReader.IsFor(Packed(path, file, isWhole: false));

    // Of a .gltf that's only looked into, the files beside it needn't be there.
    private static byte[] Packed(string path, byte[] file, bool isWhole = true)
    {
        try
        {
            return OrdinaryModel.Pack(file, beside => Whole(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, beside)) ?? (isWhole ? null : []));
        }
        catch (InvalidDataException) when (!isWhole)
        {
            return file;
        }
    }

    /// <summary>What an asset is called by the name of its file, <c>straw_hat</c> for "Straw Hat.png".</summary>
    public static string NameFor(string path, string type) =>
        ModSession.IdFor(Path.GetFileNameWithoutExtension(path)) is { Length: > 0 } name && !ModPaths.IsReserved(name) ? name : type;

    /// <summary>An ID of the mod's own for a file, by its name, which nothing has yet.</summary>
    public static RecordId Suggest(ModSession session, string path, string type) => Suggest(session, path, type, []);

    private static RecordId Suggest(ModSession session, string path, string type, IReadOnlyCollection<RecordId> taken)
    {
        var name = NameFor(path, type);
        var mod = session.Mod ?? throw new InvalidOperationException("No mod is open.");
        for (var n = 1; ; n++)
        {
            var id = RecordId.Parse($"{mod.Id}:{type}/{name}{(n == 1 ? "" : $"_{n}")}");
            if (mod.Asset(id) is null && !taken.Contains(id))
                return id;
        }
    }

    /// <summary>
    /// A file's bytes as the mod keeps them: a model with every file it needs put inside it, or an animation by itself. One that can't be used is a <see cref="ModEditException"/>.
    /// </summary>
    /// <param name="plugins">What has the model that an animation is of.</param>
    /// <param name="animation">Which of a file's animations, by its name, or null for the one that's new. Where that can't be told it's a <see cref="WhichAnimationException"/>.</param>
    /// <param name="camera">Which of a file's cameras, by its name, or null for the only one. Where there are more it's a <see cref="WhichCameraException"/>.</param>
    public static byte[] Read(string path, string type, PluginSet plugins, string? animation = null, string? camera = null)
    {
        if (type == RecordTypes.CameraMove)
            return Move(path, animation, camera).File;
        if (!TypesFor(path).Contains(type))
            throw new ModEditException($"{Path.GetFileName(path)} can't be {FileOf(type)}.");
        var content = Whole(path) ?? throw new ModEditException($"There's no {path}.");
        try
        {
            if (type is RecordTypes.Scene or RecordTypes.Animation)
                content = Packed(path, content);
            if (type == RecordTypes.Animation)
                content = AnimationReader.Read(content, animation, scene => SceneJoints.For(plugins, scene)).Clip;
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{Path.GetFileName(path)} can't be used. {e.Message}", e);
        }
        return AssetCheck.Of(type, content).Problem is { } problem ? throw new ModEditException($"{Path.GetFileName(path)} can't be used. {problem}") : content;
    }

    /// <summary>A camera's move, by itself, out of a file. One that has none is a <see cref="ModEditException"/>.</summary>
    public static ReadMove Move(string path, string? animation = null, string? camera = null)
    {
        var content = Whole(path) ?? throw new ModEditException($"There's no {path}.");
        try
        {
            return CameraMoveReader.Read(Packed(path, content), camera, animation);
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{Path.GetFileName(path)} can't be used. {e.Message}", e);
        }
    }

    /// <summary>Brings a file in as an asset, new or in place of another, as one step. A model that moves comes with its animations and an actor of them.</summary>
    public static Brought Bring(ModSession session, string path, RecordId id, string? animation = null, string? camera = null)
    {
        var one = Take(session, path, id, animation, camera);
        return new Brought(session.Edit($"{(id.Namespace == session.Mod?.Id ? "Bring in" : "Replace")} {id}", one.Put), one.Made, one.Says);
    }

    /// <summary>Brings several files in, each by the name it has, as one step. Where one can't be, none is.</summary>
    public static Brought BringAll(ModSession session, IReadOnlyList<string> paths, string? animation = null, string? camera = null)
    {
        var files = new List<Taken>();
        foreach (var path in paths)
        {
            var id = Suggest(session, path, TypesFor(path)[0], [.. files.SelectMany(f => f.Made)]);
            files.Add(Take(session, path, id, animation, camera));
        }
        return new Brought(session.Edit(files.Count == 1 ? $"Bring in {files[0].Made[0]}" : $"Bring in {files.Count} files", mod =>
        {
            foreach (var file in files)
                file.Put(mod);
        }), [.. files.Select(f => f.Made[0]), .. files.SelectMany(f => f.Made.Skip(1))], [.. files.SelectMany(f => f.Says)]);
    }

    /// <summary>A file as it's to be put in the mod.</summary>
    private sealed record Taken(IReadOnlyList<RecordId> Made, IReadOnlyList<string> Says, Action<ModProject> Put);

    private static Taken Take(ModSession session, string path, RecordId id, string? animation, string? camera)
    {
        if (id.Type == RecordTypes.CameraMove)
        {
            var move = Move(path, animation, camera);
            return new Taken([id], [move.Says], mod => mod.SetAsset(id, move.File));
        }
        if (id.Type == RecordTypes.Scene && TypesFor(path).Contains(id.Type) && Whole(path) is { } file && Packed(path, file, isWhole: false) is var packed && MovingModel.Moves(packed))
            return TakeMoving(session, path, id);
        var content = Read(path, id.Type, session.Plugins, animation);
        return new Taken([id], [], mod => mod.SetAsset(id, content));
    }

    /// <summary>The actor of a model that moves, by the model.</summary>
    public static RecordId ActorOf(RecordId scene) => RecordId.Parse($"{scene.Namespace}:{RecordTypes.Actor}/{scene.Key}");

    private static Taken TakeMoving(ModSession session, string path, RecordId id)
    {
        var name = Path.GetFileName(path);
        var mod = session.Mod ?? throw new InvalidOperationException("No mod is open.");
        if (id.Namespace != mod.Id)
            throw new ModEditException($"{name} moves, and can't take the place of {id}, whose animations are for another model. Bring it in as one of the mod's own, and give its actor to whoever is to have it, as their body's actor.");
        ReadModel model;
        try
        {
            model = MovingModel.Read(Packed(path, Whole(path)!), id, [.. session.Plugins.All<RequestRecord>(RecordTypes.Request).Select(r => (r.Id, r.Label))]);
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{name} can't be used. {e.Message}", e);
        }
        if (AssetCheck.Of(RecordTypes.Scene, model.Scene).Problem is { } problem)
            throw new ModEditException($"{name} can't be used. {problem}");

        // Those of its that came with it before and aren't in it now go, and any other animation in the way stays, under its name.
        var had = session.Plugins.LastAssetIds.Where(a => a.Type == RecordTypes.Animation && a.Namespace == mod.Id && ModClip.For(session.Plugins, a) is { } clip && clip.Scene == id).ToHashSet();
        RecordId AnimationOf(ModelClip clip)
        {
            for (var n = 1; ; n++)
            {
                var animation = RecordId.Parse($"{mod.Id}:{RecordTypes.Animation}/{id.Key.Replace('/', '_')}_{clip.Key}{(n == 1 ? "" : $"_{n}")}");
                if (had.Contains(animation) || mod.Asset(animation) is null)
                    return animation;
            }
        }
        var clips = model.Clips.Select(c => (Id: AnimationOf(c), c.Clip)).ToList();
        var gone = had.Except(clips.Select(c => c.Id)).ToList();
        var actor = ActorOf(id);
        var record = ActorMaking.Make(actor, id, model.Clips, AnimationOf);
        var was = mod.GetJson(actor);
        if (was is not null)
            record = (string?)was["scene"] == id.ToString() ? ActorMaking.Merge(was, record, gone.Select(g => g.ToString()).ToHashSet()) : throw new ModEditException($"There's already a {actor}, of another model. Call the file something else.");

        var says = new List<string> { $"{(was is null ? "Made" : "Updated")} {actor} of it, which plays {string.Join(", ", model.Clips.Where(c => c.Name is not null).Select(c => c.Name))}{(model.Clips.All(c => c.Name is null) ? "nothing of its own" : "")}." };
        says.AddRange(model.Says);
        if (was is null)
            says.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"For whoever is to look so: \"body\": {{ \"actor\": \"{actor}\", \"radius\": {Math.Clamp(model.Width / 2, 0.5f, 1.5f):0.##}, \"scale\": 1, \"height\": {model.Height:0.##} }}."));
        return new Taken([id, actor, .. clips.Select(c => c.Id)], says, to =>
        {
            to.SetAsset(id, model.Scene);
            foreach (var (animation, content) in clips)
                to.SetAsset(animation, content);
            to.Set(actor, record);
            foreach (var animation in gone)
                to.SetAsset(animation, null);
        });
    }

    /// <summary>
    /// Why a shot, with the game's models in it, can't be written out to a file, as a sentence, or null where they can: never into the folder of a mod, which they'd be given to others with, nor anywhere among the plugins.
    /// </summary>
    /// <param name="plugins">The plugins' folder.</param>
    public static string? WhyNotThere(string file, string plugins)
    {
        var at = Path.GetFullPath(file);
        var isAmong = at.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(plugins)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        for (var folder = Path.GetDirectoryName(at); !isAmong && folder is not null; folder = Path.GetDirectoryName(folder))
            isAmong = File.Exists(Path.Combine(folder, "plugin.json"));
        return isAmong ? $"{at} is in a mod's folder. What's written out has the game's own models in it, which a mod must never have: put it somewhere else." : null;
    }

    private static string FileOf(string type) => type == RecordTypes.Scene ? "a model" : type == RecordTypes.Animation ? "an animation" : type == RecordTypes.CameraMove ? "a camera's move" : type == RecordTypes.Image ? "an image" : $"a {type}";

    private static byte[]? Whole(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return null;
            // What's taken out of a glTF may be the least part of it, as a camera is of a whole place: that's as large as it may be on its own account.
            var most = file.Extension.ToLowerInvariant() is ".glb" or ".gltf" or ".bin" ? 8L * AssetCheck.MostBytes : AssetCheck.MostBytes;
            if (file.Length > most)
                throw new ModEditException($"{file.Name} is {file.Length / (1024 * 1024)} MB, and a file may be {most / (1024 * 1024)} at most.");
            return File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ModEditException($"{path} can't be read: {e.Message}", e);
        }
    }
}
