using HBHT.Core.Scripts;
using HBHT.Plugins.Records;

namespace HBHT.Core.Audio;

/// <summary>What a script's sounds play (<c>Dialogue.ExecuteCommand</c>): all for five seconds.</summary>
public static class ScriptSounds
{
    /// <summary>The one-shot a cue plays, or none if the sounds don't have it.</summary>
    public static OneShot? For(SoundsRecord sounds, SoundCue cue) => cue.Sound switch
    {
        ScriptSound.Named when cue.Named is { } named => new OneShot(named, OneShot.LongTicks),
        ScriptSound.GoldGained => new OneShot(sounds.GoldGained, OneShot.LongTicks),
        ScriptSound.GoldPaid => new OneShot(sounds.GoldPaid, OneShot.LongTicks),
        ScriptSound.Experience => new OneShot(sounds.Experience, OneShot.LongTicks),
        _ => null,
    };
}
