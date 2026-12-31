using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>
/// The Party tab's menus (<see cref="PartyMenus"/>, docs/systems/menus.md#the-party-tabs-menus) against 1.0's own arithmetic: every word and picture of them, for everyone in the story saves and everything they have.
/// </summary>
public sealed class PartyMenusTests(Na10Import fixture)
{
    private static readonly Rgba Red = new(130, 80, 80, 255);

    private PluginSet Set => fixture.Data.Set;

    /// <summary>A word or a picture, where it is on the screen and in what colour.</summary>
    private readonly record struct Mark(string What, int X, int Y, int Width, int Height, Rgba? Color);

    /// <summary>What a menu shows, once nothing in it moves, but for the page's own pictures.</summary>
    private static HashSet<Mark> Marks(MenuRun run)
    {
        var marks = new HashSet<Mark>();
        for (var i = 0; i < run.Pieces.Count; i++)
        {
            var (piece, now) = (run.Pieces[i], run.DrawnOf(i));
            if (now.Opacity <= 0 || piece.Image is { } page && (page == MenuImages.PartyTab || page == MenuImages.PartyTabPlain))
                continue;
            // What's cut off altogether isn't there, as a list that's been slid from.
            if (now.Clip is { } cut && (now.Box.Left >= cut.Right || now.Box.Right <= cut.Left || now.Box.Top >= cut.Bottom))
                continue;
            if (piece.Image is { } image)
                marks.Add(new(image.ToString(), (int)now.Inside.Left, (int)now.Inside.Top, (int)now.Inside.Width, (int)now.Inside.Height, null));
            if (piece.Text is { } text)
                marks.UnionWith(Glyphs(text, (int)now.Inside.Left, (int)now.Inside.Top, piece is { IsChosen: true, Look.Id.Key: "party_row" } ? null : run.ColorOf(piece)));
        }
        return marks;
    }

    private static IEnumerable<Mark> Glyphs(TextRun text, int x, int y, Rgba? color) => text.Glyphs.Select(g => new Mark($"{g.Face} {g.SourceX} {g.SourceY}", g.X + x, g.Y + y, g.Width, g.Height, color));

    /// <summary>What 1.0 draws, by the widgets' own places, and the port's choices where those are others.</summary>
    private sealed class Drawing(PluginSet set)
    {
        private readonly TextLayout _main = TextLayout.Main(set), _slim = TextLayout.Of(set, set.Singleton<GameRecord>().SlimFont);

        public HashSet<Mark> Marks { get; } = [];

        public void Image(RecordId? image, int x, int y, int? size = null)
        {
            if (image is not { } shown)
                return;
            var its = set.ImageSize(shown);
            Marks.Add(new(shown.ToString(), x, y, size ?? its.Width, size ?? its.Height, null));
        }

        /// <returns>How tall it is.</returns>
        public int Text(string text, int x, int y, Rgba? color, bool isMain = false, int right = 9999)
        {
            var run = (isMain ? _main : _slim).Print(text, x, y, new ScreenRect(x, 0, right, 9999), default);
            Marks.UnionWith(Glyphs(run, 0, 0, color));
            return (isMain ? _main : _slim).Height(text, x, right);
        }

        private string Fit(string text, int width) => _slim.Fit(text, width);

        public void Header(PartyMenu menu)
        {
            var shown = menu.Shown!;
            foreach (var (i, slot) in menu.PortraitOrder.Index())
                Image(menu.Portrait(menu.Party.Slots[slot]!.Entity), i == 0 ? 22 : 67 + 29 * (i - 1), i == 0 ? 26 : 39, i == 0 ? 40 : 24);
            Text(shown.Name, 69, 28, Red);
            var aspect = shown.Rules.AspectIcon(shown.Aspect);
            Image(aspect, 22, 70);
            Image(shown.Rules.SchoolIcon(shown.School), 22 + (aspect is { } icon ? set.ImageSize(icon).Width + 2 : 0), 70);
            if (shown.Hp * 80 / shown.MaxHp > 0)
                Marks.Add(new(MenuImages.HealthBar.ToString(), 220, 27, 80, 10, null));
            Text($"{shown.Hp}", 223, 41, Red, isMain: true);
            Text($"{shown.MaxHp}", 255, 41, Red, isMain: true);
            Text($"{shown.Level}", 223, 55, Red, isMain: true);
            Text($"{menu.Party.Gold}", 223, 69, Red, isMain: true);
        }

        public void Silhouette(PartyMenu menu)
        {
            (int X, int Y)[] slots = [(28, 119), (28, 138), (28, 157), (58, 74), (58, 96), (48, 115), (68, 115), (58, 134), (58, 192), (88, 119), (88, 138), (88, 157), (108, 119), (108, 138), (108, 157)];
            foreach (var slot in Enum.GetValues<EquipmentSlot>())
                Image(menu.WornIcon(slot, menu.Shown) ?? MenuImages.EmptySlots[(int)slot], slots[(int)slot].X, slots[(int)slot].Y, 16);
            Image(MenuImages.SliderBoth, 126, 207);
        }

        public void Title(RecordId title, int centre, int? top = null, int? foot = null)
        {
            var size = set.ImageSize(title);
            Image(title, centre - size.Width / 2, top ?? foot!.Value - size.Height);
        }

        /// <summary>A list's rows from its corner, as many as show, with the cursor in sight as gone down to from the top, and its arrows.</summary>
        private void Rows<T>(MenuList<T> list, int left, int top, int right, int pitch, int visible, bool isUsed, Action<T, int, Rgba?> row)
        {
            var first = Math.Max(0, list.Cursor - visible + 1);
            for (var i = first; i < Math.Min(list.Rows.Count, first + visible); i++)
                row(list.Rows[i], top + (i - first) * pitch, isUsed && i == list.Cursor ? null : Red);
            if (first > 0)
                Image(MenuImages.ScrollUp, left + 15, top - 13);
            if (first + visible < list.Rows.Count)
                Image(MenuImages.ScrollDown, right - 15, top - 13);
        }

        private void Values(string name, int value, int change, int nameAt, int changeAt, int left, int right, int y, Rgba? color)
        {
            var said = change == 0 ? "" : change < 0 ? $"({change})" : $"(+{change})";
            var width = change == 0 ? _slim.Width($"{value}") : changeAt - 79 + _slim.Width(said);
            var shift = Math.Clamp(nameAt + _slim.Width(name) + 4 - 79, 0, Math.Max(0, right - left - 4 - 79 - width));
            Text(Fit(name, 79 + shift - 4 - nameAt), left + nameAt, y, color);
            Text($"{value}", left + 79 + shift, y, Red);
            if (change != 0)
                Text(said, left + changeAt + shift, y, change < 0 ? new Rgba(128, 0, 0, 255) : new Rgba(0, 128, 0, 255));
        }

        public void Items(PartyMenu menu, MenuList<InventoryRow> list, int left, int top, int right, int visible, bool isUsed = true) => Rows(list, left, top, right, 13, visible, isUsed, (row, y, color) =>
        {
            if (row.Wearer is { } wearer)
                Image(menu.Portrait(menu.Party.Slots[wearer]!.Entity), left, y, 12);
            Image(row.Item.Icon, left + 13, y, 12);
            if (row.Quantity != 0)
                Text($"{row.Quantity}", left + 26, y, Red);
            var nameAt = row.Quantity != 0 ? 42 : 30;
            Text(Fit(row.Item.Name, right - left - nameAt), left + nameAt, y, color);
        });

        public void Skills(MenuList<SkillRow> list, int left, int top, int right, int visible, bool isUsed = true) => Rows(list, left, top, right, 13, visible, isUsed, (row, y, color) =>
        {
            Image(row.Icon, left, y);
            Values(row.Name, row.Value, row.Change, 12, 95, left, right, y, color);
        });

        public void Spells(MenuList<SpellRow> list, int left, int top, int right, int visible, bool isUsed = true) => Rows(list, left, top, right, 13, visible, isUsed, (row, y, color) =>
        {
            Image(row.Aspect, left, y);
            Image(row.School, left + 12, y);
            Image(row.Symbol, left + 24, y);
            Text($"{row.Rank}", left + 36, y, Red);
            Text(Fit(row.Name, right - left - 50), left + 50, y, color);
        });

        /// <summary>The member's list on the right, with its title.</summary>
        public void List(PartyMenu menu, bool isUsed = true, RecordId? title = null)
        {
            Title(title ?? menu.List switch { PartyList.Inventory => MenuImages.InventoryTitle, PartyList.Stats => MenuImages.StatsTitle, PartyList.Skills => MenuImages.SkillsTitle, _ => MenuImages.SpellsTitle }, 230, top: 81);
            switch (menu.List)
            {
                case PartyList.Inventory:
                    Items(menu, menu.Inventory, 160, 101, 300, 8, isUsed);
                    break;
                case PartyList.Skills:
                    Skills(menu.Skills, 160, 101, 300, 8, isUsed);
                    break;
                case PartyList.Spells:
                    Spells(menu.Spells, 160, 101, 300, 8, isUsed);
                    break;
                default:
                    Rows(menu.Stats, 160, 101, 300, 11, 6, isUsed, (row, y, color) => Values(row.Name, row.Value, row.Change, 0, 100, 160, 300, y, color));
                    var lines = menu.Experience!;
                    var x = 160 + _slim.Width(lines.RemainingLabel) + 4;
                    foreach (var (i, (label, value)) in new[] { (lines.RemainingLabel, lines.Remaining), (lines.TotalLabel, lines.Total), (lines.NextLevelLabel, lines.NextLevel) }.Index())
                    {
                        Text(label, 160, 171 + 11 * i, Red);
                        Text(value, x, 171 + 11 * i, Red);
                    }
                    break;
            }
        }

        public void Parchment()
        {
            Image(MenuImages.ParchmentShadow, 5, 60);
            Image(MenuImages.Parchment, 0, 58);
        }

        /// <summary>A popup's title, measured in the main font and drawn in the slim one, and its rows.</summary>
        public void Popup(PartyMenu menu, CraftingMenu popup)
        {
            Parchment();
            var x = Math.Max(23, 93 - _main.Width(popup.Title) / 2);
            Text(Fit(popup.Title, 149 - x), x, 70, Red);
            var isMembers = popup.Task == CraftingTask.Members;
            var first = Math.Max(0, popup.Rows.Cursor + 1 - (isMembers ? 4 : popup.Task == CraftingTask.Potions ? 11 : 10));
            for (var i = first; i < popup.Rows.Rows.Count && i < first + (isMembers ? 4 : popup.Task == CraftingTask.Potions ? 11 : 10); i++)
            {
                var (row, y, color) = (popup.Rows.Rows[i], 81 + (i - first) * (isMembers ? 28 : 11), i == popup.Rows.Cursor ? (Rgba?)null : Red);
                if (row.Member is { } slot && isMembers)
                {
                    Image(menu.Portrait(menu.Party.Slots[slot]!.Entity), 23, y, 25);
                    Text(row.Text, 50, y, color);
                    Text(row.Health ?? "", 48, y + 16, color);
                }
                else
                    Text(Fit(row.Text, 126), 23, y, color);
            }
        }

        public void Details(MenuDetails details)
        {
            Parchment();
            var y = 70;
            if (details.Icon is { } icon)
            {
                var size = set.ImageSize(icon);
                Image(icon, 23, 70);
                Text(Fit(details.Title!, 126 - size.Width - 2), 25 + size.Width, 70 + size.Height + 2 - 11, Red);
                y += size.Height + 6;
            }
            foreach (var line in details.Lines)
                y += Line(line, y);
            y = details.FooterTop ?? (details.FooterBottom is { } bottom ? bottom - 11 * details.Footer.Count : y);
            foreach (var line in details.Footer)
                y += Line(line, y);
        }

        private int Line(DetailLine line, int top)
        {
            var (x, height, right) = (line.Indent ? 39 : 23, 11, 149);
            var width = line.Right.OfType<DetailText>().Sum(t => _slim.Width(t.Text));
            foreach (var piece in line.Left)
            {
                if (piece is DetailImage image)
                {
                    Image(image.Image, x, top, image.Size);
                    x += (image.Size ?? set.ImageSize(image.Image).Width) + 2;
                }
                else if (piece is DetailText text && line.Wrap)
                    height = Text(text.Text, 23, top, text.Color, right: 149);
                else if (piece is DetailText word)
                {
                    var said = line.Right is [DetailText, ..] ? Fit(word.Text, 149 - x - width - 4) : word.Text;
                    Text(said, x, top, word.Color);
                    x += _slim.Width(said);
                }
            }
            foreach (var piece in line.Right.Reverse())
            {
                if (piece is DetailText text)
                    Text(text.Text, right -= _slim.Width(text.Text), top, text.Color);
                else if (piece is DetailImage image)
                    Image(image.Image, right -= set.ImageSize(image.Image).Width, top - 2);
            }
            return height;
        }

        public int MainHeight(string text, int x, int right) => _main.Height(text, x, right);
    }

    private MenuRun Run(IMenuModel model, int width = 320, int height = 240)
    {
        var run = new MenuRun(Set, model, style: MenuStyles.For(Set).Offered.First(s => s.Lines == height));
        run.Resize(width, height);
        run.Update();
        return run;
    }

    /// <summary>Goes on until nothing moves.</summary>
    private static void Settle(IPartyWindow window, params MenuRun[] runs)
    {
        for (var i = 0; i < 24; i++)
        {
            window.Step();
            foreach (var run in runs)
                run.Update();
        }
    }

    private static void Same(HashSet<Mark> expected, HashSet<Mark> marks, string where)
    {
        var (missing, more) = (expected.Except(marks).Take(4).ToList(), marks.Except(expected).Take(4).ToList());
        Assert.True(missing.Count + more.Count == 0, $"{where}: not there {string.Join("; ", missing)}, and there besides {string.Join("; ", more)}");
    }

    private void Check(IPartyWindow window, MenuRun run, Action<Drawing> draw, string where)
    {
        var expected = new Drawing(Set);
        expected.Header(window.Menu);
        draw(expected);
        Same(expected.Marks, Marks(run), where);
    }

    /// <summary>Everyone's header, silhouette and four lists, with the cursor on each row in turn, in all four story saves.</summary>
    [Theory]
    [InlineData('A')]
    [InlineData('B')]
    [InlineData('C')]
    [InlineData('D')]
    public void EveryListOfEveryoneIsWhere10HasIt(char save)
    {
        var party = StorySaves.Game(Set, save).Party;
        var menu = PartyMenu.From(Set, party);
        var run = Run(new PartyModel(menu, new PartySurround()));
        for (var who = 0; who < party.Members.Count(); who++)
        {
            foreach (var list in Enum.GetValues<PartyList>())
            {
                menu.ShowList(list);
                menu.Point(0);
                Settle(menu, run);
                var rows = list switch { PartyList.Inventory => menu.Inventory.Rows.Count, PartyList.Stats => menu.Stats.Rows.Count, PartyList.Skills => menu.Skills.Rows.Count, _ => menu.Spells.Rows.Count };
                for (var row = 0; row < Math.Max(1, rows); row++)
                {
                    menu.Point(row);
                    menu.Step();
                    run.Update();
                    Check(menu, run, d =>
                    {
                        d.Silhouette(menu);
                        d.List(menu);
                    }, $"{save}, {menu.Shown!.Name}'s {list}, row {row}");
                }
            }
            menu.ChangeMember(1);
            Settle(menu, run);
        }
    }

    /// <summary>The details of everything that anyone has, a line at a time, with armor's totals and a spell's needs.</summary>
    [Fact]
    public void TheDetailsOfEverythingAreWhere10HasThem()
    {
        var party = StorySaves.Game(Set, 'A').Party;
        var catalog = ItemCatalog.From(Set);
        foreach (var item in catalog.All.Where(i => i.Name.Length > 0))
            party.Inventory.Add(item.Id);
        var menu = PartyMenu.From(Set, party);
        var seen = 0;
        for (var who = 0; who < party.Members.Count(); who++)
        {
            foreach (var list in Enum.GetValues<PartyList>())
            {
                menu.ShowList(list);
                var rows = list switch { PartyList.Inventory => menu.Inventory.Rows.Count, PartyList.Stats => menu.Stats.Rows.Count, PartyList.Skills => menu.Skills.Rows.Count, _ => menu.Spells.Rows.Count };
                for (var row = 0; row < rows; row++)
                {
                    menu.Point(row);
                    if (menu.Details() is not { } details)
                        continue;
                    var pane = new DetailsPane(new MenuClock());
                    pane.Press(details);
                    var clock = (MenuClock)pane.Clock;
                    var run = Run(new DetailsModel(pane));
                    for (var i = 0; i < 5; i++)
                    {
                        clock.Step();
                        run.Update();
                    }
                    Assert.Equal(1, run.Opacity);
                    var expected = new Drawing(Set);
                    expected.Details(details);
                    Same(expected.Marks, Marks(run), $"{menu.Shown!.Name}'s {list}, row {row}, {details.Title}");
                    seen++;
                }
            }
            menu.ChangeMember(1);
        }
        Assert.True(seen > 300, $"{seen}");
    }

    /// <summary>The loot's window and a shop's: the pile, the party's list, which of them has the cursor, and the line.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LootAndShopsAreWhere10HasThem(bool isShop)
    {
        var game = StorySaves.Game(Set, 'A');
        var stock = Set.All<ShopRecord>(RecordTypes.Shop).First();
        var loot = new ItemPile(game.Party.Inventory.Catalog);
        foreach (var item in game.Party.Inventory.Catalog.All.Where(i => i.Name.Length > 0).Take(9))
            loot.Add(item.Id, 2);
        var barter = isShop ? BarterMenu.ForShop(Set, Shop.Open(stock, Set.Get<EntityRecord>(stock.Shopkeeper), game.Party, game.Party.Inventory.Catalog)) : BarterMenu.ForLoot(Set, game.Party, loot, 45, null);
        var run = Run(new BarterModel(barter, new PartySurround()));
        foreach (var side in new[] { -1, 1 })
        {
            ((IPartyWindow)barter).Sideways(side);
            var rows = barter.OnPile ? barter.Pile.Rows.Count : barter.Party.Inventory.Rows.Count;
            Assert.Equal(side < 0, barter.OnPile);
            for (var row = 0; row < rows; row++)
            {
                barter.Point(row);
                Settle(barter, run);
                Check(barter, run, d =>
                {
                    d.List(barter.Party, isUsed: !barter.OnPile, isShop ? MenuImages.SellTitle : MenuImages.InventoryTitle);
                    d.Parchment();
                    d.Title(isShop ? MenuImages.BuyTitle : MenuImages.TreasureTitle, 90, foot: 85);
                    d.Items(barter.Party, barter.Pile, 20, 88, 157, 6, isUsed: barter.OnPile);
                    d.Text(barter.PileLine, 30, 169, Red);
                }, $"{(isShop ? "shop" : "loot")}, {side}, row {row}");
            }
        }
    }

    /// <summary>Every trainer's lists beside everyone's own, whose cursor is on what the trainer's is on, or nowhere.</summary>
    [Fact]
    public void TrainingIsWhere10HasIt()
    {
        var party = StorySaves.Game(Set, 'A').Party;
        var rules = CharacterRules.From(Set);
        var trainers = Set.All<EntityRecord>(RecordTypes.Entity).Select(e => Trainer.Of(e, rules, Set)).OfType<Trainer>().ToList();
        Assert.NotEmpty(trainers);
        foreach (var trainer in trainers)
        {
            var training = TrainingMenu.For(Set, party, trainer, null);
            var run = Run(new TrainingModel(training, new PartySurround()));
            for (var i = 0; i < 2 * party.Members.Count(); i++)
            {
                training.Point(0);
                Settle(training, run);
                for (var row = 0; row < Math.Max(1, training.OnSpells ? training.Spells.Rows.Count : training.Skills.Rows.Count); row++)
                {
                    training.Point(row);
                    Settle(training, run);
                    // The member's list is where the trainer's took it, and not as it would be gone down to.
                    Check(training, run, d =>
                    {
                        d.List(training.Party, training.Followed);
                        d.Parchment();
                        d.Title(MenuImages.TrainTitle, 90, foot: 86);
                        foreach (var (n, line) in training.PriceLines.Index())
                            d.Text(line, 30, 169 + 11 * n, Red);
                        if (training.OnSpells)
                            d.Spells(training.Spells, 20, 88, 157, 6);
                        else
                            d.Skills(training.Skills, 20, 88, 157, 6);
                    }, $"trainer {trainers.IndexOf(trainer)}, {training.Party.Shown!.Name}, row {row}");
                }
                if (i % 2 == 0)
                    ((IPartyWindow)training).Sideways(1);
                else
                    training.ChangeMember(1);
            }
        }
    }

    /// <summary>What a battle came to, with none to four of them a level up.</summary>
    [Fact]
    public void WhatABattleCameToIsWhere10HasIt()
    {
        var party = StorySaves.Game(Set, 'A').Party;
        foreach (var count in Enumerable.Range(0, 5))
        {
            var levelled = party.Members.Take(count).ToList();
            var spoils = PostBattleMenu.For(Set, party, new BattleSpoils(0, 12_345, new ItemPile(party.Inventory.Catalog), levelled));
            var run = Run(new SpoilsModel(spoils, new PartySurround()));
            // The list is drawn over the parchment's shadow, which reaches under it.
            Assert.True(run.Pieces.Index().First(p => p.Item.Element.StartsWith("stats_row", StringComparison.Ordinal)).Index > run.Pieces.Index().Last(p => p.Item.Image == MenuImages.ParchmentShadow || p.Item.Image == MenuImages.Parchment).Index);
            foreach (var row in Enumerable.Range(0, 6))
            {
                spoils.Point(row);
                Settle(spoils, run);
                Check(spoils, run, d =>
                {
                    d.List(spoils.Party);
                    d.Parchment();
                    d.Title(MenuImages.TrainTitle, 90, foot: 88);
                    d.Text(spoils.Earned, 20, 92, Red, right: 150);
                    var y = 92 + d.MainHeight(spoils.Earned, 20, 150) + 4;
                    foreach (var line in spoils.Levelled)
                        y += d.Text(line, 20, y, Red, right: 155);
                    d.Text(spoils.CostLines[0], 20, 186, Red);
                    d.Text(spoils.CostLines[1], 20, 197, Red);
                }, $"{count} levelled, row {row}");
            }
        }
    }

    /// <summary>The skills' popups, with every row chosen: the recipes, what the Healer does, whom to and which stat.</summary>
    [Fact]
    public void TheSkillsPopupsAreWhere10HasThem()
    {
        var seen = new HashSet<CraftingTask>();
        foreach (var save in "ABCD")
        {
            var game = StorySaves.Game(Set, save);
            foreach (var item in game.Party.Inventory.Catalog.All.Where(i => i.Name.Length > 0))
                game.Party.Inventory.Add(item.Id, 5);
            var menu = PartyMenu.From(Set, game.Party);
            for (var who = 0; who < game.Party.Members.Count(); who++)
            {
                foreach (var skill in new[] { Skill.Alchemist, Skill.Mechanic, Skill.Healer })
                {
                    foreach (var first in Enumerable.Range(0, 3))
                    {
                        menu.ShowList(PartyList.Skills);
                        var at = menu.Skills.Rows.ToList().FindIndex(r => r.Skill == skill);
                        if (at < 0)
                            continue;
                        menu.Point(at);
                        menu.Accept();
                        See();
                        if (menu.Crafting is { Task: CraftingTask.Actions } actions && first < actions.Rows.Rows.Count)
                        {
                            menu.Point(first);
                            menu.Accept();
                            See();
                        }
                        while (menu.HasPopup)
                        {
                            menu.Back();
                            menu.Step();
                        }
                    }
                }
                menu.ChangeMember(1);
            }

            void See()
            {
                var run = Run(new CraftingModel(menu));
                Settle(menu, run);
                if (menu.Crafting is not { } popup)
                    return;
                seen.Add(popup.Task);
                for (var row = 0; row < popup.Rows.Rows.Count; row++)
                {
                    menu.Point(row);
                    Settle(menu, run);
                    var expected = new Drawing(Set);
                    expected.Popup(menu, popup);
                    Same(expected.Marks, Marks(run), $"{save}, {menu.Shown!.Name}'s {popup.Task}, row {row}");
                }
            }
        }
        Assert.Superset(new HashSet<CraftingTask> { CraftingTask.Potions, CraftingTask.Actions, CraftingTask.Members }, seen);
    }

    /// <summary>All of them are the original's frame in the middle of the screen, whatever its height and shape.</summary>
    [Fact]
    public void AWiderOrFinerScreenHasTheFrameInItsMiddle()
    {
        var party = StorySaves.Game(Set, 'A').Party;
        foreach (var (width, height) in new[] { (320, 240), (427, 240), (480, 360), (640, 360), (640, 480), (853, 480) })
        {
            var menu = PartyMenu.From(Set, party);
            var run = Run(new PartyModel(menu, new PartySurround()), width, height);
            var expected = new Drawing(Set);
            expected.Header(menu);
            expected.Silhouette(menu);
            expected.List(menu);
            var (x, y) = ((width - 320) / 2, (height - 240) / 2);
            Same([.. expected.Marks.Select(m => m with { X = m.X + x, Y = m.Y + y })], Marks(run), $"{width} × {height}");
        }
    }

    /// <summary>The bar is as long as 1.0's, whole pixels of 80, whatever is left.</summary>
    [Fact]
    public void TheBarIsCutToTheShareLeft()
    {
        var party = StorySaves.Game(Set, 'A').Party;
        var menu = PartyMenu.From(Set, party);
        var run = Run(new PartyModel(menu, new PartySurround()));
        while (true)
        {
            var (hp, most) = (menu.Shown!.Hp, menu.Shown.MaxHp);
            var piece = run.Pieces.Index().FirstOrDefault(p => p.Item.Image == MenuImages.HealthBar);
            Assert.Equal((int)((float)hp / most * 80), piece.Item is null || run.DrawnOf(piece.Index).Clip is not { } clip ? 0 : (int)MathF.Round(clip.Right - 220));
            if (hp == 0)
                break;
            menu.Shown.TakeDamage(1);
            menu.Refresh();
            Settle(menu, run);
        }
    }

    // ---- As they change -------------------------------------------------------------------------------------------------------

    private static Dictionary<int, (float X, float Y, float Width)> Portraits(MenuRun run) =>
        run.Pieces.Index().Where(p => p.Item.Element.EndsWith("portrait", StringComparison.Ordinal) && p.Item.Image is not null).ToDictionary(p => p.Item.Row, p => run.DrawnOf(p.Index).Inside is var at ? (at.Left, at.Top, at.Width) : default);

    /// <summary>The portraits go to their next frames in 15 ticks on 1.0's curve, within a pixel of its whole ones, and turned back or sent on meanwhile none jumps.</summary>
    [Fact]
    public void ThePortraitsChangePlaces()
    {
        var menu = PartyMenu.From(Set, StorySaves.Game(Set, 'A').Party);
        var run = Run(new PartyModel(menu, new PartySurround()));
        (int X, int Y, int Size)[] places = [(22, 26, 40), (67, 39, 24), (96, 39, 24), (125, 39, 24)];
        Settle(menu, run);
        menu.ChangeMember(1);
        for (var tick = 0; tick <= 16; tick++)
        {
            run.Update();
            var share = MenuTween.Ease(tick, 15);
            foreach (var (slot, at) in Portraits(run))
            {
                var (from, to) = (places[slot], places[(slot + 3) % 4]);
                Assert.InRange(at.X - (from.X + (to.X - from.X) * share), -1f, 1f);
                Assert.InRange(at.Y - (from.Y + (to.Y - from.Y) * share), -1f, 1f);
                Assert.InRange(at.Width - (from.Size + (to.Size - from.Size) * share), -1f, 1f);
            }
            menu.Step();
        }

        // Every way that three presses come one after another, at every tick of the way.
        foreach (var (first, second) in new[] { (1, 1), (1, -1), (-1, 2), (2, 1) })
        {
            for (var wait = 0; wait < 16; wait++)
            {
                Settle(menu, run);
                var last = Portraits(run);
                for (var tick = 0; tick < 50; tick++)
                {
                    if (tick == 0 || tick == wait)
                        menu.ChangeMember(tick == 0 ? first : second);
                    if (tick == 2 * wait)
                        menu.ChangeMember(1);
                    menu.Step();
                    run.Update();
                    var now = Portraits(run);
                    // The furthest one goes in a tick alone is 11, of the 103 there are across.
                    Assert.All(now, p => Assert.InRange(MathF.Abs(p.Value.X - last[p.Key].X), 0, 24));
                    last = now;
                }
                Assert.Equal(menu.PortraitOrder.Select((slot, i) => (slot, (float)places[i].X)).Order(), last.Select(p => (p.Key, p.Value.X)).Order());
            }
        }
    }

    /// <summary>The lists slide 140 in 20 ticks, right for the next one, with the title and both of them cut off at the sides; and the trainer's with the member's.</summary>
    /// <summary>The cursor's row is the colour that 1.0's pulse has it, a step at a time and two of them a tick.</summary>
    [Fact]
    public void TheCursorsRowPulsesAsItDoesIn10()
    {
        var look = Set.Get<MenuLookRecord>(RecordId.Named(RecordTypes.MenuLook, "party_row")).Chosen!;
        var pulse = new WidgetPulse();
        for (var tick = 0; tick < 2 * look.Pulse!.Ticks; tick++)
        {
            Assert.Equal(pulse.Now(new Rgba(68, 42, 34, 255), new Rgba(151, 141, 191, 255)), MenuRun.Pulsed(look.Color!.Value, look.Pulse, tick));
            pulse.Step();
            pulse.Step();
        }
    }

    [Fact]
    public void TheListsSlide()
    {
        var menu = PartyMenu.From(Set, StorySaves.Game(Set, 'A').Party);
        var run = Run(new PartyModel(menu, new PartySurround()));
        Settle(menu, run);
        foreach (var way in new[] { 1, -1, -1, 1 })
        {
            run.Update();
            menu.ChangeList(way);
            for (var tick = 0; tick <= 21; tick++)
            {
                run.Update();
                var titles = run.Pieces.Index().Where(p => p.Item.Element.EndsWith("title", StringComparison.Ordinal) && run.DrawnOf(p.Index) is { Clip: { } clip, Box: var box } && box.Left < clip.Right && box.Right > clip.Left)
                    .Select(p => run.DrawnOf(p.Index).Box.Left + run.DrawnOf(p.Index).Box.Width / 2 - 230).Order().ToList();
                var gone = 140 * MenuTween.Ease(tick, 20) * way;
                Assert.All(titles, t => Assert.True(MathF.Abs(t - gone) <= 1.5f || MathF.Abs(t - (gone - 140 * way)) <= 1.5f, $"{way}, {tick}: {t} for {gone}"));
                Assert.NotEmpty(titles);
                menu.Step();
            }
        }
    }

    /// <summary>A shop's and the loot's rows for the pointer are where the rows are, in both lists, and a portrait and the arrows ask for what they show.</summary>
    [Fact]
    public void ThePointerFindsWhatsThere()
    {
        var game = StorySaves.Game(Set, 'A');
        var surround = new PartySurround { HasMouse = true };
        var menu = PartyMenu.From(Set, game.Party);
        var run = Run(new PartyModel(menu, surround));
        Assert.Equal((MenuModels.Items, 0), At(170, 102));
        Assert.Equal((MenuModels.Items, 7), At(299, 204));
        Assert.Null(run.RowAt(159, 110));
        Assert.Null(run.RowAt(170, 206));
        Assert.Equal((MenuModels.ShowsMember, 2), Asks(110, 50));
        Assert.Equal((MenuModels.ListNext, 0), Asks(168, 91));
        Assert.Equal((MenuModels.ListPrevious, 0), Asks(297, 91));
        Assert.Equal((MenuModels.TabPrevious, 0), Asks(130, 210));
        Assert.Equal((MenuModels.TabNext, 0), Asks(168, 210));
        Assert.Null(run.PressAt(60, 150));
        Assert.Equal(2, run.Pieces.Count(p => p.Element.EndsWith("_arrow", StringComparison.Ordinal)));
        surround.HasMouse = false;
        run.Update();
        Assert.DoesNotContain(run.Pieces, p => p.Element.EndsWith("_arrow", StringComparison.Ordinal));
        // Past the page's sides are the tabs there, between the scroll's top and foot.
        run = Run(new PartyModel(menu, surround), 427, 240);
        Assert.Equal((MenuModels.TabPrevious, 0), Asks(20, 100));
        Assert.Equal((MenuModels.TabNext, 0), Asks(400, 100));
        Assert.Null(run.PressAt(20, 20));

        var pile = new ItemPile(game.Party.Inventory.Catalog);
        foreach (var item in game.Party.Inventory.Catalog.All.Take(3))
            pile.Add(item.Id, 1);
        run = Run(new BarterModel(BarterMenu.ForLoot(Set, game.Party, pile, 0, null), surround));
        Assert.Equal((MenuModels.Pile, 1), At(30, 102));
        Assert.Equal((MenuModels.Items, 1), At(170, 115));

        (string, int)? At(float x, float y) => run.RowAt(x, y) is { } row ? (row.List, row.Row) : null;
        (string, int)? Asks(float x, float y) => run.PressAt(x, y) is { } press ? (press.Command, press.Number) : null;
    }
}
