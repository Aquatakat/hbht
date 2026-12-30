using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A box's material: the one box shader with a <see cref="BoxStyle"/>'s numbers and where the box is. What's in a style is all that can be
/// asked of it, so a mod's data never brings shader code. It works in the menus' pixels and is told how large one of the screen's is, so it's sharp at any size.
/// </summary>
internal sealed class BoxMaterial
{
    // Beside a side that isn't feathered the edge is half in and half out of the pixel it falls in, as is a rounded corner.
    private const string Code = """
        shader_type canvas_item;

        uniform vec4 box;      // Left, top, right and bottom.
        uniform vec4 feather;  // By side: left, top, right and bottom.
        uniform vec4 corners;  // Radii: top left, top right, bottom right and bottom left.
        uniform vec4 fill : source_color;
        uniform vec4 edge : source_color;
        uniform float border = 0.0;
        uniform float ramp[16];
        uniform int steps = 0;
        uniform float pixel = 1.0;  // How large a pixel of the screen is, in the menus'.

        varying vec2 at;

        void vertex() {
            at = VERTEX;
        }

        // The feather's share of the fill, from 0 at its outside to 1 at the box: smooth, or by the ramp's steps as a texture that wide is filtered.
        float eased(float t) {
            if (steps == 0) {
                return smoothstep(0.0, 1.0, t);
            }
            float i = clamp(t * float(steps) - 0.5, 0.0, float(steps - 1));
            int below = int(i);
            return mix(ramp[below], ramp[min(below + 1, steps - 1)], i - float(below));
        }

        void fragment() {
            bvec2 far_half = greaterThan(at, (box.xy + box.zw) * 0.5);
            float radius = far_half.y ? (far_half.x ? corners.z : corners.w) : (far_half.x ? corners.y : corners.x);
            // How far past the box, inset by the corner's radius, this is each way; below 0 inside it.
            vec2 past = max(box.xy + radius - at, at - box.zw + radius);
            vec2 out_by = max(past, 0.0);
            float beyond = length(out_by);
            // From the box's edge: below 0 inside.
            float from_edge = (beyond > 0.0 ? beyond : max(past.x, past.y)) - radius;

            // How wide the feather is this way, an ellipse's radius where the two sides' differ.
            vec2 wide = vec2(far_half.x ? feather.z : feather.x, far_half.y ? feather.w : feather.y);
            // Inside the box it's the nearest side's, which has no edge to smooth if it's feathered.
            float reach = beyond > 0.0 ? 1.0 / length(out_by / beyond / max(wide, 0.0001)) : past.x > past.y ? wide.x : wide.y;
            float shown;
            if (reach < 0.5 * pixel) {
                shown = clamp(0.5 - from_edge / pixel, 0.0, 1.0);
            } else if (from_edge <= 0.0) {
                shown = 1.0;
            } else {
                shown = from_edge < reach ? eased(1.0 - from_edge / reach) : 0.0;
            }
            vec4 color = mix(fill, edge, border > 0.0 ? clamp((border + from_edge) / pixel + 0.5, 0.0, 1.0) : 0.0);
            COLOR *= vec4(color.rgb, color.a * shown);
        }
        """;

    private static readonly Shader Shader = new() { Code = Code };

    private static readonly StringName Box = "box", Feather = "feather", Corners = "corners", Fill = "fill", Edge = "edge", Border = "border", Ramp = "ramp", Steps = "steps", Pixel = "pixel";

    private readonly ShaderMaterial _material = new() { Shader = Shader };
    private BoxStyle? _style;
    private Rect2 _rect;
    private BoxSides _feather;
    private float _pixel = 1;

    public BoxMaterial() => Rid = _material.GetRid();

    public Rid Rid { get; }

    /// <summary>All that a box with a feather draws in, with a pixel more for an edge that ends inside one.</summary>
    public static Rect2 Reach(Rect2 rect, BoxSides feather) => rect.GrowIndividual(feather.Left + 1, feather.Top + 1, feather.Right + 1, feather.Bottom + 1);

    /// <summary>Sets what's changed since the last drawing, which is mostly nothing.</summary>
    /// <param name="pixel">How large a pixel of the screen is, in the menus'.</param>
    public void Set(BoxStyle style, Rect2 rect, BoxSides feather, float pixel)
    {
        if (pixel != _pixel)
            _material.SetShaderParameter(Pixel, _pixel = pixel);
        if (_style is null || rect != _rect)
            _material.SetShaderParameter(Box, new Vector4(rect.Position.X, rect.Position.Y, rect.End.X, rect.End.Y));
        if (_style is null || feather != _feather)
            _material.SetShaderParameter(Feather, new Vector4(feather.Left, feather.Top, feather.Right, feather.Bottom));
        (_rect, _feather) = (rect, feather);
        if (ReferenceEquals(style, _style))
            return;
        _style = style;
        var corners = style.Corners ?? default;
        _material.SetShaderParameter(Corners, new Vector4(corners.TopLeft, corners.TopRight, corners.BottomRight, corners.BottomLeft));
        _material.SetShaderParameter(Fill, UiPainter.Color8(style.Fill));
        _material.SetShaderParameter(Edge, UiPainter.Color8(style.BorderColor ?? default));
        _material.SetShaderParameter(Border, style.Border);
        var ramp = new float[BoxStyle.MostSteps];
        var steps = Math.Min(style.Ramp?.Count ?? 0, ramp.Length);
        for (var i = 0; i < steps; i++)
            ramp[i] = style.Ramp![i];
        _material.SetShaderParameter(Ramp, ramp);
        _material.SetShaderParameter(Steps, steps);
    }
}
