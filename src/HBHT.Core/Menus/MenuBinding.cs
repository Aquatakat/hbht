using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>What a property that's bound comes to: the model's value as a number, and where that is among the property's stops (docs/systems/menus.md#values).</summary>
/// <remarks>What validation would refuse, which only the editor lets this far, comes to something finite all the same: stops that aren't in order go by the first pair that fits.</remarks>
internal static class MenuBinding
{
    /// <summary>A model's value as a number: a flag is 0 or 1, and what's no number is 0.</summary>
    public static float Number(object? value) => value switch { float f => Finite(f), int n => n, true => 1, _ => 0 };

    /// <summary>Which of its stops a property without anything between two of them is at: a name's, or for a flag, the last that's no further than it is. The first where there's none for it.</summary>
    public static int StopOf<T>(object? value, MenuValue<T> property) where T : struct
    {
        var at = Number(value, property);
        if (value is string)
            return (int)at;
        var there = 0;
        for (var i = 1; i < property.Stops?.Count; i++)
        {
            if (property.Stops[i] is { Name: null, At: var next } && next <= at)
                there = i;
        }
        return there;
    }

    /// <summary>What stands for a value among a property's stops: itself as a number, or for a name, the place of its stop, or 0 for the first where it has none.</summary>
    public static float Number<T>(object? value, MenuValue<T> property) where T : struct
    {
        if (value is not string name || property.Stops is not { } stops)
            return Number(value);
        for (var i = 0; i < stops.Count; i++)
        {
            if (stops[i].Name == name)
                return i;
        }
        return 0;
    }

    public static float Finite(float value) => float.IsFinite(value) ? value : 0;

    public static float At(MenuValue<float> value, float at) => value.Stops is { } stops ? Between(stops, at, out var low, out var high, out var share) ? Mix(low, high, share) : 0 : Counted(value, at);

    public static float At(MenuValue<int> value, float at) => value.Stops is { } stops ? Between(stops, at, out var low, out var high, out var share) ? Mix(low, high, share) : 0 : Counted(value, at);

    /// <summary>So much for each one of a number, or that number itself.</summary>
    private static float Counted<T>(MenuValue<T> value, float at) where T : struct => Finite(value.Each is { } each ? (value.From?.Value ?? 0) + each.Value * at : at);

    /// <summary>A colour's red, green, blue and how solid it is, from 0 to 255.</summary>
    public static Vector4 At(MenuValue<Rgba> value, float at) =>
        value.Stops is { } stops && Between(stops, at, out var low, out var high, out var share) ? Vector4.Lerp(Parts(low), Parts(high), share) : Parts(new Rgba(255, 255, 255, 255));

    public static MenuSize At(MenuValue<MenuSize> value, float at)
    {
        if (value.Stops is not { } stops)
            return new(value.Each is { IsShare: true } ? MenuSizeKind.Share : MenuSizeKind.Pixels, Counted(value, at));
        return !Between(stops, at, out var low, out var high, out var share) ? default : low.Kind != high.Kind ? low : low with { Value = Mix(low.Value, high.Value, share) };
    }

    public static Vector4 Parts(Rgba c) => new(c.R, c.G, c.B, c.A);

    public static Rgba Colour(Vector4 parts)
    {
        return new(Of(parts.X), Of(parts.Y), Of(parts.Z), Of(parts.W));

        static byte Of(float part) => (byte)Math.Clamp(MathF.Round(part), 0, 255);
    }

    private static float Mix(float low, float high, float share) => Finite(low + (high - low) * share);

    /// <summary>The two stops that a number is between, and how far it is from the one to the other. False where there are none.</summary>
    private static bool Between<T>(IReadOnlyList<MenuStop<T>> stops, float at, out T low, out T high, out float share) where T : struct
    {
        (low, high, share) = (default, default, 0);
        if (stops.Count == 0)
            return false;
        // Those for names are by their places, and there's nothing between two.
        if (stops[0].Name is not null)
        {
            low = high = stops[at > 0 && at < stops.Count ? (int)at : 0].Value;
            return true;
        }
        at = Finite(at);
        low = high = stops[0].Value;
        for (var i = 0; i < stops.Count; i++)
        {
            var next = stops[i];
            if (at < next.At && i > 0)
            {
                var before = stops[i - 1];
                high = next.Value;
                share = next.At > before.At ? Math.Clamp(Finite((at - before.At) / (next.At - before.At)), 0, 1) : 1;
                return true;
            }
            if (at < next.At)
                return true;
            low = high = next.Value;
        }
        return true;
    }
}
