namespace HBHT.Plugins.Records;

/// <content>The ops of menus that mods make (docs/systems/menus.md#a-menu-of-a-mods-own).</content>
public partial record ScriptOp
{
    /// <summary>
    /// A menu of a mod's own comes up: once trek next has nothing up, as a conversation's end or a closed window leaves it, or from a menu's own command over that menu at once. In a battle there's none.
    /// </summary>
    /// <param name="Menu">The menu, whose kind is <see cref="MenuKind.Custom"/>.</param>
    /// <param name="Values">What its values are as it comes up, by name, in place of what they start as.</param>
    public sealed record MenuOpen([property: RefersTo(RecordTypes.Menu)] RecordId Menu, IReadOnlyDictionary<string, MenuGiven>? Values = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    /// <summary>The menu of a mod's own that was opened last closes, or doesn't come up after all.</summary>
    public sealed record MenuClose : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }

    /// <summary>One of the values of the menu that was opened last becomes something else.</summary>
    /// <param name="Value">The value, by the name the menu declares it by.</param>
    /// <param name="To">What it becomes: words, a picture's ID, a number, or true or false.</param>
    /// <param name="Rows">For a list, its rows, each with its values by name. With neither, it's emptied.</param>
    public sealed record MenuSet(string Value, MenuGiven? To = null, IReadOnlyList<IReadOnlyDictionary<string, MenuGiven>>? Rows = null) : ScriptOp
    {
        protected override OpUse Places() => OpUse.Effect | OpUse.Trigger;
    }
}
