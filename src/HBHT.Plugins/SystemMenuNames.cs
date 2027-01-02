namespace HBHT.Plugins;

/// <summary>Where the System tab's pages are up, which their menus go by, by name (docs/systems/menu-models.md#system).</summary>
public enum SystemPlace
{
    /// <summary>The pause menu's System tab, out walking about.</summary>
    Trek,
    /// <summary>The pause menu's System tab, in a battle.</summary>
    Battle,
    /// <summary>The title screen.</summary>
    Title,
    /// <summary>The short pause, over a cinematic, a cut-scene, a conversation or a battle that's going on.</summary>
    ShortPause,
}

/// <summary>What the System tab shows: its list, or a screen it opened.</summary>
public enum SystemPage
{
    List,
    Options,
    Saves,
    Rename,
    Theatre,
}

/// <summary>The System tab's rows (<c>WidgetOptionsMenu::MakeScrollList</c>).</summary>
public enum SystemItem
{
    LoadGame,
    SaveGame,
    Options,
    Theater,
    Credits,
    Help,

    /// <summary>Combat's alone, while the party can flee.</summary>
    Flee,

    /// <summary>The title's alone: the name entry, then a new game (<c>IntroMenu::ProcessIntroMenu</c>).</summary>
    NewGame,

    /// <summary>The port's, last in every list: the title's quits at once, and the pause menu's asks where to go.</summary>
    Quit,

    /// <summary>The short pause's over a cinematic, first in its list: the cinematic is skipped. The port's.</summary>
    Skip,

    /// <summary>The title's, under its version, once a newer release is found: the program updates itself to it (docs/systems/updates.md). The port's.</summary>
    Update,

    /// <summary>The title's, above Quit Game: the mods page, in the game's place (docs/systems/mods.md#the-mods-page). The port's.</summary>
    Mods,
}

/// <summary>The options menu's pages.</summary>
public enum OptionsPage
{
    /// <summary>The pages' links, and in a game Rename Character.</summary>
    Main,

    /// <summary>The original's volumes, with their rope bars.</summary>
    Audio,

    /// <summary>The window, and how the 3D world is drawn into it.</summary>
    Video,

    /// <summary>The port's settings that go beyond the original's look and feel.</summary>
    Enhancements,

    /// <summary>The controls' bindings, on the keyboard and mouse or on a controller (ADR 0026).</summary>
    Controls,

    /// <summary>The settings that mods have, under each mod's name. It's there only where one has any.</summary>
    Mods,
}

/// <summary>What an options row is, which says how it's drawn and what the stick and A do on it.</summary>
public enum OptionKind
{
    /// <summary>A volume, drawn as the original's rope bar under its label: the stick's left and right step it.</summary>
    Volume,

    /// <summary>A setting with named values beside its label: the stick's left and right, or A, change it.</summary>
    Choice,

    /// <summary>A row that opens something: another page, or the name entry. A opens it.</summary>
    Link,

    /// <summary>A control's binding on the Controls page: A waits for an input to bind, and the menus' Appraise clears it.</summary>
    Binding,

    /// <summary>A row that does something at once, as Reset to Defaults does: A carries it out.</summary>
    Command,
}

/// <summary>Which of the options a row is, whatever it's called, so that a menu can put it where it likes.</summary>
public enum OptionSetting
{
    // The first page's.
    Audio, Video, Enhancements, Controls, RenameCharacter, CheckForUpdates,
    // Audio's.
    SoundVolume, MusicVolume,
    // Video's.
    Display, WindowSize, RenderResolution, FrameRateLimit, VSync, AntiAliasing, Renderer,
    // Enhancements'.
    Preset, DrawDistance, ObjectDistance, ModelDetail, RainAndSnow, MenuStyle, MenuFilter, Pace, Movement, TrekCamera, StatusAuras, CombatTurns, CombatCamera, BattleAi,
    // Controls': the device whose they are, each control, and the rest.
    Device, Control, MouseSensitivity, InvertMouseY, InvertCameraY, ResetToDefaults,
    // The way to the mods' page, and each of what's on it.
    Mods, ModSetting,
}

/// <summary>What the save and load screens can do with a save.</summary>
public enum SaveAction
{
    Load,
    Save,
    Delete,
    Exit,
}

/// <summary>What a key of the name entry does.</summary>
public enum NameKey
{
    /// <summary>Writes a letter, a digit or a sign.</summary>
    Letter,
    /// <summary>Rubs out the last letter.</summary>
    RubOut,
    /// <summary>Goes back with the name as it was.</summary>
    Cancel,
    /// <summary>Takes the name.</summary>
    Ok,
}
