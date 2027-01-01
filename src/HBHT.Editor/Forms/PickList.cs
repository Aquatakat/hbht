using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>Something to pick from a <see cref="PickList"/>.</summary>
/// <param name="Key">What tells it from the others, such as a record's ID.</param>
/// <param name="Name">What it's called.</param>
/// <param name="Detail">More about it, on the same line.</param>
/// <param name="Picture">An image, or a scene or an actor, to show beside the list while it's the one chosen, or null for none.</param>
/// <param name="IsTaken">Whether it's there already, so that it's shown and can't be picked again.</param>
public sealed record PickItem(string Key, string Name, string Detail, RecordId? Picture = null, bool IsTaken = false)
{
    /// <summary>Why it can't be picked here, with what to do about it: it's shown dim, after those that can be. Null for one that can.</summary>
    public string? WhyNot { get; init; }

    /// <summary>What tells its kind at a glance, before its name.</summary>
    public Icon? Icon { get; init; }

    /// <summary>The heading it's under, in a list where those with the same one are together. Null for none.</summary>
    public string? Group { get; init; }

    public bool CanPick => !IsTaken && WhyNot is null;

    /// <summary>In a grid of pictures, what's written under the name: what it is.</summary>
    public AssetUse? Use { get; init; }

    /// <summary>Whether a grid writes its own name under its picture, and not the picture's.</summary>
    public bool IsNamed { get; init; }
}

/// <summary>What a <see cref="PickList"/> offers.</summary>
/// <param name="Hint">What's being picked, for the search box while it's empty.</param>
/// <param name="Find">The items that match what's typed, and how many there are in all.</param>
/// <param name="Picked">What to do with the one picked.</param>
public sealed record PickOffer(string Hint, Func<string, (IReadOnlyList<PickItem> Items, int Found)> Find, Action<string> Picked)
{
    /// <summary>Whether they're scenes, actors, images or textures, which are known by how they look: they're a grid of pictures (<see cref="PictureGrid"/>), each by its <see cref="PickItem.Picture"/>.</summary>
    public bool IsPictures { get; init; }

    /// <summary>The item that's picked already, which the list starts on.</summary>
    public string? Current { get; init; }

    /// <summary>What to do as the list comes to one, before it's picked, by its key; and with null, once the list's gone, whether one was picked or not.</summary>
    public Action<string?>? Shown { get; init; }

    /// <summary>Picks nothing at all, for what may be none.</summary>
    public Action? Cleared { get; init; }

    /// <summary>For a link, how to make a new record: what it's called, and the ID it's to have by the name typed.</summary>
    public MakeOffer? Make { get; init; }

    /// <summary>For picking several, one after another: the list stays up as one's picked, and this is done once it's left. Null for a list that goes as one's picked.</summary>
    public Action? Left { get; init; }
}

/// <summary>Making a record from a <see cref="PickList"/>.</summary>
/// <param name="What">The type of record, as a person calls it.</param>
/// <param name="Start">What the ID starts with, <c>mymod:flag/</c>.</param>
/// <param name="KeyFor">The rest of the ID, for a name.</param>
/// <param name="Made">Makes one by its name and key, as a copy of the item chosen in the list where there's one.</param>
public sealed record MakeOffer(string What, string Start, Func<string, string> KeyFor, Action<string, string, string?> Made)
{
    /// <summary>Whether it can be a copy of the one that's chosen.</summary>
    public bool Copies { get; init; } = true;

    /// <summary>What becomes of what's typed.</summary>
    public MakeTyped Typed { get; init; } = MakeTyped.Name;

    /// <summary>What the button that makes one does, in words.</summary>
    public string Says(bool copy)
    {
        var what = $"Makes {FieldWords.A(What)}{Typed switch
        {
            MakeTyped.Name => " called what's typed above",
            MakeTyped.Text => " that says what's typed above",
            MakeTyped.File => ", with the function in it that's named here, if one is",
            _ => "",
        }}{(copy ? ", as a copy of the one chosen in the list" : "")}, and puts it here{(copy ? "" : " (Ctrl+Enter)")}.";
        return Typed == MakeTyped.Nothing ? $"{what} It has no name, so it's told by its ID alone, and what's typed above isn't kept." : what;
    }

    /// <summary>What there is to say where nothing that's there is what's typed.</summary>
    public string Missing => Typed switch
    {
        MakeTyped.Text => $"Nothing says that. Ctrl+Enter makes {FieldWords.A(What)} that does.",
        MakeTyped.Nothing => $"Nothing is called that. Ctrl+Enter makes {FieldWords.A(What)}, by the ID below.",
        _ => $"Nothing is called that. Ctrl+Enter makes {FieldWords.A(What)}.",
    };

    /// <summary>Where the ID's from, for its tooltip.</summary>
    public string KeySays => Typed switch
    {
        MakeTyped.Name => "The rest of the new record's ID, made from the name typed above until you change it. Rename (F2) changes it later.",
        MakeTyped.File => "The new file's name, as typed above until you change it.",
        _ => "The rest of the new record's ID, made from that of the record it's for until you change it. Rename (F2) changes it later.",
    };
}

/// <summary>What becomes of what's typed in a <see cref="PickList"/> as something's made from it.</summary>
public enum MakeTyped
{
    /// <summary>It's what the new one is called.</summary>
    Name,

    /// <summary>It's what the new one says, as it has no name.</summary>
    Text,

    /// <summary>Nothing, as the new one has nowhere for words, so there needn't be any.</summary>
    Nothing,

    /// <summary>It's a file's name, and one is made up where there's nothing typed.</summary>
    File,
}

/// <summary>
/// A list to pick one thing from, under the field it's for: type to search it, the arrow keys or the mouse to choose, Enter or a click to pick, Escape or a click elsewhere to leave it. It's how
/// links, kinds of op and events are picked, and models and images, as a grid of pictures. For a link it can make the record too.
/// </summary>
public partial class PickList : PopupPanel
{
    // As many as anyone looks through of what's found by typing, which finds the rest. With nothing typed it's all of them, so that the one that's picked already is there to start from.
    public const int MostFound = 300;

    /// <summary>The most it asks for.</summary>
    public static int Most(string typed) => typed.Trim().Length == 0 ? 4000 : MostFound;

    private static readonly Color Dim = new(1, 1, 1, 0.6f);

    private readonly LineEdit _search = new() { ClearButtonEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, KeepEditingOnTextSubmit = true };
    private readonly Tree _rows = new()
    {
        Columns = 2, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HideFolding = true,
        FocusMode = Control.FocusModeEnum.None,
    };
    private readonly PictureGrid? _grid;
    private IReadOnlyList<PickItem> _items = [];
    private readonly TextureRect _picture = new()
    {
        CustomMinimumSize = new Vector2(112, 112), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin, Visible = false,
    };
    private static readonly Color Nothing = new(1, 0.72f, 0.5f), Done = new(0.6f, 0.86f, 0.6f);

    private readonly Label _count = new() { Modulate = Dim, ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
    private readonly HBoxContainer _making = new();
    private readonly Label _start = new() { Modulate = Dim };
    private readonly LineEdit _key = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
    private readonly Button _make = new(), _copy = new();
    private readonly Func<RecordId, Texture2D?> _pictures;
    private readonly PickOffer _offer;
    private readonly HBoxContainer _middle = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
    private ModelView? _model;
    private int _asked;
    // How large the pictures of the last one were made, for the next.
    private static int _pictureSize = PictureSizes.Default;
    private string _keyMade = "";
    private bool _done;
    private string? _shownAt;
    private int _picked;

    /// <param name="pictures">Where <see cref="PickItem.Picture"/> comes from.</param>
    public PickList(PickOffer offer, Func<RecordId, Texture2D?> pictures)
    {
        (_offer, _pictures) = (offer, pictures);
        _search.PlaceholderText = offer.Hint;
        _rows.SetColumnExpandRatio(0, 5);
        _rows.SetColumnExpandRatio(1, 6);
        for (var c = 0; c < 2; c++)
            _rows.SetColumnClipContent(c, true);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 4);
        body.AddChild(_search);
        _middle.AddChild(_rows);
        if (offer.IsPictures)
        {
            _rows.Visible = false;
            _middle.AddChild(_grid = new PictureGrid { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None, Drags = false, PictureSize = _pictureSize });
            // A click picks, as on a row.
            _grid.Picked += (_, _) => Callable.From(PickChosen).CallDeferred();
            _grid.Sized += size => _pictureSize = size;
        }
        _middle.AddChild(_picture);
        body.AddChild(_middle);
        var foot = new HBoxContainer();
        if (_grid is not null)
            foot.AddChild(new PictureSizer(_grid));
        foot.AddChild(_count);
        if (offer.Cleared is { } cleared)
        {
            var none = new Button { Text = "None", TooltipText = "Leave it empty.", FocusMode = Control.FocusModeEnum.None };
            none.Pressed += () => Finish(cleared);
            foot.AddChild(none);
        }
        if (offer.Left is not null)
        {
            var enough = new Button { Text = "Done", TooltipText = "Leave the list (Escape). Enter or a click adds one and stays for the next.", FocusMode = Control.FocusModeEnum.None };
            enough.Pressed += Hide;
            foot.AddChild(enough);
        }
        body.AddChild(foot);
        if (offer.Make is { } make)
        {
            _start.Text = make.Start;
            _make.Text = $"New {make.What}";
            _make.TooltipText = Wrapped(make.Says(false));
            _key.TooltipText = make.KeySays;
            _copy.Text = "Copy it";
            _copy.TooltipText = Wrapped(make.Says(true));
            _make.Pressed += () => Make(false);
            _copy.Pressed += () => Make(true);
            _key.TextSubmitted += _ => Make(false);
            foreach (var button in new[] { _make, _copy })
                button.GuiInput += e => OnMakeInput(e, button);
        }
        foreach (var control in new Control[] { _start, _key, _make, _copy })
            _making.AddChild(control);
        _copy.Visible = offer.Make?.Copies == true;
        _making.Visible = offer.Make is not null;
        body.AddChild(_making);
        AddChild(body);
        _search.TextChanged += _ => Fill();
        _search.TextSubmitted += _ => PickChosen();
        _search.GuiInput += OnSearchInput;
        _rows.ItemSelected += ShowPicture;
        _rows.GuiInput += e =>
        {
            // A click picks, once it's over, as picking takes the list away.
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } click && _rows.GetItemAtPosition(click.Position) is { } row && row.IsSelectable(0))
            {
                row.Select(0);
                Callable.From(PickChosen).CallDeferred();
            }
        };
        PopupHide += () =>
        {
            if (!_done)
            {
                Closed?.Invoke();
                _offer.Left?.Invoke();
            }
            _done = true;
            _offer.Shown?.Invoke(null);
            QueueFree();
        };
    }

    /// <summary>The plugins that scenes and actors are shown from, for a list that has them.</summary>
    public PluginSet? Models { get; init; }

    /// <summary>It was left with nothing picked.</summary>
    public event Action? Closed;

    /// <summary>Opens it under a control, or over it where there's no room below.</summary>
    /// <param name="typed">What's typed already, as someone typing on a link starts a search.</param>
    public void Open(Control under, string typed = "")
    {
        under.AddChild(this);
        _search.Text = typed;
        Fill();
        var size = _grid is not null ? Models is null ? new Vector2I(580, 480) : new Vector2I(884, 560) : new Vector2I(Math.Clamp((int)under.Size.X, 480, 620), _offer.Make is null ? 330 : 370);
        var at = (Vector2I)under.GetScreenPosition() + new Vector2I(0, (int)under.Size.Y + 2);
        var screen = DisplayServer.ScreenGetUsableRect(under.GetWindow().CurrentScreen);
        size = size.Clamp(Vector2I.One, screen.Size);
        if (at.Y + size.Y > screen.End.Y)
            at.Y = Math.Max(screen.Position.Y, at.Y - size.Y - (int)under.Size.Y - 4);
        at.X = Math.Clamp(at.X, screen.Position.X, Math.Max(screen.Position.X, screen.End.X - size.X));
        Popup(new Rect2I(at, size));
        _search.GrabFocus();
        _search.CaretColumn = typed.Length;
        if (typed.Length == 0 && _offer.Current is { } current)
            Choose(_items.FirstOrDefault(i => i.Key == current));
    }

    /// <summary>Goes on with what's being typed, as the letters after the first may come to the field before the list has the keys.</summary>
    public void Type(string more)
    {
        _search.Text += more;
        _search.CaretColumn = _search.Text.Length;
        Fill();
    }

    private void Fill()
    {
        var (items, found) = _offer.Find(_search.Text);
        _items = items;
        _grid?.Show([.. items.Select(i => new PictureCell(i.Picture ?? default, i.IsNamed ? i.Name : i.Picture?.ShortName ?? i.Name, i.Use ?? AssetUse.None, i.IsTaken))], fromTop: true);
        _rows.Clear();
        var root = _rows.CreateItem();
        string? group = null;
        foreach (var item in _grid is null ? items : [])
        {
            if (item.Group is { } heading && heading != group)
            {
                var over = _rows.CreateItem(root);
                over.SetText(0, group = heading);
                over.SetExpandRight(0, true);
                over.SetCustomColor(0, Dim);
                over.SetSelectable(0, false);
                over.SetSelectable(1, false);
            }
            var row = _rows.CreateItem(root);
            row.SetText(0, item.Name);
            row.SetTooltipText(0, $"{item.Name}\n{item.Key}");
            row.SetText(1, item.Detail);
            row.SetTooltipText(1, Wrapped(item.Detail));
            row.SetCustomColor(1, Dim);
            row.SetMetadata(0, item.Key);
            row.SetMetadata(1, item.Picture?.ToString() ?? "");
            if (item.Icon is { } icon)
                row.SetIcon(0, icon.At(16));
            if (item.CanPick)
                continue;
            row.SetText(1, item.WhyNot ?? $"there already · {item.Detail}");
            if (item.WhyNot is { } why)
            {
                for (var c = 0; c < 2; c++)
                    row.SetTooltipText(c, Wrapped($"{item.Name}: {item.Detail}\n\n{why}"));
                row.SetIconModulate(0, new Color(1, 1, 1, 0.4f));
                row.SetCustomColor(1, new Color(1, 1, 1, 0.45f));
            }
            row.SetCustomColor(0, Dim);
            row.SetSelectable(0, false);
            row.SetSelectable(1, false);
        }
        if (First is { } first && (_search.Text.Length > 0 || _offer.Current is null))
            Choose(first);
        _count.Text = items.Count == 0 ? _search.Text.Trim().Length == 0 ? "There are none to pick." : _offer.Make is { } made ? made.Missing : "Nothing is called that."
            : items.All(i => i.WhyNot is not null) ? "What's found can't be used here. Hold the mouse over it to see why."
            : found > items.Count ? $"The first {items.Count:N0} of {found:N0}. Type more to find others." : $"{items.Count:N0}";
        _count.Modulate = items.All(i => i.WhyNot is not null) ? Nothing : Dim;
        if (_offer.Make is { } make)
        {
            if (_key.Text == _keyMade)
                _key.Text = _keyMade = make.KeyFor(_search.Text);
            ShowMaking();
        }
        ShowPicture();
    }

    /// <summary>The first that can be picked.</summary>
    private PickItem? First => _items.FirstOrDefault(i => i.CanPick);

    /// <summary>The one that's chosen, or null.</summary>
    private PickItem? Chosen => _grid is null ? _rows.GetSelected()?.GetMetadata(0).AsString() is { } key ? _items.FirstOrDefault(i => i.Key == key) : null
        : _items.ElementAtOrDefault(_grid.At);

    private void Choose(PickItem? item)
    {
        if (item is null)
            return;
        if (_grid is not null)
        {
            _grid.ChooseAt(_items.ToList().IndexOf(item));
            ShowPicture();
            return;
        }
        if (_rows.GetRoot()?.GetChildren().FirstOrDefault(r => r.GetMetadata(0).AsString() == item.Key) is not { } row)
            return;
        row.Select(0);
        _rows.ScrollToItem(row);
    }

    private PickItem? After(PickItem item, bool down)
    {
        for (var i = _items.ToList().IndexOf(item) + (down ? 1 : -1); i >= 0 && i < _items.Count; i += down ? 1 : -1)
        {
            if (_items[i].CanPick)
                return _items[i];
        }
        return null;
    }

    private void ShowMaking() => _make.Disabled = _copy.Disabled = _offer.Make?.Typed is MakeTyped.Name or MakeTyped.Text && _search.Text.Trim().Length == 0;

    /// <summary>A long text with its lines broken, as a tooltip doesn't by itself.</summary>
    public static string Wrapped(string text, int width = 90)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var line = "";
            foreach (var word in paragraph.Split(' '))
            {
                if (line.Length > 0 && line.Length + word.Length >= width)
                {
                    lines.Add(line);
                    line = "";
                }
                line = line.Length == 0 ? word : $"{line} {word}";
            }
            lines.Add(line);
        }
        return string.Join('\n', lines);
    }

    private void ShowPicture()
    {
        if (!_done && Chosen?.Key is { } at && at != _shownAt)
            _offer.Shown?.Invoke(_shownAt = at);
        var chosen = Chosen?.Picture;
        if (Models is { } plugins)
        {
            _ = BackgroundTask.Report(ShowModelAsync(plugins, chosen, ++_asked));
            return;
        }
        // A grid has it already.
        var picture = chosen is { } image && _grid is null ? _pictures(image) : null;
        _picture.Texture = picture;
        // Once there's been one the list keeps its width.
        _picture.Visible |= picture is not null;
    }

    /// <summary>Shows a scene or an actor beside the list, once the list has rested on it for a moment.</summary>
    private async Task ShowModelAsync(PluginSet plugins, RecordId? chosen, int asked)
    {
        if (_model is null)
        {
            _middle.AddChild(_model = new ModelView { IsBare = true, CustomMinimumSize = new Vector2(300, 0), SizeFlagsHorizontal = Control.SizeFlags.Fill });
            _model.Plugins = plugins;
        }
        await ToSignal(GetTree().CreateTimer(0.12), SceneTreeTimer.SignalName.Timeout);
        bool IsOver() => asked != _asked || !IsInstanceValid(this) || _done;
        if (IsOver())
            return;
        var (file, animation, actor) = chosen is not { } id ? (null, null, null) : id.Type == RecordTypes.Scene ? (plugins.SceneFile(id), null, null) : Actor(id);
        var glb = file is null ? null : await Task.Run(file.Read);
        if (IsOver())
            return;
        if (glb is null)
            _model.Clear();
        else
            _model.Show(glb, animation, null, null, chosen!.Value.Type == RecordTypes.Scene ? chosen : null, head: actor?.Head);

        (SceneFile?, string?, ActorRecord?) Actor(RecordId id) => ModelPage.SceneOf(plugins, id) is not { } of ? (null, null, null)
            : plugins.TryGet<ActorRecord>(id) is { } actor && actor.StateAt(actor.InitialState) is { } state ? (of, SceneNames.Animation(state.Animation), actor) : (of, null, null);
    }

    private void PickChosen()
    {
        // With nothing found there's nothing to pick. Making a record of what was typed takes saying so.
        if (Chosen is not { CanPick: true } item)
            return;
        if (_offer.Left is null)
        {
            Finish(() => _offer.Picked(item.Key));
            return;
        }
        var (name, next) = (item.Name, (After(item, true) ?? After(item, false))?.Key);
        _offer.Picked(item.Key);
        Added(name, next);
    }

    /// <summary>One of several was picked: on to the next, by what's typed or down the list.</summary>
    private void Added(string name, string? next)
    {
        Fill();
        // What was typed may have been that one's name.
        if (First is null && _search.Text.Length > 0)
        {
            _search.Text = "";
            Fill();
        }
        if (next is not null)
            Choose(_items.FirstOrDefault(i => i.Key == next));
        _count.Text = $"Added {name}{(++_picked > 1 ? $", {_picked} in all" : "")}.";
        _count.Modulate = Done;
        _search.GrabFocus();
        _search.SelectAll();
    }

    private void Make(bool copy)
    {
        if (_offer.Make is not { } make || _make.Disabled)
            return;
        var (name, key, from) = (_search.Text.Trim(), _key.Text.Trim(), copy ? Chosen?.Key : null);
        if (_offer.Left is null)
        {
            Finish(() => make.Made(name, key, from));
            return;
        }
        make.Made(name, key, from);
        _search.Text = "";
        Added(name, null);
    }

    /// <summary>The keys on the buttons that make one, which going down past the last of the list comes to.</summary>
    private void OnMakeInput(InputEvent e, Button button)
    {
        if (e is not InputEventKey { Pressed: true } key)
            return;
        switch (key.Keycode)
        {
            case Key.Up:
                _search.GrabFocus();
                break;
            case Key.Enter or Key.KpEnter:
                Make(button == _copy);
                break;
            case Key.Escape:
                Hide();
                break;
            default:
                return;
        }
        button.AcceptEvent();
    }

    private void Finish(Action action)
    {
        if (_done)
            return;
        _done = true;
        Hide();
        action();
    }

    private void OnSearchInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key)
            return;
        // Over a grid the arrows go all ways. With Shift or Ctrl they're the text's.
        if (_grid is not null && PictureGrid.StepOf(key) is { } step && step is not (GridStep.First or GridStep.Last))
        {
            if (_grid.Go(step))
                ShowPicture();
            else if (step == GridStep.Down && _offer.Make is not null && !_make.Disabled)
                _make.GrabFocus();
            _search.AcceptEvent();
            return;
        }
        switch (key.Keycode)
        {
            case Key.Down:
                Step(1);
                break;
            case Key.Up:
                Step(-1);
                break;
            case Key.Pagedown:
                Step(10);
                break;
            case Key.Pageup:
                Step(-10);
                break;
            case Key.Enter or Key.KpEnter when key.CtrlPressed:
                Make(false);
                break;
            case Key.Tab when _offer.Make is not null:
                _key.GrabFocus();
                _key.SelectAll();
                break;
            case Key.Escape:
                Hide();
                break;
            default:
                return;
        }
        _search.AcceptEvent();
    }

    private void Step(int by)
    {
        var row = Chosen ?? First;
        // Down past the last is to making one, so that it's gone to rather than come by.
        if (by == 1 && _offer.Make is not null && !_make.Disabled && (row is null || After(row, true) is null))
        {
            _make.GrabFocus();
            return;
        }
        for (var n = Math.Abs(by); n > 0 && row is not null && After(row, by > 0) is { } next; n--)
            row = next;
        if (row is null)
            return;
        Choose(row);
    }
}
