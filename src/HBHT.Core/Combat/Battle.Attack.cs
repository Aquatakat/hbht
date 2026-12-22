using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Characters;
using HBHT.Core.Controls;
using HBHT.Core.Items;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

// Attacking (states 9, 18, 6, 2, 3 and 4): aiming, turning to the target, the action, the swing, the hit and the fallen taken
// off. docs/systems/combat-actions.md#an-attack has the original's.
public sealed partial class Battle
{
    private const int KilledLine = 0x50, CheatsDeathLine = 0xFC;

    /// <summary>The target's reactions (requests): hit, dodged, helped by its own side, and its fall.</summary>
    public const int HitRequest = 7, DodgeRequest = 8, DeathRequest = 9, HelpedRequest = 10;

    /// <summary>
    /// The ticks the action's timer must pass before the blow lands (<c>Combat.StepActionTimer</c>, <c>0x80021708</c>: above 29), and
    /// before the fallen are taken off (<c>Combat.RemoveFallen</c>: above 59).
    /// </summary>
    public const int SwingTicks = 30, ResultTicks = 60;

    /// <summary>How far a target can be before the camera pulls back behind the attacker while it's aimed at (<c>0x8008D8BC</c>).</summary>
    public const float PullBackDistance = 5;

    /// <summary>How far the free cursor of state 18 moves a frame at the stick's full tilt, and how near a body it picks it.</summary>
    public const float AimStep = 0.8f, AimPick = 1.0f;

    /// <summary>Requests a body keeps after a frame (<c>Combat.AfterFrame</c>, <c>0x80023360</c>); the rest are played once.</summary>
    private static readonly int[] KeptRequests = [0, 1, 2, 3, 0x14, 0x15, 0x16, 0x19];

    /// <summary>Target set A, what the current combatant can attack (<c>+0x4E64</c>).</summary>
    public TargetSet TargetsA { get; } = new(spells: false);

    /// <summary>Target set B, what its selected spell can reach (<c>+0x4F0C</c>).</summary>
    public TargetSet TargetsB { get; } = new(spells: true);

    /// <summary>
    /// The combatant whose body the camera follows (<c>Camera.OwnerIndex</c>, <c>0x800D8448</c>, given by <c>GiveCameraToPlayer</c>):
    /// the current one's, or the cursor's target's while an attack is aimed. The radar centres on it.
    /// </summary>
    public Combatant? CameraOwner { get; private set; }

    /// <summary>The slot of the action's target (<c>+0x14</c>), or −1.</summary>
    public int Target { get; private set; } = -1;

    /// <summary>The numbers over heads.</summary>
    public CombatNumbers Numbers { get; } = new();

    /// <summary>An arrow or thrown weapon in flight (state 3), or null.</summary>
    public MissileFlight? Flight { get; private set; }

    /// <summary>The action timer (<c>+0x52CC</c>), in ticks.</summary>
    private int _actionTimer;

    /// <summary>Whether the attacker's body is turning to its target in state 6 (the body's flag <c>0x20</c>).</summary>
    private bool _turning;

    /// <summary>The way the attacker's body turns while an attack is aimed (<c>Combat.AimAtCursor</c>), or null.</summary>
    private Vector2? _aimTurn;

    /// <summary>The combat record, for who can't be attacked or cast at and the weapons that fly. Set as the battle is made.</summary>
    private CombatRecord _rules = null!;

    /// <summary>The combat record's rules the battle plays by.</summary>
    internal CombatRecord Rules => _rules;

    /// <summary>
    /// What the target sets say of one slot, which tints its portrait (<see cref="Ui.CombatGui.Tint"/>): A's candidate and
    /// selected, B's candidate and selected.
    /// </summary>
    public TargetMarks Marks(int slot) =>
        (TargetsA.IsCandidate(slot) ? TargetMarks.AttackCandidate : 0)
        | (TargetsA.IsSelected(slot) ? TargetMarks.AttackSelected : 0)
        | (TargetsB.IsCandidate(slot) ? TargetMarks.SpellCandidate : 0)
        | (TargetsB.IsSelected(slot) ? TargetMarks.SpellSelected : 0);

    /// <summary>Builds both target sets again for the current combatant (<c>TargetSet.Rebuild</c>, A and B).</summary>
    internal void RebuildTargets(Combatant c)
    {
        TargetsA.Rebuild(this, c);
        TargetsB.Rebuild(this, c);
    }

    /// <summary>
    /// Whether <paramref name="a"/> can attack <paramref name="t"/> where it stands, with its action
    /// (<see cref="CanAttack(Combatant, Combatant, CombatAction)"/>).
    /// </summary>
    public bool CanAttack(Combatant a, Combatant t) => CanAttack(a, t, a.Action);

    /// <summary>
    /// Whether <paramref name="a"/> can attack <paramref name="t"/> where it stands, doing <paramref name="action"/>
    /// (<c>Combatant.CanAttack</c>, <c>0x80060590</c>): never one of <see cref="CombatRecord.Untargetable"/>; one on the other side, alive
    /// and in play, while it has an action (or its healing's rules); its weapon reaching (<see cref="Reaches"/>); and a clear walk over
    /// the grid between their cells, or failing that a line of sight in 3D (<see cref="HasSight"/>) from head to head. It's the target
    /// sets' test, the player's and the AI's, the AI's tries of the cells it might stand on, and a weapon for near and far's choice of
    /// melee (<see cref="ResolveAction"/>).
    /// </summary>
    /// <remarks>
    /// It changes nothing but what reading the bodies changes, as the original's reach reads them (<see cref="Combatant.IsWithinReach"/>,
    /// and <see cref="FreeOfOpponents"/> for a ranged weapon): their places, put back where the bodies stand, and their footprints on the
    /// grid. So a place the AI tries counts until the first read, as the original's does.
    /// </remarks>
    public bool CanAttack(Combatant a, Combatant t, CombatAction action)
    {
        if (t.Sheet.Record.Combat?.Untargetable == true)
            return false;
        if (!a.Healing)
        {
            if (State == CombatState.TroubadourPrompt)
                return t == a;
            // Combatant.CanTargetBySide and ActionAllowsTarget (0x80060420): a flask at the other side, a potion at the drinker alone
            // while it would do something.
            if (t.Gone || t.Sheet.IsDead || action == CombatAction.None)
                return false;
            if (action == CombatAction.Flask && a.Potion is { } potion && !Potions.IsFlask(potion))
            {
                if (t != a || Potions.CanDrink(a.Sheet, potion, inBattle: true) != DrinkResult.Drunk)
                    return false;
            }
            else if (a.Hostile == t.Hostile)
            {
                return false;
            }
        }
        else
        {
            // A skill's action at an ally (1.0's healing modes): one its effects would do something for (hurt), and the user only if it may be.
            if (t.Sheet.IsDead || t.Gone || a.Hostile != t.Hostile || a.SkillAction is not { } held
                || !SkillActions.Needed(held.Action, t.Sheet))
                return false;
            if (t == a)
                return held.Action.Target != ActionTarget.OtherAlly;
        }
        // The target's cell as it was last read; reaching reads both bodies again, and then the attacker's.
        var (tx, tz) = (ArenaGrid.CellOf(t.Cell.X), ArenaGrid.CellOf(t.Cell.Y));
        if (t.Freed || !Reaches(a, t, action))
            return false;
        var (ax, az) = (ArenaGrid.CellOf(a.Cell.X), ArenaGrid.CellOf(a.Cell.Y));
        if (Grid.WalkClear(ax, az, tx, tz))
            return true;
        // Head to head. 1.0 adds the target's lift to the attacker's point too (0x800607DC, a pasted block's stack offset left
        // unchanged), so it looks from above the attacker to the target's middle: the port fixes it, the user's choice.
        return HasSight(Head(a), Head(t), a.Slot, t.Slot);
    }

    /// <summary>The top of a body's head: its feet and its entity's height.</summary>
    private static Vector3 Head(Combatant c) =>
        c.Body.Sphere.Position with { Y = c.Body.Sphere.Position.Y - c.Body.ScaledRadius + c.Tall };

    /// <summary>
    /// Whether <paramref name="a"/>'s weapon reaches <paramref name="t"/> doing <paramref name="action"/>
    /// (<c>Combatant.CanReachWithWeapon</c>): a flask always; a melee weapon or healing within reach (<see cref="Combatant.IsWithinReach"/>);
    /// a ranged one out to its range, from past <see cref="FieldRules.ShootBeyond"/> (1.0's 3 cells away) with no opponent within reach, or one that strikes in melee too from anywhere in
    /// its range. Without a weapon, no one.
    /// </summary>
    /// <remarks>
    /// The original also takes a weaponless action away here (<c>+0x25</c> to 0), which the port doesn't: it reaches no one either way,
    /// and the rest of the battle treats an action without a weapon as none.
    /// </remarks>
    private bool Reaches(Combatant a, Combatant t, CombatAction action)
    {
        if (action == CombatAction.Flask)
            return true;
        if (a.Healing)
            return a.IsWithinReach(this, t);
        if (action is not (CombatAction.Melee or CombatAction.Ranged or CombatAction.MeleeOrRanged))
            return false;
        if (WeaponOf(a) is not { } weapon)
            return false;
        if (action == CombatAction.Melee)
            return a.IsWithinReach(this, t);
        var distance = (uint)Vector2.Distance(a.Cell, t.Cell);
        return action == CombatAction.MeleeOrRanged
            ? distance <= weapon.Range
            : FreeOfOpponents(a) && distance > _rules.Field.ShootBeyond && distance <= weapon.Range;
    }

    /// <summary>
    /// Whether a line from <paramref name="from"/> to <paramref name="to"/> is clear (<c>ArenaGrid.HasSight</c>, <c>0x800684C4</c>):
    /// a sphere of 0.1 swept along it meets no collision, see-through triangles included, and no other living body in play is
    /// within its own radius of the line, which runs on past either end. In the turn of a mind of the port's own
    /// (docs/systems/combat-minds.md#the-turn) nobody beyond the target or behind the looker is in the way: 1.0's line has a friend past
    /// the target stop a blow with nobody between.
    /// </summary>
    public bool HasSight(Vector3 from, Vector3 to, int fromSlot, int toSlot)
    {
        var delta = to - from;
        var length = MathF.Max(delta.Length(), 1e-6f);
        if (length <= 1e-6f)
            return true;
        var way = delta / length;
        if (Physics.SpherePhysics.Sweep(World, from, to, 0.1f, skipSeeThrough: false, out _, out _))
            return false;
        var minds = Current?.Ai is { } ai && HasMind(ai);
        for (var i = 0; i < InPlay; i++)
        {
            if (i == fromSlot || i == toSlot || _slots[i] is not { } u || u.Sheet.IsDead || u.Gone || u.Freed)
                continue;
            var at = u.Body.Sphere.Position;
            var t = Vector3.Dot(delta, at - from);
            if (t == 0 || minds && (t > length * length || t < 0 && i != Current!.Slot))
                continue;
            var closest = way * (t / length) + from;
            if (Vector3.Distance(closest, at) <= u.Body.Sphere.Radius)
                return false;
        }
        return true;
    }

    /// <summary>
    /// A in a turn the player plays, with the stick centred and R let go (<c>Combat.InputTurn</c>): set A is built again, and with
    /// a candidate, it's aimed at (state 9, the camera on the cursor's target), or for a bow, a thrown weapon or a flask aimed freely
    /// at (state 18, its free cursor on it, <see cref="ThrownAim"/>). With none, nothing. Whether it did.
    /// </summary>
    public bool Attack()
    {
        if (State != CombatState.Turn || Fade.Fading || Current is not { Controlled: false } c || !_stickCentred || _orbiting)
            return false;
        TargetsA.Rebuild(this, c);
        if (TargetsA.Candidates == 0)
            return false;
        TargetsA.BeginAttack(this, c);
        if (c.Drawn && !c.Healing)
        {
            // TargetSet.BeginAttackFocused.
            State = CombatState.TargetThrown;
            ThrownAim = _slots[TargetsA.Cursor]?.Cell ?? ThrownAim;
            // Under Start Early a target still drawn walking to where it stands isn't selected there till it's drawn arriving.
            if (_slots[TargetsA.Cursor] is { } first && _arriving.Contains(first))
                PickAtAim();
            return true;
        }
        State = CombatState.TargetAttack;
        CameraOwner = _slots[TargetsA.Cursor];
        return true;
    }

    /// <summary>
    /// Steps the cursor through set A: in state 9 the stick or the D-pad, left the next (+1) and right the one before (−1)
    /// (<c>Combat.StepAttackCursor</c>, <c>0x80084420</c>), the camera following it; in state 18 C-left and C-right
    /// (<c>TargetSet.StepSpell</c>), the free cursor going to it. The attacker's body turns to it (<c>Combat.AimAtCursor</c>,
    /// <c>0x80084334</c>). Whether it stepped.
    /// </summary>
    public bool StepTarget(int by)
    {
        if (State == CombatState.TargetSpell && Current is { } caster)
        {
            // Combat.InputSpellTarget (0x800844BC): the spell's cursor through set B, the camera to it, the caster turning to it.
            if (!TargetsB.StepSpellOne(this, caster, by))
                return false;
            if (_slots[TargetsB.Cursor] is { } aimed)
            {
                CameraOwner = aimed;
                var toward = aimed.Cell - caster.Cell;
                if (TargetsB.Most < 2 && aimed != caster && toward.LengthSquared() > 0)
                    _aimTurn = Vector2.Normalize(toward);
            }
            return true;
        }
        if (State is not (CombatState.TargetAttack or CombatState.TargetThrown) || Current is not { } c || TargetsA.Candidates == 0)
            return false;
        if (State == CombatState.TargetThrown && _arriving.Count > 0)
        {
            // A free cursor steps past a target still drawn walking (Start Early), and doesn't step with none other.
            if (!Enumerable.Range(0, SlotCount).Any(s => TargetsA.IsCandidate(s) && _slots[s] is { } u && !_arriving.Contains(u)))
                return false;
            for (var n = 0; n < TargetsA.Candidates; n++)
            {
                TargetsA.MoveCursor(by);
                if (_slots[TargetsA.Cursor] is not { } u || !_arriving.Contains(u))
                    break;
            }
        }
        else
        {
            TargetsA.MoveCursor(by);
        }
        if (_slots[TargetsA.Cursor] is not { } target)
            return true;
        if (State == CombatState.TargetAttack)
            CameraOwner = target;
        else
            ThrownAim = target.Cell;
        if (TargetsA.Most < 2 && target != c)
        {
            var way = target.Cell - c.Cell;
            if (way.LengthSquared() > 0)
                _aimTurn = Vector2.Normalize(way);
        }
        return true;
    }

    /// <summary>
    /// A while an attack is aimed (<c>Combat.ConfirmAttackTarget</c>, <c>0x80084078</c>), with a target selected: it's the target
    /// (<see cref="Target"/>), set B is emptied and A keeps only its selection, the camera goes back to the attacker, and the
    /// attacker turns to face it (<c>Combatant.FaceCombatant</c>, <c>0x8005FD28</c>, state 6). Whether it did.
    /// </summary>
    public bool Confirm()
    {
        if (Current is { Controlled: false } caster)
        {
            if (State is CombatState.TargetSpell or CombatState.PlaceArea)
                return ConfirmSpell(caster);
            if (State == CombatState.TroubadourPrompt)
            {
                StartTroubadour(caster);
                return true;
            }
        }
        if (State is not (CombatState.TargetAttack or CombatState.TargetThrown) || Current is not { } c || TargetsA.Selected == 0)
            return false;
        Target = TargetsA.SelectedSlots.Last();
        TargetsB.Clear();
        TargetsA.ClearCandidates();
        CameraOwner = c;
        _aimTurn = null;
        if (_slots[Target] is { } t && t != c)
        {
            FaceCombatant(c, t);
        }
        else
        {
            State = CombatState.Facing;
        }
        return true;
    }

    /// <summary>
    /// B, Z or L while an attack is aimed (<c>Combat.ReturnToTurn</c>, <c>0x80083C70</c>): back to the turn, healing put away, the
    /// aims on the combatant (<see cref="FocusOn"/>), the target sets built again and the camera given back. The body stays turned where it was.
    /// </summary>
    public bool Cancel()
    {
        if (State is not (CombatState.TargetAttack or CombatState.TargetThrown or CombatState.TargetSpell or CombatState.PlaceArea
            or CombatState.TroubadourPrompt) || Current is not { } c)
            return false;
        // From an attack's or a potion's aim the action is put back too (Combatant.RevertAction).
        var wasAiming = State == CombatState.TargetAttack;
        ReturnToTurn(c);
        if (wasAiming)
            c.RevertAction(Game?.Party.Inventory, _rules);
        return true;
    }

    private void ReturnToTurn(Combatant c)
    {
        State = CombatState.Turn;
        // Combatant.RevertAction: the healing modes go (a flask goes back to the held action).
        c.SkillAction = null;
        FocusOn(c);
        RebuildTargets(c);
        CameraOwner = c;
        _aimTurn = null;
    }

    /// <summary>
    /// The bodies the drawing still has to bring to where the battle has them (Start Early): drawn walking, pushed or coming on in an
    /// earlier action while the player's turn, opened early, plays on the present. A bow's or a thrown weapon's free cursor doesn't
    /// select one (<see cref="PickAtAim"/>) or step to it (<see cref="StepTarget"/>), so the reticle never picks the empty ground a body
    /// is still drawn coming to. Empty but under Start Early. The drawing sets it (<see cref="Arrive"/>); the rest of the rules never
    /// read it, and with it empty the aim is 1.0's.
    /// </summary>
    public IReadOnlyCollection<Combatant> Arriving => _arriving;

    private readonly HashSet<Combatant> _arriving = [];

    /// <summary>
    /// The drawing's word on what it still has to bring on (<see cref="Arriving"/>), each drawn tick of a turn the player plays. As it
    /// changes in a free cursor's aim, set A's selection is made again where the cursor stands, so a body drawn arriving under it is
    /// picked without the stick moving.
    /// </summary>
    internal void Arrive(IEnumerable<Combatant> drawnAway)
    {
        var was = _arriving.Count;
        var same = true;
        foreach (var c in drawnAway)
        {
            if (!_arriving.Contains(c))
                same = false;
            _incoming.Add(c);
        }
        same &= _incoming.Count == was;
        if (!same)
        {
            _arriving.Clear();
            _arriving.UnionWith(_incoming);
            if (State == CombatState.TargetThrown)
                PickAtAim();
        }
        _incoming.Clear();
    }

    private readonly HashSet<Combatant> _incoming = [];

    /// <summary>
    /// Set A selects the candidate whose body is nearest <see cref="ThrownAim"/>, within a unit, or none (<c>0x80084A24</c>); not one
    /// the drawing still has arriving (<see cref="Arriving"/>).
    /// </summary>
    private void PickAtAim()
    {
        Combatant? nearest = null;
        var best = AimPick;
        foreach (var t in Combatants)
        {
            if (!TargetsA.IsCandidate(t.Slot) || _arriving.Contains(t))
                continue;
            var distance = Vector2.Distance(t.Cell, ThrownAim);
            if (distance <= best)
            {
                best = distance;
                nearest = t;
            }
        }
        foreach (var slot in TargetsA.SelectedSlots.ToList())
            TargetsA.Deselect(slot);
        if (nearest is not null)
            TargetsA.Select(nearest.Slot);
    }

    /// <summary>
    /// A tick of state 18's free cursor (<c>Combat.MoveAreaCursor</c>, <c>0x8008465C</c>), the stick turned by the camera moving
    /// <see cref="ThrownAim"/> (or the mouse, as far as it went: <see cref="PlayerInput.CursorMove"/>), kept on the grid and within the weapon's range of the attacker; then set A selects the candidate whose body is
    /// nearest it, within a unit, or none (<see cref="PickAtAim"/>).
    /// </summary>
    private void MoveAimCursor(PlayerInput input)
    {
        if (Current is not { } c || input.CursorMove(StickLook, AimStep) is var move && move == Vector2.Zero)
            return;
        var focus = ThrownAim + move;
        focus = Vector2.Clamp(focus, Vector2.Zero, new Vector2(Grid.Width, Grid.Depth));
        // Combatant.WeaponReach: a flask's is 400, the grid alone.
        var reach = c.HoldsFlask ? FlaskReach : WeaponOf(c)?.Range ?? 0;
        var off = focus - c.Cell;
        if (off.Length() > reach && off.LengthSquared() > 0)
            focus = c.Cell + Vector2.Normalize(off) * reach;
        ThrownAim = focus;
        PickAtAim();
    }

    /// <summary>
    /// State 6 (<c>Combat.StateFacing</c>, <c>0x800221B0</c>): once the attacker's body has turned (state 6's own input snaps it,
    /// <c>Combat.InputFacing</c>, so it takes a frame or two whatever the angle), its facing is the combatant's, and it carries out
    /// its attack on the target (<see cref="ExecuteAction"/>); after the AI's walk, what follows it (<see cref="FleeAdvance"/>).
    /// </summary>
    private void StepFacing()
    {
        // A caster that Escape took off the field still casts at the rest of its targets.
        var casting = TargetsA.Selected == 0 && TargetsB.Selected > 0 && Current is { CastMargin: >= 0 };
        if (Current is not { } c || c.Freed && !casting)
        {
            if (Current is { } gone)
                EndTurn(gone);
            return;
        }
        if (_turning)
        {
            // ProcessPlayers lets the turn end after the poll that snapped it.
            _turning = false;
            return;
        }
        c.Body.Heading = c.Facing;
        State = NextState;
        // The AI's walk has ended: what follows it (EnemyAI.FleeAdvance).
        if (NextState == CombatState.AI && c.Ai is { } ai)
        {
            FleeAdvance(ai);
            return;
        }
        if (Target >= 0 && TargetsA.IsSelected(Target) && _slots[Target] is { } t)
        {
            ExecuteAction(c, t);
        }
        else if (Target >= 0 && TargetsA.Selected == 0 && TargetsB.IsSelected(Target) && _slots[Target] is { } spellTarget
            && (c.CastMargin >= 0 || c.Controlled))
        {
            // A spell's target: the cast carried out, while it has come to a margin; a cast that failed or was refused casts at no
            // more targets, but the AI's goes on.
            ExecuteAction(c, spellTarget, spell: true);
        }
        else
        {
            EndTurn(c);
        }
    }

    /// <summary>
    /// The attack carried out (<c>Combatant.ExecuteAction</c>, <c>0x80065F6C</c>): a performance ends; the target is its last; set B
    /// is emptied and the attack resolved (<see cref="ResolveAction"/>); a blow with damage is about to land (<see cref="BeforeLanding"/>,
    /// where 1.0 calls <c>Combatant.ShadowFightTrick</c>); a death is found at once (<see cref="CheckDeath"/>), before the blow lands; it has spent its moves; the damage waits on the target for the swing to end; the camera glides from the
    /// attacker to the target; and the action plays (state 2), the ring hidden.
    /// </summary>
    internal void ExecuteAction(Combatant a, Combatant t, bool spell = false)
    {
        if (a.Performing)
            a.StopPerforming(this);
        a.LastTarget = t.Slot;
        Watch?.Acting(a, t, spell ? a.CurrentSpell(this)?.Spell.Id : null);
        _cast = null;
        int damage;
        if (spell)
        {
            TargetsA.ClearSelection();
            damage = CastCurrentSpell(a, t);
        }
        else
        {
            TargetsB.Clear();
            damage = a.Healing ? ResolveHealer(a, t) : ResolveAction(a, t);
        }
        damage = BeforeLanding(a, t, damage, spell ? _cast?.Spell.Id : null);
        NoteAct(a, t, spell, damage);
        CheckDeath(t, damage);
        a.Moves = 1;
        if (spell || a.Action != CombatAction.Flask)
            t.Damage = (byte)damage;
        CombatCamera.StartGlide(a.Body, t.Body, a.Tall - 0.2f - a.Body.ScaledRadius);
        State = NextState = CombatState.Action;
        ActionActive = true;
        _actionTimer = 0;
    }

    /// <summary>The blow about to land, while <c>blow.landing</c> is fired about it; null otherwise.</summary>
    internal Blow? Blow { get; private set; }

    /// <summary>
    /// A blow with damage is about to land (where 1.0's <c>Combatant.ExecuteAction</c> calls <c>Combatant.ShadowFightTrick</c>,
    /// <c>0x80065DCC</c>, which leaves a damage of 0 alone): <c>blow.landing</c> is fired about the struck combatant, its damage settled and
    /// nothing taken, shown or written of a death, and what its triggers asked is carried out as the firing returns, as 1.0's trick does
    /// for the Goblin Ambush: a damage changed queues the line that says what it takes (<see cref="LogHpLoss"/>, over the attack's own), and
    /// a keel-over takes the struck's Strength to 0 (<c>Stats.AddCurrent</c> of its modified) and finds it unable (<see cref="Combatant.UpdateActive"/>).
    /// A blow that hurts counts as one more the struck has taken (<see cref="Combatant.HitsTaken"/>). Returns the damage.
    /// </summary>
    internal int BeforeLanding(Combatant a, Combatant t, int damage, RecordId? spell)
    {
        if (damage == 0)
            return 0;
        if (Game is not null && Game.Triggers.Heard(BattleEvents.BlowLanding))
        {
            var blow = Blow = new Blow(a, t, damage, spell);
            Notify(BattleEvents.BlowLanding, t.Entity, t);
            Blow = null;
            damage = blow.Damage;
            if (blow.Changed)
                LogHpLoss(t, damage);
            if (blow.KeelsOver)
            {
                t.Sheet.Stats.ChangeCurrent(Stat.Strength, -t.Sheet.Stats.Modified(Stat.Strength));
                t.UpdateActive(this);
                t.KeelingOver = true;
            }
        }
        t.HitsTaken++;
        return damage;
    }

    /// <summary>
    /// The attack by the combatant's action (<c>Combatant.ResolveAction</c>, <c>0x80065ACC</c>): melee or ranged, or for a weapon that
    /// does both, melee if the target is within reach as for melee, else ranged; then its body swings, by its weapon's request. The damage.
    /// </summary>
    private int ResolveAction(Combatant a, Combatant t)
    {
        AttackOutcome outcome;
        switch (a.Action)
        {
            case CombatAction.Melee:
                outcome = ResolveMelee(a, t);
                break;
            case CombatAction.Ranged:
                outcome = ResolveRanged(a, t);
                break;
            case CombatAction.MeleeOrRanged:
                // Melee if it could attack as melee (the original sets the action to melee and back to ask).
                outcome = CanAttack(a, t, CombatAction.Melee) ? ResolveMelee(a, t) : ResolveRanged(a, t);
                break;
            case CombatAction.Flask:
                // Combatant.ThrowFlask (0x80065600): a potion drunk, or a flask thrown; no swing of the weapon's.
                return ThrowFlask(a, t);
            default:
                return 0;
        }
        if (WeaponOf(a) is { } weapon)
            Animate(a, Requests.Number(weapon.Request));
        return outcome.Damage;
    }

    /// <summary>
    /// Whether a blow kills (<c>CheckDeath</c>, <c>0x80065E98</c>): one that takes its hit points, but a Cheat Death on it says so
    /// instead, is the "killed" line queued and the death at once (<see cref="Death"/>).
    /// </summary>
    private void CheckDeath(Combatant t, int damage)
    {
        if (t.Sheet.Hp > damage)
            return;
        if (t.Sheet.Effects.Any(e => e.Effects.Any(x => x is CheatDeathEffect)))
        {
            Lines.Queue(Line(CheatsDeathLine, t));
            return;
        }
        Lines.Queue(Line(KilledLine, t));
        Death(t);
    }

    /// <summary>
    /// A combatant dies (<c>Combatant.Death</c>, <c>0x80062080</c>): the ally's died flag is set, whichever side it's on (Sholeh's
    /// 622); what holds it comes off, it leaves the grid, the counts of those able to act fall, a party member's died flags are
    /// written (<see cref="GameState.WriteDeathFlags"/>) and a performer stops. It isn't marked
    /// gone: its hit points at 0 say it's dead, and its body goes once it has fallen (<see cref="FreeBody"/>).
    /// </summary>
    internal void Death(Combatant c)
    {
        Cue(new CombatantDied(c));
        if (c.Sheet.Record is { Combat.FightsForParty: true, Member: { } ally } && Game is not null)
            Game.Flags.TrySet(ally.Died, true);
        foreach (var held in c.Sheet.Effects.Where(e => e.Effects.Any(x => x is ImmobiliseEffect)).ToList())
            c.Sheet.RemoveEffect(held, c, this);
        Grid.Vacate(ArenaGrid.CellOf(c.Cell.X), ArenaGrid.CellOf(c.Cell.Y), c.Footprint);
        var (all, party, enemies) = ActiveCounts;
        if (c.Hostile)
        {
            ActiveCounts = (all - 1, party, enemies - 1);
        }
        else
        {
            ActiveCounts = (all - 1, party - 1, enemies);
            if (c.Party)
                Game?.WriteDeathFlags();
            if (c.Performing)
                c.StopPerforming(this);
        }
        Notify(BattleEvents.CombatantDied, c.Entity, c);
    }

    /// <summary>
    /// A body goes from the field (<c>Combat.FreeBody</c>, <c>0x80021C6C</c>): its effects and potions come off, its numbers go, its
    /// portrait gets the skull, or the fled mark (<see cref="Ui.CombatGui.MarkGone"/>), and it's out of the battle. The body itself fades
    /// out where it is (<c>Body.FadeOut</c>, <see cref="Combatant.Fading"/>), the dead's and the fled's alike, and is gone once its fade
    /// is over (<see cref="CombatantGone"/>); the battle doesn't wait for it.
    /// </summary>
    internal void FreeBody(Combatant c, bool fled = false)
    {
        c.Sheet.RemoveAllEffects(c, this);
        Fx.ClearForBody(c);
        Numbers.Remove(c.Slot);
        Gui.MarkGone(c.Slot, fled);
        c.Freed = true;
        c.Mark = null;
        c.Body.Field = null;
        if (CameraOwner == c)
            CameraOwner = Current;
        // Body.FadeOut: gone once its fade is over (Crowd).
        c.Fading = FadeTicks;
        if (!_fading.Contains(c))
            _fading.Add(c);
    }

    /// <summary>Asks a body for a one-off animation, <paramref name="request"/>, and says so (<see cref="CombatantAnimated"/>).</summary>
    internal void Animate(Combatant c, int request)
    {
        c.Body.Request = request;
        Cue(new CombatantAnimated(c, request));
    }

    /// <summary>
    /// A tick of the action's timer (<c>Combat.StepActionTimer</c>, <c>0x80021708</c>): whether the attacker's body no longer counts as
    /// playing its action (at an attack's strike, <see cref="AtStrike"/>, or as a cast's or a drink's animation ends) and
    /// <see cref="SwingTicks"/> have passed, when the timer starts again.
    /// </summary>
    private bool SwingEnded()
    {
        _actionTimer++;
        // The port's: a spell lands at its strike in its effect, not as its caster's cast ends (SpellRecord.Strike).
        if (_cast is { } spell)
        {
            if (!spell.Started || spell.Fx is { Struck: false } || _actionTimer < SwingTicks)
                return false;
            spell.Landed = true;
            _actionTimer = 0;
            return true;
        }
        // A caster that Escape took off the field has no swing to wait for (the port's fix; the original waits for its body for ever).
        if (Current is not { } c || !c.Freed && c.Body.Playing != 0 || _actionTimer < SwingTicks)
            return false;
        _actionTimer = 0;
        return true;
    }

    /// <summary>
    /// State 2 (<c>Combat.StateAction</c>, <c>0x80021774</c>): at the strike, while the swing plays on, an arrow or thrown weapon flies
    /// (state 3); otherwise the blow lands (<see cref="Land"/>).
    /// </summary>
    private void StepAction()
    {
        if (!SwingEnded() || Current is not { } a || Target < 0 || _slots[Target] is not { } t)
            return;
        if (t.Freed)
        {
            // Escape took the target off the field: the original's state 2 waits for its body for ever (a softlock); the port goes on
            // to the result, and the cast to its next target, the user's choice.
            State = CombatState.Result;
            Lines.Flush();
            return;
        }
        if (a.Drawn && TargetsA.Selected != 0 && a.Action is CombatAction.Ranged or CombatAction.Flask or CombatAction.MeleeOrRanged
            && StartFlight(a, t))
        {
            State = CombatState.Cast;
            FocusOn(a);
            return;
        }
        Land(t);
    }

    /// <summary>
    /// The arrow, flask or thrown weapon leaves (<c>Combat.StartCastCamera</c>, <c>Combatant.LoadWeaponScene</c>): from the attacker's
    /// hand (<see cref="Hand"/>) to the target's middle, or a flask to its body's centre; the arrow for a bow, else the weapon's own
    /// model, none for one without. Whether one flies.
    /// </summary>
    private bool StartFlight(Combatant a, Combatant t)
    {
        if (a.HoldsFlask)
        {
            // Combatant.LoadWeaponScene: the flask's scene, to the target body's centre, its muzzle number and spin (0x800D2B40).
            Flight = new MissileFlight(Visuals.Flask, Hand(a), t.Body.Sphere.Position, FlaskMuzzle, a.Look.Scale, 0, FlaskSpin);
            a.EmptyHand();
            Cue(new MissileLaunched(Flight));
            return true;
        }
        if (WeaponOf(a)?.Missile is not { } missile)
            return false;
        if ((missile.Scene ?? a.Sheet.Equipment.Weapon?.Item.Record.Model) is not { } scene)
            return false;
        Flight = new MissileFlight(scene, Hand(a), Middle(t), missile.Speed, a.Look.Scale, missile.Turn);
        a.EmptyHand();
        Cue(new MissileLaunched(Flight));
        return true;
    }

    /// <summary>
    /// Where a missile leaves from: the hand's locator (<c>SceneGetLocatorPos</c> of <c>+0x88</c>), at the throw's or shot's strike, as the
    /// core poses the actor's scene (<see cref="Combatant.LocatorAt"/>), which is where the views draw it. The original flies nothing from
    /// an actor without the locator (the hit still lands); the port flies it from the body's middle.
    /// </summary>
    internal static Vector3 Hand(Combatant c) => c.LocatorAt(c.HandLocator)?.Translation ?? Middle(c);

    /// <summary>The middle of a body: its feet and half its entity's height.</summary>
    private static Vector3 Middle(Combatant c) =>
        c.Body.Sphere.Position with { Y = c.Body.Sphere.Position.Y + c.Tall * 0.5f - c.Body.Sphere.Radius };

    /// <summary>
    /// State 3 for an attack (<c>Combat.StateCast</c>, <c>0x80021B24</c>): the arrow flies to the target, and the blow lands once it
    /// has arrived and <see cref="SwingTicks"/> have passed since it left, the timer counting through the flight
    /// (<c>Combat.EndCast</c>, <c>0x800219D8</c>).
    /// </summary>
    private void StepFlight()
    {
        _actionTimer++;
        if (Flight is { Landed: false } flight)
        {
            flight.Tick();
            return;
        }
        if (_actionTimer < SwingTicks)
            return;
        _actionTimer = 0;
        if (Flight is { } landed)
            Cue(new MissileLanded(landed));
        Flight = null;
        // Combat.EndCast (0x800219D8): the arrow, flask or thrown weapon is back in the hand.
        Current?.EquipVisuals(_rules);
        if (Target < 0 || _slots[Target] is not { } t)
            return;
        // A flask bursts first (Combatant.FlaskExplosion), then the target's own share lands as a blow, showing what the blast took too.
        var taken = 0;
        if (Current is { Action: CombatAction.Flask } thrower)
        {
            var before = Combatants.Where(c => !c.Sheet.IsDead).ToDictionary(c => c, c => c.Sheet.Hp);
            taken = FlaskExplosion(thrower, t, thrower.Damage);
            NoteBurst(thrower, t, before);
        }
        Land(t, taken);
    }

    /// <summary>
    /// The blow lands: with damage, the target takes it (<c>Combat.ApplyHit</c>, <c>0x80021930</c>, through
    /// <see cref="Character.TakeDamage"/>), recoils and shows the number; with none, an opponent dodges and an ally is helped; one
    /// it killed falls (<c>Combat.PlayDeathAnimation</c>); and the result shows (state 4), the queued line with it
    /// (<see cref="CombatLog.Flush"/>). Its number adds what a flask's blast already <paramref name="taken"/> (the port's fix).
    /// </summary>
    internal void Land(Combatant t, int taken = 0)
    {
        var body = t.Body;
        if (t.Damage == 0)
        {
            if (Current is { } a && a.Hostile == t.Hostile)
            {
                // The port's fix (the user's choice): a cast that wasn't cast, failed or refused, helps no one. The original's
                // Combat.StateAction (0x80021774) asks an ally for request 10 whatever the cast did, and shows the number.
                if (_cast is not { Kind: SpellVisualKind.Failed })
                {
                    Animate(t, HelpedRequest);
                    Numbers.Add(t, t.Healed, healing: true);
                }
            }
            else
            {
                Animate(t, DodgeRequest);
            }
        }
        else
        {
            var damage = t.Damage;
            t.Sheet.TakeDamage(damage, t);
            Animate(t, HitRequest);
            // A blow that keeled it over (battle.keelOver, the Goblin Ambush's second hit on Alaron) plays its fall, alive.
            if (t.KeelingOver)
            {
                t.KeelingOver = false;
                Animate(t, DeathRequest);
                body.Playing = DeathRequest;
            }
            Numbers.Add(t, damage + taken, healing: false);
            t.Damage = t.Healed = 0;
        }
        if (t.Sheet.IsDead)
        {
            Animate(t, DeathRequest);
            body.Playing = DeathRequest;
        }
        State = CombatState.Result;
        Lines.Flush();
    }

    /// <summary>
    /// State 4 (<c>Combat.StateResult</c>, <c>0x80021F30</c>): the fallen are taken off (<see cref="RemoveFallen"/>), and once no target
    /// is left, the turn ends.
    /// </summary>
    private void StepResult()
    {
        _actionTimer++;
        RemoveFallen();
        // Sense Aura's popup holds the turn until a press dismisses it (DismissAura).
        if (TargetsA.Selected + TargetsB.Selected == 0 && Current is { } c && Aura is null && State == CombatState.Result)
            EndTurn(c);
    }

    /// <summary>
    /// The fallen taken off (<c>Combat.RemoveFallen</c>, <c>0x80021D2C</c>): once the target's body has played its reaction or its
    /// fall and <see cref="ResultTicks"/> have passed, a dead one's body goes (<see cref="FreeBody"/>), the camera goes back to the
    /// attacker, and the target is deselected.
    /// </summary>
    private void RemoveFallen()
    {
        if (TargetsA.Selected + TargetsB.Selected == 0 || Target < 0 || _slots[Target] is not { } t)
            return;
        // The port's: a living target's reaction to a spell is waited for no longer than SpellReleaseTicks.
        var released = _cast is { Landed: true } && !t.Sheet.IsDead && _actionTimer >= SpellReleaseTicks;
        if (!t.Freed && !released && (t.Body.Playing != 0 || _actionTimer < ResultTicks))
            return;
        _actionTimer = 0;
        _cast = null;
        if (t.Sheet.IsDead && !t.Freed)
            FreeBody(t);
        CameraOwner = Current;
        TargetsA.Deselect(Target);
        TargetsB.Deselect(Target);
        // A spell of several targets goes on to the next (state 6).
        if (TargetsA.Selected + TargetsB.Selected > 0 && Current is { } c)
            NextTarget(c);
    }

    /// <summary>
    /// The attacks' requests (12 to 18), whose blow lands partway through (<see cref="AtStrike"/>), a bow's (14) and a thrown weapon's (15)
    /// at a share of their own rather than the entity's strike (<see cref="EntityBody.StrikeFor"/>).
    /// </summary>
    public const int FirstAttackRequest = 12, LastAttackRequest = 18;

    /// <summary>
    /// Whether a body playing an attack is at the frame its blow lands, before its actor steps this tick (<c>ProcessPlayers</c>,
    /// <c>0x80013108</c>–<c>0x80013210</c>): its frame is <c>(u16)(int)(length × share)</c> (<see cref="EntityBody.StrikeFor"/>). There the
    /// body stops counting as playing it (<see cref="AfterBodies"/>), so the action's timer lets the blow land or the missile leave
    /// while the swing plays on.
    /// </summary>
    private static bool AtStrike(Combatant c, IActorMotion animation)
    {
        var playing = c.Body.Playing;
        if (playing is < FirstAttackRequest or > LastAttackRequest)
            return false;
        return animation.Frame == (ushort)(int)(animation.StateLength * c.Look.StrikeFor(playing));
    }

    /// <summary>
    /// After each tick's bodies have stepped (<c>Combat.AfterFrame</c>, and <c>ProcessPlayers</c>'s part): a body takes the request its
    /// actor entered a state for, or at an attack's strike (<paramref name="strikes"/>, <see cref="AtStrike"/>) the request it has
    /// now; one-shot requests go once they've been asked for a frame, and a body that has fallen to its last frame holds it, idle.
    /// </summary>
    internal void AfterBodies(Combatant c, IActorMotion animation, bool strikes)
    {
        var body = c.Body;
        if (c.Fallen)
            return;
        if (body.Playing == DeathRequest && body.Request != DeathRequest && animation.Frame >= animation.StateLength)
        {
            c.Fallen = true;
            body.Playing = body.Request;
            return;
        }
        // ProcessPlayers (0x800132B4): as the actor enters a state, or at an attack's strike, the body plays what it's asked for now.
        if (animation.Entered || strikes)
            body.Playing = body.Request;
        // Combat.AfterFrame lets a one-shot request go once a frame, so the body's actor and its keys are asked for it through every tick
        // of the frame it's made in: the port's frame of Cadence.FrameTicks.
        if (Array.IndexOf(KeptRequests, body.Request) < 0)
        {
            var held = c.OneShot.Request == body.Request ? c.OneShot.Ticks + 1 : 1;
            // A request that lost the tie with its state's end on its last tick is held one more, to read as changed in the next state.
            if (held >= Cadence.FrameTicks && !(held == Cadence.FrameTicks && c.Actor?.Machine.Deferred == true))
            {
                body.Request = Body.Idle;
                held = 0;
            }
            c.OneShot = (body.Request, held);
        }
        else
        {
            c.OneShot = default;
        }
    }

    /// <summary>
    /// The target marks (<c>CombatTargetMarks.Draw</c>, <c>0x80089830</c>, each tick): every combatant selected in set A (set B in
    /// states 10 and 11), in any state, has its light pulse from dark to full and back once a second.
    /// </summary>
    private void StepMarks()
    {
        var set = State is CombatState.TargetSpell or CombatState.PlaceArea ? TargetsB : TargetsA;
        foreach (var c in Combatants)
        {
            if (!c.Freed && set.IsSelected(c.Slot))
            {
                if (c.Mark is null)
                    c.MarkTicks = 0;
                c.MarkTicks++;
                c.Mark = MathF.Abs(MathF.Sin(c.MarkTicks * 0.05236f));
                // Body.SetTint(body, 1.0, f, f, f): the body's ambient goes to the pulse's grey at the next step.
                c.Tint.Set(1.0f, new Vector3(c.Mark.Value));
            }
            else
            {
                // Body.ClearTint(body, 0.0), as the mark's selection ends: back to the sky's ambient at the next step.
                if (c.Mark is not null)
                    c.Tint.Clear(0);
                c.Mark = null;
            }
        }
    }
}

/// <summary>
/// A blow about to land, while <c>blow.landing</c> is fired about it (<see cref="Battle.Blow"/>): who strikes whom, with what, and what the
/// event's triggers have asked of it so far, which the battle carries out as the firing returns.
/// </summary>
internal sealed class Blow(Combatant striker, Combatant struck, int damage, RecordId? spell)
{
    public Combatant Striker { get; } = striker;
    public Combatant Struck { get; } = struck;

    /// <summary>The spell whose damage it is, or null for an attack.</summary>
    public RecordId? Spell { get; } = spell;

    /// <summary>The hit points it takes and shows, as the last <c>battle.damage</c> left it.</summary>
    public int Damage { get; private set; } = damage;

    /// <summary>Whether a trigger set its damage, so the line it queues says what it takes.</summary>
    public bool Changed { get; private set; }

    /// <summary>Whether a trigger keeled the struck over.</summary>
    public bool KeelsOver { get; set; }

    public void SetDamage(int amount)
    {
        Damage = amount;
        Changed = true;
    }
}
