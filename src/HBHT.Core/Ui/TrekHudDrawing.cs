using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>What trek's HUD draws of its rules (<see cref="TrekHud"/>), a view's: the sundial, the party's portraits sliding, and the minimap, or else the compass under an outdoor sky.</summary>
public sealed class TrekHudDrawing(GameState game, TrekHud hud)
{
    private readonly FrameGate _frame = new(Cadence.FrameTicks);
    private int _ticks;

    public PartyPortraits Portraits { get; } = new();

    // A minimap's pieces are centred by their images' sizes.
    public MinimapDrawing Minimap { get; } = new(hud.Minimap, game.Plugins.ImageSize);

    /// <summary>Brings it up to the HUD's tick: once a frame, the minimap steps and the portraits slide.</summary>
    public void CatchUp()
    {
        for (; _ticks < hud.Ticks; _ticks++)
        {
            if (!_frame.Tick())
                continue;
            Portraits.Shown = hud.Raised;
            Minimap.StepFrame(hud.Raised);
            Portraits.StepFrame();
        }
    }

    /// <summary>
    /// What the HUD draws on a screen of <paramref name="width"/> × <paramref name="height"/>, at <paramref name="brightness"/>
    /// (the scene's fade): the sundial, the portraits, and the minimap or, under an outdoor sky,
    /// the compass for the camera looking along <paramref name="look"/>. On a screen other than 320 × 240, each keeps its
    /// place from the bottom and from its side, the sundial the left and the compass or minimap the right, and the
    /// portraits stay centred.
    /// </summary>
    public IEnumerable<HudSprite> Draw(Vector2 look, float brightness, int width = UiFrame.Width, int height = UiFrame.Height)
    {
        var portraits = game.Party.Slots.Select(m => m is null ? null : game.Plugins.TryGet<EntityRecord>(m.Entity)?.Portrait).ToList();
        var corner = Minimap.Showing ? Minimap.Draw(brightness) : hud.Outdoors ? Compass.Draw(look, brightness) : [];
        var down = height - UiFrame.Height;
        return Shift(Sundial.Draw(game.Clock, brightness, hud.SunAndMoon), 0, down)
            .Concat(Shift(Portraits.Draw(portraits, brightness), (width - UiFrame.Width) / 2, down))
            .Concat(Shift(corner, width - UiFrame.Width, down));
    }

    /// <summary>The camera's look across the ground, as the compass takes it: its x and z, made a unit, or north when it looks straight up or down.</summary>
    public static Vector2 FlatLook(Vector3 look)
    {
        var flat = new Vector2(look.X, look.Z);
        return flat.LengthSquared() < 1e-6f ? new Vector2(0, -1) : Vector2.Normalize(flat);
    }

    private static IEnumerable<HudSprite> Shift(IEnumerable<HudSprite> sprites, int x, int y) => sprites.Select(s => s with
    {
        X = s.X + x,
        Y = s.Y + y,
        Clip = s.Clip is { } c ? new ScreenRect(c.Left + x, c.Top + y, c.Right + x, c.Bottom + y) : null,
    });
}
