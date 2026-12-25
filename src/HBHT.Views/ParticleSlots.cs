using HBHT.Core.Particles;
using HBHT.Plugins;
using Godot;

namespace HBHT.Views;

/// <summary>
/// What particles are drawn with (<see cref="ParticlesView"/>): a multimesh for each emitter's, drawn one after another in the order of their slots, each particle a square with its texture and its colour.
/// </summary>
internal sealed class ParticleSlots
{
    /// <summary>The render priority of slot 0's particles, which puts them after every other translucent draw.</summary>
    private const int Priority = 100;

    private static readonly Shader Shader = new()
    {
        Code = $$"""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, blend_mix, skip_vertex_transform;

            // Raw texels, which are on-screen values: no source_color.
            uniform sampler2D particle_texture : filter_linear, repeat_disable;
            uniform bool on_screen = false;

            varying vec4 shade;

            {{ShaderGlsl.ToLinear}}

            void vertex() {
            	// Turned to face along the camera's look, upright (guAlign with the look), and sized by the instance's
            	// scale; or, flagged by the instance's red, turned by the instance's own transform, as a particle with its
            	// own matrix is.
            	vec3 world;
            	if (COLOR.r > 0.5) {
            		world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            	} else {
            		vec3 centre = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
            		vec2 size = vec2(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz));
            		world = centre + INV_VIEW_MATRIX[0].xyz * VERTEX.x * size.x + INV_VIEW_MATRIX[1].xyz * VERTEX.y * size.y;
            	}
            	VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
            	shade = INSTANCE_CUSTOM;
            }

            void fragment() {
            	// The quad's top takes the texture's last row (t = H there), so the image shows upside down.
            	vec4 texel = texture(particle_texture, vec2(UV.x, 1.0 - UV.y));
            	vec3 color = texel.rgb * shade.rgb;
            	ALBEDO = on_screen ? color : to_linear(color);
            	ALPHA = texel.a * shade.a;
            }
            """,
    };

    private readonly Node3D _owner;
    private readonly PluginSet _plugins;
    private readonly Dictionary<RecordId, Texture2D?> _textures = [];
    private readonly List<(MultiMeshInstance3D Node, RecordId? Texture)> _slots = [];
    private readonly QuadMesh _quad = new() { Size = Vector2.One };

    /// <param name="owner">The node they're put under.</param>
    /// <param name="count">How many there are to begin with. More are made as they're asked for.</param>
    public ParticleSlots(Node3D owner, PluginSet plugins, int count)
    {
        (_owner, _plugins) = (owner, plugins);
        while (_slots.Count < count)
            Add();
    }

    public int Count => _slots.Count;

    private void Add()
    {
        // In the emitters' order, as far as Godot's priorities go (127): past that, slots only a crowded head uses, by depth.
        var material = new ShaderMaterial { Shader = Shader, RenderPriority = Math.Min(Priority + _slots.Count, (int)Material.RenderPriorityMax) };
        material.SetShaderParameter("on_screen", N64Material.OnScreenFramebuffer);
        var node = new MultiMeshInstance3D
        {
            Name = $"Emitter {_slots.Count}",
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = _quad },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Bodies' layer, which the shadow's decal leaves out.
            Layers = RenderLayers.BodyMask,
            CustomAabb = new Aabb(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f)),
            // The view moves the sprites on itself, every frame drawn. With Godot's physics interpolation, a
            // multimesh blends each instance from where the last physics tick left that index, and an index is a
            // different particle as soon as one is born or dies, so between ticks splashes showed for a frame
            // where others had been and vanished where they were.
            PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off,
        };
        _owner.AddChild(node);
        _slots.Add((node, null));
    }

    /// <summary>Has a slot draw those of some sprites from one up to another, which are one emitter's, a share of the way from where each was the frame before.</summary>
    /// <param name="moved">How far from there they all are.</param>
    public void Fill(int slot, IReadOnlyList<ParticleSprite> sprites, int start, int end, float fraction, Vector3 moved = default)
    {
        while (_slots.Count <= slot)
            Add();
        var (node, has) = _slots[slot];
        var multimesh = node.Multimesh;
        if (end <= start || sprites[start].Texture is not { } texture || Texture(texture) is not { } image)
        {
            multimesh.VisibleInstanceCount = 0;
            return;
        }
        if (has != texture)
        {
            _slots[slot] = (node, texture);
            ((ShaderMaterial)node.MaterialOverride).SetShaderParameter("particle_texture", image);
        }
        if (multimesh.InstanceCount < end - start)
            multimesh.InstanceCount = Math.Max(end - start, multimesh.InstanceCount * 2);
        multimesh.VisibleInstanceCount = end - start;
        for (var i = start; i < end; i++)
        {
            var s = sprites[i];
            var at = s.Previous.ToGodot().Lerp(s.Position.ToGodot(), fraction) + moved;
            var scale = Basis.FromScale(new Vector3(s.Size.X, s.Size.Y, 1));
            var turned = s.Orientation.HasValue;
            var q = s.Orientation.GetValueOrDefault();
            var basis = turned ? new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)) * scale : scale;
            multimesh.SetInstanceTransform(i - start, new Transform3D(basis, at));
            multimesh.SetInstanceColor(i - start, turned ? Colors.White : Colors.Black);
            multimesh.SetInstanceCustomData(i - start, new Color(s.Color.R / 255f, s.Color.G / 255f, s.Color.B / 255f, s.Color.A / 255f));
        }
    }

    /// <summary>Has nothing drawn in the slots from one on.</summary>
    public void ClearFrom(int slot)
    {
        for (; slot < _slots.Count; slot++)
            _slots[slot].Node.Multimesh.VisibleInstanceCount = 0;
    }

    private Texture2D? Texture(RecordId id)
    {
        if (_textures.TryGetValue(id, out var texture))
            return texture;
        if (_plugins.FindAsset(id, "png") is { } png)
            texture = Png.Texture(png);
        else
        {
            GD.PushWarning($"No texture {id} for particles.");
        }
        return _textures[id] = texture;
    }
}
