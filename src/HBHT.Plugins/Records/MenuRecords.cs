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
/// <param name="Label">What it is, for whoever makes mods. The game never shows it.</param>
/// <param name="FadeIn">How many ticks it takes to fade in, 0 for at once.</param>
/// <param name="FadeOut">How many ticks it takes to fade out, 0 for at once.</param>
public sealed record MenuRecord([property: JsonPropertyOrder(-1)] RecordId Id, [property: JsonPropertyOrder(-1)] MenuKind Kind, [property: JsonPropertyOrder(-1)] MenuResolution Resolution,
    IReadOnlyDictionary<string, MenuElement> Elements, [property: JsonPropertyOrder(-1)] string? Label = null, [property: JsonPropertyOrder(-1)] float FadeIn = 0,
    [property: JsonPropertyOrder(-1)] float FadeOut = 0)
{
    /// <summary>The most elements a menu has.</summary>
    public const int MostElements = 256;

    /// <summary>The most elements that are each in the one before.</summary>
    public const int MostDeep = 24;

    /// <summary>The furthest any place or size of a menu's goes, in its pixels.</summary>
    public const int Furthest = 4096;

    /// <summary>The longest a fade or a step of a pulse takes, in ticks: a minute.</summary>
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
        foreach (var (name, value) in json.Where(f => f.Key is not ("id" or "kind" or "elements")))
        {
            if (TryRead(new JsonObject { ["id"] = json["id"]?.DeepClone(), [name] = value?.DeepClone() }) is not null)
                sound[name] = value?.DeepClone();
        }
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

/// <summary>
/// A part of a menu. It draws whichever it has of these, in this order: its style's box, its image, its text, and what's in it. Places and sizes are in the menus' pixels.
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
/// <param name="Rows">Has what's in it drawn once for each row of a list.</param>
/// <param name="Visible">When it's there. While it isn't, it takes no room, and nothing in it is there either. None is always.</param>
/// <param name="Opacity">How solid it and what's in it are, from 0 to 1. It has its room whatever it is. None is wholly.</param>
/// <param name="Style">How its box and its text look.</param>
/// <param name="Image">A picture, or where it comes from.</param>
/// <param name="Text">Its text. A name in braces is what it stands for: "{line}".</param>
/// <param name="Wrap">Whether text too long for its width goes on under itself.</param>
/// <param name="Ellipsis">Whether text too long for its width is cut short to end in "...".</param>
/// <param name="TextAlign">Where each line of its text is across it.</param>
/// <param name="Clip">Whether what's in it is cut off at its edges.</param>
public sealed record MenuElement(
    string? Parent = null,
    int Order = 0,
    Vector2? At = null,
    Vector2? Pivot = null,
    int X = 0,
    int Y = 0,
    MenuSize? Width = null,
    MenuSize? Height = null,
    int MinWidth = 0,
    int? MaxWidth = null,
    int MinHeight = 0,
    int? MaxHeight = null,
    MenuStack? Stack = null,
    int Gap = 0,
    Vector2? Align = null,
    MenuSides? Padding = null,
    MenuSides? Margin = null,
    MenuRows? Rows = null,
    MenuGate? Visible = null,
    float? Opacity = null,
    [property: RefersTo(RecordTypes.MenuStyle)] RecordId? Style = null,
    [property: RefersTo(RecordTypes.Image)] MenuValue<RecordId>? Image = null,
    string? Text = null,
    bool Wrap = false,
    bool Ellipsis = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MenuTextAlign TextAlign = MenuTextAlign.Left,
    bool Clip = false);

/// <summary>Room along each side of an element, in whole pixels of the menus'.</summary>
/// <param name="Left">The left side's.</param>
/// <param name="Top">The top's.</param>
/// <param name="Right">The right side's.</param>
/// <param name="Bottom">The bottom's.</param>
public readonly record struct MenuSides(int Left = 0, int Top = 0, int Right = 0, int Bottom = 0);

/// <summary>A list of the menu's model's, whose rows an element draws what's in it for.</summary>
/// <param name="Bind">The list. Where it has a cursor, pointing at a row moves it there and a click takes the row.</param>
/// <param name="As">What a row is called in what's drawn for it: with <c>choice</c>, its text is <c>choice.text</c>.</param>
public sealed record MenuRows([property: OneOf("menuList")] string Bind, string As);

/// <summary>A condition on something the menu's model knows: a flag that's on, or a text, a picture or a list that isn't empty.</summary>
/// <param name="Bind">What it goes by, such as <c>speaking</c> or <c>speaker.name</c>.</param>
/// <param name="Inverted">Whether it's the other way round.</param>
public sealed record MenuGate(string Bind, bool Inverted = false);

/// <summary>
/// How an element's box and text look (docs/systems/menus.md#styles). What's in an element doesn't take its style.
/// </summary>
/// <param name="Label">What it is, for whoever makes mods. The game never shows it.</param>
/// <param name="Font">The text's font, or none for the game's main one.</param>
/// <param name="Color">The text's colour, which a style for text needs.</param>
/// <param name="Chosen">What's different in the row the cursor is on.</param>
/// <param name="Box">A box drawn without a picture: filled, bordered, feathered.</param>
/// <param name="Slices">A box drawn from a picture cut in nine, in place of <c>box</c>.</param>
public sealed record MenuStyleRecord(RecordId Id, string? Label = null, [property: RefersTo(RecordTypes.Font)] RecordId? Font = null, Rgba? Color = null,
    MenuChosen? Chosen = null, BoxStyle? Box = null, NineSlice? Slices = null);

/// <summary>What's different about text in the row the cursor is on.</summary>
/// <param name="Color">Its colour there, or none for the style's own.</param>
/// <param name="Pulse">Has it go toward another colour and back, over and over.</param>
public sealed record MenuChosen(Rgba? Color = null, ColorPulse? Pulse = null);

/// <summary>A colour going toward another and back in even steps, as the original's cursors do.</summary>
/// <param name="To">The colour it goes toward. It turns back a step short of it.</param>
/// <param name="Steps">How many steps the whole way is. Each is a whole number of a colour's 255, rounded down, so a colour that differs by less than this doesn't move.</param>
/// <param name="StepTicks">How many ticks a step lasts.</param>
public sealed record ColorPulse(Rgba To, int Steps, int StepTicks)
{
    /// <summary>The most steps a pulse has.</summary>
    public const int MostSteps = 255;
}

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
/// A property of a menu's that's either given or comes from what the menu's model knows: a literal, such as an image's ID, or
/// <c>{ "bind": "speaker.portrait", "otherwise": "mymod:image/nobody" }</c>. Every property that can be bound has this one shape.
/// </summary>
/// <param name="Bind">The model's value it is, or null where it's given.</param>
/// <param name="Given">What it is, or where it's bound, what it is while the model has none.</param>
[JsonConverter(typeof(MenuValueConverter))]
public readonly record struct MenuValue<T>(string? Bind, T? Given) where T : struct;

/// <summary>Reads and writes a <see cref="MenuValue{T}"/> of any type.</summary>
public sealed class MenuValueConverter : JsonConverterFactory
{
    /// <summary>The fields of one that's bound.</summary>
    public const string Bind = "bind", Otherwise = "otherwise";

    public override bool CanConvert(Type typeToConvert) => TypeIn(typeToConvert) is not null;

    /// <summary>What a <see cref="MenuValue{T}"/> is of, or null for any other type.</summary>
    public static Type? TypeIn(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(MenuValue<>) ? type.GetGenericArguments()[0] : null;

    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options) => TypeIn(typeToConvert) switch
    {
        // Named, as the packages' runtime is trimmed of what's only made by its type.
        { } t when t == typeof(RecordId) => new Of<RecordId>(),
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
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var name = reader.GetString();
                reader.Read();
                if (name == Bind)
                    bind = reader.TokenType == JsonTokenType.String ? reader.GetString() : throw new JsonException("bind is the name of something the menu knows.");
                else if (name == Otherwise)
                    otherwise = reader.TokenType == JsonTokenType.Null ? null : Given(ref reader, options);
                else if (options.UnmappedMemberHandling == JsonUnmappedMemberHandling.Disallow)
                    throw new JsonException($"There's no field called \"{name}\" here: it's bind, and otherwise.");
                else
                    reader.Skip();
            }
            return new(bind ?? throw new JsonException("It needs its bind, the name of something the menu knows."), otherwise);
        }

        // An exception with a path of its own, as reading another type throws, would keep the serializer from giving the field's.
        private static T Given(ref Utf8JsonReader reader, JsonSerializerOptions options)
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
            if (value.Given is { } otherwise)
            {
                writer.WritePropertyName(Otherwise);
                JsonSerializer.Serialize(writer, otherwise, options);
            }
            writer.WriteEndObject();
        }
    }
}
