using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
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
    private static readonly RecordId BorderImage = MenuImages.PortraitBorder;
    private static readonly RecordId FallbackPortrait = MenuImages.NoPortrait;

    private readonly PluginSet _plugins;
    private readonly UiPainter _ui;
    private readonly UiCanvas _on;

    /// <param name="player">The player's entity, whose portrait its own box shows over choices alone: a new game's leader by default.</param>
    public ConversationBoxView(PluginSet plugins, Func<RecordId?>? player = null)
    {
        _plugins = plugins;
        _ui = UiPainter.For(plugins);
        _on = new UiCanvas(this);
        Name = "Conversation";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        var border = _ui.Images.Get(BorderImage)?.GetSize() ?? new Vector2(52, 52);
        Box = new DialogueBox(_ui.Main.Layout, (int)border.X, (int)border.Y, player ?? (() => plugins.TrySingleton<NewGameRecord>()?.Leader));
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
        _on.Opacity = Box.Alpha / 255f;
        _ui.Panel(_on, layout.Panel, _on.Opacity);
        _ui.Image(_on, BorderImage, layout.BorderX, layout.BorderY);
        _ui.Image(_on, PortraitOf(layout.Speaker), layout.PortraitX, layout.PortraitY);

        if (layout.Line is { } line)
            Print(line, DialogueBox.LineColor);
        for (var i = 0; i < layout.Choices.Count; i++)
            Print(layout.Choices[i], i == layout.Highlight ? Box.HighlightNow : DialogueBox.ChoiceColor);
    }

    private void Print(TextBlock block, Rgba color) => _ui.Text(_on, _ui.Main, block.Text, block.X, block.Y, block.Bounds, color);

    /// <summary>A speaker's portrait, or the code's fallback for one without.</summary>
    private RecordId PortraitOf(RecordId? speaker) =>
        speaker is { } id && _plugins.TryGet<DbRecord>(id)?.Portrait is { } portrait ? portrait : FallbackPortrait;
}
