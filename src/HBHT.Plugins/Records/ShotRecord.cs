using System.Numerics;
using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// A shot made of the game's own places and people, which a cinematic plays in place of a baked scene (<see cref="CinematicShot.Shot"/>, docs/systems/cinematics.md#composed-shots): where it is, who's in it and
/// what they do, what burns or bursts or falls about them, and what the camera sees of that, each by the tick. The port's own; the base game has none. How long it lasts, its music, its captions and its fades are the cinematic's.
/// </summary>
/// <remarks>
/// Every tick is from the shot's start, on the clock its captions and fades go by. One before 0 is before the shot has begun, for someone who's already on the move in its first picture.
/// </remarks>
/// <param name="Label">What the tools call it.</param>
/// <param name="Place">Where it is, at what time and in what weather.</param>
/// <param name="Cast">Everyone and everything that's put in the place for it.</param>
/// <param name="Camera">What it's seen through.</param>
/// <param name="Supposes">
/// What it has flags be, set (true) or clear (false), over the game's own: a cinematic is seen again long after the story has moved on, when what it shows may have gone. Nothing in the game changes.
/// </param>
/// <param name="Effects">The fires, bursts and magic that are put in it, each from a tick and for a time.</param>
/// <param name="Weather">How its weather changes from what it has to begin with (<see cref="ShotPlace.Weather"/>), its wind, and when lightning strikes.</param>
/// <param name="Silent">What of it isn't heard, of all that's heard by itself: its rain and thunder, its cast's steps and voices, its effects and its place.</param>
public sealed record ShotRecord(
    RecordId Id,
    ShotPlace Place,
    [property: KeyedList(nameof(ShotMember.Key))] IReadOnlyList<ShotMember> Cast,
    ShotCamera Camera,
    [property: RefersTo(RecordTypes.Flag)] IReadOnlyDictionary<RecordId, bool>? Supposes = null,
    string? Label = null,
    [property: KeyedList(nameof(ShotEffect.Key))] IReadOnlyList<ShotEffect>? Effects = null,
    ShotWeatherChanges? Weather = null,
    ShotSilence? Silent = null);

/// <summary>Where a shot is: a chunk of the map with those around it, or a scene by itself.</summary>
/// <param name="Chunk">The chunk. Every place in the shot is in its coordinates, as its map objects' are.</param>
/// <param name="Scene">The scene, in place of a chunk. It has no sky, so no hour or weather, and no ground: everyone stands at the height they're put.</param>
/// <param name="Hour">The time of day, from 0 to 24, which stands still. Noon where it's left out.</param>
/// <param name="Weather">What the weather is as the shot begins, till a key of its changes has it otherwise (<see cref="ShotRecord.Weather"/>). Clear where it's left out.</param>
public sealed record ShotPlace(
    [property: RefersTo(RecordTypes.Chunk)] RecordId? Chunk = null,
    [property: RefersTo(RecordTypes.Scene)] RecordId? Scene = null,
    float? Hour = null,
    ShotWeather? Weather = null);

/// <summary>A shot's weather: its sky, its fog and what falls.</summary>
public enum ShotWeather
{
    /// <summary>The place's own sky, with no fog.</summary>
    Clear,

    /// <summary>The place's own sky, in thick fog.</summary>
    Fog,

    /// <summary>Rain, from the sky that brings it, with a little fog.</summary>
    Rain,

    /// <summary>Snow, from the sky that brings it, which is the rain's, with a little fog.</summary>
    Snow,
}

/// <summary>How a shot's weather goes, over the weather it begins with.</summary>
/// <param name="Path">What the weather and the wind have come to, by the tick.</param>
/// <param name="Lightning">When lightning strikes, whatever the weather: the sky and all that's under it are white for a moment.</param>
public sealed record ShotWeatherChanges(
    IReadOnlyList<ShotWeatherKey> Path = null!,
    [property: KeyedList(nameof(ShotLightning.Tick))] IReadOnlyList<ShotLightning>? Lightning = null)
{
    [KeyedList(nameof(ShotWeatherKey.Tick))]
    public IReadOnlyList<ShotWeatherKey> Path { get; init; } = Path ?? [];
}

/// <summary>
/// What the weather or the wind has come to by a tick. What a key leaves out goes on between the keys about it that say it, so the wind can rise well before the rain comes. The first goes on from the weather the shot begins
/// with, so rain that's to hold off till five seconds in wants a clear key there.
/// </summary>
/// <param name="Tick">The tick it has come to it.</param>
/// <param name="Weather">What the weather is.</param>
/// <param name="Hard">How hard it rains or snows, from 0. 1 is as hard as it ever does in the game, and up to 4, as many times as much falls. It's 1 where the weather is rain or snow and this is left out.</param>
/// <param name="Fog">How thick the fog is, from 0 to 1: the game's own is never over 0.75. As thick as the weather usually has it where that's said and this is left out.</param>
/// <param name="Wind">How strong the wind is, from 0 for still air to 1 for the strongest that the game has. A tenth where no key says.</param>
/// <param name="WindToward">The way it blows, across the ground, as someone faces. <c>[1, 0, 1]</c>, a new game's, where no key says.</param>
/// <param name="Gusts">How much it comes and goes, from 0 for a steady wind to 1 for one that all but drops and then blows half as hard again.</param>
/// <param name="Cut">It's so at once on this tick, and was as before until then.</param>
public sealed record ShotWeatherKey(
    int Tick,
    ShotWeather? Weather = null,
    float? Hard = null,
    float? Fog = null,
    float? Wind = null,
    Vector3? WindToward = null,
    float? Gusts = null,
    bool Cut = false)
{
    /// <summary>The hardest it can rain or snow, in times as much as the game's hardest.</summary>
    public const float Hardest = 4;
}

/// <summary>A stroke of lightning.</summary>
/// <param name="Tick">The tick it strikes on. Two or three close together flicker.</param>
/// <param name="Thunder">
/// How many ticks after it its thunder is heard: the later, the further off and the softer. Left out, it's three quarters of a second, and a stroke that follows another within a second has none of its own.
/// </param>
public sealed record ShotLightning(int Tick, int? Thunder = null);

/// <summary>What isn't heard of a shot that would be by itself.</summary>
/// <param name="Rain">Its rain.</param>
/// <param name="Thunder">The thunder after its lightning.</param>
/// <param name="Steps">The steps of its cast.</param>
/// <param name="Voices">Its cast's voices as they do things, and their weapons as they swing them.</param>
/// <param name="Effects">Its explosions and spells.</param>
/// <param name="Place">What's heard of the place itself, such as the sea, a fire or birds.</param>
public sealed record ShotSilence(bool Rain = false, bool Thunder = false, bool Steps = false, bool Voices = false, bool Effects = false, bool Place = false);

/// <summary>Something that burns, bursts or glows in a shot, made of particles, as the game's spells and explosions are.</summary>
/// <param name="Key">What the shot calls it: <c>hearth</c>.</param>
/// <param name="Effect">
/// What it is: the explosion of a trapped chest (<c>aidyn:explosion/0</c>), the actor that a spell, a potion or a flask plays, or emitters of a mod's own.
/// </param>
/// <param name="Tick">The tick it begins. One before 0 is under way in the shot's first picture, as a fire that has been burning is.</param>
/// <param name="Length">
/// How many ticks it goes on for. A fire burns for all of it, and what's over sooner by itself begins again. After it no more comes, and what's in the air burns out. Left out, it plays once, for as long as it does in the game.
/// </param>
/// <param name="Part">Which part of an explosion it is, or all of it where that's left out.</param>
/// <param name="Position">Where it is, or beside <paramref name="On"/>, how far from there, turned as they are.</param>
/// <param name="On">Whom or what of the cast it's on, by their key: it goes where they go. On someone it's at their feet, or wherever of them a spell comes from.</param>
/// <param name="Toward">Whom of the cast it goes to, for a spell that flies from one to another. Left out, it stays where it is.</param>
/// <param name="Scale">How many times its own size it is, where it isn't that.</param>
public sealed record ShotEffect(
    [property: JsonPropertyOrder(-1)] string Key,
    [property: RefersTo(RecordTypes.Actor, RecordTypes.Explosion, RecordTypes.Emitters), JsonPropertyOrder(-1)] RecordId Effect,
    int Tick,
    int? Length = null,
    ShotEffectPart? Part = null,
    Vector3? Position = null,
    string? On = null,
    string? Toward = null,
    float? Scale = null);

/// <summary>A part of an explosion.</summary>
public enum ShotEffectPart
{
    /// <summary>The fire that burns where it was, for as long as the effect goes on.</summary>
    Fire,

    /// <summary>What's flung out of it, which falls and bounces.</summary>
    Burst,
}

/// <summary>Someone or something in a shot.</summary>
/// <param name="Key">What the shot calls them, which the camera aims at them by: <c>oriana</c>.</param>
/// <param name="Entity">Who it is, or a place in the party (<c>hbht:who/companion/1</c>), who isn't there where no one has it.</param>
/// <param name="Model">The actor or the scene it is, for something that's no entity's, such as a sail.</param>
/// <param name="Scale">How many times its own size it is, where it isn't that.</param>
/// <param name="Flies">
/// They go through the air, at the height they're put, and not on the ground under it. Something with a <paramref name="Model"/> is always where it's put.
/// </param>
/// <param name="Path">Where they are and which way they face, by the tick.</param>
/// <param name="Cues">The animations they play, by the tick each starts. Between them they stand, and walk or run as their path takes them somewhere.</param>
/// <param name="Holds">What's in their hand, by the tick they take it up.</param>
/// <param name="Looks">What they turn their head to, over whatever they're doing, by the tick they begin to.</param>
/// <param name="Expressions">What's on their face, over whatever they're doing, by the tick they begin to come to it.</param>
/// <param name="Silent">Nothing they do is heard: neither their steps nor their voice nor what they hold.</param>
public sealed record ShotMember(
    [property: JsonPropertyOrder(-1)] string Key,
    [property: KeyedList(nameof(ShotPathKey.Tick))] IReadOnlyList<ShotPathKey> Path,
    [property: RefersTo(RecordTypes.Entity, RecordTypes.Who), JsonPropertyOrder(-1)] RecordId? Entity = null,
    [property: RefersTo(RecordTypes.Actor, RecordTypes.Scene), JsonPropertyOrder(-1)] RecordId? Model = null,
    float? Scale = null,
    bool Flies = false,
    [property: KeyedList(nameof(ShotCue.Tick))] IReadOnlyList<ShotCue>? Cues = null,
    [property: KeyedList(nameof(ShotHold.Tick))] IReadOnlyList<ShotHold>? Holds = null,
    [property: KeyedList(nameof(ShotLook.Tick))] IReadOnlyList<ShotLook>? Looks = null,
    [property: KeyedList(nameof(ShotExpression.Tick))] IReadOnlyList<ShotExpression>? Expressions = null,
    bool Silent = false);

/// <summary>
/// Where someone is on a tick, or which way they face, or both: what it leaves out goes on as the keys about it have it. On foot they go from one place to the next in a straight line at a steady pace, facing the way
/// they go; what flies, or is a thing, goes smoothly through its places.
/// </summary>
/// <param name="Tick">The tick they're there.</param>
/// <param name="Position">Where: across, the height and along, as a map object's. On foot it's the ground nearest that height.</param>
/// <param name="Facing">
/// The way they face, across the ground, as a reference point's. Someone on foot faces the way they walk, turns to this once they're there, and turns from one to the next while they stand.
/// </param>
/// <param name="Cut">They're there at once on this tick, and were where they were until then, as for a cut of the camera's.</param>
/// <param name="Easing">How what flies, or is a thing, comes to this from the key before.</param>
public sealed record ShotPathKey(int Tick, Vector3? Position = null, Vector3? Facing = null, bool Cut = false, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ShotEasing Easing = ShotEasing.Smooth);

/// <summary>How something in a shot comes to a key from the one before.</summary>
public enum ShotEasing
{
    /// <summary>Setting off and coming to rest gently, and curving through the keys between.</summary>
    Smooth,

    /// <summary>In a straight line at one speed.</summary>
    None,
}

/// <summary>An animation that someone plays, over their standing or walking.</summary>
/// <param name="Tick">The tick it starts.</param>
/// <param name="Request">For an entity or an actor, the request that its actor is asked for, as <c>actor.animate</c> asks. Idle has them stand again.</param>
/// <param name="Animation">For a scene, the animation that's played on it.</param>
/// <param name="Mode">What comes once it has played.</param>
/// <param name="Carries">
/// Whether it takes an entity or an actor over the ground as its root goes, the way they faced as it began. They stay where it leaves them, until a key of their path has them somewhere else. Left out, it does if it ends somewhere
/// else than it began, as a step back does and a fall may. One that comes back to where it began, as a gesture does, is played where they stand, and so is a walk or a run.
/// </param>
public sealed record ShotCue(
    int Tick,
    [property: RefersTo(RecordTypes.Request)] RecordId? Request = null,
    [property: RefersTo(RecordTypes.Animation)] RecordId? Animation = null,
    ShotCueMode Mode = ShotCueMode.Once,
    ShotCarries? Carries = null);

/// <summary>Whether an animation in a shot takes whoever plays it over the ground, where that isn't left to how it ends.</summary>
public enum ShotCarries
{
    /// <summary>It does all the way through, though it only goes out and back, or is a walk.</summary>
    Always,

    /// <summary>It's played where they stand.</summary>
    Never,
}

/// <summary>What becomes of an animation in a shot once it has played.</summary>
public enum ShotCueMode
{
    /// <summary>They stand again, or walk on.</summary>
    Once,

    /// <summary>It's played over and over, until the next.</summary>
    Repeated,

    /// <summary>They stay as it left them, until the next: fallen, or with a hand held out.</summary>
    Held,
}

/// <summary>What someone has in their hand from a tick on.</summary>
/// <param name="Tick">The tick they take it up.</param>
/// <param name="Item">The item whose model it is, or none to put away what they had.</param>
/// <param name="Scale">How many times its own size it is, where it isn't that, as <c>actor.hold</c> has it.</param>
public sealed record ShotHold(int Tick, [property: RefersTo(RecordTypes.Item)] RecordId? Item = null, float? Scale = null);

/// <summary>
/// What someone turns their head to from a tick on, over whatever they're doing: one of the cast, whom they follow, or a spot, or a turn of the head by itself, or a turn from what they look at. With nothing said, they stop, and their
/// head is as their animations have it.
/// </summary>
/// <param name="Tick">The tick they begin to.</param>
/// <param name="At">Whom of the cast they look at, by their key: in the eyes, or for a thing, at where it's put.</param>
/// <param name="Position">The spot they look at, in place of someone.</param>
/// <param name="Turn">How far they turn their head to their right, in degrees, or to their left for less than 0.</param>
/// <param name="Nod">How far they nod it down, in degrees, or up for less than 0.</param>
/// <param name="Tilt">How far they tilt it to their right shoulder, in degrees, or to their left for less than 0.</param>
/// <param name="Ticks">How long they take to come to it. Left out, it's 20, a third of a second, and with 0 it's at once.</param>
/// <param name="EyesOnly">Only their eyes go there, and their head stays where it is or goes on to what it was told: a glance.</param>
public sealed record ShotLook(int Tick, string? At = null, Vector3? Position = null, float Turn = 0, float Nod = 0, float Tilt = 0, int? Ticks = null, bool EyesOnly = false);

/// <summary>What someone's face comes to show from a tick on, until the next, as <c>actor.express</c> has it. With no expression, it's as it was.</summary>
/// <param name="Tick">The tick they begin to come to it.</param>
/// <param name="Expression">The expression, which their model has or they do nothing.</param>
/// <param name="Strength">How much of it, from 0 to 1. Left out, it's all of it.</param>
/// <param name="Ticks">How long they take to come to it. Left out, it's 15, a quarter of a second, and with 0 it's at once.</param>
public sealed record ShotExpression(int Tick, [property: RefersTo(RecordTypes.Expression)] RecordId? Expression = null, [property: KeepZero] float? Strength = null, int? Ticks = null);

/// <summary>What a shot is seen through: its keys, or a move that was made elsewhere, which is all of what the camera does while there is one.</summary>
/// <param name="Path">Where the camera is, what it's aimed at and how it's turned, by the tick. Beside a <paramref name="Move"/> they're kept and not gone by.</param>
/// <param name="Move">A move of its own that an artist's program made: its place, the way it looks, its lens and its lean on every tick.</param>
/// <param name="MoveStart">The tick the move begins on. Until then the camera is where it begins, and once it's over, where it ends. Left out, it's when the file it was brought in from has it.</param>
/// <param name="Shakes">When it shakes, over its keys or its move. Those that are on together add up.</param>
public sealed record ShotCamera(
    IReadOnlyList<ShotCameraKey> Path = null!,
    [property: RefersTo(RecordTypes.CameraMove)] RecordId? Move = null,
    int? MoveStart = null,
    [property: KeyedList(nameof(ShotShake.Tick))] IReadOnlyList<ShotShake>? Shakes = null)
{
    [KeyedList(nameof(ShotCameraKey.Tick))]
    public IReadOnlyList<ShotCameraKey> Path { get; init; } = Path ?? [];
}

/// <summary>
/// A shake of the camera's: it comes in quickly, and dies away. It turns the view much more than it moves the camera, which never goes through what it's near.
/// </summary>
/// <param name="Tick">The tick it begins on.</param>
/// <param name="Length">How many ticks it lasts, those it comes in and dies away over among them.</param>
/// <param name="Strength">How far it turns the view at its most, in degrees: 0.6 for a camera that's held by hand, and 4 for a ship in a storm.</param>
/// <param name="Speed">How many times it swings there and back in a second. Left out, it's 2: the ground shakes quicker than that, and a ship rolls slower.</param>
public sealed record ShotShake(int Tick, int Length, float Strength, float? Speed = null);

/// <summary>
/// What the camera comes to by a tick. What a key leaves out goes on between the keys about it that say it, so the camera can be turned at one pace and moved at another. It goes smoothly through its keys, setting off and
/// coming to rest gently.
/// </summary>
/// <param name="Tick">The tick it has come to it.</param>
/// <param name="Position">Where the camera is.</param>
/// <param name="Aim">The spot it's aimed at.</param>
/// <param name="AimAt">Whom of the cast it's aimed at, in place of a spot, by their key: at their eyes, wherever they go, or for a thing, at where it's put. A key that's aimed at someone who isn't there is passed over.</param>
/// <param name="Fov">How much it sees from top to bottom, in degrees. Where no key says, it's 45, as everywhere in the game.</param>
/// <param name="Roll">How far it's leant over to its right, in degrees.</param>
/// <param name="Cut">It's there at once on this tick, and stays as it was until then.</param>
/// <param name="Easing">How it comes to this from the key before.</param>
public sealed record ShotCameraKey(
    int Tick,
    Vector3? Position = null,
    Vector3? Aim = null,
    string? AimAt = null,
    float? Fov = null,
    float? Roll = null,
    bool Cut = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ShotEasing Easing = ShotEasing.Smooth);
