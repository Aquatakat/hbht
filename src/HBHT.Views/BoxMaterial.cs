using HBHT.Core.Ui;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A box's material, or a picture's: the one box shader with a <see cref="BoxStyle"/>'s or a <see cref="PictureStyle"/>'s numbers and where it is. What's in a style is all that can be
/// asked of it, so a mod's data never brings shader code. It works in the menus' pixels and is told how large one of the screen's is, so it's sharp at any size.
/// </summary>
internal sealed class BoxMaterial
{
    // Beside a side that isn't feathered the edge is half in and half out of the pixel it falls in, as is a rounded corner.
    private const string Code = """
        shader_type canvas_item;

        uniform vec4 box;      // Left, top, right and bottom.
        uniform vec4 feather;  // By side: left, top, right and bottom.
        uniform vec4 across;   // The corners' radii across: top left, top right, bottom right and bottom left.
        uniform vec4 down;     // And down.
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

        // How far an ellipse of these radii goes one way from its centre.
        float radius_at(vec2 way, vec2 radii) {
            return max(radii.x, radii.y) > 0.0 ? 1.0 / length(way / max(radii, 0.0001)) : 0.0;
        }

        void fragment() {
            // Between the corners, so that each has a quarter to itself.
            vec2 middle = (box.xy + vec2(max(across.x, across.w), max(down.x, down.y)) + box.zw - vec2(max(across.y, across.z), max(down.z, down.w))) * 0.5;
            bvec2 far_half = greaterThan(at, middle);
            vec2 radii = far_half.y ? (far_half.x ? vec2(across.z, down.z) : vec2(across.w, down.w)) : (far_half.x ? vec2(across.y, down.y) : vec2(across.x, down.x));
            // How wide the feather is each way.
            vec2 wide = vec2(far_half.x ? feather.z : feather.x, far_half.y ? feather.w : feather.y);
            // How far past the box, inset by the corner's radii, this is each way; below 0 inside it.
            vec2 past = max(box.xy + radii - at, at - box.zw + radii);
            vec2 out_by = max(past, 0.0);
            float beyond = length(out_by);
            // From the box's edge, below 0 inside, and how wide the feather is there: from the corner's ellipse to one that's larger by the feather each way.
            float from_edge;
            float reach;
            if (beyond > 0.0) {
                float edge_at = radius_at(out_by / beyond, radii);
                from_edge = beyond - edge_at;
                reach = radius_at(out_by / beyond, radii + wide) - edge_at;
            } else {
                // Inside the box it's the nearest side's, which has no edge to smooth if it's feathered.
                past -= radii;
                from_edge = max(past.x, past.y);
                reach = past.x > past.y ? wide.x : wide.y;
            }
            float shown;
            if (reach < 0.5 * pixel) {
                shown = clamp(0.5 - from_edge / pixel, 0.0, 1.0);
            } else if (from_edge <= 0.0) {
                shown = 1.0;
            } else {
                shown = from_edge < reach ? eased(1.0 - from_edge / reach) : 0.0;
            }
            vec4 color = mix(fill, edge, border > 0.0 ? clamp((border + from_edge) / pixel + 0.5, 0.0, 1.0) : 0.0);
            // What it's on is a plain rectangle, or a picture's.
            COLOR *= vec4(color.rgb, color.a * shown);
        }
        """;

    private static readonly Shader Shader = new() { Code = Code };

    private static readonly StringName Box = "box", Feather = "feather", Across = "across", Down = "down", Fill = "fill", Edge = "edge", Border = "border", Ramp = "ramp", Steps = "steps", Pixel = "pixel";

    private readonly ShaderMaterial _material = new() { Shader = Shader };
    private BoxLook? _look;
    private BoxShape _shape;
    private float _pixel = 1;

    public BoxMaterial() => Rid = _material.GetRid();

    public Rid Rid { get; }

    /// <summary>All that a box with a feather draws in, with a pixel more for an edge that ends inside one.</summary>
    public static Rect2 Reach(Rect2 rect, BoxSides feather) => rect.GrowIndividual(feather.Left + 1, feather.Top + 1, feather.Right + 1, feather.Bottom + 1);

    /// <summary>Sets what's changed since the last drawing, which is mostly nothing.</summary>
    /// <param name="pixel">How large a pixel of the screen is, in the menus'.</param>
    public void Set(in BoxLook look, in BoxShape shape, float pixel)
    {
        if (pixel != _pixel)
            _material.SetShaderParameter(Pixel, _pixel = pixel);
        if (_look is null || shape != _shape)
        {
            _material.SetShaderParameter(Box, new Vector4(shape.Left, shape.Top, shape.Right, shape.Bottom));
            _material.SetShaderParameter(Feather, new Vector4(shape.Feather.Left, shape.Feather.Top, shape.Feather.Right, shape.Feather.Bottom));
            _material.SetShaderParameter(Across, new Vector4(shape.Across.TopLeft, shape.Across.TopRight, shape.Across.BottomRight, shape.Across.BottomLeft));
            _material.SetShaderParameter(Down, new Vector4(shape.Down.TopLeft, shape.Down.TopRight, shape.Down.BottomRight, shape.Down.BottomLeft));
            _shape = shape;
        }
        if (look == _look)
            return;
        _look = look;
        _material.SetShaderParameter(Fill, UiPainter.Color8(look.Fill));
        _material.SetShaderParameter(Edge, UiPainter.Color8(look.BorderColor));
        _material.SetShaderParameter(Border, look.Border);
        var ramp = new float[BoxStyle.MostSteps];
        var steps = Math.Min(look.Ramp?.Count ?? 0, ramp.Length);
        for (var i = 0; i < steps; i++)
            ramp[i] = look.Ramp![i];
        _material.SetShaderParameter(Ramp, ramp);
        _material.SetShaderParameter(Steps, steps);
    }
}

/// <summary>What fills a <see cref="BoxShape"/>. A picture is times white, with no border.</summary>
internal readonly record struct BoxLook(Rgba Fill, IReadOnlyList<float>? Ramp, float Border = 0, Rgba BorderColor = default)
{
    public static BoxLook Of(BoxStyle style) => new(style.Fill, style.Ramp, style.Border, style.BorderColor ?? default);

    public static BoxLook Of(PictureStyle style) => new(new Rgba(255, 255, 255, 255), style.Ramp);
}
