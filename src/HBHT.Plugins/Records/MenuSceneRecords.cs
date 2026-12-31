using System.Numerics;
using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

// What moves in a menu besides its elements (docs/systems/menus.md#tracks): tracks and what sends them along, the edges that things are cut off at, and 3D scenes.

// ---- What an element cuts off ----------------------------------------------------------------------------------------------

/// <summary>Has an element cut off what's in it at its edges, or further in, or where something in one of the menu's 3D scenes is.</summary>
/// <param name="Left">How far in from the left it cuts. Below 0 it's further out.</param>
/// <param name="Top">How far in from the top.</param>
/// <param name="Right">How far in from the right.</param>
/// <param name="Bottom">How far in from the bottom.</param>
/// <param name="Follow">Sides that go by a part of a scene, and are as far in from that as the numbers here say.</param>
public sealed record MenuClipping(MenuValue<float>? Left = null, MenuValue<float>? Top = null, MenuValue<float>? Right = null, MenuValue<float>? Bottom = null, MenuClipFollow? Follow = null);

/// <summary>What each side of a clip goes by: a part of a 3D scene, by the element that has the scene and the part's name, <c>left_end.left_roller</c>. The side is at the part's middle as it's drawn.</summary>
/// <param name="Left">What the left side goes by.</param>
/// <param name="Top">What the top goes by.</param>
/// <param name="Right">What the right side goes by.</param>
/// <param name="Bottom">What the bottom goes by.</param>
public sealed record MenuClipFollow(string? Left = null, string? Top = null, string? Right = null, string? Bottom = null);

// ---- The game's own screens ------------------------------------------------------------------------------------------------

/// <summary>One of the game's own screens in an element of a menu that holds some, as the pause menu does its tabs. It's in the element's middle, as large as the game draws it, and under what's in the element.</summary>
/// <param name="Show">Which.</param>
/// <param name="Veil">How far what's on it is faded into its paper, from 0 to 1, as on a tab beside the one that's open.</param>
public sealed record MenuScreen([property: OneOf("menuScreen")] string Show, MenuValue<float>? Veil = null);

// ---- Tracks ----------------------------------------------------------------------------------------------------------------

/// <summary>
/// A line that something in the menu goes along, a step each tick, with named places to stop. It's a moving value by its name, and a 3D scene can play its animations by it.
/// </summary>
/// <param name="Stops">The places on it that a transition can send it to, by name. Two that are 30 apart are half a second. One that goes round has none.</param>
/// <param name="Out">The animations that a scene on it plays as it goes up: each from its place to the next one's. A track that no scene is on has none.</param>
/// <param name="Back">The same as it goes down, from the highest. With none, <c>out</c> is played backwards.</param>
/// <param name="Round">Has it go round by itself for as long as the menu is up: from 0, a step each tick, to so many, where it's at 0 again. Whatever goes by it pulses.</param>
public sealed record MenuTrack(IReadOnlyDictionary<string, int>? Stops = null, IReadOnlyList<MenuTrackPiece>? Out = null, IReadOnlyList<MenuTrackPiece>? Back = null, int? Round = null);

/// <summary>An animation along a track.</summary>
/// <param name="At">Where on the track it starts.</param>
/// <param name="Request">For an actor, what's asked of it.</param>
/// <param name="Animation">Or the animation itself.</param>
/// <param name="From">Which of its frames is there, from 1. It goes on by a frame a step, and stays at its last.</param>
public sealed record MenuTrackPiece(int At, [property: RefersTo(RecordTypes.Request)] RecordId? Request = null, [property: RefersTo(RecordTypes.Animation)] RecordId? Animation = null, int From = 1);

/// <summary>What the menu's tracks do as it opens or closes.</summary>
/// <param name="Moves">Where each track goes. One that isn't here goes on as it was.</param>
/// <param name="Input">How many ticks in the menu takes presses, whatever's still moving. With none, it's once every track here is where it's going. A menu that's closing takes none.</param>
/// <param name="Meanwhile">Whether the menu comes up while the world darkens, or goes while it brightens, and not after or before it.</param>
public sealed record MenuTransition([property: KeyedList(nameof(MenuMove.Track))] IReadOnlyList<MenuMove>? Moves = null, int? Input = null, bool Meanwhile = false)
{
    /// <summary>The longest that one takes, in ticks: ten seconds, after which the menu is open, or closed, wherever its tracks are.</summary>
    public const int Longest = 600;
}

/// <summary>Where a transition sends a track.</summary>
/// <param name="Track">The track, by its name; or one of a part that an element holds, by both: <c>scroll.unroll</c>.</param>
/// <param name="To">The stop it goes to.</param>
/// <param name="From">The stop that it starts from, or none for where it is.</param>
/// <param name="Wait">How many ticks it stays there first.</param>
public sealed record MenuMove([property: JsonPropertyOrder(-1)] string Track, string To, string? From = null, int Wait = 0);

// ---- 3D scenes -------------------------------------------------------------------------------------------------------------

/// <summary>A 3D scene in an element, drawn at the menu's own resolution over the element's box and picture, and cut off at its edges.</summary>
/// <param name="Of">The actor or the scene that's shown.</param>
/// <param name="Show">The parts of it that are drawn, by their names, or none for all of it. An actor's record can name its parts, and a model's own names do as well.</param>
/// <param name="Track">The track that it plays the animations of. With none, it plays one over and over.</param>
/// <param name="Holds">A stop that it goes no further along its track than.</param>
/// <param name="Request">For an actor with no track, what's asked of it, which it does over and over. With none, it stands idle.</param>
/// <param name="Animation">For a scene with no track, the animation it plays over and over.</param>
/// <param name="X">How far it's moved to the side, in the scene's own units.</param>
/// <param name="Turn">How far it's turned about its up, in degrees.</param>
/// <param name="Camera">Where it's seen from. With none, it's from the front, with all of it in sight.</param>
/// <param name="Light">What lights it. With none, it's lit from the front, a little from above.</param>
public sealed record MenuScene([property: RefersTo(RecordTypes.Actor, RecordTypes.Scene)] RecordId Of, IReadOnlyList<string>? Show = null, string? Track = null, MenuHold? Holds = null,
    [property: RefersTo(RecordTypes.Request)] RecordId? Request = null, [property: RefersTo(RecordTypes.Animation)] RecordId? Animation = null, MenuValue<float>? X = null, MenuValue<float>? Turn = null,
    MenuCamera? Camera = null, MenuLight? Light = null);

/// <summary>A stop that a scene goes no further along its track than.</summary>
/// <param name="At">The stop.</param>
/// <param name="While">When it's held there. None is always.</param>
public sealed record MenuHold(string At, MenuGate? While = null);

/// <summary>Where a scene is seen from.</summary>
/// <param name="At">Where the camera is, in the scene's own units: to the right, up and toward the front.</param>
/// <param name="Aim">What it looks at. None is the scene's middle, [0, 0, 0].</param>
/// <param name="Fov">How much it sees from top to bottom, in degrees.</param>
/// <param name="Tall">
/// How tall what it sees by that is on the screen, in pixels of a screen of the menu style's lines, as a picture's own size is. What's past that shows too, where the element is taller. None is as tall as the element.
/// </param>
/// <param name="Follow">Has it go to the side with a part of the scene.</param>
public sealed record MenuCamera(Vector3 At, Vector3? Aim = null, float Fov = 45, int? Tall = null, MenuCameraFollow? Follow = null);

/// <summary>
/// Has a camera go with a part of its scene once that's further to a side than it's to be seen from, so that it's never seen from an angle. The picture is moved out by as much, and so the part is where it would have
/// been.
/// </summary>
/// <param name="Part">The part.</param>
/// <param name="Left">How far left of the camera's own place the part can be before it's followed, in the scene's units, so a number below 0. None for not to the left at all.</param>
/// <param name="Right">The same to the right.</param>
/// <param name="Scale">How far the picture is moved for each of the scene's units, in pixels as <c>tall</c> is. None is as far as the part would have been seen to go.</param>
public sealed record MenuCameraFollow(string Part, float? Left = null, float? Right = null, float? Scale = null);

/// <summary>What lights a scene.</summary>
/// <param name="Own">Whether the lights that are in the scene itself do, before the lamps here. Most things in the game are lit by the world, and have none or few.</param>
/// <param name="Ambient">What it's lit by from everywhere, or none for nothing.</param>
/// <param name="Lamps">Lights that are far off, up to four.</param>
public sealed record MenuLight(bool Own = false, Rgba? Ambient = null, IReadOnlyList<MenuLamp>? Lamps = null)
{
    /// <summary>The most lamps a scene has.</summary>
    public const int MostLamps = 4;
}

/// <summary>A light that's far off.</summary>
/// <param name="Color">Its colour. How solid it is means nothing.</param>
/// <param name="From">Which way it shines from: [0, 1, 0] is from over the scene.</param>
public sealed record MenuLamp(Rgba Color, Vector3 From);
