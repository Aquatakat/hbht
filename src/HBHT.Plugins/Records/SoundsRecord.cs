using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// The sounds engine code plays (<c>aidyn:sounds/0</c>, the only one): the menus', the scripts', an explosion's, the
/// weather's, and the title's and credits' music. Each is an <c>aidyn:sequence/…</c>. A container's opening is its kind's
/// (<see cref="ContainerKindRecord.Sound"/>). Which music a map set plays is
/// the map set's (<see cref="MapSetRecord.Music"/>, <see cref="ChunkRecord.Music"/>).
/// </summary>
/// <param name="Menu">The menus' sounds.</param>
/// <param name="Experience">A script gives a party member experience.</param>
/// <param name="GoldGained">Gold is gained: a script's, a container's or a sale's.</param>
/// <param name="GoldPaid">Gold is paid.</param>
/// <param name="Explosions">A trapped container exploding: one at random.</param>
/// <param name="Rain">Plays while it rains.</param>
/// <param name="Thunder">One at random as lightning flashes, or none for lightning without a sound.</param>
/// <param name="TitleMusic">The title screen's music.</param>
/// <param name="CreditsMusic">The credits' music.</param>
/// <param name="Body">
/// The footsteps and voice of a cut-scene's actors, whoever they are but the party's leader, who has their own
/// (<see cref="EntityRecord.Sounds"/>): what every body has until it's given its entity's (<c>Player.Reset</c>, <c>0x80011C90</c>,
/// the profile at place 153, Alaron's), which a cut-scene's actors never are. None for silence.
/// </param>
public sealed record SoundsRecord(
    RecordId Id,
    MenuSounds Menu,
    [property: RefersTo(RecordTypes.Sequence)] RecordId Experience,
    [property: RefersTo(RecordTypes.Sequence)] RecordId GoldGained,
    [property: RefersTo(RecordTypes.Sequence)] RecordId GoldPaid,
    [property: RefersTo(RecordTypes.Sequence)] IReadOnlyList<RecordId> Explosions,
    [property: RefersTo(RecordTypes.Sequence)] RecordId Rain,
    IReadOnlyList<TimedSound> Thunder,
    [property: RefersTo(RecordTypes.Sequence)] RecordId TitleMusic,
    [property: RefersTo(RecordTypes.Sequence)] RecordId CreditsMusic,
    BodySounds? Body = null);

/// <summary>A sound and how many ticks it's let play before it's stopped (<c>RenderSky</c>, <c>0x8001D840</c>: 240, 360, 420 and 360 for the thunders).</summary>
/// <param name="Sound">The sound (<c>aidyn:sequence/…</c>).</param>
/// <param name="Ticks">How many ticks it plays before it's stopped.</param>
public sealed record TimedSound([property: RefersTo(RecordTypes.Sequence)] RecordId Sound, int Ticks);

/// <summary>
/// A point in a body's animation that plays a sound (an audio key, <c>AudioKeys.PlayEntityKey</c>): on the tick the
/// animation started by <paramref name="Request"/> reaches <paramref name="At"/> of its length, at least its first frame.
/// </summary>
/// <param name="At">
/// How far through the animation it plays, a share from 0 (the first frame) to 1 (the last). 1.0 gives it as a whole number
/// over 65500, which the core works from (<see cref="Frac"/>): every base key's is a whole number of 65500ths.
/// </param>
/// <param name="Request">The animation request (<c>aidyn:request/n</c>) whose animation it's keyed to.</param>
/// <param name="Sounds">One plays at random. With none, the body's weapon's sound plays, in combat.</param>
public sealed record SoundKey([property: KeepZero] double At, [property: RefersTo(RecordTypes.Request)] RecordId Request, [property: RefersTo(RecordTypes.Sequence)] IReadOnlyList<RecordId> Sounds)
{
    /// <summary>1.0's whole length of an animation, as a key gives it (<c>0x800D205C</c>).</summary>
    public const int Whole = 65500;

    /// <summary><see cref="At"/> as 1.0's whole number over <see cref="Whole"/>, the nearest.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Frac => (int)Math.Round(At * Whole);

    /// <summary>A key at 1.0's whole number over <see cref="Whole"/>.</summary>
    public static double Share(int frac) => (double)frac / Whole;
}

/// <summary>
/// A body's sounds: its footsteps, and its voice's and weapon's keys. A body without them is silent, as 1.0's kind 0 is, which the
/// importer leaves out.
/// </summary>
/// <param name="Footsteps">The footsteps it makes by surface (<c>aidyn:footsteps/n</c>, 1.0's body kind), or none.</param>
/// <param name="Keys">The keys that play a footstep, a voice or a weapon's sound as animations pass them.</param>
public sealed record BodySounds([property: RefersTo(RecordTypes.Footsteps), JsonPropertyOrder(-1)] RecordId? Footsteps, IReadOnlyList<SoundKey> Keys);

/// <summary>
/// A kind of body's footsteps (<c>aidyn:footsteps/n</c>, keyed by 1.0's body kind, <c>AudioKeys.PlaySurfaceSteps</c>): how loud they
/// are and what each surface plays. An entity names its own (<see cref="BodySounds.Footsteps"/>); a mod adds a kind as a record in its
/// namespace.
/// </summary>
/// <param name="Loudness">Scales them, 0 to 1.</param>
/// <param name="Surfaces">
/// By the collision surface last walked on, at its number (a collision triangle's <c>_SURFACE</c>, one of the 26 1.0 names in
/// <c>String/Common</c>: 0 Default, 1 and 2 the two collisions, then the footstep materials, docs/formats/maps.md). The surface is the last
/// one 3 or more that the body touched; a surface past the list's end plays none.
/// </param>
public sealed record FootstepsRecord(RecordId Id, float Loudness, IReadOnlyList<FootstepSurface> Surfaces);

/// <summary>A surface's footsteps: its keys for sneaking, walking and running, null for none.</summary>
/// <param name="Sneak">The key played as it sneaks, or null for none.</param>
/// <param name="Walk">The key played as it walks, or null for none.</param>
/// <param name="Run">The key played as it runs, or null for none.</param>
public sealed record FootstepSurface(SoundKey? Sneak, SoundKey? Walk, SoundKey? Run)
{
    [JsonIgnore]
    public IEnumerable<SoundKey> Keys => new[] { Sneak, Walk, Run }.OfType<SoundKey>();
}

/// <summary>The menus' sounds.</summary>
/// <param name="Cursor">Up or down in the pause menu and the title's.</param>
/// <param name="PageCursor">A page's own cursor: the Party tab's lists changing, an option or the save shown changing, left and right in the name entry.</param>
/// <param name="Accept">A is pressed, whatever it does.</param>
/// <param name="Back">B or Start is pressed.</param>
/// <param name="TabBack">
/// The pause menu's tabs slide back, or in as it opens on the System or Party tab; a popup or an item's details open.
/// </param>
/// <param name="TabForward">
/// The tabs slide forward, or in as the menu opens on the World tab; a popup or an item's details close.
/// </param>
/// <param name="Member">The party member shown changes.</param>
/// <param name="LevelUp">The level-up page shows a member gone up a level.</param>
/// <param name="CheatAccepted">A cheat code is accepted.</param>
/// <param name="CheatRejected">A cheat code is rejected.</param>
public sealed record MenuSounds(
    [property: RefersTo(RecordTypes.Sequence)] RecordId Cursor,
    [property: RefersTo(RecordTypes.Sequence)] RecordId PageCursor,
    [property: RefersTo(RecordTypes.Sequence)] RecordId Accept,
    [property: RefersTo(RecordTypes.Sequence)] RecordId Back,
    [property: RefersTo(RecordTypes.Sequence)] RecordId TabBack,
    [property: RefersTo(RecordTypes.Sequence)] RecordId TabForward,
    [property: RefersTo(RecordTypes.Sequence)] RecordId Member,
    [property: RefersTo(RecordTypes.Sequence)] RecordId LevelUp,
    [property: RefersTo(RecordTypes.Sequence)] RecordId CheatAccepted,
    [property: RefersTo(RecordTypes.Sequence)] RecordId CheatRejected);
