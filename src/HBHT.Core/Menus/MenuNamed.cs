using HBHT.Plugins;

namespace HBHT.Core.Menus;

/// <summary>
/// What a menu that's shown knows by a record's ID: the player's settings, and the flags, for a kind that does (<see cref="MenuModels.NamedBy"/>). It keeps what it was asked for last, so that the menu is laid out again
/// when one of those is otherwise, and a menu that asks for none costs nothing.
/// </summary>
internal sealed class MenuNamed(PluginSet plugins, IMenuModel model, MenuTies ties)
{
    private readonly Dictionary<string, (RecordId Id, object? Last)> _asked = [];
    // What every one is until the player says, where there's no player.
    private PlayerSwitches? _untouched;
    private int _version;

    private PlayerSwitches Switches => ties.Switches ?? (_untouched ??= new PlayerSwitches(plugins, new Func<Settings>(new Settings().Copy)));

    public object? this[string name]
    {
        get
        {
            if (_asked.TryGetValue(name, out var known))
                return Now(known.Id);
            if (MenuModels.NamedBy(name) is not { } id)
                return null;
            var now = Now(id);
            _asked[name] = (id, now);
            return now;
        }
    }

    /// <summary>What a text shows for one: what the options call a setting's value. Null for what isn't one.</summary>
    public string? Words(string name) => MenuModels.NamedBy(name) is { Type: RecordTypes.Setting } id && this[name] is not null ? Switches.Name(id) : null;

    /// <summary>Goes up whenever any that was asked for is otherwise.</summary>
    public int Version
    {
        get
        {
            if (_asked.Count == 0)
                return 0;
            string? other = null;
            foreach (var (name, (id, last)) in _asked)
            {
                if (!Equals(Now(id), last))
                    other = name;
            }
            if (other is null)
                return _version;
            foreach (var name in _asked.Keys.ToArray())
                _asked[name] = (_asked[name].Id, Now(_asked[name].Id));
            return ++_version;
        }
    }

    private static readonly object On = true, Off = false;

    // Boxed once, as every flag is looked at each frame.
    private object? Now(RecordId id) => id.Type == RecordTypes.Setting ? Switches.Value(id) switch { true => On, false => Off, var key => key } : model.Flag(id) == true ? On : Off;
}
