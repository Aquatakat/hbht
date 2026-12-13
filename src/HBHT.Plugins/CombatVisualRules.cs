using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a battle's visuals and the skills a battle reads ask of their fields (docs/systems/combat-actions.md#what-the-bodies-hold), which their shapes
/// alone can't say: an asset of the kind it's drawn as, ten digits, locators an actor can have, a body of an actor that takes room, a
/// flask's skill a character holds, and weapons that strike in melee only on a weapon skill. Assets are checked by their kind, as the other
/// records' are, not looked for: a plugin's assets are files the importer or a mod puts beside its records.
/// </summary>
internal static class CombatVisualRules
{
    /// <summary>The digits a number over a head is made of, 0 to 9.</summary>
    private const int DigitCount = 10;

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        CombatRecord combat => Combat(combat),
        SkillRecord { StrikesInMelee: true } skill when skill.Id.Type != RecordTypes.WeaponSkill =>
            [("strikesInMelee", "Only a weapon skill has weapons to strike in melee.")],
        _ => [],
    };

    private static IEnumerable<(string, string)> Combat(CombatRecord combat)
    {
        if (combat.FlaskSkill is { } skill)
        {
            if (skill.Type != RecordTypes.WeaponSkill)
                yield return ("flaskSkill", $"A flask's throw trains a weapon skill, and {skill} isn't one.");
            else if (SkillSlots.Slot(skill) is null)
                yield return ("flaskSkill", $"A character holds the base weapon skills alone (docs/hardcoded-content.md), so {skill} can't train.");
        }
        if (combat.Visuals is not { } visuals)
        {
            yield return ("visuals", "A battle needs its visuals: the flask, the notes, the ring, the aim, the digits, the locators and a body for none.");
            yield break;
        }
        foreach (var (path, scene) in new[] { ("flask", visuals.Flask), ("notes", visuals.Notes), ("ring", visuals.Ring), ("aim", visuals.Aim) })
        {
            if (scene.Type != RecordTypes.Scene)
                yield return ($"visuals.{path}", $"It's drawn as a scene, and {scene} isn't one.");
        }
        if (visuals.Digits.Count != DigitCount)
            yield return ("visuals.digits", $"A number is made of the {DigitCount} digits, 0 to 9.");
        for (var i = 0; i < visuals.Digits.Count; i++)
        {
            if (visuals.Digits[i].Type != RecordTypes.Texture)
                yield return ($"visuals.digits[{i}]", $"A digit is a texture, and {visuals.Digits[i]} isn't one.");
        }
        var locators = visuals.Locators;
        foreach (var (path, locator) in new[] { ("hand", locators.Hand), ("arm", locators.Arm), ("bow", locators.Bow), ("head", locators.Head) })
        {
            if (locator is < 0 or > ushort.MaxValue)
                yield return ($"visuals.locators.{path}", "A locator is an actor's, numbered from 0 as a u16.");
        }
        var body = visuals.NoBody;
        if (body.Actor.Type != RecordTypes.Actor)
            yield return ("visuals.noBody.actor", $"A body is an actor's, and {body.Actor} isn't one.");
        if (body.Radius <= 0 || body.Scale <= 0)
            yield return ("visuals.noBody", "A body takes room: its radius and scale are above 0.");
    }
}
