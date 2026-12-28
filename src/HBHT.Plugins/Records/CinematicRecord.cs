using System.Numerics;

namespace HBHT.Plugins.Records;

/// <summary>
/// One of the four pre-animated cinematics (<c>aidyn:cinematic/0</c> to <c>/3</c>: the opening, the Shadow's, Roog's and
/// the ending), from the cinematic table in the code segment (<c>Cinematics.cpp</c>), with its captions and its title
/// from the DB. A cinematic plays its shots in order, each a scene's animation through the scene's own camera.
/// </summary>
/// <param name="Name">What the Theatre menu lists it as once <paramref name="Done"/> is set, or null if it isn't listed.</param>
/// <param name="Shots">The shots it plays, in order.</param>
/// <param name="Done">Set when it ends or is skipped, including when the Theatre menu plays it again.</param>
/// <param name="Aspect">
/// The shape its shots are framed for, width over height: the original's are all 4:3, the console's screen, and their
/// sets end beyond it, with actors waiting there for the camera. The runtime pillarboxes or letterboxes it to fit.
/// </param>
public sealed record CinematicRecord(RecordId Id, string? Name, IReadOnlyList<CinematicShot> Shots, [property: RefersTo(RecordTypes.Flag)] RecordId Done,
    float Aspect = CinematicRecord.ConsoleAspect)
{
    /// <summary>The console's screen, 4:3, which the original's cinematics are framed for.</summary>
    public const float ConsoleAspect = 4f / 3;
}

/// <summary>
/// A cinematic's shot. Its times are in ticks from the shot's start. It's either baked, one of the original's: a scene and the animation that drives all of it, camera and all; or composed of the game's own places and
/// people, a <see cref="ShotRecord"/>, which is the port's.
/// </summary>
/// <param name="Scene">The scene the animation drives, whose camera the shot is seen through. A baked shot's.</param>
/// <param name="Animation">The Borg6 that animates the shot. A baked shot's.</param>
/// <param name="Length">How long the shot lasts.</param>
/// <param name="Music">The sequence that starts with the shot and plays through it, or null for none of its own.</param>
/// <param name="Near">
/// The camera's near plane, a baked shot's, which the table sets for the shot in place of its scene's Borg3 camera's (0.1, 0.01 or
/// 0.25).
/// </param>
/// <param name="Far">The camera's far plane, a baked shot's, in place of the Borg3's (1000 or 25).</param>
/// <param name="Captions">What's said, shown in the caption box at the foot of the screen.</param>
/// <param name="Fades">The screen fading to a colour and back.</param>
/// <param name="MusicGoesOn">
/// Whether the music of the shot before plays on through the cut into this one, with no break. Only a shot after the first, with no
/// music of its own, has this. The port's own: each of the original's shots starts its music.
/// </param>
/// <param name="Shot">What's shown, for a composed shot, in place of a scene, an animation and planes.</param>
/// <param name="Dissolve">
/// How many ticks it dissolves in over from the shot before it, which goes on through its own last ticks meanwhile, so that this one starts as much sooner and the cinematic is as much shorter. The first shot dissolves in from
/// the game as it was. Left out, it's a cut. The port's own: the original's shots all cut.
/// </param>
/// <param name="Sounds">What's heard beside the music, of a baked shot or a composed one, over what a composed one is heard to do by itself. The port's own: the original's have none.</param>
public sealed record CinematicShot(
    [property: RefersTo(RecordTypes.Scene)] RecordId? Scene,
    [property: RefersTo(RecordTypes.Animation)] RecordId? Animation,
    int Length,
    [property: RefersTo(RecordTypes.Sequence)] RecordId? Music,
    float Near,
    float Far,
    IReadOnlyList<CinematicCaption> Captions,
    IReadOnlyList<CinematicFade> Fades,
    bool MusicGoesOn = false,
    [property: RefersTo(RecordTypes.Shot)] RecordId? Shot = null,
    int Dissolve = 0,
    IReadOnlyList<CinematicSound>? Sounds = null)
{
    /// <summary>How many pictures it draws: its scene's times 2 to its length less 2, as the original's do.</summary>
    public int Pictures() => (int)Math.Clamp((long)Length - 3, 0, int.MaxValue);

    /// <summary>
    /// How many ticks each of a cinematic's shots does dissolve in over: what it says, as far as its own pictures and those of the shot before it go, less those it dissolves in over itself, so that there are never more
    /// than two at once. One that's dissolved from is seen by itself for a picture at least.
    /// </summary>
    public static IReadOnlyList<int> Dissolves(IReadOnlyList<CinematicShot> shots)
    {
        var ticks = new int[shots.Count];
        for (var i = 0; i < ticks.Length; i++)
        {
            var most = i == 0 ? shots[0].Pictures() : Math.Min(shots[i].Pictures(), shots[i - 1].Pictures() - Math.Max(1, ticks[i - 1]));
            ticks[i] = Math.Clamp(shots[i].Dissolve, 0, Math.Max(0, most));
        }
        return ticks;
    }
}

/// <summary>A caption: a line shown from <paramref name="Start"/> until <paramref name="End"/>.</summary>
/// <param name="Start">The tick of the shot it appears.</param>
/// <param name="End">The tick of the shot it goes.</param>
/// <param name="Text">
/// What it says. <c>{player}</c> stands for the party leader's name, as in a script's text, and <c>{PLAYER}</c> for it in capitals.
/// The original's captions say "Alaron" and "ALARON" there, which it replaces as it plays them (<c>Text.ReplaceAll</c>, <c>0x800548f0</c>).
/// </param>
public sealed record CinematicCaption([property: KeepZero] int Start, [property: KeepZero] int End, string Text);

/// <summary>
/// A sound that's put in a shot (docs/systems/cinematics.md#sounds). It's heard for as long as it lasts, whatever is seen by then, as a caption's read: a cut or a dissolve doesn't end it, and only the cinematic's end does.
/// </summary>
/// <param name="Sound">The sound: any that the game has, or a mod's own.</param>
/// <param name="Start">The tick of the shot it begins on.</param>
/// <param name="Length">How many ticks it goes on for. One that's over sooner by itself begins again, and one that isn't is cut short. Left out, it plays once, for as long as it lasts.</param>
/// <param name="Volume">How loud it is, a share of the loudest there is, which is as loud as the game plays its own. Left out, it's that.</param>
/// <param name="FadeIn">How many ticks it takes to come in.</param>
/// <param name="FadeOut">How many ticks it dies away over, its last.</param>
/// <param name="On">Whom or what of a composed shot's cast it comes from, by their key, wherever they go: the nearer the camera the louder, and to the side they're seen on.</param>
/// <param name="Position">Where in a composed shot it comes from, or beside <paramref name="On"/>, how far from there, turned as they are. With neither it's heard everywhere the same.</param>
public sealed record CinematicSound(
    [property: RefersTo(RecordTypes.Sequence)] RecordId Sound,
    [property: KeepZero] int Start,
    int? Length = null,
    float? Volume = null,
    int FadeIn = 0,
    int FadeOut = 0,
    string? On = null,
    Vector3? Position = null);

/// <summary>The colour a cinematic's fade goes to. <see cref="Clear"/> fades from the colour on screen back to the picture.</summary>
public enum CinematicFadeColor
{
    Clear,
    Black,
    White,
    Red,
}

/// <summary>A fade during a shot, from <paramref name="Start"/> over <paramref name="Length"/>, its colour held <paramref name="Hold"/> more.</summary>
/// <param name="Color">The colour it fades to.</param>
/// <param name="Start">The tick of the shot it begins.</param>
/// <param name="Length">How many ticks it takes to reach the colour.</param>
/// <param name="Hold">How many more ticks the colour stays.</param>
public sealed record CinematicFade(CinematicFadeColor Color, [property: KeepZero] int Start, int Length, int Hold);
