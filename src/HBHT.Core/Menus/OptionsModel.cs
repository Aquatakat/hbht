using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The options' model, from their state (<see cref="OptionsMenu"/>). One that has been left is there still for its menu to fade out on.</summary>
/// <param name="options">The options, or null for none, which shows nothing.</param>
/// <param name="where">Where they're up.</param>
public sealed class OptionsModel(OptionsMenu? options, SystemPlace where = SystemPlace.Trek) : IMenuModel
{
    /// <summary>No options.</summary>
    public static OptionsModel None { get; } = new(null);

    private (int, int)? _seen;
    private int _version;

    /// <summary>The options it's of.</summary>
    public OptionsMenu? Options { get; } = options;

    public MenuKind Kind => MenuKind.Options;

    public int Ticks => Options?.Clock.Ticks ?? 0;

    public bool Shown => Options is { IsLeft: false };

    public int ShownFrom => Options?.ShownFrom ?? 0;

    public int StartedFrom => Options?.PageFrom ?? 0;

    // What the options say is what the settings do, which can change without them, as a key does the filter.
    public int Version
    {
        get
        {
            if (Options is { } its && (its.Revision, its.Settings.Revision) is var now && now != _seen)
                (_seen, _version) = (now, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name switch
    {
        MenuModels.Where => where.ToString(),
        MenuModels.Page => Options!.Page.ToString(),
        MenuModels.OptionMessage => Options!.Message ?? "",
        MenuModels.OptionHint => Options is { Prompt: null, Rows.Current.Kind: OptionKind.Binding } its ? its.ClearHint ?? "" : "",
        _ => throw new ArgumentException($"The options have nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => list == MenuModels.Options ? Options?.Rows.Rows.Count ?? 0 : throw new ArgumentException($"The options have no list called {list}.", nameof(list));

    public int Cursor(string list) => Options?.Rows.Cursor ?? 0;

    public object? Value(string list, int row, string name)
    {
        var (rows, its) = (Options!.Rows.Rows, Options.Rows.Rows[row]);
        var isWaiting = Options.Prompt is { } prompt && prompt.Control == its.Control;
        return name switch
        {
            MenuModels.OptionIs => its.Setting.ToString(),
            MenuModels.OptionSort => its.Kind.ToString(),
            MenuModels.OptionText => its.Label,
            MenuModels.OptionValue => isWaiting ? Options.PromptText : its.ValueName ?? "",
            MenuModels.OptionValues => string.Join('\n', its.Values),
            MenuModels.OptionShare => its.Kind == OptionKind.Volume ? its.Value / (float)Settings.MaxVolume : 0f,
            MenuModels.OptionHeading => its.Heading ?? "",
            MenuModels.OptionHeadingNext => row + 1 < rows.Count ? rows[row + 1].Heading ?? "" : "",
            MenuModels.OptionGap => row + 1 < rows.Count && rows[row + 1].GapBefore,
            MenuModels.OptionWaits => isWaiting,
            MenuModels.OptionNumber => row + 1,
            _ => throw new ArgumentException($"The options have no {name} in {list}.", nameof(name)),
        };
    }
}
