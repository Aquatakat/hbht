using HBHT.Core.Combat;
using HBHT.Core.Ui;
using HBHT.Plugins;

namespace HBHT.Core.Menus;

/// <summary>
/// What a battle has on the screen, for whoever draws it: its own screen, the held menu that's up, and what a popup says, which is Sense Aura's lines or that there's nothing to choose. All of it goes by the
/// frame that's drawn (<see cref="BattleDrawing.Frame"/>), and by how many have been.
/// </summary>
public sealed class BattleScreen : IMenuClock
{
    private MenuPopup? _popup;

    public BattleScreen(PluginSet plugins, BattleDrawing drawing) => (Drawing, Screen, Held) = (drawing, new(plugins, drawing), new(this));

    public BattleDrawing Drawing { get; }

    public BattleModel Screen { get; }

    public BattleMenuModel Held { get; }

    /// <summary>The popup that's up, or the last that was.</summary>
    public IPopup? Popup => _popup;

    public int Ticks => Drawing.Drawn;

    /// <summary>Takes what the frame drawn now has up.</summary>
    public void Step()
    {
        var frame = Drawing.Frame;
        Held.Show(frame.Menu);
        var says = frame.Menu?.Empty ?? frame.Aura;
        if (_popup is { IsClosed: false } up && up.Text != says)
            up.Close();
        if (says is not null && _popup is not { IsClosed: false })
            _popup = new MenuPopup(this, says, frame.Aura is { } aura && says == aura ? AuraRoom(aura) : MenuMessage.MaxWidth, PopupAbout.Anything, []);
    }

    /// <summary>How wide Sense Aura's popup may be (<c>Entity.SenseAura</c>'s message box, the Party tab's): seven pixels a character of its longest line.</summary>
    private static int AuraRoom(string aura) => 7 * aura.Split('\n').Max(l => l.Length);
}
