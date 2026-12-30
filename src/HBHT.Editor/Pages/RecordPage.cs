using HBHT.Plugins;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A page of a record's tab, such as its preview, its fields or its JSON (docs/systems/editor.md#a-page). A page says how it shows its tab's record, and whether a
/// change leaves it as it is; <see cref="RecordTab"/> does the rest: it makes it when it's first looked at, asks it to show again only once it's in sight, and
/// stops it drawing and processing while it isn't.
/// </summary>
/// <remarks>Which page a record's tab has is in <see cref="PageSlot"/>. It lives as long as its tab, and may be moved to another window with it.</remarks>
public abstract partial class RecordPage : MarginContainer
{
    private CatalogReads? _reads;
    private bool _looked;

    protected RecordPage() => (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);

    /// <summary>The tab it's in, which has the editor's state and the record, and opens others. Set before it's first asked to show.</summary>
    public RecordTab Tab { get; internal set; } = null!;

    protected EditorState State => Tab.State;

    /// <summary>
    /// Shows the tab's record as it is now. Only ever called in sight, as it's first looked at, or after a change that didn't leave it as it was. What it throws is shown
    /// in its place.
    /// </summary>
    /// <param name="showing">
    /// What to show, and whether it's what the page shows already, after a change: then it stays where it was looked at. After waiting for anything, look
    /// at <see cref="Showing.IsOver"/>.
    /// </param>
    public abstract Task ShowAsync(Showing showing);

    /// <summary>
    /// Whether what's shown is as it would be shown now, asked after each change to the records. By default it is while everything looked at within <see cref="Look{T}"/> is as it was,
    /// and never for a page that doesn't use that.
    /// </summary>
    public virtual bool Stays => _looked && _reads?.Hold(State.Catalog) == true;

    /// <summary>Whether it's of the quest atlas, which catches up a moment after a change to the records, so that it's asked again then.</summary>
    public virtual bool IsOfTheAtlas => false;

    /// <summary>Goes to a field of what it shows, by its setter path in the record (a map object's chunk's), and shows which it is. A page with no fields does nothing.</summary>
    public virtual void PointAt(string path)
    {
    }

    /// <summary>Whether something that happened in the editor's game, other than on this page, is to be shown.</summary>
    public virtual bool Follows(GameEvent happened) => false;

    /// <summary>Whether it's kept as it is while its tab shows a record of another kind, to come back to: for one that takes long to make.</summary>
    public virtual bool IsKeptBehind => false;

    /// <summary>Does some of showing the record, noting the records it looks at, on this thread, so that only a change to one of those has it shown again.</summary>
    protected T Look<T>(Func<T> work)
    {
        _looked = true;
        return _reads!.Note(work);
    }

    /// <inheritdoc cref="Look{T}"/>
    protected void Look(Action work)
    {
        _looked = true;
        _reads!.Note(work);
    }

    /// <summary>Starts the notes afresh, as it's about to be shown.</summary>
    internal void LooksAgain(PluginCatalog catalog) => (_reads, _looked) = (new CatalogReads(catalog), false);
}

/// <summary>One asking of a page to show a record.</summary>
/// <param name="catalog">The records as they were when it was asked, for all of it to be from.</param>
/// <param name="record">The tab's record.</param>
/// <param name="again">Whether the page shows this record already, and is to after a change.</param>
public sealed class Showing(PluginCatalog catalog, RecordId record, bool again, bool isRenamed = false)
{
    public PluginCatalog Catalog => catalog;

    public PluginSet Plugins => catalog.Plugins;

    public RecordId Record => record;

    public bool Again => again;

    /// <summary>Whether it's <see cref="Again"/> what's shown already, only under the ID it has now.</summary>
    public bool IsRenamed => isRenamed;

    /// <summary>Whether something else is to be shown by now, or the page is gone, so that there's nothing more to do.</summary>
    public bool IsOver { get; internal set; }
}
