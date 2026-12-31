using System.Runtime.CompilerServices;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>A font's layout and what its characters are drawn with, to print with.</summary>
public sealed class UiFont
{
    // One of the two for each of the layout's faces, or neither for a sheet whose picture isn't there.
    private readonly (Texture2D? Sheet, OutlineGlyphs? Outline)[] _faces;

    internal UiFont(TextLayout layout, UiImages images, Func<FontFace, OutlineGlyphs> outline)
    {
        Layout = layout;
        _faces = [.. layout.Faces.Select(f => f.Sheet is { } sheet ? (images.Get(sheet.Image), null) : ((Texture2D?)null, outline(f)))];
    }

    public TextLayout Layout { get; }

    internal (Texture2D? Sheet, OutlineGlyphs? Outline) Face(int face) => _faces[face];

    public int LineHeight => Layout.LineHeight();

    public int Width(string text) => Layout.Width(text);
}

/// <summary>
/// The menus' widget kit, drawn immediately on a <see cref="UiCanvas"/> in the <see cref="UiScreen"/>'s pixels: text
/// in any font, UI images whole, scaled, cut out or in nine slices, boxes drawn without one, the original's parchment popup,
/// and scrolling lists with a cursor and arrows. Views call it from <c>_Draw</c>.
/// </summary>
/// <remarks>
/// There's one for a plugin set (<see cref="For"/>), which every view of it shares on whatever screen it's on, so each font and image is
/// decoded once. A set never changes once it's loaded, so one that's loaded again, as at each edit in the editor, has a painter of its
/// own, and the last one's goes with its set. It keeps nothing of what's being drawn, which is the canvas's.
/// </remarks>
public sealed class UiPainter
{
    /// <summary>The colour of the arrows beside a list's title (<c>COLOR_OFFWHITE</c>).</summary>
    public static readonly Rgba ArrowColor = new(225, 225, 225, 255);

    private static readonly ConditionalWeakTable<PluginSet, UiPainter> Made = [];

    private readonly PluginSet _plugins;
    private readonly Dictionary<(RecordId Id, float Scale), UiFont> _fonts = [];
    // By its font, for every scale of that.
    private readonly Dictionary<RecordId, OutlineGlyphs> _outlines = [];
    private readonly List<SlicePiece> _slices = [];

    private UiPainter(PluginSet plugins)
    {
        _plugins = plugins;
        Images = new UiImages(plugins);
    }

    /// <summary>The one that draws a plugin set's.</summary>
    public static UiPainter For(PluginSet plugins) => Made.GetValue(plugins, static p => new UiPainter(p));

    public UiImages Images { get; }

    /// <summary>The main font, and the slim one the lists and details use (<c>SlimFont</c>), which the game record names (<see cref="GameRecord"/>).</summary>
    public UiFont Main => field ??= Font(_plugins.Singleton<GameRecord>().MainFont);

    public UiFont Slim => field ??= Font(_plugins.Singleton<GameRecord>().SlimFont);

    /// <summary>Whether the plugins have the fonts to draw with, which a set the editor has open may not.</summary>
    public static bool HasFonts(PluginSet plugins) => plugins.TrySingleton<GameRecord>() is { } game
        && plugins.Faces(game.MainFont).Count > 0 && plugins.Faces(game.SlimFont).Count > 0;

    /// <summary>A font, by its record, and how many times that's size it is.</summary>
    public UiFont Font(RecordId id, float scale = 1)
    {
        if (!_fonts.TryGetValue((id, scale), out var font))
            _fonts[(id, scale)] = font = new UiFont(TextLayout.Of(_plugins, id, scale), Images, GlyphsOf);
        return font;
    }

    private OutlineGlyphs GlyphsOf(FontFace face) => _outlines.TryGetValue(face.Record.Id, out var glyphs) ? glyphs : _outlines[face.Record.Id] = new OutlineGlyphs(face);

    /// <summary>
    /// Prints text from (x, y), wrapping at <paramref name="bounds"/>' right edge and drawing only
    /// what's inside them, and returns how tall it is (<c>WidgetClipText</c>).
    /// </summary>
    /// <param name="clip">A box the glyphs are cut to besides, which doesn't move the wrap, as a widget group's is.</param>
    public int Text(UiCanvas canvas, UiFont font, string text, int x, int y, ScreenRect bounds, Rgba color, Rect2? clip = null)
    {
        var run = font.Layout.Print(text, x, y, bounds, color);
        Text(canvas, font, run, 0, 0, color, clip);
        return run.Height;
    }

    /// <summary>Prints text that's been laid out already, from (x, y) and in a colour, but for the characters that have their own.</summary>
    /// <param name="isPlain">Whether those are in the colour too, as in a shadow.</param>
    public void Text(UiCanvas canvas, UiFont font, TextRun run, int x, int y, Rgba color, Rect2? clip = null, bool isPlain = false)
    {
        for (var i = 0; i < run.Glyphs.Count; i++)
        {
            var glyph = run.Glyphs[i];
            glyph = glyph with { X = glyph.X + x, Y = glyph.Y + y, Color = glyph.HasOwnColor && !isPlain ? glyph.Color with { A = color.A } : color };
            var (sheet, outline) = font.Face(glyph.Face);
            if (outline is not null)
                Outline(canvas, font.Layout.Faces[glyph.Face], outline, glyph, clip);
            else if (sheet is not null && font.Layout.Faces[glyph.Face] is { Scale: not 1 } scaled)
                Enlarged(canvas, scaled, sheet, glyph, clip);
            else if (sheet is not null)
            {
                var shift = glyph.Shift != 0 && canvas.IsNative ? glyph.Shift : 0;
                DrawCut(canvas, sheet, new Rect2(glyph.X + shift, glyph.Y, glyph.Width, glyph.Height),
                    new Rect2(glyph.SourceX, glyph.SourceY, glyph.Width, glyph.Height), clip, canvas.Tint(glyph.Color), sampled: false);
            }
        }
    }

    /// <summary>A sheet's glyph at another size than its own: the whole of it from the pen, cut only on a side where the layout cut its place.</summary>
    private static void Enlarged(UiCanvas canvas, FontFace face, Texture2D texture, in PlacedGlyph glyph, Rect2? clip)
    {
        var sheet = face.Sheet!;
        var texels = new Rect2(glyph.Glyph / sheet.Rows * sheet.CellWidth, glyph.Glyph % sheet.Rows * sheet.CellHeight, sheet.Widths[glyph.Glyph], sheet.CellHeight);
        var pen = new Vector2(glyph.X - glyph.SourceX + (canvas.IsNative ? glyph.Shift : 0), glyph.Y - glyph.SourceY);
        var whole = new Rect2(pen, texels.Size * face.Scale);
        if (Shown(face, glyph, whole, clip) is { } shown)
            texture.DrawRectRegion(canvas.Item, shown, new Rect2(texels.Position + (shown.Position - whole.Position) / face.Scale, shown.Size / face.Scale), canvas.Tint(glyph.Color));
    }

    /// <summary>What shows of a glyph that takes up a rectangle: all of it, but for what the layout cut off its place, and what a clip does. Null for nothing.</summary>
    private static Rect2? Shown(FontFace face, in PlacedGlyph glyph, Rect2 whole, Rect2? clip)
    {
        float left = whole.Position.X, top = whole.Position.Y, right = whole.End.X, bottom = whole.End.Y;
        if (glyph.SourceX > 0)
            left = Math.Max(left, glyph.X);
        if (glyph.SourceY > 0)
            top = Math.Max(top, glyph.Y);
        if (glyph.SourceX + glyph.Width < face.WidthOf(glyph.Glyph))
            right = Math.Min(right, glyph.X + glyph.Width);
        if (glyph.SourceY + glyph.Height < face.Height)
            bottom = Math.Min(bottom, glyph.Y + glyph.Height);
        if (clip is { } box)
            (left, top, right, bottom) = (Math.Max(left, box.Position.X), Math.Max(top, box.Position.Y), Math.Min(right, box.End.X), Math.Min(bottom, box.End.Y));
        return left < right && top < bottom ? new Rect2(left, top, right - left, bottom - top) : null;
    }

    /// <summary>
    /// An outline's glyph where the layout has it, pixel for pixel: at the menus' pixels, or at the screen's own at its size there and on a whole one of those, so that it's sharp on either.
    /// Its ink may lean out of its place, as an italic's does, and is cut only on a side where the layout cut that.
    /// </summary>
    private static void Outline(UiCanvas canvas, FontFace face, OutlineGlyphs glyphs, in PlacedGlyph glyph, Rect2? clip)
    {
        var pen = new Vector2(glyph.X - glyph.SourceX, glyph.Y - glyph.SourceY + face.Baseline);
        GlyphInk ink;
        var drawn = Vector2.One;
        if (canvas.IsNative)
        {
            ink = glyphs.At(canvas.Scale, face.Scale, glyph.Glyph, out drawn);
            pen = canvas.OnPixel(pen + new Vector2(glyph.Shift, 0));
        }
        else
            ink = glyphs.AtMenus(face.Scale, glyph.Glyph, out drawn);
        if (!ink.Texture.IsValid)
            return;
        var whole = new Rect2(pen + ink.Offset / drawn, ink.Source.Size / drawn);
        if (Shown(face, glyph, whole, clip) is not { } shown)
            return;
        RenderingServer.CanvasItemAddTextureRectRegion(canvas.Item, shown, ink.Texture, new Rect2(ink.Source.Position + (shown.Position - whole.Position) * drawn, shown.Size * drawn), canvas.Tint(glyph.Color));
    }

    /// <summary>
    /// A box drawn by its style, without a picture (docs/systems/ui.md#boxes): over <paramref name="rect"/>, its feather past that by
    /// <paramref name="feather"/> in place of the style's.
    /// </summary>
    /// <param name="alpha">How opaque it is, from 0 to 1, times the canvas's own opacity.</param>
    /// <param name="clip">A box it's cut to, its feather and all.</param>
    public void Box(UiCanvas canvas, BoxStyle style, Rect2 rect, BoxSides feather, float alpha = 1, Rect2? clip = null)
    {
        if (rect.Size.X > 0 && rect.Size.Y > 0)
            canvas.Box(style, rect, feather, alpha * canvas.Opacity, clip);
    }

    /// <inheritdoc cref="Box(UiCanvas, BoxStyle, Rect2, BoxSides, float, Rect2?)"/>
    public void Box(UiCanvas canvas, BoxStyle style, Rect2 rect, float alpha = 1, Rect2? clip = null) => Box(canvas, style, rect, style.Feather ?? default, alpha, clip);

    /// <summary>The original's feathered black box, as its popups are drawn, at an alpha.</summary>
    public void Panel(UiCanvas canvas, FeatheredPanel panel, float alpha = 1)
    {
        var b = panel.Band;
        Box(canvas, BoxStyle.Popup, new Rect2(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top), new BoxSides(panel.Left, panel.Top, panel.Right, panel.Bottom), alpha);
    }

    /// <summary>A box drawn from an image cut in nine (docs/systems/ui.md#boxes), times a colour.</summary>
    /// <param name="scale">How many of the canvas's units a pixel of the image is, on a menu whose units are finer.</param>
    public void Slices(UiCanvas canvas, NineSlice slices, Rect2 rect, Rgba? color = null, Rect2? clip = null, float scale = 1)
    {
        if (Images.Get(slices.Image) is not { } texture)
            return;
        var size = (Vector2I)texture.GetSize();
        slices.Lay(size.X, size.Y, rect.Position.X / scale, rect.Position.Y / scale, rect.End.X / scale, rect.End.Y / scale, _slices);
        var tint = color is { } c ? canvas.Tint(c) : White(canvas);
        foreach (var p in _slices)
            DrawCut(canvas, texture, new Rect2(p.X * scale, p.Y * scale, p.Width * scale, p.Height * scale), new Rect2(p.SourceX, p.SourceY, p.SourceWidth, p.SourceHeight), clip, tint, sampled: false);
    }

    /// <summary>
    /// A message box at the centre of a screen of the size (<c>TextPopup_New</c>): a feathered black box
    /// <paramref name="width"/> + 8 across and <paramref name="height"/> down, with the text 4 in, in the
    /// main font.
    /// </summary>
    public void MessageBox(UiCanvas canvas, Vector2I screen, string text, int width, int height, Rgba color)
    {
        var x0 = (screen.X - width) / 2;
        var y0 = (screen.Y - height) / 2;
        Panel(canvas, FeatheredPanel.Around(new ScreenRect(x0, y0, x0 + width + 8, y0 + height)));
        Text(canvas, Main, text, x0 + 4, y0 + 4, new ScreenRect(x0 + 4, y0, x0 + 4 + width, y0 + height + 4), color);
    }

    /// <summary>
    /// A message fitted to its text (<c>TextBox_Centered</c>): as wide as the text up to
    /// <paramref name="wrap"/>, wrapping there, and as tall as it wraps plus 5, with
    /// <paramref name="extraWidth"/> and <paramref name="extraHeight"/> more.
    /// </summary>
    public void Message(UiCanvas canvas, Vector2I screen, string text, int wrap, Rgba color, int extraWidth = 0, int extraHeight = 0)
    {
        var width = Math.Min(Main.Width(text), wrap);
        MessageBox(canvas, screen, text, width + extraWidth, Main.Layout.Height(text, 0, width) + 5 + extraHeight, color);
    }

    /// <summary>
    /// A menu's message: fitted to its text and off-white, or in a box of its own size and white (<see cref="MenuMessage.Box"/>);
    /// a crafting popup's result has 16 more across and 5 more down (<c>WidgetCrafting::TextPopup</c>).
    /// </summary>
    public void Message(UiCanvas canvas, Vector2I screen, MenuMessage message)
    {
        if (message.Box is { } box)
            MessageBox(canvas, screen, message.Text, box.Width, box.Height, MenuMessage.White);
        else
            Message(canvas, screen, message.Text, MenuMessage.MaxWidth, MenuMessage.Color, message.FromCrafting ? 16 : 0, message.FromCrafting ? 5 : 0);
    }

    /// <summary>A menu's question over choices, with the cursor's option in <paramref name="cursor"/>.</summary>
    public void Choice(UiCanvas canvas, Vector2I screen, MenuChoice choice, Rgba cursor) =>
        Choice(canvas, screen, choice.Text, choice.Width, choice.Gap, choice.Color, choice.ChoiceColor, choice.Choices, cursor);

    /// <summary>
    /// The popups a menu has open that are drawn over the screen: its question, an answered one under it as it fades out,
    /// then its message over that.
    /// </summary>
    public void Overlay(UiCanvas canvas, Vector2I screen, MenuOverlay overlay)
    {
        var question = overlay.Question;
        if (question.Leaving is { } leaving)
            Faded(canvas, question.LeavingAlpha, () => Choice(canvas, screen, leaving, overlay.Highlight));
        if (question.Up is { } choice)
            Faded(canvas, question.Alpha, () => Choice(canvas, screen, choice, overlay.Highlight));
        if (overlay.Message is { } message)
        {
            var opacity = canvas.Opacity;
            canvas.Opacity *= (overlay.MessageFade?.Alpha ?? WidgetFade.Opaque) / 255f;
            Message(canvas, screen, message);
            canvas.Opacity = opacity;
        }
    }

    /// <summary>Draws at <paramref name="alpha"/>, out of 255, times the opacity.</summary>
    public void Faded(UiCanvas canvas, int alpha, Action draw)
    {
        var opacity = canvas.Opacity;
        canvas.Opacity *= alpha / 255f;
        draw();
        canvas.Opacity = opacity;
    }

    /// <summary>
    /// A question over choices (<c>WidgetChoiceDia::Update</c>): the question wrapped to
    /// <paramref name="width"/> and its options under it, <paramref name="gap"/> apart, all centred on the
    /// screen on a feathered panel as wide as the popup, with the cursor's option in <paramref name="cursor"/>.
    /// </summary>
    public void Choice(UiCanvas canvas, Vector2I screen, string text, int width, int gap, Rgba textColor, Rgba optionColor,
        MenuList<string> options, Rgba cursor)
    {
        var font = Main;
        var (left, top, right, choicesTop) = ChoiceLayout(screen, text, width, gap, options.Rows.Count);
        var rows = options.Rows;
        var rowHeight = font.LineHeight;
        var bottom = choicesTop + rows.Count * rowHeight;
        Panel(canvas, FeatheredPanel.Around(new ScreenRect(left, top, right, bottom)));
        Text(canvas, font, text, left, top, new ScreenRect(left, top, right, choicesTop), textColor);
        for (var i = 0; i < rows.Count; i++)
        {
            Text(canvas, font, rows[i], left - 1, choicesTop + i * rowHeight, new ScreenRect(left - 1, choicesTop, right + 1, bottom),
                i == options.Cursor ? cursor : optionColor);
        }
    }

    /// <summary>The choice of a question under a point on the screen it's centred on, as <see cref="Choice(UiCanvas, Vector2I, MenuChoice, Rgba)"/> draws it.</summary>
    public int? ChoiceAt(Vector2I screen, MenuChoice choice, Vector2 at)
    {
        var (left, _, right, choicesTop) = ChoiceLayout(screen, choice.Text, choice.Width, choice.Gap, choice.Choices.Rows.Count);
        var row = (int)Math.Floor((at.Y - choicesTop) / Main.LineHeight);
        return at.X >= left && at.X < right && row >= 0 && row < choice.Choices.Rows.Count ? row : null;
    }

    /// <summary>A question's sides, its top and its choices' top, all centred on the screen.</summary>
    private (int Left, int Top, int Right, int ChoicesTop) ChoiceLayout(Vector2I screen, string text, int width, int gap, int choices)
    {
        var half = width / 2;
        var centre = new Vector2I(screen.X / 2, screen.Y / 2);
        var (left, right) = (centre.X - half, centre.X + half);
        var textHeight = Main.Layout.Height(text, left, right);
        var top = centre.Y - (choices * Main.LineHeight + textHeight + gap) / 2;
        return (left, top, right, top + textHeight + gap);
    }

    /// <summary>Prints one line unbounded but by the screen, and cut to <paramref name="clip"/> if there's one.</summary>
    public int Text(UiCanvas canvas, UiFont font, string text, int x, int y, Rgba color, Rect2? clip = null) =>
        Text(canvas, font, text, x, y, new ScreenRect(-4096, -4096, 4096, 4096), color, clip);

    /// <summary>An image's size, or 0 × 0 if no plugin has it.</summary>
    public Vector2I Size(RecordId image) => Images.Get(image) is { } texture ? (Vector2I)texture.GetSize() : Vector2I.Zero;

    /// <summary>
    /// Draws an image at (x, y), at its own size or scaled to <paramref name="size"/>, as a texture
    /// rectangle times a colour (<c>WidgetBorg8</c>). Scaled images are filtered, as the console's are.
    /// </summary>
    /// <param name="mirror">Draws it flipped left to right.</param>
    /// <param name="clip">A box it's cut to, cropped rather than squeezed; not with <paramref name="mirror"/>.</param>
    /// <param name="scale">How many of the canvas's units an image's pixel is at its own size, on a menu whose units are finer: it's sampled as it is where they're the same.</param>
    public void Image(UiCanvas canvas, RecordId image, int x, int y, Vector2I? size = null, Rgba? color = null, bool mirror = false,
        Rect2? clip = null, float scale = 1)
    {
        if (Images.Get(image) is not { } texture)
            return;
        var drawn = size ?? (Vector2I)texture.GetSize();
        var tint = color is { } c ? canvas.Tint(c) : White(canvas);
        if (clip is not null && !mirror)
        {
            DrawCut(canvas, texture, new Rect2(x, y, drawn), new Rect2(Vector2.Zero, texture.GetSize()), clip, tint, scale: scale);
            return;
        }
        // A rectangle of negative width draws its texture flipped, in the same place.
        var rect = new Rect2(x, y, mirror ? -drawn.X : drawn.X, drawn.Y);
        texture.DrawRectRegion(canvas.Item, rect, Sampled(new Rect2(Vector2.Zero, texture.GetSize()), (Vector2)drawn / scale), tint);
    }

    /// <summary>
    /// An image scaled over a rectangle as <see cref="Image"/> has it, times a colour, its corners rounded and its edges faded by a style that says so (docs/systems/ui.md#boxes).
    /// </summary>
    /// <param name="clip">A box it's cut to, which leaves its corners and its fade where they are.</param>
    /// <param name="scale">As <see cref="Image"/> has it.</param>
    /// <param name="turn">How far it's turned about its middle, in degrees clockwise.</param>
    public void Picture(UiCanvas canvas, PictureStyle? style, RecordId image, Rect2 rect, Rgba color, Rect2? clip = null, float scale = 1, float turn = 0)
    {
        if (Images.Get(image) is not { } texture || !rect.HasArea() || color.A == 0)
            return;
        if (turn % 360 != 0)
        {
            // Turned, it's cut by its canvas item, as its own edges aren't the cut's.
            canvas.SetTransform(rect.GetCenter(), Mathf.DegToRad(turn % 360));
            canvas.Cut(clip);
            Picture(canvas, style, image, new Rect2(-rect.Size / 2, rect.Size), color, scale: scale);
            canvas.Cut(null);
            canvas.SetTransform(Vector2.Zero);
            return;
        }
        if (style is not { HasEdges: true })
        {
            DrawCut(canvas, texture, rect, new Rect2(Vector2.Zero, texture.GetSize()), clip, canvas.Tint(color), scale: scale);
            return;
        }
        // A pixel more on every side, as a box has, for an edge that ends inside one: the shader cuts it off where the picture ends.
        var texels = texture.GetSize() / rect.Size;
        DrawCut(canvas.Picture(style, rect), texture, rect.Grow(1), new Rect2(-texels, texture.GetSize() + 2 * texels), clip, canvas.Tint(color), scale: scale);
    }

    /// <summary>A whole texture stretched over a rectangle, filtered as the console's are, and cut to a clip if there's one.</summary>
    public void Texture(UiCanvas canvas, Texture2D texture, Rect2 rect, Rect2? clip = null) =>
        DrawCut(canvas, texture, rect, new Rect2(Vector2.Zero, texture.GetSize()), clip, White(canvas));

    /// <summary>
    /// Draws a texture's source rectangle over a rectangle, cut to a clip: what's outside it is cropped off, the
    /// texels left where they were.
    /// </summary>
    /// <param name="sampled">Whether to sample a scaled image as the RDP does (<see cref="Sampled"/>); glyphs are drawn 1:1.</param>
    private static void DrawCut(UiCanvas canvas, Texture2D texture, Rect2 rect, Rect2 source, Rect2? clip, Color color, bool sampled = true, float scale = 1) =>
        DrawCut(canvas.Item, texture, rect, source, clip, color, sampled, scale);

    private static void DrawCut(Rid item, Texture2D texture, Rect2 rect, Rect2 source, Rect2? clip, Color color, bool sampled = true, float scale = 1)
    {
        if (clip is { } box)
        {
            var cut = rect.Intersection(new Rect2(box.Position, box.Size));
            if (cut.Size.X <= 0 || cut.Size.Y <= 0)
                return;
            var texels = source.Size / rect.Size;
            source = new Rect2(source.Position + (cut.Position - rect.Position) * texels, cut.Size * texels);
            rect = cut;
        }
        texture.DrawRectRegion(item, rect, sampled ? Sampled(source, rect.Size / scale) : source, color);
    }

    /// <summary>
    /// Draws an image at (x, y) at its own size, with what's painted into it covered by <paramref name="patches"/> of
    /// plain parchment (<see cref="UiImages.Plain"/>), times a colour. A tab beside the one showing is faded by it.
    /// </summary>
    public void Plain(UiCanvas canvas, RecordId image, IReadOnlyList<PlainImage.Patch> patches, int x, int y, Rgba color)
    {
        if (Images.Plain(image, patches) is { } texture)
            texture.DrawRect(canvas.Item, new Rect2(x, y, texture.GetSize()), false, canvas.Tint(color));
    }

    /// <summary>
    /// Draws one of the HUD's images: at its place in quarter pixels, scaled or stretched, times its colour, and cut to
    /// its clip, inclusive, which crops the image rather than squeezing it (<c>WidgetBorg8::Render</c>).
    /// </summary>
    public void Sprite(UiCanvas canvas, HudSprite sprite)
    {
        if (Images.Get(sprite.Image) is not { } texture)
            return;
        var source = new Rect2(Vector2.Zero, texture.GetSize());
        var size = sprite.Size is var (w, h) ? new Vector2(w, h) : source.Size * sprite.Scale;
        var rect = new Rect2(sprite.X, sprite.Y, size);
        if (sprite.Clip is { } c)
        {
            var cut = rect.Intersection(new Rect2(c.Left, c.Top, c.Right - c.Left + 1, c.Bottom - c.Top + 1));
            if (cut.Size.X <= 0 || cut.Size.Y <= 0)
                return;
            var texels = source.Size / size;
            source = new Rect2((cut.Position - rect.Position) * texels, cut.Size * texels);
            rect = cut;
        }
        texture.DrawRectRegion(canvas.Item, rect, Sampled(source, rect.Size), canvas.Tint(sprite.Color));
    }

    /// <summary>
    /// Where to read a source rectangle from so that scaling it samples as the RDP does: its first
    /// pixel on the first texel's centre and each next one a step of the scale on, where Godot's
    /// first sample is half a step in.
    /// </summary>
    private static Rect2 Sampled(Rect2 source, Vector2 drawn)
    {
        var step = source.Size / drawn;
        return new Rect2(source.Position + (Vector2.One - step) / 2, source.Size);
    }

    /// <summary>
    /// Draws part of an image: <paramref name="source"/>, in the image's pixels, at (x, y) at its own
    /// size or scaled to <paramref name="size"/>. The journal cuts its parchment's faded edges from the book's image with it.
    /// </summary>
    public void Cut(UiCanvas canvas, RecordId image, Rect2I source, int x, int y, Vector2I? size = null, Rgba? color = null, bool mirror = false)
    {
        if (Images.Get(image) is not { } texture)
            return;
        var drawn = size ?? source.Size;
        texture.DrawRectRegion(canvas.Item, new Rect2(x, y, mirror ? -drawn.X : drawn.X, drawn.Y), Sampled(source, drawn),
            color is { } c ? canvas.Tint(c) : White(canvas));
    }

    /// <summary>
    /// Draws an image cut off at a right edge, as a widget's bounds cut it: the hit points bar is
    /// drawn to the share of hit points left.
    /// </summary>
    public void ImageTo(UiCanvas canvas, RecordId image, int x, int y, Vector2I size, int right, Rgba? color = null)
    {
        if (Images.Get(image) is not { } texture || right <= x)
            return;
        var shown = Math.Min(right - x, size.X);
        var source = texture.GetSize();
        texture.DrawRectRegion(canvas.Item, new Rect2(x, y, shown, size.Y), new Rect2(0, 0, source.X * shown / size.X, source.Y),
            color is { } c ? canvas.Tint(c) : White(canvas));
    }

    /// <summary>
    /// The parchment popup at (x, y), with its shadow 5 to the right and 2 down (<c>WidgetMenuPopup</c>). What falls in the
    /// frame's first columns, which the TV's overscan hid on the console, fades in across them, the user's choice: the details'
    /// parchment starts at the frame's edge, where a wider screen shows the System tab beside it.
    /// </summary>
    public void Parchment(UiCanvas canvas, int x, int y)
    {
        FadedIn(canvas, MenuImages.ParchmentShadow, x + 5, y + 2);
        FadedIn(canvas, MenuImages.Parchment, x, y);
    }

    /// <summary>The columns of the frame a parchment fades in across: the overscan, and the column more the original's clip stops short of.</summary>
    private const int FadeColumns = PauseScroll.Overscan + 1;

    /// <summary>An image at its own size at (x, y), each of its columns in the frame's first <see cref="FadeColumns"/> drawn fainter toward the edge.</summary>
    private void FadedIn(UiCanvas canvas, RecordId image, int x, int y)
    {
        if (Images.Get(image) is not { } texture)
            return;
        var size = (Vector2I)texture.GetSize();
        var faded = Math.Clamp(FadeColumns - x, 0, size.X);
        for (var c = 0; c < faded; c++)
            texture.DrawRectRegion(canvas.Item, new Rect2(x + c, y, 1, size.Y), new Rect2(c, 0, 1, size.Y),
                new Color(1, 1, 1, canvas.Opacity * (x + c + 0.5f) / FadeColumns));
        if (faded < size.X)
            texture.DrawRectRegion(canvas.Item, new Rect2(x + faded, y, size.X - faded, size.Y), new Rect2(faded, 0, size.X - faded, size.Y), White(canvas));
    }

    /// <summary>
    /// Draws a list's rows in view, from (x, y), a row every <paramref name="rowHeight"/>, with the
    /// cursor's row in <paramref name="cursor"/> and the rest in <paramref name="color"/>
    /// (<c>WidgetFastScrollMenu::Update</c>).
    /// </summary>
    /// <param name="draw">Draws a row at its top, in its colour.</param>
    public void List<TRow>(MenuList<TRow> list, ListLayout layout, Rgba color, Rgba cursor, Action<TRow, int, Rgba> draw)
    {
        var last = Math.Min(list.Rows.Count, list.First + list.Visible);
        for (var i = list.First; i < last; i++)
            draw(list.Rows[i], layout.Bounds.Top + (i - list.First) * layout.RowHeight, i == list.Cursor ? cursor : color);
    }

    /// <summary>
    /// The arrows that show a list has rows above or below: up at <paramref name="up"/> and down at
    /// <paramref name="down"/>, each drawn while rows are hidden its way (<c>WidgetScrollArrows</c>).
    /// </summary>
    public void Arrows<TRow>(UiCanvas canvas, MenuList<TRow> list, ListLayout layout)
    {
        if (list.MoreAbove)
            Image(canvas, MenuImages.ScrollUp, layout.UpArrow.X, layout.UpArrow.Y, color: ArrowColor);
        if (list.MoreBelow)
            Image(canvas, MenuImages.ScrollDown, layout.DownArrow.X, layout.DownArrow.Y, color: ArrowColor);
    }

    public static Color Color8(Rgba c) => Color.Color8(c.R, c.G, c.B, c.A);

    private static Color White(UiCanvas canvas) => new(1, 1, 1, canvas.Opacity);
}
