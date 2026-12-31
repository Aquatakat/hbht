using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

// What a menu has besides its boxes, pictures and texts (docs/systems/menus.md): parts that other menus hold.

// ---- Parts -----------------------------------------------------------------------------------------------------------------

/// <summary>Something that a part is told by the menu that holds it, in that element's <c>with</c>. In the part it's a value like any other.</summary>
/// <param name="Kind">What sort of thing it is.</param>
/// <param name="Label">What it is, for whoever holds the part.</param>
/// <param name="Otherwise">What it is where it isn't told. With none, it has to be.</param>
/// <param name="Moves">Whether it may change all the time, as the way the camera looks does. Then what goes by it in the part is only what a moving value can be in.</param>
public sealed record MenuParameter(MenuValueKind Kind, string? Label = null, MenuGiven? Otherwise = null, bool Moves = false);

/// <summary>What a part is told, as it's written: words, the ID of a picture, a number, or true or false.</summary>
[JsonConverter(typeof(Converter))]
public readonly record struct MenuGiven(string? Text, double? Number = null, bool? Flag = null)
{
    /// <summary>What there is to write, in words.</summary>
    public const string Shape = "It's words, the ID of a picture, a number, or true or false.";

    public static implicit operator MenuGiven(string text) => new(text);
    public static implicit operator MenuGiven(float number) => new(null, float.IsFinite(number) ? (double)(decimal)number : number);
    public static implicit operator MenuGiven(bool flag) => new(null, Flag: flag);

    /// <summary>Whether it's something a value of a kind can be.</summary>
    public bool Fits(MenuValueKind kind) => kind switch
    {
        MenuValueKind.Text => Text is not null || Number is not null,
        MenuValueKind.Command => Text is not null,
        MenuValueKind.Image => Text is not null && RecordId.TryParse(Text, out var id) && id.Type == RecordTypes.Image,
        MenuValueKind.Flag => Flag is not null,
        MenuValueKind.Number => Number is { } n && n == Math.Floor(n) && Math.Abs(n) <= int.MaxValue,
        _ => Number is { } n && float.IsFinite((float)n),
    };

    /// <summary>It as a model's value of a kind is (<c>IMenuModel.Value</c>), or as nothing where it isn't one.</summary>
    public object? As(MenuValueKind kind) => kind switch
    {
        MenuValueKind.Text or MenuValueKind.Command => Text ?? Number?.ToString(CultureInfo.InvariantCulture) ?? "",
        MenuValueKind.Image => Fits(kind) && RecordId.TryParse(Text!, out var id) ? id : null,
        MenuValueKind.Flag => Flag ?? false,
        MenuValueKind.Number => Fits(kind) ? (int)Number!.Value : 0,
        _ => Fits(kind) ? (float)Number!.Value : 0f,
    };

    public override string ToString() => Text ?? Number?.ToString(CultureInfo.InvariantCulture) ?? (Flag == true ? "true" : "false");

    private sealed class Converter : JsonConverter<MenuGiven>
    {
        public override MenuGiven Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
        {
            JsonTokenType.String => new(reader.GetString()),
            JsonTokenType.Number when reader.TryGetDouble(out var number) => new(null, number),
            JsonTokenType.True or JsonTokenType.False => new(null, Flag: reader.GetBoolean()),
            _ => throw new JsonException(Shape),
        };

        public override void Write(Utf8JsonWriter writer, MenuGiven value, JsonSerializerOptions options)
        {
            if (value.Number is { } number)
                writer.WriteNumberValue(number);
            else if (value.Flag is { } flag)
                writer.WriteBooleanValue(flag);
            else
                writer.WriteStringValue(value.Text ?? "");
        }
    }
}
