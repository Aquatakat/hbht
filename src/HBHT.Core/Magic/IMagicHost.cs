using HBHT.Core.Calendar;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Magic;

/// <summary>
/// What effects need of the battle they're cast in, beyond the characters and combatants: its part of the day, its weather,
/// fleeing, the placed point, and what the player is shown. <see cref="Battle"/> is one; trek has none, and the effects that need
/// one do nothing there.
/// </summary>
public interface IMagicHost
{
    /// <summary>The combatants in play, whom Darkness and Light reach.</summary>
    IEnumerable<Combatant> Combatants { get; }

    /// <summary>The battle's part of the day, which the cast's chance reads (<c>World+2</c>).</summary>
    PartOfDay PartOfDay { get; }

    /// <summary>Holds the battle at night or by day (<c>Entity.SetLight</c>: <c>World.LockPartOfDay</c>, <c>World+2</c>).</summary>
    void HoldPartOfDay(PartOfDay partOfDay);

    /// <summary>Lets the part of the day go again, back to the battle's own (<c>World.UnlockPartOfDay</c>, <c>Combat.Current[0]</c>).</summary>
    void ReleasePartOfDay();

    /// <summary>The moon's phase, 0–3, which a Lunar caster's chance reads (<c>World+3</c>).</summary>
    int MoonPhase { get; }

    /// <summary>Holds combat's class of bad weather (<c>World+4</c>) while an effect lasts: Wind on an ally, at none.</summary>
    void HoldWeatherClass(int weatherClass);

    /// <summary>Lets go of a <see cref="HoldWeatherClass"/> as its effect ends, then sets the class if <paramref name="atEnd"/> names one.</summary>
    void ReleaseWeatherClass(bool held, int? atEnd);

    /// <summary>The Troubadour's bonus in play (<c>Combat.Current+0x13</c>), 0 with none.</summary>
    int TroubadourBonus { get; }

    /// <summary>Whether reserves are still to come, while the most enemies disabled at once holds (<c>Combat+7 != 0xC</c>).</summary>
    bool ReservesLeft { get; }

    /// <summary>The first combatant whose sheet is <paramref name="sheet"/>, if it's in the battle.</summary>
    Combatant? CombatantOf(Characters.Character sheet);

    /// <summary>A combatant leaves as one who flees, if the battle allows it (<c>Combatant.Leave</c>). Whether it left.</summary>
    bool Flee(Combatant combatant);

    /// <summary>The caster moves to the placed point if no one stands there (<c>Entity.Teleport</c>). Whether it moved.</summary>
    bool Teleport(Combatant caster);

    /// <summary>
    /// Whether someone in the battle bars an effect (<see cref="EntityCombat.Bars"/>), so it doesn't land: the Shadow, healing
    /// (<c>Entity.HealPercent</c>, <c>0x800715DC</c>) and Teleportation.
    /// </summary>
    bool Bars(Effect effect) => false;

    /// <summary>Shows the target's details at the cast's level (Sense Aura, <c>0x80070070</c>).</summary>
    void SenseAura(Combatant target, int level, SenseAuraEffect shows);

    /// <summary>Shows the moon's or the sun's phase on the HUD (<c>0x800254C8</c>, <c>0x800254B4</c>).</summary>
    void RevealPhase(bool sun);

    /// <summary>
    /// A blast or a corrosion bursts about a cell (<c>Combatant.FlaskExplosion</c>, <c>0x800652F8</c>), as a flask, or any spell or potion
    /// that carries one (docs/systems/magic.md#how-effects-land), lands: each living combatant in play within it takes its share of <paramref name="damage"/>
    /// (<see cref="EffectRules.Share"/>), or with a corrosion's strength drawn, has its protection changed for a while instead. Trek has
    /// nothing to burst.
    /// </summary>
    /// <param name="target">The one it landed on, whose own share lands again as the blow does.</param>
    /// <param name="source">The spell or potion it's from, whose record the corrosion leaves and whose visual it shows.</param>
    /// <param name="damage">The blast's dice, rolled already; 0 with no blast.</param>
    /// <param name="blast">The blast, whose share comes off Stamina rather than hit points for Sleep Gas; null for a corrosion alone.</param>
    /// <param name="corrode">A corrosion, whose strength is to draw: the Acid flask's.</param>
    /// <param name="timer">How long the corrosion lasts, in the clock's ticks.</param>
    /// <param name="centre">The cell it bursts about; null for the target's.</param>
    void Burst(Combatant target, RecordId source, int damage, BlastEffect? blast, CorrodeEffect? corrode, uint timer, (int X, int Z)? centre)
    {
    }

    /// <summary>A line for the battle's log.</summary>
    void Log(string line);
}
