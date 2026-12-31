using HBHT.Core.Combat;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>
/// Draws the battle screen (<see cref="CombatGui"/>, laid out by <see cref="CombatScreenLayout"/>) on trek's <see cref="UiScreen"/>, as trek's HUD is drawn: the log box
/// across the foot with the current combatant's portrait and line, the radar, the portraits' frames, the portraits with
/// their skulls, and the HP bars, in the original's order. It's drawn as it stands under the pause menu, as the original's
/// is in the frame its menu darkens. It draws the battle's recording on the tick drawn (<see cref="BattleFrame.Gui"/>, Start Early).
/// </summary>
public partial class CombatGuiView : Control
{
    private readonly PluginSet _plugins;
    private readonly UiPainter _ui;
    private readonly UiCanvas _on;

    public CombatGuiView(PluginSet plugins)
    {
        _plugins = plugins;
        _ui = UiPainter.For(plugins);
        _on = new UiCanvas(this);
        Name = "Battle screen";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>What draws the battle whose screen this draws, from its recording (Start Early).</summary>
    public BattleDrawing? Drawing { get; set; }

    /// <summary>
    /// Where the radar sits: in the screen's bottom right corner, the user's choice, which on a wide screen keeps it clear of
    /// the log box; or in the log box, as the original has it. On a 4:3 screen they're the same.
    /// </summary>
    public RadarAnchor Radar { get; set; } = RadarAnchor.Corner;

    /// <summary>A tick of the battle: a held menu's list goes on with it, and what it shows is drawn.</summary>
    public void Step()
    {
        if (Drawing?.Battle.Menu is { } menu)
            Held(menu);
        QueueRedraw();
    }

    /// <summary>Where a held menu has its rows now, which a pointer over it goes by too.</summary>
    public CombatMenuList Held(CombatMenu menu)
    {
        if (_held?.Menu != menu)
            _held = CombatMenuList.For(menu, _plugins);
        _held.Step();
        return _held;
    }

    private CombatMenuList? _held;

    public override void _Draw()
    {
        if (Drawing?.Frame is not { } tick)
            return;
        var screen = (Vector2I)Size;
        var drawn = CombatScreenLayout.Draw(tick.Gui, Portrait, Radar, screen.X, screen.Y);

        var log = drawn.Log;
        _ui.Panel(_on, log.Panel);
        _ui.Image(_on, CombatScreenLayout.LogBorder, log.BorderX, log.BorderY);
        if (log.Portrait is { } portrait)
            _ui.Image(_on, portrait, log.PortraitX, log.PortraitY);
        _ui.Text(_on, _ui.Main, log.Text.Text, log.Text.X, log.Text.Y, log.Text.Bounds, CombatScreenLayout.LogColor);

        _ui.Sprite(_on, drawn.RadarRing);
        Fill(drawn.RadarDots);
        foreach (var frame in drawn.Frames)
            _ui.Sprite(_on, frame);
        foreach (var image in drawn.Portraits)
            _ui.Sprite(_on, image);
        Fill(drawn.HpBars);

        if (tick.Menu is { } menu)
            DrawMenu(menu, screen);
        if (tick.Aura is { } aura)
            DrawAura(aura, screen);
    }

    /// <summary>
    /// A held menu (<c>CombatMenu.Draw</c>, <c>0x80087E30</c>) at the original frame's centre: the feathered black panel round its list,
    /// each row's icon and its text in the main font, the cursor's row pulsing toward its colour, the scroll arrows; or with nothing to
    /// list, its message.
    /// </summary>
    private void DrawMenu(CombatMenu menu, Vector2I screen)
    {
        if (menu.Empty is { } empty)
        {
            _ui.Message(_on, screen, new MenuMessage(empty));
            return;
        }
        var (ox, oy) = UiFrame.Origin(screen.X, screen.Y);
        var textHeight = _ui.Main.Layout.LineHeight();
        var list = Held(menu);
        var layout = list.Layout();
        _ui.Panel(_on, CombatMenuList.PanelAround(FeatheredPanel.Around(Offset(layout.Panel, ox, oy))));
        var band = Offset(layout.List, ox, oy);
        var cut = Offset(layout.Clip, ox, oy);
        var clip = new Rect2I(cut.Left, cut.Top, cut.Right - cut.Left, cut.Bottom - cut.Top);
        for (var i = 0; i < menu.Rows.Count; i++)
        {
            var row = menu.Rows[i];
            var top = band.Top + layout.RowTops[i] - layout.Scroll;
            if (top + list.Heights[i] <= cut.Top || top >= cut.Bottom)
                continue;
            var color = CombatMenuList.ColorOf(row.Choice);
            if (i == menu.Cursor)
                color = list.CursorColor(color);
            if (row.Icon is { } icon)
                _ui.Image(_on, icon, band.Left, top, clip: clip);
            var x = layout.TextX + ox;
            // Never wrapped, which would run over the next row: a name too long for the panel is cut at its edge.
            _ui.Text(_on, _ui.Main, row.Text, x, top + list.TextTop(textHeight), new ScreenRect(x, cut.Top, x + _ui.Main.Width(row.Text), cut.Bottom), color, clip);
        }
        if (layout.UpArrow > 0 && layout.UpArrowAt(IconSize(CombatMenuList.UpArrow).Y) is var (ux, uy))
            _ui.Image(_on, CombatMenuList.UpArrow, ux + ox, uy + oy, color: new Rgba(255, 255, 255, (byte)layout.UpArrow));
        if (layout.DownArrow > 0 && layout.DownArrowAt is var (dx, dy))
            _ui.Image(_on, CombatMenuList.DownArrow, dx + ox, dy + oy, color: new Rgba(255, 255, 255, (byte)layout.DownArrow));
    }

    private static ScreenRect Offset(ScreenRect r, int x, int y) => new(r.Left + x, r.Top + y, r.Right + x, r.Bottom + y);


    /// <summary>Sense Aura's popup: its lines, white, centred (<see cref="CombatScreenLayout.AuraWrap"/>).</summary>
    private void DrawAura(string aura, Vector2I screen) => _ui.Message(_on, screen, aura, CombatScreenLayout.AuraWrap(aura, _ui.Main.Width), MenuMessage.Color);

    private Vector2I IconSize(RecordId? image) => image is { } id && _ui.Images.Get(id) is { } texture ? (Vector2I)texture.GetSize() : Vector2I.Zero;

    private void Fill(IEnumerable<HudFill> fills)
    {
        foreach (var fill in fills)
            _on.Fill(new Rect2(fill.X, fill.Y, fill.Width, fill.Height), UiPainter.Color8(fill.Color));
    }

    /// <summary>An entity's portrait (<c>Entity.PortraitImage</c>), or none, for the screen's own fallback.</summary>
    private RecordId? Portrait(RecordId entity) => _plugins.TryGet<EntityRecord>(entity)?.Portrait;
}
