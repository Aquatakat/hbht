using HBHT.Core;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>What a menu's Preview shows, to be made something else for a look (<see cref="MenuMadeUp"/>): the values it's told, the flags it goes by and the player's switches. None of it is the mod's.</summary>
public partial class MenuValues : ScrollContainer
{
    private readonly GridContainer _rows = new() { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    // What has been said of each, over what the situation has.
    private readonly Dictionary<string, object?> _said = new(StringComparer.Ordinal);
    private IReadOnlyList<MenuValueInfo> _of = [];
    private MenuSample? _sample;
    private PluginSet? _plugins;

    public MenuValues()
    {
        (CustomMinimumSize, HorizontalScrollMode) = (new Vector2(0, 130), ScrollMode.Disabled);
        _rows.AddThemeConstantOverride("h_separation", 10);
        AddChild(_rows);
    }

    /// <summary>The player's settings that the Preview goes by, the mods' own among them.</summary>
    public Settings Settings { get; private set; } = new();

    /// <summary>One has been made something else.</summary>
    public event Action? Changed;

    /// <summary>Forgets all that was said, for another menu.</summary>
    public void Forget()
    {
        _said.Clear();
        Settings = new();
    }

    /// <summary>Goes by a menu as it's shown now, with what's been said of it.</summary>
    public void Show(PluginSet plugins, MenuRecord menu, MenuSample sample)
    {
        var of = MenuMadeUp.Of(plugins, menu);
        var isSame = _sample == sample && _of.Select(Told).SequenceEqual(of.Select(Told)) && _plugins == plugins;
        (_plugins, _sample, _of) = (plugins, sample, of);
        if (isSame)
            return;
        Fill();
    }

    /// <summary>Has what each is be what it's been said to be, by something other than its own control.</summary>
    internal void Fill()
    {
        foreach (var value in _of)
        {
            if (_said.TryGetValue(value.Name, out var said))
                Put(value, said);
        }
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var value in _of)
        {
            _rows.AddChild(new Label { Text = value.Name, TooltipText = value.Description, MouseFilter = MouseFilterEnum.Stop });
            var control = Editor(value, Now(value));
            control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _rows.AddChild(control);
        }
    }

    private static string Told(MenuValueInfo value) => $"{value.Name} {value.Kind} {string.Join(',', value.Names ?? [])}";

    /// <summary>Has one be something else. Whether there's one by that name that can be.</summary>
    public bool Say(string name, object? to)
    {
        if (_of.FirstOrDefault(v => v.Name == name) is not { } value)
            return false;
        _said[name] = to;
        Put(value, to);
        Changed?.Invoke();
        return true;
    }

    private object? Now(MenuValueInfo value) => MenuModels.NamedBy(value.Name) is not { } id ? _sample!.Value(value.Name)
        : id.Type == RecordTypes.Flag ? _sample!.Flag(id) == true : new PlayerSwitches(_plugins!, () => Settings).Value(id);

    private void Put(MenuValueInfo value, object? to)
    {
        if (MenuModels.NamedBy(value.Name) is not { } id)
        {
            _sample!.Show(value.Name, to);
        }
        else if (id.Type == RecordTypes.Flag)
        {
            _sample!.Show(id, to is true);
        }
        else if (_plugins!.TryGet<SettingRecord>(id) is { } setting)
        {
            var key = to switch { true => SettingRecord.On, false => SettingRecord.Off, _ => to as string };
            ModSettings.Set(setting, Settings, Math.Max(0, setting.Choices().ToList().FindIndex(c => c.Key == key)));
            Settings.Notify();
        }
    }

    private Control Editor(MenuValueInfo value, object? now)
    {
        switch (value.Kind)
        {
            case MenuValueKind.Flag:
                var flag = new CheckBox { ButtonPressed = now is true };
                flag.Toggled += on => Say(value.Name, on);
                return flag;
            case MenuValueKind.Number or MenuValueKind.Measure:
                var isWhole = value.Kind == MenuValueKind.Number;
                var number = new SpinBox { Step = isWhole ? 1 : 0.01, MinValue = -100000, MaxValue = 100000, AllowGreater = true, AllowLesser = true };
                number.SetValueNoSignal(Convert.ToDouble(now ?? 0, System.Globalization.CultureInfo.InvariantCulture));
                number.ValueChanged += to => Say(value.Name, isWhole ? (object)(int)to : (float)to);
                return number;
            case MenuValueKind.Choice:
                var names = value.Names ?? [];
                var choice = new OptionButton();
                foreach (var name in names)
                    choice.AddItem(name);
                choice.Select(Math.Max(-1, names.ToList().IndexOf(now?.ToString() ?? "")));
                choice.ItemSelected += at => Say(value.Name, names[(int)at]);
                return choice;
            default:
                var isPicture = value.Kind == MenuValueKind.Image;
                var text = new LineEdit { Text = now?.ToString() ?? "", PlaceholderText = isPicture ? "a picture's ID, or nothing" : "nothing" };
                text.TextChanged += to =>
                {
                    if (!isPicture)
                        Say(value.Name, to);
                    else if (to.Length == 0 || RecordId.TryParse(to, out var id) && _plugins!.FindAsset(id, "png") is not null)
                        Say(value.Name, to.Length == 0 ? null : RecordId.Parse(to));
                };
                return text;
        }
    }
}
