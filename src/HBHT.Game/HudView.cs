using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using Godot;

namespace HBHT.Game;

/// <summary>
/// Draws trek's HUD (<see cref="TrekHud"/>) on a <see cref="UiScreen"/>'s canvas, under trek's popups: the sundial, the
/// party's portraits, and the compass or the minimap, each kept to its corner of the screen. It's drawn as it stands
/// under the pause menu, as the original's is in the frame its menu darkens, and under a backdrop's page.
/// </summary>
public partial class HudView : Control
{
    private readonly UiPainter _ui;
    private readonly UiCanvas _on;

    public HudView(PluginSet plugins)
    {
        _ui = UiPainter.For(plugins);
        _on = new UiCanvas(this);
        Name = "HUD";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Trek, whose HUD this draws.</summary>
    public TrekLoop? Trek
    {
        get;
        set => (field, _drawing) = (value, value is null ? null : new TrekHudDrawing(value.Game, value.Hud));
    }

    private TrekHudDrawing? _drawing;

    public override void _Process(double delta) => _drawing?.CatchUp();

    public override void _Draw()
    {
        if (Trek is not { HudSeen: true } trek)
            return;
        var screen = (Vector2I)Size;
        // At full brightness: the runtime's fade darkens trek's whole UI screen, as the original dims the HUD with the scene.
        foreach (var sprite in _drawing!.Draw(TrekHudDrawing.FlatLook(trek.Camera.Look), 1, screen.X, screen.Y))
            _ui.Sprite(_on, sprite);
    }
}
