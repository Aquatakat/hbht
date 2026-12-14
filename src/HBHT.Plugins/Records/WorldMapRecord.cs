using System.Numerics;

namespace HBHT.Plugins.Records;

/// <summary>
/// The World tab's map (<c>aidyn:worldmap/0</c>, the only one; <c>WidgetMenuWorldMap</c>): the pieces that fill it in as
/// the party finds their regions, the towns' names, and where the party's ring goes. Positions are in the tab's
/// 320 × 240 frame, each image's top-left.
/// </summary>
/// <param name="Pieces">Drawn in order, tinted as the tab's text, while their flags are set (<c>worldMapPieces</c>).</param>
/// <param name="Towns">The towns' names with their dots, always drawn, untinted.</param>
/// <param name="Marker">The party's ring, drawn while the player is in <paramref name="MapSet"/>.</param>
/// <param name="MapSet">The map set the ring follows the player in: the Overworld.</param>
/// <param name="Origin">Where the ring's top-left is for row 1 and column <paramref name="FirstColumn"/>.</param>
/// <param name="FirstColumn">The column of the map set that <paramref name="Origin"/> is for.</param>
/// <param name="Stride">How far the ring moves a row (X) and a column (Y), truncated.</param>
public sealed record WorldMapRecord(
    RecordId Id,
    [property: KeyedList(nameof(MapPiece.Flag))] IReadOnlyList<MapPiece> Pieces,
    [property: KeyedList(nameof(MapTown.Image))] IReadOnlyList<MapTown> Towns,
    [property: RefersTo(RecordTypes.Image)] RecordId Marker,
    [property: RefersTo(RecordTypes.MapSet)] RecordId MapSet,
    Vector2 Origin,
    [property: KeepZero] int FirstColumn,
    Vector2 Stride);

/// <summary>A region of the world map, shown while <paramref name="Flag"/> is set.</summary>
/// <param name="Flag">The flag that shows it.</param>
/// <param name="Image">Its image (<c>aidyn:image/n</c>).</param>
/// <param name="X">Its image's left edge, in the tab's frame.</param>
/// <param name="Y">Its image's top edge, in the tab's frame.</param>
public sealed record MapPiece([property: RefersTo(RecordTypes.Flag)] RecordId Flag, [property: RefersTo(RecordTypes.Image)] RecordId Image, [property: KeepZero] int X, [property: KeepZero] int Y);

/// <summary>A town's name and dot on the world map.</summary>
/// <param name="Image">Its image: the town's name and dot (<c>aidyn:image/n</c>).</param>
/// <param name="X">Its image's left edge, in the tab's frame.</param>
/// <param name="Y">Its image's top edge, in the tab's frame.</param>
public sealed record MapTown([property: RefersTo(RecordTypes.Image)] RecordId Image, [property: KeepZero] int X, [property: KeepZero] int Y);
