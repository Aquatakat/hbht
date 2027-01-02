using HBHT.Core.Physics;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The F3 overlay, a debug build's: where the view is, what the player stands on, and what's playing and drawn, with what Camera:
/// Enhanced is trying to do in a battle.
/// </summary>
public partial class Game
{
    /// <summary>
    /// Whether the debug keys, the overlay, fast-forward and holding B to win a battle are there: in a debug build (a run under
    /// the Godot editor's binary, or a debug export), not in the release packages.
    /// </summary>
    private static readonly bool Debugging = OS.IsDebugBuild();

    private readonly Label _overlay = new() { Position = new Vector2(8, 8), Visible = Debugging };

    /// <summary>Where the player is, once <c>!version</c> has asked for it (<see cref="Core.GameSession.PlaceShown"/>), in any build: near the bottom left, as 1.0 has it.</summary>
    private readonly Label _place = Place();

    private static Label Place()
    {
        var label = new Label { GrowVertical = Control.GrowDirection.Begin };
        label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, 24);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 4);
        return label;
    }

    /// <summary>The overlay's drawing of what Camera: Enhanced is trying to do in a battle.</summary>
    private readonly CameraIntentView _cameraIntent = new() { Visible = Debugging };

    /// <summary>The player's last second of positions, for the overlay's speed.</summary>
    private readonly Queue<System.Numerics.Vector3> _track = new();

    /// <summary>Gives the overlay its outline, so it reads over any scene.</summary>
    private void StyleOverlay()
    {
        _overlay.AddThemeColorOverride("font_outline_color", Colors.Black);
        _overlay.AddThemeConstantOverride("outline_size", 4);
    }


    /// <summary>
    /// How far the stick was tilted as it was last read, for the overlay: a body walks under <see cref="HBHT.Core.Movement.Body.RunTilt"/>
    /// and runs from it, so a stick held about there goes between the two.
    /// </summary>
    private float _stickTilt;

    /// <summary>Notes where the player is this tick, for the overlay's speed.</summary>
    private void TrackPlayer(System.Numerics.Vector3 position)
    {
        _track.Enqueue(position);
        if (_track.Count > HBHT.Core.Calendar.GameClock.TicksPerSecond)
            _track.Dequeue();
    }

    /// <summary>The overlay's text for the frame: where the view is, what the player stands on, and what's playing and drawn.</summary>
    private void UpdateOverlay(ChunkStreamerView chunks, Vector3 focus)
    {
        _cameraIntent.Update(_camera!.Flying ? null : Drawing, _camera.Current.GetGlobalTransformInterpolated(), _camera.Current.Fov);
        var chunk = chunks.Chunks.ChunkAt(focus.ToNumerics());
        var local = chunk is null ? focus : focus - chunks.Origin(chunk);
        var motion = _player!.Motion;
        var sphere = motion.Sphere;
        _overlay.Text = (Battle is { } battle ? $"battle in arena {battle.Arena.Chunk.Name}, {battle.State}, {battle.Current?.Sheet.Name ?? "no one"}'s turn {battle.Order.Now + 1} of {battle.Order.Turns.Count}" +
                $"{(battle.Current is { } now ? $", field {now.Radius} (ring {battle.Ring.RingRadius:F2}, {battle.Ring.Count} teardrops), moves {now.Moves}, {System.Numerics.Vector2.Distance(now.Cell, now.TurnStart):F2} from its start, request {now.Body.Request}, stick {_stickTilt:F2}" : "")}\n" +
                $"{string.Join(", ", battle.Combatants.Select(c => $"{c.Slot} {c.Sheet.Name} ({c.Cell.X:F2}, {c.Cell.Y:F2}) r {c.Radius}{(c.Engaged ? " engaged" : "")}"))}, eye {Local(battle.Camera.Position)} aim {Local(battle.Camera.Aim)}{(battle.CanFlee ? "; can flee" : "")}\n" +
                (Drawing is { FromRecording: true } drawing ? drawing.Director.Status + "\n" : "") : "") +
            (Scene is { } scene ?$"cut-scene {scene.Runner.Script.Id}, waiting for {scene.Runner.Wait?.ToString() ?? "nothing"}, {scene.Actors.Count} actors, {scene.Cameras.Count} camera moves\n" : "") +
            $"{chunks.Chunks.MapSet.Label} {chunk?.Name ?? "(no chunk)"}  " +
            $"({local.X:F1}, {local.Y:F1}, {local.Z:F1})  {Engine.GetFramesPerSecond()} fps" +
            (_camera!.Flying ? "  [free camera]" : "") + (_fast ? "  [fast-forward]" : "") + "\n" +
            (sphere.Touching ? $"on {SurfaceNames.Of(sphere.Surface)}" : "in the air") +
            $"  speed {Speed():F2}/s  request {motion.Request}  pace {motion.Pace:0.##} (F5)  {(motion.Movement == Core.Movement.MovementMode.Modern ? "smoother" : "original")} movement" +
            $"  camera {(Trek!.CameraStyle == Core.Cameras.CameraStyle.Enhanced ? $"enhanced arm {Trek.EnhancedCamera.Arm:F1} room {Trek.EnhancedCamera.Room:F2} off {Trek.EnhancedCamera.YawOff:F0} turn {Trek.EnhancedCamera.TurnCap:F0} pan {Trek.EnhancedCamera.Pan:F0} reach {Trek.EnhancedCamera.Reach:F1}{(Trek.EnhancedCamera.ReachHidden ? " hidden" : "")} sight {Trek.EnhancedCamera.SightLean:F0} tilt {Trek.EnhancedCamera.Tilt:F0} slope {Trek.EnhancedCamera.SlopePitch:F0} going {Trek.EnhancedCamera.Conviction:F1}{(Trek.EnhancedCamera.Waiting ? " waiting" : "")}" : Trek.Camera.Mode.ToString().ToLowerInvariant())}{(Trek.Use.CurrentCamera is { } held ? $" (object {held.Index})" : "")}" +
            $"  {Clock(_sky!.Sky.Clock.TimeOfDay)}  sky {_sky.Sky.Placement.ToString().ToLowerInvariant()} (F6)" +
            $"  menus {_styles.Of((_launch?.Over(_settings) ?? _settings).MenuStyle).Name}, {_menu!.Screen.Lines} lines (F7)  wanderers {Trek.Wanderers.All.Count}\n" +
            $"music {_audio!.MusicPlaying?.Key ?? "none"}  sounds {Trek.Zone.Sounds.Playing} of the map's, {_audio.SoundsPlaying} one-shots" +
            $"  particles {_particles!.Head.ParticlesInUse} of {_particles.Head.ParticleLimit}, emitters {_particles.Head.EmittersInUse} of {_particles.Head.EmitterLimit}{Precipitation()}";
    }

    /// <summary>For the overlay: a point in the battle's arena chunk's coordinates.</summary>
    private string Local(System.Numerics.Vector3 at)
    {
        var local = at - Battle!.Arena.Origin;
        return $"({local.X:F1}, {local.Y:F1}, {local.Z:F1})";
    }

    /// <summary>For the overlay: how many raindrops or snowflakes and splashes the last frame drew, and how many of them are on screen.</summary>
    private string Precipitation()
    {
        if ((Scene is not null ? Stage?.Precipitation : Battle is not null ? _session?.Arena?.Precipitation : Trek?.Zone.Precipitation) is not { Drops: { } drops, Splashes: { } splashes } ||
            GetViewport().GetCamera3D() is not { } camera)
            return "";
        int fall = 0, fallSeen = 0, splash = 0, splashSeen = 0;
        foreach (var s in _particles!.Head.Sprites)
        {
            var seen = camera.IsPositionInFrustum(s.Position.ToGodot()) ? 1 : 0;
            if (s.Emitter == drops.Slot)
                (fall, fallSeen) = (fall + 1, fallSeen + seen);
            else if (s.Emitter == splashes.Slot)
                (splash, splashSeen) = (splash + 1, splashSeen + seen);
        }
        return $"  drops {fall} ({fallSeen} on screen), splashes {splash} ({splashSeen})";
    }

    private static string Clock(float timeOfDay)
    {
        var minutes = (int)(timeOfDay * 24 * 60);
        return $"{minutes / 60:D2}:{minutes % 60:D2}";
    }

    /// <summary>How far the player went in X and Z over the last second, per second.</summary>
    private float Speed()
    {
        if (_track.Count < 2)
            return 0;
        var span = _track.Last() - _track.Peek();
        return new System.Numerics.Vector2(span.X, span.Z).Length() * HBHT.Core.Calendar.GameClock.TicksPerSecond / (_track.Count - 1);
    }
}
