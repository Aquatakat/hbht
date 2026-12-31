using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>The types of records and assets in groups, for a list of them that's looked through rather than searched. A type that's in none is in the last, so that a new one is there all the same.</summary>
public static class TypeGroups
{
    /// <summary>What the last group is called, which has whatever the others don't.</summary>
    public const string Rest = "Rules and other";

    private static readonly (string Name, string[] Types)[] Groups =
    [
        ("Story", [RecordTypes.Script, RecordTypes.Flag, RecordTypes.Journal, RecordTypes.Trigger, RecordTypes.Lua, RecordTypes.Backdrop]),
        ("People and things", [RecordTypes.Entity, RecordTypes.Item, RecordTypes.Shop, RecordTypes.Loot, RecordTypes.ContainerKind, RecordTypes.Recipe]),
        ("World", [RecordTypes.MapSet, RecordTypes.Chunk, RecordTypes.MapObject, RecordTypes.Fill, RecordTypes.Wanderers, RecordTypes.Terrain, RecordTypes.WorldMap, RecordTypes.Weather, RecordTypes.Sky, RecordTypes.Footsteps, RecordTypes.Camping, RecordTypes.Calendar]),
        ("Cinematics", [RecordTypes.Cinematic, RecordTypes.Shot, RecordTypes.CameraMove, RecordTypes.Credits, RecordTypes.Title]),
        ("Models and pictures", [RecordTypes.Scene, RecordTypes.Actor, RecordTypes.Animation, RecordTypes.Request, RecordTypes.Grip, RecordTypes.Expression, RecordTypes.Image, RecordTypes.Texture, RecordTypes.Emitters, RecordTypes.Collision]),
        ("Menus", [RecordTypes.Menu, RecordTypes.MenuStyle, RecordTypes.MenuLook, RecordTypes.Setting, RecordTypes.Font, RecordTypes.Typeface]),
        ("Sound", [RecordTypes.Sequence, RecordTypes.Sample, RecordTypes.Sounds]),
        ("Magic and skills", [RecordTypes.Spell, RecordTypes.School, RecordTypes.Element, RecordTypes.Aspect, RecordTypes.Magic, RecordTypes.Skill, RecordTypes.WeaponSkill, RecordTypes.Stat, RecordTypes.Progression]),
    ];

    /// <summary>Some types in their groups, those with none left out.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<string> Types)> Of(IEnumerable<string> types)
    {
        var left = types.Distinct().ToList();
        var found = new List<(string, IReadOnlyList<string>)>();
        foreach (var (name, all) in Groups)
        {
            if (all.Where(left.Contains).ToList() is { Count: > 0 } here)
                found.Add((name, here));
            left.RemoveAll(all.Contains);
        }
        if (left.Count > 0)
            found.Add((Rest, [.. left.OrderBy(FieldWords.TypeName, StringComparer.Ordinal)]));
        return found;
    }
}
