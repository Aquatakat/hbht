using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>What a property that's bound comes to: the model's value as a number, and where that is among the property's stops (docs/systems/menus.md#values).</summary>
/// <remarks>What validation would refuse, which only the editor lets this far, comes to something finite all the same: stops that aren't in order go by the first pair that fits.</remarks>
internal static class MenuBinding
{
    /// <summary>A model's value as a number: a flag is 0 or 1, and what's no number is 0.</summary>
    public static float Number(object? value) => value switch { float f => Finite(f), int n => n, true => 1, _ => 0 };

    public static float Finite(float value) => float.IsFinite(value) ? value : 0;

    public static float At(MenuValue<float> value, float at) => value.Stops is { } stops ? Between(stops, at, out var low, out var high, out var share) ? Mix(low, high, share) : 0 : Finite(at);

    public static float At(MenuValue<int> value, float at) => value.Stops is { } stops ? Between(stops, at, out var low, out var high, out var share) ? Mix(low, high, share) : 0 : Finite(at);

    /// <summary>A colour's red, green, blue and how solid it is, from 0 to 255.</summary>
    public static Vector4 At(MenuValue<Rgba> value, float at) =>
        value.Stops is { } stops && Between(stops, at, out var low, out var high, out var share) ? Vector4.Lerp(Parts(low), Parts(high), share) : Parts(new Rgba(255, 255, 255, 255));

    /// <summary>A colour as it's laid out with, by a value that may be one itself, or null for a value that's none.</summary>
    public static Rgba? Color(MenuValue<Rgba> value, object? at) => at switch
    {
        Rgba its => its,
        null => null,
        _ => At(value, Number(at)) is var c ? new Rgba((byte)MathF.Round(c.X), (byte)MathF.Round(c.Y), (byte)MathF.Round(c.Z), (byte)MathF.Round(c.W)) : null,
    };

    public static MenuSize At(MenuValue<MenuSize> value, float at)
    {
        if (value.Stops is not { } stops)
            return new(MenuSizeKind.Pixels, Finite(at));
        return !Between(stops, at, out var low, out var high, out var share) ? default : low.Kind != high.Kind ? low : low with { Value = Mix(low.Value, high.Value, share) };
    }

    public static Vector4 Parts(Rgba c) => new(c.R, c.G, c.B, c.A);

    private static float Mix(float low, float high, float share) => Finite(low + (high - low) * share);

    /// <summary>The two stops that a number is between, and how far it is from the one to the other. False where there are none.</summary>
    private static bool Between<T>(IReadOnlyList<MenuStop<T>> stops, float at, out T low, out T high, out float share) where T : struct
    {
        (low, high, share) = (default, default, 0);
        if (stops.Count == 0)
            return false;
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
