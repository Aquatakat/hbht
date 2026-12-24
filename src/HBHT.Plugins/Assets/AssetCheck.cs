using System.Collections.Concurrent;

namespace HBHT.Plugins.Assets;

/// <summary>
/// Whether a mod's asset file can be drawn or played, for the loader, which leaves one that can't out and says why (docs/systems/plugins.md#a-mods-assets), and for whoever brings one in.
/// </summary>
public static class AssetCheck
{
    /// <summary>The most an asset's file may hold.</summary>
    public const int MostBytes = 64 * 1024 * 1024;

    // By where a file is, its size and when it was written, as the editor loads the mod again at every edit.
    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written, string Type), (string? Problem, IReadOnlyList<string> Notes)> Checked = [];

    /// <summary>The extension a type's files have, without its point, or null for a type with none.</summary>
    public static string? ExtensionOf(string type) => type switch
    {
        RecordTypes.Image or RecordTypes.Texture => "png",
        RecordTypes.Scene or RecordTypes.Animation or RecordTypes.CameraMove or RecordTypes.Collision or RecordTypes.Fill => "glb",
        RecordTypes.Sample => "wav",
        RecordTypes.Sequence => "dcm",
        _ => null,
    };

    /// <summary>Whether a mod's files of a type are known to work, and so are checked: images, textures, models, animations and cameras' moves.</summary>
    public static bool IsReady(string type) => type is RecordTypes.Image or RecordTypes.Texture or RecordTypes.Scene or RecordTypes.Animation or RecordTypes.CameraMove;

    /// <summary>What to do instead of putting a file in place of one of the game's animations, which have none.</summary>
    internal const string GamesAnimation = "The game's own animations are inside its models, so there's no file to replace. Give yours a name of the mod's, and name it in the actor's states in place of the game's.";

    /// <summary>What's wrong with a file of a type, as a sentence, or null for nothing.</summary>
    public static string? Problem(string type, string path) => Of(type, path).Problem;

    /// <summary>What in it won't be as its author may mean, though it's drawn.</summary>
    public static IReadOnlyList<string> Notes(string type, string path) => Of(type, path).Notes;

    private static (string? Problem, IReadOnlyList<string> Notes) Of(string type, string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return ("The file isn't there.", []);
            if (file.Length > MostBytes)
                return (TooLarge(file.Length), []);
            var key = (path, file.Length, file.LastWriteTimeUtc, type);
            return Checked.TryGetValue(key, out var known) ? known : Checked[key] = Of(type, File.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ($"The file can't be read: {e.Message}", []);
        }
    }

    /// <summary>What's wrong with a file's bytes, or null, and what's worth a look.</summary>
    public static (string? Problem, IReadOnlyList<string> Notes) Of(string type, byte[] file)
    {
        if (file.Length > MostBytes)
            return (TooLarge(file.Length), []);
        switch (type)
        {
            case RecordTypes.Image or RecordTypes.Texture:
                return (ImageHeader.PngProblem(file), []);
            case RecordTypes.Scene:
                if (AnimationReader.SceneIn(file) is { } games)
                    return ($"It has the parts of the game's own {games}, which was written out to be animated and isn't the mod's to have: only the animation is. Bring it in as an animation.", []);
                if (CameraMoveReader.IsOfShot(file))
                    return ("It has the place and the people of a shot in it, which were written out to move its camera among and are the game's, not the mod's to have: only the camera's move is. Bring it in as one.", []);
                try
                {
                    // One the importer wrote, which a mod may have changed, is read as the game reads it.
                    using var scene = SceneAsset.Parse(file);
                    SceneMesh.Read(scene);
                    MovingModel.Check(scene.Reader, scene.Extras);
                    scene.CheckImages();
                    return (null, OrdinaryModel.Notes(file));
                }
                catch (InvalidDataException e)
                {
                    return (e.Message, []);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    return ("It says it was made ready for the game, but it isn't put together as it should be. Export it again, and bring it in.", []);
                }
            case RecordTypes.Animation:
                try
                {
                    return (null, ModClip.Read(file).Notes);
                }
                catch (InvalidDataException e)
                {
                    return (e.Message, []);
                }
            case RecordTypes.CameraMove:
                try
                {
                    return (null, CameraMove.Read(file).Notes);
                }
                catch (InvalidDataException e)
                {
                    return (e.Message, []);
                }
            default:
                return (null, []);
        }
    }

    private static string TooLarge(long bytes) => $"It's {bytes / (1024 * 1024)} MB, and a file may be {MostBytes / (1024 * 1024)} at most: make its images smaller, or the model simpler.";
}
