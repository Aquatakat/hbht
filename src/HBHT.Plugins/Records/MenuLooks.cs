namespace HBHT.Plugins.Records;

/// <summary>The menu looks that the code draws by, for what isn't a menu but is text on the screen all the same (docs/systems/menus.md#looks).</summary>
public static class MenuLooks
{
    public static readonly RecordId CreditsHeading = Look("credits_heading"), CreditsName = Look("credits_name"), CreditsEnd = Look("credits_end"), Caption = Look("caption");

    private static RecordId Look(string name) => RecordId.Named(RecordTypes.MenuLook, name);
}
