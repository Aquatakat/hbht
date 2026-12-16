using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace HBHT.Plugins.Updates;

/// <summary>How the program was installed, which says which package updates it (docs/systems/updates.md#the-packages).</summary>
public enum InstallKind
{
    /// <summary>Not an install that can update itself: a development build, or a platform with no package.</summary>
    None,

    /// <summary>The Windows installer's, in <c>Program Files\HBHT</c>: the next MSI replaces it.</summary>
    Installer,

    /// <summary>A folder of the program's own: the portable zip's on Windows, the tarball's on Linux. Its files are replaced.</summary>
    Folder,
}

/// <summary>
/// The program's install on disk, and replacing it with a newer release's (docs/systems/updates.md): which package it takes, downloading and
/// checking that, unpacking it beside the program, and swapping the program's files for it.
/// </summary>
public static class Installation
{
    /// <summary>The folder beside the program a folder install's update is downloaded and unpacked in, and its old files set aside in.</summary>
    public const string UpdateFolder = "update";

    /// <summary>Where the installer's MSI is downloaded to, as its install's folder is Program Files, which the program can't write to.</summary>
    public static string InstallerFolder => Path.Combine(Path.GetTempPath(), "HBHT-update");

    /// <summary>In <see cref="UpdateFolder"/>: the package unpacked, and the files it replaced.</summary>
    public const string NewFolder = "new", OldFolder = "old";

    /// <summary>The option the new program is started with to finish a Windows folder install's update, its value the old program's process ID.</summary>
    public const string FinishOption = "finish-update";

    /// <summary>The install's own <c>portable.txt</c> (<see cref="DataPaths"/>), which an update leaves as it found it.</summary>
    private const string PortableMarker = DataPaths.PortableMarker;

    /// <summary>The program's file: <c>hbht.exe</c> on Windows, <c>hbht</c> elsewhere.</summary>
    public static string ProgramFile(bool windows) => windows ? "hbht.exe" : "hbht";

    /// <summary>How the program in <paramref name="appFolder"/> was installed, on this machine.</summary>
    public static InstallKind Detect(string? appFolder) => Detect(appFolder, OperatingSystem.IsWindows(), OperatingSystem.IsLinux(),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

    /// <summary>
    /// How the program in <paramref name="appFolder"/> was installed: on Windows, the MSI's if it's <c>HBHT</c> in Program Files, where the
    /// MSI puts it and the player has no say, else a folder of its own; on Linux, the tarball's folder.
    /// </summary>
    public static InstallKind Detect(string? appFolder, bool windows, bool linux, string? programFiles)
    {
        if (string.IsNullOrEmpty(appFolder))
            return InstallKind.None;
        if (windows)
            return !string.IsNullOrEmpty(programFiles) && SamePath(appFolder, Path.Combine(programFiles, "HBHT"))
                ? InstallKind.Installer : InstallKind.Folder;
        return linux ? InstallKind.Folder : InstallKind.None;
    }

    /// <summary>How a package's name ends, for an install of a kind on this machine, or null for none.</summary>
    public static string? PackageSuffix(InstallKind kind) => PackageSuffix(kind, OperatingSystem.IsWindows());

    /// <summary>How a package's name ends (tools/package.ps1): the MSI, the portable zip or the Linux tarball.</summary>
    public static string? PackageSuffix(InstallKind kind, bool windows) => kind switch
    {
        InstallKind.Installer when windows => "-windows.msi",
        InstallKind.Folder => windows ? "-windows-portable.zip" : "-linux-x86_64.tar.gz",
        _ => null,
    };

    /// <summary>Whether the program can write in a folder: an install in a folder the player can't write to can't update itself.</summary>
    public static bool CanWrite(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, $".hbht-write-{Guid.NewGuid():N}");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Downloads a package to <paramref name="path"/>, saying how much has come of how much, and checks it: its size, and its SHA-256
    /// where GitHub gives one. Throws <see cref="InvalidDataException"/> if it isn't what the release says, leaving no file.
    /// </summary>
    public static async Task DownloadAsync(HttpClient http, ReleaseAsset asset, string path, IProgress<(long Done, long Total)>? progress,
        CancellationToken cancel = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var partial = path + ".part";
        try
        {
            using var response = await http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = asset.Size > 0 ? asset.Size : response.Content.Headers.ContentLength ?? -1;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long done = 0;
            await using (var from = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            await using (var to = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 16];
                int read;
                while ((read = await from.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
                {
                    await to.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    done += read;
                    progress?.Report((done, total));
                }
            }
            if (asset.Size > 0 && done != asset.Size)
                throw new InvalidDataException($"The download of {asset.Name} was {done:N0} bytes, not {asset.Size:N0}.");
            if (asset.Sha256 is { } expected && Convert.ToHexStringLower(hash.GetHashAndReset()) != expected)
                throw new InvalidDataException($"The download of {asset.Name} isn't the file GitHub lists: its SHA-256 differs.");
            File.Move(partial, path, overwrite: true);
        }
        finally
        {
            TryDelete(partial);
        }
    }

    /// <summary>
    /// Unpacks a downloaded zip or tarball into <paramref name="into"/>, emptied first, and returns the folder in it that holds the program:
    /// the zip's root, or the tarball's one folder. Throws <see cref="InvalidDataException"/> if it holds no program.
    /// </summary>
    public static string Unpack(string package, string into, bool windows)
    {
        if (Directory.Exists(into))
            Directory.Delete(into, recursive: true);
        Directory.CreateDirectory(into);
        if (package.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            ZipFile.ExtractToDirectory(package, into, overwriteFiles: true);
        else
        {
            using var file = File.OpenRead(package);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            TarFile.ExtractToDirectory(gzip, into, overwriteFiles: true);
        }
        var program = ProgramFile(windows);
        if (File.Exists(Path.Combine(into, program)))
            return into;
        var folders = Directory.GetDirectories(into);
        if (folders.Length == 1 && File.Exists(Path.Combine(folders[0], program)))
            return folders[0];
        throw new InvalidDataException($"The package holds no {program}.");
    }

    /// <summary>
    /// Replaces the program in <paramref name="appFolder"/> with the one in <paramref name="package"/>: each file and folder the package has is
    /// moved aside into <paramref name="aside"/> if the install has it, then the package's put in its place, copied if
    /// <paramref name="copy"/> (as on Windows, where the program doing this runs from the package), else moved. Nothing the package lacks is
    /// touched: a portable install's <c>data</c> stays, and so does whether it has <c>portable.txt</c>. If anything fails, what was put in
    /// is taken out and what was set aside put back, and the exception goes on.
    /// </summary>
    public static void Apply(string package, string appFolder, string aside, bool copy)
    {
        if (Directory.Exists(aside))
            Directory.Delete(aside, recursive: true);
        Directory.CreateDirectory(aside);
        var keepPortable = File.Exists(Path.Combine(appFolder, PortableMarker));
        var names = Directory.EnumerateFileSystemEntries(package).Select(Path.GetFileName).OfType<string>()
            .Where(name => keepPortable || !name.Equals(PortableMarker, StringComparison.OrdinalIgnoreCase))
            .ToList();
        List<string> setAside = [], placed = [];
        try
        {
            foreach (var name in names)
            {
                var target = Path.Combine(appFolder, name);
                if (!Exists(target))
                    continue;
                Retry(() => Move(target, Path.Combine(aside, name)));
                setAside.Add(name);
            }
            foreach (var name in names)
            {
                var from = Path.Combine(package, name);
                var to = Path.Combine(appFolder, name);
                placed.Add(name);
                Retry(() =>
                {
                    if (copy)
                        Copy(from, to);
                    else
                        Move(from, to);
                });
            }
        }
        catch
        {
            foreach (var name in placed)
                TryDelete(Path.Combine(appFolder, name));
            foreach (var name in setAside)
            {
                try
                {
                    Move(Path.Combine(aside, name), Path.Combine(appFolder, name));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Left in the aside folder, where the player can find it.
                }
            }
            throw;
        }
    }

    /// <summary>Waits for a process to end, up to a time: the old program, before its files are replaced. Whether it ended.</summary>
    public static bool WaitForExit(int processId, TimeSpan most)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.WaitForExit(most);
        }
        catch (ArgumentException)
        {
            // Gone already.
            return true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>
    /// Clears what an update left beside the program once it's done, as the updated program starts: the package, its unpacking and the old
    /// files, or the installer's MSI. What can't go yet, held by a program still closing, goes another time.
    /// </summary>
    public static void CleanUp(string appFolder)
    {
        TryDelete(Path.Combine(appFolder, UpdateFolder));
        TryDelete(InstallerFolder);
    }

    private static bool SamePath(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static void Move(string from, string to)
    {
        if (Directory.Exists(from))
            Directory.Move(from, to);
        else
            File.Move(from, to);
    }

    private static void Copy(string from, string to)
    {
        if (!Directory.Exists(from))
        {
            File.Copy(from, to, overwrite: true);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(to, File.GetUnixFileMode(from));
            return;
        }
        Directory.CreateDirectory(to);
        foreach (var entry in Directory.EnumerateFileSystemEntries(from))
            Copy(entry, Path.Combine(to, Path.GetFileName(entry)));
    }

    /// <summary>
    /// Tries a file operation a few times over a few seconds: on Windows a file just closed, or just written, can be held a moment by the
    /// program closing or by a virus scanner.
    /// </summary>
    private static void Retry(Action act)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                act();
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 20)
            {
                Thread.Sleep(250);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
