using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// An element's 3D scene (<see cref="MenuScene"/>): what it plays, how far into it, and where it stands, by the menu's tracks and ticks. It's posed and drawn by a view, which says where its parts are then
/// (<see cref="IMenuScenes"/>).
/// </summary>
public sealed class MenuShownScene
{
    private readonly ActorRecord? _actor;
    private readonly string? _track, _most;
    private readonly MenuNumber _x, _turn;

    internal MenuShownScene(string element, MenuScene record, PluginSet plugins, MenuScope scope)
    {
        (Element, Record) = (element, record);
        _actor = record.Of.Type == RecordTypes.Actor ? plugins.TryGet<ActorRecord>(record.Of) : null;
        Scene = Drawn(record, plugins);
        _track = record.Track is { } track ? scope.TrackOf(track) : null;
        _most = record.Holds is { At: { } at } holds && (holds.While is not { } gate || scope.Opens(gate)) ? at : null;
        (_x, _turn) = (scope.Number(record.X, 0), scope.Number(record.Turn, 0));
        if (_track is null)
            Animation = record.Request is { } request ? Asked(request) : record.Animation ?? (_actor is null ? null : _actor.StateAt(_actor.InitialState)?.Animation);
        Shows = record.Show is { } show ? [.. show.Where(s => s is not null).Select(PartOf)] : null;
    }

    /// <summary>The scene that's drawn for an element's, or null where there's none to be had.</summary>
    internal static RecordId? Drawn(MenuScene record, PluginSet plugins) =>
        record.Of.Type == RecordTypes.Actor ? plugins.TryGet<ActorRecord>(record.Of)?.Scene : record.Of.Type == RecordTypes.Scene ? record.Of : null;

    /// <summary>The element's name.</summary>
    public string Element { get; }

    public MenuScene Record { get; }

    /// <summary>Which copy of the scene it's drawn by: 0, or another where the element goes on showing what it showed as it changes (<see cref="MenuChange"/>), as each is posed by itself.</summary>
    public int Copy { get; internal set; }

    /// <summary>The scene that's drawn, or null where there's none to be had.</summary>
    public RecordId? Scene { get; }

    /// <summary>A head that the actor has besides (<see cref="ActorRecord.Head"/>).</summary>
    public ActorHead? Head => _actor?.Head;

    /// <summary>What the model calls the parts of it that are drawn, or null for all of it.</summary>
    public IReadOnlyList<string>? Shows { get; }

    /// <summary>The animation it plays now, or null for none, which is at rest.</summary>
    public RecordId? Animation { get; private set; }

    /// <summary>How far into that it is, in ticks from 1. One that isn't on a track goes on past the end, and starts over there.</summary>
    public float Frame { get; private set; } = 1;

    /// <summary>Whether it starts over at the end of its animation.</summary>
    public bool Loops => _track is null;

    /// <summary>How far it's moved to the side, in the scene's units, and how far it's turned about its up, in degrees.</summary>
    public float X { get; private set; }
    public float Turn { get; private set; }

    /// <summary>The room it's drawn in, in the menu's units, which cuts it off.</summary>
    public MenuRect Room { get; private set; }

    /// <summary>What the model calls a part, by the name that the actor's record gives it or by that itself.</summary>
    public string PartOf(string name) => _actor?.Parts?.GetValueOrDefault(name) ?? name;

    /// <summary>Whether it can be otherwise without the menu being laid out again.</summary>
    internal bool IsLive => _track is not null || Animation is not null || _x.IsLive || _turn.IsLive;

    /// <summary>Works out how it is now. Whether that's otherwise than it was.</summary>
    internal bool Step(MenuMoving moving, int clock, MenuRect room)
    {
        var was = (Animation, Frame, X, Turn, Room);
        if (_track is not null && moving.Tracks.Plays(_track, _most) is var (piece, frame))
            (Animation, Frame) = (piece.Request is { } request ? Asked(request) : piece.Animation, frame);
        else if (_track is null)
            Frame = Animation is null ? 1 : clock + 1;
        (X, Turn, Room) = (_x.Now(moving), _turn.Now(moving), room);
        return was != (Animation, Frame, X, Turn, Room);
    }

    private RecordId? Asked(RecordId request) => _actor is not null && request.Type == RecordTypes.Request && _actor.StateFor(Requests.Number(request)) is { } state ? _actor.StateAt(state)?.Animation : null;
}

/// <summary>One of the game's own screens in an element (<see cref="MenuScreen"/>), which the view that draws the menu is handed and puts there.</summary>
public sealed class MenuShownScreen
{
    private readonly MenuNumber _veil;

    internal MenuShownScreen(MenuScreen record, MenuScope scope) => (Show, _veil) = (record.Show ?? "", scope.Number(record.Veil, 0));

    /// <summary>Which it is.</summary>
    public string Show { get; }

    /// <summary>How far what's on it is faded into its paper.</summary>
    public float Veil { get; private set; }

    internal bool IsLive => _veil.IsLive;

    internal bool Step(MenuMoving moving)
    {
        var was = Veil;
        Veil = Math.Clamp(_veil.Now(moving), 0, 1);
        return was != Veil;
    }
}

/// <summary>What poses a menu's 3D scenes, which the parts that its edges go by are asked of (<see cref="MenuClipFollow"/>): the view that draws it.</summary>
public interface IMenuScenes
{
    /// <summary>Where the middle of a part is drawn, in the menu's units on its screen, with the scene as it is now. Null for a part that isn't there.</summary>
    System.Numerics.Vector2? PlaceOf(MenuShownScene scene, string part);
}
