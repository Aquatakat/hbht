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

    /// <summary>The extension a type's files have, without its point, for one that's a file alone, or null for any other. A sequence is a record with a file (<see cref="ExtensionsOf"/>).</summary>
    public static string? ExtensionOf(string type) => type switch
    {
        RecordTypes.Image or RecordTypes.Texture => "png",
        RecordTypes.Scene or RecordTypes.Animation or RecordTypes.CameraMove or RecordTypes.Collision or RecordTypes.Fill => "glb",
        RecordTypes.Sample => "wav",
        RecordTypes.Typeface => "ttf",
        _ => null,
    };

    /// <summary>What a sequence's file may be: its notes, or a recording.</summary>
    private static readonly IReadOnlyList<string> OfSequences = ["dcm", "ogg", "wav"];

    private static readonly IReadOnlyList<string> OfTypefaces = ["ttf", "otf"];

    /// <summary>Every extension a type's files may have, or none for a type that has no files.</summary>
    public static IReadOnlyList<string> ExtensionsOf(string type) => type == RecordTypes.Sequence ? OfSequences : type == RecordTypes.Typeface ? OfTypefaces : ExtensionOf(type) is { } only ? [only] : [];

    /// <summary>The extension a file of a type has by what's in it.</summary>
    public static string? ExtensionFor(string type, ReadOnlySpan<byte> file) => type == RecordTypes.Sequence ? RecordingFile.ExtensionFor(file) : type == RecordTypes.Typeface ? OutlineFont.ExtensionFor(file) : ExtensionOf(type);

    /// <summary>Whether a mod's files of a type are known to work, and so are checked: images, textures, models, animations, cameras' moves, fonts' outlines, and sounds and music.</summary>
    public static bool IsReady(string type) => type is RecordTypes.Image or RecordTypes.Texture or RecordTypes.Scene or RecordTypes.Animation or RecordTypes.CameraMove or RecordTypes.Sequence or RecordTypes.Sample or RecordTypes.Typeface;

    /// <summary>What a recording on disk is, or null for one that can't be used. It's found from its headers, and kept as an asset's check is, without the file.</summary>
    public static RecordingFacts? Recording(string path)
    {
        try
        {
            var file = new FileInfo(path);
            var key = (path, file.Length, file.LastWriteTimeUtc);
            return Recordings.TryGetValue(key, out var known) ? known : Recordings[key] = Extension(path) == "dcm" ? null : RecordingFile.Read(path).Facts;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written), RecordingFacts?> Recordings = [];

    private static string Extension(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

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
                return (TooLarge(type, file.Length), []);
            var key = (path, file.Length, file.LastWriteTimeUtc, type);
            // Of a recording only its headers are read here: it may be a long one, and the game starts by this.
            return Checked.TryGetValue(key, out var known) ? known : Checked[key] = type != RecordTypes.Sequence ? Of(type, File.ReadAllBytes(path))
                : Extension(path) == "dcm" ? (null, []) : OfRecording(() => RecordingFile.Read(path), file.Length);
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
            return (TooLarge(type, file.Length), []);
        switch (type)
        {
            case RecordTypes.Sequence:
                return RecordingFile.ExtensionFor(file) == "dcm" ? (null, []) : OfRecording(() => RecordingFile.Parse(file), file.Length);
            case RecordTypes.Sample:
                try
                {
                    Wav.Decode(file);
                    return (null, []);
                }
                catch (InvalidDataException e)
                {
                    return ($"{e.Message} It's one of a sequence's instruments, so it has to be a WAV, mono and 16-bit.", []);
                }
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
            case RecordTypes.Typeface:
                try
                {
                    return (null, NotesOf(OutlineFont.Parse(file)));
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

    private static List<string> NotesOf(OutlineFont font)
    {
        var notes = new List<string>();
        if (font.IsRestricted)
            notes.Add("The font says that it may not be put in what's given to others. Ask whoever made it, or use another, before you share the mod.");
        if (font.IsVariable)
            notes.Add("It's a font of many weights in one file, and only the first is drawn. For another, get that one as a file of its own.");
        return notes;
    }

    // A WAV that's longer than a sound effect is.
    private const int LargeWav = 10 * 1024 * 1024, LargeOgg = 20 * 1024 * 1024;

    private static (string? Problem, IReadOnlyList<string> Notes) OfRecording(Func<RecordingFile> read, long bytes)
    {
        try
        {
            var its = read();
            var notes = new List<string>();
            if (its.IsWav && bytes > LargeWav)
                notes.Add($"It's a WAV of {bytes / (1024 * 1024)} MB. As an OGG Vorbis it would be about a tenth of that, for everyone who downloads the mod, and sound the same.");
            else if (!its.IsWav && bytes > LargeOgg)
                notes.Add($"It's {bytes / (1024 * 1024)} MB, which everyone who has the mod downloads. A quality of 5 or 6 is as good as can be heard, and is about a megabyte a minute.");
            if (its.EndsAbruptly)
                notes.Add("It has no end to it, so it may have been cut short. If it isn't all there, export or copy it again.");
            return (null, notes);
        }
        catch (InvalidDataException e)
        {
            return (e.Message, []);
        }
    }

    private static string TooLarge(string type, long bytes) => $"It's {bytes / (1024 * 1024)} MB, and a file may be {MostBytes / (1024 * 1024)} at most: "
        + (type is RecordTypes.Sequence or RecordTypes.Sample ? "save it as OGG Vorbis, which is about a tenth of a WAV." : type == RecordTypes.Typeface ? "take out the characters the mod doesn't use, in a font editor." : "make its images smaller, or the model simpler.");
}
