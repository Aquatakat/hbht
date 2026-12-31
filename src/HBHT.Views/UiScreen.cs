using HBHT.Core.Ui;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A low-resolution screen that UI is drawn on and then scaled up to fill this control: the
/// original's 320 × 240, or taller for smaller UI, and as wide as the control's shape. Views that
/// draw UI go in <see cref="Canvas"/>, in its pixels, and lay themselves out by its size.
/// </summary>
/// <remarks>
/// The original draws its UI images pixel for pixel: they're texture rectangles with bilinear
/// filtering on, which at 1:1 samples each texel exactly, and only a scaled image, such as the
/// conversation box's gradient, is filtered. So the canvas filters linearly, as the console does,
/// and the screen is drawn at its own size and scaled up afterwards by <see cref="Filter"/>.
/// <see cref="Lines"/> sets its height: 240 is the original's, and 480 draws everything half the
/// size, with room for twice as much. It's never narrower than 4:3; a narrower control shows it
/// letterboxed.
/// <para>
/// A screen that <see cref="IsNative"/> is laid out by the same lines, and the views on it are none the wiser, but it's drawn at the pixels of what it's shown on
/// (docs/systems/ui.md#a-native-screen).
/// </para>
/// </remarks>
public partial class UiScreen : Control
{
    /// <summary>The original's screen.</summary>
    public const int Width = UiFrame.Width, Height = UiFrame.Height;

    /// <summary>Where the original's frame's top-left sits, centred on a screen of this size (<see cref="UiFrame.Origin"/>).</summary>
    public static Vector2I FrameOrigin(Vector2I size) => new((size.X - Width) / 2, (size.Y - Height) / 2);

    // The canvas is premultiplied: alpha blending into a transparent target leaves colour times alpha.
    private const string ShaderCode = """
        shader_type canvas_item;
        render_mode blend_premul_alpha;

        uniform int mode = 1;
        uniform bool even = false;

        vec4 texel(sampler2D screen, ivec2 at, ivec2 size) {
            return texelFetch(screen, clamp(at, ivec2(0), size - 1), 0);
        }

        // A pixel of what's scaled up: the screen's, or for the video output, which has two for each of those across.
        vec4 pixel(sampler2D screen, ivec2 at, ivec2 size) {
            if (mode == 0) {
                return texel(screen, at, size);
            }
            int column = max(at.x, 0);
            vec4 left = texel(screen, ivec2(column / 2, at.y), size);
            return column % 2 == 0 ? left : (left + texel(screen, ivec2(column / 2 + 1, at.y), size)) * 0.5;
        }

        void fragment() {
            ivec2 size = textureSize(TEXTURE, 0);
            vec2 at = UV * vec2(size) * vec2(mode == 1 ? 2.0 : 1.0, 1.0);
            if (mode == 2) {
                COLOR = texture(TEXTURE, UV);
            } else if (even) {
                // The seam it's nearest, and how much of what's drawn here is beyond it.
                vec2 seam = floor(at + 0.5);
                vec2 beyond = clamp((at - seam) / max(fwidth(at), vec2(0.0001)) + 0.5, 0.0, 1.0);
                ivec2 to = ivec2(seam);
                COLOR = mix(mix(pixel(TEXTURE, to - 1, size), pixel(TEXTURE, to - ivec2(0, 1), size), beyond.x),
                    mix(pixel(TEXTURE, to - ivec2(1, 0), size), pixel(TEXTURE, to, size), beyond.x), beyond.y);
            } else {
                COLOR = pixel(TEXTURE, ivec2(at), size);
            }
        }
        """;

    private static readonly Shader Shader = new() { Code = ShaderCode };

    private readonly SubViewport _viewport = new()
    {
        Size = new Vector2I(Width, Height),
        TransparentBg = true,
        Disable3D = true,
        CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Linear,
        RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
    };

    private readonly ShaderMaterial _material = new() { Shader = Shader };
    private readonly ColorRect _backdrop = new() { Name = "Backdrop", Size = new Vector2(Width, Height), Visible = false, MouseFilter = MouseFilterEnum.Ignore };
    private UiFilter _filter;
    private int _lines = Height;

    public UiScreen()
    {
        Name = "UI screen";
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
        Material = _material;
        Canvas = new Control { Name = "Canvas", Size = new Vector2(Width, Height), MouseFilter = MouseFilterEnum.Ignore };
        Canvas.AddChild(_backdrop);
        _viewport.AddChild(Canvas);
        AddChild(_viewport);
        AddChild(_beyond);
        _beyond.Draw += DrawBeyond;
        Filter = UiFilter.VideoOut;
    }

    /// <summary>What views draw in, in the screen's pixels.</summary>
    public Control Canvas { get; }

    /// <summary>How many pixels tall the screen is.</summary>
    public int Lines
    {
        get => _lines;
        set
        {
            _lines = Math.Max(value, 1);
            Fit();
        }
    }

    /// <summary>The screen's size in the pixels its views lay themselves out by.</summary>
    public Vector2I CanvasSize { get; private set; } = new(Width, Height);

    /// <summary>
    /// Whether it's drawn at the pixels of what it's shown on, rather than at <see cref="Lines"/> and then scaled up. The views' layout is the same, to the word: they draw in the menus' pixels, and
    /// text and boxes come out sharp at any size.
    /// </summary>
    public bool IsNative
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            ShowFilter();
            Fit();
        }
    }

    public UiFilter Filter
    {
        get => _filter;
        set
        {
            _filter = value;
            ShowFilter();
        }
    }

    // A native screen is shown pixel for pixel, so there's nothing to filter.
    private void ShowFilter() => _material.SetShaderParameter("mode", (int)(IsNative ? UiFilter.Pixels : _filter));

    /// <summary>
    /// Whether a pixel at the edge of two of the screen's is some of each, so that at a size that isn't a whole number of times the screen's they're all as wide as one another: off by default, and on
    /// for a preview that's any size, whose letters would be uneven.
    /// </summary>
    public bool IsEven
    {
        get;
        set
        {
            field = value;
            _material.SetShaderParameter("even", value);
        }
    }

    /// <summary>What's drawn behind the UI on the screen, if anything: the editor shows it over a plain colour.</summary>
    public Color Backdrop
    {
        get => _backdrop.Color;
        set
        {
            _backdrop.Color = value;
            _backdrop.Visible = value.A > 0;
        }
    }

    /// <summary>
    /// Where in this control the screen is put instead of as large as fits, which may be larger than the control and partly out of it, for looking closely at some of it, or null. A native screen draws only what's in sight, as
    /// sharp as ever. What's out of this control is for what it's in to cut off.
    /// </summary>
    public Rect2? Placed
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Fit();
            _beyond.QueueRedraw();
        }
    }

    /// <summary>What's drawn over what's behind it past the screen's edges, in a window that's of another shape: nothing, unless a menu has it all of one colour (<see cref="MenuView"/>).</summary>
    public Color Beyond
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            _beyond.Visible = value.A > 0;
            _beyond.QueueRedraw();
        }
    } = Colors.Transparent;

    // On a node of its own, as the screen's own material takes what it draws for the screen's picture.
    private readonly Control _beyond = new() { Name = "Beyond", Visible = false, MouseFilter = MouseFilterEnum.Ignore };

    private void DrawBeyond()
    {
        var rect = ScreenRect;
        foreach (var bar in new Rect2[] { new(0, 0, Size.X, rect.Position.Y), new(0, rect.End.Y, Size.X, Size.Y - rect.End.Y), new(0, rect.Position.Y, rect.Position.X, rect.Size.Y), new(rect.End.X, rect.Position.Y, Size.X - rect.End.X, rect.Size.Y) })
        {
            if (bar.HasArea())
                _beyond.DrawRect(bar, Beyond);
        }
    }

    /// <summary>Where the screen is drawn: as large as fits, centred, unless it's <see cref="Placed"/>.</summary>
    public Rect2 ScreenRect => Placed ?? FittedRect;

    /// <summary>Where the screen is as large as fits, centred.</summary>
    public Rect2 FittedRect
    {
        get
        {
            var canvas = (Vector2)CanvasSize;
            // Its width was rounded to a whole number, which would leave a line of a native screen's fine pixels bare at an edge.
            if (IsNative && canvas.X > NarrowestAt(_lines))
                return new Rect2(Vector2.Zero, Size);
            var scale = Math.Min(Size.X / canvas.X, Size.Y / canvas.Y);
            var size = canvas * scale;
            return new Rect2((Size - size) / 2, size);
        }
    }

    public override void _Notification(int what)
    {
        switch ((long)what)
        {
            case NotificationResized or NotificationEnterTree:
                Fit();
                break;
            // A SubViewport finds what's under the mouse for its motion only once it's told the mouse is in it, as a
            // SubViewportContainer tells its own; without this, hovering never reached the views.
            case NotificationMouseEnter:
                _viewport.Notification((int)Viewport.NotificationVpMouseEnter);
                break;
            case NotificationMouseExit:
                _viewport.Notification((int)Viewport.NotificationVpMouseExit);
                break;
        }
    }

    /// <summary>How wide a 4:3 screen is, as none is narrower.</summary>
    private static int NarrowestAt(int lines) => (int)Math.Round(lines * 4 / 3.0);

    /// <summary>Sizes the screen to <see cref="Lines"/> and this control's shape.</summary>
    private void Fit()
    {
        var minimum = NarrowestAt(_lines);
        var width = Size.Y > 0 ? Math.Max(minimum, (int)Math.Round(_lines * Size.X / Size.Y)) : minimum;
        var size = new Vector2I(width, _lines);
        if (CanvasSize != size)
        {
            CanvasSize = size;
            Canvas.Size = size;
            _backdrop.Size = size;
        }
        // One that's looked at closely has a window's worth of pixels, whatever of it is in that.
        var part = IsNative ? Placed : null;
        var pixels = IsNative ? (Vector2I)((part is null ? ScreenRect.Size : Size) * OnOutput.Scale).Round().Max(Vector2.One) : size;
        var stretches = IsNative && part is null;
        var from = part is { } there ? new Transform2D(0, there.Size / size * OnOutput.Scale, 0, (there.Position * OnOutput.Scale).Round()) : Transform2D.Identity;
        if (_viewport.Size != pixels || _viewport.Size2DOverrideStretch != stretches || stretches && _viewport.Size2DOverride != size || _viewport.CanvasTransform != from)
        {
            var redraw = IsNative || _viewport.Size2DOverrideStretch || _viewport.CanvasTransform != from;
            _viewport.Size = pixels;
            _viewport.Size2DOverride = stretches ? size : Vector2I.Zero;
            _viewport.Size2DOverrideStretch = stretches;
            // Godot has nothing to set it on, and says so, before the viewport is up.
            if (_viewport.CanvasTransform != from)
                _viewport.CanvasTransform = from;
            // What's drawn for one number of pixels isn't sharp at another.
            if (redraw)
                Canvas.PropagateCall(CanvasItem.MethodName.QueueRedraw);
        }
        QueueRedraw();
        _beyond.QueueRedraw();
    }

    /// <summary>From this control to the pixels it's shown on.</summary>
    private Transform2D OnOutput => IsInsideTree() ? GetViewportTransform() * GetGlobalTransform() : Transform2D.Identity;

    /// <summary>
    /// Whether the mouse reaches the views on the screen, its position mapped into the screen's
    /// pixels. Off by default, so the screen doesn't take the mouse from what's under it. What no view takes, a right click
    /// that's Back among them, goes on to the game's unhandled input.
    /// </summary>
    public bool ForwardsMouse
    {
        get => MouseFilter != MouseFilterEnum.Ignore;
        // Pass, not Stop, which would mark every event handled whether a view took it or not.
        set => MouseFilter = value ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouse mouse)
            return;
        var rect = ScreenRect;
        if (rect.Size.X <= 0 || rect.Size.Y <= 0)
            return;
        var copy = (InputEventMouse)mouse.Duplicate();
        copy.Position = (mouse.Position - rect.Position) / rect.Size * (Vector2)CanvasSize;
        copy.GlobalPosition = copy.Position;
        _viewport.PushInput(copy, true);
        if (_viewport.IsInputHandled())
            AcceptEvent();
    }

    /// <summary>
    /// Whether nothing is on it for now, so that it's neither drawn nor shown: for a screen of one menu's, which would otherwise be drawn at the window's size, empty, every frame.
    /// </summary>
    public bool IsResting
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Visible = !value;
            _viewport.RenderTargetUpdateMode = value ? SubViewport.UpdateMode.Disabled : SubViewport.UpdateMode.Always;
        }
    }

    /// <summary>A point in the window, as a mouse event gives it, in the screen's own pixels.</summary>
    public Vector2 ToCanvas(Vector2 windowPoint)
    {
        var local = GetGlobalTransformWithCanvas().AffineInverse() * windowPoint;
        var rect = ScreenRect;
        return rect.Size.X <= 0 || rect.Size.Y <= 0 ? Vector2.Zero : (local - rect.Position) / rect.Size * (Vector2)CanvasSize;
    }

    /// <summary>A point in the screen's own pixels as a point in the window, where a mouse event there would be.</summary>
    public Vector2 ToWindow(Vector2 canvasPoint)
    {
        var rect = ScreenRect;
        return GetGlobalTransformWithCanvas() * (rect.Position + canvasPoint / (Vector2)CanvasSize * rect.Size);
    }

    /// <summary>The screen as it's drawn, in its own pixels, before it's scaled up.</summary>
    public Image Capture() => _viewport.GetTexture().GetImage();

    public override void _Draw()
    {
        var rect = ScreenRect;
        if (IsNative)
        {
            // From a whole pixel, and as large as it was drawn.
            var output = OnOutput;
            var corner = output.AffineInverse() * (output * (Placed is null ? rect.Position : Vector2.Zero)).Round();
            rect = new Rect2(corner, _viewport.Size / output.Scale);
        }
        DrawTextureRect(_viewport.GetTexture(), rect, false);
    }
}
