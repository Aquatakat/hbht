using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>What's asked for with a <see cref="PickList"/>: a record for a link, or a kind of op with the link it can't be without. A form asks this way, and so does a script's page.</summary>
/// <param name="form">What it's for.</param>
/// <param name="picture">A record's picture, to show beside the list.</param>
/// <param name="said">Where to say why something can't be made.</param>
internal sealed class RecordPicks(Func<RecordForm> form, Func<RecordId, Texture2D?> picture, Action<string> said)
{
    /// <summary>Asks which kind something is to be, then for the link it can't be without, where it has one.</summary>
    /// <param name="isOffered">Which kinds are offered, or null for all that can go there.</param>
    /// <param name="first">Those to have before the others for its link: the likeliest.</param>
    /// <param name="only">By its kind, those that would do anything for its link, or null for all.</param>
    /// <param name="at">Where it's to go, by which a script's ops that can't be done there are shown dim, with why (<see cref="RecordForm.LimitsOf"/>).</param>
    /// <param name="group">The heading each kind goes under, and why it can't be picked for that, or null for a list with none.</param>
    public void Kind(FieldType type, Control under, string? current, Action<string, LinkPick?> then, Func<string, bool>? isOffered = null, IReadOnlyList<RecordId>? first = null,
        Func<string, IReadOnlyList<RecordId>?>? only = null, FieldPath? at = null, Func<string, (string Heading, string? WhyNot)>? group = null)
    {
        var whyNot = form().LimitsOf(type, at);
        var isOps = type.Type == typeof(ScriptOp);
        var items = form().KindsFor(type).Where(k => isOffered?.Invoke(k.Value) != false)
            .Select(k => new PickItem(k.Value, k.Label, k.Description ?? "") { Icon = isOps ? Icons.OfOp(k.Value) : null, WhyNot = whyNot?.Invoke(k.Value) ?? group?.Invoke(k.Value).WhyNot, Group = group?.Invoke(k.Value).Heading }).OrderBy(i => i.CanPick ? 0 : 1).ToList();
        Offer(new PickOffer("What kind", text => Grouped(WordEditor.Match(items, text)), kind => WithLink(type, kind, under, (k, link) => then(k!, link), first, only: only?.Invoke(kind))) { Current = current }, under, "");

        // Each group together, that of the best match first.
        static (IReadOnlyList<PickItem>, int) Grouped((IReadOnlyList<PickItem> Items, int Found) found) => ([.. found.Items.GroupBy(i => i.Group).SelectMany(g => g)], found.Found);
    }

    /// <summary>Asks for the link that something can't be without, where it has one.</summary>
    public void WithLink(FieldType type, string? kind, Control under, Action<string?, LinkPick?> then, IReadOnlyList<RecordId>? first = null, Func<RecordId, bool>? isTaken = null, IReadOnlyList<RecordId>? only = null)
    {
        if (type.Kind == FieldKind.Object && FormEdits.AsksFirst(type, kind) is { Targets: { } targets })
            Link(targets, under, pick => then(kind, pick), "", null, null, isTaken, first: first, only: only);
        else
            then(kind, null);
    }

    private (PluginCatalog? Of, string Types, RecordId Near, LinkSearch? Search) _links;

    /// <summary>Offers the records a link may name, and to make one.</summary>
    /// <param name="cleared">What picking none does, or null where there has to be one.</param>
    /// <param name="isTaken">Which can't be picked, as they're there already.</param>
    /// <param name="left">What's done once the list is left, for one that stays up to pick several from; null for one that goes as one's picked.</param>
    /// <param name="first">Those to have before the others while nothing's typed: the likeliest.</param>
    /// <param name="only">Those that would do anything, where the rest of their types aren't offered (<see cref="RecordForm.OfferedAt"/>).</param>
    public void Link(IReadOnlyList<string> types, Control under, Action<LinkPick> picked, string typed, string? current, Action? cleared, Func<RecordId, bool>? isTaken = null, Action? left = null,
        IReadOnlyList<RecordId>? first = null, IReadOnlyList<RecordId>? only = null)
    {
        var session = form().Session;
        var (key, near) = (string.Join(' ', types), form().Record);
        // Kept while the records are as they are, as one for thousands of scenes takes a moment to make.
        if (_links.Of != session.Catalog || _links.Types != key || _links.Near != near)
            _links = (session.Catalog, key, near, new LinkSearch(session.Catalog, types, near));
        var search = _links.Search!;
        var those = only?.ToHashSet();
        // What has no name to go by is best seen.
        var isModels = types.All(t => t is RecordTypes.Scene or RecordTypes.Actor);
        var isPictures = types.All(AssetUses.IsFor);
        // Where it may be of several types, each says which it is.
        var isMixed = types.Count > 1 && !isPictures && !isModels;
        var makes = types.FirstOrDefault(t => RecordTypes.TryInfo(t) is { Class: not null, Singleton: false });
        Offer(new PickOffer($"Find {FieldWords.Either(types)} by name, text or ID", text =>
        {
            var found = search.Find(text, those is null ? PickList.Most(text) : int.MaxValue, out var count);
            if (those is not null)
                (found, count) = ([.. found.Where(c => those.Contains(c.Id))], found.Count(c => those.Contains(c.Id)));
            if (text.Trim().Length == 0 && first is not null)
                found = [.. first.Select(id => found.FirstOrDefault(c => c.Id == id)).OfType<LinkChoice>(), .. found.Where(c => !first.Contains(c.Id))];
            return ([.. found.Select(c => new PickItem(c.Id.ToString(), c.Name, c.Detail, isPictures ? c.Id : RecordNames.PictureOf(session.Catalog, c.Id), isTaken?.Invoke(c.Id) == true) { Use = c.Use, Icon = isMixed ? Icons.OfType(c.Id.Type) : null })], count);
        }, id => picked(RecordId.Parse(id)))
        {
            IsPictures = isPictures,
            Current = string.IsNullOrEmpty(current) ? null : current,
            Cleared = cleared,
            Left = left,
            Make = only is not null || makes is null || session.Mod is not { } mod ? null : MakeOf(session, mod.Id, makes, near, picked, said),
        }, under, typed, isModels);
    }

    /// <summary>How a list for a link makes a record of a type.</summary>
    /// <param name="of">What it's made for, which has the link and gives its ID to one with no name of its own (<see cref="RecordNames.KeyFor(PluginCatalog, string, string, string, RecordId)"/>).</param>
    internal static MakeOffer MakeOf(ModSession session, string mod, string type, RecordId of, Action<LinkPick> picked, Action<string> said) =>
        new(FieldWords.TypeName(type), $"{mod}:{type}/", typed => RecordNames.KeyFor(session.Catalog, mod, type, typed, of), (typed, id, from) =>
        {
            if (RecordId.TryParse($"{mod}:{type}/{id}", out var made, out var error))
                picked(new LinkPick(made, typed, from is not null && RecordId.TryParse(from, out var original) && original.Type == type ? original : null));
            else
                said(id.Length == 0 ? "A new record needs an ID, of letters and digits." : $"{id} can't be a record's ID: {error}");
        }) { Typed = RecordNames.WordsOf(type) switch { null => MakeTyped.Nothing, "text" => MakeTyped.Text, _ => MakeTyped.Name } };

    /// <summary>
    /// Opens a list to pick from under a control, once whatever led to it is over: the list before it going away, or the click. Where it was opened from has the keys again once it's gone.
    /// </summary>
    /// <param name="isModels">Whether what it offers is scenes or actors, to show each.</param>
    public void Offer(PickOffer offer, Control under, string typed = "", bool isModels = false) =>
        Callable.From(() =>
        {
            // Someone typing on the field goes on typing in the list.
            if (_list is { } open && GodotObject.IsInstanceValid(open) && open.Visible && open.GetParent() == under)
            {
                open.Type(typed);
                return;
            }
            if (!GodotObject.IsInstanceValid(under) || !under.IsInsideTree())
                return;
            _list = new PickList(offer, picture) { Models = isModels ? form().Session.Plugins : null };
            _list.Open(under, typed);
        }).CallDeferred();

    private PickList? _list;

    /// <summary>The list that's up, or null for none.</summary>
    public PickList? Up => _list is { } list && GodotObject.IsInstanceValid(list) ? list : null;
}
