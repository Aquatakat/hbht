namespace HBHT.Rom.Rig;

/// <summary>
/// The original's map-object memory types, as its chart of remembered objects holds them, which <see cref="CheckpointSave"/> reads
/// and <see cref="PakSaves"/> writes (docs/systems/saves.md).
/// </summary>
internal static class MemoryTypes
{
    public const int PutOut = 0, Opened = 1, Beaten = 5, RandomLine = 9;

    /// <summary>A skill check's memory: the first plus the skill's slot, one of the original's twelve.</summary>
    public const int FirstSkillCheck = 0x49, LastSkillCheck = 0x54;
}
