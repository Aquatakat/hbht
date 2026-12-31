using HBHT.Core.Ui;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>How far along something is that takes so many ticks, by its ease (docs/systems/menus.md#what-moves-without-laying-out). The two that aren't even are the curves of the original's tweens (<c>Tween.SineInOut</c>, <c>0x800e6590</c>, and <c>MenuTween.EaseOut</c>, <c>0x800e65c0</c>).</summary>
internal static class MenuEasing
{
    /// <summary>What's left of a way that was so long as it set out: all of it then, and nothing once its ticks are over.</summary>
    public static float Left(MenuEase ease, float way, double gone, float ticks)
    {
        if (gone >= ticks)
            return 0;
        if (gone <= 0)
            return way;
        return ease switch
        {
            MenuEase.Out => way * (1 - (float)Math.Sin(Math.PI / 2 * gone / ticks)),
            MenuEase.InOut => way * (0.5f + 0.5f * (float)Math.Cos(Math.PI * gone / ticks)),
            // Multiplied first, so that a whole number of units is one.
            _ => (float)(way * (ticks - gone) / ticks),
        };
    }

    /// <summary>How many of its ticks something is into the way back, which it takes so as to be where it is so many ticks into the way there.</summary>
    public static double Back(MenuEase ease, double gone, float ticks) => ease == MenuEase.Out ? Math.Asin(Math.Clamp(Left(ease, 1, gone, ticks), 0, 1)) * 2 / Math.PI * ticks : ticks - gone;
}
