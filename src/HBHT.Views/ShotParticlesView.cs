using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws what burns, bursts and falls in a composed shot (docs/systems/cinematics.md#particles-by-the-tick): its particles, as the game's are drawn (<see cref="ParticleSlots"/>), what's further off first and what falls last, and the
/// models that a spell's effect has beside them, as a battle draws those.
/// </summary>
internal sealed partial class ShotParticlesView : Node3D
{
    private readonly PluginSet _plugins;
    private readonly Models _models;
    private readonly ParticleSlots _slots;
    private readonly bool _isSmoothed;
    private readonly List<Shown> _shown = [];
    private ShotPlay? _play;
    private Vector3 _eye;

    public ShotParticlesView(PluginSet plugins, Models models, bool isSmoothed)
    {
        (_plugins, _models, _isSmoothed) = (plugins, models, isSmoothed);
        Name = "Shot's particles";
        _slots = new ParticleSlots(this, plugins, 0);
    }

    public ShotParticlesView() : this(PluginSet.Load([]), null!, false)
    {
    }

    private sealed class Shown(ShotBurst effect, Node3D node, ActorAnimator? animator, OwnLights lights, ScrollingScene? scrolling)
    {
        public ShotBurst Effect { get; set; } = effect;
        public Node3D Node { get; } = node;
        public ActorAnimator? Animator { get; } = animator;
        public OwnLights Lights { get; } = lights;
        public ScrollingScene? Scrolling { get; } = scrolling;
        public List<Node3D> Facings { get; } = Billboards.Facings(node);
    }

    /// <summary>Has the models of a shot's effects. Those that were there already stay, though the effect be otherwise.</summary>
    public void Set(ShotPlay play)
    {
        _play = play;
        var (was, wanted) = (_shown.ToList(), play.Particles.Effects.Where(e => e is { Actor: not null, IsThere: true }).ToList());
        _shown.Clear();
        foreach (var effect in wanted)
        {
            if (was.Find(s => s.Effect == effect) is not { } same)
                same = was.Find(s => s.Effect.Actor!.Id == effect.Actor!.Id && !wanted.Contains(s.Effect));
            if (same is not null)
            {
                was.Remove(same);
                same.Effect = effect;
                _shown.Add(same);
            }
            else if (_models.InstantiateActor(effect.Actor!, motion: effect.Motion, recorded: true) is var (node, animator))
            {
                animator?.Driven = true;
                node.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
                node.Visible = false;
                N64Material.SetSceneTint(node, Colors.White);
                _shown.Add(new Shown(effect, node, animator, new OwnLights(node, _models.Glb(effect.Actor!.Scene)!.Extras), _models.Scrolls.Attach(effect.Actor.Scene, node)));
                AddChild(node);
            }
        }
        foreach (var gone in was)
            gone.Node.QueueFree();
    }

    /// <summary>What of the effects' models faces whoever looks.</summary>
    public IEnumerable<Node3D> Facings => _shown.Where(s => s.Node.Visible).SelectMany(s => s.Facings);

    /// <summary>Has it as the shot was last shown, on a tick, seen from somewhere.</summary>
    public void Show(int tick, int draws, Vector3 eye)
    {
        _eye = eye;
        foreach (var shown in _shown)
        {
            var pose = shown.Effect.PoseAt(tick);
            shown.Node.Visible = pose is not null;
            if (pose is not { } at)
                continue;
            shown.Node.Transform = new Transform3D(new Basis(Vector3.Up, at.Turn).Scaled(Vector3.One * at.Scale), at.Position.ToGodot());
            if (at.State >= 0)
                shown.Animator?.Follow(at.State, at.Clock);
            shown.Scrolling?.DrawTo(draws);
            if (IsInsideTree())
                shown.Lights.Apply();
        }
        Draw();
    }

    public override void _Process(double delta)
    {
        // Between two ticks they glide on, as the game's do.
        if (_isSmoothed)
            Draw();
    }

    private void Draw()
    {
        if (_play is not { } play)
            return;
        var slot = 0;
        var between = _isSmoothed ? Engine.GetPhysicsInterpolationFraction() : 0;
        foreach (var run in Ordered(play))
        {
            var sprites = run.Sprites;
            var fraction = Mathf.Clamp((float)((run.TicksSinceFrame + between) / Cadence.FrameTicks), 0, 1);
            for (int start = 0, end; start < sprites.Count; start = end)
            {
                end = start;
                while (end < sprites.Count && sprites[end].Emitter == sprites[start].Emitter)
                    end++;
                _slots.Fill(slot++, sprites, start, end, fraction, run.Moved.ToGodot());
            }
        }
        _slots.ClearFrom(slot);
    }

    // They cover one another in the order they're drawn in, as they don't write how far off they are: the game's, by which began first. What falls is all about, and the last.
    private IEnumerable<ShotRun> Ordered(ShotPlay play) =>
        play.Particles.Runs.OrderByDescending(r => r.IsAllAbout ? -1 : r.Sprites.Count == 0 ? 0 : r.Sprites[0].Position.ToGodot().DistanceTo(_eye));
}
