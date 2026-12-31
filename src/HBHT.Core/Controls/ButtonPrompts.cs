namespace HBHT.Core.Controls;

/// <summary>
/// Which button works a control now, for what tells the player to press it: the first it's bound to on what they last used, the keyboard with its mouse or a controller. It's the
/// runtime's to say which that is, and nothing in the rules goes by it.
/// </summary>
/// <param name="bindings">The player's bindings, or null for the defaults.</param>
public sealed class ButtonPrompts(Func<ControlBindings>? bindings = null)
{
    private readonly Func<ControlBindings> _bindings = bindings ?? MakeDefaults();
    private ControlBindings? _seen;
    private int _seenVersion, _version;

    private static Func<ControlBindings> MakeDefaults()
    {
        var defaults = new ControlBindings();
        return () => defaults;
    }

    /// <summary>What else the menus that show these have to do with the program round them.</summary>
    public Menus.MenuTies Ties { get; } = new();

    /// <summary>What the player last used.</summary>
    public ControlDevice Device
    {
        get;
        set
        {
            if (field != value)
                (field, _version) = (value, _version + 1);
        }
    }

    /// <summary>Goes up whenever a button may have come to be another.</summary>
    public int Version
    {
        get
        {
            var now = _bindings();
            if (now != _seen || now.Version != _seenVersion)
                (_seen, _seenVersion, _version) = (now, now.Version, _version + 1);
            return _version;
        }
    }

    /// <summary>What a control is called, a mod's among them, or null where there's none.</summary>
    public string? LabelOf(string control) => _bindings().Find(control)?.Label;

    /// <summary>What a control is bound to (<see cref="Binding"/>), or null where that's nothing on the device, or there's no such control.</summary>
    public string? Of(string control)
    {
        if (_bindings().Find(control) is null)
            return null;
        var bound = _bindings().Get(control, Device);
        // What walks him turns the camera only under Camera Hold, so its own is the one to say.
        if (control == GameControls.Camera)
        {
            var walks = _bindings().Get(GameControls.Move, Device);
            return bound.FirstOrDefault(b => !walks.Contains(b)) ?? bound.FirstOrDefault();
        }
        return bound.FirstOrDefault();
    }
}
