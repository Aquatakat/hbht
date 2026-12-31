using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>A part as an element of another menu holds it: its record, what a menu of it knows, and what it's told.</summary>
/// <param name="With">What the element says of its parameters, or null for a part that's looked at by itself, which goes by what they are where they aren't told.</param>
internal sealed record MenuHeld(MenuRecord Menu, MenuModel Model, IReadOnlyDictionary<string, MenuValue<MenuGiven>>? With)
{
    /// <summary>What a parameter is given here, or where it's in what holds the part. Null for neither.</summary>
    public MenuValue<MenuGiven>? Of(string name) => With?.TryGetValue(name, out var value) == true ? value : null;

    /// <summary>
    /// What a parameter is where nothing tells it: what its record says, or for one that has to be told, which only one that's looked at by itself or refused isn't, something to see of it: its label
    /// for words, and a flag that's on.
    /// </summary>
    public object? Untold(string name)
    {
        if (Menu.Parameters?.GetValueOrDefault(name) is not { } parameter)
            return null;
        return parameter.Otherwise is { } otherwise ? otherwise.As(parameter.Kind) : parameter.Kind switch
        {
            MenuValueKind.Text => parameter.Label ?? name,
            MenuValueKind.Flag => true,
            MenuValueKind.Image => null,
            MenuValueKind.Number => 0,
            _ => 0f,
        };
    }
}

/// <summary>What names mean where an element is: the model's values and a row's, or in a part, what it's told, by what they mean where the element that holds it is.</summary>
/// <param name="Known">What the menu that the element is in knows, by its record (<see cref="MenuModels.For"/>).</param>
/// <param name="Held">The part it's in, or null for the menu itself.</param>
/// <param name="Outer">What names mean where that's held.</param>
/// <param name="Prefix">What comes before the names of the elements and the tracks that are in the same menu or part.</param>
/// <param name="Scrollers">For the menu itself, what knows whether a list has more rows than are in sight, or null where none's laid out.</param>
internal sealed record MenuScope(IMenuModel Model, MenuModel Known, MenuListInfo? List = null, string? As = null, int Row = -1, MenuHeld? Held = null, MenuScope? Outer = null, string Prefix = "", MenuScrollers? Scrollers = null)
{
    /// <summary>What's known by a record's ID, in a part as in the menu that holds it, or null where nothing is.</summary>
    public MenuNamed? Named { get; init; }

    public object? this[string name]
    {
        get
        {
            if (MenuModels.IsNamed(name))
                return Named?[name];
            if (List is not null && name.StartsWith(As + ".", StringComparison.Ordinal))
            {
                var own = name[(As!.Length + 1)..];
                return List.Values.Any(v => v.Name == own) ? Model.Value(List.Name, Row, own) : List.HasCursor && own == MenuModels.Chosen ? Row == Model.Cursor(List.Name) && Model.IsUsed(List.Name) : null;
            }
            // Where a track is isn't had where the menu would have to be laid out again for it.
            if (Known.Value(name) is { IsTrack: true })
                return 0f;
            if (Held is null)
                return Known.Value(name) is { } its ? Known.OfLists.Contains(its) ? Scrollers?.IsMore(name) == true : Model.Value(name) : Known.List(name) is not null ? Model.Rows(name) : null;
            if (Known.Value(name) is not { } info)
                return null;
            if (Held.Of(name) is not { } told || Outer is null)
                return Held.Untold(name);
            if (told.Bind is not { } bind)
                return told.Given is { } given ? given.As(info.Kind) : Held.Untold(name);
            var value = Outer[bind];
            // Words can be a number's, which they're then written as.
            return info.Kind == MenuValueKind.Text && value is int number ? number.ToString(CultureInfo.InvariantCulture) : value ?? told.Given?.As(info.Kind);
        }
    }

    /// <summary>A value as a change goes by it, which for one of a few names is its place among those, so that it can go up and down as a number does.</summary>
    public object? Placed(string name)
    {
        var info = List is not null && name.StartsWith(As + ".", StringComparison.Ordinal) ? List.Value(name[(As!.Length + 1)..]) : Known.Value(name);
        return this[name] is string its && info is { Kind: MenuValueKind.Choice, Names: { } names } ? names.ToList().IndexOf(its) : this[name];
    }

    /// <summary>The model's own value or the track that a moving one is, however many parts it's told through, or null for one that isn't moving.</summary>
    public MenuSource? MovingBy(string name)
    {
        if (Known.Value(name) is { IsTrack: true })
            return new(Prefix + name, true);
        if (List is not null && name.StartsWith(As + ".", StringComparison.Ordinal))
            return List.Value(name[(As!.Length + 1)..]) is { IsMoving: true } own ? new(own.Name, false, List.Name, Row) : null;
        if (Held is null)
            return Known.Value(name) is { IsMoving: true } ? new(name, false) : null;
        return Known.Value(name) is { IsMoving: true } && Held.Of(name) is { Bind: { } bind } ? Outer?.MovingBy(bind) : null;
    }

    /// <summary>Whether a value holds something: a flag that's on, or a text, picture, number or list that isn't empty.</summary>
    private bool Holds(string name) => this[name] is not (null or false or 0 or 0f or "");

    /// <summary>Whether what goes by a gate is there.</summary>
    public bool Opens(MenuGate gate)
    {
        if (gate.Is is not { } can)
            return Holds(gate.Bind) != gate.Inverted;
        var value = this[gate.Bind];
        return (value is string its ? can.Contains(its) : value is int or float or bool && can.Any(n => MenuBinding.Number(value) == MenuGate.NumberOf(n))) != gate.Inverted;
    }

    public bool Is(MenuValue<bool>? value) => value is { } its && (its.Bind is { } bind ? MenuBinding.Number(this[bind]) != 0 : its.Given == true);

    public int? Whole(MenuValue<int>? value) => value is not { } its ? null
        : its.Bind is { } bind ? (int)Math.Clamp(MathF.Round(MenuBinding.At(its, MenuBinding.Number(this[bind], its)), MidpointRounding.AwayFromZero), -MenuRecord.Furthest * 4, MenuRecord.Furthest * 4) : its.Given;

    public MenuSize? Size(MenuValue<MenuSize>? value)
    {
        if (value is not { Bind: { } bind } its)
            return value?.Given;
        var size = MenuBinding.At(its, MenuBinding.Number(this[bind], its));
        return size.Kind == MenuSizeKind.Pixels ? size with { Value = Math.Clamp(MathF.Round(size.Value, MidpointRounding.AwayFromZero), 0, MenuRecord.Furthest) } : size;
    }

    /// <summary>What a property that has nothing between two of its stops is: what it's given, what it is at the stop it goes by, or what the model has. Null for nothing.</summary>
    public RecordId? Picked(MenuValue<RecordId>? value)
    {
        if (value is not { Bind: { } bind } its)
            return value?.Given;
        return its.Stops is { Count: > 0 } stops ? stops[MenuBinding.StopOf(this[bind], its)].Value : this[bind] as RecordId? ?? its.Given;
    }

    /// <summary>What an element's press asks the game for, which in a part is a command that it's told, or null for nothing.</summary>
    public MenuCommandInfo? Command(string name) => Held is null ? Known.Command(name) : Known.Command(name) is not null && Held.Of(name) is { Given.Text: { } told } ? Outer?.Command(told) : null;

    /// <summary>A track that's known here, by what it's called to the whole menu. One that isn't is itself, which nothing is on.</summary>
    public string TrackOf(string name) => MovingBy(name) is { IsTrack: true, Name: var its } ? its : Prefix + name;

    /// <summary>A colour of an element's own, where it doesn't move, or null for none.</summary>
    public Rgba? Colour(MenuValue<Rgba>? value)
    {
        if (value is not { Bind: { } bind } its)
            return value?.Given;
        return MovingBy(bind) is not null ? null : this[bind] switch { Rgba given => given, null => null, var at => MenuBinding.Colour(MenuBinding.At(its, MenuBinding.Number(at, its))) };
    }

    /// <summary>A number of an element's own, whether or not it moves.</summary>
    public MenuNumber Number(MenuValue<float>? value, float otherwise) => Now(value, otherwise) is { } now ? new(now) : new(0, value, MovingBy(value!.Value.Bind!)!.Value);

    /// <summary>A number of an element's own, or null for one that goes by a moving value, whose is asked for as it's drawn.</summary>
    public float? Now(MenuValue<float>? value, float otherwise)
    {
        if (value is not { } its)
            return otherwise;
        if (its.Bind is not { } bind)
            return MenuBinding.Finite(its.Given ?? otherwise);
        return MovingBy(bind) is not null ? null : MenuBinding.At(its, MenuBinding.Number(this[bind], its));
    }
}
