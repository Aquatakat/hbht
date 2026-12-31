using HBHT.Views;
using HBHT.Core.Menus;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Ui;
using Godot;

namespace HBHT.Game;

/// <summary>
/// Battles in the runtime: trek fades out, the session frees its world, loads the battle's arena and sets the battle up on
/// it (<see cref="Core.GameSession.BeginBattle"/>), and this draws it: the arena's chunks and sky, every combatant's body
/// with its actor, the combat camera and the fade. Start asks for combat's pause menu; when the battle is over, the session
/// brings trek back. The battle's one-offs come as its cues (<see cref="ICombatHost"/>): a body's view is made as it joins and freed
/// as it goes, and so are a number's, a missile's and a spell's visual's; what they show each frame is the battle's state. See
/// docs/systems/combat.md.
/// </summary>
public partial class Game
{
    private ChunkStreamerView? _arenaView;
    private CombatRingView? _ringView;
    private BattleScreen? _battleScreen;
    private MenuView? _battleView, _heldView;
    private PopupMenus? _battlePopups;
    private CombatNumbersView? _numbersView;
    private MissileView? _missileView;
    private AimMarkerView? _aimView;
    private SpellFxView? _spellFxView;
    private readonly Dictionary<Combatant, CombatantView> _combatantViews = [];

    /// <summary>The battle playing, in place of trek's world.</summary>
    private Battle? Battle => _session?.Battle;

    /// <summary>What draws the battle playing from its recording, whose frame drawn now the views draw (Start Early).</summary>
    private BattleDrawing? Drawing => _session?.Drawing;

    /// <summary>The combatants' views made since the last tick drawn, which are put in place at once rather than interpolated there.</summary>
    private readonly List<CombatantView> _joined = [];

    /// <summary>
    /// Trek has faded out into a battle: the player's body goes with trek's world, and the session begins it
    /// (<c>Combat.Init</c>).
    /// </summary>
    private void BeginBattle()
    {
        _changed.Clear();
        _player!.Visible = false;
        if (_shadow is not null)
            _shadow.Visible = false;
        _session!.BeginBattle();
    }

    /// <summary>
    /// The battle has begun on its arena: its chunks drawn under the sky the session chose for it, a view for each
    /// combatant's body, and the view through the combat camera.
    /// </summary>
    private void ShowArena(Battle battle, ZoneEngine arena)
    {
        _arenaView = new ChunkStreamerView(_plugins!, _models!, arena.Chunks, null, _shadowTexture) { Name = "Arena" };
        AddChild(_arenaView);
        _camera!.Follow = Drawing!.Camera;
        _camera.Far = SkyView.Far;
        _ringView = new CombatRingView(_models!, battle.Visuals.Ring);
        AddChild(_ringView);
        _numbersView = new CombatNumbersView(_plugins!, battle.Visuals.Digits);
        AddChild(_numbersView);
        _missileView = new MissileView(_models!);
        AddChild(_missileView);
        _aimView = new AimMarkerView(_models!, battle.Visuals.Aim);
        AddChild(_aimView);
        if (_spellFx)
        {
            _spellFxView = new SpellFxView(_plugins!, _models!, _particles, c => _combatantViews.GetValueOrDefault(c));
            AddChild(_spellFxView);
        }
        _battleScreen = new BattleScreen(_plugins!, Drawing!);
        (_battleView!.Model, _heldView!.Model) = (_battleScreen.Screen, _battleScreen.Held);
        _battleView.Visible = _heldView.Visible = _battlePopups!.Visible = true;
        foreach (var view in _battleHuds)
            (view.Model, view.Visible) = (_battleScreen.Screen, true);
        SyncBattle();
        _camera.ResetPhysicsInterpolation();
    }

    /// <summary>
    /// What draws a tick of the battle the session stepped: the arena's scenery goes on, and the bodies, the
    /// camera, the lights and the fade follow it. Once its screen has faded out, the session ends it.
    /// </summary>
    private void StepBattle(bool over)
    {
        HoldToWin();
        ScrollTextures();
        SyncBattle();
        if (_pointLights)
            LightArena();
        if (over)
            _session!.EndBattle();
    }

    /// <summary>
    /// A battle's one-off (ADR 0019): a body's view made as it comes onto the field, as the battle is set up or a reserve joins, and
    /// freed once it has gone, its fall played or its flight's fade over (<c>Combat.FreeBody</c>); a number over a head, an arrow, thrown
    /// weapon or flask in flight and a spell's visual made as each starts and freed as it ends. The rest is for the record.
    /// </summary>
    void ICombatHost.Cue(CombatCue cue)
    {
        switch (cue)
        {
            case CombatantJoined { Combatant: var combatant } when !_combatantViews.ContainsKey(combatant):
                var view = _combatantViews[combatant] = new CombatantView(combatant, _plugins!, _models!, _shadowTexture);
                AddChild(view);
                _joined.Add(view);
                break;
            case CombatantGone { Combatant: var combatant } when _combatantViews.Remove(combatant, out var gone):
                gone.QueueFree();
                break;
            case NumberShown shown:
                _numbersView?.Show(shown.Number);
                break;
            case NumberGone gone:
                _numbersView?.Remove(gone.Number);
                break;
            case MissileLaunched launched:
                _missileView?.Launch(launched.Flight);
                break;
            case MissileLanded landed:
                _missileView?.Land(landed.Flight);
                break;
            case SpellVisualStarted started:
                _spellFxView?.Started(started.Visual);
                break;
            case SpellVisualEnded ended:
                _spellFxView?.Ended(ended.Visual);
                break;
        }
    }

    /// <summary>
    /// Draws the combatants, the numbers over their heads, an arrow in flight, the spells' visuals, the ring and the aim, the camera and the
    /// fade where the battle's recording has them on the tick drawn (Start Early), each actor's emitters started first as it started them.
    /// </summary>
    private void SyncBattle()
    {
        var frame = Drawing!.Frame;
        var camera = frame.Camera;
        var scenery = _session!.Arena!.Sky.Colors.Tint;
        foreach (var drawn in frame.Bodies)
        {
            if (!_combatantViews.TryGetValue(drawn.Combatant, out var view))
                continue;
            view.Sync(drawn, Starts(frame, drawn.Combatant), frame.Jumped.Contains(drawn.Combatant));
            view.Draw(_world, camera.Aim, camera.Position, scenery);
        }
        foreach (var joined in _joined)
            joined.ResetPhysicsInterpolation();
        _joined.Clear();
        _numbersView?.Sync(frame.Numbers, camera.Position);
        _missileView?.Sync(frame.Missiles);
        _aimView?.Sync(frame, Battle!);
        // Start Early draws a spell's casts at its targets at once: room in the particles' pools for them all.
        _particles?.Head.Room = Drawing is { Turns: Core.Combat.CombatTurns.StartEarly } ? Core.Combat.BattleDrawing.ParticleRoom : default;
        _spellFxView?.Sync(frame, frame.Fade, _camera!.Current.GlobalPosition);
        _ringView?.Sync(frame);
        // A cut jumps the view rather than blending it over the tick, as trek's and a cut-scene's do. Godot resets interpolation from
        // where the camera is when it's called, so after the camera has moved.
        var cut = Drawing.Camera.TakeCut();
        _camera!.Sync();
        if (cut)
            _camera.ResetPhysicsInterpolation();
        ShowFade(frame.Fade);
        _battleScreen!.Step();
        _battlePopups!.Show(_battleScreen.Popup);

        static IEnumerable<int> Starts(BattleFrame frame, Combatant c)
        {
            foreach (var start in frame.Emitters)
            {
                if (start.Owner == c)
                    yield return start.Request;
            }
        }
    }

    /// <summary>
    /// Lights the arena as the zone engine draws it in combat's frame: the actors its maps place, then the combatants'
    /// bodies, the party's as the party (<c>+0x70a</c>), each by its tint (the target mark's pulse and a cast's glow): its
    /// ambient, and the moon's light on it.
    /// </summary>
    private void LightArena()
    {
        var arena = _session!.Arena!;
        var fade = Drawing!.Frame.Fade;
        arena.BeginLightFrame(fade);
        _arenaView!.LightActors(arena.Lights);
        foreach (var view in _combatantViews.Values)
        {
            view.Light(arena.Lights, arena.Chunks, view.Drawn.Tint.Level, view.Drawn.Centre);
            if (_spellFx)
                view.Tinted(arena.Sky.Colors.Sky * 0.5f, fade);
        }
    }

    /// <summary>Debug: how long B is held for the battle to be won (<see cref="HoldToWin"/>), in seconds.</summary>
    private const double WinHoldSeconds = 2;

    /// <summary>How long B has been held in this battle, in seconds of the clock, or −1 once it has won and until it's let go.</summary>
    private double _winHeld;

    /// <summary>
    /// Debug: B held for <see cref="WinHoldSeconds"/> wins the battle on the next turn the player plays (<see cref="Battle.ForceWin"/>).
    /// Held through the enemies' turns, it wins as the player's comes. Counted in the clock's seconds, so fast-forward doesn't shorten it.
    /// </summary>
    private void HoldToWin()
    {
        if (!Debugging || !Input.IsActionPressed(Core.Controls.GameControls.BattleCancel))
        {
            _winHeld = 0;
            return;
        }
        if (_winHeld < 0)
            return;
        _winHeld += 1.0 / Engine.PhysicsTicksPerSecond;
        if (_winHeld < WinHoldSeconds)
            return;
        if (Battle!.Unbeatable is { } unbeatable)
        {
            _winHeld = -1;
            Say($"A battle with {unbeatable.Sheet.Name} in it can't be won by holding B");
        }
        else if (Battle.ForceWin())
        {
            _winHeld = -1;
            Say("Battle won (B held)");
        }
    }

    /// <summary>
    /// The battle's debug keys: F10 routs the enemies and F11 fells the party (<see cref="Battle.Rout"/>, <see cref="Battle.Collapse"/>).
    /// Whether the event was one.
    /// </summary>
    private bool CombatDebugKey(InputEvent e)
    {
        // F10 routs the enemies and F11 fells the party, so the next turn's change (Z) wins or loses the battle.
        if (e.IsActionPressed("battle_rout"))
        {
            Unreplayable("F10's rout");
            Battle!.Rout();
            return true;
        }
        if (e.IsActionPressed("battle_collapse"))
        {
            Unreplayable("F11's collapse");
            Battle!.Collapse();
            return true;
        }
        return false;
    }

    /// <summary>
    /// The battle's arena has gone: its bodies and chunks are no longer drawn.
    /// </summary>
    private void FreeArena()
    {
        foreach (var view in _combatantViews.Values)
            view.QueueFree();
        _combatantViews.Clear();
        _ringView?.QueueFree();
        _ringView = null;
        _numbersView?.QueueFree();
        _numbersView = null;
        _missileView?.QueueFree();
        _missileView = null;
        _aimView?.QueueFree();
        _aimView = null;
        _spellFxView?.Clear();
        _spellFxView?.QueueFree();
        _spellFxView = null;
        _particles?.Head.Room = default;
        _arenaView?.QueueFree();
        _arenaView = null;
        _battleView!.Visible = _heldView!.Visible = _battlePopups!.Visible = false;
        (_battleView.Model, _heldView.Model, _battleScreen) = (BattleModel.None, BattleMenuModel.None, null);
        foreach (var view in _battleHuds)
            (view.Model, view.Visible) = (BattleModel.None, false);
        _battlePopups.Show(null);
        _joined.Clear();
    }
}
