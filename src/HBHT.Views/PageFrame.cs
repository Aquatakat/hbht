using Godot;

namespace HBHT.Views;

/// <summary>
/// A page of the program's own in the whole window (<see cref="PageStyle"/>): over the site's dusk, in the middle, scrolled where the window's too small for it, and larger on a large screen, as
/// it may be read from a sofa.
/// </summary>
public partial class PageFrame : Control
{
    /// <summary>The window's height that a page is at its own size in, the program's first.</summary>
    private const float Height = 960;

    private readonly ScrollContainer _scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };

    public PageFrame(Control page)
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        Theme = PageStyle.MakeTheme();
        _scroll.SetAnchorsPreset(LayoutPreset.FullRect);
        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        foreach (var side in new[] { "left", "top", "right", "bottom" })
            margin.AddThemeConstantOverride("margin_" + side, 32);
        var center = new CenterContainer();
        center.AddChild(page);
        margin.AddChild(center);
        _scroll.AddChild(margin);
        AddChild(_scroll);
        Resized += QueueRedraw;
    }

    /// <summary>Godot's own menu actions have a controller's stick and pad, but neither its A nor its B.</summary>
    private static void AddPadButtons()
    {
        foreach (var (action, button) in new[] { ("ui_accept", JoyButton.A), ("ui_cancel", JoyButton.B) })
        {
            var press = new InputEventJoypadButton { ButtonIndex = button, Device = -1 };
            if (!InputMap.ActionHasEvent(action, press))
                InputMap.ActionAddEvent(action, press);
        }
    }

    public override void _EnterTree()
    {
        AddPadButtons();
        GetWindow().SizeChanged += Fit;
        Fit();
    }

    public override void _ExitTree()
    {
        GetWindow().SizeChanged -= Fit;
        // The game's screens and the editor's are in the window's own pixels.
        GetWindow().ContentScaleFactor = 1;
    }

    private void Fit()
    {
        var factor = Math.Clamp(GetWindow().Size.Y / Height, 1, 4);
        if (GetWindow().ContentScaleFactor != factor)
            GetWindow().ContentScaleFactor = factor;
    }

    public override void _Draw()
    {
        var (w, h) = (Size.X, Size.Y);
        // From forest to bark down the window, as the top of the site goes.
        DrawPolygon([Vector2.Zero, new Vector2(w, 0), new Vector2(w, h), new Vector2(0, h)], [PageStyle.Forest, PageStyle.Forest, PageStyle.Bark, PageStyle.Bark]);
    }
}
