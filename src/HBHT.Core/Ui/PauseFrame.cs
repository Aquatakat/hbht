using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>Where the pause menu's opening and closing is.</summary>
public enum PausePhase
{
    /// <summary>The world, frozen, darkening; nothing of the menu is up yet.</summary>
    Darkening,
    /// <summary>The menu coming up, taking no presses yet.</summary>
    Opening,
    /// <summary>Open, taking presses, though something of it may still be on its way.</summary>
    Open,
    /// <summary>The menu going.</summary>
    Closing,
    /// <summary>Gone, the world brightening again.</summary>
    Brightening,
    /// <summary>Closed: trek goes on.</summary>
    Closed,
}

/// <summary>How the world darkens behind a menu that holds it (1.0's <c>PauseMenu.DarkenStep</c>, <c>0x8004847c</c>).</summary>
public static class WorldTint
{
    /// <summary>The brightness it darkens to, of 255: half (<c>PauseMenu.BackdropTint</c>).</summary>
    public const byte Dark = 0x80;

    /// <summary>How far that goes a tick, either way.</summary>
    public const int Step = 10;

    /// <summary>The ticks it takes to darken from 255 to <see cref="Dark"/>, or to brighten back: 13, the last step 7.</summary>
    public const int Ticks = 13;

    public static byte Darker(byte tint) => (byte)Math.Max(Dark, tint - Step);

    public static byte Brighter(byte tint) => (byte)Math.Min(255, tint + Step);
}

/// <summary>
/// The pause menu's opening and closing, by the tick (<c>PauseMenu.OpenStep</c> <c>0x8002f1d0</c>, <c>CloseStep</c> <c>0x8002f4d4</c> and <c>SlideOut</c> <c>0x8002e9d0</c>): the world darkens, the menu's own
/// transition brings it up and then takes it away (<see cref="MenuTracks"/>, docs/systems/menus.md#tracks), and the world brightens. When presses are taken and when it has closed are counted here, by what the
/// record used for the pause menu says, whatever its style is and whatever draws it. No record can keep it from opening or closing.
/// </summary>
public sealed class PauseFrame
{
    private readonly bool _brightens;
    private readonly bool _isAlone;

    /// <param name="menu">The menu that's used, or null for none, whose transitions take no time.</param>
    /// <param name="tab">The tab it opens on.</param>
    /// <param name="isAlone">Whether that's the only tab there is, as in barter and training, and in a battle off a turn.</param>
    /// <param name="brightens">Whether the world brightens again after it. The loot window and shops snap back (Game.Mode 7).</param>
    public PauseFrame(PluginSet plugins, MenuRecord? menu, PauseTab tab, bool isAlone = false, bool brightens = true)
    {
        (_brightens, _isAlone) = (brightens, isAlone);
        Tracks = new MenuTracks(plugins, menu);
        Tracks.Begin(isClosing: false, Names(isClosing: false, tab, isAlone));
    }

    /// <summary>The transitions that open the menu on a tab or close it from one, the first of them that it has: <c>opening_party</c>, and then <c>opening</c>.</summary>
    public static string[] Names(bool isClosing, PauseTab tab, bool isAlone)
    {
        var way = isClosing ? "closing" : "opening";
        return [$"{way}_{(isAlone ? "alone" : tab switch { PauseTab.System => "system", PauseTab.Party => "party", _ => "world" })}", way];
    }

    public PausePhase Phase { get; private set; }

    /// <summary>Where the menu's tracks are.</summary>
    public MenuTracks Tracks { get; }

    /// <summary>The world's brightness behind the menu, 255 to <see cref="WorldTint.Dark"/>, as each channel's multiplier.</summary>
    public byte Tint { get; private set; } = 255;

    /// <summary>Whether the menu itself is there: once the world has darkened, until it has gone.</summary>
    public bool ShowsMenu => Phase is PausePhase.Opening or PausePhase.Open or PausePhase.Closing;

    /// <summary>A tick of it.</summary>
    public void Step()
    {
        switch (Phase)
        {
            case PausePhase.Darkening:
                var isDark = Tint == WorldTint.Dark;
                Tint = WorldTint.Darker(Tint);
                if (isDark || Tracks.IsMeanwhile)
                    Phase = Tracks.Takes ? PausePhase.Open : PausePhase.Opening;
                break;
            case PausePhase.Opening or PausePhase.Open:
                Tint = WorldTint.Darker(Tint);
                Tracks.Step();
                if (Tracks.Takes)
                    Phase = PausePhase.Open;
                break;
            case PausePhase.Closing when !Tracks.HasArrived:
                Tracks.Step();
                if (Tracks.IsMeanwhile && _brightens)
                    Tint = WorldTint.Brighter(Tint);
                break;
            case PausePhase.Closing or PausePhase.Brightening:
                // It brightens from the tick that it's seen to have gone.
                if (Phase == PausePhase.Closing && !_brightens)
                    Tint = 255;
                Phase = Tint == 255 ? PausePhase.Closed : PausePhase.Brightening;
                Tint = WorldTint.Brighter(Tint);
                break;
        }
    }

    /// <summary>Has the menu go, from the tab that's showing. Nothing while it's already going.</summary>
    public void Close(PauseTab tab)
    {
        if (Phase is PausePhase.Closing or PausePhase.Brightening or PausePhase.Closed)
            return;
        Phase = PausePhase.Closing;
        Tracks.Begin(isClosing: true, Names(isClosing: true, tab, _isAlone));
    }
}
