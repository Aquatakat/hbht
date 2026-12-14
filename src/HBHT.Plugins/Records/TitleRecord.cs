using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// The title screen (<c>aidyn:title/0</c>, the only one): the intro cards before it (<c>Title.CardsFrame</c>, <c>0x8001B614</c>), and the
/// fly-throughs behind its menu (<c>Title.StartScenery</c>, <c>0x80054D70</c>, from the table <c>gFlycamSequences</c> at <c>0x800E09DC</c>).
/// </summary>
/// <param name="Cards">
/// The intro cards in the order they show, as the program starts and each time the game goes back to the title: in the base game the
/// Expansion Pak's, the legal text, the N64 logo, THQ's and H2O's. With none, the title is up at once.
/// </param>
/// <param name="Flycams">
/// In the order they play: the first when the title is first built, the next each time a fly-through ends and the title builds its
/// scenery again, after the last the first. The original passes over the fifth without the Expansion Pak (<c>Memory.HasExpansionPak</c>);
/// the port always plays as with one.
/// </param>
public sealed record TitleRecord(RecordId Id, IReadOnlyList<TitleCard> Cards, IReadOnlyList<TitleFlycam> Flycams);

/// <summary>An intro card (docs/systems/ui.md#the-intro-cards), over black: it fades in, holds and fades out. A type no build knows stays black.</summary>
/// <param name="Hold">How many ticks it holds at full strength, between its fades.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", IgnoreUnrecognizedTypeDiscriminators = true)]
[JsonDerivedType(typeof(ImageCard), "image")]
[JsonDerivedType(typeof(TextCard), "text")]
[JsonDerivedType(typeof(SceneCard), "scene")]
public record TitleCard(int Hold);

/// <summary>A picture at the middle of the screen (<c>Title.DrawCardImage</c>, <c>0x8001B778</c>).</summary>
/// <param name="Image">The picture (<c>aidyn:image/n</c>).</param>
public sealed record ImageCard(int Hold, [property: RefersTo(RecordTypes.Image)] RecordId Image) : TitleCard(Hold);

/// <summary>Text in the slim font, each line centred across (<c>Title.CardLegal</c>, <c>0x8001B9BC</c>).</summary>
/// <param name="Strings">The string table whose lines it shows, all of them: the Copyright table, <c>aidyn:strings/…</c>.</param>
/// <param name="GapsAfter">The lines, from 0, that a paragraph ends with, a gap left after each.</param>
public sealed record TextCard(int Hold, [property: RefersTo(RecordTypes.Strings)] RecordId Strings, IReadOnlyList<int>? GapsAfter = null) : TitleCard(Hold);

/// <summary>
/// A scene the camera goes round, over a caption (<c>Title.CardN64</c>, <c>0x8001BBA8</c>; <c>Title.LoadN64Logo</c>, <c>0x8001B354</c>): the
/// N64 logo. The camera looks at the scene's origin, with planes of 1 and 256.
/// </summary>
/// <param name="Scene">The scene the camera goes round (<c>aidyn:scene/0x…</c>).</param>
/// <param name="CaptionImage">The picture under it, or none.</param>
/// <param name="Turn">How far the camera goes round a tick, in degrees.</param>
/// <param name="Distance">How far out from the origin it is, across the ground.</param>
/// <param name="Height">How far above it.</param>
public sealed record SceneCard(int Hold, [property: RefersTo(RecordTypes.Scene)] RecordId Scene, [property: RefersTo(RecordTypes.Image)] RecordId? CaptionImage, [property: KeepZero] float Turn, float Distance, float Height) : TitleCard(Hold);

/// <summary>
/// One fly-through: a camera animation over a map set, drawn with the 3×3 chunks round <paramref name="Chunk"/>.
/// </summary>
/// <param name="Scene">The scene the animation drives, whose camera the shot is seen through (its Borg6's scene).</param>
/// <param name="Animation">The Borg6 that moves the camera.</param>
/// <param name="Length">
/// The animation's length in ticks. The fly-through fades out over its last 100 and the next is built
/// (<c>Title.SceneryFrame</c>, <c>0x80054F70</c>).
/// </param>
/// <param name="Chunk">
/// The chunk the scenery is loaded round, whose map set is the one it flies over: an Overworld chunk in the original, whose row and column
/// it sets as <c>Zones.Row</c> and <c>Zones.Column</c>.
/// </param>
/// <param name="Origin">
/// The cell of <paramref name="Chunk"/>'s map set whose corner the animation's coordinates are from, which needn't have a chunk (the
/// base game's are all K06, which none has): <c>Title.StartScenery</c> stores its row at <c>0x800D90DC</c> and its column at
/// <c>0x800D90DE</c>. Every fly-through's camera runs a few units over the ground from that corner, and from no other.
/// </param>
public sealed record TitleFlycam([property: RefersTo(RecordTypes.Scene)] RecordId Scene, [property: RefersTo(RecordTypes.Animation)] RecordId Animation, int Length, [property: RefersTo(RecordTypes.Chunk)] RecordId Chunk, Cell Origin);

/// <summary>A cell of a map set, by its row and column as a chunk's (<see cref="ChunkRecord.Row"/>, <see cref="ChunkRecord.Column"/>), whether or not a chunk is there.</summary>
/// <param name="Row">1-based: row 8 is H. Rows run along X.</param>
/// <param name="Column">Columns run along Z.</param>
public sealed record Cell([property: KeepZero] int Row, [property: KeepZero] int Column);
