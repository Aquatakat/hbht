namespace HBHT.Plugins.Records;

/// <summary>
/// A switch of a mod's own for the player, on the options' Mods page (docs/systems/menus.md#a-players-switches). It's for how things look: a menu shows it, or shows something by it, and nothing that the game plays by
/// can. What the player has set is in their settings, and in no save.
/// </summary>
/// <param name="Name">What the options call it.</param>
/// <param name="Values">What it can be, in order, or null for on and off.</param>
/// <param name="Start">The <see cref="SettingChoice.Key"/> of what it is until the player sets it, or null for the first: on, for one with no values of its own.</param>
/// <param name="Control">A button that steps it while the player walks about, or null for none.</param>
/// <param name="Order">Its place among its mod's in the options, the lowest first. Those with none come last, by their IDs.</param>
public sealed record SettingRecord(RecordId Id, string Name, IReadOnlyList<SettingChoice>? Values = null, string? Start = null, SettingControl? Control = null, int? Order = null)
{
    /// <summary>What one with no values of its own is.</summary>
    public const string On = "on", Off = "off";

    /// <summary>The most that one can be set to.</summary>
    public const int MostValues = 20;

    private static readonly IReadOnlyList<SettingChoice> OnAndOff = [new(On, "On"), new(Off, "Off")];

    /// <summary>What it can be.</summary>
    public IReadOnlyList<SettingChoice> Choices() => Values is { Count: > 0 } its ? its : OnAndOff;

    /// <summary>Whether it's only on or off, which a menu has as a flag.</summary>
    public bool IsSwitch() => Values is not { Count: > 0 };
}

/// <summary>One of what a setting can be.</summary>
/// <param name="Key">What the settings file and a menu's <c>is</c> call it.</param>
/// <param name="Name">What the options call it.</param>
public sealed record SettingChoice(string Key, string Name);

/// <summary>What a setting is stepped by to begin with, by the names that menus have for buttons (<see cref="MenuButtonNames"/>). The player can change it on the Controls page. One that something else has already is nothing.</summary>
/// <param name="Key">A key, or a button of the mouse: <c>key.h</c>.</param>
/// <param name="Button">A controller's button: <c>pad.view</c>.</param>
public sealed record SettingControl(string? Key = null, string? Button = null);
