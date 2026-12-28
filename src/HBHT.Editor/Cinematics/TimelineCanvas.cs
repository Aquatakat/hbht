using System.Globalization;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A cinematic's timeline, drawn where <see cref="CinematicLanes"/> puts everything (docs/systems/editor.md#a-cinematics-timeline). It shows and tells of what's pressed and dragged; <see cref="TimelineView"/> does it.
/// </summary>
public sealed partial class TimelineCanvas : Control
{
    // How far the mouse goes before what's under it is dragged.
    private const float Holds = 4;
    private const int Small = 12;

    private static readonly Color Back = new(0.15f, 0.155f, 0.17f), Lane = new(0.215f, 0.22f, 0.24f), Edge = new(1, 1, 1, 0.16f), Words = new(1, 1, 1, 0.85f), Dim = new(1, 1, 1, 0.5f), Chosen = new(0.55f, 0.76f, 1),
        Shot = new(0.27f, 0.31f, 0.38f), Caption = new(0.29f, 0.42f, 0.36f), Music = new(0.38f, 0.31f, 0.46f), Sound = new(0.5f, 0.36f, 0.56f), Camera = new(0.85f, 0.7f, 0.35f), Cast = new(0.45f, 0.78f, 0.6f), Cue = new(0.24f, 0.44f, 0.5f), Held = new(0.45f, 0.38f, 0.28f), Wrong = new(1, 0.45f, 0.4f), Short = new(1, 0.75f, 0.35f), Head = new(1, 0.83f, 0.35f), Guide = new(0.45f, 0.95f, 1);

    private readonly Over _over;
    private Vector2 _pressedAt;
    private float _at;
    private CinematicHit? _pressed;
    private CinematicDrag? _drag;
    private bool _isScrubbing, _isPanning;
    private int _playhead;
    private int? _guide;

    public TimelineCanvas()
    {
        (FocusMode, ClipContents, MouseFilter) = (FocusModeEnum.All, true, MouseFilterEnum.Stop);
        AddChild(_over = new Over(this));
        _over.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(Text);
        Resized += () =>
        {
            Lanes.SetWidth(Size.X);
            Moved();
        };
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        SetProcess(false);
    }

    /// <summary>Where everything is.</summary>
    public CinematicLanes Lanes { get; } = new();

    /// <summary>The box a caption's written in, over it while it is.</summary>
    public LineEdit Text { get; } = new() { Visible = false, KeepEditingOnTextSubmit = true };

    /// <summary>The weather of the shot whose lanes are shown, or null where it's the same all through.</summary>
    public ShotAir? Air { get; set; }

    /// <summary>What an effect is called.</summary>
    public Func<ShotEffect, string> EffectName { get; set; } = e => e.Key;

    /// <summary>What there is to say of an effect, and of a key of the weather's.</summary>
    public Func<ShotEffect, string> SaysEffect { get; set; } = _ => "";

    public Func<CinematicPick, string> SaysAir { get; set; } = _ => "";

    /// <summary>What's chosen, or null.</summary>
    public CinematicPick? Here { get; private set; }

    /// <summary>Who of the cast is chosen beside the one whose row is open.</summary>
    public IReadOnlyList<string> Also
    {
        get;
        set
        {
            field = value;
            QueueRedraw();
        }
    } = [];

    /// <summary>What an animation or an item is called.</summary>
    public Func<RecordId, string> NameOfAny { get; set; } = id => id.ShortName;

    /// <summary>Someone's row was pressed where there's nothing on it, and whether they're to be chosen with whoever is already.</summary>
    public event Action<int, string, bool>? RowPicked;

    /// <summary>The tick that's shown.</summary>
    public int Playhead
    {
        get => _playhead;
        set
        {
            _playhead = value;
            _over.QueueRedraw();
        }
    }

    /// <summary>Whether what's dragged goes to what's near it. Alt does the other while it's held.</summary>
    public bool Snaps { get; set; } = true;

    /// <summary>A shot's picture, or null while there's none.</summary>
    public Func<CinematicShot, Texture2D?> PictureOf { get; set; } = _ => null;

    /// <summary>What to call a shot under its number, by its place.</summary>
    public Func<int, string> SaysOf { get; set; } = _ => "";

    /// <summary>What to call a piece of music.</summary>
    public Func<RecordId, string> MusicOf { get; set; } = id => id.ShortName;

    /// <summary>What to call a sound.</summary>
    public Func<RecordId, string> SoundName { get; set; } = id => id.ShortName;

    /// <summary>What one of the sounds put in is, in words.</summary>
    public Func<CinematicPick, string> SaysSound { get; set; } = _ => "";

    /// <summary>What one of a shot's cast is called, by their key.</summary>
    public Func<string, string> CastOf { get; set; } = key => key;

    /// <summary>Whether what's there can be changed; where not, that's said, and nothing's dragged.</summary>
    public Func<bool> CanChange { get; set; } = () => true;

    /// <summary>The playhead was put on a tick by hand.</summary>
    public event Action<int>? Scrubbed;

    /// <summary>Something was chosen, or nothing.</summary>
    public event Action<CinematicPick?>? Picked;

    /// <summary>Something was double-clicked.</summary>
    public event Action<CinematicPick>? Entered;

    /// <summary>What's held would go elsewhere by where it is now, or with null, was let go of and goes nowhere.</summary>
    public event Action<CinematicDrag?>? Dragged;

    /// <summary>What was held was let go of there.</summary>
    public event Action<CinematicDrag>? Dropped;

    /// <summary>A cut on the music lane was pressed.</summary>
    public event Action<CinematicCut>? CutPressed;

    /// <summary>Where a shot meets the one before it was pressed, to have it dissolve in.</summary>
    public event Action<int>? MeetPressed;

    /// <summary>A menu was asked for, at a place on this.</summary>
    public event Action<CinematicHit, Vector2>? MenuWanted;

    /// <summary>It's been scrolled or zoomed.</summary>
    public event Action? Scrolled;

    /// <summary>A key was pressed. Whether there was a use for it.</summary>
    public Func<InputEventKey, bool>? KeyPressed { get; set; }

    /// <summary>Whether something's being dragged.</summary>
    public bool IsDragging => _drag is not null || _isScrubbing;

    /// <summary>Shows a cinematic as it is, or as it would be with what's dragged let go.</summary>
    /// <param name="camera">The keys of the composed shot whose camera has the lane, or null for none.</param>
    /// <param name="cast">Its cast.</param>
    /// <param name="extras">Which of the other lanes there are.</param>
    /// <param name="most">How many the largest cast of the cinematic's shots has.</param>
    public void Show(CinematicTimeline timeline, CinematicPick? here, ShotKeys? camera = null, ShotCast? cast = null, int most = 0, CinematicExtras? extras = null, IReadOnlyList<CinematicSpot>? sounds = null)
    {
        Lanes.Show(timeline, camera, cast, most, extras, sounds);
        Here = here;
        OpenRow();
        Grown();
    }

    /// <summary>The lanes are taller or lower than they were.</summary>
    public void Grown()
    {
        CustomMinimumSize = new Vector2(120, Lanes.Height);
        Moved();
    }

    public void Choose(CinematicPick? here)
    {
        Here = here;
        OpenRow();
        QueueRedraw();
    }

    /// <summary>Whoever's chosen has their row open.</summary>
    private void OpenRow()
    {
        if (Here is { Lane: CinematicLane.Cast, Who: { } who } here && Lanes.Cast is { } cast && cast.Shot == here.Shot && cast.Of(who) is not null)
            Lanes.Open(who);
    }

    /// <summary>It's scrolled or zoomed, by whatever.</summary>
    public void Moved()
    {
        QueueRedraw();
        _over.QueueRedraw();
        Scrolled?.Invoke();
    }

    public void Bring(int tick, bool isPlayed = false)
    {
        var was = Lanes.Scroll;
        Lanes.Bring(tick, isPlayed);
        if (was != Lanes.Scroll)
            Moved();
    }

    // ---- The mouse and the keys ---------------------------------------------------------------------------------------------------

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight } wheel:
                var back = wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelLeft;
                if (wheel.CtrlPressed)
                    Lanes.ZoomBy(back ? 1.25 : 0.8, wheel.Position.X);
                else
                    Lanes.ScrollBy(back ? -80 : 80);
                Moved();
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } middle:
                _isPanning = middle.Pressed;
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right:
                GrabFocus();
                var on = Lanes.At(right.Position.X, right.Position.Y, Here);
                if (on.Bar is { } bar)
                    Picked?.Invoke(bar.Pick);
                MenuWanted?.Invoke(on, right.Position);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                if (left.Pressed)
                    Press(left);
                else
                    LetGo();
                AcceptEvent();
                break;
            case InputEventMouseMotion motion:
                Move(motion);
                break;
            case InputEventKey { Pressed: true } key:
                if (key.Keycode == Key.Escape && IsDragging)
                    Stop();
                else if (KeyPressed?.Invoke(key) != true)
                    break;
                AcceptEvent();
                break;
        }
    }

    private void Press(InputEventMouseButton press)
    {
        GrabFocus();
        _at = press.Position.X;
        var hit = Lanes.At(press.Position.X, press.Position.Y, Here);
        if (Lanes.CutAt(press.Position.X, press.Position.Y) is { } cut)
        {
            CutPressed?.Invoke(cut);
            return;
        }
        if (Lanes.MeetAt(press.Position.X, press.Position.Y) is { } meets)
        {
            MeetPressed?.Invoke(meets);
            return;
        }
        if (hit.Bar is not { } bar)
        {
            // Where there's nothing it's the playhead that's meant.
            if (hit is { Lane: CinematicLane.Cast, Who: { } who })
                RowPicked?.Invoke(Lanes.Cast!.Shot, who, press.ShiftPressed || press.CtrlPressed);
            else if (hit.Lane != CinematicLane.Ruler)
                Picked?.Invoke(null);
            _isScrubbing = true;
            Scrubbed?.Invoke(Tick(press.Position.X));
            SetProcess(true);
            return;
        }
        if (press.DoubleClick)
        {
            Entered?.Invoke(bar.Pick);
            return;
        }
        Picked?.Invoke(bar.Pick);
        (_pressed, _pressedAt) = (hit, press.Position);
    }

    private int Tick(float x) => Math.Clamp(Lanes.TickAt(x), 0, Math.Max(0, (Lanes.Timeline?.Length ?? 1) - 1));

    private void Move(InputEventMouseMotion motion)
    {
        _at = motion.Position.X;
        if (_isPanning)
        {
            Lanes.ScrollBy(-motion.Relative.X);
            Moved();
            return;
        }
        if (_isScrubbing)
        {
            Scrubbed?.Invoke(Tick(motion.Position.X));
            return;
        }
        if (_drag is null && _pressed is { Bar: { } held } hit && motion.Position.DistanceTo(_pressedAt) > Holds)
        {
            // Music goes with its shot.
            if (held.Pick.Lane == CinematicLane.Music || held.Pick.IsDissolve && hit.Part == CinematicPart.Body || !CanChange())
            {
                _pressed = null;
                return;
            }
            // By what's chosen now, which may have been drawn over another when it was pressed.
            _drag = new CinematicDrag(Lanes, hit with { Bar = Lanes.BarOf(held.Pick) ?? held }, _pressedAt.X, Playhead);
            SetProcess(true);
        }
        if (_drag is not null)
        {
            Drag(motion.Position.X, motion.AltPressed);
            return;
        }
        var over = Lanes.At(motion.Position.X, motion.Position.Y, Here);
        MouseDefaultCursorShape = Lanes.CutAt(motion.Position.X, motion.Position.Y) is not null || Lanes.MeetAt(motion.Position.X, motion.Position.Y) is not null ? CursorShape.PointingHand : over.Part switch
        {
            CinematicPart.Start or CinematicPart.End or CinematicPart.Full => CursorShape.Hsize,
            _ => CursorShape.Arrow,
        };
    }

    private void Drag(float x, bool turns)
    {
        _drag!.To(Lanes, x, Snaps != turns);
        _guide = _drag.On;
        Dragged?.Invoke(_drag);
        _over.QueueRedraw();
        QueueRedraw();
    }

    private void LetGo()
    {
        var drag = _drag;
        End();
        if (drag is null)
            return;
        if (drag.IsChange)
            Dropped?.Invoke(drag);
        else
            Dragged?.Invoke(null);
    }

    /// <summary>Lets go of what's held, leaving it where it was.</summary>
    public void Stop()
    {
        var wasHeld = _drag is not null;
        End();
        if (wasHeld)
            Dragged?.Invoke(null);
    }

    private void End()
    {
        (_drag, _pressed, _isScrubbing, _guide) = (null, null, false, null);
        SetProcess(false);
        QueueRedraw();
        _over.QueueRedraw();
    }

    // What's held past an edge goes on that way.
    public override void _Process(double delta)
    {
        var x = _at;
        var by = x < 0 ? x : x > Size.X ? x - Size.X : 0;
        if (by == 0 || !IsDragging)
            return;
        var was = Lanes.Scroll;
        Lanes.ScrollBy(Math.Clamp(by, -60, 60) * delta * 15);
        if (was == Lanes.Scroll)
            return;
        Moved();
        if (_drag is not null)
            Drag(Math.Clamp(x, 0, Size.X), Input.IsKeyPressed(Key.Alt));
        else
            Scrubbed?.Invoke(Tick(Math.Clamp(x, 0, Size.X)));
    }

    public override string _GetTooltip(Vector2 atPosition)
    {
        if (Lanes.CutAt(atPosition.X, atPosition.Y) is { } cut)
            return PickList.Wrapped(cut.GoesOn ? $"The music goes on into shot {cut.Shot + 1}. Click to have that start it again instead." : $"Click to have the music go on into shot {cut.Shot + 1}, in place of what that has.");
        if (Lanes.MeetAt(atPosition.X, atPosition.Y) is { } meets)
            return PickList.Wrapped($"Click to have shot {meets + 1} dissolve in from shot {meets}, in place of the cut (D, with it chosen).");
        if (Lanes.Timeline is not { } timeline || Lanes.At(atPosition.X, atPosition.Y, Here) is not { Bar: { Pick: var pick } bar })
            return "";
        var shot = timeline.Cinematic.Shots[pick.Shot];
        var wrong = pick.Lane is CinematicLane.Captions or CinematicLane.Fades && timeline.Says(pick) is { } says ? $"\n{says}" : "";
        var from = CinematicTimeline.Clock(bar.First);
        return PickList.Wrapped(pick.Lane switch
        {
            CinematicLane.Shots when pick.IsDissolve => $"Shot {pick.Shot + 1} dissolves in from {(pick.Shot == 0 ? "the game as it was" : $"shot {pick.Shot}")} over {CinematicTimeline.Seconds(bar.End - bar.First)}, from {from}{(pick.Shot == 0 ? "" : ", and both go on meanwhile")}.\nDrag either end to have it be longer or shorter.",
            CinematicLane.Shots => $"Shot {pick.Shot + 1}, {CinematicTimeline.Seconds(shot.Length)} from {from}\n{SaysOf(pick.Shot)}\n{shot.Shot ?? shot.Scene}\nDrag it to another place among the shots.",
            CinematicLane.Camera when pick.IsMove && Lanes.Camera is { Move: { } move } of => $"{move.Id}: {move.Says(of.Last)}\nDrag it to have it begin at another time.",
            CinematicLane.Camera when Lanes.Camera is { } camera && camera.At(pick.At) is { } mark =>
                $"The camera at {CinematicTimeline.Seconds(pick.At)}: {ShotKeys.Says(mark.Key, CastOf)}\n{SaysWay(mark)}{(camera.Why(pick.At, CastOf) is { } why ? $"\n{why}" : "")}\nDrag it to another time. A double-click goes to it.",
            CinematicLane.Shakes when Lanes.Camera?.Record.Camera.Shakes?.FirstOrDefault(s => s.Tick == pick.At) is { } shake => $"{TimelineView.SaysShake(shake)}\nDrag it to another time, or either end to have it be longer or shorter. Up and Down, with it chosen, have it be stronger or weaker.",
            CinematicLane.Effects when Lanes.Camera?.Record.Effects?.FirstOrDefault(e => e.Key == pick.Who) is { } effect => $"{SaysEffect(effect)}\nDrag it to another time, or either end to have it go on for longer or shorter.",
            CinematicLane.Weather => $"{SaysAir(pick)}\nDrag it to another time. A double-click goes to it.",
            CinematicLane.Cast when Lanes.Cast?.Of(pick.Who) is { } lane => $"{lane.Says(pick.Part, pick.At, CastOf(pick.Who!), NameOfAny).Text}\nDrag it to another time. A double-click goes to it.",
            CinematicLane.Captions => $"“{shot.Captions[pick.At].Text.Trim()}”\n{CinematicTimeline.Seconds(shot.Captions[pick.At].End - shot.Captions[pick.At].Start)} from {from}{wrong}",
            CinematicLane.Fades => $"{NameOf(shot.Fades[pick.At].Color)}, over {CinematicTimeline.Seconds(shot.Fades[pick.At].Length)} from {from}{wrong}",
            CinematicLane.Sounds => $"{SaysSound(pick)}\nDrag it to another time, or either end to have it go on for longer or shorter. Double-click to pick another.",
            CinematicLane.Music when shot.Music is { } music => $"{MusicOf(music)}\nFrom shot {pick.Shot + 1}, {CinematicTimeline.Seconds(bar.End - bar.First)} from {from}. Double-click to pick another.",
            _ => "",
        });
    }

    /// <summary>How the camera comes to a key, in words.</summary>
    public static string SaysWay(ShotKeyMark mark) => mark.IsFirst ? "It's there from the start." : mark.Way switch { ShotKeyWay.Cut => "It cuts to it.", ShotKeyWay.Even => "It comes to it at one speed, with no easing.", _ => "It eases to it." };

    /// <summary>What a fade does, by its colour.</summary>
    public static string NameOf(CinematicFadeColor color) => color switch
    {
        CinematicFadeColor.Clear => "Fade back to the picture",
        CinematicFadeColor.Black => "Fade to black",
        CinematicFadeColor.White => "Fade to white",
        _ => "Fade to red",
    };

    // ---- Drawing it -----------------------------------------------------------------------------------------------------------------

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Back);
        foreach (var lane in Enum.GetValues<CinematicLane>())
            DrawRect(new Rect2(0, Lanes.TopOf(lane), Size.X, Lanes.HeightOf(lane)), lane == CinematicLane.Ruler ? Back.Lightened(0.05f) : Lane);
        if (Lanes.Timeline is not { } timeline)
            return;
        DrawRuler(timeline);
        if (timeline.Shots.Count == 0)
            Write("No shots yet", new Vector2(10, Lanes.TopOf(CinematicLane.Shots) + CinematicLanes.ShotHigh / 2 + 5), Size.X - 20, Dim);
        // Where shots meet, down all of the lanes.
        foreach (var shot in timeline.Shots)
            DrawLine(new Vector2(Lanes.X(shot.End), CinematicLanes.RulerHigh), new Vector2(Lanes.X(shot.End), Lanes.Height), new Color(0, 0, 0, 0.35f));
        foreach (var bar in Lanes.Bars)
        {
            var (x, y, width, height) = Lanes.PlaceOf(bar);
            // One that never shows is joined to its shot, which may be out of sight.
            if (bar.Fault == CinematicFault.Never && bar.Pick.Lane is not (CinematicLane.Camera or CinematicLane.Shakes or CinematicLane.Weather or CinematicLane.Effects or CinematicLane.Cast))
            {
                var end = Lanes.X(timeline.Shots[bar.Pick.Shot].End);
                DrawDashedLine(new Vector2(end, y + height / 2), new Vector2(x, y + height / 2), Wrong with { A = 0.6f }, 1, 4);
                DrawLine(new Vector2(end, y), new Vector2(end, y + height), Wrong with { A = 0.6f }, 1);
            }
            if (x > Size.X || x + width < 0 || bar.Pick.Lane is CinematicLane.Camera or CinematicLane.Shakes or CinematicLane.Weather or CinematicLane.Effects or CinematicLane.Cast)
                continue;
            var at = new Rect2(x, y, width, height);
            switch (bar.Pick.Lane)
            {
                case CinematicLane.Shots when bar.Pick.IsDissolve:
                    DrawDissolve(bar.Pick.Shot, at);
                    break;
                case CinematicLane.Shots:
                    DrawShot(timeline, bar.Pick.Shot, at);
                    break;
                case CinematicLane.Captions:
                    DrawCaption(timeline, bar, at);
                    break;
                case CinematicLane.Fades:
                    DrawFade(timeline, bar, at);
                    break;
                case CinematicLane.Sounds:
                    DrawSound(timeline, bar, at);
                    break;
                case CinematicLane.Music when timeline.Cinematic.Shots[bar.Pick.Shot].Music is { } music:
                    DrawRect(at, Music);
                    var off = Math.Max(0, -at.Position.X);
                    Write(MusicOf(music), at.Position + new Vector2(off + 12, 15), at.Size.X - off - 20, Words);
                    DrawRect(at.Grow(-0.5f), Edge, false);
                    break;
            }
            if (bar.Pick == Here)
                DrawRect(at.Grow(-0.5f), HasFocus() ? Chosen : Chosen.Darkened(0.25f), false, 2);
        }
        foreach (var (_, tick) in Lanes.Meets())
            DrawMeet(new Vector2(Lanes.X(tick), Lanes.TopOf(CinematicLane.Shots) + CinematicLanes.MeetsAt));
        DrawCamera(timeline);
        DrawShakes(timeline);
        DrawAir(timeline);
        DrawEffects(timeline);
        DrawCast(timeline);
        foreach (var cut in Lanes.Cuts())
            DrawCut(new Vector2(Lanes.X(cut.Tick), Lanes.TopOf(CinematicLane.Music) + CinematicLanes.MusicHigh / 2), cut.GoesOn);
        // Where a shot that's held would go.
        if (_drag is { Bar.Pick: { Lane: CinematicLane.Shots, IsDissolve: false } } drag)
        {
            var gap = drag.Before < timeline.Shots.Count ? timeline.Shots[drag.Before].First : timeline.Shots[^1].End;
            DrawRect(new Rect2(Lanes.X(gap) - 2, Lanes.TopOf(CinematicLane.Shots) - 3, 4, CinematicLanes.ShotHigh + 6), drag.IsChange ? Guide : Dim);
        }
    }

    /// <summary>The camera's keys, with how it comes to each: a curve gently, a straight line steadily, and a cut with nothing before it. Under each is what it says.</summary>
    private void DrawCamera(CinematicTimeline timeline)
    {
        if (!Lanes.HasCamera)
            return;
        var top = Lanes.TopOf(CinematicLane.Camera);
        if (Lanes.Camera is not { } camera)
        {
            Write("This shot's camera is its animation's", new Vector2(10, top + 21), Size.X - 20, Dim);
            return;
        }
        var span = timeline.Shots[camera.Shot];
        var (from, to) = (Lanes.X(span.First), Lanes.X(span.End));
        // The shot it's of, among the rest.
        DrawRect(new Rect2(0, top, Math.Max(0, from), CinematicLanes.KeysHigh), Back with { A = 0.6f });
        DrawRect(new Rect2(to, top, Math.Max(0, Size.X - to), CinematicLanes.KeysHigh), Back with { A = 0.6f });
        var y = top + 11;
        float At(int tick) => Lanes.KeyX(CinematicLanes.TickOf(timeline, camera.Shot, tick));
        if (camera.Move is { } move)
        {
            DrawMove(camera, move, from, to);
            return;
        }
        ShotKeyMark? before = null;
        foreach (var mark in camera.Marks.Where(m => m.Fault != ShotKeyFault.PassedOver))
        {
            var (a, b) = (before is null ? 0 : At(before.Tick), At(mark.Tick));
            var colour = mark.Tick > camera.Last ? Wrong with { A = 0.6f } : Camera;
            if (before is not null && mark.Way == ShotKeyWay.Even)
                DrawLine(new Vector2(a, y), new Vector2(b, y), colour, 2);
            else if (before is not null && mark.Way == ShotKeyWay.Eased)
            {
                // From rest to rest.
                const int Parts = 16;
                var points = Enumerable.Range(0, Parts + 1).Select(i => (float)i / Parts).Select(u => new Vector2(Mathf.Lerp(a, b, u), y + 4 - 8 * u * u * (3 - 2 * u))).ToArray();
                DrawPolyline(points, colour, 1.5f, true);
            }
            else if (before is not null)
            {
                // It stays as it was till then.
                DrawDashedLine(new Vector2(a, y), new Vector2(b, y), colour with { A = 0.45f }, 1, 3);
                DrawLine(new Vector2(b, top + 1), new Vector2(b, top + CinematicLanes.KeysHigh - 1), Words, 1);
            }
            before = mark;
        }
        foreach (var mark in camera.Marks.OrderBy(m => new CinematicPick(CinematicLane.Camera, camera.Shot, m.Tick) == Here))
        {
            var at = new Vector2(At(mark.Tick), y);
            if (at.X < -20 || at.X > Size.X + 20)
                continue;
            var isHere = new CinematicPick(CinematicLane.Camera, camera.Shot, mark.Tick) == Here;
            var colour = mark.Fault != ShotKeyFault.None ? Wrong : isHere ? Chosen : Camera.Lightened(0.35f);
            DrawColoredPolygon(KeyShape(at, mark.Way, isHere ? 9 : 7.5f), isHere ? Colors.White : Back);
            DrawColoredPolygon(KeyShape(at, mark.Way, 6), colour);
            if (mark.Fault != ShotKeyFault.None)
                DrawLine(at + new Vector2(-7, 7), at + new Vector2(7, -7), Wrong, 2, true);
            // Place, aim, lens and lean, each lit where it says it.
            var says = new[] { mark.Key.Position is not null, mark.Key.Aim is not null || mark.Key.AimAt is not null, mark.Key.Fov is not null, mark.Key.Roll is not null };
            for (var i = 0; i < says.Length; i++)
                DrawRect(new Rect2(at.X - 8 + i * 4, top + 24, 3, 7), says[i] ? colour : new Color(1, 1, 1, 0.14f));
        }
    }

    /// <summary>The camera's shakes: a bar for each, with how much of it there is all along, by how strong it is, and faint where the shot isn't on.</summary>
    private void DrawShakes(CinematicTimeline timeline)
    {
        if (Lanes.HeightOf(CinematicLane.Shakes) == 0 || Lanes.Camera is not { } camera)
            return;
        var (span, top) = (timeline.Shots[camera.Shot], Lanes.TopOf(CinematicLane.Shakes));
        var (from, to) = (Lanes.X(span.First), Lanes.X(span.End));
        DrawRect(new Rect2(0, top, Math.Max(0, from), CinematicLanes.ShakesHigh), Back with { A = 0.6f });
        DrawRect(new Rect2(to, top, Math.Max(0, Size.X - to), CinematicLanes.ShakesHigh), Back with { A = 0.6f });
        foreach (var shake in (camera.Record.Camera.Shakes ?? []).OrderBy(s => new CinematicPick(CinematicLane.Shakes, camera.Shot, s.Tick) == Here))
        {
            if (Lanes.BarOf(new CinematicPick(CinematicLane.Shakes, camera.Shot, shake.Tick)) is not { } bar)
                continue;
            var (x, y, width, high) = Lanes.PlaceOf(bar);
            if (x > Size.X || x + width < 0)
                continue;
            var colour = bar.Fault == CinematicFault.Never ? Wrong.Darkened(0.35f) : Camera.Darkened(0.5f);
            var seen = Math.Clamp(to, x, x + width);
            DrawRect(new Rect2(seen, y, x + width - seen, high), colour with { A = 0.35f });
            DrawRect(new Rect2(x, y, seen - x, high), colour);
            // As far to either side of the middle as there is of it, and no further than there's room for.
            var (middle, most) = (y + high / 2, Math.Min(high / 2 - 1, 2 + shake.Strength * 1.5f));
            var (left, right) = (Math.Max(x, 0), Math.Min(x + width, Size.X));
            for (var at = left; at < right; at += 3)
            {
                var off = Math.Max(0.5f, most * ShotShaking.ShareAt(shake, Lanes.TickAt(at) - span.First + 1));
                DrawLine(new Vector2(at + 0.5f, middle - off), new Vector2(at + 0.5f, middle + off), Camera with { A = at < to ? 0.6f : 0.2f }, 1);
            }
            var isHere = bar.Pick == Here;
            DrawRect(new Rect2(x, y, width, high).Grow(-0.5f), isHere ? HasFocus() ? Chosen : Chosen.Darkened(0.25f) : Edge, false, isHere ? 2 : 1);
            Write($"{shake.Strength:0.##}°", new Vector2(left + 6, middle + 4), right - left - 8, Words, 11);
        }
    }

    private static readonly Color Rains = new(0.36f, 0.56f, 0.85f), Snows = new(0.85f, 0.9f, 1), Fogs = new(0.6f, 0.62f, 0.66f), Blows = new(0.6f, 0.95f, 0.75f), Strikes = new(1, 0.95f, 0.45f);

    /// <summary>Has what's of the shots beside the one that's worked on be faint.</summary>
    private void Shade(float from, float to, float top, float high)
    {
        DrawRect(new Rect2(0, top, Math.Max(0, from), high), Back with { A = 0.6f });
        DrawRect(new Rect2(to, top, Math.Max(0, Size.X - to), high), Back with { A = 0.6f });
    }

    /// <summary>The weather all along the shot: how hard it falls, in the colour of what does, the fog behind it, a line as high as the wind is strong, its keys, and lightning.</summary>
    private void DrawAir(CinematicTimeline timeline)
    {
        if (Lanes.HeightOf(CinematicLane.Weather) is not (> 0 and var high) || Lanes.Camera is not { } camera)
            return;
        var (span, top) = (timeline.Shots[camera.Shot], Lanes.TopOf(CinematicLane.Weather));
        var (from, to) = (Lanes.X(span.First), Lanes.X(span.End));
        Shade(from, to, top, high);
        if (Air is { } air)
        {
            Vector2? last = null;
            for (var x = Math.Max(0, from); x < Math.Min(to, Size.X); x += 3)
            {
                var now = air.At(Math.Clamp(Lanes.TickAt(x) - span.First + 1, 1, Math.Max(1, camera.Last)));
                var wide = Math.Min(3, Math.Min(to, Size.X) - x);
                DrawRect(new Rect2(x, top, wide, high), Fogs with { A = now.Fog * 0.45f });
                if (now.Hard > 0)
                {
                    // As hard as the game's hardest is half-way up.
                    var falls = Math.Max(2, high * (now.Hard <= 1 ? now.Hard / 2 : 0.5f + (now.Hard - 1) / (ShotWeatherKey.Hardest - 1) / 2));
                    DrawRect(new Rect2(x, top + high - falls, wide, falls), (now.Falls == Core.Calendar.Precipitation.Snow ? Snows : Rains) with { A = 0.6f });
                }
                if (!air.IsWindy)
                    continue;
                var at = new Vector2(x, top + high - 2 - (high - 4) * Math.Min(1, air.StrengthAt(Lanes.TickAt(x) - span.First + 1)));
                if (last is { } was)
                    DrawLine(was, at, Blows with { A = 0.8f }, 1.5f);
                last = at;
            }
        }
        foreach (var bar in Lanes.Bars.Where(b => b.Pick.Lane == CinematicLane.Weather).OrderBy(b => b.Pick == Here))
        {
            var at = new Vector2(Lanes.KeyX(bar.First), top + high / 2);
            if (at.X < -20 || at.X > Size.X + 20)
                continue;
            var isHere = bar.Pick == Here;
            var colour = bar.Fault == CinematicFault.Never ? Wrong : isHere ? Chosen : bar.Pick.IsLightning ? Strikes : Words;
            if (bar.Pick.IsLightning)
            {
                Vector2[] bolt = [at + new Vector2(3, -8), at + new Vector2(-4, 1), at + new Vector2(3, 0), at + new Vector2(-3, 8)];
                DrawPolyline(bolt, isHere ? Colors.White : Back, 5, true);
                DrawPolyline(bolt, colour, 2.5f, true);
                continue;
            }
            var way = camera.Record.Weather?.Path.FirstOrDefault(k => k.Tick == bar.Pick.At)?.Cut == true ? ShotKeyWay.Cut : ShotKeyWay.Eased;
            DrawColoredPolygon(KeyShape(at, way, isHere ? 8 : 6.5f), isHere ? Colors.White : Back);
            DrawColoredPolygon(KeyShape(at, way, 5), colour);
        }
    }

    /// <summary>What burns and bursts: a bar for each with its name, faint where the shot isn't on.</summary>
    private void DrawEffects(CinematicTimeline timeline)
    {
        if (Lanes.HeightOf(CinematicLane.Effects) is not (> 0 and var all) || Lanes.Camera is not { } camera)
            return;
        var (span, top) = (timeline.Shots[camera.Shot], Lanes.TopOf(CinematicLane.Effects));
        var (from, to) = (Lanes.X(span.First), Lanes.X(span.End));
        Shade(from, to, top, all);
        foreach (var bar in Lanes.Bars.Where(b => b.Pick.Lane == CinematicLane.Effects).OrderBy(b => b.Pick == Here))
        {
            var (x, y, width, high) = Lanes.PlaceOf(bar);
            if (x > Size.X || x + width < 0 || camera.Record.Effects?.FirstOrDefault(e => e.Key == bar.Pick.Who) is not { } effect)
                continue;
            var isMissing = effect.On is { } on && Lanes.Cast?.Of(on) is not { IsThere: true };
            var colour = bar.Fault == CinematicFault.Never ? Wrong.Darkened(0.35f) : ShotOutside.EffectColour.Darkened(0.45f);
            var (began, seen) = (Math.Clamp(from, x, x + width), Math.Clamp(to, x, x + width));
            DrawRect(new Rect2(x, y, width, high), colour with { A = 0.35f });
            DrawRect(new Rect2(began, y, Math.Max(0, seen - began), high), colour with { A = isMissing ? 0.45f : 1 });
            DrawRect(new Rect2(x, y, 3, high), ShotOutside.EffectColour);
            // One that plays once has no end to it but its own.
            if (effect.Length is null)
                DrawDashedLine(new Vector2(x + width - 1, y), new Vector2(x + width - 1, y + high), Back, 2, 3);
            var isHere = bar.Pick == Here;
            DrawRect(new Rect2(x, y, width, high).Grow(-0.5f), isHere ? HasFocus() ? Chosen : Chosen.Darkened(0.25f) : Edge, false, isHere ? 2 : 1);
            var left = Math.Max(x, 0) + 7;
            Write(EffectName(effect), new Vector2(left, y + 13), Math.Min(x + width, Size.X) - left - 3, Words, 11);
        }
    }

    /// <summary>A sound that was put in: a bar with its name, filled as high as it's loud, sloping where it comes in and dies away. One that plays once has a broken end.</summary>
    private void DrawSound(CinematicTimeline timeline, CinematicBar bar, Rect2 at)
    {
        if (timeline.Cinematic.Shots[bar.Pick.Shot].Sounds?.ElementAtOrDefault(bar.Pick.At) is not { } sound)
            return;
        var colour = bar.Fault == CinematicFault.Never ? Wrong.Darkened(0.35f) : Sound;
        DrawRect(at, colour with { A = 0.35f });
        var (loud, right, foot) = (at.Size.Y * Math.Clamp(sound.Volume ?? 1, 0, 1), at.End.X, at.End.Y);
        var comes = Math.Min((float)(sound.FadeIn * Lanes.Zoom), at.Size.X);
        var goes = Math.Min((float)(sound.FadeOut * Lanes.Zoom), at.Size.X - comes);
        if (loud >= 1)
        {
            var points = new List<Vector2> { new(at.Position.X, foot) };
            foreach (var point in new[] { new Vector2(at.Position.X + comes, foot - loud), new Vector2(right - goes, foot - loud), new Vector2(right, foot) })
            {
                if (point.DistanceTo(points[^1]) > 0.5f)
                    points.Add(point);
            }
            // As a square where it comes and goes at once.
            if (comes < 1)
                points.Insert(1, new Vector2(at.Position.X, foot - loud));
            if (goes < 1)
                points.Insert(points.Count - 1, new Vector2(right, foot - loud));
            points = [.. points.Where((p, i) => i == 0 || p.DistanceTo(points[i - 1]) > 0.01f)];
            if (points.Count > 2 && Geometry2D.TriangulatePolygon([.. points]).Length > 0)
                DrawColoredPolygon([.. points], colour);
        }
        DrawRect(new Rect2(at.Position, new Vector2(3, at.Size.Y)), Sound.Lightened(0.35f));
        if (sound.Length is null)
            DrawDashedLine(new Vector2(right - 1, at.Position.Y), new Vector2(right - 1, foot), Back, 2, 3);
        DrawRect(at.Grow(-0.5f), Edge, false);
        var left = Math.Max(at.Position.X, 0) + 7;
        Write(SoundName(sound.Sound), new Vector2(left, at.Position.Y + 13), Math.Min(right, Size.X) - left - 3, Words, 11);
    }

    /// <summary>A move that was brought in: a bar with its name and how long it is, a line where the camera waits for it or rests after it, and faint where the shot is over before it.</summary>
    private void DrawMove(ShotKeys camera, ShotMoveMark move, float from, float to)
    {
        if (Lanes.BarOf(CinematicPick.MoveOf(camera.Shot)) is not { } bar)
            return;
        var isHere = CinematicPick.MoveOf(camera.Shot) == Here;
        var isWrong = bar.Fault == CinematicFault.Never;
        var (x, y, width, high) = Lanes.PlaceOf(bar);
        var middle = y + high / 2;
        // It stands still there.
        if (x > from)
            DrawDashedLine(new Vector2(from, middle), new Vector2(x, middle), Camera with { A = 0.45f }, 1, 3);
        if (x + width < to)
            DrawDashedLine(new Vector2(x + width, middle), new Vector2(to, middle), Camera with { A = 0.45f }, 1, 3);
        var colour = isWrong ? Wrong.Darkened(0.35f) : Camera.Darkened(0.5f);
        var seen = Math.Clamp(to, x, x + width);
        DrawRect(new Rect2(seen, y, x + width - seen, high), colour with { A = 0.35f });
        DrawRect(new Rect2(x, y, seen - x, high), colour);
        DrawRect(new Rect2(x, y, 3, high), Camera);
        // One that the shot comes in on part-way has its beginning cut off.
        if (move.Start < 1)
            DrawDashedLine(new Vector2(x + 1, y), new Vector2(x + 1, y + high), Back, 3, 4);
        if (isHere)
            DrawRect(new Rect2(x, y, width, high), Chosen, false, 2);
        var left = Math.Max(x, 0) + 9;
        Write($"{ShotEdits.NameOf(move.Id)}   {(move.Length == 0 ? "can't be read" : CinematicTimeline.Seconds(move.Length))}", new Vector2(left, middle + 5), Math.Min(x + width, Size.X) - left - 4, Words);
    }

    /// <summary>
    /// The cast's rows: their marks, with a line where they walk between two, double where they run, what they do as bars and what they hold. Whoever isn't in the party is faint.
    /// </summary>
    private void DrawCast(CinematicTimeline timeline)
    {
        if (!Lanes.HasCamera)
            return;
        var top = Lanes.TopOf(CinematicLane.Cast);
        if (Lanes.Cast is not { } cast)
        {
            Write("This shot's cast is in its animation", new Vector2(10, top + 13), Size.X - 20, Dim);
            return;
        }
        if (cast.Lanes.Count == 0)
        {
            Write("No one yet: + Someone puts them in where the view looks", new Vector2(10, top + 13), Size.X - 20, Dim);
            return;
        }
        var span = timeline.Shots[cast.Shot];
        var (from, to) = (Lanes.X(span.First), Lanes.X(span.End));
        DrawRect(new Rect2(0, top, Math.Max(0, from), Lanes.HeightOf(CinematicLane.Cast)), Back with { A = 0.6f });
        DrawRect(new Rect2(to, top, Math.Max(0, Size.X - to), Lanes.HeightOf(CinematicLane.Cast)), Back with { A = 0.6f });
        foreach (var row in Lanes.Rows)
            DrawRow(timeline, cast.Lanes[row.At], row, span.First);
    }

    /// <summary>How much of a cue's bar the arrow that says it carries them takes, before its name.</summary>
    private const float CarryWide = 15;

    /// <summary>That a cue carries them: a line under its bar's top for as long as it does, and with room for it, an arrow the way it goes, ahead or back.</summary>
    private void DrawCarry(Rect2 bar, float to, bool isBack, bool isOpen, Color colour)
    {
        var from = Math.Max(bar.Position.X, 0);
        to = Math.Clamp(to, bar.Position.X, bar.End.X);
        DrawLine(new Vector2(bar.Position.X, bar.Position.Y + 2), new Vector2(to, bar.Position.Y + 2), colour, 2);
        if (!isOpen || bar.End.X - from < CarryWide + 4)
            return;
        var y = bar.Position.Y + bar.Size.Y / 2 + 1;
        var (tail, tip) = isBack ? (from + CarryWide, from + 4) : (from + 4, from + CarryWide);
        var back = isBack ? 4.5f : -4.5f;
        DrawLine(new Vector2(tail, y), new Vector2(tip, y), colour, 2);
        DrawColoredPolygon([new Vector2(tip, y), new Vector2(tip + back, y - 4), new Vector2(tip + back, y + 4)], colour);
    }

    private void DrawRow(CinematicTimeline timeline, ShotCastLane lane, CinematicRow row, int first)
    {
        var isChosen = Here is { Lane: CinematicLane.Cast } here && here.Who == row.Who || Also.Contains(row.Who);
        if (isChosen)
            DrawRect(new Rect2(0, row.Y, Size.X, row.High - 1), Chosen with { A = 0.1f });
        DrawLine(new Vector2(0, row.Y + row.High - 0.5f), new Vector2(Size.X, row.Y + row.High - 0.5f), Back);
        var faint = lane.IsThere ? 1 : 0.35f;
        if (!lane.IsThere && row.IsOpen)
            Write($"{CastOf(row.Who)} isn't in this party, so no one's seen there", new Vector2(Math.Max(0, Lanes.X(first)) + 8, row.Y + CinematicLanes.MarksHigh + CinematicLanes.CuesHigh + 11), 400, Dim, 11);
        CinematicBar? Of(ShotCastPart part, int tick) => Lanes.BarOf(new CinematicPick(CinematicLane.Cast, Lanes.Cast!.Shot, tick, row.Who, part));
        foreach (var cue in lane.Cues)
        {
            if (Of(ShotCastPart.Cue, cue.Tick) is not { } bar || !Placed(bar, out var at))
                continue;
            var isNever = cue.Fault is ShotCueFault.Lacks or ShotCueFault.Past;
            var colour = isNever ? Wrong with { A = 0.25f } : Cue with { A = faint };
            // What goes on past its own length is fainter, with a line for each time it begins again.
            var once = cue.Length is > 0 and var length ? Math.Min(at.Size.X, Lanes.X(CinematicLanes.TickOf(timeline, Lanes.Cast!.Shot, cue.Tick + length)) - at.Position.X) : at.Size.X;
            DrawRect(at, colour with { A = colour.A * 0.45f });
            DrawRect(new Rect2(at.Position, new Vector2(once, at.Size.Y)), colour);
            if (cue.Cue.Mode == ShotCueMode.Repeated && once > 3)
            {
                for (var x = at.Position.X + once; x < Math.Min(at.End.X, Size.X); x += once)
                    DrawLine(new Vector2(x, at.Position.Y), new Vector2(x, at.End.Y), Edge, 1);
            }
            if (row.IsOpen)
            {
                var off = Math.Max(0, -at.Position.X) + (cue.Carry is null ? 0 : CarryWide);
                Write((cue.Cue.Request ?? cue.Cue.Animation) is { } id ? cue.Length == 0 ? "" : NameOfAny(id) : "", at.Position + new Vector2(off + 4, 12), at.Size.X - off - 6, isNever ? Wrong.Lightened(0.35f) : Words with { A = 0.85f * faint }, 11);
            }
            // It carries them, for as long as this is.
            if (cue.Carry is { } carry)
                DrawCarry(at, Lanes.X(CinematicLanes.TickOf(timeline, Lanes.Cast!.Shot, carry.To)), carry.Goes < 0, row.IsOpen, Cast with { A = faint });
            // It's cut short, has them miss a mark, or goes on over a walk.
            if (cue.Fault is ShotCueFault.Short or ShotCueFault.Misses)
                DrawRect(new Rect2(at.End.X - 3, at.Position.Y, 3, at.Size.Y), Short);
            else if (cue is { Fault: ShotCueFault.OnTheWay, By: { } by })
            {
                var x = Math.Max(at.Position.X, Lanes.X(CinematicLanes.TickOf(timeline, Lanes.Cast!.Shot, by)));
                DrawRect(new Rect2(x, at.End.Y - 3, Math.Max(3, at.End.X - x), 3), Short);
            }
            DrawEdge(bar, at);
        }
        foreach (var hold in lane.Holds)
        {
            if (!row.IsOpen || Of(ShotCastPart.Hold, hold.Tick) is not { } bar || !Placed(bar, out var at))
                continue;
            if (hold.Hold.Item is { } item)
            {
                DrawRect(at, hold.IsPast ? Wrong with { A = 0.25f } : Held with { A = faint });
                var off = Math.Max(0, -at.Position.X);
                Write(NameOfAny(item), at.Position + new Vector2(off + 4, 11), at.Size.X - off - 6, Words with { A = 0.85f * faint }, 11);
            }
            else
            {
                // Empty-handed from there.
                DrawRect(new Rect2(at.Position, new Vector2(Math.Min(at.Size.X, 6), at.Size.Y)), Held with { A = 0.6f * faint });
            }
            DrawEdge(bar, hold.Hold.Item is null ? new Rect2(at.Position, new Vector2(Math.Min(at.Size.X, 6), at.Size.Y)) : at);
        }
        var y = row.Y + (row.IsOpen ? CinematicLanes.MarksHigh / 2 : CinematicLanes.FoldedHigh / 4 + 0.5f);
        float At(int tick) => Lanes.KeyX(CinematicLanes.TickOf(timeline, Lanes.Cast!.Shot, tick));
        ShotMark? before = null;
        foreach (var mark in lane.Marks.Where(m => m.Key.Position is not null))
        {
            if (before is not null && !mark.Key.Cut)
            {
                // Where something carries them, they walk only before it and after.
                var walks = lane.Walks.Where(w => w.Goal == mark.Tick).ToList();
                if (walks.Count != 1 || walks[0].From > before.Tick || mark.Missed is not null)
                    DrawLine(new Vector2(At(before.Tick), y), new Vector2(At(mark.Tick), y), mark.Missed is null ? Dim with { A = 0.2f * faint } : Short with { A = 0.6f * faint }, 1);
                var (a, b) = (new Vector2(At(before.Tick), y), new Vector2(At(mark.Tick), y));
                foreach (var walk in walks)
                {
                    (a, b) = (new Vector2(At(walk.From), y), new Vector2(At(walk.To), y));
                    var colour = (walk.Fit == ShotPace.Own ? Cast : Short) with { A = faint };
                    if (walk.IsRun && row.IsOpen)
                        foreach (var side in new[] { -2, 2 })
                            DrawLine(a + new Vector2(0, side), b + new Vector2(0, side), colour, 1.5f);
                    else
                        DrawLine(a, b, colour, row.IsOpen ? 3 : 2);
                }
                if (!lane.OnFoot && before.Key.Position != mark.Key.Position)
                {
                    DrawLine(a, b, Cast with { A = 0.8f * faint }, 1.5f);
                }
                else if (walks.Count == 0 && mark.Missed is null)
                {
                    DrawLine(a, b, Dim with { A = 0.2f * faint }, 1);
                }
            }
            before = mark;
        }
        foreach (var mark in lane.Marks)
        {
            if (Of(ShotCastPart.Mark, mark.Tick) is not { } bar || At(mark.Tick) is var x && (x < -20 || x > Size.X + 20))
                continue;
            var isHere = bar.Pick == Here;
            var colour = (mark.IsPast ? Wrong : mark.Missed is not null && !isHere ? Short : isHere ? Chosen : Cast.Lightened(0.3f)) with { A = isHere ? 1 : faint };
            var at = new Vector2(x, y);
            var r = row.IsOpen ? 5.5f : 3.5f;
            // One that only turns them is a ring.
            if (mark.Key.Position is null)
            {
                DrawCircle(at, r, isHere ? Colors.White : Back);
                DrawArc(at, r - 1.5f, 0, Mathf.Tau, 16, colour, 2, true);
                continue;
            }
            var shape = mark.Key.Cut ? ShotKeyWay.Cut : mark.Key.Easing == ShotEasing.None && !lane.OnFoot ? ShotKeyWay.Even : ShotKeyWay.Eased;
            DrawColoredPolygon(KeyShape(at, shape, r + (isHere ? 3 : 1.5f)), isHere ? Colors.White : Back);
            DrawColoredPolygon(KeyShape(at, shape, r), colour);
        }

        bool Placed(CinematicBar bar, out Rect2 at)
        {
            var (x, y, width, high) = Lanes.PlaceOf(bar);
            at = new Rect2(x, y, width, high);
            return high > 0 && x <= Size.X && x + width >= 0;
        }

        void DrawEdge(CinematicBar bar, Rect2 at) => DrawRect(at.Grow(-0.5f), bar.Pick != Here ? Edge : HasFocus() ? Chosen : Chosen.Darkened(0.25f), false, bar.Pick == Here ? 2 : 1);
    }

    /// <summary>A key's mark: a diamond, a square for a cut, and an arrow for one that's come to steadily.</summary>
    internal static Vector2[] KeyShape(Vector2 at, ShotKeyWay way, float r) => way switch
    {
        ShotKeyWay.Cut => [at + new Vector2(-r, -r) * 0.85f, at + new Vector2(r, -r) * 0.85f, at + new Vector2(r, r) * 0.85f, at + new Vector2(-r, r) * 0.85f],
        ShotKeyWay.Even => [at + new Vector2(-r, -r), at + new Vector2(r, 0), at + new Vector2(-r, r)],
        _ => [at + new Vector2(0, -r * 1.15f), at + new Vector2(r * 1.15f, 0), at + new Vector2(0, r * 1.15f), at + new Vector2(-r * 1.15f, 0)],
    };

    private void DrawRuler(CinematicTimeline timeline)
    {
        foreach (var (tick, isMain) in Lanes.Lines())
        {
            var x = Lanes.X(tick);
            DrawLine(new Vector2(x, CinematicLanes.RulerHigh - (isMain ? 8 : 4)), new Vector2(x, CinematicLanes.RulerHigh), tick > timeline.Length ? Edge : Dim);
            if (isMain)
                Write(tick % 60 == 0 ? string.Create(CultureInfo.InvariantCulture, $"{tick / 3600}:{tick / 60 % 60:00}") : string.Create(CultureInfo.InvariantCulture, $"{tick / 3600}:{tick / 60 % 60:00} +{tick % 60}"), new Vector2(x + 3, 12), 80, Dim, 11);
        }
    }

    private void DrawShot(CinematicTimeline timeline, int shot, Rect2 at)
    {
        var isHeld = _drag?.Bar.Pick == new CinematicPick(CinematicLane.Shots, shot);
        DrawRect(at, isHeld ? Shot.Darkened(0.3f) : shot % 2 == 0 ? Shot : Shot.Darkened(0.12f));
        var its = timeline.Cinematic.Shots[shot];
        // What's to be read stays in sight as a long one is scrolled past.
        var isOver = false;
        // It's beside what the shot dissolves in over, if there's room.
        var over = Lanes.X(timeline.Shots[shot].First + timeline.Shots[shot].Dissolve) - at.Position.X is var x && x < at.Size.X - 24 ? x : 0;
        var left = Math.Max(over, Math.Clamp(-at.Position.X, 0, Math.Max(0, at.Size.X - 150)));
        var room = at.Size.X - left;
        if (PictureOf(its) is { } picture)
        {
            var side = Math.Min(at.Size.Y, room);
            DrawTextureRectRegion(picture, new Rect2(at.Position.X + left, at.Position.Y, side, at.Size.Y), new Rect2(0, 0, picture.GetWidth() * side / at.Size.Y, picture.GetHeight()), isHeld ? new Color(1, 1, 1, 0.5f) : Colors.White);
            if (room >= at.Size.Y + 24)
            {
                left += at.Size.Y;
                room -= at.Size.Y;
            }
            else
            {
                isOver = true;
            }
        }
        var number = string.Create(CultureInfo.InvariantCulture, $"{shot + 1}");
        var start = at.Position + new Vector2(left + 5, 0);
        if (room > 12)
        {
            // Over a picture that has all the room there is.
            DrawString(Font, start + new Vector2(1, 17), number, HorizontalAlignment.Left, room - 6, 14, new Color(0, 0, 0, 0.7f));
            DrawString(Font, start + new Vector2(0, 16), number, HorizontalAlignment.Left, room - 6, 14, Colors.White);
        }
        if (room > 60 && !isOver)
        {
            Write(CinematicTimeline.Seconds(its.Length), start + new Vector2(22, 15), room - 32, Dim, 11);
            Write(SaysOf(shot), start + new Vector2(0, 34), room - 10, Words with { A = 0.7f }, 11);
        }
        DrawRect(at.Grow(-0.5f), Edge, false);
    }

    /// <summary>A dissolve: the shot that's going out from under one corner to the other, and the one that's coming in its place.</summary>
    private void DrawDissolve(int shot, Rect2 at)
    {
        var (a, b, c, d) = (at.Position, new Vector2(at.End.X, at.Position.Y), at.End, new Vector2(at.Position.X, at.End.Y));
        var (goes, comes) = (shot % 2 == 1 ? Shot : Shot.Darkened(0.12f), shot % 2 == 0 ? Shot : Shot.Darkened(0.12f));
        if (at.Size.X >= 1)
        {
            DrawColoredPolygon([a, b, d], shot == 0 ? Back : goes.Lightened(0.12f));
            DrawColoredPolygon([b, c, d], comes.Lightened(0.3f));
        }
        DrawLine(d, b, Words, 1.5f, true);
        DrawRect(at.Grow(-0.5f), Words with { A = 0.45f }, false);
        Write(CinematicTimeline.Seconds(Lanes.Timeline!.Shots[shot].Dissolve), a + new Vector2(5, 14), at.Size.X - 8, Words, 11);
    }

    /// <summary>What's pressed where two shots meet, to have the later dissolve in.</summary>
    private void DrawMeet(Vector2 at)
    {
        DrawCircle(at, 7, Back);
        DrawArc(at, 7, 0, Mathf.Tau, 20, Dim, 1, true);
        DrawLine(at + new Vector2(-3.5f, 3.5f), at + new Vector2(3.5f, -3.5f), Words, 1.5f, true);
    }

    private void DrawCaption(CinematicTimeline timeline, CinematicBar bar, Rect2 at)
    {
        var isNever = bar.Fault == CinematicFault.Never;
        DrawRect(at, isNever ? Wrong with { A = 0.13f } : Caption);
        var left = Math.Max(0, -at.Position.X);
        Write(timeline.Cinematic.Shots[bar.Pick.Shot].Captions[bar.Pick.At].Text.Trim(), at.Position + new Vector2(left + 5, 15), at.Size.X - left - 8, isNever ? Wrong.Lightened(0.35f) : Words);
        DrawRect(at.Grow(-0.5f), isNever ? Wrong : Edge, false);
        // What's cut short has as much more as it was to be shown, faint under what comes instead.
        if (bar.Fault is CinematicFault.Cut or CinematicFault.Late)
            DrawRect(new Rect2(bar.Fault == CinematicFault.Cut ? at.End.X - 3 : at.Position.X, at.Position.Y, 3, at.Size.Y), Short);
    }

    private void DrawFade(CinematicTimeline timeline, CinematicBar bar, Rect2 at)
    {
        var fade = timeline.Cinematic.Shots[bar.Pick.Shot].Fades[bar.Pick.At];
        if (bar.Fault == CinematicFault.Never)
        {
            DrawRect(at, Wrong with { A = 0.13f });
            Write(NameOf(fade.Color), at.Position + new Vector2(5, 15), at.Size.X - 8, Wrong.Lightened(0.35f));
            DrawRect(at.Grow(-0.5f), Wrong, false);
            return;
        }
        // The colour that the game has over the picture then: a clear one's is what was showing.
        var over = timeline.At(bar.First)!.Value.Fade;
        var color = Color.Color8(over.R, over.G, over.B);
        DrawRect(at, new Color(1, 1, 1, 0.05f));
        var full = Math.Clamp(Lanes.X(bar.Full), at.Position.X, at.End.X);
        if (full - at.Position.X >= 1)
        {
            var (top, foot) = (at.Position.Y + 1, at.End.Y - 1);
            DrawColoredPolygon(fade.Color == CinematicFadeColor.Clear ? [new Vector2(at.Position.X, top), new Vector2(full, foot), new Vector2(at.Position.X, foot)]
                : [new Vector2(at.Position.X, foot), new Vector2(full, top), new Vector2(full, foot)], color with { A = 0.85f });
        }
        if (fade.Color != CinematicFadeColor.Clear && at.End.X > full)
            DrawRect(new Rect2(full, at.Position.Y + 1, at.End.X - full, at.Size.Y - 2), color with { A = 0.85f });
        DrawLine(new Vector2(full, at.Position.Y), new Vector2(full, at.End.Y), Edge);
        DrawRect(at.Grow(-0.5f), color.Luminance > 0.4f ? Edge : new Color(1, 1, 1, 0.3f), false);
        if (bar.Fault != CinematicFault.None)
            DrawRect(new Rect2(at.End.X - 3, at.Position.Y, 3, at.Size.Y), Short);
    }

    /// <summary>A cut on the music lane: joined where the music goes on through it, and else in two.</summary>
    private void DrawCut(Vector2 at, bool goesOn)
    {
        DrawCircle(at, 6.5f, Back);
        DrawArc(at, 6.5f, 0, Mathf.Tau, 20, goesOn ? Chosen : Dim, 1, true);
        if (goesOn)
            DrawLine(at - new Vector2(4, 0), at + new Vector2(4, 0), Chosen, 2);
        else
            foreach (var side in new[] { -2, 2 })
                DrawLine(at + new Vector2(side, -3), at + new Vector2(side, 3), Dim, 1);
    }

    private Font Font => GetThemeDefaultFont();

    private void Write(string text, Vector2 at, float room, Color colour, int size = Small)
    {
        if (room > 10 && text.Length > 0)
            DrawString(Font, at, text, HorizontalAlignment.Left, room, size, colour);
    }

    /// <summary>The playhead and what something's snapped to, over the rest, so that they move with none of it drawn again.</summary>
    private sealed partial class Over : Control
    {
        private readonly TimelineCanvas _of;

        public Over(TimelineCanvas of) => (_of, MouseFilter) = (of, MouseFilterEnum.Ignore);

        public Over() : this(null!)
        {
        }

        public override void _Draw()
        {
            if (_of._guide is { } guide)
                DrawLine(new Vector2(_of.Lanes.X(guide), 0), new Vector2(_of.Lanes.X(guide), Size.Y), Guide, 1);
            // In the middle of its tick, once that's wide enough to tell.
            var x = _of.Lanes.X(_of._playhead) + (float)Math.Min(_of.Lanes.Zoom / 2, 4);
            DrawLine(new Vector2(x, 6), new Vector2(x, Size.Y), Head, 1);
            DrawColoredPolygon([new Vector2(x - 6, 0), new Vector2(x + 6, 0), new Vector2(x + 6, 6), new Vector2(x, 13), new Vector2(x - 6, 6)], Head);
        }
    }
}
