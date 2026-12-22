using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>The editor's look: Godot's own, smaller and closer together, as there's much to see at once. The import page on the game's first run keeps Godot's.</summary>
public static class EditorTheme
{
    public const int FontSize = 14;

    /// <summary>A section's title.</summary>
    public const int TitleSize = 16;

    // By brightness as well as by size, a value is what's seen first in a form, then its name, then what there is to say of it.
    public static readonly Color Name = new(1, 1, 1, 0.68f), Unset = new(1, 1, 1, 0.42f), Help = new(1, 1, 1, 0.5f);

    /// <summary>How large a form's text is (<see cref="FormText"/>).</summary>
    public static int SizeOf(FormText kind) => kind switch { FormText.Name => 12, FormText.Help => 13, _ => FontSize };

    private static Theme? _form;

    /// <summary>For forms, whose boxes and buttons are a row tall, and quiet until they're gone to.</summary>
    public static Theme Form => _form ??= MakeForm();

    private static Theme MakeForm()
    {
        var theme = new Theme { DefaultFontSize = FontSize };
        var (well, edge, focus) = (new Color(0, 0, 0, 0.22f), new Color(1, 1, 1, 0.09f), new Color(0.55f, 0.75f, 1, 0.8f));
        var box = Box(well, edge);
        var over = Box(new Color(0, 0, 0, 0.3f), new Color(1, 1, 1, 0.2f));
        var still = Box(new Color(0, 0, 0, 0.08f), new Color(1, 1, 1, 0.04f));
        var ring = Box(new Color(0, 0, 0, 0), focus);
        foreach (var type in new[] { "LineEdit", "TextEdit" })
        {
            theme.SetStylebox("normal", type, box);
            theme.SetStylebox("focus", type, ring);
            theme.SetStylebox("read_only", type, still);
            theme.SetColor("font_uneditable_color", type, new Color(0.88f, 0.88f, 0.88f, 0.85f));
            theme.SetColor("font_placeholder_color", type, new Color(0.88f, 0.88f, 0.88f, 0.35f));
        }
        theme.SetColor("font_readonly_color", "TextEdit", new Color(0.88f, 0.88f, 0.88f, 0.85f));
        theme.SetConstant("line_spacing", "TextEdit", 0);
        // A form works out how tall a text is before there's a label to ask.
        theme.SetConstant("line_spacing", "Label", 0);
        theme.SetConstant("minimum_character_width", "LineEdit", 2);
        foreach (var type in new[] { "Button", "OptionButton" })
        {
            theme.SetStylebox("normal", type, box);
            theme.SetStylebox("hover", type, over);
            theme.SetStylebox("pressed", type, over);
            theme.SetStylebox("focus", type, ring);
            theme.SetStylebox("disabled", type, still);
            theme.SetColor("font_disabled_color", type, new Color(0.88f, 0.88f, 0.88f, 0.75f));
        }
        theme.SetConstant("arrow_margin", "OptionButton", 4);
        theme.SetStylebox("focus", "CheckBox", ring);
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            theme.SetStylebox(state, "CheckBox", new StyleBoxEmpty());
        return theme;

        static StyleBoxFlat Box(Color fill, Color edge) => new()
        {
            BgColor = fill, BorderColor = edge, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2, CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2,
            ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 1, ContentMarginBottom = 1,
        };
    }

    public static Theme Make()
    {
        var theme = new Theme { DefaultFontSize = FontSize };
        theme.SetConstant("v_separation", "Tree", 1);
        theme.SetConstant("inner_item_margin_top", "Tree", 1);
        theme.SetConstant("inner_item_margin_bottom", "Tree", 1);
        theme.SetConstant("item_margin", "Tree", 14);
        theme.SetConstant("h_separation", "Tree", 4);
        theme.SetConstant("v_separation", "PopupMenu", 3);
        return theme;
    }
}
