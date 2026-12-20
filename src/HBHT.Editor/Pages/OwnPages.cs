using System.Globalization;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// An entity's fields as someone making a character thinks of them (docs/systems/editor.md#pages-of-their-own): who they are, with their model turning, what they're good at as a character sheet has it, what they
/// carry and how they fight; and beside them what hangs on them, the shop they keep, what they say and where they stand, with a shop to give one who has none and a copy near to hand.
/// </summary>
public partial class EntityPage : FieldsPage
{
    // As many of their conversations and places as tell who they are. The rest are on the Used by page.
    private const int Most = 4;

    private readonly LooksPanel _looks = new();
    private readonly LinksPanel _ties;

    public EntityPage() : base(new FormView { Layout = FormLayouts.Entity })
    {
        _ties = new LinksPanel((id, page) => Tab.Open(id, page));
        Fields.Panels[FormLayouts.Looks] = _looks.Panel;
        Fields.Panels[FormLayouts.Ties] = _ties.Panel;
    }

    protected override void Fill(Showing showing)
    {
        var (plugins, id) = (showing.Plugins, showing.Record);
        var json = plugins.GetJson(id);
        _looks.Show(plugins, Link(json?["body"]?["actor"]), Link(json?["portrait"]));
        _ties.Clear();
        var ties = EntityTies.Of(showing.Catalog, id);
        if (Comes(id) is { } sum)
            _ties.Words("In all", sum);
        if (ties.Shop is { } shop)
            _ties.Link("Keeps", shop, $"{RecordNames.Of(showing.Catalog, shop)}, {Count((plugins.GetJson(shop)?["stock"] as System.Text.Json.Nodes.JsonArray)?.Count ?? 0, "item")}",
                $"{shop}{(ties.OpensShop ? "" : "\nNothing they say opens it yet.")}", PageSlot.Fields);
        else if (State.Session.Mod is not null)
            _ties.Button("Keeps", "Give them a shop", "Makes a shop they keep, with nothing in it yet, and opens it.", () => Do(() => Tab.Open(EntityTies.MakeShop(State.Session, id), PageSlot.Fields)));
        if (ties.OpensTraining && Teaches(plugins, id) is { } teaches)
            _ties.Words("Trains", teaches);
        // What they say to whoever talks to them, or for one who's only in others' conversations, those.
        var says = ties.Own > 0 ? ties.Conversations.Take(ties.Own).ToList() : ties.Conversations;
        Links(ties.Own > 0 ? "Says" : "Speaks in", [.. says.Select(c => c.Script)], script => Named(showing.Catalog, script), PageSlot.Preview, "conversation");
        Links("Stands", ties.Places, place => Where(showing.Catalog, place), PageSlot.Preview, "place");
        if (State.Session.Mod is not null)
            _ties.Button(ties.Places.Count > 0 ? "" : "Stands", "Place them", "Puts them on the map: click where they go.", () => _ = BackgroundTask.Report(Tab.PutOnMapAsync()));
        if (State.Session.Mod is not null)
            _ties.Button(null, "Make a copy…", "Makes someone new as a copy of them, the quick way to a character that works (Ctrl+Shift+D).", () => Tab.Press(ModBar.Command.CopyRecord));
    }

    private void Links(string name, IReadOnlyList<RecordId> to, Func<RecordId, string> text, int page, string one)
    {
        for (var i = 0; i < Math.Min(to.Count, Most); i++)
            _ties.Link(i == 0 ? name : "", to[i], text(to[i]), to[i].ToString(), page);
        if (to.Count > Most)
            _ties.Link("", Tab.Record, string.Create(CultureInfo.InvariantCulture, $"and {Count(to.Count - Most, $"more {one}")}"), "Everything that names them is on the Used by page.", PageSlot.UsedBy);
    }

    private static string Named(PluginCatalog catalog, RecordId script) => catalog.Plugins.PeekString(script, "label") is { Length: > 0 } label ? $"{label} ({script.ShortName})" : script.ShortName;

    private static string Where(PluginCatalog catalog, RecordId place)
    {
        var what = ChunkRecord.Find(catalog.Plugins, place) is NpcObject ? "" : ", in an encounter";
        return (ChunkPlace.Of(catalog.Plugins, ChunkRecord.ChunkOf(place))?.ToString() ?? $"chunk {ChunkRecord.ChunkOf(place).Key}") + what;
    }

    /// <summary>What their sheet comes to by the core's rules, or null for one with none, or that can't be worked out as it stands.</summary>
    private string? Comes(RecordId id)
    {
        if (State.Rules is not { } rules || State.Plugins.TryGet<EntityRecord>(id)?.Sheet is null)
            return null;
        try
        {
            var who = EditorCharacters.Create(State.Plugins, rules, id, State.Game, State.Items)!;
            return string.Create(CultureInfo.InvariantCulture, $"{who.MaxHp} hit points, {who.Protection + who.Equipment.ArmorProtection} protection, {who.Damage} extra damage");
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            // The form says what's wrong, at the field.
            return null;
        }
    }

    private string? Teaches(PluginSet plugins, RecordId id)
    {
        if (State.Rules is not { } rules || plugins.TryGet<EntityRecord>(id) is not { } who)
            return null;
        try
        {
            var trainer = Trainer.From(who, rules, plugins.Get<SpellRecord>);
            var said = trainer.SkillsOffered.Select(s => $"{rules[s].Name} {trainer.Skills.Base(s)}").Concat(trainer.Spells.Select(s => s.Spell.Name)).ToList();
            return said.Count == 0 ? "nothing: they have no skill or spell to teach" : string.Join(", ", said);
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>A shop: whose it is and what opens it, and what it sells as a table, with what each item costs the editor's game's party there.</summary>
public partial class ShopPage : FieldsPage
{
    private readonly LinksPanel _keeper, _words;
    private ShopPrices? _prices;
    private IReadOnlyDictionary<RecordId, int> _price = new Dictionary<RecordId, int>();

    public ShopPage() : this(new Table())
    {
    }

    // What the form asks of its table is the page's, which isn't there until the form is.
    private sealed class Table
    {
        public Func<FormField, string, (string, string?)> Says { get; set; } = (_, _) => ("", null);
    }

    private ShopPage(Table table) : base(new FormView { Layout = FormLayouts.Shop, Facts = (field, column) => table.Says(field, column) })
    {
        table.Says = Says;
        _keeper = new LinksPanel((id, page) => Tab.Open(id, page));
        _words = new LinksPanel((id, page) => Tab.Open(id, page));
        Fields.Panels[FormLayouts.Keeper] = _keeper.Panel;
        Fields.Panels[FormLayouts.Prices] = _words.Panel;
    }

    protected override void Fill(Showing showing)
    {
        var (plugins, id) = (showing.Plugins, showing.Record);
        _keeper.Clear();
        _words.Clear();
        _prices = null;
        if (State.Items is { } items)
            _price = items.All.ToDictionary(i => i.Id, i => i.Price);
        if (Link(plugins.GetJson(id)?["shopkeeper"]) is not { } keeper || plugins.TryGet<EntityRecord>(keeper) is not { } who)
            return;
        var opened = EntityTies.Of(showing.Catalog, keeper).Conversations.Where(c => c.OpensShop).Select(c => c.Script).ToList();
        for (var i = 0; i < Math.Min(3, opened.Count); i++)
            _keeper.Link(i == 0 ? "Opened by" : "", opened[i], showing.Catalog.Plugins.PeekString(opened[i], "label") is { Length: > 0 } label ? $"{label} ({opened[i].ShortName})" : opened[i].ShortName, opened[i].ToString(), PageSlot.Preview);
        if (opened.Count == 0)
            _keeper.Words(null, $"Nothing opens it yet: {who.Name} needs to stand somewhere as an npc, with a conversation that has an “{OpWords.Name("shop.open")}” step.");
        if (State.Items is not { } rules || plugins.TryGet<ShopRecord>(id) is not { } shop)
            return;
        try
        {
            var party = State.Rules is { } characters ? EditorCharacters.CopyParty(plugins, characters, State.Game, rules) : new Party(rules);
            _prices = new ShopPrices(shop, who, party, rules);
            _words.Words(null, _prices.Words(State.Game is { IsNewGame: false } game ? $"{game.Name}'s party" : "a new game's party"));
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            _words.Words(null, "What it asks can't be worked out while something in it is wrong.");
        }
    }

    private (string, string?) Says(FormField element, string column)
    {
        if (Link(element.Value?["item"]) is not { } item)
            return ("", null);
        static string Gold(int gold) => gold.ToString("N0", CultureInfo.InvariantCulture);
        return column switch
        {
            "Price" => _price.TryGetValue(item, out var price) ? (Gold(price), null) : ("–", null),
            "Asks" => _prices?.Of(item) is { } p ? (Gold(p.Asks), null) : ("–", null),
            _ => _prices?.Of(item) is { } p ? p.Pays is { } pays ? (Gold(pays), null) : ("no", "It's worth too little for a shop to buy.") : ("–", null),
        };
    }
}
