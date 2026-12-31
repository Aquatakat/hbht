using System.Globalization;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Changing a menu by sight (docs/systems/editor.md#editing-a-menu-by-sight): what's under the preview for what's picked on it, dragging in the list of elements, and copying them, putting them elsewhere and calling them something else.
/// </summary>
public partial class MenuPage
{
    private const string Dragged = "menuElement";

    // What was copied last, in any menu, which the system's clipboard has nothing of.
    private static MenuCopy? _copied;

    private readonly VBoxContainer _sight = new();
    private readonly HFlowContainer _tools = new();
    private readonly CheckButton _snaps = Switch("Snap", "Bring what you drag to the edges and middles of what's beside it and what it's in. Hold Alt to drag without that.");
    private readonly CheckButton _room = Switch("Space", "Drag the space in it, green, the space round it, orange, and the space between what's in it, purple, and not its sides");
    private readonly CheckButton _offPlace = Switch("Off its place", "Move it from the place its stack gives it, and not to another turn there");
    private readonly CheckButton _onlyStop = Switch("Only here", "Its place goes by a value. Move it only for the value it has now, and not for the others too.");
    private readonly HBoxContainer _points = new(), _aligns = new();
    private readonly NinePoints _at = new() { Does = p => $"Place it from the {p} of what it's in. It stays where it is." };
    private readonly NinePoints _pivot = new() { Does = p => $"Place it by its own {p}. It stays where it is." };
    private readonly NinePoints _align = new() { Does = p => $"Line up what's in it at the {p}." };
    private readonly Button _far = new() { Icon = Icons.Far, TooltipText = "Look from further off (−)", FocusMode = FocusModeEnum.None };
    private readonly Button _nearness = new() { TooltipText = "See all of it (Ctrl+0)", FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(58, 0) };
    private readonly Button _near = new() { Icon = Icons.Near, TooltipText = "Look closer (+). The wheel does that where the pointer is, with Ctrl over a list that it turns, and the right button drags the menu about.", FocusMode = FocusModeEnum.None };
    private readonly Label _under = new() { TooltipText = "The unit under the pointer, across and down", CustomMinimumSize = new Vector2(76, 0), Modulate = new Color(1, 1, 1, 0.68f) };
    // Two lines, and a row of buttons, are always there, so that the menu isn't another size for something being picked.
    private readonly Label _why = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(100, 42), MaxLinesVisible = 3, Modulate = new Color(1, 0.86f, 0.6f) };
    private readonly HFlowContainer _offers = new() { CustomMinimumSize = new Vector2(0, 30) };
    private readonly Godot.MenuButton _what = new() { Text = "More", Flat = false, TooltipText = "Rename, duplicate, copy and paste elements", FocusMode = FocusModeEnum.None };
    private readonly Button _own = new() { Text = "Make a copy to change", TooltipText = "Make a menu of your mod's own that's the same as this one, and have the game use it. Without that, what you change here is a patch, which goes well with other mods' patches." };
    private MenuHandles _hand = null!;
    private (string Name, string? Parent, int Before, MenuPut Put)? _over;
    private string? _note;

    private enum More { Rename, Duplicate, Copy, Paste }

    private static CheckButton Switch(string text, string tooltip) => new() { Text = text, TooltipText = tooltip, FocusMode = FocusModeEnum.None };

    /// <summary>What's said under the preview.</summary>
    internal string Why => _why.Text;

    internal MenuHandles Hand => _hand;

    private void ListenToSight()
    {
        _hand = Preview.Hand = new MenuHandles(Preview);
        _snaps.ButtonPressed = true;
        _tools.AddThemeConstantOverride("h_separation", 6);
        _offers.AddThemeConstantOverride("h_separation", 6);
        _points.AddChild(new Label { Text = "Place from", Modulate = EditorTheme.Name });
        _points.AddChild(_at);
        _points.AddChild(new Label { Text = "by its", Modulate = EditorTheme.Name });
        _points.AddChild(_pivot);
        _aligns.AddChild(new Label { Text = "Line up at", Modulate = EditorTheme.Name });
        _aligns.AddChild(_align);
        var looks = new HBoxContainer();
        looks.AddThemeConstantOverride("separation", 2);
        foreach (var control in new Control[] { _far, _nearness, _near, _under })
            looks.AddChild(control);
        foreach (var control in new Control[] { looks, _snaps, _room, _points, _aligns, _offPlace, _onlyStop })
            _tools.AddChild(control);
        foreach (var control in new Control[] { _tools, _why, _offers })
            _sight.AddChild(control);
        _bar.AddChild(_own);
        _snaps.Toggled += isOn => _hand.Snaps = isOn;
        _room.Toggled += isOn =>
        {
            _hand.IsOfRoom = isOn;
            Preview.Redraw();
        };
        _offPlace.Toggled += isOn => _hand.IsOffPlace = isOn;
        _onlyStop.Toggled += isOn => _hand.OnlyStop = isOn;
        _at.Picked += p => Gesture((sight, name) => sight.Point(name, _row, p, null));
        _pivot.Picked += p => Gesture((sight, name) => sight.Point(name, _row, null, p));
        _align.Picked += p => Gesture((sight, name) => sight.Align(name, p));
        _far.Pressed += () => Preview.LookNearer(0.8f, Preview.Size / 2);
        _near.Pressed += () => Preview.LookNearer(1.25f, Preview.Size / 2);
        _nearness.Pressed += Preview.LookAtAll;
        Preview.Looked += SayWhere;
        Preview.Moved += () => _hand.Forget();
        _hand.Done += Make;
        _hand.Told += Note;
        _own.Pressed += () => Do(() => Tab.Open(MenuEdits.MakeOwn(State.Session, _record!.Value)));
        var more = _what.GetPopup();
        more.AddItem("Rename…  F2", (int)More.Rename);
        more.AddItem("Duplicate  Ctrl+D", (int)More.Duplicate);
        more.AddItem("Copy  Ctrl+C", (int)More.Copy);
        more.AddItem("Paste  Ctrl+V", (int)More.Paste);
        _what.AboutToPopup += () =>
        {
            var (picked, can) = (Own is not null, _fields.CanChange);
            foreach (var (which, isOff) in new[] { (More.Rename, !picked || !can), (More.Duplicate, !picked || !can), (More.Copy, !picked), (More.Paste, _copied is null || !can) })
                more.SetItemDisabled(more.GetItemIndex((int)which), isOff);
        };
        more.IdPressed += id => Pressed((More)id);
        Preview.KeyPressed = PressKey;
        _elements.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true } key && PressKey(key))
                _elements.AcceptEvent();
        };
        _elements.SetDragForwarding(Callable.From((Vector2 at) => Lift(at)), Callable.From((Vector2 at, Variant data) => CanDrop(at, data)), Callable.From((Vector2 at, Variant data) => Drop(at, data)));
    }

    public override void _Notification(int what)
    {
        if (what != NotificationDragEnd || _over is null)
            return;
        _over = null;
        Note(null);
    }

    // ---- What's under the preview ------------------------------------------------------------------------------------------------

    /// <summary>The menu that's shown is another, or has changed.</summary>
    private void ShowSight()
    {
        _hand.Stop();
        _sight.Visible = !_isAlone && _menu is not null;
        var mod = State.Session.Mod;
        _own.Visible = IsMenu && _menu is not null && mod is not null && _record!.Value.Namespace != mod.Id;
        _hand.Beneath = IsMenu && mod?.GetJsonBeneath(_record!.Value) is { } json ? MenuRecord.WhatReads(json) : null;
        _hand.WhyNot = IsMenu ? new RecordForm(State.Session, _record!.Value).WhyNot : null;
        SayWhere();
    }

    /// <summary>What's picked is another, or it can be moved by other means than it could.</summary>
    private void ShowHold()
    {
        var hold = IsMenu ? _hand.Hold : null;
        var (picked, sight) = (Preview.Picked, hold is null ? null : _hand.Sight);
        var e = hold is null ? null : _menu!.Elements.GetValueOrDefault(picked!);
        var can = _fields.CanChange;
        (_offPlace.Visible, _onlyStop.Visible, _points.Visible, _aligns.Visible) = (hold?.Stack is not null, hold?.IsAtStop == true, IsMenu, e?.Stack is not null);
        foreach (var control in new Control[] { _snaps, _room })
            control.Visible = IsMenu;
        // They're there whatever's picked, so that the menu isn't another size for it.
        var isPlaced = e is not null && hold!.Stack is null;
        (_at.Point, _pivot.Point, _align.Point) = (isPlaced ? e!.At ?? default : null, isPlaced ? e!.Pivot ?? e.At ?? default : null, e?.Align ?? default);
        _at.IsOff = _pivot.IsOff = !can || e is null || sight!.WhyNoPoints(picked!) is not null;
        _align.IsOff = !can;
        foreach (var child in _offers.GetChildren())
        {
            _offers.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var offer in can ? hold?.Offers ?? [] : [])
        {
            var button = new Button { Text = offer.Label, TooltipText = offer.Tooltip, FocusMode = FocusModeEnum.None };
            button.Pressed += () => Make(offer.Touch);
            _offers.AddChild(button);
        }
        // What a part has in it is changed in the part's own menu, for all that hold it, and what's on a screen of the game's in that menu.
        var part = Held?.Part ?? MenuParts.In(State.Plugins, _menu?.Elements.GetValueOrDefault(picked ?? "")) ?? Preview.MenuOn(picked ?? "");
        _hand.Inside = Held is { } held ? InWords(held) : null;
        if (part is not null)
        {
            var open = new Button { Text = "Open its menu", TooltipText = $"Go to \"{NameOf(part)}\".{(part.Kind == MenuKind.Part ? " What you change there changes in every menu that holds it." : "")}", FocusMode = FocusModeEnum.None };
            var to = Held?.Element;
            open.Pressed += () =>
            {
                if (to is null)
                    Tab.Open(part.Id);
                else
                    Tab.OpenAt(part.Id, Elements.Entry(to).Text);
            };
            _offers.AddChild(open);
        }
        Note(null);
    }

    private static string NameOf(MenuRecord part) => part.Label is { Length: > 0 } label ? label : part.Id.ToString();

    private string InWords((MenuRecord Part, string Element, string Holder) held) => Preview.MenuOn(held.Holder) is { } on
        ? held.Part == on ? $"{held.Element} is in \"{NameOf(on)}\", the menu on {held.Holder}'s screen. Change it there." : $"{held.Element} is in \"{NameOf(held.Part)}\", a part in the menu on {held.Holder}'s screen. Change it there."
        : $"{held.Element} is in \"{NameOf(held.Part)}\", a part that {held.Holder} holds. Change it in the part's own menu, for all that hold it.";

    /// <summary>Another element is picked, which is moved as things of its kind are.</summary>
    private void Unhand(string? element)
    {
        if (element == Preview.Picked)
            return;
        _hand.Stop();
        (_offPlace.ButtonPressed, _onlyStop.ButtonPressed) = (false, false);
    }

    private void Note(string? text)
    {
        _note = text;
        // What there is to know of what's picked, where there's nothing newer to say.
        _why.Text = text ?? (Preview.Picked is not null && IsMenu ? _hand.WhyNot is { } why && _menu is not null ? why : _hand.IsBusy ? "" : _hand.Inside ?? _hand.Hold?.Says ?? "" : "");
    }

    private void SayWhere()
    {
        _nearness.Text = $"{(int)Math.Round(Preview.Nearness * 100)}%";
        _under.Text = Preview.Pointed is { } at ? string.Create(CultureInfo.InvariantCulture, $"{at.X}, {at.Y}") : "";
    }

    // ---- Changing it -------------------------------------------------------------------------------------------------------------

    /// <summary>Makes what a gesture came to, as one step.</summary>
    private void Make(MenuTouch touch)
    {
        // As the preview has it, which is what the record says.
        if (_menu is { } was && touch.IsChange(was))
            Do(() => new RecordForm(State.Session, _record!.Value).Change(touch.What, json => touch.Write(json, was)));
    }

    private void Gesture(Func<MenuSight, string, MenuTouch> gesture)
    {
        if (_hand.Sight is { } sight && Own is { } picked)
            Make(gesture(sight, picked));
    }

    /// <summary>Does something to whole elements, and picks what it says.</summary>
    private void Change(string what, Func<System.Text.Json.Nodes.JsonObject, string?> change) => Do(() =>
    {
        string? made = null;
        new RecordForm(State.Session, _record!.Value).Change(what, json => made = change(json));
        Callable.From(() => Pick(made)).CallDeferred();
    });

    private int Tall => Preview.Screen.CanvasSize.Y;

    private void TakeOut()
    {
        if (Own is { } picked && _fields.CanChange)
        {
            Change($"Take out {picked}", json =>
            {
                MenuPieces.TakeOut(json, picked);
                return _menu!.Elements.GetValueOrDefault(picked)?.Parent;
            });
        }
    }

    private void Pressed(More more)
    {
        if (_menu is null || !IsMenu || more != More.Copy && !_fields.CanChange)
            return;
        var picked = more == More.Paste ? Own ?? Held?.Holder : Own;
        switch (more)
        {
            case More.Rename when picked is not null:
                var form = new RecordForm(State.Session, _record!.Value);
                if (MenuEdits.WhyCantRename(form, picked) is { } why)
                {
                    Tab.Say(why);
                    return;
                }
                _fields.CommitTyping();
                ModDialogs.Rename(GetWindow(), $"Rename {picked}", "Whatever goes by its name goes by the new one.", picked, to =>
                {
                    if (to.Trim() == picked)
                        return;
                    if (MenuEdits.Rename(form, picked, to.Trim()) is { Count: > 0 } left)
                        Tab.Say($"{picked} is {to.Trim()} now, but the menu's Lua and ops aren't changed. They still say {picked} here: {string.Join("; ", left)}.");
                    Callable.From(() => Pick(to.Trim())).CallDeferred();
                });
                break;
            case More.Duplicate when picked is not null:
                Change($"Duplicate {picked}", json => MenuPieces.Duplicate(json, picked, Math.Max(1, Tall / 30), State.Plugins));
                break;
            case More.Copy when picked is not null && State.Plugins.GetJson(_record!.Value) is { } json:
                _copied = MenuPieces.Copy(json, picked, Tall);
                Tab.Say($"Copied {picked}{(_copied.Elements.Count > 1 ? $" and the {_copied.Elements.Count - 1} in it" : "")}.");
                break;
            case More.Paste when _copied is { } copy:
                // In what's picked where that holds things, and else beside it.
                var into = picked is null ? _menu.Styles?.GetValueOrDefault(_options.Style.Id)?.Root
                    : _menu.Elements[picked] is { Stack: not null } or { Parent: null } or { Menu: not null } || _menu.Elements.Values.Any(e => e.Parent == picked) ? picked : _menu.Elements[picked].Parent;
                Change($"Paste {copy.Name}", json => MenuPieces.Paste(json, copy, into, Tall, picked == copy.Name || _menu.Elements.ContainsKey(copy.Name) ? Math.Max(1, Tall / 30) : 0, State.Plugins));
                break;
        }
    }

    /// <summary>Whether a key, on the preview or in the list of elements, was one of these.</summary>
    private bool PressKey(InputEventKey key)
    {
        if (!IsMenu || _menu is null || key.AltPressed || key.ShiftPressed)
            return false;
        switch (key.Keycode)
        {
            case Key.F2 when !key.CtrlPressed && Preview.Picked is not null:
                Callable.From(() => Pressed(More.Rename)).CallDeferred();
                return true;
            case Key.Delete when !key.CtrlPressed:
                TakeOut();
                return true;
            case Key.D when key.CtrlPressed && !key.Echo:
                Pressed(More.Duplicate);
                return true;
            case Key.C when key.CtrlPressed && !key.Echo:
                Pressed(More.Copy);
                return true;
            case Key.V when key.CtrlPressed && !key.Echo:
                Pressed(More.Paste);
                return true;
            case Key.Key0 or Key.Kp0 when key.CtrlPressed:
                Preview.LookAtAll();
                return true;
            case Key.Plus or Key.Equal or Key.KpAdd:
                Preview.LookNearer(1.25f, Preview.Size / 2);
                return true;
            case Key.Minus or Key.KpSubtract:
                Preview.LookNearer(0.8f, Preview.Size / 2);
                return true;
            case Key.C when !key.CtrlPressed && Preview.HasKeys && Preview.Picked is { } picked:
                Preview.LookAt(picked);
                return true;
            case Key.S when !key.CtrlPressed && Preview.HasKeys && !key.Echo:
                _snaps.ButtonPressed = !_snaps.ButtonPressed;
                return true;
            case Key.Escape when Preview.HasKeys && Preview.Picked is not null:
                Pick(Held is { } held ? held.Holder : _menu.Elements.GetValueOrDefault(Preview.Picked)?.Parent);
                return true;
            default:
                return false;
        }
    }

    // ---- Dragging in the list ------------------------------------------------------------------------------------------------------

    private Variant Lift(Vector2 at)
    {
        if (!_fields.CanChange || _elements.GetItemAtPosition(at)?.GetMetadata(0).AsString() is not { Length: > 0 } name)
            return default;
        _elements.SetDragPreview(new Label { Text = name });
        return Carried(name);
    }

    internal Variant Carried(string name) => new Godot.Collections.Dictionary { [Dragged] = name, ["of"] = _record!.Value.ToString() };

    internal bool CanDrop(Vector2 at, Variant data)
    {
        if (data.VariantType != Variant.Type.Dictionary || data.AsGodotDictionary() is not { } held || !held.TryGetValue(Dragged, out var name) || held["of"].AsString() != _record?.ToString())
            return false;
        _elements.DropModeFlags = (int)(Tree.DropModeFlagsEnum.OnItem | Tree.DropModeFlagsEnum.Inbetween);
        if (_elements.GetItemAtPosition(at) is not { } item || _hand.Sight is not { } sight)
            return false;
        return WouldPut(sight, name.AsString(), item.GetMetadata(0).AsString(), _elements.GetDropSectionAtPosition(at)).Touch is not null;
    }

    /// <summary>What letting go of an element there would do, which is said.</summary>
    /// <param name="on">The element it's over, or nothing for the menu itself.</param>
    /// <param name="section">Before it, on it or after it: −1, 0 or 1.</param>
    private MenuPut WouldPut(MenuSight sight, string name, string on, int section)
    {
        var parent = on.Length == 0 ? null : section == 0 ? on : sight.Menu.Elements.GetValueOrDefault(on)?.Parent;
        var there = sight.In(parent).Where(n => n != name).ToList();
        var before = section == 0 || on.Length == 0 ? there.Count : Math.Max(0, on == name ? sight.In(parent).ToList().IndexOf(name) : there.IndexOf(on) + (section > 0 ? 1 : 0));
        if (_over is not { } last || last.Name != name || last.Parent != parent || last.Before != before)
        {
            _over = (name, parent, before, sight.Put(name, -1, parent, before));
            Note(_over.Value.Put.Says);
        }
        return _over.Value.Put;
    }

    internal void Drop(Vector2 at, Variant data)
    {
        if (CanDrop(at, data))
            LetGo();
    }

    /// <summary>Where in the list an element is, or nothing for the menu itself: above its middle, on it or below it, by −1, 0 or 1.</summary>
    internal Vector2 OnList(string element, int section)
    {
        var item = element.Length == 0 ? _elements.GetRoot() : _items[element];
        _elements.ScrollToItem(item);
        var rect = _elements.GetItemAreaRect(item, 0);
        return rect.Position + new Vector2(30, rect.Size.Y * (0.5f + section * 0.42f)) - new Vector2(0, _elements.GetScroll().Y);
    }

    /// <summary>Puts what's over the list where it was last over.</summary>
    private void LetGo()
    {
        if (_over is not { Put.Touch: { } touch, Name: var name })
            return;
        _over = null;
        Make(touch);
        Callable.From(() => Pick(name)).CallDeferred();
    }
}
