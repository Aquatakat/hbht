using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>What a menu is for, which says what it can show: each has a model of its own (<see cref="MenuModels"/>).</summary>
public enum MenuKind
{
    /// <summary>The box that a conversation, a sign or a cut-scene shows its lines and choices in.</summary>
    Conversation,
    /// <summary>What's at the edges of the screen while the player walks about: the sundial, the compass, the minimap and the party's portraits.</summary>
    TrekHud,
    /// <summary>What comes up over the game and stops it until it's closed: a message, a question.</summary>
    Popup,
    /// <summary>The System tab's Theater page, which lists the cinematics to watch again.</summary>
    Theatre,
    /// <summary>What's round the pause menu's tabs, and holds them: the scroll that they're on, and the world darkened behind it.</summary>
    Pause,
    /// <summary>The System tab, wherever it's up: its list, and the paper or the boxes under it and the pages over it.</summary>
    System,
    /// <summary>The options, all their pages.</summary>
    Options,
    /// <summary>The save and load screens.</summary>
    Saves,
    /// <summary>What a name is entered on.</summary>
    Naming,
    /// <summary>The title screen: the logo, and the menu that comes up in its place.</summary>
    Title,
    /// <summary>What's round the menu that comes up over a cinematic, a cut-scene, a conversation or a battle that's going on.</summary>
    ShortPause,
    /// <summary>The pause menu's Party tab: the member shown and the others, what they wear, and their four lists.</summary>
    Party,
    /// <summary>What's in its place at a container and in a shop: a pile, and the party's inventory beside it.</summary>
    Barter,
    /// <summary>What's in its place at a trainer: what's taught, and the member's skills or spells beside it.</summary>
    Training,
    /// <summary>What's in its place after a battle: what it came to, and what experience can be spent on.</summary>
    Spoils,
    /// <summary>What comes up over those, for as long as its button is held, about the row the cursor is on.</summary>
    Details,
    /// <summary>What a skill can do or make, over the Party tab.</summary>
    Crafting,
    /// <summary>A few words of help over a shop, loot or training, such as at the first potion.</summary>
    Hint,
    /// <summary>What a battle has on the screen: both sides' portraits with their health, the log and the radar.</summary>
    Battle,
    /// <summary>What comes up in a battle for as long as its button is held, to choose a spell, a skill, a potion or an item from.</summary>
    BattleMenu,
    /// <summary>The pause menu's World tab: the map, the calendar, and Camp and the Journal.</summary>
    World,
    /// <summary>The journal, which comes up over the World tab.</summary>
    Journal,
    /// <summary>A picture over the game with a text on it, and choices: a book, a sign that's a picture, the help menu.</summary>
    Backdrop,
    /// <summary>A menu of a mod's own, which an op opens (<see cref="ScriptOp.MenuOpen"/>) and which says itself what it knows and what can be asked of it.</summary>
    Custom,
    /// <summary>A piece that other menus hold in an element (<see cref="MenuElement.Menu"/>), and isn't used by itself. It shows what they tell it.</summary>
    Part,
}

/// <summary>What a menu is drawn at.</summary>
public enum MenuResolution
{
    /// <summary>Whole pixels of the menus' screen, 240 or more lines tall as the player has it, scaled up by the player's filter.</summary>
    Lines,
    /// <summary>The same layout, drawn at the window's own pixels, so that text and boxes are sharp at any size.</summary>
    Native,
}

/// <summary>Which way a stack puts what's in it.</summary>
public enum MenuStack
{
    /// <summary>Side by side, from the left.</summary>
    Row,
    /// <summary>One under another, from the top.</summary>
    Column,
}

/// <summary>How something goes from one thing to another in the time it takes.</summary>
public enum MenuEase
{
    /// <summary>At one pace all the way.</summary>
    Even,
    /// <summary>Fast at first, and slower to the end.</summary>
    Out,
    /// <summary>Slow at first and at the end.</summary>
    InOut,
}

/// <summary>Where each line of a text is across its element.</summary>
public enum MenuTextAlign
{
    /// <summary>At the left.</summary>
    Left,
    /// <summary>In the middle.</summary>
    Center,
    /// <summary>At the right.</summary>
    Right,
}

/// <summary>
/// A menu or a part of the screen's display: elements by name, each in another or on the screen, and what each draws (docs/systems/menus.md). The game record says which menu is
/// used for what (<see cref="GameRecord.Menus"/>).
/// </summary>
/// <param name="Kind">What it's for, which says what it can show.</param>
/// <param name="Resolution">Whether it's drawn at the menus' lines or at the window's own pixels.</param>
/// <param name="Elements">What's in it, by name.</param>
/// <param name="Styles">What it is in each of the styles the player can pick that it has something for. In one it hasn't, it's as it is in the one nearest that in size. It needs at least one.</param>
/// <param name="Label">What it is, for whoever makes mods. The game never shows it.</param>
/// <param name="FadeIn">How many ticks it takes to fade in, evenly. There are 60 in a second. None, or 0, is at once.</param>
/// <param name="FadeOut">How many ticks it takes to fade out, likewise.</param>
/// <param name="Parameters">For a part, what the menu that holds it tells it, by name.</param>
/// <param name="Tracks">Lines that things in it move along, by name.</param>
/// <param name="Transitions">What its tracks, and those of the parts it holds, do as it comes up and goes: <c>opening</c> and <c>closing</c>.</param>
/// <param name="Values">For one of the kind <see cref="MenuKind.Custom"/>, what it knows, by name, besides what every such menu does.</param>
/// <param name="Commands">For one of that kind, what it can ask for, by name, and what the game does then.</param>
/// <param name="Opens">For one of that kind, what the game does as it comes up, such as giving its values what they're to show.</param>
/// <param name="Lua">The Lua that draws with it, or null for none.</param>
/// <param name="Own">What that Lua sets for the menu to show, by name, as the model's values are bound.</param>
/// <param name="HeldBy">For one of that kind, whether the game stands still under it, which it does where this is left out. False has the world go on, though the player still has only the menu.</param>
/// <param name="Sounds">For one of that kind, what it sounds like where it isn't as the game's own menus do.</param>
public sealed record MenuRecord([property: JsonPropertyOrder(-1)] RecordId Id, [property: JsonPropertyOrder(-1)] MenuKind Kind, [property: JsonPropertyOrder(-1)] MenuResolution Resolution,
    IReadOnlyDictionary<string, MenuElement> Elements, [property: JsonPropertyOrder(-1)] string? Label = null, [property: JsonPropertyOrder(-1)] MenuValue<int>? FadeIn = null,
    [property: JsonPropertyOrder(-1)] MenuValue<int>? FadeOut = null,
    [property: JsonPropertyOrder(-1), RefersTo(RecordTypes.MenuStyle)] IReadOnlyDictionary<RecordId, MenuInStyle>? Styles = null,
    [property: JsonPropertyOrder(-1)] IReadOnlyDictionary<string, MenuParameter>? Parameters = null, [property: JsonPropertyOrder(-1)] IReadOnlyDictionary<string, MenuTrack>? Tracks = null,
    [property: JsonPropertyOrder(-1)] IReadOnlyDictionary<string, MenuTransition>? Transitions = null,
    [property: JsonPropertyOrder(-1)] IReadOnlyDictionary<string, MenuOwnValue>? Values = null, [property: JsonPropertyOrder(-1)] IReadOnlyDictionary<string, MenuOwnCommand>? Commands = null,
    [property: JsonPropertyOrder(-1), OpPlace(OpUse.Trigger)] IReadOnlyList<ScriptOp>? Opens = null, [property: JsonPropertyOrder(-1)] bool? HeldBy = null,
    [property: JsonPropertyOrder(-1)] MenuLua? Lua = null, [property: JsonPropertyOrder(-1)] IReadOnlyDictionary<string, MenuOwnValue>? Own = null, [property: JsonPropertyOrder(-1)] MenuOwnSounds? Sounds = null)
{
    /// <summary>The most elements there are in a menu and all the parts it holds.</summary>
    public const int MostInAll = 1024;

    /// <summary>The most elements a menu has.</summary>
    public const int MostElements = 256;

    /// <summary>The most elements that are each in the one before.</summary>
    public const int MostDeep = 24;

    /// <summary>The furthest any place or size of a menu's goes, in its pixels.</summary>
    public const int Furthest = 4096;

    /// <summary>The least and the most units tall that a menu drawn at the window's own pixels is laid out in.</summary>
    public const int LeastHeight = 100, MostHeight = 4096, MostTextSize = 1000;

    /// <summary>The longest a fade or a pulse takes, in ticks: a minute.</summary>
    public const int Longest = 3600;

    /// <summary>
    /// A menu that's being written, with what can't be read of it left out, field by field, so that the editor can show the rest. Null for one that's of no kind there is. The game
    /// refuses a mod with one that isn't whole.
    /// </summary>
    public static MenuRecord? WhatReads(JsonObject json)
    {
        if (json["kind"] is not { } kind || !Reads<MenuKind>(kind) || !Enum.IsDefined(kind.Deserialize<MenuKind>(PluginJson.Options)))
            return null;
        if (TryRead(json) is { Elements: not null } whole && whole.Elements.Values.All(e => e is not null))
            return whole;
        var sound = new JsonObject { ["id"] = json["id"]?.DeepClone(), ["kind"] = json["kind"]!.DeepClone() };
        foreach (var (name, value) in json.Where(f => f.Key is not ("id" or "kind" or "elements" or "styles")))
        {
            if (TryRead(new JsonObject { ["id"] = json["id"]?.DeepClone(), [name] = value?.DeepClone() }) is not null)
                sound[name] = value?.DeepClone();
        }
        if (json["styles"] is JsonObject styles)
            sound["styles"] = new JsonObject(styles.Where(s => s.Value is JsonObject && TryRead(new JsonObject { ["id"] = json["id"]?.DeepClone(), ["styles"] = new JsonObject { [s.Key] = s.Value.DeepClone() } }) is not null)
                .Select(s => KeyValuePair.Create(s.Key, s.Value?.DeepClone())));
        var elements = new JsonObject();
        foreach (var (name, value) in json["elements"] as JsonObject ?? [])
        {
            if (value is JsonObject element)
                elements[name] = new JsonObject(element.Where(f => Reads<MenuElement>(new JsonObject { [f.Key] = f.Value?.DeepClone() })).Select(f => KeyValuePair.Create(f.Key, f.Value?.DeepClone())));
        }
        sound["elements"] = elements;
        return TryRead(sound);
    }

    private static MenuRecord? TryRead(JsonObject json)
    {
        try
        {
            return json.Deserialize<MenuRecord>(PluginJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool Reads<T>(JsonNode? json)
    {
        try
        {
            _ = json.Deserialize<T>(PluginJson.Options);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>What a menu is in one of the styles the player can pick.</summary>
/// <param name="Height">
/// How many units tall its screen is, which everything in the menu and its looks is measured in. For a menu drawn at the menus' lines it's how many of those there are. For one drawn at the window's own
/// pixels it's any number, such as 1080 for one that was drawn up on a picture that tall.
/// </param>
/// <param name="Root">The element that's shown, with all that's in it: one that's on the screen itself, in no other. Several styles can name the same one.</param>
public sealed record MenuInStyle(int Height, string Root);

/// <summary>
/// One of the styles that the player picks among in the options (docs/systems/menus.md#styles): a size, another layout, other colours, or whatever the menus that name it make of it.
/// </summary>
/// <param name="Name">What the player reads in the options.</param>
/// <param name="Lines">
/// How large it is, as how many lines a screen of the menus' has at that size: the game's are 240, 360 and 480, and more is smaller. The credits and a cinematic's captions are drawn at it, and it's what a menu without this
/// style finds its nearest by.
/// </param>
/// <param name="Order">Its place in the options, the lowest first. Those with none come last, by their IDs.</param>
/// <param name="Looks">Looks that take the place of others in every menu while this is picked, each by the look it's in place of. Other colours for the menus there are need nothing else.</param>
public sealed record MenuStyleRecord(RecordId Id, string Name, int Lines, int? Order = null, [property: RefersTo(RecordTypes.MenuLook)] IReadOnlyDictionary<RecordId, RecordId>? Looks = null)
{
    /// <summary>The least and the most lines a screen that's scaled up has: fewer has no room for the game's menus, and more is finer than most windows.</summary>
    public const int LeastLines = 240, MostLines = 1080;
}

/// <summary>
/// A part of a menu. It draws whichever it has of these, in this order: its look's box, its image, the minimap, its text, and what's in it. Places and sizes are in the menus' pixels.
/// </summary>
/// <param name="Parent">The element it's in, or none for the screen.</param>
/// <param name="Order">Where it comes among those in the same parent, the lowest first: which is drawn first, and in a stack, which stands first. Those of one order go by their names.</param>
/// <param name="At">The point of its parent it's placed by, across and down, from 0 to 1: [0.5, 1] is the middle of the bottom. None is the top left. What's in a stack has none, as the stack places it.</param>
/// <param name="Pivot">The point of itself that goes there, from 0 to 1, or none for the same as <c>at</c>, which keeps it inside.</param>
/// <param name="X">How far right of there it is. It moves the element and nothing else.</param>
/// <param name="Y">How far below there it is. It moves the element and nothing else.</param>
/// <param name="Width">How wide it is: a number, a share of its parent such as "50%", "content" for as wide as what's in it, as leaving it out means, or "fill" for all that's left.</param>
/// <param name="Height">How tall it is, as <c>width</c>.</param>
/// <param name="MinWidth">The least wide it can be.</param>
/// <param name="MaxWidth">The most wide it can be, or none for any.</param>
/// <param name="MinHeight">The least tall it can be.</param>
/// <param name="MaxHeight">The most tall it can be, or none for any.</param>
/// <param name="Stack">Puts what's in it side by side or one under another, or none for each in a place of its own.</param>
/// <param name="Gap">How far apart a stack puts them.</param>
/// <param name="Align">Where a stack puts them in the room they leave, across and down, from 0 to 1: [0, 1] is at the bottom. None is the top left.</param>
/// <param name="Padding">The room it keeps clear inside each of its sides.</param>
/// <param name="Margin">The room its parent keeps clear outside each of its sides. Below 0, it hangs over by that much.</param>
/// <param name="Shift">How far from its place it's drawn, with all that's in it. Nothing else makes room for it.</param>
/// <param name="Orbit">Has it go round its place, upright, as a compass's letters go round their ring.</param>
/// <param name="Glide">How many ticks it takes to go to a new place, size, <c>opacity</c>, <c>shift</c>, <c>orbit</c>, <c>turn</c> or <c>tint</c>, once what they go by changes. There are 60 in a second. 0 is at once.</param>
/// <param name="Ease">How its glide, its scroll and its change go. None is at one pace all the way.</param>
/// <param name="Rows">Has what's in it drawn once for each row of a list.</param>
/// <param name="Scroll">Has its list keep to the room there is, cut off at its edges, with the row the cursor is on in sight.</param>
/// <param name="Change">Has what it showed go as something else comes, once what it's for changes.</param>
/// <param name="Press">What a click on it asks the game for, such as <c>accept</c> or <c>back</c>. In a list's row, the cursor goes there first.</param>
/// <param name="Visible">When it's there. While it isn't, it takes no room, and nothing in it is there either. None is always.</param>
/// <param name="Opacity">How solid it and what's in it are, from 0 to 1. It has its room whatever it is. None is wholly.</param>
/// <param name="Look">How its box, its picture and its text look, or which look it has by one of a few names or by a flag.</param>
/// <param name="Ink">Colours for its text in place of its look's, where the game says what those are, as a book's record does.</param>
/// <param name="Image">A picture, or where it comes from, or which it is by one of a few names or by a flag.</param>
/// <param name="Scale">How many times as large as it would be its picture is, with no width or height given, or the minimap's pieces are. None is 1.</param>
/// <param name="Turn">How far its picture is turned about its middle, in degrees clockwise. Its box, its text and what's in it stay upright.</param>
/// <param name="Tint">A colour that its picture, and its <c>fill</c>, is multiplied by, how solid it is too. White changes nothing.</param>
/// <param name="Map">Has it show the minimap, in a menu of a kind that has one.</param>
/// <param name="Text">Its text. A name in braces is what it stands for: "{line}".</param>
/// <param name="Wrap">Whether text too long for its width goes on under itself.</param>
/// <param name="Ellipsis">Whether text too long for its width is cut short to end in "...".</param>
/// <param name="TextAlign">Where each line of its text is across it.</param>
/// <param name="Clip">Has what's in it cut off at its edges, or at others: {} is at its own.</param>
/// <param name="Group">Whether it and all that's in it fade as one picture, so that nothing of it is seen through the rest.</param>
/// <param name="Menu">A part, a menu of that kind, that's in it. What's in this element besides is in the part's slot.</param>
/// <param name="With">What the part is told, by the names of its parameters.</param>
/// <param name="Scene">A 3D scene that it shows, over its box and its picture and under its text and what's in it.</param>
/// <param name="Slot">In a part, whether it's what everything goes in that's in the element holding the part.</param>
/// <param name="EaseBy">Eases for its place and its size as they glide, each by itself, in place of <c>ease</c>.</param>
/// <param name="Enter">Where its glide brings it from as it comes to be there.</param>
/// <param name="Snap">Has it go only on whole units as it moves, for pictures whose pixels are to stay sharp.</param>
/// <param name="Fill">The colour that its box is filled with, in place of its look's. With no box in its look, it's a plain rectangle of that.</param>
public sealed record MenuElement(
    string? Parent = null,
    int Order = 0,
    Vector2? At = null,
    Vector2? Pivot = null,
    MenuValue<int>? X = null,
    MenuValue<int>? Y = null,
    MenuValue<MenuSize>? Width = null,
    MenuValue<MenuSize>? Height = null,
    MenuValue<int>? MinWidth = null,
    MenuValue<int>? MaxWidth = null,
    MenuValue<int>? MinHeight = null,
    MenuValue<int>? MaxHeight = null,
    MenuStack? Stack = null,
    int Gap = 0,
    Vector2? Align = null,
    MenuSides? Padding = null,
    MenuSides? Margin = null,
    MenuShift? Shift = null,
    MenuOrbit? Orbit = null,
    int Glide = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MenuEase Ease = MenuEase.Even,
    MenuRows? Rows = null,
    MenuScroll? Scroll = null,
    MenuChange? Change = null,
    [property: OneOf("menuCommand")] string? Press = null,
    MenuGate? Visible = null,
    MenuValue<float>? Opacity = null,
    [property: RefersTo(RecordTypes.MenuLook)] MenuValue<RecordId>? Look = null,
    [property: RefersTo(RecordTypes.Image)] MenuValue<RecordId>? Image = null,
    float? Scale = null,
    MenuValue<float>? Turn = null,
    MenuValue<Rgba>? Tint = null,
    MenuMap? Map = null,
    string? Text = null,
    bool Wrap = false,
    bool Ellipsis = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MenuTextAlign TextAlign = MenuTextAlign.Left,
    MenuClipping? Clip = null,
    bool Group = false,
    [property: RefersTo(RecordTypes.Menu)] RecordId? Menu = null,
    IReadOnlyDictionary<string, MenuValue<MenuGiven>>? With = null,
    bool Slot = false,
    MenuScene? Scene = null,
    MenuScreen? Screen = null,
    MenuEases? EaseBy = null,
    MenuEnter? Enter = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Snap = false,
    MenuValue<Rgba>? Fill = null,
    MenuInk? Ink = null);

/// <summary>Eases for an element's place and its size as they glide, each by itself. One that isn't here goes by the element's <c>ease</c>.</summary>
/// <param name="X">Its way across.</param>
/// <param name="Y">Its way up and down.</param>
/// <param name="Width">Its width's.</param>
/// <param name="Height">Its height's.</param>
public sealed record MenuEases(MenuEase? X = null, MenuEase? Y = null, MenuEase? Width = null, MenuEase? Height = null);

/// <summary>
/// Where an element comes from, by its <c>glide</c>, as it comes to be there: as the menu comes up, or as its row or what it's in does. What isn't said is as it's to be from the first.
/// </summary>
/// <param name="X">How far right its left edge starts, from that of what it's in.</param>
/// <param name="Y">How far down its top starts, from that of what it's in.</param>
/// <param name="Width">How wide it starts.</param>
/// <param name="Height">How tall it starts.</param>
/// <param name="Opacity">How solid it starts, from 0 to 1.</param>
public sealed record MenuEnter(MenuValue<int>? X = null, MenuValue<int>? Y = null, MenuValue<int>? Width = null, MenuValue<int>? Height = null, float? Opacity = null);

/// <summary>What a text is written in, in place of what its look says: each that's here takes the place of the look's own (docs/systems/menus.md#ink).</summary>
/// <param name="Color">The text's colour.</param>
/// <param name="Pulse">The colour that the cursor's row goes toward and back, in as many ticks as the look's pulse takes.</param>
/// <param name="Shadow">Its shadow's colour. Where it comes from the game and there's none, there's no shadow.</param>
/// <param name="ShadowX">How far right of the letters the shadow is, or none for as far as the look's is, or 1.</param>
/// <param name="ShadowY">How far below them it is, likewise.</param>
/// <param name="Chosen">The text's colour in the cursor's row, or none for what its look's <c>chosen</c> says.</param>
public sealed record MenuInk(MenuValue<Rgba>? Color = null, MenuValue<Rgba>? Pulse = null, MenuValue<Rgba>? Shadow = null, MenuValue<int>? ShadowX = null, MenuValue<int>? ShadowY = null,
    MenuValue<Rgba>? Chosen = null);

/// <summary>Room along each side of an element, in whole pixels of the menus'.</summary>
/// <param name="Left">The left side's.</param>
/// <param name="Top">The top's.</param>
/// <param name="Right">The right side's.</param>
/// <param name="Bottom">The bottom's.</param>
public readonly record struct MenuSides(int Left = 0, int Top = 0, int Right = 0, int Bottom = 0);

/// <summary>A list of the menu's model's, whose rows an element draws what's in it for.</summary>
/// <param name="Bind">The list. Where it has a cursor, pointing at a row moves it there and a click takes the row. In an element with no stack each row has all of its room, and what's drawn for it a place of its own.</param>
/// <param name="As">What a row is called in what's drawn for it: with <c>choice</c>, its text is <c>choice.text</c>.</param>
/// <param name="GapAfter">Whether the last row has the stack's gap after it as the others have, so that the element is that much larger and pointing there is pointing at the row.</param>
public sealed record MenuRows([property: OneOf("menuList")] string Bind, string As, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool GapAfter = false);

/// <summary>Which rows of a list that scrolls are in sight.</summary>
public enum MenuKeep
{
    /// <summary>Those that were, for as long as the cursor's row is one of them.</summary>
    InSight,
    /// <summary>The cursor's row is in the middle, but near the list's ends.</summary>
    Middle,
    /// <summary>
    /// What's being read: up and down go to the next row that isn't wholly in sight that way, wherever the cursor is, and on for as long as they're held. It starts at the cursor's row, or at the end where that has it in sight.
    /// </summary>
    Reading,
}

/// <summary>A list that scrolls (docs/systems/menus.md#a-list-that-scrolls). The wheel moves it too.</summary>
/// <param name="Ticks">How many ticks it takes to get there. There are 60 in a second. 0 is at once.</param>
/// <param name="Keep">Whether the cursor's row is only kept in sight, or in the middle.</param>
/// <param name="Step">Has it stop only at every so many of the menu's units, such as from one row to the next where they're all as tall, so that none is cut in two. None is anywhere.</param>
/// <param name="Pace">How many of the menu's units it goes in a tick, in place of <c>ticks</c>, so that a long way takes longer than a short one. Sent on before it's there, it goes faster, to be there as soon as it would have been.</param>
/// <param name="Ends">How much room there is before the first row and after the last, which goes by with them, as for edges that fade.</param>
/// <param name="CarriesCursor">Whether the wheel brings the cursor along where the pointer is on no row, to the nearest that's still in sight. Otherwise it leaves the cursor where it is, in sight or not. With the pointer on a row, that's the cursor's.</param>
public sealed record MenuScroll(float Ticks = 0, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MenuKeep Keep = MenuKeep.InSight, int? Step = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool CarriesCursor = false, float? Pace = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Ends = 0);

/// <summary>How what an element showed goes as something else comes.</summary>
public enum MenuChangeHow
{
    /// <summary>One fades out as the other fades in.</summary>
    Fade,
    /// <summary>One moves out as the other moves in after it, as pages side by side do.</summary>
    Slide,
}

/// <summary>
/// Has an element show what it showed before, for a while, as what it shows now comes (docs/systems/menus.md#a-change). Changed again before it's over, all of them go on at once.
/// </summary>
/// <param name="On">What it's for: a value, or a list of them. Once one of them is another, the element changes.</param>
/// <param name="Ticks">How many ticks it takes. There are 60 in a second.</param>
/// <param name="How">Whether they fade or slide.</param>
/// <param name="X">For a slide, how far right what comes starts from when a number in <c>on</c> goes up. When one goes down it's as far left. One of a few names goes up to a later of them, and a text always does.</param>
/// <param name="Y">For a slide, how far down.</param>
/// <param name="Clip">Whether what's in the element is cut off at its edges as it changes, and only then.</param>
public sealed record MenuChange([property: JsonConverter(typeof(OneOrMoreNamesConverter))] IReadOnlyList<string> On, float Ticks,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MenuChangeHow How = MenuChangeHow.Fade, int X = 0, int Y = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Clip = false)
{
    /// <summary>The most values that one is for.</summary>
    public const int Most = 16;
}

/// <summary>A condition on something the menu's model knows: a flag that's on, or a text, a picture or a list that isn't empty.</summary>
/// <param name="Bind">What it goes by, such as <c>speaking</c> or <c>speaker.name</c>.</param>
/// <param name="Inverted">Whether it's the other way round.</param>
/// <param name="Is">What it has to be, or a list of those it can be: a number, or a name for a value that's one of a few. Of a list of the menu's, it's how many rows it has.</param>
public sealed record MenuGate(string Bind, bool Inverted = false, [property: JsonConverter(typeof(OneOrMoreConverter))] IReadOnlyList<string>? Is = null)
{
    /// <summary>The number that one of <see cref="Is"/> is, or null for a name.</summary>
    public static int? NumberOf(string said) => int.TryParse(said, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
}

/// <summary>How far an element is drawn from its place.</summary>
/// <param name="X">How far right.</param>
/// <param name="Y">How far down.</param>
public sealed record MenuShift(MenuValue<float>? X = null, MenuValue<float>? Y = null);

/// <summary>An element's way round its place.</summary>
/// <param name="Angle">Where it is on it, in degrees clockwise from the top.</param>
/// <param name="Radius">How far from its place it is.</param>
/// <param name="RadiusDown">How far above and below it is, for an oval. None is the same as <c>radius</c>.</param>
public sealed record MenuOrbit(MenuValue<float> Angle, MenuValue<float> Radius, MenuValue<float>? RadiusDown = null);

/// <summary>The minimap in an element: the pieces of its plan that the party has seen, the player's bright, cut off at the element's edges. The game says which there are.</summary>
/// <param name="Whole">Whether it's the whole plan, from its top left. While it isn't, or with none, the player's piece is in the middle.</param>
public sealed record MenuMap(MenuValue<bool>? Whole = null);

/// <summary>
/// How an element's box, picture and text look (docs/systems/menus.md#looks). What's in an element doesn't take its look.
/// </summary>
/// <param name="Label">What it is, for whoever makes mods. The game never shows it.</param>
/// <param name="Font">The text's font, or none for the game's main one.</param>
/// <param name="Size">
/// How large the text is, in the menu's units, for a font made from a font file: its <c>outline.size</c> in place of its own, with its lines as far apart for that. With none, the text is as large on the screen
/// as in the game's own menus of that style.
/// </param>
/// <param name="Color">The text's colour, which a look for text needs.</param>
/// <param name="Chosen">What's different in the row the cursor is on.</param>
/// <param name="Box">A box drawn without a picture: filled, bordered, feathered.</param>
/// <param name="Slices">A box drawn from a picture cut in nine, in place of <c>box</c>.</param>
/// <param name="Picture">The corners and edges of the element's own image, with either kind of box or none.</param>
/// <param name="Buttons">How the buttons in the text are drawn, such as <c>{button.use}</c>'s. With none, each is its name in a small box in the text's colour.</param>
/// <param name="Shadow">A shadow under the text's letters.</param>
/// <param name="Slim">When the text is in the game's slim font, whichever that is, rather than its main one, or null for never. A look with a <c>font</c> of its own has that.</param>
public sealed record MenuLookRecord(RecordId Id, string? Label = null, [property: RefersTo(RecordTypes.Font)] RecordId? Font = null, int? Size = null, Rgba? Color = null,
    MenuChosen? Chosen = null, BoxStyle? Box = null, NineSlice? Slices = null, PictureStyle? Picture = null, MenuButtons? Buttons = null, MenuShadow? Shadow = null, MenuSlim? Slim = null);

/// <summary>When a text is in the game's slim font.</summary>
public enum MenuSlim
{
    /// <summary>Always.</summary>
    Always,
    /// <summary>Where it would be wider than its element's <c>maxWidth</c> in the main one.</summary>
    TooWide,
}

/// <summary>A shadow under a text's letters: the letters again in another colour, a little way off, and as solid as the text is.</summary>
/// <param name="Color">Its colour.</param>
/// <param name="X">How far right of the letters it is, in the menu's units.</param>
/// <param name="Y">How far below them it is.</param>
public sealed record MenuShadow(Rgba Color, int X = 1, int Y = 1)
{
    /// <summary>The furthest one is from its letters.</summary>
    public const int Furthest = 256;
}

/// <summary>How the buttons in a text are drawn (docs/systems/menus.md#buttons-in-a-text).</summary>
/// <param name="Cap">The look of the small box that a button's name is in: its box or slices, and its text's font, size and colour. With none, a line round it in the text's colour.</param>
/// <param name="Height">How tall a button is, in the menu's units, or none for as tall as a line of the text.</param>
/// <param name="Pictures">Pictures in place of the box and the name, by the button's name: <c>pad.a</c>, <c>mouse.left</c>, <c>key.e</c>. One is as tall as a button, and as wide as that makes it.</param>
/// <param name="Colors">Colours for the names of some buttons, by the button's name, in place of the cap's or the text's.</param>
public sealed record MenuButtons([property: RefersTo(RecordTypes.MenuLook)] RecordId? Cap = null, int? Height = null,
    [property: RefersTo(RecordTypes.Image)] IReadOnlyDictionary<string, RecordId>? Pictures = null, IReadOnlyDictionary<string, Rgba>? Colors = null)
{
    /// <summary>The most buttons that one text has.</summary>
    public const int Most = 32;
}

/// <summary>What's different in the row the cursor is on.</summary>
/// <param name="Color">The text's colour there, or none for the look's own.</param>
/// <param name="Pulse">Has the text go toward another colour and back, over and over.</param>
/// <param name="Box">The box there, in place of the look's own box or slices, or none for those.</param>
/// <param name="Picture">How the element's image is there, in place of the look's own <c>picture</c>, or none for that. Its pulse starts as the cursor comes.</param>
public sealed record MenuChosen(Rgba? Color = null, ColorPulse? Pulse = null, BoxStyle? Box = null, PictureStyle? Picture = null);

/// <summary>A colour going smoothly toward another and back, over and over.</summary>
/// <param name="Color">The colour it goes toward, and comes to halfway through, or none for the text's own, which <c>chosen</c>'s then goes toward and back.</param>
/// <param name="Ticks">How many ticks one pulse takes, there and back. There are 60 in a second.</param>
public sealed record ColorPulse(Rgba? Color, int Ticks);

/// <summary>What a <see cref="MenuSize"/>'s number is, if it has one.</summary>
public enum MenuSizeKind
{
    /// <summary>As large as what's in it.</summary>
    Content,
    /// <summary>Pixels of the menus'.</summary>
    Pixels,
    /// <summary>A share of the parent, from 0 to 1.</summary>
    Share,
    /// <summary>All that's left.</summary>
    Fill,
}

/// <summary>A size of an element's one way: a number of pixels, a share of its parent (<c>"50%"</c>), <c>"content"</c> or <c>"fill"</c>.</summary>
/// <param name="Value">The pixels, or the share as a percent, so that it's written as it was read.</param>
[JsonConverter(typeof(Converter))]
public readonly record struct MenuSize(MenuSizeKind Kind, float Value = 0)
{
    /// <summary>What a size is, in words.</summary>
    public const string Shape = "A size is a whole number of pixels, a share of the parent such as \"50%\", \"content\" or \"fill\".";

    public static MenuSize Content => new(MenuSizeKind.Content);

    public static MenuSize Fill => new(MenuSizeKind.Fill);

    public static MenuSize Pixels(int pixels) => new(MenuSizeKind.Pixels, pixels);

    /// <summary>A share of the parent, in percent.</summary>
    public static MenuSize Percent(float percent) => new(MenuSizeKind.Share, percent);

    /// <summary>A size as text has it, or null for text that isn't one.</summary>
    public static MenuSize? Parse(string text) => text switch
    {
        "content" => Content,
        "fill" => Fill,
        [.. var share, '%'] when float.TryParse(share, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent) && float.IsFinite(percent) => Percent(percent),
        _ when int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var pixels) => Pixels(pixels),
        _ => null,
    };

    /// <summary>What sort of size a property comes to, whatever it goes by: pixels, where it's a number of the menu's as it is. Null for one that isn't there.</summary>
    public static MenuSizeKind? KindOf(MenuValue<MenuSize>? size) => size is not { } its ? null : its.Bind is null ? its.Given?.Kind
        : its.Stops is [var first, ..] ? first.Value.Kind : its.Each is { IsShare: true } ? MenuSizeKind.Share : MenuSizeKind.Pixels;

    public override string ToString() => Kind switch
    {
        MenuSizeKind.Content => "content",
        MenuSizeKind.Fill => "fill",
        MenuSizeKind.Share => Value.ToString(CultureInfo.InvariantCulture) + "%",
        _ => Value.ToString(CultureInfo.InvariantCulture),
    };

    private sealed class Converter : JsonConverter<MenuSize>
    {
        public override MenuSize Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
        {
            JsonTokenType.Number when reader.TryGetInt32(out var pixels) => Pixels(pixels),
            // A number in quotes is a slip that would read as one here and nowhere else.
            JsonTokenType.String when reader.GetString() is { } text && Parse(text) is { Kind: not MenuSizeKind.Pixels } size => size,
            _ => throw new JsonException(Shape),
        };

        public override void Write(Utf8JsonWriter writer, MenuSize value, JsonSerializerOptions options)
        {
            if (value.Kind == MenuSizeKind.Pixels)
                writer.WriteNumberValue((int)value.Value);
            else
                writer.WriteStringValue(value.ToString());
        }
    }
}

/// <summary>
/// A property of a menu's that's either given or comes from what the menu's model knows: a literal, such as an image's ID; or
/// <c>{ "bind": "speaker.portrait", "otherwise": "mymod:image/nobody" }</c>; or so much for each, <c>{ "bind": "ally.number", "from": -10, "each": 28 }</c>; or by stops,
/// <c>{ "bind": "time.hour", "stops": [[5, 0], [7, 1]] }</c>. Every property that can be bound has this one shape.
/// </summary>
/// <param name="Bind">The model's value it is, or null where it's given.</param>
/// <param name="Given">What it is, or where it's bound, what it is while the model has none.</param>
/// <param name="Stops">
/// What it is at some of the model's numbers, from the least. Between two it goes evenly, and past the ends it stays. A flag is 0 or 1. For a value that's one of a few names, what it is for each, and for one
/// that's left out what it is for the first. A look and a picture go by names or by a flag alone, as there's nothing between two.
/// </param>
/// <param name="Toward">For one that goes by a track, other stops in place of those while that's going to a stop or is there, by the stop.</param>
/// <param name="From">For one that has so much for each, what it is while the model's number is 0, or none for 0.</param>
/// <param name="Each">How much more it is for each one of the model's number, in place of <paramref name="Stops"/>.</param>
[JsonConverter(typeof(MenuValueConverter))]
public readonly record struct MenuValue<T>(string? Bind, T? Given, IReadOnlyList<MenuStop<T>>? Stops = null, IReadOnlyDictionary<string, IReadOnlyList<MenuStop<T>>>? Toward = null,
    MenuAmount? From = null, MenuAmount? Each = null) where T : struct
{
    public static implicit operator MenuValue<T>(T given) => new(null, given);
}

/// <summary>What's asked of a property whether or not it's bound.</summary>
public static class MenuValues
{
    /// <summary>All that a property is said to be, whatever it goes by: what it's given, and what it is at each of its stops. What the menu's model would have it be isn't known.</summary>
    public static IEnumerable<T> All<T>(this MenuValue<T>? value) where T : struct =>
        value is not { } its ? [] : [.. its.Given is { } given ? [given] : Array.Empty<T>(), .. (its.Stops ?? []).Concat((its.Toward?.Values ?? []).SelectMany(t => t)).Select(s => s.Value)];
}

/// <summary>What a property that goes by a number has for each one of it, or is at 0: a number, or of a size a share (<c>"100%"</c>).</summary>
/// <param name="Value">The number, which needn't be whole, or the share as a percent.</param>
[JsonConverter(typeof(Converter))]
public readonly record struct MenuAmount(float Value, bool IsShare = false)
{
    /// <summary>What one is, in words.</summary>
    public const string Shape = "It's a number, such as 28 or -0.5, or for a size a share such as \"100%\".";

    /// <summary>The furthest one is from 0, which is a hundred times round.</summary>
    public const float Furthest = 36000;

    public static implicit operator MenuAmount(float value) => new(value);

    /// <summary>An amount as text has it, or null for text that isn't one.</summary>
    public static MenuAmount? Parse(string text) => float.TryParse(text is [.. var share, '%'] ? share : text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
        && float.IsFinite(number) ? new(number, text.EndsWith('%')) : null;

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture) + (IsShare ? "%" : "");

    private sealed class Converter : JsonConverter<MenuAmount>
    {
        public override MenuAmount Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
        {
            JsonTokenType.Number when reader.TryGetSingle(out var number) => number,
            // A number in quotes is a slip, as it is of a size.
            JsonTokenType.String when reader.GetString() is { } text && Parse(text) is { IsShare: true } share => share,
            _ => throw new JsonException(Shape),
        };

        public override void Write(Utf8JsonWriter writer, MenuAmount value, JsonSerializerOptions options)
        {
            if (value.IsShare)
                writer.WriteStringValue(value.ToString());
            else
                writer.WriteNumberValue(value.Value);
        }
    }
}

/// <summary>What a property is at one of the numbers it goes by, written as the two in a list: <c>[7, 0.6]</c>. Or at one of the names: <c>["Spell", 0.6]</c>.</summary>
/// <param name="Name">The name it's at, or null for a number.</param>
public readonly record struct MenuStop<T>(float At, T Value, string? Name = null) where T : struct
{
    public MenuStop(string name, T value) : this(0, value, name)
    {
    }
}

/// <summary>Reads and writes a <see cref="MenuValue{T}"/> of any type.</summary>
public sealed class MenuValueConverter : JsonConverterFactory
{
    /// <summary>The fields of one that's bound.</summary>
    public const string Bind = "bind", Otherwise = "otherwise", Stops = "stops", Toward = "toward", From = "from", Each = "each";

    public override bool CanConvert(Type typeToConvert) => TypeIn(typeToConvert) is not null;

    /// <summary>What a <see cref="MenuValue{T}"/> is of, or null for any other type.</summary>
    public static Type? TypeIn(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(MenuValue<>) ? type.GetGenericArguments()[0] : null;

    /// <summary>Whether a property of a type can go by stops.</summary>
    public static bool HasStops(Type type) => type != typeof(bool) && type != typeof(MenuGiven);

    /// <summary>Whether there's something between two of a type's values, so that a property of it can go by any number's stops. One without goes by names or by a flag.</summary>
    public static bool HasBetween(Type type) => HasStops(type) && type != typeof(RecordId);

    /// <summary>Whether a property of a type can be so much for each one of a number, which a colour can't.</summary>
    public static bool HasEach(Type type) => HasBetween(type) && type != typeof(Rgba);

    /// <summary>What goes with a bind for a property of a type, in words.</summary>
    private static string Fields(Type type) => type == typeof(RecordId) ? "stops or otherwise" : HasEach(type) ? "stops, or from and each" : HasStops(type) ? Stops : Otherwise;

    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options) => TypeIn(typeToConvert) switch
    {
        // Named, as the packages' runtime is trimmed of what's only made by its type.
        { } t when t == typeof(RecordId) => new Of<RecordId>(),
        { } t when t == typeof(int) => new Of<int>(),
        { } t when t == typeof(float) => new Of<float>(),
        { } t when t == typeof(bool) => new Of<bool>(),
        { } t when t == typeof(Rgba) => new Of<Rgba>(),
        { } t when t == typeof(MenuSize) => new Of<MenuSize>(),
        { } t when t == typeof(MenuGiven) => new Of<MenuGiven>(),
        { } t => throw new NotSupportedException($"No menu value is of {t.Name}."),
        null => null,
    };

    private sealed class Of<T> : JsonConverter<MenuValue<T>> where T : struct
    {
        public override MenuValue<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                return new(null, Given(ref reader, options));
            string? bind = null;
            T? otherwise = null;
            List<MenuStop<T>>? stops = null;
            Dictionary<string, IReadOnlyList<MenuStop<T>>>? toward = null;
            MenuAmount? from = null, each = null;
            var (isStrict, hasStops, hasEach) = (options.UnmappedMemberHandling == JsonUnmappedMemberHandling.Disallow, HasStops(typeof(T)), HasEach(typeof(T)));
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var name = reader.GetString();
                reader.Read();
                if (name == Bind)
                    bind = reader.TokenType == JsonTokenType.String ? reader.GetString() : throw new JsonException("bind is the name of something the menu knows.");
                else if (name == Otherwise)
                    otherwise = reader.TokenType == JsonTokenType.Null ? null : Given(ref reader, options);
                else if (name == Stops && hasStops)
                    stops = reader.TokenType == JsonTokenType.Null ? null : ReadStops(ref reader, options);
                else if (name == Toward && HasBetween(typeof(T)))
                    toward = reader.TokenType == JsonTokenType.Null ? null : ReadToward(ref reader, options);
                else if (name == From && hasEach)
                    from = Amount(ref reader, options);
                else if (name == Each && hasEach)
                    each = Amount(ref reader, options);
                else if (isStrict)
                    throw new JsonException($"There's no field called \"{name}\" here: it's bind, and {Fields(typeof(T))}.");
                else
                    reader.Skip();
            }
            return new(bind ?? throw new JsonException("It needs its bind, the name of something the menu knows."), otherwise, stops, toward, from, each);
        }

        private static MenuAmount? Amount(ref Utf8JsonReader reader, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return null;
            var amount = Of<MenuAmount>.Given(ref reader, options);
            return amount.IsShare && typeof(T) != typeof(MenuSize) ? throw new JsonException("Only a width or a height is a share: this is a number, such as 28 or -0.5.") : amount;
        }

        private static Dictionary<string, IReadOnlyList<MenuStop<T>>> ReadToward(ref Utf8JsonReader reader, JsonSerializerOptions options)
        {
            const string shape = "toward has stops by the stop that a track is going to, such as { \"away\": [[0, 1], [10, 0]] }.";
            var toward = new Dictionary<string, IReadOnlyList<MenuStop<T>>>();
            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException(shape);
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var to = reader.GetString()!;
                reader.Read();
                toward[to] = reader.TokenType == JsonTokenType.StartArray ? ReadStops(ref reader, options) : throw new JsonException(shape);
            }
            return toward;
        }

        private const string StopShape = "Stops are a list of pairs, each a number, or a name for a value that's one of a few, and what it is there, such as [[5, 0], [7, 1]].";

        private static List<MenuStop<T>> ReadStops(ref Utf8JsonReader reader, JsonSerializerOptions options)
        {
            var stops = new List<MenuStop<T>>();
            if (reader.TokenType != JsonTokenType.StartArray)
                throw new JsonException(StopShape);
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType != JsonTokenType.StartArray || !reader.Read())
                    throw new JsonException(StopShape);
                var (at, name) = (0f, reader.TokenType == JsonTokenType.String ? reader.GetString() : null);
                if (name is null && (reader.TokenType != JsonTokenType.Number || !reader.TryGetSingle(out at)) || !reader.Read() || reader.TokenType == JsonTokenType.EndArray)
                    throw new JsonException(StopShape);
                stops.Add(new(at, Given(ref reader, options), name));
                if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
                    throw new JsonException(StopShape);
            }
            return stops;
        }

        // An exception with a path of its own, as reading another type throws, would keep the serializer from giving the field's.
        internal static T Given(ref Utf8JsonReader reader, JsonSerializerOptions options)
        {
            try
            {
                return JsonSerializer.Deserialize<T>(ref reader, options);
            }
            catch (JsonException e)
            {
                throw new JsonException(e.Message.Split(" Path: $", 2)[0]);
            }
        }

        public override void Write(Utf8JsonWriter writer, MenuValue<T> value, JsonSerializerOptions options)
        {
            if (value.Bind is not { } bind)
            {
                JsonSerializer.Serialize(writer, value.Given, options);
                return;
            }
            writer.WriteStartObject();
            writer.WriteString(Bind, bind);
            if (value.Stops is { } stops)
            {
                writer.WritePropertyName(Stops);
                WriteStops(stops);
            }
            foreach (var (name, amount) in new[] { (From, value.From), (Each, value.Each) })
            {
                if (amount is not { } its)
                    continue;
                writer.WritePropertyName(name);
                JsonSerializer.Serialize(writer, its, options);
            }
            if (value.Toward is { } toward)
            {
                writer.WriteStartObject(Toward);
                foreach (var (to, its) in toward)
                {
                    writer.WritePropertyName(to);
                    WriteStops(its);
                }
                writer.WriteEndObject();
            }
            if (value.Given is { } otherwise)
            {
                writer.WritePropertyName(Otherwise);
                JsonSerializer.Serialize(writer, otherwise, options);
            }
            writer.WriteEndObject();

            void WriteStops(IReadOnlyList<MenuStop<T>> all)
            {
                writer.WriteStartArray();
                foreach (var stop in all)
                {
                    writer.WriteStartArray();
                    if (stop.Name is { } name)
                        writer.WriteStringValue(name);
                    else
                        writer.WriteNumberValue(stop.At);
                    JsonSerializer.Serialize(writer, stop.Value, options);
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();
            }
        }
    }
}

/// <summary>A list of whole numbers and names that one alone can be written for. A number is kept as its digits.</summary>
public sealed class OneOrMoreConverter : JsonConverter<IReadOnlyList<string>>
{
    public override IReadOnlyList<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
            return [One(ref reader)];
        var all = new List<string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            all.Add(One(ref reader));
        return all;
    }

    private static string One(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.Number when reader.TryGetInt32(out var number) => number.ToString(CultureInfo.InvariantCulture),
        JsonTokenType.String => reader.GetString()!,
        _ => throw new JsonException("It's a whole number or a name, or a list of them, such as [1, 2]."),
    };

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<string> value, JsonSerializerOptions options)
    {
        if (value is not [_])
            writer.WriteStartArray();
        foreach (var said in value)
        {
            if (MenuGate.NumberOf(said) is { } number)
                writer.WriteNumberValue(number);
            else
                writer.WriteStringValue(said);
        }
        if (value is not [_])
            writer.WriteEndArray();
    }
}

/// <summary>A list of names that one alone can be written for.</summary>
public sealed class OneOrMoreNamesConverter : JsonConverter<IReadOnlyList<string>>
{
    public override IReadOnlyList<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        const string shape = "It's a name, or a list of them, such as [\"line\", \"speaker.name\"].";
        if (reader.TokenType == JsonTokenType.String)
            return [reader.GetString()!];
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException(shape);
        var all = new List<string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            all.Add(reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException(shape));
        return all;
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<string> value, JsonSerializerOptions options)
    {
        if (value is [var one])
        {
            writer.WriteStringValue(one);
            return;
        }
        writer.WriteStartArray();
        foreach (var name in value)
            writer.WriteStringValue(name);
        writer.WriteEndArray();
    }
}
