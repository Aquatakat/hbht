using HBHT.Core;
using HBHT.Core.Particles;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws the engine's particles (<see cref="ParticleHead"/>), as <c>ParticleHead.Draw</c> (<c>0x800a92fc</c>) does: each
/// a square facing the camera, its texture once across it, times its vertex colour in RGB and alpha
/// (<c>G_CC_MODULATERGBA</c>), blended normally over what's drawn, depth tested and not written
/// (<c>G_RM_ZB_XLU_SURF</c>, <c>0x504A50</c>), filtered bilinearly and clamped, unlit and unfogged, after everything else in
/// the frame. Each emitter slot is a multimesh drawn in slot order, its particles newest first, as the original draws
/// them, unsorted.
/// </summary>
/// <remarks>
/// Its owner steps <see cref="Head"/> by the tick with <see cref="Step"/>. A frame of particles runs every
/// <see cref="Cadence.FrameTicks"/> ticks, and between frames the view moves each sprite on from where the last frame drew
/// it, so they glide where the original's step. The editor draws with it too.
/// </remarks>
public partial class ParticlesView : Node3D
{
    private readonly PluginSet _plugins;
    private readonly ParticleSlots _slots;

    public ParticlesView(PluginSet plugins, ParticleHead? head = null)
    {
        _plugins = plugins;
        Head = head ?? new ParticleHead();
        Name = "Particles";
        // A slot an emitter the head has room for: more than the original's 16 where it's made to hand out more (ParticleHead.Room).
        _slots = new ParticleSlots(this, plugins, Head.EmitterCapacity);
    }

    public ParticlesView() : this(PluginSet.Load([]))
    {
    }

    public ParticleHead Head { get; }

    /// <summary>
    /// How far into the tick the frame is drawn, from 0 to 1, for interpolating. Null takes Godot's physics
    /// interpolation, as the runtime steps on the physics tick.
    /// </summary>
    public Func<double>? TickFraction { get; set; }

    /// <summary>A tick of the particles.</summary>
    public void Step() => Head.Step();

    public override void _Process(double delta)
    {
        var sprites = Head.Sprites;
        var fraction = (float)((Head.TicksSinceFrame + (TickFraction?.Invoke() ?? Engine.GetPhysicsInterpolationFraction())) / Cadence.FrameTicks);
        fraction = Mathf.Clamp(fraction, 0, 1);
        var start = 0;
        for (var slot = 0; slot < _slots.Count; slot++)
        {
            var end = start;
            while (end < sprites.Count && sprites[end].Emitter == slot)
                end++;
            _slots.Fill(slot, sprites, start, end, fraction);
            start = end;
        }
    }

    /// <summary>
    /// An actor's emitters, if its scene has any, attached to its instance's locators, and to <paramref name="owner"/>'s and
    /// <paramref name="other"/>'s for those that name an attached scene (locator bits 7 and 8: a spell's visual's).
    /// </summary>
    public ActorParticles? For(ActorRecord actor, Node3D instance, IParticleAnchor? owner = null, IParticleAnchor? other = null) =>
        _plugins.TryGet<EmittersRecord>(EmittersRecord.IdOf(actor.Scene)) is { } emitters
            ? new ActorParticles(Head, emitters, new NodeAnchor(instance, owner, other))
            : null;

    /// <summary>An actor instance's locators, which another actor's emitters can be attached to.</summary>
    public static IParticleAnchor Anchor(Node3D instance) => new NodeAnchor(instance);

    /// <summary>
    /// An actor's instance, whose locator nodes (<see cref="SceneNames.Locator"/>, which the importer puts on each locator's transform)
    /// place its emitters as it's drawn; and the scenes attached to it at run time, a spell's visual's owner (1, the scene's
    /// <c>+0x2A4</c>) and the other body of its cast (2, <c>+0x2A8</c>), whose own locators of the same number place it
    /// (<c>Particles.AttachedScene</c>, <c>0x800A9828</c>). A locator a scene doesn't have, or a body that has gone, ends the emitter.
    /// </summary>
    private sealed class NodeAnchor(Node3D root, IParticleAnchor? owner = null, IParticleAnchor? other = null) : IParticleAnchor
    {
        private readonly Node3D?[] _locators = Locators(root);

        public bool Alive => IsInstanceValid(root) && root.IsInsideTree();

        public bool TryLocator(ParticleLocator locator, out System.Numerics.Matrix4x4 world)
        {
            world = default;
            if (locator.Scene is 1 or 2)
            {
                var attached = locator.Scene == 1 ? owner : other;
                return attached is { Alive: true } && attached.TryLocator(locator with { Scene = 0 }, out world);
            }
            if (locator.Scene != 0 || locator.Index is < 0 or > 7 || _locators[locator.Index] is not { } node || !IsInstanceValid(node))
                return false;
            var t = node.GlobalTransform;
            world = new System.Numerics.Matrix4x4(
                t.Basis.Column0.X, t.Basis.Column0.Y, t.Basis.Column0.Z, 0,
                t.Basis.Column1.X, t.Basis.Column1.Y, t.Basis.Column1.Z, 0,
                t.Basis.Column2.X, t.Basis.Column2.Y, t.Basis.Column2.Z, 0,
                t.Origin.X, t.Origin.Y, t.Origin.Z, 1);
            return true;
        }

        private static Node3D?[] Locators(Node3D root)
        {
            var locators = new Node3D?[8];
            foreach (var node in Nodes.FindAll<Node3D>(root))
            {
                if (SceneNames.TryLocator(node.Name.ToString(), out var i) && i is >= 0 and < 8)
                    locators[i] ??= node;
            }
            return locators;
        }
    }
}
