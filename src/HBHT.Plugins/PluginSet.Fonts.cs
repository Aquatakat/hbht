using System.Collections.Concurrent;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

// The fonts as text is measured by them (docs/formats/text.md#a-mods-own-font).
public sealed partial class PluginSet
{
    private static readonly RecordId BaseFont = RecordId.Decimal(RecordTypes.Font, 0);

    private readonly ConcurrentDictionary<RecordId, IReadOnlyList<FontFace>> _faces = new();

    /// <summary>
    /// What a font's characters are drawn from: its own, then those of the font it names to fill in for it, and so on. Where none of them can be drawn, as when the editor has a mod whose file is
    /// damaged, it's the base game's main font, so that there's something to read. Empty only where there isn't even that.
    /// </summary>
    public IReadOnlyList<FontFace> Faces(RecordId font)
    {
        // The editor asks what was read, whether or not it was kept.
        if (SetReads.Now is not null)
            return ListFaces(font);
        return _faces.TryGetValue(font, out var known) ? known : _faces.GetOrAdd(font, ListFaces);
    }

    private List<FontFace> ListFaces(RecordId font)
    {
        var (faces, seen) = (new List<FontFace>(), new HashSet<RecordId>());
        for (RecordId? at = font; at is { } id && seen.Add(id) && TryGet<FontRecord>(id) is { } record; at = record.Fallback)
        {
            if (FontFace.Of(record, FindTypeface) is { } face)
                faces.Add(face);
        }
        if (faces.Count == 0 && !seen.Contains(BaseFont) && TryGet<FontRecord>(BaseFont) is { } last && FontFace.Of(last, FindTypeface) is { } own)
            faces.Add(own);
        return faces;
    }

    /// <summary>The file of an outline, a TTF or an OTF, or null where no plugin has one: the last plugin's that has either.</summary>
    public string? FindTypeface(RecordId id) => LastOf(id)?.Path;
}
