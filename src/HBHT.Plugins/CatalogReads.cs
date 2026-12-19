using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a view looked at in a <see cref="PluginCatalog"/> and its plugins as it was drawn, so that after edits it's drawn again only where one of those isn't
/// what it was (docs/systems/plugins.md#after-an-edit). What's looked at is noted by the members that answer (<see cref="SetReads"/>), so a view needn't say.
/// </summary>
/// <remarks>It goes by a record an edit left alone being the same object in the catalogs before and after, whatever edits came between.</remarks>
public sealed class CatalogReads(PluginCatalog catalog)
{
    private readonly SetReads _reads = new();

    /// <summary>Does some of the drawing, on this thread, noting what it looks at. Work it leaves for another thread or for later isn't noted.</summary>
    public T Note<T>(Func<T> work) => _reads.Note(work);

    /// <inheritdoc cref="Note{T}(Func{T})"/>
    public void Note(Action work) => _reads.Note(() =>
    {
        work();
        return true;
    });

    /// <summary>Whether all it looked at is as it was in a later catalog of the same session, so that drawing it again would come to the same.</summary>
    public bool Hold(PluginCatalog now)
    {
        if (now == catalog || now.Plugins == catalog.Plugins)
            return true;
        return !_reads.Everything && _reads.Lua.Count == 0
            && _reads.Read.All(IsSame)
            && _reads.Named.All(id => id.Type == RecordTypes.MapObject ? IsSame(ChunkRecord.ChunkOf(id)) : IsThereStill(catalog.Peek(id), now.Peek(id)))
            && _reads.Entries.All(id => IsThereStill(catalog.Peek(id), now.Peek(id)) && catalog.Peek(id)?.Summary == now.Peek(id)?.Summary)
            && _reads.Referred.All(id => catalog.PeekReferences(id).SequenceEqual(now.PeekReferences(id)))
            && _reads.Types.All(type => Of(catalog, type).SequenceEqual(Of(now, type)) && Of(now, type).All(IsSame));

        bool IsSame(RecordId id) => ReferenceEquals(catalog.Plugins.Peek(id), now.Plugins.Peek(id));
        static IEnumerable<RecordId> Of(PluginCatalog catalog, string type) => catalog.Entries.Where(e => e.HasRecord && e.Id.Type == type).Select(e => e.Id);
        static bool IsThereStill(CatalogEntry? was, CatalogEntry? now) => ReferenceEquals(was, now)
            || was is not null && now is not null && was.HasRecord == now.HasRecord && was.Assets.SequenceEqual(now.Assets);
    }
}
