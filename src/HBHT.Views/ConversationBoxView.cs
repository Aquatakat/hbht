using HBHT.Core;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws a conversation's box (<see cref="DialogueBox"/>) on a <see cref="UiScreen"/>'s canvas, in
/// the game's main font, as <c>DiaMenuSub</c>'s widgets do.
/// </summary>
public partial class ConversationBoxView : Control
{
    // Engine code's literals: the portrait's border (BORG8_PortraitHighlight) and the portrait of a
    // speaker without one (BORG8_PortraitNPCMale1).
    private static readonly RecordId BorderImage = RecordId.Hex(RecordTypes.Image, 0x00DF);
    private static readonly RecordId FallbackPortrait = RecordId.Hex(RecordTypes.Image, 0x0125);

    private readonly PluginSet _plugins;
    private readonly UiImages _images;
    private readonly TextLayout _text;
    private readonly Texture2D? _sheet, _border;

    /// <param name="player">The player's entity, whose portrait its own box shows over choices alone: a new game's leader by default.</param>
    public ConversationBoxView(PluginSet plugins, Func<RecordId?>? player = null)
    {
        _plugins = plugins;
        _images = new UiImages(plugins);
        Name = "Conversation";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        var font = plugins.Get<FontRecord>(RecordId.Decimal(RecordTypes.Font, 0));
        _text = new TextLayout(font);
        _sheet = _images.Get(font.Image);
        _border = _images.Get(BorderImage);
        var border = _border?.GetSize() ?? new Vector2(52, 52);
        Box = new DialogueBox(_text, (int)border.X, (int)border.Y, player ?? (() => plugins.TrySingleton<NewGameRecord>()?.Leader));
    }

    /// <summary>
    /// The box drawn: its own by default, as the editor's script page uses it, and in the game trek's or the cut-scene's
    /// (<see cref="Core.Trek.TrekLoop.Box"/>, <see cref="Core.Scripts.CutScene.Box"/>), which the core lays out and whose
    /// cursor the presses move; this sizes it to the UI screen and draws it.
    /// </summary>
    public DialogueBox Box
    {
        get;
        set
        {
            if (ReferenceEquals(field, value))
                return;
            field = value;
            if (Size.X > 0 && Size.Y > 0)
                value.Resize((int)Size.X, (int)Size.Y);
            QueueRedraw();
        }
    }

    /// <summary>Whether this view steps the box's pulse each tick: its own box's; the game's boxes are stepped by trek and the cut-scene.</summary>
    public bool StepsBox { get; set; } = true;

    /// <summary>Shows a page.</summary>
    public void Show(ScriptPage page)
    {
        Box.Show(page);
        Visible = true;
        QueueRedraw();
    }

    /// <summary>A on the page: <see cref="DialogueBox.Accept"/>, redrawing once it has brought up the choices behind a line that showed alone first.</summary>
    public DialogueAccept Accept(ScriptRunner runner, Action<Action>? press = null)
    {
        var accepted = Box.Accept(runner, press);
        if (accepted == DialogueAccept.ShowedChoices)
            QueueRedraw();
        return accepted;
    }

    /// <summary>Puts the cursor on a choice.</summary>
    public void Point(int choice)
    {
        Box.MoveCursor(choice - Box.Highlight);
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        // The UI screen's canvas is as wide as the window's shape, so the box follows it.
        if (what == NotificationResized)
        {
            Box.Resize((int)Size.X, (int)Size.Y);
            QueueRedraw();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (StepsBox)
            Box.Step();
        // Also once the alpha differs from the one last drawn: the tick a fade out ends, the box is no longer fading, and without
        // a redraw the canvas would keep its last frame, the box faint over the world (and over a battle a conversation began).
        if (Visible && (Box.Fading || Box.Alpha != _drawnAlpha || Box.Layout is { Choices.Count: > 0 }))
            QueueRedraw();
    }

    /// <summary>The alpha the box was last drawn at, 0 when it wasn't.</summary>
    private int _drawnAlpha;

    public override void _Draw()
    {
        _drawnAlpha = 0;
        if (Box.Layout is not { } layout || !Box.Visible)
            return;
        _drawnAlpha = Box.Alpha;
        // The fade is the whole box's, its panel, portrait and text alike.
        SelfModulate = new Color(1, 1, 1, Box.Alpha / 255f);
        _images.DrawPanel(this, layout.Panel);
        if (_border is not null)
            DrawTexture(_border, new Vector2(layout.BorderX, layout.BorderY));
        if (_images.Get(PortraitOf(layout.Speaker)) is { } portrait)
            DrawTexture(portrait, new Vector2(layout.PortraitX, layout.PortraitY));

        if (layout.Line is { } line)
            Print(line, DialogueBox.LineColor);
        for (var i = 0; i < layout.Choices.Count; i++)
            Print(layout.Choices[i], i == layout.Highlight ? Box.HighlightNow : DialogueBox.ChoiceColor);
    }

    private void Print(TextBlock block, Rgba color)
    {
        if (_sheet is null)
            return;
        foreach (var glyph in _text.Print(block.Text, block.X, block.Y, block.Bounds, color).Glyphs)
        {
            DrawTextureRectRegion(_sheet, new Rect2(glyph.X, glyph.Y, glyph.Width, glyph.Height),
                new Rect2(glyph.SourceX, glyph.SourceY, glyph.Width, glyph.Height), UiPainter.Color8(glyph.Color));
        }
    }

    /// <summary>A speaker's portrait, or the code's fallback for one without.</summary>
    private RecordId PortraitOf(RecordId? speaker) =>
        speaker is { } id && _plugins.TryGet<DbRecord>(id)?.Portrait is { } portrait ? portrait : FallbackPortrait;
}
