using Godot;

namespace HBHT.Views;

/// <summary>The look the program's two first-run pages share, the editor's import page and the update page.</summary>
public static class PageStyle
{
    public static readonly Color Dim = new(0.65f, 0.65f, 0.65f);
    public static readonly Color Problem = new(1f, 0.5f, 0.45f);
    public static readonly Color Accent = new(0.27f, 0.49f, 0.78f);
    public static readonly FontVariation Bold = new() { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = 0.7f };

    /// <summary>A label whose text wraps at words.</summary>
    public static Label Wrapped(string text) => new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };

    /// <summary>A fixed space between sections, for the page to add.</summary>
    public static Control Gap(float height) =>
        new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>A small dim label over a field.</summary>
    public static Label Caption(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", Bold);
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", Dim);
        return label;
    }

    /// <summary>A rounded box around a section; with <paramref name="accentEdge"/>, a notice, edged on the left in the border's colour.</summary>
    public static PanelContainer Boxed(Control content, Color fill, Color border, bool accentEdge = false)
    {
        var style = new StyleBoxFlat { BgColor = fill, BorderColor = border };
        style.SetCornerRadiusAll(10);
        style.SetContentMarginAll(20);
        if (accentEdge)
        {
            style.BorderWidthLeft = 4;
            style.SetContentMarginAll(14);
            style.ContentMarginLeft = 18;
        }
        else
            style.SetBorderWidthAll(1);
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", style);
        box.AddChild(content);
        return box;
    }

    /// <summary>A page's main action, filled in the accent colour.</summary>
    public static void Primary(Button button)
    {
        StyleBoxFlat Fill(Color color)
        {
            var style = new StyleBoxFlat { BgColor = color };
            style.SetCornerRadiusAll(8);
            return style;
        }
        button.AddThemeStyleboxOverride("normal", Fill(Accent));
        button.AddThemeStyleboxOverride("hover", Fill(Accent.Lightened(0.12f)));
        button.AddThemeStyleboxOverride("pressed", Fill(Accent.Darkened(0.15f)));
        button.AddThemeStyleboxOverride("disabled", Fill(new Color(1, 1, 1, 0.08f)));
        var focus = new StyleBoxFlat { DrawCenter = false, BorderColor = new Color(1, 1, 1, 0.75f) };
        focus.SetBorderWidthAll(2);
        focus.SetCornerRadiusAll(8);
        button.AddThemeStyleboxOverride("focus", focus);
        foreach (var color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(color, Colors.White);
        button.AddThemeFontOverride("font", Bold);
    }
}
