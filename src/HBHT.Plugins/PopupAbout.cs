namespace HBHT.Plugins;

/// <summary>What a popup is about, which its menu goes by, by name (docs/systems/menu-models.md#popup).</summary>
public enum PopupAbout
{
    /// <summary>Anything else: a message wherever it is, or a question over the world.</summary>
    Anything,
    /// <summary>What a trap did, with a line for each it hurt.</summary>
    Trap,
    /// <summary>How making something, or healing someone, went.</summary>
    Making,
    /// <summary>That there's something here that must be taken.</summary>
    MustTake,
    /// <summary>A question in the pause menu.</summary>
    Question,
    /// <summary>One that says first what an answer would lose.</summary>
    Warning,
    /// <summary>The save and load screens' question.</summary>
    Save,
    /// <summary>How many to sell, or to drop.</summary>
    Amount,
}
