using System.Globalization;
using HBHT.Core.Sky;

namespace HBHT.Views;

/// <summary>GLSL functions more than one of the port's inline shaders declare, written once.</summary>
public static class ShaderGlsl
{
    /// <summary><c>vec3 to_screen(vec3 c)</c>: linear light to on-screen values, sRGB's encoding.</summary>
    public const string ToScreen = """
        vec3 to_screen(vec3 c) {
        	return mix(1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, c * 12.92, lessThan(c, vec3(0.0031308)));
        }
        """;

    /// <summary><c>vec3 to_linear(vec3 c)</c>: on-screen values to linear light, sRGB's decoding.</summary>
    public const string ToLinear = """
        vec3 to_linear(vec3 c) {
        	return mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045)));
        }
        """;

    /// <summary>
    /// <c>float dome_v(vec3 way)</c>: where down the projected sky's gradient, a texture of <see cref="SkyBackdrop.DomeLines"/>
    /// lines, a way in world space looks, as <see cref="SkyBackdrop.DomeFraction"/> places it, with the core's constants.
    /// </summary>
    public static readonly string DomeV = $$"""
        float dome_v(vec3 way) {
        	float angle = asin(clamp(way.y, -1.0, 1.0)) + {{Float(SkyBackdrop.DomePitch)}};
        	float line = angle >= 1.5698 ? -1.0e9 : {{Float(SkyScreen.Middle.Y)}} - {{Float(SkyScreen.Focal)}} * tan(angle) + {{Float(SkyBackdrop.DomeDown)}};
        	float f = clamp(line, 1.0, {{Float(SkyBackdrop.DomeLines)}});
        	return (f - 0.5) / {{Float(SkyBackdrop.DomeLines)}};
        }
        """;

    /// <summary>A float as a GLSL literal that reads back as the same float.</summary>
    public static string Float(float x) => x.ToString("R", CultureInfo.InvariantCulture) + (x == MathF.Floor(x) ? ".0" : "");
}
