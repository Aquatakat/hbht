using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>A small coloured icon that tells a kind of thing from the others, by its shape and by its colour.</summary>
/// <param name="Hex">Its colour, as <c>#7f8cff</c>.</param>
/// <param name="Shapes">Its SVG, in 14 by 14, with <c>$</c> for the colour.</param>
public sealed class Icon(string hex, string shapes)
{
    private readonly Dictionary<int, Texture2D> _drawn = [];

    public string Hex => hex;

    internal string Shapes => shapes;

    public Color Colour { get; } = new(hex);

    /// <summary>The whole SVG, so many pixels square.</summary>
    public string Svg(int size = 14) => $"<svg xmlns='http://www.w3.org/2000/svg' width='{size}' height='{size}' viewBox='0 0 14 14'>{shapes.Replace("$", hex, StringComparison.Ordinal)}</svg>";

    /// <summary>It drawn at a size, so that it's as sharp there as it can be.</summary>
    public Texture2D At(int size) => _drawn.TryGetValue(size, out var there) ? there : _drawn[size] = Icons.Draw(Svg(size));
}

/// <summary>
/// The editor's small icons, drawn from SVG as they're first asked for. Those of its buttons are grey. Those of kinds of things, what a script's steps do and the types of records, are coloured
/// (docs/systems/editor.md#icons): one family, 14 by 14, flat, with lines about 1.4 wide.
/// </summary>
public static class Icons
{
    private static Texture2D? _passing, _scrub, _back, _down, _cross, _more, _grip, _pictures, _picture, _rows, _play, _pause, _shotBack, _shotOn, _tickBack, _tickOn, _snap, _room, _sound, _near, _far, _all;

    /// <summary>For the tab that the next record opens in.</summary>
    public static Texture2D Passing => _passing ??= Draw14("<circle cx='7' cy='7' r='3.5' fill='none' stroke='#cfd6e6' stroke-width='1.5' stroke-dasharray='2.2 1.5'/>");

    /// <summary>For setting something back to what it was.</summary>
    public static Texture2D Back => _back ??= Draw14("<path d='M3 6h6a3 3 0 0 1 0 6H6M3 6l3-3M3 6l3 3' fill='none' stroke='#cfd6e6' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'/>");

    /// <summary>For a button that a list drops down from.</summary>
    public static Texture2D Down => _down ??= Draw14("<path d='M3.5 5.5l3.5 3.5 3.5-3.5' fill='none' stroke='#cfd6e6' stroke-opacity='.75' stroke-width='1.5' stroke-linecap='round' stroke-linejoin='round'/>");

    /// <summary>For taking something out.</summary>
    public static Texture2D Cross => _cross ??= Draw14("<path d='M4 4l6 6M10 4l-6 6' fill='none' stroke='#cfd6e6' stroke-width='1.5' stroke-linecap='round'/>");

    /// <summary>For what else there is to do.</summary>
    public static Texture2D More => _more ??= Draw14("<g fill='#cfd6e6'><circle cx='7' cy='3' r='1.2'/><circle cx='7' cy='7' r='1.2'/><circle cx='7' cy='11' r='1.2'/></g>");

    /// <summary>For dragging something to another place in its list.</summary>
    public static Texture2D Grip => _grip ??= Draw14("<g fill='#cfd6e6' fill-opacity='.8'><circle cx='5' cy='3' r='1.1'/><circle cx='9' cy='3' r='1.1'/><circle cx='5' cy='7' r='1.1'/><circle cx='9' cy='7' r='1.1'/><circle cx='5' cy='11' r='1.1'/><circle cx='9' cy='11' r='1.1'/></g>");

    /// <summary>For a list as a grid of pictures.</summary>
    public static Texture2D Pictures => _pictures ??= Draw14("<g fill='none' stroke='#cfd6e6' stroke-width='1.3'><rect x='1.5' y='1.5' width='4.5' height='4.5' rx='.8'/><rect x='8' y='1.5' width='4.5' height='4.5' rx='.8'/><rect x='1.5' y='8' width='4.5' height='4.5' rx='.8'/><rect x='8' y='8' width='4.5' height='4.5' rx='.8'/></g>");

    /// <summary>For how large pictures are.</summary>
    public static Texture2D Picture => _picture ??= Draw14("<g fill='none' stroke='#cfd6e6' stroke-width='1.3' stroke-linejoin='round'><rect x='1.5' y='1.5' width='11' height='11' rx='1.5'/><path d='M2 11l3.5-4.5 2.5 3 1.5-1.5 2.5 3'/></g>");

    /// <summary>For a list as rows.</summary>
    public static Texture2D Rows => _rows ??= Draw14("<path d='M1.5 3h11M1.5 7h11M1.5 11h11' stroke='#cfd6e6' stroke-width='1.5' stroke-linecap='round'/>");

    /// <summary>For finding a place in an animation.</summary>
    public static Texture2D Scrub => _scrub ??= Draw14("<path d='M5 1.5l4.5 2.7L5 6.9z' fill='#cfd6e6'/><path d='M1 10.5h12' stroke='#cfd6e6' stroke-width='1.3' stroke-linecap='round'/><circle cx='6' cy='10.5' r='2' fill='#cfd6e6'/>");

    /// <summary>For playing something, and holding it.</summary>
    public static Texture2D Play => _play ??= Draw14("<path d='M3.5 2l8 5-8 5z' fill='#cfd6e6'/>");

    public static Texture2D Pause => _pause ??= Draw14("<path d='M3 2h3v10H3zM8 2h3v10H8z' fill='#cfd6e6'/>");

    /// <summary>For going to where a shot starts, the one before or the next.</summary>
    public static Texture2D ShotBack => _shotBack ??= Draw14("<path d='M2 2h1.8v10H2zM12 2v10L4.5 7z' fill='#cfd6e6'/>");

    public static Texture2D ShotOn => _shotOn ??= Draw14("<path d='M10.2 2H12v10h-1.8zM2 2v10l7.5-5z' fill='#cfd6e6'/>");

    /// <summary>For going back or on by a tick.</summary>
    public static Texture2D TickBack => _tickBack ??= Draw14("<path d='M9 3L5 7l4 4' fill='none' stroke='#cfd6e6' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'/>");

    public static Texture2D TickOn => _tickOn ??= Draw14("<path d='M5 3l4 4-4 4' fill='none' stroke='#cfd6e6' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'/>");

    /// <summary>For having what's dragged go to what's near it.</summary>
    public static Texture2D Snap => _snap ??= Draw14("<path d='M3 2v5a4 4 0 0 0 8 0V2H8.5v5a1.5 1.5 0 0 1-3 0V2zM3 4.2h2.5M8.5 4.2H11' fill='none' stroke='#cfd6e6' stroke-width='1.1' stroke-linejoin='round'/>");

    /// <summary>For what's round something and in it: its margin, its padding and its gaps.</summary>
    public static Texture2D Room => _room ??= Draw14("<rect x='1.5' y='1.5' width='11' height='11' fill='none' stroke='#cfd6e6' stroke-width='1.1' stroke-dasharray='1.6 1.4'/><rect x='4.5' y='4.5' width='5' height='5' fill='#cfd6e6'/>");

    public static Texture2D Sound => _sound ??= Draw14("<path d='M2 5h2l3-3v10L4 9H2z' fill='#cfd6e6'/><path d='M9 4.5a3.5 3.5 0 0 1 0 5M10.7 2.8a6 6 0 0 1 0 8.4' fill='none' stroke='#cfd6e6' stroke-width='1.2' stroke-linecap='round'/>");

    /// <summary>For looking nearer, further off, and at all of it.</summary>
    public static Texture2D Near => _near ??= Draw14("<path d='M7 3v8M3 7h8' fill='none' stroke='#cfd6e6' stroke-width='1.6' stroke-linecap='round'/>");

    public static Texture2D Far => _far ??= Draw14("<path d='M3 7h8' fill='none' stroke='#cfd6e6' stroke-width='1.6' stroke-linecap='round'/>");

    public static Texture2D All => _all ??= Draw14("<path d='M1.5 3v8M12.5 3v8M3.5 7h7M5.5 5l-2 2 2 2M8.5 5l2 2-2 2' fill='none' stroke='#cfd6e6' stroke-width='1.3' stroke-linecap='round' stroke-linejoin='round'/>");

    private static ImageTexture Draw14(string shapes) => Draw($"<svg xmlns='http://www.w3.org/2000/svg' width='14' height='14' viewBox='0 0 14 14'>{shapes}</svg>");

    internal static ImageTexture Draw(string svg)
    {
        var image = new Image();
        image.LoadSvgFromString(svg, 1);
        return ImageTexture.CreateFromImage(image);
    }

    // ---- Kinds of things ----------------------------------------------------------------------------------------------------

    // The map's colours, where a kind is the same thing there (MapObjects.Kinds).
    private const string OfScene = "#8d99ae", OfChest = "#f4c542", OfSound = "#6ec6ff", OfWalk = "#9be38b", OfNpc = "#ff5c5c", OfWay = "#00e5c0", OfCamera = "#ff9f43", OfScript = "#ff7ad9", OfFlag = "#7f8cff";
    private const string OfTime = "#cfd6e6", OfTrack = "#b89ef2", OfRun = "#80b8ff", OfTest = "#f2c46b", OfParty = "#5ad1e6", OfHealth = "#ff8fa3", OfGrowth = "#ffe27a", OfShop = "#4fd18b", OfTeaching = "#b7e36b", OfMagic = "#c792ea",
        OfLand = "#a3c76d", OfRules = "#a9b4c8", OfLua = "#56c8d8";

    private const string Person = "<circle cx='7' cy='3.8' r='2.5' fill='$'/><path d='M2 13c0-3.4 2-5.4 5-5.4s5 2 5 5.4z' fill='$'/>",
        AsidePerson = "<circle cx='4.8' cy='4' r='2.2' fill='$'/><path d='M.8 12.6c0-3 1.5-4.8 4-4.8s4 1.8 4 4.8z' fill='$'/>",
        ClockFace = "<circle cx='7' cy='7' r='5.4' fill='none' stroke='$' stroke-width='1.5'/><path d='M7 3.8V7l2.3 1.5' fill='none' stroke='$' stroke-width='1.4' stroke-linecap='round' stroke-linejoin='round'/>",
        Film = "<rect x='1' y='4' width='8.4' height='7' rx='1.4' fill='$'/><path d='M10 6.7l3.4-2.1v5.8L10 8.3z' fill='$'/>",
        MovingFilm = "<rect x='1' y='1.4' width='7.4' height='5.8' rx='1.2' fill='$'/><path d='M9 3.7l3.3-1.8v4.8L9 4.9z' fill='$'/><path d='M1.6 10.8h9M8.5 8.7l2.4 2.1-2.4 2.1' fill='none' stroke='$' stroke-width='1.4' stroke-linecap='round' stroke-linejoin='round'/>",
        Chest = "<path d='M1.4 6.2V5c0-1.7 1.3-3 3-3h5.2c1.7 0 3 1.3 3 3v1.2z' fill='$'/><path d='M1.4 7.4h3.9v1.7h3.4V7.4h3.9v4.8H1.4z' fill='$'/>",
        Blade = "<path d='M12.6 1.4l-.5 3-5.5 5.5-2.5-2.5 5.5-5.5z' fill='$'/><path d='M2.6 7.2l4.2 4.2M4.3 9.7L1.7 12.3' fill='none' stroke='$' stroke-width='1.6' stroke-linecap='round'/>",
        Swords = "<path d='M2 1.7l7.6 7.6M12 1.7L4.4 9.3' stroke='$' stroke-width='1.9' stroke-linecap='round'/><path d='M7.9 10.9l3-3M6.1 10.9l-3-3M10.5 10.3l1.9 1.9M3.5 10.3l-1.9 1.9' stroke='$' stroke-width='1.4' stroke-linecap='round'/>",
        Star = "<path d='M7 1l1.8 3.9 4.2.5-3.1 2.9.8 4.2L7 10.4l-3.7 2.1.8-4.2L1 5.4l4.2-.5z' fill='$'/>",
        Bolt = "<path d='M8.5.8L2.8 7.9h3.5L5.3 13.2l5.9-7.4H7.5z' fill='$'/>",
        Bubble = "<path d='M2.6 1.8h8.8c.9 0 1.6.7 1.6 1.6v4.4c0 .9-.7 1.6-1.6 1.6H7L3.7 12.4V9.4H2.6C1.7 9.4 1 8.7 1 7.8V3.4c0-.9.7-1.6 1.6-1.6z' fill='$'/>",
        Tent = "<path fill-rule='evenodd' d='M7 1.6L13.4 12.4H.6zM7 7.2L4.7 12.4h4.6z' fill='$'/>",
        Round = "<path d='M11.9 8.7A5.1 5.1 0 1 1 11.4 4.5' fill='none' stroke='$' stroke-width='1.5' stroke-linecap='round'/><path d='M12.9 1.5v4.1H8.8z' fill='$'/>",
        Pole = "<path d='M3 1.3v11.8' stroke='$' stroke-width='1.5' stroke-linecap='round'/>",
        Book = "<path d='M7 3.2C5.5 2 3.5 1.9 1.2 2.2v8.9c2.3-.3 4.3-.2 5.8 1 1.5-1.2 3.5-1.3 5.8-1V2.2C10.5 1.9 8.5 2 7 3.2z' fill='none' stroke='$' stroke-width='1.4' stroke-linejoin='round'/><path d='M7 3.4v8.4' stroke='$' stroke-width='1.3'/>",
        Cloud = "<path d='M4 8.8a2.8 2.8 0 0 1 .2-5.6 3.7 3.7 0 0 1 7 1 2.4 2.4 0 0 1-.4 4.6z' fill='$'/>";

    private static readonly Icon Step = new(OfTime, "<path d='M7 3.5L10.5 7 7 10.5 3.5 7z' fill='$'/>"),
        Camera = new(OfCamera, Film), CameraMoves = new(OfCamera, MovingFilm),
        Looks = new(OfCamera, "<path d='M.9 7C2.7 3.9 4.7 2.7 7 2.7s4.3 1.2 6.1 4.3c-1.8 3.1-3.8 4.3-6.1 4.3S2.7 10.1.9 7z' fill='none' stroke='$' stroke-width='1.4'/><circle cx='7' cy='7' r='2.2' fill='$'/>"),
        Actor = new(OfWalk, Person), Walks = new(OfWalk, $"{AsidePerson}<path d='M9.6 6.7h3.3M11.2 4.7l2 2-2 2' fill='none' stroke='$' stroke-width='1.4' stroke-linecap='round' stroke-linejoin='round'/>"),
        Credits = new(OfCamera, "<path d='M4.5 2h5M2.5 5.3h9M3.5 8.6h7M5 11.9h4' stroke='$' stroke-width='1.5' stroke-linecap='round'/>"), Steps = new(OfWalk, "<ellipse cx='4.2' cy='4.4' rx='1.9' ry='2.9' fill='$'/><circle cx='4.2' cy='8.9' r='1.3' fill='$'/><ellipse cx='9.8' cy='7.4' rx='1.9' ry='2.9' fill='$'/><circle cx='9.8' cy='11.9' r='1.3' fill='$'/>"),
        Smiles = new(OfWalk, "<circle cx='7' cy='7' r='5.6' fill='none' stroke='$' stroke-width='1.4'/><circle cx='4.9' cy='5.6' r='1' fill='$'/><circle cx='9.1' cy='5.6' r='1' fill='$'/><path d='M4.2 8.4c1.2 2.200 4.400 2.200 5.600 0' fill='none' stroke='$' stroke-width='1.3' stroke-linecap='round'/>"),
        Acts = new(OfWalk, "<circle cx='7' cy='2.6' r='1.9' fill='$'/><path d='M2.4 2.4L7 6.6l4.6-4.2M7 6.4v2.8M4 13l3-4 3 4' fill='none' stroke='$' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'/>"),
        Track = new(OfTrack, "<path d='M4 1.3v10.8M1.7 9.9L4 12.4l2.3-2.5M10 5v7.1M7.7 9.9l2.3 2.5 2.3-2.5' fill='none' stroke='$' stroke-width='1.5' stroke-linecap='round' stroke-linejoin='round'/>"),
        Battle = new(OfNpc, Swords), Party = new(OfParty, Person), Grows = new(OfGrowth, "<path d='M7 1l5.2 5.8H9.2v6H4.8v-6H1.8z' fill='$'/>"), Heals = new(OfHealth, "<path d='M7 12.5C2.8 9.3 1 7.2 1 4.9 1 3 2.4 1.7 4.1 1.7c1.2 0 2.3.7 2.9 1.8.6-1.1 1.7-1.8 2.9-1.8C11.6 1.7 13 3 13 4.9c0 2.3-1.8 4.4-6 7.6z' fill='$'/>"),
        Test = new(OfTest, "<path d='M7 .9L13.1 7 7 13.1.9 7z' fill='none' stroke='$' stroke-width='1.4' stroke-linejoin='round'/><path d='M5.4 5.5a1.6 1.6 0 1 1 2.4 1.4c-.6.3-.8.6-.8 1.1' fill='none' stroke='$' stroke-width='1.3' stroke-linecap='round'/><circle cx='7' cy='9.8' r='.8' fill='$'/>"),
        Talk = new(OfScript, Bubble), Run = new(OfRun, "<rect x='1.2' y='1.2' width='11.6' height='11.6' rx='2.2' fill='none' stroke='$' stroke-width='1.4'/><path d='M5 3.9l5 3.1-5 3.1z' fill='$'/>"),
        Lua = new(OfLua, "<path d='M5 1.6c-1.7 0-1.9.9-1.9 2.3S3 7 1.5 7c1.5 0 1.6 1.7 1.6 3.1S3.3 12.4 5 12.4M9 1.6c1.7 0 1.9.9 1.9 2.3S11 7 12.5 7c-1.5 0-1.6 1.7-1.6 3.1S10.7 12.4 9 12.4' fill='none' stroke='$' stroke-width='1.6' stroke-linecap='round'/>");

    // What a step does, by its op, and by what comes before the dot for those not told apart: so a new op has its group's.
    private static readonly Dictionary<string, Icon> Ops = new()
    {
        ["camera"] = Camera, ["camera.lookAt"] = Looks, ["camera.turnTo"] = Looks, ["camera.follow"] = Looks, ["camera.moveTo"] = CameraMoves,
        ["camera.goRound"] = new(OfCamera, $"{Round}<circle cx='7' cy='7' r='1.9' fill='$'/>"), ["camera.time"] = new(OfCamera, ClockFace), ["camera.wait"] = new(OfCamera, ClockFace),
        ["actor"] = Actor, ["actor.spawn"] = new(OfWalk, $"{AsidePerson}<path d='M11.2 2v5M8.7 4.5h5' stroke='$' stroke-width='1.5' stroke-linecap='round'/>"),
        ["actor.face"] = new(OfWalk, $"{Round}<circle cx='7' cy='7' r='1.9' fill='$'/>"),
        ["actor.look"] = new(OfWalk, "<path d='M.9 7C2.7 3.9 4.7 2.7 7 2.7s4.3 1.2 6.1 4.3c-1.8 3.1-3.8 4.3-6.1 4.3S2.7 10.1.9 7z' fill='none' stroke='$' stroke-width='1.4'/><circle cx='7' cy='7' r='2.2' fill='$'/>"),
        ["actor.express"] = Smiles,
        ["actor.walkTo"] = Steps,
        ["actor.fade"] = new(OfWalk, "<g fill='$' fill-opacity='.35'><circle cx='7' cy='3.8' r='2.5'/><path d='M2 13c0-3.4 2-5.4 5-5.4s5 2 5 5.4z'/></g><path d='M7 1.3a2.5 2.5 0 0 0 0 5zM7 7.6c-3 0-5 2-5 5.4h5z' fill='$'/>"), ["actor.runTo"] = new(OfWalk, $"{AsidePerson}<path d='M8.9 4.7l2 2-2 2M11.5 4.7l2 2-2 2' fill='none' stroke='$' stroke-width='1.4' stroke-linecap='round' stroke-linejoin='round'/>"), ["actor.animate"] = Acts,
        ["actor.hold"] = new(OfWalk, "<path d='M7 .8l3.2 3.2L7 7.2 3.8 4z' fill='$'/><path d='M1.3 8.6c1.7 4.5 9.7 4.5 11.4 0' fill='none' stroke='$' stroke-width='1.8' stroke-linecap='round'/>"),
        ["actor.putAway"] = new(OfWalk, "<path d='M7 1.3v4.5M5 4l2 2 2-2' fill='none' stroke='$' stroke-width='1.3' stroke-linecap='round' stroke-linejoin='round'/><path d='M1.3 8.6c1.7 4.5 9.7 4.5 11.4 0' fill='none' stroke='$' stroke-width='1.8' stroke-linecap='round'/>"),
        ["track"] = Track, ["track.stop"] = new(OfTrack, "<path d='M4 1.3v11.4' stroke='$' stroke-width='1.8' stroke-linecap='round'/><rect x='7.2' y='4.6' width='5' height='5' rx='.8' fill='$'/>"), ["track.signal"] = new(OfTrack, Bolt), ["track.wait"] = new(OfTrack, ClockFace),
        ["battle"] = Battle, ["check"] = Test, ["party"] = Party, ["character"] = Grows,
        ["party.addGold"] = Coin(), ["party.takeGold"] = Coin(), ["party.addItem"] = new(OfChest, Blade), ["party.takeItem"] = new(OfChest, Blade),
        ["party.addMember"] = new(OfParty, $"{AsidePerson}<path d='M11.2 2v5M8.7 4.5h5' stroke='$' stroke-width='1.5' stroke-linecap='round'/>"), ["party.removeMember"] = new(OfParty, $"{AsidePerson}<path d='M8.9 4.5h4.6' stroke='$' stroke-width='1.5' stroke-linecap='round'/>"),
        ["party.addExperience"] = new(OfGrowth, Star), ["party.campHeal"] = new(OfHealth, Tent), ["party.heal"] = Heals, ["party.restoreStat"] = Heals, ["battle.heal"] = Heals,
        ["flag"] = Flag(true), ["flag.clear"] = Flag(false), ["sound"] = new(OfSound, "<path d='M1.5 5h2.3L7.2 1.8v10.4L3.8 9H1.5z' fill='$'/><path d='M9.3 4.6a3.4 3.4 0 0 1 0 4.8M11 2.7a6 6 0 0 1 0 8.6' fill='none' stroke='$' stroke-width='1.4' stroke-linecap='round'/>"),
        ["screen"] = new(OfTime, "<rect x='1.2' y='2.2' width='11.6' height='9.6' rx='1.4' fill='none' stroke='$' stroke-width='1.3'/><path d='M12.4 2.6v8.8H1.6z' fill='$'/>"),
        ["shop"] = new(OfShop, "<path d='M2.7 1.6h8.6l1.9 4.2H.8z' fill='$'/><path d='M2.2 7v5.4h9.6V7M5.6 12.2V8.6h2.8v3.6' fill='none' stroke='$' stroke-width='1.4' stroke-linejoin='round'/>"),
        ["training"] = new(OfTeaching, "<path d='M7 1.8l6.6 3.1L7 8 .4 4.9z' fill='$'/><path d='M3.3 7.3v3.2c2 1.9 5.4 1.9 7.4 0V7.3' fill='none' stroke='$' stroke-width='1.5' stroke-linejoin='round'/>"),
        ["script"] = Talk, ["script.call"] = Run, ["script.start"] = Run, ["script.wait"] = new(OfTime, ClockFace), ["script.resetChoices"] = new(OfScript, Round), ["script.end"] = new(OfTime, "<rect x='3' y='3' width='8' height='8' rx='1' fill='$'/>"),
        ["script.randomLine"] = new(OfScript, "<path fill-rule='evenodd' d='M3 1.2h8c1 0 1.8.8 1.8 1.8v8c0 1-.8 1.8-1.8 1.8H3c-1 0-1.8-.8-1.8-1.8V3c0-1 .8-1.8 1.8-1.8zM4.4 3.2a1.2 1.2 0 1 0 .01 0zM7 5.8a1.2 1.2 0 1 0 .01 0zM9.6 8.4a1.2 1.2 0 1 0 .01 0z' fill='$'/>"),
        ["world"] = new(OfWay, Round), ["player"] = Steps, ["body"] = new(OfWalk, "<circle cx='3.2' cy='8.4' r='1.3' fill='$'/><path d='M1 13c0-1.9.8-3 2.2-3s2.2 1.1 2.2 3zM5.6 13c0-4 1.3-6.4 3.7-6.4S13 9 13 13z' fill='$'/><circle cx='9.3' cy='3.7' r='2.5' fill='$'/>"), ["trek"] = new(OfWay, "<path d='M7 13C3.9 9.3 2.6 7.2 2.6 5.2a4.4 4.4 0 0 1 8.8 0C11.4 7.2 10.1 9.3 7 13z' fill='none' stroke='$' stroke-width='1.5'/><circle cx='7' cy='5.2' r='1.6' fill='$'/>"),
        ["message"] = Talk, ["menu"] = new(OfScript, "<rect x='1.2' y='1.6' width='11.6' height='10.8' rx='1.6' fill='none' stroke='$' stroke-width='1.4'/><path d='M3.7 4.6h6.6M3.7 7h6.6M3.7 9.4h4' stroke='$' stroke-width='1.3' stroke-linecap='round'/>"), ["cinematic"] = Reel(), ["credits"] = Credits,
        ["game"] = new(OfNpc, "<path fill-rule='evenodd' d='M7 1a5.4 5.4 0 0 0-3 9.9v2h6v-2A5.4 5.4 0 0 0 7 1zM4.9 5.2a1.4 1.4 0 1 0 .01 0zM9.1 5.2a1.4 1.4 0 1 0 .01 0z' fill='$'/>"), ["lua"] = Lua,
    };

    private static Icon Coin() => new(OfChest, "<path fill-rule='evenodd' d='M7 1.2a5.8 5.8 0 1 0 .01 0zM7 3.2a3.8 3.8 0 1 1-.01 0z' fill='$'/><circle cx='7' cy='7' r='2.4' fill='$'/>");

    private static Icon Flag(bool isSet) => new(OfFlag, Pole + (isSet ? "<path d='M3.4 1.7h9l-2.4 3.1 2.4 3.1h-9z' fill='$'/>" : "<path d='M3.4 2.2h7.9L9.3 4.8l2 2.6H3.4' fill='none' stroke='$' stroke-width='1.3' stroke-linejoin='round'/>"));

    private static Icon Reel() => new(OfCamera, "<path fill-rule='evenodd' d='M1 2h12v10H1zM2.2 3.3v1.4h1.3V3.3zM2.2 6.3v1.4h1.3V6.3zM2.2 9.3v1.4h1.3V9.3zM10.5 3.3v1.4h1.3V3.3zM10.5 6.3v1.4h1.3V6.3zM10.5 9.3v1.4h1.3V9.3zM4.8 3.3v7.4h4.4V3.3z' fill='$'/>");

    /// <summary>For what a script's step does. An op with none of its own has its group's, what comes before the dot, and one of no group a plain one.</summary>
    public static Icon OfOp(string op) => Ops.GetValueOrDefault(op) ?? Ops.GetValueOrDefault(op.Split('.')[0]) ?? Step;

    // A script by what it is, all in the colour that the map has for them.
    private static readonly Dictionary<ScriptMode, Icon> Modes = new()
    {
        [ScriptMode.Conversation] = Talk,
        [ScriptMode.Cutscene] = new(OfScript, "<path d='M1.2 6.2h11.6v5.2c0 .8-.6 1.4-1.4 1.4H2.6c-.8 0-1.4-.6-1.4-1.4z' fill='$'/><path d='M1 3.9L12.3 1l.6 2.3L1.6 6.2z' fill='none' stroke='$' stroke-width='1.2' stroke-linejoin='round'/><path d='M4 3.2l1.7 1.9M7.6 2.3l1.7 1.9' stroke='$' stroke-width='1.3'/>"),
        [ScriptMode.Sign] = new(OfScript, "<path d='M2 2h8.2L13 4.7 10.2 7.4H2z' fill='$'/><path d='M6.5 7.4v5.7' stroke='$' stroke-width='1.8' stroke-linecap='round'/>"),
        [ScriptMode.Backdrop] = new(OfScript, Book),
        [ScriptMode.Help] = new(OfScript, "<circle cx='7' cy='7' r='5.7' fill='none' stroke='$' stroke-width='1.4'/><path d='M5.2 5.4a1.9 1.9 0 1 1 2.8 1.6c-.7.4-1 .7-1 1.3' fill='none' stroke='$' stroke-width='1.4' stroke-linecap='round'/><circle cx='7' cy='10.2' r='.9' fill='$'/>"),
    };

    /// <summary>For a script, by what it is.</summary>
    public static Icon OfMode(ScriptMode mode) => Modes[mode];

    private static readonly Dictionary<string, Icon> Types = new()
    {
        // People and things.
        [RecordTypes.Entity] = new(OfNpc, Person), [RecordTypes.Who] = new(OfParty, Person), [RecordTypes.Item] = new(OfChest, Blade), [RecordTypes.Loot] = new(OfChest, "<path d='M4.6 1.300h4.800L8.200 3.900c2.700 1.100 4.400 3.500 4.400 5.900 0 2-1.400 3.100-3.300 3.100H4.700c-1.900 0-3.300-1.100-3.300-3.100 0-2.400 1.700-4.800 4.400-5.900z' fill='$'/>"), [RecordTypes.Shop] = Ops["shop"], [RecordTypes.ContainerKind] = new(OfChest, Chest),
        [RecordTypes.Recipe] = new(OfHealth, "<path d='M5 1.4h4M5.7 1.4v3.4L2.2 10.8c-.5 1 .1 2 1.2 2h7.2c1.1 0 1.7-1 1.2-2L8.3 4.8V1.4' fill='none' stroke='$' stroke-width='1.4' stroke-linecap='round' stroke-linejoin='round'/><path d='M4 8.8h6l1.4 2.6c.2.4 0 .8-.5.8H3.1c-.5 0-.7-.4-.5-.8z' fill='$'/>"),
        // The story.
        [RecordTypes.Script] = Talk, [RecordTypes.Flag] = Flag(true), [RecordTypes.Journal] = new(OfTest, "<path fill-rule='evenodd' d='M3 1h8.5v12H3c-.8 0-1.4-.6-1.4-1.4V2.4C1.6 1.6 2.2 1 3 1zM5 3.6v1.3h4.7V3.6zM5 6.3v1.3h4.7V6.3z' fill='$'/>"), [RecordTypes.Trigger] = new(OfFlag, Bolt), [RecordTypes.Backdrop] = new(OfScript, Book), [RecordTypes.Lua] = Lua,
        // The world.
        [RecordTypes.MapSet] = new(OfLand, "<path d='M1.2 3.2l3.8-1.7 4 1.7 3.8-1.7v9.3L9 12.5l-4-1.7-3.8 1.7zM5 1.6v9.1M9 3.3v9.1' fill='none' stroke='$' stroke-width='1.3' stroke-linejoin='round'/>"),
        [RecordTypes.Chunk] = new(OfLand, "<path d='M1.2 1.2h3.2v3.2H1.2zM5.4 1.2h3.2v3.2H5.4zM9.6 1.2h3.2v3.2H9.6zM1.2 5.4h3.2v3.2H1.2zM9.6 5.4h3.2v3.2H9.6zM1.2 9.6h3.2v3.2H1.2zM5.4 9.6h3.2v3.2H5.4zM9.6 9.6h3.2v3.2H9.6z' fill='$' fill-opacity='.4'/><path d='M4.9 4.9h4.2v4.2H4.9z' fill='$'/>"),
        [RecordTypes.MapObject] = Ops["trek"], [RecordTypes.Fill] = new(OfLand, "<rect x='1.8' y='1.8' width='10.4' height='10.4' fill='none' stroke='$' stroke-width='1.4' stroke-dasharray='2.2 1.9'/><path d='M4.5 4.5h5v5h-5z' fill='$'/>"),
        [RecordTypes.Terrain] = new(OfLand, "<path d='M.6 12L5 4l2.7 4.7L9.2 6.2 13.4 12z' fill='$'/>"), [RecordTypes.WorldMap] = new(OfLand, "<circle cx='7' cy='7' r='5.7' fill='none' stroke='$' stroke-width='1.4'/><path d='M1.4 7h11.2M7 1.3c-3.6 3.6-3.6 7.8 0 11.4M7 1.3c3.6 3.6 3.6 7.8 0 11.4' fill='none' stroke='$' stroke-width='1.2'/>"),
        [RecordTypes.Weather] = new(OfSound, $"{Cloud}<path d='M4.3 10.3l-.7 2M7.3 10.3l-.7 2M10.3 10.3l-.7 2' stroke='$' stroke-width='1.3' stroke-linecap='round'/>"), [RecordTypes.Sky] = new(OfSound, "<circle cx='9.4' cy='4.6' r='2.6' fill='#fff4a8'/><path d='M4 12.3a2.7 2.7 0 0 1 .2-5.4 3.5 3.5 0 0 1 6.6 1 2.2 2.2 0 0 1-.4 4.4z' fill='$'/>"),
        [RecordTypes.Calendar] = new(OfTime, "<path fill-rule='evenodd' d='M2.4 2.2h9.2c.7 0 1.2.5 1.2 1.2v8c0 .7-.5 1.2-1.2 1.2H2.4c-.7 0-1.2-.5-1.2-1.2v-8c0-.7.5-1.2 1.2-1.2zM2.6 5.5v5.7h8.8V5.5z' fill='$'/><path d='M4.2 1v2M9.8 1v2' stroke='$' stroke-width='1.5' stroke-linecap='round'/><path d='M4 7h2v2H4z' fill='$'/>"),
        [RecordTypes.Footsteps] = Steps,
        [RecordTypes.Wanderers] = Walks, [RecordTypes.Camping] = new(OfHealth, Tent),
        // Films.
        [RecordTypes.Cinematic] = Reel(), [RecordTypes.Shot] = Camera, [RecordTypes.CameraMove] = CameraMoves, [RecordTypes.Credits] = Credits,
        [RecordTypes.Title] = new(OfCamera, "<path d='M1.8 4.6V2h10.4v2.6M7 2.2v9.6M4.8 12h4.4' fill='none' stroke='$' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'/>"),
        // Models and pictures.
        [RecordTypes.Scene] = new(OfScene, "<path d='M7 1l5.4 3v6L7 13 1.6 10V4z' fill='none' stroke='$' stroke-width='1.4' stroke-linejoin='round'/><path d='M1.9 4.2L7 7l5.1-2.8M7 7v5.8' fill='none' stroke='$' stroke-width='1.3'/>"), [RecordTypes.Actor] = Acts, [RecordTypes.Expression] = Smiles, [RecordTypes.Grip] = new(OfWalk, "<path d='M3 13V6.500M5.500 6V2.500M8 6V2M10.500 6.500V3M3 6.500h8v3.500c0 2-1.500 3-3.500 3H3' fill='none' stroke='$' stroke-width='1.4' stroke-linejoin='round'/>"), [RecordTypes.Request] = new(OfWalk, "<path d='M2.5 1.6l9 5.4-9 5.4z' fill='none' stroke='$' stroke-width='1.5' stroke-linejoin='round'/>"),
        [RecordTypes.Animation] = new(OfWalk, "<path d='M1.5 11.5C4 1.5 6 1.5 7 7s3 5.5 5.5-4.5' fill='none' stroke='$' stroke-width='1.5' stroke-linecap='round'/><circle cx='1.9' cy='11.3' r='1.5' fill='$'/><circle cx='12.2' cy='2.7' r='1.5' fill='$'/>"),
        [RecordTypes.Image] = new(OfParty, "<rect x='1.2' y='2' width='11.6' height='10' rx='1.4' fill='none' stroke='$' stroke-width='1.3'/><path d='M2 11.2l3.3-4.3 2.3 2.7 1.5-1.5 2.9 3.1z' fill='$'/><circle cx='9.6' cy='5' r='1.2' fill='$'/>"),
        [RecordTypes.Texture] = new(OfScene, "<rect x='1.2' y='1.2' width='11.6' height='11.6' fill='none' stroke='$' stroke-width='1.2'/><path d='M1.2 1.2H5v3.9H1.2zM8.9 1.2h3.9v3.9H8.9zM5 5.1h3.9v3.8H5zM1.2 8.9H5v3.9H1.2zM8.9 8.9h3.9v3.9H8.9z' fill='$'/>"),
        [RecordTypes.Emitters] = new(OfGrowth, "<path d='M5 3.4l1.1 3 3 1.1-3 1.1-1.1 3-1.1-3-3-1.1 3-1.1zM10.6.9l.8 2 2 .8-2 .8-.8 2-.8-2-2-.8 2-.8zM11 8.6l.6 1.5 1.5.6-1.5.6-.6 1.5-.6-1.5-1.5-.6 1.5-.6z' fill='$'/>"),
        [RecordTypes.Font] = new(OfTime, "<path d='M2 12.2L6 1.8h2l4 10.4M3.5 8.6h7' fill='none' stroke='$' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'/>"),
        [RecordTypes.Typeface] = new(OfTime, "<path d='M3.2 11.2L6.4 2.800h1.200l3.200 8.400M4.500 8h5' fill='none' stroke='$' stroke-width='1.3'/><path d='M1.700 9.700h3v3h-3zM9.300 9.700h3v3h-3zM5.500 1.300h3v3h-3z' fill='$'/>"), [RecordTypes.Collision] = new(OfScene, "<path d='M7 1.5l6 10.5H1zM7 1.5v10.5M4 6.8l6 0' fill='none' stroke='$' stroke-width='1.3' stroke-linejoin='round'/>"),
        [RecordTypes.Menu] = new(OfTime, "<rect x='1.2' y='2' width='11.6' height='10' rx='1.2' fill='none' stroke='$' stroke-width='1.3'/><path d='M3.3 5.2h3v3.6h-3z' fill='$'/><path d='M8 5.7h3M8 8.3h3' stroke='$' stroke-width='1.2' stroke-linecap='round'/>"),
        [RecordTypes.MenuStyle] = new(OfTime, "<rect x='1.2' y='3.8' width='9.2' height='8.4' rx='1' fill='none' stroke='$' stroke-width='1.3'/><path d='M4.4 1.6h7.2c.7 0 1.2.5 1.2 1.2v6' fill='none' stroke='$' stroke-width='1.3' stroke-linecap='round'/><path d='M3.3 9h3v1.600h-3z' fill='$'/>"),
        [RecordTypes.MenuLook] = new(OfTime, "<path d='M12.3 1.7L7.3 8' stroke='$' stroke-width='1.8' stroke-linecap='round'/><path d='M6.9 7.6c1.5.4 1.7 1.9.8 3-1.3 1.6-3.6 1.7-5.8 1.3 1.3-.6 1.4-1.5 1.9-2.7.5-1.2 1.7-2 3.1-1.6z' fill='$'/><path d='M1.7 2h6M1.7 4.7h4' stroke='$' stroke-width='1.2' stroke-linecap='round'/>"),
        [RecordTypes.Setting] = new(OfTime, "<rect x='1.8' y='4.2' width='10.4' height='5.6' rx='2.8' fill='none' stroke='$' stroke-width='1.3'/><circle cx='9.3' cy='7' r='1.6' fill='$'/>"),
        // Sounds.
        [RecordTypes.Sequence] = new(OfSound, "<ellipse cx='3.9' cy='10.9' rx='2.3' ry='1.9' fill='$'/><path d='M5.4 10.8V2.9l6-1.6v3L6.2 5.7' fill='none' stroke='$' stroke-width='1.6' stroke-linejoin='round'/>"), [RecordTypes.Sample] = new(OfSound, "<path d='M1.5 5.8v2.4M4.2 3.8v6.4M7 1.6v10.8M9.8 4.2v5.6M12.5 5.8v2.4' stroke='$' stroke-width='1.5' stroke-linecap='round'/>"), [RecordTypes.Sounds] = Ops["sound"],
        // Magic and skills.
        [RecordTypes.Spell] = new(OfMagic, Star), [RecordTypes.School] = new(OfMagic, "<circle cx='7' cy='7' r='5.7' fill='none' stroke='$' stroke-width='1.3'/><path d='M7 2.2l2.9 8.6L2.5 5.5h9L4.1 10.8z' fill='none' stroke='$' stroke-width='1.1' stroke-linejoin='round'/>"),
        [RecordTypes.Element] = new(OfMagic, "<path d='M7.6.8c.5 2.6 4.1 4 4.1 7.6a4.7 4.7 0 0 1-9.4 0c0-1.9 1-3 1.9-3.9.2 1 .6 1.6 1.3 1.9C5.4 4.2 6 2.2 7.6.8z' fill='$'/>"), [RecordTypes.Aspect] = new(OfMagic, "<circle cx='7' cy='7' r='5.6' fill='none' stroke='$' stroke-width='1.4'/><path d='M7 1.4a5.6 5.6 0 0 1 0 11.2z' fill='$'/>"),
        [RecordTypes.Magic] = new(OfMagic, "<path d='M1.8 12.2l6.4-6.4' stroke='$' stroke-width='2' stroke-linecap='round'/><path d='M10 .8l.8 2.4 2.4.8-2.4.8-.8 2.4-.8-2.4L6.8 4l2.4-.8z' fill='$'/>"),
        [RecordTypes.Skill] = new(OfTeaching, "<path fill-rule='evenodd' d='M7 .8a4.2 4.2 0 1 0 .01 0zM7 3.2a1.8 1.8 0 1 1-.01 0z' fill='$'/><path d='M4.1 8.6L3 13.400l4-2 4 2-1.1-4.8C8.2 9.900 5.8 9.900 4.1 8.6z' fill='$'/>"), [RecordTypes.WeaponSkill] = new(OfTeaching, Swords),
        [RecordTypes.Stat] = new(OfTeaching, "<path d='M1.5 8.5h2.6v4H1.5zM5.7 5.2h2.6v7.3H5.7zM9.9 1.5h2.6v11H9.9z' fill='$'/>"), [RecordTypes.Progression] = Grows,
        // The rules.
        [RecordTypes.Combat] = Battle, [RecordTypes.Explosion] = new(OfNpc, "<path d='M7 .7l1.4 3.2 3-1.7-1 3.3 3 1.5-3 1.5 1 3.3-3-1.7L7 13.3l-1.4-3.2-3 1.7 1-3.3L.6 7l3-1.5-1-3.3 3 1.7z' fill='$'/>"),
        [RecordTypes.Ai] = new(OfNpc, "<rect x='3.2' y='3.2' width='7.6' height='7.6' rx='1' fill='$'/><path d='M5.2 1v1.5M8.8 1v1.5M5.2 11.5V13M8.8 11.5V13M1 5.2h1.5M1 8.8h1.5M11.5 5.2H13M11.5 8.8H13' stroke='$' stroke-width='1.3' stroke-linecap='round'/>"),
        [RecordTypes.NewGame] = new(OfRules, "<path d='M3 1.5l8.8 5.5L3 12.5z' fill='$'/>"), [RecordTypes.StateFlags] = new(OfFlag, Flag(false).Shapes), [RecordTypes.Strings] = new(OfRules, "<path d='M1.5 2.6h11M1.5 5.6h11M1.5 8.6h11M1.5 11.6h6' stroke='$' stroke-width='1.5' stroke-linecap='round'/>"),
        [RecordTypes.Game] = new(OfRules, "<path fill-rule='evenodd' d='M4 3.4h6c2 0 3.4 2 3.4 5.4 0 1.4-.6 2.2-1.5 2.2-1.3 0-1.5-1.9-2.9-1.9H5c-1.4 0-1.6 1.9-2.9 1.9C1.2 11 .6 10.2.6 8.8.6 5.4 2 3.4 4 3.4zM3.9 5v1H2.9v1.1h1v1H5v-1h1V6H5V5zM9.7 5.3a1.2 1.2 0 1 0 .01 0z' fill='$'/>"),
        [RecordTypes.Inventory] = new(OfRules, "<path d='M4.9 3.4V2.6c0-.8.6-1.4 1.4-1.4h1.4c.8 0 1.4.6 1.4 1.4v.8' fill='none' stroke='$' stroke-width='1.3'/><path fill-rule='evenodd' d='M4.4 3.2h5.2c1.5 0 2.6 1.3 2.6 2.8v5.6c0 .7-.5 1.2-1.2 1.2H3c-.7 0-1.2-.5-1.2-1.2V6c0-1.5 1.1-2.8 2.6-2.8zM4.3 7.6v1.3h5.4V7.6z' fill='$'/>"),
    };

    /// <summary>Those that are told apart in one place, by what each is for: the ops', the scripts' and the types'.</summary>
    public static IEnumerable<(string Of, Icon Icon)> Kinds => Ops.Select(o => (o.Key, o.Value)).Concat(Modes.Select(m => ($"mode {m.Key}", m.Value))).Concat(Types.Select(t => ($"type {t.Key}", t.Value))).Append(("note", Note));

    private static readonly Icon Other = new(OfRules, "<rect x='2.5' y='1.2' width='9' height='11.6' rx='1.2' fill='none' stroke='$' stroke-width='1.3'/>");

    /// <summary>For a type of record or asset.</summary>
    public static Icon OfType(string type) => Types.GetValueOrDefault(type) ?? Other;

    /// <summary>For a record in a list: a script by what it is, and any other by its type.</summary>
    public static Icon Of(PluginSet plugins, RecordId id) => id.Type == RecordTypes.Script && plugins.PeekString(id, "mode") is { } mode && Enum.TryParse<ScriptMode>(mode, ignoreCase: true, out var kind) ? OfMode(kind) : OfType(id.Type);

    /// <summary>A note's, for whoever changes a script next.</summary>
    public static readonly Icon Note = new("#e6cf7a", "<path d='M1.5 1.5h11v7l-4 4h-7z' fill='$' fill-opacity='.25' stroke='$' stroke-width='1.3' stroke-linejoin='round'/><path d='M8.5 12.5v-4h4z' fill='$'/><path d='M4 4.5h6M4 7h3' stroke='$' stroke-width='1.2' stroke-linecap='round'/>");
}
