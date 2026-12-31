using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>What a cursor's row pulses between where nothing says otherwise. A menu's look has its own (<c>MenuRun</c>).</summary>
public static class MenuPulse
{
    /// <summary>A scroll menu's own colours, which popups' choices pulse between (<c>WidgetScrollMenu</c>'s defaults).</summary>
    public static readonly Rgba ScrollFrom = new(100, 100, 100, 100), ScrollTo = new(255, 255, 255, 255);
}
