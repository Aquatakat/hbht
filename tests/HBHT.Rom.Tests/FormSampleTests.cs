using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The sample mod's quest, spell, bounty and Maren herself (<c>mods/sample/records</c>, but for its menus, which are made by sight) made from an empty mod by what a form can do and nothing else: a record made by its name, a field
/// typed in, a link picked or made, a list added to, a kind chosen (docs/systems/editor.md#the-form). Where a form has no gesture for something, this is where it shows.
/// </summary>
public sealed class FormSampleTests(Na10Import fixture)
{
    private static string SampleFolder => Path.Combine(TestRoms.RepoRoot(), "mods", "sample");

    private ModSession New() => ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("sample", "Maren the Ranger (sample mod)", "1.0.0", ["aidyn"]));

    private static RecordId Id(string id) => RecordId.Parse(id);

    private static readonly string[] Beasts = ["rat", "tomb rat", "bat", "wolf", "dire wolf", "boar", "giant boar", "bear", "cave bear"];

    /// <summary>A form as a person has it: fields gone to by the labels on them.</summary>
    private sealed class Hands(ModSession session, RecordId id)
    {
        public RecordForm Form { get; } = new(session, id);

        /// <summary>Goes by labels, and by places in a list, from the record in.</summary>
        public FormField At(params string[] labels)
        {
            var at = Form.Root!;
            foreach (var label in labels)
                at = Assert.Single(Form.In(at), f => f.Label == label);
            return at;
        }

        public void Type(string text, params string[] labels) => Form.Write(At(labels).Path, text);

        public void Tick(params string[] labels) => Form.Set(At(labels).Path, true);

        public void Pick(string link, params string[] labels) => Form.Link(At(labels).Path, Found(link, Form.TargetsAt(At(labels))));

        /// <summary>A record found in the picker by what it's called, or its ID.</summary>
        private LinkPick Found(string text, IReadOnlyList<string> types)
        {
            var found = new LinkSearch(session.Catalog, types, id).Find(text, 5, out _)[0];
            Assert.True(found.Name == text || found.Id.ToString() == text, $"{text} finds {found}");
            return found.Id;
        }

        public void PickNew(RecordId made, string name, params string[] labels) => Form.Link(At(labels).Path, new LinkPick(made, name));

        /// <summary>Makes an object that isn't there, with the link it can't be without where it has one.</summary>
        public void Make(string? link, params string[] labels)
        {
            var field = At(labels);
            var asks = FormEdits.AsksFirst(field.Type!);
            Assert.Equal(link is not null, asks is not null);
            Form.Make(field.Path, link: link is null ? null : Found(link, asks!.Targets!));
        }

        public FieldPath Add(string? kind, string? link, params string[] labels)
        {
            var field = At(labels);
            var element = field.Type!.Element!;
            var named = kind is null ? null : Assert.Single(Form.KindsFor(element), k => k.Label == kind).Value;
            var targets = element.Kind == FieldKind.Link ? element.Targets : FormEdits.AsksFirst(element, named)?.Targets;
            Assert.Equal(link is not null, targets is not null);
            return Form.Add(field.Path, named, link is null ? null : Found(link, targets!));
        }

        public void Enter(string key, string value, params string[] labels)
        {
            var field = At(labels);
            var pick = Found(key, field.Type!.Key!.Targets!);
            Form.Write(Form.AddEntry(field.Path, pick.Id.ToString()), value);
        }
    }

    /// <summary>A new record by its name alone, whose ID comes of it.</summary>
    private static Hands Make(ModSession session, string type, string name, string id)
    {
        var made = Id($"{session.Mod!.Id}:{type}/{RecordNames.KeyFor(session.Plugins, session.Mod.Id, type, name)}");
        Assert.Equal(id, made.ToString());
        session.Create(made, name: name);
        return new Hands(session, made);
    }

    [Fact]
    public async Task TheSamplesRecordsAreMadeByTheForm()
    {
        var session = New();

        // The quest's flags. A journal entry is made from the flag that adds it, and its text then written.
        var met = Make(session, "flag", "Met Maren", "sample:flag/met_maren");
        Assert.Equal("Met Maren", met.At("Label").Value!.GetValue<string>());
        foreach (var (key, label, entry, text) in new[]
        {
            ("asked", "Maren asked for her bow", "asked", "Maren, an old ranger camped below the Mirari's village, lost her father's bow fleeing goblins, on past the Mirari houses where the land drops away. I said I'd look for it. "),
            ("returned", "Showed Maren her bow", "returned", "I found Maren's bow. She gave it to me to keep, and she'll teach me what she knows of the woods. "),
            ("hunted", "Maren paid a bounty", "hunted", "Maren pays a bounty on the beasts I bring down, rats to bears, and twice as much for a quick kill. "),
        })
        {
            session.Create(Id($"sample:flag/{key}"), name: label);
            new Hands(session, Id($"sample:flag/{key}")).PickNew(Id($"sample:journal/{entry}"), entry, "Journal");
            new Hands(session, Id($"sample:journal/{entry}")).Type(text, "Text");
        }
        session.Create(Id("sample:flag/chest_opened"), name: "Opened the chest with Maren's bow");
        foreach (var beast in Beasts)
            session.Create(Id($"sample:flag/bagged_{beast.Replace(' ', '_')}"), name: $"Brought down a {(beast is "rat" or "bat" ? $"giant {beast}" : beast)}");

        var bow = Make(session, "item", "Maren's Bow", "sample:item/marens_bow");
        bow.Pick("aidyn:image/0x35CA", "Icon");
        bow.Type("900", "Price");
        bow.Type("weapon", "Kind");
        bow.Make("aidyn:weaponskill/4", "Weapon");
        bow.Type("3", "Weapon", "Damage");
        bow.Type("200", "Weapon", "Range");
        bow.Type("40", "Weapon", "Hit");
        bow.Pick("aidyn:request/14", "Weapon", "Request");
        bow.Pick("aidyn:element/14", "Weapon", "Damage type");
        bow.Make(null, "Weapon", "Missile");
        bow.Pick("aidyn:scene/0x348F", "Weapon", "Missile", "Scene");
        bow.Type("8", "Weapon", "Missile", "Speed");
        bow.Type("0", "Weapon", "Missile", "Turn");
        bow.Add(null, "aidyn:sequence/0x0706", "Weapon", "Sounds");
        bow.Form.Duplicate(bow.At("Weapon", "Sounds", "0").Path);
        bow.Enter("Strength", "12", "Requirements");
        bow.Make(null, "Bonuses");
        bow.Enter("aidyn:skill/6", "1", "Bonuses", "Skills");
        bow.Pick("aidyn:scene/0x34CF", "Model");

        var flames = new Hands(session, Id("aidyn:spell/0x0303"));
        flames.Type("7", "Stamina");
        flames.Type("The target(s) of this spell are attacked by wicked dragon flames emanating from the caster, which burn hotter as the caster's Rank in the spell rises.", "Description");
        flames.Type("2", "Effects", "0", "Dice count", "Flat");
        flames.Type("0.5", "Effects", "0", "Dice count", "Per level");

        var bounty = Make(session, "trigger", "Bounty", "sample:trigger/bounty");
        Assert.Contains("Someone dies in a battle", Vocabulary.Of(bounty.At("On event").Type!.Words!).Select(w => w.Label));
        bounty.Type("combatant.died", "On event");
        Assert.Equal(["entity"], bounty.Form.TargetsAt(bounty.At("Subject")));
        bounty.Add("It's one of a side", null, "If");
        bounty.Type("enemies", "If", "0", "Side");
        bounty.Add("Flag is set", "Showed Maren her bow", "If");
        bounty.Add("Call Lua", null, "Do");
        bounty.Type("sample:bounty.lua", "Do", "0", "File");
        bounty.Type("onKill", "Do", "0", "Function");
        bounty.Add(null, "Maren paid a bounty", "Do", "0", "Writes");
        foreach (var beast in Beasts)
            bounty.Add(null, $"sample:flag/bagged_{beast.Replace(' ', '_')}", "Do", "0", "Writes");
        Assert.Equal("Call Lua: onKill, in sample:bounty.lua", bounty.Form.Words.Of(bounty.At("Do", "0").Value, bounty.At("Do", "0").Type!));

        var maren = Make(session, "entity", "Maren", "sample:entity/maren");
        maren.Pick("aidyn:image/0x0124", "Portrait");
        maren.Make("aidyn:actor/0x279C", "Body");
        foreach (var (label, value) in new[]
        {
            ("Radius", "0.5"), ("Scale", "1"), ("Height", "1.7"), ("Strike", "0.4"), ("Stop reach", "0.3"), ("Stop pace", "3"), ("Stride", "10"), ("Set off turn", "20"), ("Alpha", "255"),
            ("Bow hand", "usual"), ("Trek radius", "0.5"),
        })
            maren.Type(value, "Body", label);
        maren.Make(null, "Sounds");
        maren.Pick("aidyn:footsteps/2", "Sounds", "Footsteps");
        maren.Make("aidyn:school/0", "Sheet");
        maren.Type("named", "Sheet", "Category");
        maren.Pick("aidyn:aspect/2", "Sheet", "Aspect");
        maren.Tick("Sheet", "True name");
        maren.Type("9", "Sheet", "Level");
        foreach (var (n, value) in new[] { (0, 14), (1, 16), (2, 17), (3, 13), (4, 12), (5, 14) })
            maren.Enter($"aidyn:stat/{n}", $"{value}", "Sheet", "Attributes");
        foreach (var (n, value) in new[] { (2, 4), (6, 7), (7, 5) })
            maren.Enter($"aidyn:skill/{n}", $"{value}", "Sheet", "Skills");
        maren.Enter("aidyn:weaponskill/4", "8", "Sheet", "Weapon skills");
        maren.Enter("aidyn:weaponskill/9", "3", "Sheet", "Weapon skills");
        maren.Type("1", "Sheet", "Damage");
        maren.Make(null, "Combat");
        maren.Tick("Combat", "Bystander");

        await session.CatchUpAsync();
        // But for the Lua, which no form writes.
        Assert.All(session.Check.Report.Problems, p => Assert.Contains("bounty.lua", p.Message, StringComparison.Ordinal));

        var sample = PluginSet.Load([fixture.Data.Dir, SampleFolder]);
        var left = new[] { "chunk", "script", "menu", "menulook", "setting", "game" };
        Assert.Equal(sample.Ids.Where(i => sample.Sources(i).Count > 0 && !left.Contains(i.Type)).ToHashSet(), session.Touched.ToHashSet());
        foreach (var id in session.Touched)
        {
            string Whole(PluginSet set) => JsonSerializer.Serialize(typeof(PluginSet).GetMethods().Single(m => m.Name == "TryGet" && m.GetParameters().Length == 1)
                .MakeGenericMethod(RecordTypes.ClassOf(id.Type)!).Invoke(set, [id]), RecordTypes.ClassOf(id.Type)!, PluginJson.Complete);
            Assert.Equal(Whole(sample), Whole(session.Plugins));
            Assert.True(JsonNode.DeepEquals(Sorted(sample.GetJson(id)), Sorted(session.Plugins.GetJson(id))), $"{id}\n{session.Plugins.GetJson(id)}");
        }
        // The spell's patch takes the base's effect out and puts its own in, as the sample's does, rather than writing the list over.
        Assert.Equal(sample.Sources(flames.Form.Record).SelectMany(s => s.Paths).Order(), session.Plugins.Sources(flames.Form.Record).SelectMany(s => s.Paths).Order());

        // And every step back again leaves an empty mod.
        while (session.Undo() is not null)
        {
        }
        Assert.Empty(session.Touched);
    }

    /// <summary>
    /// Someone who keeps a shop, made from an empty mod by what their page and the shop's can do: a copy of another, changed, with a shop given them from their page, and its stock picked one after another,
    /// which then asks what the game would.
    /// </summary>
    [Fact]
    public async Task AKeeperAndTheirShopAreMadeFromTheirPages()
    {
        var session = New();
        var commoner = Id("aidyn:entity/0x022F");
        var tamsin = Id($"sample:entity/{RecordNames.KeyFor(session.Plugins, "sample", "entity", "Tamsin")}");
        session.Create(tamsin, commoner, "Tamsin");
        FormRows Page(RecordId id, Func<RecordForm, FormLayout> layout)
        {
            var rows = new FormRows(new RecordForm(session, id)) { Layout = layout };
            rows.OpenSome();
            return rows;
        }
        // By what's in sight on the page, as it opens.
        static FieldPath On(FormRows rows, string path) => Assert.Single(rows.Build().SelectMany(r => r.Kind is FormRowKind.Compact or FormRowKind.Unset ? r.Parts : r.IsField ? [r.Field] : []), f => f.Path.Text == path).Path;
        var who = Page(tamsin, FormLayouts.Entity);
        who.Form.Write(On(who, "sheet.level"), "4");
        who.Form.Write(On(who, "sheet.skills.aidyn:skill/5"), "6");
        who.Form.Link(On(who, "sheet.armor"), Id("aidyn:item/0x0501"));
        who.Form.Set(On(who, "combat.bystander"), true);
        Assert.Null(EntityTies.Of(session.Catalog, tamsin).Shop);

        var shop = EntityTies.MakeShop(session, tamsin);
        Assert.Equal("sample:shop/tamsin", shop.ToString());
        var stock = Page(shop, FormLayouts.Shop);
        Assert.Equal(["shopkeeper"], stock.Build().Where(r => r.IsField).Select(r => r.Field.Path.Text));
        foreach (var item in new[] { "Dagger", "Herb", "Healing Potion" })
            stock.Form.Add(FieldPath.Root.Field("stock"), link: new LinkSearch(session.Catalog, ["item"]).Find(item, 1, out _)[0].Id);
        var dagger = stock.Build().First(r => r.Kind == FormRowKind.Compact);
        stock.Form.Write(dagger.Parts[1].Path, "1.5");
        // An order of the mod's own can be changed.
        Assert.True(stock.Form.CanMove(dagger.Field.Path));

        await session.CatchUpAsync();
        Assert.Empty(session.Check.Report.All);
        Assert.Equal("Tamsin's shop, 3 items", session.Catalog.Find(shop)!.Summary);

        var plugins = session.Plugins;
        var (rules, items) = (CharacterRules.From(plugins), ItemCatalog.From(plugins));
        var (record, keeper) = (plugins.Get<ShopRecord>(shop), plugins.Get<EntityRecord>(tamsin));
        Party Alone()
        {
            var party = new Party(items);
            party.Add(Character.Create(plugins.Get<EntityRecord>(Id("aidyn:entity/0x023F")), rules, plugins.Get<SpellRecord>, _ => false, items));
            return party;
        }
        // Alaron has no Merchant to barter with, so it's the keeper's 6, at 0.05 a level.
        var prices = new ShopPrices(record, keeper, Alone(), items);
        Assert.Null(prices.Barterer);
        Assert.Equal((6, 1.3, 0.35), (prices.Keeper, Math.Round(prices.Buying, 4), Math.Round(prices.Selling, 4)));
        Assert.Equal((97, 17), prices.Of(record.Stock[0].Item));
        Assert.Null(prices.Of(Id("aidyn:item/0x0501")));
        // And it's what the game's own window asks.
        var open = Shop.Open(record, keeper, Alone(), items);
        Assert.Equal(open.Stock.Stacks.Select(s => open.BuyPrice(s.Instance)), record.Stock.Select(s => prices.Of(s.Item)!.Value.Asks));
    }

    /// <summary>Every base entity and shop is on its page whole: no field out of reach, none there twice.</summary>
    [Fact]
    public void EveryEntityAndShopFitsItsPage()
    {
        var session = New();
        var gone = new List<string>();
        foreach (var (type, layout) in new (string, Func<RecordForm, FormLayout>)[] { ("entity", FormLayouts.Entity), ("shop", FormLayouts.Shop) })
        {
            foreach (var id in session.Plugins.Ids.Where(i => i.Type == type).ToList())
            {
                var rows = new FormRows(new RecordForm(session, id)) { Layout = layout };
                rows.OpenSome();
                // As it opens, with nothing folded out, what's set is told of by a section's line at least.
                foreach (var section in rows.Build().Where(r => r.Kind == FormRowKind.Section).ToList())
                    rows.Open(section, true);
                var built = rows.Build();
                if (built.GroupBy(r => r.Key).FirstOrDefault(g => g.Count() > 1) is { } twice)
                    gone.Add($"{id} has {twice.Key} twice");
                var there = built.Where(r => r.IsField || r.Kind is FormRowKind.Heading or FormRowKind.TableHead).Select(r => r.Field.Path.Text).ToHashSet();
                foreach (var path in Leaves(rows.Form.Root!, rows.Form))
                {
                    if (!there.Any(t => path == t || path.StartsWith(t + ".", StringComparison.Ordinal) || path.StartsWith(t + "[", StringComparison.Ordinal)))
                        gone.Add($"{id} {path}");
                }
            }
        }
        Assert.Empty(gone);

        static IEnumerable<string> Leaves(FormField field, RecordForm form) =>
            form.In(field).Where(f => f.IsSet && f.Type?.Kind != FieldKind.Id).SelectMany(f => f.Type is { Kind: FieldKind.Object } ? Leaves(f, form) : [f.Path.Text]);
    }

    // With its fields in one order, as a form puts a field where its type has it and an author where they like.
    private static JsonNode? Sorted(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => KeyValuePair.Create(f.Key, Sorted(f.Value)))),
        JsonArray a => new JsonArray([.. a.Select(Sorted)]),
        _ => node?.DeepClone(),
    };
}
