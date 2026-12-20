using System.Text;
using HBHT.Plugins;

namespace HBHT.Editor;

/// <summary>A picture as it was kept.</summary>
/// <param name="Png">The picture, or null for something there's nothing to see of.</param>
/// <param name="Why">Why there's nothing to see, in words, or null.</param>
public sealed record KeptPicture(byte[]? Png, string? Why);

/// <summary>
/// The pictures of models the editor has drawn, on disk beside the plugins folder, so that each is drawn once. They're kept by what they were drawn from (<see cref="ModelPicture.Key"/>), so nothing here
/// ever goes out of date: a model that changes has another, and the one it had is cleared away once nobody has looked at it for a while. Safe from any thread, and for two editors at once. What can't be
/// read or written is as though it weren't there, as any of it can be drawn again.
/// </summary>
/// <remarks>They're derived from the game, so they're never put in a mod, a package or the repository.</remarks>
public sealed class PictureFolder(string folder)
{
    /// <summary>How long one is kept that nobody looks at, counted from when any last was, so that coming back after a year finds them all.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(30);

    private const string Picture = ".png", Nothing = ".txt";

    /// <summary>The folder for a plugins folder.</summary>
    public static PictureFolder For(string pluginsDirectory) => new(Path.Combine(DataPaths.Beside(pluginsDirectory), "editor", "pictures"));

    /// <summary>The picture kept by a key, or null for one that's yet to be drawn.</summary>
    public KeptPicture? Find(string key)
    {
        if (Read(key + Picture) is { Length: > 0 } png)
            return new KeptPicture(png, null);
        return Read(key + Nothing) is { } why ? new KeptPicture(null, Encoding.UTF8.GetString(why)) : null;
    }

    /// <summary>Whether there's one by a key, which is as good as looking at it.</summary>
    public bool Has(string key) => Touch(key + Picture) || Touch(key + Nothing);

    public void Keep(string key, KeptPicture picture)
    {
        var file = Path.Combine(folder, key + (picture.Png is null ? Nothing : Picture));
        // Written beside and then put in place, so that nobody reads half of one.
        var half = $"{file}.{Guid.NewGuid():N}.part";
        Try(() =>
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(half, picture.Png ?? Encoding.UTF8.GetBytes(picture.Why ?? ""));
            File.Move(half, file, overwrite: true);
            return true;
        });
    }

    /// <summary>Clears away those that nobody has looked at for long, and halves of any that were being written as the editor was stopped. Returns how many went.</summary>
    public int Clear()
    {
        var files = Try(() => new DirectoryInfo(folder).EnumerateFiles().ToList()) ?? [];
        if (files.Count == 0)
            return 0;
        var last = files.Max(f => f.LastWriteTimeUtc);
        var gone = 0;
        foreach (var file in files)
        {
            var isHalf = file.Extension == ".part" && file.LastWriteTimeUtc < DateTime.UtcNow.AddHours(-1);
            if (isHalf || file.Extension is Picture or Nothing && last - file.LastWriteTimeUtc > KeptFor)
                gone += Try(() => { file.Delete(); return true; }) ? 1 : 0;
        }
        return gone;
    }

    private byte[]? Read(string name) => Touch(name) ? Try(() => File.ReadAllBytes(Path.Combine(folder, name))) : null;

    /// <summary>Notes that it's been looked at, once a day, by the file's own time. False where there's no such file.</summary>
    private bool Touch(string name)
    {
        var file = new FileInfo(Path.Combine(folder, name));
        if (!file.Exists)
            return false;
        if (DateTime.UtcNow - file.LastWriteTimeUtc > TimeSpan.FromDays(1))
            Try(() => { file.LastWriteTimeUtc = DateTime.UtcNow; return true; });
        return true;
    }

    private static T? Try<T>(Func<T> act)
    {
        try
        {
            return act();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }
}
