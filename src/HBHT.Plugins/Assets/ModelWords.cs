using System.Text.RegularExpressions;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>
/// What an artist's names mean to the game (docs/formats/animation.md#a-mods-actors): which request an animation is for, and which bone or empty is a hand or the head. They're read by their words, so <c>Armature|Walk_Cycle</c>
/// is a walk and <c>mixamorig:RightHand</c>, <c>hand.R</c> and <c>hand_r</c> are one hand.
/// </summary>
public static partial class ModelWords
{
    /// <summary>The numbers of the game's requests that a model is made for (docs/formats/actors.md).</summary>
    internal const int Idle = 0, Walk = 2, Run = 3, Talk = 4, Cast = 5, Gesture = 6, Hit = 7, Dodge = 8, Die = 9, Helped = 10, Open = 11, FirstAttack = 12, Thrust = 13, Throw = 15, LastAttack = 18, Use = 19, Sneak = 25;

    /// <summary>In place of a number: an attack with no weapon said, which does for every one that has none of its own.</summary>
    internal const int AnyAttack = -1;

    // The first that a name has a word of is what it's for, so that "run attack" is an attack, "hit and die" a death and "standing" no more than a stand.
    private static readonly (int Request, string Key, string[] Words)[] Animations =
    [
        (Die, "die", ["die", "dies", "dying", "death", "dead", "killed", "collapse"]),
        (Dodge, "dodge", ["dodge", "dodges", "block", "evade", "parry", "duck"]),
        (Hit, "hit", ["hit", "hurt", "damage", "damaged", "flinch", "struck", "stagger", "impact"]),
        (Cast, "cast", ["cast", "casting", "spell", "magic"]),
        (Helped, "helped", ["helped", "healed", "cheer", "victory"]),
        (17, "breath", ["breath", "gaze"]),
        (16, "bite", ["bite", "bites", "biting"]),
        (15, "throw", ["throw", "throws", "throwing", "toss"]),
        (14, "shoot", ["shoot", "shoots", "shooting", "bow", "aim"]),
        (13, "thrust", ["thrust", "stab", "claw", "sting", "poke"]),
        (12, "swing", ["swing", "slash", "chop"]),
        (AnyAttack, "attack", ["attack", "attacks", "attacking", "strike", "punch", "kick", "melee"]),
        (Open, "open", ["open", "opening"]),
        (Use, "use", ["use", "using", "interact", "pickup", "pick", "give", "take"]),
        (Sneak, "sneak", ["sneak", "sneaking", "crouch", "creep"]),
        (Talk, "talk", ["talk", "talks", "talking", "speak", "speaking", "chat"]),
        (Gesture, "gesture", ["gesture", "wave", "waving", "point", "nod"]),
        (Run, "run", ["run", "runs", "running", "jog", "sprint", "gallop"]),
        (Walk, "walk", ["walk", "walks", "walking", "trot", "crawl"]),
        (Idle, "idle", ["idle", "stand", "standing", "breathe", "breathing", "still"]),
    ];

    // What programs put about a name, which says nothing.
    private static readonly HashSet<string> Empty = ["armature", "rig", "metarig", "action", "anim", "animation", "cycle", "loop", "looped", "baselayer", "base", "layer", "mixamo", "mixamorig", "com", "place", "in", "inplace"];

    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+")]
    private static partial Regex Word();

    /// <summary>The words of a name, small: <c>["arm", "l"]</c> for <c>Arm.L</c>.</summary>
    internal static List<string> Of(string name) => [.. Word().Matches(name).Select(m => m.Value.ToLowerInvariant())];

    /// <summary>What an animation is for by its name, or null where that can't be told.</summary>
    /// <param name="labels">The requests that mods and the game have, by what they're called: one whose name is just an animation's is what it's for.</param>
    /// <returns>The request, or its number, <see cref="AnyAttack"/> for an attack; what its clip is called for it; and how many of its words say something else.</returns>
    internal static (int Number, RecordId? Request, string Key, int Else)? For(string name, IReadOnlyList<(RecordId Request, string Label)> labels)
    {
        var words = Of(name).Where(w => !Empty.Contains(w)).ToList();
        foreach (var (request, label) in labels)
        {
            if (words.Count > 0 && words.SequenceEqual(Of(label)))
                return request.Namespace == RecordId.BaseNamespace && int.TryParse(request.Key, out var number) ? (number, null, KeyOf(number), 0) : (0, request, string.Join('_', words), 0);
        }
        foreach (var (number, key, known) in Animations)
        {
            if (words.Any(known.Contains))
                return (number, null, key, words.Count(w => !known.Contains(w)));
        }
        return null;
    }

    // What an artist may call each of the engine's grips.
    private static readonly (RecordId Grip, string[] Words)[] GripWords =
    [
        (Grips.Hilt, ["hilt", "sword", "axe", "mace", "club"]), (Grips.Haft, ["haft", "staff", "pole", "spear", "shaft"]), (Grips.Dagger, ["dagger", "knife"]), (Grips.Bow, ["bow"]), (Grips.Shield, ["shield"]),
        (Grips.Handle, ["handle", "bucket", "lantern", "carry"]),
    ];

    /// <summary>Whether an animation is of how the fingers hold something, rather than of something that's done, by its name: <c>Grip Hilt</c>, or just what a grip of a mod's is called.</summary>
    /// <param name="labels">The grips that mods have, by what they're called.</param>
    /// <param name="grip">Which, or null where the rest of its name says none that there is.</param>
    internal static bool IsGrip(string name, IReadOnlyList<(RecordId Grip, string Label)> labels, out RecordId? grip)
    {
        var words = Plain(name);
        grip = null;
        foreach (var (id, label) in labels)
        {
            if (words.Count > 0 && words.SequenceEqual(Plain(label)))
                grip = id;
        }
        if (grip is not null || !Of(name).Any(w => w is "grip" or "grips"))
            return grip is not null;
        grip = words.Count == 0 || words.Any(w => w is "closed" or "close" or "fist") ? Grips.Closed : GripWords.Where(g => words.Any(g.Words.Contains)).Select(g => (RecordId?)g.Grip).FirstOrDefault();
        return true;

        // One made for each hand apart says which.
        static List<string> Plain(string name) => [.. Of(name).Where(w => !Empty.Contains(w) && w is not ("grip" or "grips" or "l" or "r" or "left" or "right" or "hand" or "of" or "the" or "a"))];
    }

    // What a finger is called, and what of the palm bends with them.
    private static readonly HashSet<string> Fingers = ["thumb", "index", "middle", "ring", "pinky", "pinkie", "little", "finger", "fingers", "digit", "claw", "metacarpal", "carpal", "palm"];

    internal static bool IsFinger(string name) => Of(name).Any(Fingers.Contains);

    /// <summary>What a request's clip is called.</summary>
    internal static string KeyOf(int number) => Animations.FirstOrDefault(a => a.Request == number).Key ?? $"request_{number}";

    // ---- Bones and empties -----------------------------------------------------------------------------------------------

    /// <summary>The places on a body that the game puts something at, by the locator it looks for (docs/systems/combat-actions.md#what-the-bodies-hold).</summary>
    internal const int Hand = 0, BowHand = 1, ShieldArm = 2, Head = 3;

    // What isn't the part it's named by: a finger is under the hand, and a control only pulls it about.
    private static readonly HashSet<string> NotIt = ["ik", "fk", "pole", "target", "ctrl", "control", "mch", "org", "twist", "end", "nub", "tip", "thumb", "index", "middle", "ring", "pinky", "finger", "fingers", "band", "hat", "top"];

    /// <summary>
    /// Which locators a bone, a part or an empty is, by its name. An empty may be named for what goes there (<c>weapon</c>, <c>bow</c>, <c>shield</c>), and anything by the game's own name (<c>locator 0</c>); a bone is one by
    /// what it is: the right hand, the left, the left forearm, the head.
    /// </summary>
    internal static IReadOnlyList<int> Places(string name, bool isEmpty)
    {
        if (SceneNames.TryLocator(name, out var locator))
            return locator is >= 0 and < SceneSkeleton.Locators ? [locator] : [];
        var words = Of(name);
        if (words.Any(NotIt.Contains))
            return [];
        if (isEmpty)
        {
            if (words.Contains("weapon") || words.Contains("sword") || words.Contains("grip"))
                return [Hand];
            if (words.Contains("bow"))
                return [BowHand];
            if (words.Contains("shield"))
                return [ShieldArm];
        }
        var (isLeft, isRight) = (words.Contains("l") || words.Contains("left"), words.Contains("r") || words.Contains("right"));
        if (words.Contains("hand") || words.Contains("fist") || words.Contains("palm"))
            return isLeft ? [BowHand, ShieldArm] : isRight ? [Hand] : [];
        if (isLeft && (words.Contains("forearm") || words.Contains("arm") && (words.Contains("fore") || words.Contains("lower"))))
            return [ShieldArm];
        return words.Contains("head") ? [Head] : [];
    }

    // What's about an eye and isn't one.
    private static readonly HashSet<string> NotEye = ["lid", "lids", "brow", "brows", "lash", "lashes", "socket", "corner", "inner", "outer", "upper", "lower", "bottom", "up", "down", "blink", "squint", "bag", "tear", "master"];

    /// <summary>Whether a bone or a part is an eye, by its name: <c>eye.L</c>, <c>Eye_R</c>, <c>mixamorig:LeftEye</c>, <c>eyeball</c>.</summary>
    internal static bool IsEye(string name) => Of(name) is var words && words.Any(w => w is "eye" or "eyes" or "eyeball" or "eyeballs") && !words.Any(w => NotIt.Contains(w) || NotEye.Contains(w));
}
