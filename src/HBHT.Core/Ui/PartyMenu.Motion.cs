using HBHT.Core.Characters;
using HBHT.Plugins;

namespace HBHT.Core.Ui;

/// <summary>The header's numbers as they stood, which a change crossfades from: the hit points, their maximum and the level.</summary>
public readonly record struct HeaderNumbers(int Hp, int MaxHp, int Level)
{
    /// <summary>A member's, or none's, all 0.</summary>
    public static HeaderNumbers Of(Character? member) => member is null ? default : new(member.Hp, member.MaxHp, member.Level);

    /// <summary>The share of the bar these hit points fill, of <paramref name="width"/>.</summary>
    public int Bar(int width) => PartyMenu.HealthBar(Hp, MaxHp, width);
}

public sealed partial class PartyMenu
{
    /// <summary>
    /// The frames the header takes to change over to a new member (<c>PartyMenu.PortraitsChange</c>, <c>0x8003b3cc</c>):
    /// the portraits move and resize, and the name, numbers, icons and worn items crossfade. A change to the member shown's
    /// numbers or worn items takes the same (<c>PartyMenu.HealthGoldChange</c>, <c>0x8003be5c</c>;
    /// <c>PartyMenu.EquipmentChange</c>, <c>0x8003e374</c>).
    /// </summary>
    public const int MemberFrames = 15;

    /// <summary>The frames a list takes to slide in as the stick changes it, and how far it slides (<c>PartyMenu.ListsSlide</c>, <c>0x80031620</c>).</summary>
    public const int ListFrames = 20, ListDistance = 140;

    /// <summary>
    /// The member shown changing over from those before, with the order the portraits were in, which move from their places
    /// in it: the portraits, the name and the icons.
    /// </summary>
    public MenuBlend<(Character Member, IReadOnlyList<int> Order)> MemberChange { get; } = new(MemberFrames, MenuTween.Ease);

    /// <summary>
    /// The header's numbers crossfading from what they were, and the bar tweening to the ones now
    /// (<c>PartyMenu.HealthGoldChange</c>, <c>0x8003be5c</c>): a member change, or anything that changes the member shown,
    /// a potion drunk among them.
    /// </summary>
    public MenuBlend<HeaderNumbers> NumbersChange { get; } = new(MemberFrames, MenuTween.Ease);

    /// <summary>
    /// The silhouette changing over from what its slots wore, each slot's icon or null where it wore nothing, and whether a member
    /// change did it, rather than an item put on or taken off (<c>PartyMenu.EquipmentChange</c>, <c>0x8003e374</c>).
    /// </summary>
    public MenuBlend<(IReadOnlyList<RecordId?> Icons, bool FromMember)> SlotsChange { get; } = new(MemberFrames, MenuTween.Ease);

    /// <summary>
    /// What a slot shows as the silhouette changes over, the oldest first, and how much of each: an icon, or null for the empty
    /// slot's image; just what it wears if it isn't changing. After an item is put on or taken off, a slot whose item differs
    /// crossfades, as the original's <c>EquipmentChange</c>. After a member change, only a slot one member wears something in and
    /// the other doesn't, one worn item changing to another at once: the user's choice.
    /// </summary>
    public IReadOnlyList<(RecordId? Icon, float Share)> SlotShares(EquipmentSlot slot)
    {
        var shares = new List<(RecordId?, float)>();
        var (icon, share) = (ShownIcon(slot), SlotsChange.Now);
        foreach (var ((icons, fromMember), left) in SlotsChange.Past.Reverse())
        {
            var before = icons[(int)slot];
            if (fromMember ? (before is null) == (icon is null) : before == icon)
            {
                // It shows what it changed to at once.
                share += left;
                continue;
            }
            shares.Insert(0, (icon, share));
            (icon, share) = (before, left);
        }
        shares.Insert(0, (icon, share));
        return shares;
    }

    // The lists the stick steps through, in order.
    private IReadOnlyList<PartyList> _lists = Enum.GetValues<PartyList>();

    /// <summary>
    /// The lists side by side, over and over, so that the last slides on to the first (<see cref="ListAt"/>). A page on moves the
    /// lists right, so the pages go from right to left.
    /// </summary>
    public MenuStrip Strip { get; } = new(ListFrames, MenuTween.Ease);

    /// <summary>The list on a page of the <see cref="Strip"/>.</summary>
    public PartyList ListAt(int page) => _lists[(page % _lists.Count + _lists.Count) % _lists.Count];

    /// <summary>Whether the header, the silhouette or the lists are still changing.</summary>
    public bool Changing => MemberChange.Moving || NumbersChange.Moving || SlotsChange.Moving || Strip.Moving;

    /// <summary>The header's numbers as they stand, which a change to the member shown crossfades from.</summary>
    public HeaderNumbers Numbers => HeaderNumbers.Of(Shown);

    /// <summary>What each of the silhouette's slots wears now: its icon, or null.</summary>
    public IReadOnlyList<RecordId?> WornIcons => [.. Enum.GetValues<EquipmentSlot>().Select(ShownIcon)];

    /// <summary>Starts the whole header and the silhouette changing over from the member shown.</summary>
    private void StartMemberChange()
    {
        if (Shown is { } shown)
            MemberChange.Start((shown, PortraitOrder));
        ChangeNumbers(Numbers);
        SlotsChange.Start((WornIcons, true));
    }

    /// <summary>
    /// Crossfades the header's numbers from <paramref name="before"/> to the member shown's, and tweens the bar, over 15
    /// frames (<c>PartyMenu.HealthGoldChange</c>, <c>0x8003be5c</c>). The original does it always, even where they're the
    /// same, and finishes a change still under way first; the port's goes on under the new one.
    /// </summary>
    public void ChangeNumbers(HeaderNumbers before) => NumbersChange.Start(before);

    /// <summary>
    /// The header's numbers and the silhouette crossfading from how they stood, after A did something to the inventory
    /// (<c>PartyMenu.InventoryA</c>, <c>0x80035fa0</c>, which ends with <c>EquipmentChange</c> and <c>HealthGoldChange</c>).
    /// </summary>
    private void ChangeHeader(HeaderNumbers numbers, IReadOnlyList<RecordId?> slots)
    {
        ChangeNumbers(numbers);
        SlotsChange.Start((slots, false));
    }

    /// <summary>A frame of the member's, the numbers', the silhouette's and the list's changes.</summary>
    private void StepMotion()
    {
        MemberChange.Step();
        NumbersChange.Step();
        SlotsChange.Step();
        Strip.Step();
    }
}
