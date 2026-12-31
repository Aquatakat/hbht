namespace HBHT.Plugins;

/// <summary>What the player is aiming in a battle, which its menu goes by, by name (docs/systems/menu-models.md#battle).</summary>
public enum BattleAiming
{
    /// <summary>Nothing.</summary>
    Nothing,
    /// <summary>An attack, or a skill or a potion used on someone.</summary>
    Attack,
    /// <summary>A bow, a thrown weapon or a flask.</summary>
    Throw,
    /// <summary>A spell at someone, or at a side.</summary>
    Spell,
    /// <summary>A spell's area.</summary>
    Area,
}

/// <summary>What marks someone's portrait in a battle, each over those before it.</summary>
public enum BattleMark
{
    /// <summary>Nothing.</summary>
    Nothing,
    /// <summary>They're fleeing, or have fled.</summary>
    Fleeing,
    /// <summary>The attack that's aimed could be at them.</summary>
    CanAttack,
    /// <summary>The spell that's aimed could be at them.</summary>
    CanCast,
    /// <summary>The attack that's aimed is at them.</summary>
    Attacked,
    /// <summary>The spell that's aimed takes them.</summary>
    Cast,
}

/// <summary>Whose a body on a battle's radar is.</summary>
public enum BattleBody
{
    /// <summary>Whoever's in the middle, which is whose turn it is or whom the camera is on.</summary>
    Middle,
    /// <summary>One of the party's.</summary>
    Party,
    /// <summary>Anyone else.</summary>
    Others,
}

/// <summary>What a spell or a throw that's aimed makes of a body on a battle's radar.</summary>
public enum BattleAimedAt
{
    /// <summary>Nothing is aimed.</summary>
    Unaimed,
    /// <summary>It passes them by.</summary>
    Passed,
    /// <summary>It takes them.</summary>
    Taken,
}
