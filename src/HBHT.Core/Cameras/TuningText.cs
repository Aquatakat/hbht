using System.Globalization;

namespace HBHT.Core.Cameras;

/// <summary>The cameras' tunings set by name, as the headless tools give them: <c>Name=value</c> joined by commas.</summary>
internal static class TuningText
{
    /// <summary>
    /// Sets each named member of <paramref name="tuning"/> (a copy, which it changes): any writable property, found by reflection and
    /// its name's case ignored, so a new member needs no change here. An int, a float, a bool, or a list of floats joined with <c>;</c>.
    /// </summary>
    public static T Apply<T>(T tuning, string settings, string camera) where T : class
    {
        foreach (var part in settings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0)
                throw new FormatException($"'{part}' isn't Name=value.");
            var (name, value) = (part[..eq].Trim(), part[(eq + 1)..].Trim());
            var property = typeof(T).GetProperties().FirstOrDefault(p => p.CanWrite && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException($"The {camera} has no setting '{name}'.");
            object parsed = property.PropertyType == typeof(int) ? int.Parse(value, CultureInfo.InvariantCulture)
                : property.PropertyType == typeof(float) ? float.Parse(value, CultureInfo.InvariantCulture)
                : property.PropertyType == typeof(bool) ? bool.Parse(value)
                : property.PropertyType == typeof(float[]) ? value.Split(';').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray()
                : throw new FormatException($"'{name}' can't be set.");
            property.SetValue(tuning, parsed);
        }
        return tuning;
    }
}
