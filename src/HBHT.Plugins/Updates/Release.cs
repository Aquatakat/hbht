using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HBHT.Plugins.Updates;

/// <summary>What a block of a release's notes is (<see cref="Release.Changes"/>).</summary>
public enum NoteKind
{
    Heading,
    Paragraph,
    Bullet,
}

/// <summary>A block of a release's notes, as plain text.</summary>
public sealed record NoteBlock(NoteKind Kind, string Text);

/// <summary>A file attached to a release: one of its packages (docs/systems/releases.md#the-packages).</summary>
/// <param name="Sha256">The SHA-256 GitHub keeps of it, in lower-case hex, or null if it gives none.</param>
public sealed record ReleaseAsset(string Name, Uri Url, long Size, string? Sha256);

/// <summary>
/// A published release of HBHT, as GitHub's API describes it (docs/systems/updates.md#the-check): its number from its tag <c>vN</c>, which
/// says which is newer, and its name from its title, "HBHT beta 5" less "HBHT ", which the title menu shows.
/// </summary>
/// <param name="Notes">Its description, the Markdown <c>tools/release-notes.ps1</c> wrote.</param>
/// <param name="Page">Its page on GitHub.</param>
public sealed partial record Release(int Number, string Name, string Notes, Uri Page, IReadOnlyList<ReleaseAsset> Assets)
{
    /// <summary>The repository the releases are published in.</summary>
    public const string Repository = "Aquatakat/hbht";

    /// <summary>GitHub's API for the latest release: the newest that isn't a draft or a prerelease (alphas 1 and 2 were prereleases).</summary>
    public static readonly Uri LatestApi = new($"https://api.github.com/repos/{Repository}/releases/latest");

    /// <summary>The latest release's page, for an install that can't update itself.</summary>
    public static readonly Uri LatestPage = new($"https://github.com/{Repository}/releases/latest");

    /// <summary>The package for an install of a kind on this machine, by the end of its name, or null if the release has none.</summary>
    public ReleaseAsset? Package(InstallKind kind) => Package(kind, OperatingSystem.IsWindows());

    /// <summary>The package for an install of a kind, on Windows or Linux, by the end of its name, or null if the release has none.</summary>
    public ReleaseAsset? Package(InstallKind kind, bool windows) => Installation.PackageSuffix(kind, windows) is { } suffix
        ? Assets.FirstOrDefault(a => a.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        : null;

    /// <summary>
    /// The release in GitHub's JSON for one (<c>GET /repos/{owner}/{repo}/releases/latest</c>), or null if it isn't one this can
    /// take: a draft, a prerelease, or a tag that isn't <c>v</c> and a number.
    /// </summary>
    public static Release? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || Flag(root, "draft") || Flag(root, "prerelease"))
            return null;
        if (Text(root, "tag_name") is not { } tag || TagPattern().Match(tag) is not { Success: true } match
            || !int.TryParse(match.Groups[1].Value, out var number))
            return null;
        var title = Text(root, "name")?.Trim() ?? "";
        if (title.StartsWith("HBHT ", StringComparison.OrdinalIgnoreCase))
            title = title[5..].Trim();
        var page = Uri.TryCreate(Text(root, "html_url"), UriKind.Absolute, out var html) ? html : LatestPage;
        List<ReleaseAsset> assets = [];
        if (root.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in list.EnumerateArray())
            {
                if (Text(asset, "name") is not { Length: > 0 } name || !Uri.TryCreate(Text(asset, "browser_download_url"), UriKind.Absolute, out var url)
                    || url.Scheme != Uri.UriSchemeHttps)
                    continue;
                var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : -1;
                var digest = Text(asset, "digest") is { } d && d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? d[7..].ToLowerInvariant() : null;
                assets.Add(new ReleaseAsset(name, url, size, digest));
            }
        }
        return new Release(number, title.Length > 0 ? title : $"v{number}", Text(root, "body") ?? "", page, assets);
    }

    /// <summary>
    /// Asks GitHub for the latest release. Throws as <see cref="HttpClient"/> does when it can't be reached; null if what came back isn't
    /// a release this can take.
    /// </summary>
    public static async Task<Release?> LatestAsync(HttpClient http, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestApi);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
    }

    /// <summary>
    /// An HTTP client for GitHub: it names the program, as GitHub's API requires a User-Agent, and gives up after <paramref name="timeout"/>.
    /// </summary>
    public static HttpClient Client(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("HBHT", "1"));
        return http;
    }

    /// <summary>
    /// The release's notes for the update page, as plain text: what follows their opening, which says what to download and how to open it.
    /// That's after a rule (<c>---</c>), where the user wrote notes of their own under it, else from the first heading, where
    /// <c>tools/release-notes.ps1</c>'s "Changes since" starts. Headings, paragraphs and bullets come without their Markdown, a bullet
    /// without its commit's link, and the closing link to every change is left out.
    /// </summary>
    public IReadOnlyList<NoteBlock> Changes()
    {
        var lines = Notes.Replace("\r", "").Split('\n');
        var rule = Array.FindIndex(lines, line => line.Trim() == "---");
        var start = rule >= 0 ? rule + 1 : Array.FindIndex(lines, line => line.StartsWith('#'));
        if (start < 0)
            return [];
        List<NoteBlock> blocks = [];
        List<string> paragraph = [];
        void Add(NoteKind kind, string text)
        {
            if (Plain(text) is { Length: > 0 } plain)
                blocks.Add(new NoteBlock(kind, plain));
        }
        void Flush()
        {
            if (paragraph.Count > 0)
                Add(NoteKind.Paragraph, string.Join(' ', paragraph));
            paragraph.Clear();
        }
        foreach (var line in lines.Skip(start).Select(l => l.Trim()))
        {
            if (line.Length == 0 || line == "---" || line.StartsWith("[Every change", StringComparison.Ordinal))
                Flush();
            else if (line.StartsWith('#'))
            {
                Flush();
                Add(NoteKind.Heading, line.TrimStart('#'));
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                Flush();
                Add(NoteKind.Bullet, CommitLink().Replace(line[2..], ""));
            }
            else
                paragraph.Add(line);
        }
        Flush();
        return blocks;
    }

    /// <summary>Markdown's links, code, escapes and entities taken out of a line.</summary>
    private static string Plain(string line)
    {
        line = MarkdownLink().Replace(line, "$1");
        line = line.Replace("`", "").Replace("\\*", "*").Replace("**", "");
        return line.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&").Trim();
    }

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [GeneratedRegex(@"^v(\d+)$")]
    private static partial Regex TagPattern();

    /// <summary>The notes' link to a bullet's commit, " ([`abc1234`](…))", at its end.</summary>
    [GeneratedRegex(@"\s*\(\[`?[0-9a-f]{7,40}`?\]\([^)]*\)\)\s*$")]
    private static partial Regex CommitLink();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownLink();
}
