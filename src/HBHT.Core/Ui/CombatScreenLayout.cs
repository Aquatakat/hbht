using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>Where the radar sits: in the log box, as the original has it, or in the screen's bottom right corner.</summary>
public enum RadarAnchor
{
    /// <summary>In the log box at the bottom centre, at the original's (274, 199).</summary>
    LogBox,

    /// <summary>The same place from the screen's bottom right corner, which on a wide screen is clear of the box.</summary>
    Corner,
}

/// <summary>A filled rectangle on the UI screen (<c>Screen.FillRect</c>, <c>0x8009CBE8</c>), its colour blended by its alpha.</summary>
public readonly record struct HudFill(int X, int Y, int Width, int Height, Rgba Color);

/// <summary>Where the battle's log box puts its panel, its text, and the portrait with its border, on the UI screen.</summary>
/// <param name="Portrait">The current combatant's portrait, or none before the first turn's line.</param>
public sealed record CombatLogBoxLayout(FeatheredPanel Panel, TextBlock Text, int BorderX, int BorderY, int PortraitX, int PortraitY, RecordId? Portrait);

/// <summary>What the battle screen draws, in order: the log box, the radar's ring and dots, the frames, the portraits and the HP bars.</summary>
public sealed record CombatScreen(
    CombatLogBoxLayout Log,
    HudSprite RadarRing,
    IReadOnlyList<HudFill> RadarDots,
    IReadOnlyList<HudSprite> Frames,
    IReadOnlyList<HudSprite> Portraits,
    IReadOnlyList<HudFill> HpBars);

/// <summary>
/// The frame at a place (<c>CombatGui.CreateBars</c>, <c>0x800864F4</c>), and the portrait's box in it, in the original's 320 × 240 frame:
/// a large one (28 × 26, image <c>0x01C6</c>, its portrait 23 square) or a reserve's small one (14 × 13, <c>0x01C7</c>, 11 × 10).
/// </summary>
public readonly record struct PortraitFrame(bool Large, int FrameX, int FrameY, int X, int Y)
{
    public int FrameWidth => Large ? 28 : 14;
    public int FrameHeight => Large ? 26 : 13;

    /// <summary>Its portrait's size (<c>+0x08</c>, <c>+0x0A</c>).</summary>
    public int Width => Large ? 23 : 11;

    public int Height => Large ? 23 : 10;

    /// <summary>Its image.</summary>
    public RecordId Image => Large ? CombatScreenLayout.LargeFrame : CombatScreenLayout.SmallFrame;

    /// <summary>The columns' frames: the enemies' at x 21 (and a second column of small ones at 35), the party's at 270.</summary>
    private const int EnemyColumn = 21, EnemyColumn2 = 35, PartyColumn = 270;

    /// <summary>The large frames' tops, 28 apart from 18, and the small ones', 12 apart from 130.</summary>
    private const int Top = 18, Pitch = 28, SmallTop = 130, SmallPitch = 12;

    /// <summary>
    /// The frame at <paramref name="place"/>. Its portrait (<c>+0x04</c>, <c>+0x06</c>) is 2 down and 2 in from the side away from the HP
    /// bar's strip in a large one (the party's strip is on the left, the enemies' on the right), and 1 in, in a small one.
    /// </summary>
    public static PortraitFrame At(CombatPlace place)
    {
        if (!place.Reserve)
        {
            var (x, y) = (place.Party ? PartyColumn : EnemyColumn, Top + Pitch * place.Index);
            return new PortraitFrame(true, x, y, x + (place.Party ? 4 : 2), y + 2);
        }
        var small = place.Index - Battle.OnField;
        var (column, row) = small < Battle.OnField ? (EnemyColumn, small) : (EnemyColumn2, small - Battle.OnField);
        return new PortraitFrame(false, column, SmallTop + SmallPitch * row, column + 1, SmallTop + SmallPitch * row + 1);
    }
}

/// <summary>
/// Where the battle screen puts what it says (<see cref="CombatGuiFrame"/>), and how each of it looks: every place, size, ease and colour
/// of it is here, and nothing of the battle's rules reads them. The held menus' are <see cref="CombatMenuList"/>'s. See
/// docs/systems/ui.md's battle screen.
/// </summary>
/// <remarks>
/// It's laid out in the original's 320 × 240 frame, then placed on the screen as the user chose: the enemies' column from the top left
/// corner, the party's from the top right, the log box floating at the bottom centre as the conversation and caption boxes do, and the
/// radar in the log box or in the bottom right corner.
/// </remarks>
public static class CombatScreenLayout
{
    /// <summary>A large frame (28 × 26) and a small one (14 × 13), opaque: a white ring, a black one and grey within.</summary>
    public static readonly RecordId LargeFrame = MenuImages.LargeFrame, SmallFrame = MenuImages.SmallFrame;

    /// <summary>The skull over the dead and fled (40 square, sized to the portrait).</summary>
    public static readonly RecordId SkullImage = MenuImages.Skull;

    /// <summary>A portrait for an entity without one (<c>Entity.PortraitImage</c>, <c>0x8006C2D4</c>).</summary>
    public static readonly RecordId NoPortrait = MenuImages.NoPortrait;

    private static readonly Rgba White = new(255, 255, 255, 255), Black = new(0, 0, 0, 255);

    /// <summary>
    /// What the screen draws on a screen of <paramref name="width"/> × <paramref name="height"/>, in the order it's drawn: the log box, the
    /// radar, the frames, the portraits with their skulls, and the HP bars.
    /// </summary>
    /// <param name="portrait">An entity's portrait, if it has one.</param>
    public static CombatScreen Draw(CombatGuiFrame gui, Func<RecordId, RecordId?> portrait, RadarAnchor radar = RadarAnchor.LogBox,
        int width = UiFrame.Width, int height = UiFrame.Height)
    {
        var right = width - UiFrame.Width;
        var (rx, ry) = (radar == RadarAnchor.LogBox ? right / 2 : right, height - UiFrame.Height);
        int Side(CombatPlace place) => place.Party ? right : 0;
        RecordId Picture(RecordId who) => portrait(who) ?? NoPortrait;

        var portraits = new List<HudSprite>(gui.Portraits.Count);
        var bars = new List<HudFill>(2 * gui.Portraits.Count);
        foreach (var p in gui.Portraits)
        {
            if (p is not { Entity: { } entity, Place: { } place })
                continue;
            var (x, y, w, h) = PortraitAt(p, gui.Ticks);
            portraits.Add(new HudSprite(Picture(entity), x + Side(place), y, 1, White, (w, h)));
            if (p.DownAt is { } down)
                portraits.Add(new HudSprite(SkullImage, x + Side(place), y, 1, White with { A = SkullAlpha(gui.Ticks - down) }, (w, h)));
            if (p.Health is not { } health)
                continue;
            var (back, fill) = HpBar(PortraitFrame.At(place), p.State == PortraitState.Party, health);
            bars.Add(back with { X = back.X + Side(place) });
            bars.Add(fill with { X = fill.X + Side(place) });
        }
        return new CombatScreen(LogBox(gui.Log, gui.LogPortrait is { } who ? Picture(who) : null, width, height),
            RadarRing(rx, ry), RadarDots(gui.Radar, rx, ry), Frames(gui, right), portraits, bars);
    }

    // ---- The frames ----

    /// <summary>The frames' colours (<c>CombatGui.TintAll</c>, <c>0x8008713C</c>), each later one over the earlier.</summary>
    public static readonly Rgba FrameColor = new(0, 0, 0, 200),
        FledColor = new(200, 164, 0, 255),
        AttackCandidateColor = new(0, 200, 0, 150),
        SpellCandidateColor = new(200, 0, 0, 150),
        AttackSelectedColor = new(0, 255, 0, 255),
        SpellSelectedColor = new(255, 0, 0, 255);

    /// <summary>
    /// What a portrait has its frame coloured, or null for nothing: orange for one that fled or that the AI has fleeing, dim green for what
    /// could be attacked, dim red for what a spell could be cast at, and bright green and red for those chosen, each over the one before.
    /// Side doesn't matter: a party member a healing spell could reach is dim red.
    /// </summary>
    public static Rgba? Tint(in CombatPortrait p) =>
        p.Marks.HasFlag(TargetMarks.SpellSelected) ? SpellSelectedColor
        : p.Marks.HasFlag(TargetMarks.AttackSelected) ? AttackSelectedColor
        : p.Marks.HasFlag(TargetMarks.SpellCandidate) ? SpellCandidateColor
        : p.Marks.HasFlag(TargetMarks.AttackCandidate) ? AttackCandidateColor
        : p.Fled || p.Fleeing ? FledColor
        : null;

    /// <summary>Every place's frame, those with no one in them too: the party's, the spares taken, and the enemies'.</summary>
    private static HudSprite[] Frames(CombatGuiFrame gui, int right)
    {
        var (party, spares, enemies) = gui.Places;
        var own = party + spares;
        var frames = new HudSprite[own + enemies];
        for (var i = 0; i < frames.Length; i++)
        {
            var place = i < own ? new CombatPlace(true, i) : new CombatPlace(false, i - own);
            var at = PortraitFrame.At(place);
            frames[i] = new HudSprite(at.Image, at.FrameX + (place.Party ? right : 0), at.FrameY, 1, FrameColor, (at.FrameWidth, at.FrameHeight));
        }
        foreach (var p in gui.Portraits)
        {
            if (p.Place is { } place && Tint(p) is { } tint)
                frames[place.Party ? place.Index : own + place.Index] = frames[place.Party ? place.Index : own + place.Index] with { Color = tint };
        }
        return frames;
    }

    // ---- The portraits ----

    /// <summary>The ticks a portrait takes to slide into its frame, and the skull to fade in (<c>0x800D43E4</c>, 60.0).</summary>
    public const int TweenTicks = 60;

    /// <summary>Where every portrait starts, at its image's size, before it slides into its frame (<c>0x80086464</c>).</summary>
    private const int StartX = 160, StartY = 120, StartSize = 40, SpareSize = 32;

    /// <summary>
    /// Where a portrait with a place is drawn, and how big, at <paramref name="ticks"/> of the screen's: on its way from the screen's middle, or from
    /// wherever it had come to as it was given another place, to its frame (<c>CombatGui.PlaceInBar</c>, <c>0x800869F4</c>). Four tweens of 60
    /// ticks, truncated: x in a straight line, y easing out, and the width and height easing in and out.
    /// </summary>
    public static (int X, int Y, int Width, int Height) PortraitAt(in CombatPortrait p, int ticks)
    {
        var size = p.Spare ? SpareSize : StartSize;
        var (x, y, width, height) = (StartX, StartY, size, size);
        for (var i = 0; i < p.Moves.Count; i++)
        {
            var (place, from) = p.Moves[i];
            var gone = (i + 1 < p.Moves.Count ? p.Moves[i + 1].At : ticks) - from;
            var to = PortraitFrame.At(place);
            x = MenuTween.Value(x, to.X, Math.Clamp((float)gone / TweenTicks, 0, 1));
            y = MenuTween.Value(y, to.Y, MenuTween.EaseOut(gone, TweenTicks));
            var sized = MenuTween.Ease(gone, TweenTicks);
            width = MenuTween.Value(width, to.Width, sized);
            height = MenuTween.Value(height, to.Height, sized);
        }
        return (x, y, width, height);
    }

    /// <summary>The skull's alpha so many ticks after its portrait went down, from nothing (<c>CombatGui.AddSkull</c>, <c>0x800873F0</c>).</summary>
    public static byte SkullAlpha(int ticks) => (byte)MenuTween.Value(0, 255, Math.Clamp((float)ticks / TweenTicks, 0, 1));

    // ---- The HP bars ----

    /// <summary>An HP bar's x from its frame's portrait: the party's 4 left of it, an enemy's 24 right (<c>0x800D43E8</c>).</summary>
    private const int PartyBarOffset = -4, EnemyBarOffset = 24, BarWidth = 3;

    /// <summary>
    /// An HP bar (<c>CombatGui.DrawHpBars</c>, <c>0x80087168</c>), at the frame's place from the first: black, and the fill over it from the
    /// bottom, never under a pixel.
    /// </summary>
    private static (HudFill Back, HudFill Fill) HpBar(PortraitFrame at, bool party, CombatHealth health)
    {
        var left = at.X + (party ? PartyBarOffset : EnemyBarOffset);
        var fill = Math.Max(1, (int)(at.Height * Math.Min(1f, health.Most <= 0 ? 0 : (float)health.Now / health.Most)));
        return (new HudFill(left, at.Y, BarWidth, at.Height, Black),
            new HudFill(left, at.Y + at.Height - fill, BarWidth, fill, HpColor(health.Now, health.Most)));
    }

    /// <summary>
    /// An HP bar's colour (<c>CombatGui.HpColour</c>, <c>0x80085A80</c>): from green at full through (128, 127, 0) at half
    /// to red, with no steps.
    /// </summary>
    public static Rgba HpColor(int hp, int max)
    {
        var u = max <= 0 ? 0 : Math.Min(255, hp * 255 / max);
        return new Rgba((byte)(255 - u), (byte)u, 0, 255);
    }

    // ---- The log box ----

    /// <summary>The log's line's colour.</summary>
    public static readonly Rgba LogColor = new(225, 225, 225, 200);

    /// <summary>The log's portrait's border (<c>BORG8_PortraitHighlight</c>), the conversation box's.</summary>
    public static readonly RecordId LogBorder = MenuImages.PortraitBorder;

    /// <summary>The band's top, and the text's place and bounds (the original's).</summary>
    private const int LogTop = 180, TextLeft = 76, TextTop = 190, TextRight = 241, TextBottom = 230;

    /// <summary>The border's and the portrait's places, the conversation box's: the original's are 6 higher, (20, 174) and (26, 180).</summary>
    private const int BorderX = 20, BorderY = 180, LogPortraitX = 26, LogPortraitY = 186;

    /// <summary>How far the band fades out above it, as the conversation box does (<c>DiaMenuSub</c>: its gradient's image, 16 tall, squeezed).</summary>
    private const int GradientHeight = 10;

    /// <summary>
    /// The battle's log box (<c>CombatGui.LogBoxCreate</c>, <c>0x80087A78</c>): a <c>TextBand</c>, the cinematics' caption box's
    /// widget, that never drops away, with the current combatant's portrait in the conversation box's border, in the original's frame at the
    /// UI screen's bottom centre.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The original's rectangle is (0, 180) to (246, 240), with no growing: the band (<c>0x1C4</c>) runs right across the
    /// frame from 180 down, the gradient (<c>0x1C3</c>) 11 tall above it, and the text, in the main font in
    /// (225, 225, 225, 200), at (76, 190), wrapping at 241 and cut at 230. The border (<c>0xDF</c>, 52 square) is at
    /// (20, 174) and the portrait (40 square) at (26, 180), level with the band's top; the rectangle's right keeps the text
    /// off the radar. Its own lines are <see cref="CombatLog"/>'s.
    /// </para>
    /// <para>
    /// The port floats it as the conversation box (docs/systems/menus.md), the user's choice, so the two read as one
    /// panel: laid out in the original's frame at the bottom centre of the UI screen, its band from 16 to 304 and from 180 to
    /// 228, inside where the overscan bars would be, feathered on every side with the conversation box's gradients, and the
    /// border and portrait level with the box's top as the conversation box has them, at (20, 180) and (26, 186). The line
    /// stays the original's, lowered to 190, as the box rarely holds more than one.
    /// </para>
    /// </remarks>
    public static CombatLogBoxLayout LogBox(string text, RecordId? portrait, int screenWidth, int screenHeight)
    {
        var (x, y) = ((screenWidth - UiFrame.Width) / 2, screenHeight - UiFrame.Height);
        var band = new ScreenRect(x + UiFrame.OverscanSide, y + LogTop, x + UiFrame.Width - UiFrame.OverscanSide,
            y + UiFrame.Height - UiFrame.OverscanBottom);
        return new CombatLogBoxLayout(
            new FeatheredPanel(band, GradientHeight, UiFrame.OverscanBottom, UiFrame.OverscanSide, UiFrame.OverscanSide),
            new TextBlock(text, x + TextLeft, y + TextTop, new ScreenRect(x + TextLeft, y + TextTop, x + TextRight, y + TextBottom)),
            x + BorderX, y + BorderY, x + LogPortraitX, y + LogPortraitY, portrait);
    }

    // ---- The radar (CombatRadar, 0x8008DD30–0x8008E3C0) ----

    /// <summary>The radar's place: its dots' top left for a body where the camera's owner is (<c>CombatRadar.Create</c>).</summary>
    private const int RadarX = 274, RadarY = 199;

    /// <summary>Its alpha, the ring's and the dots'.</summary>
    private const byte RadarAlpha = 164;

    /// <summary>Pixels a unit (<c>0x800D5150</c>), and how far out a dot may be (<c>0x800D5154</c>).</summary>
    private const float RadarScale = 0.5f, RadarRadius = 20;

    /// <summary>The camera's owner is yellow, the party green and the rest red.</summary>
    private static Rgba RadarColor(RadarSide side) => side switch
    {
        RadarSide.Owner => new(150, 150, 0, RadarAlpha),
        RadarSide.Party => new(0, 150, 0, RadarAlpha),
        _ => new(150, 0, 0, RadarAlpha),
    };

    /// <summary>The ring, the sundial's (60 square), its frame's place moved by (<paramref name="x"/>, <paramref name="y"/>).</summary>
    private static HudSprite RadarRing(int x, int y) =>
        new(MenuImages.SundialRing, RadarX - 30 + 1 + x, RadarY - 30 + 1 + y, 1, new Rgba(255, 255, 255, RadarAlpha));

    /// <summary>
    /// The radar's dots, 2 × 2, each body where it stands from the middle one, turned so the camera looks up; the frame's place is moved by
    /// (<paramref name="x"/>, <paramref name="y"/>). One held at the edge is halved, and so is every one not targeted while a target is
    /// chosen; those that are throb.
    /// </summary>
    public static IReadOnlyList<HudFill> RadarDots(CombatRadarEntries? radar, int x = 0, int y = 0)
    {
        if (radar is null)
            return [];
        var pulse = RadarPulse(radar.Ticks);
        var dots = new HudFill[radar.Bodies.Count];
        for (var i = 0; i < dots.Length; i++)
        {
            var body = radar.Bodies[i];
            var (dx, dy, far) = RadarPlace(body.Centre - radar.Centre, radar.Look);
            var color = RadarColor(body.Side);
            if (far)
                color = Halve(color);
            if (radar.Aiming)
                color = body.Targeted ? Throb(color, pulse) : Halve(color);
            dots[i] = new HudFill(RadarX + dx + x, RadarY - dy + y, 2, 2, color);
        }
        return dots;
    }

    /// <summary>
    /// Where a body <paramref name="offset"/> from the camera's owner goes on the radar, in pixels right and up from the
    /// middle, with the camera looking along <paramref name="look"/> (its X and Z) up the radar: half a pixel a unit, and
    /// one more than 20 out held at 20 (<c>Far</c>), each truncated toward zero.
    /// </summary>
    public static (int X, int Y, bool Far) RadarPlace(Vector3 offset, Vector2 look)
    {
        var (a, b) = (look.X, look.Y);
        var at = new Vector2((offset.X * -b + offset.Z * a) * RadarScale, (offset.X * a + offset.Z * b) * RadarScale);
        var far = at.Length() > RadarRadius;
        if (far)
            at = Vector2.Normalize(at) * RadarRadius;
        return ((int)at.X, (int)at.Y, far);
    }

    /// <summary>
    /// The pulse of a spell's targets after so many ticks of the screen's (<c>CombatRadar.Step</c>, <c>0x8008DE44</c>, <c>+0x80</c>): from 0
    /// down to −150 and back, 4 a frame, held at each end, 76 frames a cycle.
    /// </summary>
    public static int RadarPulse(int ticks)
    {
        var frame = ticks / Cadence.FrameTicks % 76;
        return frame < 38 ? -4 * frame : 4 * (frame - 38) - 150;
    }

    private static Rgba Halve(Rgba c) => c with { R = (byte)(c.R >> 1), G = (byte)(c.G >> 1), B = (byte)(c.B >> 1) };

    /// <summary>A target's dot: each channel that isn't 0 plus the pulse's low byte, as the original adds it.</summary>
    private static Rgba Throb(Rgba c, int pulse) => c with
    {
        R = c.R == 0 ? (byte)0 : (byte)(c.R + pulse),
        G = c.G == 0 ? (byte)0 : (byte)(c.G + pulse),
        B = c.B == 0 ? (byte)0 : (byte)(c.B + pulse),
    };

    // ---- Sense Aura's popup ----

    /// <summary>
    /// How wide Sense Aura's popup wraps (<c>Entity.SenseAura</c>'s message box, the Party tab's): as wide as its longest line, up to
    /// seven pixels a character of the longest.
    /// </summary>
    public static int AuraWrap(string aura, Func<string, int> width)
    {
        var lines = aura.Split('\n');
        return Math.Min(7 * lines.Max(l => l.Length), lines.Max(width));
    }
}
