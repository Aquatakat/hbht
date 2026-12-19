using Godot;

namespace HBHT.Editor;

/// <summary>The editor's look: Godot's own, smaller and closer together, as there's much to see at once. The import page on the game's first run keeps Godot's.</summary>
public static class EditorTheme
{
    public static Theme Make()
    {
        var theme = new Theme { DefaultFontSize = 14 };
        theme.SetConstant("v_separation", "Tree", 1);
        theme.SetConstant("inner_item_margin_top", "Tree", 1);
        theme.SetConstant("inner_item_margin_bottom", "Tree", 1);
        theme.SetConstant("item_margin", "Tree", 14);
        theme.SetConstant("h_separation", "Tree", 4);
        theme.SetConstant("v_separation", "PopupMenu", 3);
        return theme;
    }
}
