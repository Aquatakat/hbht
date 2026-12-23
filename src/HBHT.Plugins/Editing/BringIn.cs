using System.Text;
using HBHT.Plugins.Assets;

namespace HBHT.Plugins.Editing;

/// <summary>Brings a picture, a model or an animation from anywhere on the computer into the mod that's open (docs/systems/mod-writer.md#assets), for the editor and the command line.</summary>
public static class BringIn
{
    /// <summary>The kinds of file that can be brought in, by extension, without the point.</summary>
    public static IReadOnlyList<string> Extensions { get; } = ["png", "glb", "gltf"];

    /// <summary>
    /// The types an asset from a file may be, its first the usual one, or a <see cref="ModEditException"/> that says why there's none. A glTF with the parts of one of the game's models in it, as
    /// <see cref="AnimatedModel"/> wrote it out, is an animation and never a model, as the model in it isn't the mod's to have.
    /// </summary>
    public static IReadOnlyList<string> TypesFor(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant() switch
    {
        "png" => [RecordTypes.Image, RecordTypes.Texture],
        "glb" or "gltf" => IsAnimation(path) ? [RecordTypes.Animation] : [RecordTypes.Scene],
        "jpg" or "jpeg" or "webp" or "gif" or "bmp" or "tga" or "psd" or "kra" or "xcf" or "svg" => throw new ModEditException($"{Path.GetFileName(path)} isn't a PNG, which a mod's pictures are. Save it as one in an image editor."),
        "blend" or "obj" or "fbx" or "dae" or "stl" or "ply" or "usd" or "usdz" => throw new ModEditException($"{Path.GetFileName(path)} isn't a glTF, which a mod's models are. Open it in Blender and export it as glTF 2.0 (.glb)."),
        "wav" or "ogg" or "mp3" or "flac" or "mid" => throw new ModEditException("Sounds and music can't be brought in yet."),
        _ => throw new ModEditException($"{Path.GetFileName(path)} is nothing a mod can use: a picture is a .png, and a model a .glb or .gltf."),
    };

    private static bool IsAnimation(string path) => Whole(path) is { } file && AnimationReader.SceneIn(Packed(path, file, isWhole: false)) is not null;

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
    public static byte[] Read(string path, string type, PluginSet plugins, string? animation = null)
    {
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

    /// <summary>Brings a file in as an asset, new or in place of another, as one step.</summary>
    public static SessionChange Bring(ModSession session, string path, RecordId id, string? animation = null)
    {
        var content = Read(path, id.Type, session.Plugins, animation);
        return session.Edit($"{(id.Namespace == session.Mod?.Id ? "Bring in" : "Replace")} {id}", mod => mod.SetAsset(id, content));
    }

    /// <summary>Brings several files in, each by the name it has, as one step. Where one can't be, none is.</summary>
    public static (SessionChange Change, IReadOnlyList<RecordId> Made) BringAll(ModSession session, IReadOnlyList<string> paths, string? animation = null)
    {
        var files = new List<(RecordId Id, byte[] Content)>();
        foreach (var path in paths)
        {
            var id = Suggest(session, path, TypesFor(path)[0], [.. files.Select(f => f.Id)]);
            files.Add((id, Read(path, id.Type, session.Plugins, animation)));
        }
        return (session.Edit(files.Count == 1 ? $"Bring in {files[0].Id}" : $"Bring in {files.Count} files", mod =>
        {
            foreach (var (id, content) in files)
                mod.SetAsset(id, content);
        }), [.. files.Select(f => f.Id)]);
    }

    private static string FileOf(string type) => type == RecordTypes.Scene ? "a model" : type == RecordTypes.Animation ? "an animation" : type == RecordTypes.Image ? "an image" : $"a {type}";

    private static byte[]? Whole(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return null;
            if (file.Length > AssetCheck.MostBytes)
                throw new ModEditException($"{file.Name} is {file.Length / (1024 * 1024)} MB, and a file may be {AssetCheck.MostBytes / (1024 * 1024)} at most.");
            return File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ModEditException($"{path} can't be read: {e.Message}", e);
        }
    }
}
