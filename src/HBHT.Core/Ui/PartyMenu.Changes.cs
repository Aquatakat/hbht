using HBHT.Plugins;

namespace HBHT.Core.Ui;

/// <summary>
/// What the header and the lists change over by, counted for the menu, which moves and fades them (docs/systems/menus.md#the-party-tabs-menus): the original's widgets each start a tween where
/// something changes, and the menu knows only what is and what was.
/// </summary>
public sealed partial class PartyMenu
{
    private readonly int[] _slotChanges = new int[Enum.GetValues<EquipmentSlot>().Length];

    // The lists the stick steps through, in order.
    private IReadOnlyList<PartyList> _lists = Enum.GetValues<PartyList>();

    /// <summary>How many lists on from the first the one shown is, which goes on up past the last to the first again, and below 0 the other way: which way the lists slide (<c>PartyMenu.ListsSlide</c>, <c>0x80031620</c>).</summary>
    public int ListNumber { get; private set; }

    /// <summary>How many times the rows have been made afresh.</summary>
    public int Refreshes { get; private set; }

    /// <summary>
    /// How many times the header's numbers have changed over: for a new member, or for anything that changes the member shown, a potion drunk among them. The original has them do so even where they come out the
    /// same (<c>PartyMenu.HealthGoldChange</c>, <c>0x8003be5c</c>).
    /// </summary>
    public int NumberChanges { get; private set; }

    /// <summary>
    /// How many times a slot of the silhouette has changed over (<c>PartyMenu.EquipmentChange</c>, <c>0x8003e374</c>). After an item is put on or taken off it's a slot whose item differs, as the original's. After a
    /// member change it's only a slot that one member wears something in and the other doesn't, one worn item changing to another at once: the user's choice.
    /// </summary>
    public int SlotChanges(EquipmentSlot slot) => _slotChanges[(int)slot];

    /// <summary>What each of the silhouette's slots shows now: an icon, or null for an empty one.</summary>
    public IReadOnlyList<RecordId?> WornIcons => [.. Enum.GetValues<EquipmentSlot>().Select(s => WornIcon(s, Shown))];

    /// <summary>The header's numbers change over.</summary>
    public void ChangeNumbers() => NumberChanges++;

    /// <summary>
    /// The header's numbers and the silhouette change over from what its slots wore, for another member or after A did something to the inventory
    /// (<c>PartyMenu.InventoryA</c>, <c>0x80035fa0</c>, which ends with <c>EquipmentChange</c> and <c>HealthGoldChange</c>).
    /// </summary>
    /// <param name="isOther">Whether it's another member's.</param>
    private void ChangeHeader(IReadOnlyList<RecordId?> before, bool isOther)
    {
        ChangeNumbers();
        for (var i = 0; i < _slotChanges.Length; i++)
        {
            var now = WornIcon((EquipmentSlot)i, Shown);
            if (isOther ? before[i] is null != now is null : before[i] != now)
                _slotChanges[i]++;
        }
    }
}
