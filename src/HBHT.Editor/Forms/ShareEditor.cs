using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Core.Actors;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>A place in an animation (<see cref="ShareField"/>): the number to type, and a button that shows the model there, to find the place by looking (<see cref="SharePopup"/>).</summary>
public sealed class ShareEditor : FieldEditor
{
    private readonly HBoxContainer _row = new();
    private readonly TextEditor _text;
    private readonly Button _look = new() { Icon = Icons.Scrub, FocusMode = Control.FocusModeEnum.None, TooltipText = "See where this is in the animation, and drag it there", CustomMinimumSize = new Vector2(22, 0) };

    public ShareEditor(FormView form) : base(form)
    {
        _text = new TextEditor(form);
        _text.Control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _text.Control.CustomMinimumSize = new Vector2(24, 0);
        _look.Pressed += () => Open();
        _row.AddThemeConstantOverride("separation", 0);
        _row.AddChild(_text.Control);
        _row.AddChild(_look);
    }

    public override Control Control => _row;

    /// <summary>The box to type in, which is what takes the focus.</summary>
    public TextEditor Text => _text;

    public override bool IsTyping => _text.IsTyping;

    public override void Commit() => _text.Commit();

    public override void PutBack() => _text.PutBack();

    protected override void Show() => _text.Show(Field);

    /// <summary>Opens the picture under the field. What's dialled in is the record's once it closes, as one step.</summary>
    public SharePopup Open()
    {
        Commit();
        var (form, path) = (Form, Field.Path);
        var popup = new SharePopup(form.Form, form.Form.At(path) ?? Field, form.CanChange);
        popup.PopupHide += () =>
        {
            popup.QueueFree();
            if (popup.Now is { } now && form.CanChange)
                form.Change(path, () => form.Form.Set(now.Path, now.Value));
        };
        _row.AddChild(popup);
        popup.Popup(new Rect2I((Vector2I)_row.GetScreenPosition() + new Vector2I(0, (int)_row.Size.Y + 2), Vector2I.Zero));
        return popup;
    }
}

/// <summary>
/// A model at a place in one of its animations, with a bar to drag that place along (docs/systems/editor.md#a-place-in-an-animation). A blow has one, and a pose where it starts and, for one that's played
/// over and over, where it stops. It changes nothing itself: <see cref="Now"/> is what came of it.
/// </summary>
public sealed partial class SharePopup : PopupPanel
{
    private readonly RecordForm _form;
    private readonly FormField _field;
    private readonly ShareField? _of;
    private readonly ModelView _model = new() { IsBare = true };
    private readonly ShareBar _bar = new() { CustomMinimumSize = new Vector2(280, 26), FocusMode = Control.FocusModeEnum.All };
    private readonly Label _says = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Button _play = new() { Icon = Icons.Play, TooltipText = "Play it, or hold it still (space)", FocusMode = Control.FocusModeEnum.None };
    private readonly CheckBox _loops = new() { Text = "Loop", TooltipText = "Play from the start to a stop, over and over, rather than hold still", FocusMode = Control.FocusModeEnum.None };
    private float _start;
    private float? _stop, _heldAt;
    private (float Start, float? Stop) _was;
    private int _clip;
    private bool _plays, _isShown;

    public SharePopup(RecordForm form, FormField field, bool canChange)
    {
        (_form, _field, _of) = (form, field, ShareField.Of(form, field.Path));
        var box = new VBoxContainer();
        AddChild(box);
        if (_of is null)
        {
            box.AddChild(new Label { Text = "There's no animation to show: there's no model,\nor it has none for this." });
            return;
        }
        if (_of.Stretch is { } pose)
        {
            var at = pose.In(form.Json);
            _stop = Number(at?["stop"]);
            _start = Number(at?["start"]) ?? (_stop is null ? 1 : 0);
        }
        else
        {
            _start = Number(field.Value) ?? Number(field.Default) ?? 0;
        }
        _was = (_start, _stop);

        var top = new HBoxContainer();
        if (_of.Clips.Count > 1)
        {
            var clips = new OptionButton { TooltipText = "The attack to see it in. They all have this one place.", FocusMode = Control.FocusModeEnum.None };
            foreach (var clip in _of.Clips)
                clips.AddItem(clip.Label);
            clips.ItemSelected += i => Take((int)i);
            top.AddChild(clips);
        }
        else
        {
            top.AddChild(new Label { Text = _of.Clips[0].Label });
        }
        box.AddChild(top);

        var frame = new Control { CustomMinimumSize = new Vector2(280, 270), ClipContents = true };
        frame.AddChild(_model);
        _model.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        // Over the model, so that a drag turns it and does nothing else.
        var over = new Control { TooltipText = "Drag to turn it.", MouseDefaultCursorShape = Control.CursorShape.Drag };
        over.GuiInput += e =>
        {
            if (e is InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } drag)
                _model.Turn(drag.Relative.X);
        };
        frame.AddChild(over);
        over.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        box.AddChild(frame);
        box.AddChild(_bar);

        var under = new HBoxContainer();
        under.AddChild(_play);
        if (_of.Stretch is not null)
            under.AddChild(_loops);
        under.AddChild(_says);
        box.AddChild(under);

        _loops.SetPressedNoSignal(_stop is not null);
        _loops.Disabled = !canChange;
        _loops.Toggled += Loop;
        _play.Pressed += () => Play(!_plays);
        _bar.Dragged += Drag;
        _bar.Played += () => Play(!_plays);
        Mark();
    }

    /// <summary>What to set, and to what, or null where nothing was changed.</summary>
    public (FieldPath Path, JsonNode? Value)? Now
    {
        get
        {
            if (_of is null || (_start, _stop) == _was)
                return null;
            if (_of.Stretch is not { } pose)
                return (_field.Path, JsonValue.Create(_start));
            var now = (JsonObject)pose.In(_form.Json)!.DeepClone();
            // What it is without is left out.
            Put("start", _start == (_stop is null ? 1 : 0) ? null : _start);
            Put("stop", _stop);
            return (pose, now);

            void Put(string name, float? share)
            {
                if (share is { } value)
                    now[name] = value;
                else
                    now.Remove(name);
            }
        }
    }

    private static float? Number(JsonNode? node) => node is JsonValue value && float.TryParse(value.ToJsonString(), CultureInfo.InvariantCulture, out var number) ? Math.Clamp(number, 0, 1) : null;

    private ShareClip Clip => _of!.Clips[_clip];

    private string Animation => SceneNames.Animation(Clip.Animation);

    private int TickOf(float share) => AnimationShare.Tick(share, Clip.Length);

    public override void _Ready()
    {
        if (_of is null)
            return;
        _bar.GrabFocus();
        _ = BackgroundTask.Report(LoadAsync(_of));
    }

    private async Task LoadAsync(ShareField of)
    {
        var plugins = _form.Session.Plugins;
        if (ModelPage.SceneOf(plugins, of.Actor.Id) is not { } file)
            return;
        var glb = await Task.Run(file.Read);
        if (!IsInstanceValid(this) || !IsInsideTree())
            return;
        _model.Plugins = plugins;
        _model.Show(glb, Animation, null, of.Actor);
        // From a little to one side, where an arm that's swung is best seen.
        _model.TurnTo(0.7f);
        _isShown = true;
        Take(_clip);
    }

    private void Take(int clip)
    {
        _clip = clip;
        if (_isShown)
        {
            _model.FrameAll(Animation);
            _model.PutInHand(_of!.Stretch is null ? _of.Weapon(_form, Clip) : null);
        }
        Mark();
        Play(_stop is not null);
    }

    /// <summary>Moves the nearer of the handles, or the only one, to a tick, which the model's then held at.</summary>
    private void Drag(int handle, int tick)
    {
        var share = AnimationShare.Of(tick, Clip.Length);
        if (handle == 1)
        {
            if (tick <= TickOf(_start))
                return;
            _stop = share;
        }
        else
        {
            if (_stop is { } stop && tick >= TickOf(stop))
                return;
            _start = share;
        }
        Play(false);
        if (_isShown)
            _model.Hold(Animation, tick);
        Mark();
    }

    private void Loop(bool on)
    {
        if (on)
        {
            _heldAt = _start;
            (_start, _stop) = (_start >= 1 ? 0 : _start, 1);
        }
        else
        {
            // Where it was held before, unless the start's been moved since.
            (_start, _stop) = (_heldAt is { } at && at >= 1 && _start == 0 ? at : _start, null);
        }
        Mark();
        Play(on);
    }

    /// <summary>Plays it, a pose's stretch as the game does and else the whole animation, or holds it where it starts.</summary>
    private void Play(bool on)
    {
        _plays = on;
        _play.Icon = on ? Icons.Pause : Icons.Play;
        if (!_isShown)
            return;
        if (!on)
            _model.Hold(Animation, TickOf(_start));
        else if (_stop is not null)
            _model.Play(new BodyPose(Clip.Request, _start, _stop));
        else
            _model.Play(Animation);
    }

    public override void _Process(double delta)
    {
        if (_isShown)
            _bar.Head = _plays ? Math.Min(_model.Tick, Clip.Length) : null;
    }

    private void Mark()
    {
        var (start, length) = (TickOf(_start), Clip.Length);
        _bar.Show(length, start, _stop is { } to ? TickOf(to) : null);
        _says.Text = _stop is { } stop ? string.Create(CultureInfo.InvariantCulture, $"{_start:0.####} to {stop:0.####}, ticks {start} to {TickOf(stop)} of {length}")
            : string.Create(CultureInfo.InvariantCulture, $"{_start:0.####}, tick {start} of {length}");
    }
}

/// <summary>The bar under a <see cref="SharePopup"/>'s model: an animation from end to end, with a handle or two on it and where it has played to.</summary>
public sealed partial class ShareBar : Control
{
    private const float Side = 7;

    private static readonly Color Track = new(1, 1, 1, 0.22f), Chosen = new(0.55f, 0.75f, 1), Playing = new(1, 1, 1, 0.85f);

    private int _length = 1, _start = 1, _held;
    private int? _stop, _head;

    /// <summary>A handle was dragged to a tick: 0 the start or the only one, 1 the stop.</summary>
    public event Action<int, int>? Dragged;

    /// <summary>Space was pressed.</summary>
    public event Action? Played;

    /// <summary>The tick that's shown as it plays, or null while it's held.</summary>
    public int? Head
    {
        set
        {
            if (_head == value)
                return;
            _head = value;
            QueueRedraw();
        }
    }

    public ShareBar()
    {
        MouseDefaultCursorShape = CursorShape.PointingHand;
        TooltipText = "Drag along the animation. The arrow keys go a tick at a time.";
    }

    public void Show(int length, int start, int? stop)
    {
        (_length, _start, _stop) = (length, start, stop);
        if (stop is null)
            _held = 0;
        QueueRedraw();
    }

    private float X(int tick) => Side + (Size.X - 2 * Side) * (_length <= 1 ? 0 : (tick - 1f) / (_length - 1));

    private int TickAt(float x) => Math.Clamp(1 + (int)Math.Round((x - Side) / Math.Max(1, Size.X - 2 * Side) * (_length - 1)), 1, _length);

    public override void _Draw()
    {
        var middle = Size.Y / 2;
        DrawLine(new Vector2(Side, middle), new Vector2(Size.X - Side, middle), Track, 3);
        if (_stop is { } stop)
            DrawLine(new Vector2(X(_start), middle), new Vector2(X(stop), middle), Chosen, 3);
        if (_head is { } head)
            DrawLine(new Vector2(X(head), 3), new Vector2(X(head), Size.Y - 3), Playing, 2);
        Handle(_start, _held == 0);
        if (_stop is { } last)
            Handle(last, _held == 1);

        void Handle(int tick, bool isHeld)
        {
            DrawCircle(new Vector2(X(tick), middle), 6.5f, isHeld && HasFocus() ? Colors.White : Chosen);
            DrawCircle(new Vector2(X(tick), middle), 5, Chosen);
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                GrabFocus();
                _held = _stop is { } stop && Math.Abs(press.Position.X - X(stop)) < Math.Abs(press.Position.X - X(_start)) ? 1 : 0;
                Dragged?.Invoke(_held, TickAt(press.Position.X));
                break;
            case InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } drag:
                Dragged?.Invoke(_held, TickAt(drag.Position.X));
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Left or Key.Right } key:
                var from = _held == 1 && _stop is { } last ? last : _start;
                Dragged?.Invoke(_held, Math.Clamp(from + (key.Keycode == Key.Left ? -1 : 1) * (key.ShiftPressed ? 10 : 1), 1, _length));
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Space }:
                Played?.Invoke();
                break;
            default:
                return;
        }
        QueueRedraw();
        AcceptEvent();
    }
}
