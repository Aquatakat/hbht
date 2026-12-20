using HBHT.Plugins;
using Godot;

namespace HBHT.Editor;

/// <summary>What hangs on a record, beside its fields: lines with a name each, of links, buttons and words (<see cref="FormPanel"/>).</summary>
public partial class LinksPanel : Control
{
    private const int Line = 25, NameWidth = 86;

    private static readonly Color LinkColour = new(0.55f, 0.75f, 1f), Dim = new(1, 1, 1, 0.55f);

    private readonly List<(Label? Name, Control Control, Func<float, float> Height)> _lines = [];
    private readonly Action<RecordId, int> _open;

    /// <param name="open">Opens a record on a page of its tab (<see cref="PageSlot"/>).</param>
    public LinksPanel(Action<RecordId, int> open)
    {
        _open = open;
        ClipContents = true;
        Resized += Place;
    }

    public FormPanel Panel => new(this, HeightAt);

    public void Clear()
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        _lines.Clear();
    }

    public void Link(string? name, RecordId to, string text, string tooltip, int page, RecordId? picture = null, Func<RecordId, Texture2D?>? pictures = null)
    {
        var button = new RecordButton
        {
            Record = to, Text = text, TooltipText = $"{tooltip}\nClick to open it, or Ctrl+click beside.", Flat = true, ClipText = true, Alignment = HorizontalAlignment.Left,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseDefaultCursorShape = CursorShape.PointingHand, Icon = picture is { } p ? pictures?.Invoke(p) : null,
        };
        button.AddThemeColorOverride("font_color", LinkColour);
        button.AddThemeColorOverride("font_hover_color", LinkColour.Lightened(0.35f));
        button.Pressed += () => _open(to, page);
        Add(name, button, _ => Line);
    }

    public void Button(string? name, string text, string tooltip, Action pressed)
    {
        var button = new Button { Text = text, TooltipText = tooltip, ClipText = true, CustomMinimumSize = new Vector2(150, 0) };
        // What it leads to may take it away.
        button.Pressed += () => Callable.From(pressed).CallDeferred();
        Add(name, button, _ => Line + 2);
    }

    public void Words(string? name, string text)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, ClipText = true, Modulate = name is null ? Dim : Colors.White, MouseFilter = MouseFilterEnum.Ignore };
        Add(name, label, width => Math.Max(Line, HeightOf(text, width) + 6));
    }

    private float HeightOf(string text, float width) => (GetThemeDefaultFont() ?? ThemeDB.FallbackFont).GetMultilineStringSize(text, HorizontalAlignment.Left, Math.Max(40, width), EditorTheme.FontSize).Y;

    private void Add(string? name, Control control, Func<float, float> height)
    {
        var label = string.IsNullOrEmpty(name) ? null : new Label { Text = name, Modulate = Dim, VerticalAlignment = VerticalAlignment.Center, ClipText = true };
        if (label is not null)
            AddChild(label);
        AddChild(control);
        _lines.Add((label, control, height));
        Place();
    }

    // Words with no name have the whole width.
    private static float StartOf((Label? Name, Control Control, Func<float, float> Height) line) => line is { Name: null, Control: Label } ? 6 : line.Control is RecordButton ? NameWidth - 6 : NameWidth;

    public float HeightAt(float width) => _lines.Sum(l => l.Height(width - StartOf(l) - 4));

    private void Place()
    {
        var y = 0f;
        foreach (var line in _lines)
        {
            var start = StartOf(line);
            var height = line.Height(Size.X - start - 4);
            if (line.Name is { } name)
                (name.Position, name.Size) = (new Vector2(6, y), new Vector2(NameWidth - 10, Line));
            (line.Control.Position, line.Control.Size) = (new Vector2(start, line.Control is Label ? y + 3 : y), new Vector2(line.Control is RecordButton or Label ? Math.Max(20, Size.X - start - 4) : Math.Min(Size.X - start - 4, 190), height - 1));
            y += height;
        }
    }
}
