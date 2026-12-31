using HBHT.Plugins;
using HBHT.Plugins.Assets;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A copy of a scene that's no actor's, posed at any time of any of its animations, or at rest, in any order: a thing in a composed shot, or the scene that one is in (docs/systems/cinematics.md#composed-shots).
/// </summary>
public sealed class PosedScene
{
    private readonly AnimationPlayer? _player;
    private readonly DrivenNodes _driven;
    private readonly MirroredMeshes? _mirroring;
    private readonly SkinnedMeshes? _skinned;
    private readonly ScrollingScene? _scrolling;
    private readonly List<(Node3D Node, Transform3D At)> _rest;
    private RecordId? _playing;
    private readonly SceneFace? _face;
    private readonly ShapedMeshes? _shapes;
    private readonly float[] _weights;

    private PosedScene(Node3D node, GlbScene glb, ScrollingScene? scrolling)
    {
        Node = node;
        _driven = glb.Driven;
        _scrolling = scrolling;
        _mirroring = MirroredMeshes.For(node, glb.Extras);
        _skinned = SkinnedMeshes.For(node, glb.Extras);
        _player = Nodes.FindAll<AnimationPlayer>(node).FirstOrDefault();
        _player?.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _rest = [.. Nodes.FindAll<Node3D>(node).Where(n => n != node).Select(n => (n, n.Transform))];
        (_face, _shapes) = (glb.Face, ShapedMeshes.For(node, glb.Face?.Shapes));
        _weights = new float[_face?.Shapes.Count ?? 0];
        Facings = Billboards.Facings(node);
    }

    /// <summary>A copy of a scene, or null if no plugin has it. From any thread.</summary>
    public static PosedScene? Of(Models models, RecordId scene) =>
        models.Glb(scene) is { } glb && models.Instantiate(scene) is { } node ? new PosedScene(node, glb, models.Scrolls.Attach(scene, node)) : null;

    public Node3D Node { get; }

    /// <summary>What of it faces the camera.</summary>
    public List<Node3D> Facings { get; }

    /// <summary>Poses it.</summary>
    /// <param name="animation">The animation, or null for it to be at rest.</param>
    /// <param name="clock">How far into it, from 1.</param>
    public void Pose(RecordId? animation, double clock)
    {
        if (animation is { } its && _player is not null && _player.HasAnimation(SceneNames.Animation(its)))
        {
            if (_playing != animation)
            {
                // What the last drove and this doesn't is at rest again.
                Rest();
                _player.Play(SceneNames.Animation(its));
                _playing = animation;
            }
            _player.Seek((clock - 1) / 60.0, update: true);
            TransformTracks.Apply(_player, _driven);
        }
        else if (_playing is not null)
        {
            _player!.Stop(keepState: true);
            Rest();
            _playing = null;
        }
        _mirroring?.Update();
        _skinned?.Update();
        if (_shapes is null)
            return;
        _face!.At(animation, (int)clock - 1, _weights);
        _shapes.Set(_weights);
    }

    /// <summary>How many ticks one of its animations is, or 0 for one it hasn't got.</summary>
    public int LengthOf(RecordId animation) => _player is not null && _player.HasAnimation(SceneNames.Animation(animation)) ? (int)Math.Round(_player.GetAnimation(SceneNames.Animation(animation)).Length * 60) : 0;

    /// <summary>Has its scrolling textures as they are once it's been drawn so many times.</summary>
    public void Scroll(int draws) => _scrolling?.DrawTo(draws);

    private void Rest()
    {
        // Its own camera and lights may have been let go of.
        foreach (var (node, at) in _rest)
        {
            if (GodotObject.IsInstanceValid(node))
                node.Transform = at;
        }
    }
}
