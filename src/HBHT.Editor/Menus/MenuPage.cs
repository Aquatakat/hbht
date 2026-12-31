using System.Text.Json.Nodes;
using System.Globalization;
using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A menu, a menu's look or a menu style, as the game draws it, beside its fields (docs/systems/editor.md#a-menus-page). What it shows is made up, and picked by situation (<see cref="MenuSituations"/>). A
/// menu's elements are listed by what they're in, and the one that's picked there, or by a click on the menu, has its fields shown. A look is shown on a menu that uses it, or by itself where none does, and a style on a menu that it does something to.
/// </summary>
public partial class MenuPage : RecordPage
{
    // As wide as it has to be for the menu and its fields to be side by side.
    private const float Narrow = 720;

    private static readonly Color Gone = new(1, 1, 1, 0.42f), Wrong = new(1, 0.6f, 0.5f);

    private readonly HFlowContainer _bar = new();
    private readonly OptionButton _on = new() { TooltipText = "The menu that it's shown on" };
    private readonly OptionButton _situation = new() { TooltipText = "What the menu is shown with. It's all made up: a script's page shows a real conversation." };
    private readonly Button _replay = new() { Text = "Fade out and in", TooltipText = "Have it go and come back, as it does in the game" };
    private readonly CheckButton _hold = new() { Text = "Hold still", TooltipText = "Keep what moves by itself where it is", FocusMode = FocusModeEnum.None };
    private readonly SpinBox _tick = new() { TooltipText = "How many ticks in it is, of which there are 60 in a second. Changing it holds it there.", Prefix = "Tick", MaxValue = 9999, Rounded = true, Visible = false };
    private readonly CheckButton _pad = new() { Text = "Controller", TooltipText = "Show a controller's buttons in the text, and not the keyboard's", FocusMode = FocusModeEnum.None, Visible = false };
    private readonly Button _use = new() { Text = "Have the game use it", TooltipText = "The game shows another menu here. This names yours in the game record, aidyn:game/0, in its place." };
    private readonly UiScreenOptions _options;
    private readonly AspectRatioContainer _box = new() { SizeFlagsVertical = SizeFlags.ExpandFill, AlignmentVertical = AspectRatioContainer.AlignmentMode.Begin };
    private readonly Label _says = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(100, 0) };
    private readonly SplitContainer _split = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly SplitContainer _side = new() { Vertical = true, CustomMinimumSize = new Vector2(300, 160), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly Tree _elements = new() { Columns = 2, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, 90), SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly VBoxContainer _list = new() { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.7f };
    private readonly Button _add = new() { Text = "+ Element", TooltipText = "Add an element to the menu, and go to its fields. Its parent says what it's in.", FocusMode = FocusModeEnum.None };
    private readonly Button _take = new() { Text = "Take out", TooltipText = "Take the element that's picked out of the menu", FocusMode = FocusModeEnum.None };
    // The elements are listed over it, and with each folded up, where one's added is in sight.
    private readonly FormView _fields = new() { SizeFlagsVertical = SizeFlags.ExpandFill, StartsFolded = field => field.Path.Parent?.Text == "elements" };
    private static readonly FieldPath Elements = FieldPath.Root.Field("elements");
    private readonly Dictionary<string, TreeItem> _items = new(StringComparer.Ordinal);

    private RecordId? _record;
    // The menu that's shown, which for a look is one that uses it, or null for the plain one.
    private MenuRecord? _menu;
    private RecordId? _picksOn;
    private IReadOnlyList<RecordId> _uses = [];
    private MenuSituation? _with;
    private MenuSample? _sample;
    // Which row of a list the element was clicked in.
    private int _row = -1;
    private string? _problem;
    private bool _filling, _isAlone;

    public MenuPage()
    {
        _options = new UiScreenOptions(Preview.Screen, "a menu is placed by the screen's own edges and middle.", fills: true);
        _bar.AddThemeConstantOverride("h_separation", 6);
        foreach (var control in new Control[] { _on, _situation, _replay, _hold, _tick, _pad, _use })
            _bar.AddChild(control);
        _box.AddChild(Preview);
        var shown = new VBoxContainer { CustomMinimumSize = new Vector2(280, 230), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.4f };
        foreach (var control in new Control[] { _bar, _options, _values, _says, _box, _sight })
            shown.AddChild(control);
        _elements.SetColumnExpandRatio(0, 2);
        _elements.SetColumnExpandRatio(1, 3);
        _elements.SetColumnClipContent(0, true);
        _elements.SetColumnClipContent(1, true);
        var edits = new HBoxContainer();
        edits.AddChild(_add);
        edits.AddChild(_take);
        edits.AddChild(_what);
        _list.AddChild(edits);
        _list.AddChild(_elements);
        _side.AddChild(_list);
        _side.AddChild(_fields);
        _split.AddChild(shown);
        _split.AddChild(_side);
        AddChild(_split);
        Listen();
        ListenToSight();
        ListenToPlaying();
    }

    /// <summary>The menu itself.</summary>
    public MenuPreview Preview { get; } = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };

    public UiScreenOptions ScreenOptions => _options;

    /// <summary>The form beside it.</summary>
    internal FormView Fields => _fields;

    /// <summary>What it says of what's picked, or of why there's nothing to see.</summary>
    internal string Says => _says.Text;

    /// <summary>Never, as it's quick, and shows what other records say: looks, fonts, pictures and what's wrong.</summary>
    public override bool Stays => false;

    /// <summary>What's wrong with a record may be found only as the rest is checked, behind the edit.</summary>
    public override bool IsOfTheAtlas => true;

    private bool IsMenu => _record?.Type == RecordTypes.Menu;

    private void Listen()
    {
        Resized += Arrange;
        _options.Reshaped += Arrange;
        _options.Restyled += _ => ShowMenu();
        _replay.Pressed += () => _sample?.Replay();
        _hold.Toggled += isHeld => _sample?.IsHeld = isHeld;
        _tick.ValueChanged += at => GoTo((int)at);
        _pad.Toggled += isPad => Preview.Prompts.Device = isPad ? ControlDevice.Controller : ControlDevice.Keyboard;
        _situation.ItemSelected += i => Situate(MenuSituations.Of(_menu!.Kind)[(int)i]);
        _on.ItemSelected += i =>
        {
            _picksOn = _uses[(int)i];
            // Another menu may draw it only in another situation.
            _with = null;
            ShowMenu();
        };
        _elements.ItemSelected += () =>
        {
            if (!_filling && _elements.GetSelected() is { } item)
                Pick(item.GetMetadata(0).AsString() is { Length: > 0 } name ? name : null);
        };
        Preview.Clicked += place => _heard = null;
        Preview.Clicked += place => Pick(place?.Element, place?.Row ?? -1);
        Preview.Moved += Say;
        _fields.Opened += id => Tab.Open(id);
        _fields.OpenedAt += (file, function) => Tab.OpenAt(file, function);
        _fields.ModWanted += isNew => Tab.Press(isNew ? ModBar.Command.New : ModBar.Command.Open);
        _fields.UndoPressed += undo => Tab.PressUndo(undo);
        _fields.Said += text => Tab.Say(text);
        // An element's fields are shown by themselves. Once the list it was named in is gone, which gives the keys back to what it came from.
        _fields.GoesTo = added =>
        {
            if (added.Parent?.Text != "elements")
                return false;
            Callable.From(() => Pick(added.Name)).CallDeferred();
            return true;
        };
        _add.Pressed += () => _fields.Add(_fields.Form.At(Elements)!, _add);
        _take.Pressed += TakeOut;
        _use.Pressed += () => Do(() => new RecordForm(State.Session, Game).Link(Use, _record!.Value));
    }

    // ---- Showing it ------------------------------------------------------------------------------------------------------

    public override Task ShowAsync(Showing showing)
    {
        if (_record != showing.Record && !showing.IsRenamed)
        {
            (_with, _sample, _menu, _picksOn, _row) = (null, null, null, null, -1);
            Preview.Picked = null;
            _heard = null;
            _values.Forget();
        }
        _record = showing.Record;
        _fields.Typed = Tab.TypedFields;
        ShowMenu();
        return Task.CompletedTask;
    }

    private void ShowMenu()
    {
        (_list.Visible, _on.Visible, Preview.CanPick) = (IsMenu, !IsMenu, IsMenu);
        _problem = null;
        if (!IsMenu)
            FindUse();
        else if (WhatReads(_record!.Value) is { } read)
            _menu = read;
        else
            _problem = "It can't be shown until the game can tell what kind of menu it is.";
        var plugins = State.Plugins;
        if (!UiPainter.HasFonts(plugins))
            (_menu, _problem) = (null, "These plugins have no fonts to show it with.");
        if (_menu is not null)
        {
            if (plugins.TryGet<MenuStyleRecord>(_record!.Value) is { } style)
                _options.Offer([style]);
            else
                _options.Offer(MenuStyles.ToSee(plugins, _menu), IsMenu || _with is not null ? null : MenuStyles.SeenIn(plugins, _menu, _record.Value));
            if (_with is null || MenuSituations.Find(_menu.Kind, _with.Key) != _with)
                (_with, _sample) = (_record.Value.Type == RecordTypes.MenuLook ? MenuSituations.With(plugins, _menu, _record.Value, _options.Style) : MenuSituations.Of(_menu.Kind)[0], null);
            if (_sample?.IsStillOf(_menu) == false)
                _sample = null;
            _sample ??= _with.MakeOf(plugins, _menu);
            (_hold.Visible, _tick.Visible) = (_sample.Moves, _sample.Play is not null);
            _pad.Visible = _menu.Elements.Values.Any(e => e.Text?.Contains('{' + MenuButtonNames.Prefix, StringComparison.Ordinal) == true);
            if (_isAlone && _sample.Play is null)
                _sample.HoldAtStart();
            else
                _sample.IsHeld = _hold.ButtonPressed;
            _situation.Clear();
            foreach (var situation in MenuSituations.Of(_menu.Kind))
                _situation.AddItem(situation.Label);
            _situation.Select(MenuSituations.Of(_menu.Kind).ToList().IndexOf(_with));
        }
        _use.Visible = IsMenu && _menu is not null && State.Session.Mod is not null && State.Plugins.TrySingleton<GameRecord>()?.Menus?.GetValueOrDefault(_menu.Kind) != _record;
        (_situation.Disabled, _replay.Disabled) = (_menu is null, _menu is null);
        if (Preview.Picked is not null && Own is null && Held is null)
            Preview.Picked = null;
        ShowPlaying();
        Preview.Show(plugins, _menu, _sample, _options.Style);
        ShowSight();
        Fill();
        ShowFields();
    }

    private static readonly RecordId Game = RecordTypes.SingletonOf<GameRecord>().SingletonId;

    /// <summary>Where the game record names the menu for this one's kind.</summary>
    private FieldPath Use => FieldPath.Root.Field("menus").Entry(_menu!.Kind.ToString());

    /// <summary>What can be read of a menu: the same as last time where nothing of it has changed, so that one that's shown goes on.</summary>
    private MenuRecord? WhatReads(RecordId id)
    {
        if (State.Plugins.GetJson(id) is not { } json)
            return null;
        if (!_read.TryGetValue(id, out var last) || !JsonNode.DeepEquals(last.Json, json))
            _read[id] = last = (json.DeepClone(), MenuRecord.WhatReads(json));
        return last.Menu;
    }

    private readonly Dictionary<RecordId, (JsonNode Json, MenuRecord? Menu)> _read = [];

    /// <summary>
    /// Finds a menu for a look or a style to be shown on: the one that was picked, or the first that has it, by itself or by a style that puts it in another's place, one the game shows before one it
    /// doesn't. A style that does nothing to any is shown on what the game shows all the same.
    /// </summary>
    private void FindUse()
    {
        var used = State.Plugins.TrySingleton<GameRecord>()?.Menus?.Values.ToHashSet() ?? [];
        var (plugins, record) = (State.Plugins, _record!.Value);
        var isStyle = record.Type == RecordTypes.MenuStyle;
        if (isStyle && plugins.TryGet<MenuStyleRecord>(record) is null)
        {
            (_uses, _menu, _problem) = ([], null, "It can't be shown until the game can read it.");
            _on.Clear();
            return;
        }
        List<(RecordId Id, MenuRecord Menu)> menus = [.. plugins.IdsOf(RecordTypes.Menu).Select(id => (id, WhatReads(id)!)).Where(m => m.Item2 is not null).OrderByDescending(m => used.Contains(m.id))];
        _uses = [.. menus.Where(m => isStyle ? MenuStyles.ToSee(plugins, m.Menu).Any(s => s.Id == record) : MenuStyles.SeenIn(plugins, m.Menu, record) is not null).Select(m => m.Id)];
        if (isStyle && _uses.Count == 0)
            _uses = [.. menus.Select(m => m.Id).Where(used.Contains)];
        _on.Clear();
        foreach (var id in _uses)
            _on.AddItem($"On {RecordNames.Of(State.Catalog, id)}");
        if (_uses.Count == 0)
        {
            _on.AddItem("By itself, as no menu uses it");
            _menu = plugins.TryGet<MenuLookRecord>(record) is { } look ? MenuSituations.PlainOf(look) : null;
            _problem = _menu is null ? "It has nothing to show yet. Give it a color for text, or a box." : null;
            return;
        }
        var at = Math.Max(0, _uses.ToList().FindIndex(id => id == _picksOn));
        _on.Select(at);
        _menu = WhatReads(_uses[at]);
    }

    private void Situate(MenuSituation situation)
    {
        _with = situation;
        // A menu that's always up goes from the one to the other as it would in the game, with what glides on its way.
        if (_sample is { GoesOn: true } && situation.MakeOf(State.Plugins, _menu!) is { GoesOn: true } to)
            _sample.Become(to);
        else
            _sample = null;
        ShowMenu();
    }

    /// <summary>Has its texts show a controller's buttons, and not the keyboard's (<c>--pad</c>).</summary>
    public void ShowPad() => _pad.ButtonPressed = true;

    /// <summary>Shows a situation by its key, and says whether there is one (<c>--situation</c>).</summary>
    public bool Situate(string key)
    {
        if (_menu is null || MenuSituations.Find(_menu.Kind, key) is not { } situation)
            return false;
        Situate(situation);
        return true;
    }

    /// <summary>Puts the cursor of its list on a row, counted from 1 (<c>--row</c>), and has the list be there. Whether it has one.</summary>
    public bool PutCursor(int row)
    {
        if (_sample?.PointAt(row - 1) != true)
            return false;
        Preview.Settle();
        return true;
    }

    /// <summary>
    /// Has it go from the situation shown to another as the game would, and stop so many ticks in (<c>--then</c>, <c>--ticks</c>), for a picture of what changes, glides or scrolls on its way.
    /// Whether there is one by that key.
    /// </summary>
    /// <param name="row">The row its cursor is on then, counted from 1, or null for the first.</param>
    public bool GoTo(string? key, int ticks, int? row)
    {
        var to = key is null ? _with : _menu is null ? null : MenuSituations.Find(_menu.Kind, key);
        if (to is null || _sample is null)
            return false;
        Preview.Settle();
        if (key is not null)
            _sample.Become(to.MakeOf(State.Plugins, _menu!));
        if (row is { } at)
            _sample.PointAt(at - 1);
        Preview.Go(ticks, isStill: true);
        return true;
    }

    private void Arrange()
    {
        _box.Ratio = _isAlone ? Size.X / Math.Max(1, Size.Y) : _options.Shape;
        _split.Vertical = Size.X < Narrow;
    }

    /// <summary>Shows what's picked as it is some ticks after it came up, held still.</summary>
    private void GoTo(int tick)
    {
        if (_menu is null)
            return;
        _sample = null;
        _hold.SetPressedNoSignal(false);
        ShowMenu();
        Preview.Go(tick);
        _sample?.IsHeld = true;
        _hold.SetPressedNoSignal(true);
    }

    public override void _Process(double delta)
    {
        if (_tick.Visible && !_hold.ButtonPressed)
            _tick.SetValueNoSignal(Preview.Ticks);
    }

    /// <summary>Has only the menu in the page, over the whole window and in its shape, for a picture of it.</summary>
    /// <param name="tick">How long after it came up it's to be, held still (<c>--ticks</c>), or null for once it's settled, or as what it does by itself is best seen.</param>
    public void FillWindow(int? tick = null)
    {
        (_isAlone, TopLevel, ZIndex) = (true, true, 100);
        // What the last situation left on its way isn't in the picture.
        if (_sample is { Moves: true } || tick is not null)
        {
            _sample = null;
            _hold.SetPressedNoSignal(false);
            ShowMenu();
            // What comes up by itself, as the minimap's pieces do, has in a second.
            Preview.Go(tick ?? _sample?.Play?.Still ?? 60, isStill: tick is not null || _sample?.Play is not null);
        }
        foreach (var control in new Control[] { _bar, _options, _values, _says, _sight, _side })
            control.Visible = false;
        (Position, Size) = (Vector2.Zero, GetViewportRect().Size);
        Arrange();
    }

    // ---- The elements ----------------------------------------------------------------------------------------------------

    private void Fill()
    {
        if (!IsMenu || _menu is null)
            return;
        _filling = true;
        _elements.Clear();
        _items.Clear();
        var form = new RecordForm(State.Session, _record!.Value);
        var problems = form.Problems.Where(p => p.StartsWith("elements.", StringComparison.Ordinal)).ToLookup(p => p["elements.".Length..].Split('.', '[')[0]);
        var there = Preview.Places.ToLookup(p => p.Element);
        var root = _elements.CreateItem();
        root.SetText(0, "The menu");
        root.SetText(1, $"{_menu.Resolution}, {_menu.Elements.Count} elements");
        root.SetMetadata(0, "");
        root.SetTooltipText(0, "The menu's own fields.");
        var above = new List<TreeItem> { root };
        foreach (var row in MenuOutline.Of(_menu))
        {
            above.RemoveRange(row.Depth + 1, above.Count - row.Depth - 1);
            var item = _elements.CreateItem(above[^1]);
            above.Add(item);
            _items[row.Name] = item;
            var isThere = there.Contains(row.Name);
            var what = MenuOutline.WordsOf(row.Element, State.Plugins);
            var why = row.IsLost ? "in nothing" : !isThere ? "hidden" : there[row.Name].All(p => !p.IsSeen) ? "unseen" : "";
            item.SetText(0, row.Name);
            item.SetMetadata(0, row.Name);
            item.SetText(1, why.Length == 0 ? what : what.Length == 0 ? why : $"{why} · {what}");
            item.SetCustomColor(1, Gone);
            var wrong = problems[row.Name].SelectMany(p => form.ProblemsAt(FieldPath.Find(p, form.Json!, typeof(MenuRecord)))).ToList();
            if (wrong.Count > 0 || row.IsLost)
                item.SetCustomColor(0, Wrong);
            else if (why.Length > 0)
                item.SetCustomColor(0, Gone);
            item.SetTooltipText(0, wrong.Count > 0 ? string.Join("\n", wrong) : why switch
            {
                "in nothing" => "What it's in isn't on the screen: look at its parent.",
                "hidden" => "It isn't there in the situation and the style shown.",
                "unseen" => "It has its place, and nothing of it shows, as its opacity or that of what it's in is 0.",
                _ => row.Name,
            });
            item.SetTooltipText(1, item.GetText(1));
        }
        ((Own ?? Held?.Holder) is { } picked ? _items[picked] : root).Select(0);
        _filling = false;
    }

    /// <summary>The element that's picked, where it's one of the menu's own.</summary>
    private string? Own => Preview.Picked is { } picked && _menu?.Elements.ContainsKey(picked) == true ? picked : null;

    /// <summary>What's picked, where it's in a part that the menu holds, or in the menu on a screen of the game's, which another record has.</summary>
    private (MenuRecord Part, string Element, string Holder)? Held => HeldAs(Preview.Picked);

    private (MenuRecord Part, string Element, string Holder)? HeldAs(string? element) => element is null || _menu is null ? null : MenuParts.Within(State.Plugins, _menu, element) ?? Preview.OnScreen(element);

    /// <summary>Picks an element, or with null the menu itself. One in a part that the menu holds is <c>card.title</c>, whose holder is what's picked in the list.</summary>
    /// <param name="row">Which row of a list it was picked in, or −1.</param>
    public void Pick(string? element, int row = -1)
    {
        // What's typed there is the record's before another's fields are shown.
        _fields.CommitTyping();
        var holder = HeldAs(element)?.Holder;
        if (element is not null && !_items.ContainsKey(holder ?? element))
            (element, holder) = (null, null);
        Unhand(element);
        (Preview.Picked, _row, _hand.Row) = (element, row, row);
        _filling = true;
        var item = element is null ? _elements.GetRoot() : _items[holder ?? element];
        item?.Select(0);
        if (item is not null)
            _elements.ScrollToItem(item);
        _filling = false;
        Say();
        ShowFields();
    }

    private void ShowFields()
    {
        _fields.Show(State.Session, _record!.Value, (Own ?? Held?.Holder) is { } picked ? Elements.Entry(picked) : null);
        (_add.Disabled, _take.Disabled) = (!_fields.CanChange, !_fields.CanChange || Own is null);
        ShowHold();
    }

    /// <summary>Does something to the mod, once what's typed is in it, and says along the bottom what's wrong where it can't be.</summary>
    private void Do(Action act)
    {
        _fields.CommitTyping();
        try
        {
            act();
        }
        catch (ModEditException e)
        {
            Tab.Say(e.Message);
        }
    }

    private void Say()
    {
        if (_problem is not null)
        {
            _says.Text = _problem;
            return;
        }
        if (_heard is not null && Preview.Picked is null || Preview.LuaProblem is not null)
        {
            _says.Text = Preview.LuaProblem ?? _heard;
            return;
        }
        if (Preview.Picked is not { } picked)
        {
            _says.Text = Preview.IsPlayed ? "Click something on the menu to see what it does." : !IsMenu ? UsedBy() : _menu?.Elements.Count == 0 ? "It has nothing in it yet. Add an element to it." : "Click an element to see its fields. Click again for what's behind it.";
            return;
        }
        var places = Preview.Places.Where(p => p.Element == picked).ToList();
        if (places.Count == 0)
        {
            _says.Text = MenuOutline.Of(_menu!).Any(r => r.Name == picked && r.IsLost) ? $"{picked} is in nothing that's on the screen: look at its parent." : $"{picked} isn't there in this situation and style.";
            return;
        }
        var place = places.FirstOrDefault(p => p.Row == _row) ?? places[0];
        var box = place.Box;
        _says.Text = string.Create(CultureInfo.InvariantCulture, $"{picked} is {box.Right - box.Left} × {box.Bottom - box.Top} pixels of the menu's, at {box.Left}, {box.Top}{((places.Count > 1 || RowsOf(picked) > 1) && place.Row >= 0 ? $", in row {place.Row + 1} of {RowsOf(picked) ?? places.Count}" : "")}{(place.IsSeen ? "" : ", and unseen")}.{(_menu?.Elements.GetValueOrDefault(picked)?.Press is { } press ? $" In the game, a click on it asks for {press}." : "")}{(MenuParts.In(State.Plugins, _menu?.Elements.GetValueOrDefault(picked)) is not null ? " Click again for what's in its part." : Preview.MenuOn(picked) is not null ? " Click again for what's on that screen." : "")}");
    }

    /// <summary>How many rows the list has that an element is in, in sight or not, or null for one that's in none.</summary>
    private int? RowsOf(string element)
    {
        for (var (at, left) = (_menu?.Elements.GetValueOrDefault(Held?.Holder ?? element), MenuRecord.MostDeep); at is not null && left > 0; at = _menu!.Elements.GetValueOrDefault(at.Parent ?? ""), left--)
        {
            if (at.Rows is { } rows && MenuModels.For(_menu!).List(rows.Bind) is not null)
                return _sample?.Rows(rows.Bind);
        }
        return null;
    }

    private string UsedBy() => _uses.Count == 0 || _menu is null ? "" : _record!.Value.Type == RecordTypes.MenuStyle ? MenuStyles.WordsOn(State.Plugins, _menu, _options.Style)
        : _menu.Elements.Where(e => e.Value.Look is { } look && MenuStyles.LookFor(look, _options.Style) == _record).Select(e => e.Key).ToList() is { Count: > 0 } names ? $"It's the look of {string.Join(", ", names)}." : "";

    /// <summary>Goes to a field, of the element that has it.</summary>
    public override void PointAt(string path)
    {
        if (IsMenu && State.Plugins.GetJson(_record!.Value) is { } json)
        {
            for (var at = FieldPath.Find(path, json, typeof(MenuRecord)); !at.IsRoot; at = at.Parent!)
            {
                if (at.Parent!.Text != "elements")
                    continue;
                Pick(at.Name);
                // All of it is what's shown now.
                if (path == at.Text)
                    return;
            }
        }
        if (!IsMenu || Preview.Picked is null || !path.StartsWith($"elements.{Preview.Picked}.", StringComparison.Ordinal))
            Pick(null);
        _fields.PointAt(path);
    }
}
