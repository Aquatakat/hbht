using Godot;

namespace HBHT.Views;

/// <summary>
/// The look of the program's own pages, the editor's import page, the update page and the mods page: the colours and fonts of the project's site (site/index.html), so that what a player
/// downloads looks like where it came from.
/// </summary>
public static class PageStyle
{
    // The site's names for them.
    public static readonly Color Forest = new("0f1d1b"), ForestRaised = new("172b27"), ForestLine = new("24403a"), Bark = new("1d1611"), Leather = new("8a5a34"), LeatherHigh = new("c08d5d"),
        Ink = new("ece8dc"), Moss = new("c3b24a"), MossInk = new("14110c");

    public static readonly Color Dim = new("a9b2a5");
    public static readonly Color Problem = new("f0937c");
    public static readonly Color Accent = Moss;

    /// <summary>The headings' font, Marcellus, and the text's, Alegreya Sans.</summary>
    public static readonly FontFile Display = Load("Marcellus-Regular.ttf"), Body = Load("AlegreyaSans-Regular.ttf"), Bold = Load("AlegreyaSans-Bold.ttf");

    /// <summary>The size of a page's text.</summary>
    public const int TextSize = 20;

    private static FontFile Load(string name)
    {
        using var stream = typeof(PageStyle).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"The program has no {name}.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        // What the fonts lack, such as Cyrillic in a mod's name or an arrow, is from Godot's own.
        return new FontFile { Data = bytes.ToArray(), Fallbacks = [ThemeDB.FallbackFont] };
    }

    /// <summary>What a page's controls look like, for the page to have as its theme: text in the body font, buttons edged in leather, and the one with the focus edged in moss, for a controller.</summary>
    public static Theme MakeTheme()
    {
        var theme = new Theme { DefaultFont = Body, DefaultFontSize = TextSize };
        theme.SetColor("font_color", "Label", Ink);
        foreach (var type in new[] { "Button", "CheckBox" })
        {
            foreach (var color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" })
                theme.SetColor(color, type, Ink);
            theme.SetColor("font_disabled_color", type, Dim with { A = 0.45f });
        }
        theme.SetStylebox("normal", "Button", Fill(Leather with { A = 0.15f }, Leather));
        theme.SetStylebox("hover", "Button", Fill(Leather with { A = 0.35f }, LeatherHigh));
        theme.SetStylebox("pressed", "Button", Fill(Leather with { A = 0.5f }, LeatherHigh));
        theme.SetStylebox("disabled", "Button", Fill(Colors.Transparent, Leather with { A = 0.3f }));
        theme.SetStylebox("focus", "Button", Focus());
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            theme.SetStylebox(state, "CheckBox", new StyleBoxEmpty { ContentMarginLeft = 4, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 4 });
        theme.SetStylebox("focus", "CheckBox", Focus());
        theme.SetConstant("h_separation", "CheckBox", 10);
        // Godot's own are for its grey, and one that isn't picked can't be seen on the site's green.
        const string Box = "<rect x='2' y='2' width='16' height='16' rx='3' ", Ring = "<circle cx='10' cy='10' r='8' ";
        var (empty, full) = ($"fill='#{Forest.ToHtml(false)}' stroke='#{LeatherHigh.ToHtml(false)}' stroke-width='1.5'/>", $"fill='#{Moss.ToHtml(false)}'/>");
        var tick = $"<path d='M5.5 10.5l3 3 6-7' fill='none' stroke='#{MossInk.ToHtml(false)}' stroke-width='2.2'/>";
        foreach (var (name, drawn) in new[] { ("unchecked", Box + empty), ("checked", Box + full + tick), ("radio_unchecked", Ring + empty), ("radio_checked", Ring + empty + $"<circle cx='10' cy='10' r='4.5' {full}") })
            foreach (var state in new[] { name, name + "_disabled" })
                theme.SetIcon(state, "CheckBox", Icon(drawn));
        theme.SetStylebox("normal", "LineEdit", Fill(new Color(0, 0, 0, 0.3f), ForestLine));
        theme.SetStylebox("focus", "LineEdit", Focus());
        theme.SetColor("font_color", "LineEdit", Ink);
        theme.SetColor("font_placeholder_color", "LineEdit", Dim with { A = 0.6f });
        theme.SetColor("caret_color", "LineEdit", Moss);
        theme.SetColor("selection_color", "LineEdit", Leather);
        theme.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = LeatherHigh with { A = 0.22f }, Thickness = 1 });
        return theme;
    }

    /// <summary>A picture 20 pixels square, from what's in an SVG of that size. It's drawn twice as fine, for a page that's shown larger.</summary>
    public static Texture2D Icon(string drawn)
    {
        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='20' height='20' viewBox='0 0 20 20'>{drawn}</svg>", 2);
        var texture = ImageTexture.CreateFromImage(image);
        texture.SetSizeOverride(new Vector2I(20, 20));
        return texture;
    }

    private static StyleBoxFlat Fill(Color color, Color? border = null)
    {
        var style = new StyleBoxFlat { BgColor = color, ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 6, ContentMarginBottom = 6 };
        style.SetCornerRadiusAll(6);
        if (border is { } edge)
        {
            style.BorderColor = edge;
            style.SetBorderWidthAll(1);
        }
        return style;
    }

    private static StyleBoxFlat Focus(Color? color = null)
    {
        var focus = new StyleBoxFlat { DrawCenter = false, BorderColor = color ?? Moss };
        focus.SetBorderWidthAll(2);
        focus.SetCornerRadiusAll(7);
        focus.SetExpandMarginAll(2);
        return focus;
    }

    /// <summary>A page's title, or with a smaller size, what heads a part of it.</summary>
    public static Label Heading(string text, int size = 38)
    {
        var heading = new Label { Text = text };
        heading.AddThemeFontOverride("font", Display);
        heading.AddThemeFontSizeOverride("font_size", size);
        return heading;
    }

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
        label.AddThemeFontSizeOverride("font_size", 17);
        label.AddThemeColorOverride("font_color", Dim);
        return label;
    }

    /// <summary>A section of a page in a box of its own, as the site's cards are.</summary>
    public static PanelContainer Card(Control content) => Boxed(content, ForestRaised, ForestLine);

    /// <summary>A rounded box around a section; with <paramref name="accentEdge"/>, a notice, edged on the left in the border's colour.</summary>
    public static PanelContainer Boxed(Control content, Color fill, Color border, bool accentEdge = false)
    {
        var style = new StyleBoxFlat { BgColor = fill, BorderColor = border };
        style.SetCornerRadiusAll(8);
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

    /// <summary>A page's main action, filled in moss.</summary>
    public static void Primary(Button button)
    {
        button.AddThemeStyleboxOverride("normal", Fill(Moss));
        button.AddThemeStyleboxOverride("hover", Fill(new Color("d4c35a")));
        button.AddThemeStyleboxOverride("pressed", Fill(Moss.Darkened(0.15f)));
        button.AddThemeStyleboxOverride("disabled", Fill(new Color(1, 1, 1, 0.08f)));
        // On moss, moss wouldn't show.
        button.AddThemeStyleboxOverride("focus", Focus(Ink));
        foreach (var color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(color, MossInk);
        button.AddThemeFontOverride("font", Bold);
    }
}
