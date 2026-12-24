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
        Shot = new(0.27f, 0.31f, 0.38f), Caption = new(0.29f, 0.42f, 0.36f), Music = new(0.38f, 0.31f, 0.46f), Wrong = new(1, 0.45f, 0.4f), Short = new(1, 0.75f, 0.35f), Head = new(1, 0.83f, 0.35f), Guide = new(0.45f, 0.95f, 1);

    private readonly Over _over;
    private Vector2 _pressedAt;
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

    /// <summary>What's chosen, or null.</summary>
    public CinematicPick? Here { get; private set; }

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

    /// <summary>A menu was asked for, at a place on this.</summary>
    public event Action<CinematicHit, Vector2>? MenuWanted;

    /// <summary>It's been scrolled or zoomed.</summary>
    public event Action? Scrolled;

    /// <summary>A key was pressed. Whether there was a use for it.</summary>
    public Func<InputEventKey, bool>? KeyPressed { get; set; }

    /// <summary>Whether something's being dragged.</summary>
    public bool IsDragging => _drag is not null || _isScrubbing;

    /// <summary>Shows a cinematic as it is, or as it would be with what's dragged let go.</summary>
    public void Show(CinematicTimeline timeline, CinematicPick? here)
    {
        Lanes.Show(timeline);
        Here = here;
        CustomMinimumSize = new Vector2(120, Lanes.Height);
        Moved();
    }

    public void Choose(CinematicPick? here)
    {
        Here = here;
        QueueRedraw();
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
        var hit = Lanes.At(press.Position.X, press.Position.Y, Here);
        if (Lanes.CutAt(press.Position.X, press.Position.Y) is { } cut)
        {
            CutPressed?.Invoke(cut);
            return;
        }
        if (hit.Bar is not { } bar)
        {
            // Where there's nothing it's the playhead that's meant.
            if (hit.Lane != CinematicLane.Ruler)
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
            if (held.Pick.Lane == CinematicLane.Music || !CanChange())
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
        MouseDefaultCursorShape = Lanes.CutAt(motion.Position.X, motion.Position.Y) is not null ? CursorShape.PointingHand : over.Part switch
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
        var x = GetLocalMousePosition().X;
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
        if (Lanes.Timeline is not { } timeline || Lanes.At(atPosition.X, atPosition.Y, Here) is not { Bar: { Pick: var pick } bar })
            return "";
        var shot = timeline.Cinematic.Shots[pick.Shot];
        var wrong = pick.Lane is CinematicLane.Captions or CinematicLane.Fades && timeline.Says(pick) is { } says ? $"\n{says}" : "";
        var from = CinematicTimeline.Clock(bar.First);
        return PickList.Wrapped(pick.Lane switch
        {
            CinematicLane.Shots => $"Shot {pick.Shot + 1}, {CinematicTimeline.Seconds(shot.Length)} from {from}\n{SaysOf(pick.Shot)}\n{shot.Shot ?? shot.Scene}\nDrag it to another place among the shots.",
            CinematicLane.Captions => $"“{shot.Captions[pick.At].Text.Trim()}”\n{CinematicTimeline.Seconds(shot.Captions[pick.At].End - shot.Captions[pick.At].Start)} from {from}{wrong}",
            CinematicLane.Fades => $"{NameOf(shot.Fades[pick.At].Color)}, over {CinematicTimeline.Seconds(shot.Fades[pick.At].Length)} from {from}{wrong}",
            CinematicLane.Music when shot.Music is { } music => $"{MusicOf(music)}\nFrom shot {pick.Shot + 1}, {CinematicTimeline.Seconds(bar.End - bar.First)} from {from}. Double-click to pick another.",
            _ => "",
        });
    }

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
            if (bar.Fault == CinematicFault.Never)
            {
                var end = Lanes.X(timeline.Shots[bar.Pick.Shot].End);
                DrawDashedLine(new Vector2(end, y + height / 2), new Vector2(x, y + height / 2), Wrong with { A = 0.6f }, 1, 4);
                DrawLine(new Vector2(end, y), new Vector2(end, y + height), Wrong with { A = 0.6f }, 1);
            }
            if (x > Size.X || x + width < 0)
                continue;
            var at = new Rect2(x, y, width, height);
            switch (bar.Pick.Lane)
            {
                case CinematicLane.Shots:
                    DrawShot(timeline, bar.Pick.Shot, at);
                    break;
                case CinematicLane.Captions:
                    DrawCaption(timeline, bar, at);
                    break;
                case CinematicLane.Fades:
                    DrawFade(timeline, bar, at);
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
        foreach (var cut in Lanes.Cuts())
            DrawCut(new Vector2(Lanes.X(cut.Tick), Lanes.TopOf(CinematicLane.Music) + CinematicLanes.MusicHigh / 2), cut.GoesOn);
        // Where a shot that's held would go.
        if (_drag is { Bar.Pick.Lane: CinematicLane.Shots } drag)
        {
            var gap = drag.Before < timeline.Shots.Count ? timeline.Shots[drag.Before].First : timeline.Shots[^1].End;
            DrawRect(new Rect2(Lanes.X(gap) - 2, Lanes.TopOf(CinematicLane.Shots) - 3, 4, CinematicLanes.ShotHigh + 6), drag.IsChange ? Guide : Dim);
        }
    }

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
        var left = Math.Clamp(-at.Position.X, 0, Math.Max(0, at.Size.X - 150));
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
