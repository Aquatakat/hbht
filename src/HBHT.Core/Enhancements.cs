using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Menus;
using HBHT.Core.Movement;
using HBHT.Core.Ui;

namespace HBHT.Core;

/// <summary>What the Enhancements page's Preset row shows: which set of its settings they match, or Custom for neither.</summary>
public enum EnhancementPreset
{
    /// <summary>The N64's look and feel, with the menus through its video out.</summary>
    Original,

    /// <summary>Every enhancement on, at its fullest, but the menus a step smaller rather than smallest, and Battle AI the original's.</summary>
    Enhanced,

    /// <summary>Neither: the player's own mix.</summary>
    Custom,
}

/// <summary>
/// The settings on the options' Enhancements page, which its Preset row sets together (<see cref="EnhancementPreset"/>). The preset isn't
/// kept: it's read from the settings each time, so changing a row turns it to Custom, and changing them all back turns it back.
/// </summary>
public sealed record Enhancements(bool ExtendedDrawDistance, float ObjectDistance, bool NearestDetail, float PrecipitationDensity,
    PickedMenuStyle MenuStyle, UiFilter UiFilter, bool BriskPace, MovementMode Movement, CameraStyle TrekCamera, AuraTurns SpellAuras,
    CombatTurns CombatTurns, CameraStyle CombatCamera, BattleAi BattleAi = BattleAi.Original)
{
    /// <summary>The N64's.</summary>
    public static readonly Enhancements Original = new(ExtendedDrawDistance: false, ObjectDistance: 1, NearestDetail: false,
        PrecipitationDensity: 1, MenuStyle: PickedMenuStyle.Original, UiFilter: UiFilter.VideoOut, BriskPace: false, Movement: MovementMode.Original,
        TrekCamera: CameraStyle.Original, SpellAuras: AuraTurns.Battle, CombatTurns: CombatTurns.Original, CombatCamera: CameraStyle.Original);

    /// <summary>
    /// Every enhancement at its fullest, the user's choice, but for Menu Style at Smaller and the menus through the video out: a new
    /// player's settings (<see cref="Settings()"/>). Battle AI stays the original's, as it's how hard the game is, not how it looks or
    /// feels, and the enhanced one's fights aren't balanced against the original's yet.
    /// </summary>
    public static readonly Enhancements Enhanced = new(ExtendedDrawDistance: true, ObjectDistance: 3, NearestDetail: true,
        PrecipitationDensity: 8, MenuStyle: PickedMenuStyle.Smaller, UiFilter: UiFilter.VideoOut, BriskPace: true, Movement: MovementMode.Modern,
        TrekCamera: CameraStyle.Enhanced, SpellAuras: AuraTurns.EachCharacter, CombatTurns: CombatTurns.StartEarly, CombatCamera: CameraStyle.Enhanced);

    /// <summary>A preset's settings, or null for Custom, which has none of its own.</summary>
    public static Enhancements? Of(EnhancementPreset preset) => preset switch
    {
        EnhancementPreset.Original => Original,
        EnhancementPreset.Enhanced => Enhanced,
        _ => null,
    };

    /// <summary>The Enhancements page's settings as they are.</summary>
    public static Enhancements From(Settings s) => new(s.ExtendedDrawDistance, s.ObjectDistance, s.NearestDetail, s.PrecipitationDensity,
        s.MenuStyle, s.UiFilter, s.BriskPace, s.Movement, s.TrekCamera, s.SpellAuras, s.CombatTurns, s.CombatCamera, s.BattleAi);

    public void ApplyTo(Settings s)
    {
        s.ExtendedDrawDistance = ExtendedDrawDistance;
        s.ObjectDistance = ObjectDistance;
        s.NearestDetail = NearestDetail;
        s.PrecipitationDensity = PrecipitationDensity;
        s.MenuStyle = MenuStyle;
        s.UiFilter = UiFilter;
        s.BriskPace = BriskPace;
        s.Movement = Movement;
        s.TrekCamera = TrekCamera;
        s.SpellAuras = SpellAuras;
        s.CombatTurns = CombatTurns;
        s.CombatCamera = CombatCamera;
        s.BattleAi = BattleAi;
    }

    /// <summary>The preset these match, or Custom.</summary>
    public EnhancementPreset Preset =>
        SameAs(Original) ? EnhancementPreset.Original : SameAs(Enhanced) ? EnhancementPreset.Enhanced : EnhancementPreset.Custom;

    /// <summary>The preset these match where a style that isn't there to be picked is as good as the one that answers to it, or Custom.</summary>
    public EnhancementPreset PresetIn(MenuStyles styles)
    {
        return (Settled(this).SameAs(Settled(Original)), Settled(this).SameAs(Settled(Enhanced))) switch
        {
            (true, _) => EnhancementPreset.Original,
            (_, true) => EnhancementPreset.Enhanced,
            _ => EnhancementPreset.Custom,
        };

        Enhancements Settled(Enhancements e) => e with { MenuStyle = MenuStyles.Pick(styles.Of(e.MenuStyle)) };
    }

    /// <summary>
    /// The camera a battle gets: under Start Early always the enhanced one, whatever the Combat Camera setting kept for when the turns
    /// are the original's again, as its row shows.
    /// </summary>
    private CameraStyle ShownCombatCamera => CombatTurns == CombatTurns.StartEarly ? CameraStyle.Enhanced : CombatCamera;

    /// <summary>Whether these play the same as <paramref name="other"/>: the same, with the combat camera as each shows it.</summary>
    public bool SameAs(Enhancements other) =>
        this with { CombatCamera = ShownCombatCamera } == other with { CombatCamera = other.ShownCombatCamera };
}
