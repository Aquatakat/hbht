using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Core.Magic;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

// An entity's presence in a battle, 1.0's Shadow's (gamecombat.cpp's Shadow functions) made general: its aura, which slows those near it
// and hurts at a round's end (EntityCombat.Aura, battle.aura), its body touching another's (EntityCombat.Touches, combatant.touching), an
// enemy joining (combatant.joining: character.raiseStat, battle.seek), and the ending a trigger asks for (battle.interrupt). docs/systems/combat.md's "The special battles" has the original's; the base plugin's triggers carry the
// Shadow on them (docs/systems/events.md#the-base-plugins).
public sealed partial class Battle
{
    // ---- Auras ----

    /// <summary>A combatant's aura, if its entity has one and its body hasn't gone (<see cref="EntityCombat.Aura"/>; 1.0's Shadow's slot).</summary>
    private static Aura? AuraOf(Combatant c) => c.Freed ? null : c.Sheet.Record.Combat?.Aura;

    /// <summary>The first combatant of <paramref name="entity"/> whose body hasn't gone, on either side (1.0's Shadow's and Alaron's slots).</summary>
    private Combatant? Present(RecordId entity)
    {
        foreach (var c in _slots)
        {
            if (c is not null && c.Entity == entity && !c.Freed)
                return c;
        }
        return null;
    }

    /// <summary>
    /// An enemy no one can attack stands in the battle (<see cref="EntityCombat.Untargetable"/>, the Shadow), so it can't be won by felling
    /// them all: the debug win and the bot's pilot leave it be.
    /// </summary>
    public Combatant? Unbeatable => Combatants.FirstOrDefault(c => c.Hostile && !c.Freed && c.Sheet.Record.Combat?.Untargetable == true);

    /// <summary>
    /// Whether <paramref name="combatant"/> is within an aura, which holds its field to 1 (<c>Combat.NearShadow</c>, <c>0x80023F34</c>):
    /// within the radius of one whose aura it is, and for the one whose aura it is, anyone within its radius (<c>Combat.AnyoneWithin10</c>,
    /// <c>0x80023E9C</c>), the dead and gone too.
    /// </summary>
    public bool NearAura(Combatant combatant) => CatchingAura(combatant) is not null;

    /// <summary>
    /// The combatant whose aura holds <paramref name="combatant"/>, in slot order: one it's within the radius of, or itself with anyone within
    /// its own. Null for none.
    /// </summary>
    private Combatant? CatchingAura(Combatant combatant)
    {
        foreach (var bearer in Combatants)
        {
            if (AuraOf(bearer) is not { } aura)
                continue;
            if (combatant != bearer ? Within(combatant, bearer, aura.Radius) : Combatants.Any(other => other != bearer && Within(other, bearer, aura.Radius)))
                return bearer;
        }
        return null;
    }

    /// <summary>
    /// Whether two combatants' places are within <paramref name="radius"/> (<c>Combat.WithinRadius</c>, <c>0x80023D44</c>): each axis
    /// at most the radius apart, and the distance across the ground strictly under it.
    /// </summary>
    private static bool Within(Combatant a, Combatant b, float radius)
    {
        var dx = a.Cell.X - b.Cell.X;
        var dz = a.Cell.Y - b.Cell.Y;
        return Math.Abs(dx) <= radius && Math.Abs(dz) <= radius && dx * dx + dz * dz < radius * radius;
    }

    /// <summary>
    /// A combatant within an aura is caught in it, as its radius is worked out (<c>Combatant.UpdateRadius</c>): the current one, but the
    /// aura's own, says the aura's line (<see cref="Aura.Says"/>, the Shadow's "%s caught in the vortex of the Shadow"), shown and queued.
    /// </summary>
    internal void CaughtInAura(Combatant combatant)
    {
        if (combatant != Current || CatchingAura(combatant) is not { } bearer || bearer == combatant || AuraOf(bearer)?.Says is not { } says)
            return;
        Write(Format(says, [combatant.Sheet.Name]));
        Lines.Queue(Lines.Shown);
    }

    /// <summary>
    /// The field follows a player's combatant walking within an aura (<c>Combat.MovePlayerBody</c>, <c>0x80084CE0</c>): unless its radius is
    /// 1 already, its radius is worked out again and its field and ring laid round where its body is now, the ring as though its turn
    /// began there. Without one, nothing; the AI's walk never does it.
    /// </summary>
    private void FollowNearAura(Combatant current)
    {
        if (current.Radius == 1 || !NearAura(current))
            return;
        current.UpdateRadius(this);
        current.Body.Field = (current.Body.Sphere.Position, current.Radius);
        var start = current.TurnStart;
        current.TurnStart = current.Cell;
        Ring.Update(this, current);
        current.TurnStart = start;
    }

    /// <summary>
    /// A path is cut where it comes within an aura (<c>EnemyAI.ShadowSmoothPath</c>, <c>0x8005A734</c>, from <c>EnemyAI.PlanPath</c>):
    /// unless the walker's field is 1 (within one, or its own), the first leg that crosses an aura's circle ends where it does
    /// (<see cref="ClipToCircle"/>), the point rounded to its cell.
    /// </summary>
    private void SmoothPathRoundAuras(EnemyAI ai)
    {
        if (ai.Combatant.Radius == 1 || !Combatants.Any(c => AuraOf(c) is not null))
            return;
        var from = new Vector2((sbyte)_path[ai.PathPlace].X, (sbyte)_path[ai.PathPlace].Z);
        for (var i = ai.PathPlace + 1; i < ai.PathLength; i++)
        {
            var to = new Vector2((sbyte)_path[i].X, (sbyte)_path[i].Z);
            foreach (var bearer in Combatants)
            {
                if (AuraOf(bearer) is not { } aura || ClipToCircle(bearer.Cell, aura.Radius, from, to) is not { } edge)
                    continue;
                ai.PathLength = (byte)(i + 1);
                _path[i] = (ArenaGrid.CellOf(edge.X) & 0xFF, ArenaGrid.CellOf(edge.Y) & 0xFF);
                return;
            }
            from = to;
        }
    }

    /// <summary>What <c>round.ending</c>'s triggers asked to hurt (<see cref="ScriptOp.BattleAura"/>), in order, carried out as the firing returns.</summary>
    private readonly List<(Combatant Bearer, bool Squared)> _auras = [];

    /// <summary>An aura is to hurt at this round's end (<see cref="ScriptOp.BattleAura"/>). Whether its entity has an aura and stands in the battle.</summary>
    internal bool AskAura(RecordId entity, bool squared)
    {
        if (Present(entity) is not { } bearer || AuraOf(bearer) is null)
            return false;
        _auras.Add((bearer, squared));
        return true;
    }

    /// <summary>
    /// The round's ending, first in its end (<c>TurnOrder.EndRound</c>, where 1.0 works the Shadow's aura, <c>Combat.ShadowAura</c>,
    /// <c>0x80023AD0</c>): <c>round.ending</c>, then the ending a trigger asked for, or each aura it asked to hurt, in order. Whether the
    /// battle ended.
    /// </summary>
    private bool RoundEnding()
    {
        Notify(BattleEvents.RoundEnding, About);
        if (EndIfAsked())
        {
            _auras.Clear();
            return true;
        }
        if (_auras.Count == 0)
            return false;
        var auras = _auras.ToArray();
        _auras.Clear();
        foreach (var (bearer, squared) in auras)
        {
            if (Hurt(bearer, squared))
                return true;
        }
        return false;
    }

    /// <summary>
    /// An aura hurts (<c>Combat.ShadowAura</c>): it counts the round (<see cref="Combatant.AuraRounds"/>), then each other combatant in play,
    /// in slot order, not gone or dead, that its aura harms (<see cref="Aura.Harms"/>), under the radius from it takes the radius less the
    /// distance, squared if asked (a float, truncated), shown over its head. A hurt that would take all its hit points fires
    /// <c>aura.overwhelming</c> first, and if a trigger there ended the battle, it isn't dealt and the aura stops (1.0's Shadow's always
    /// ends it, <c>Combat.ShadowDissipates</c>); otherwise it's dealt, and one it fells dies. Whether the battle ended.
    /// </summary>
    private bool Hurt(Combatant bearer, bool squared)
    {
        if (AuraOf(bearer) is not { } aura)
            return false;
        bearer.AuraRounds++;
        for (var i = 0; i < InPlay; i++)
        {
            if (_slots[i] is not { } c || c == bearer || c.Gone || c.Sheet.IsDead || !Casting.Allows(aura.Harms, c.Sheet))
                continue;
            var distance = Vector2.Distance(c.Cell, bearer.Cell);
            if (aura.Radius <= distance)
                continue;
            var hurt = aura.Radius - distance;
            if (squared)
                hurt *= hurt;
            if (c.Sheet.Hp <= hurt)
            {
                Notify(BattleEvents.AuraOverwhelming, bearer.Entity, bearer);
                if (EndIfAsked())
                    return true;
            }
            var damage = (short)((int)hurt & 0xFFFF);
            // Character.TakeDamage ends a performance first, even for nothing.
            if (c.Performing)
                c.StopPerforming(this);
            c.Sheet.TakeDamage(damage, c);
            if (!c.Freed)
                Numbers.Add(c, damage, healing: false);
            if (c.Sheet.IsDead && !c.Freed)
            {
                Death(c);
                FreeBody(c);
            }
        }
        return false;
    }

    // ---- Touching ----

    /// <summary>
    /// Each combatant whose entity touches another's (<see cref="EntityCombat.Touches"/>; 1.0's Shadow reaching Alaron,
    /// <c>Combat.CheckShadowMerge</c>, <c>0x80023884</c>, the original's <c>alaron_shadow_merge_attempt</c>, at every drawn frame's end but
    /// in states 17, 29 and 30): once the two bodies' centres are no farther apart than their scaled radii and its reach,
    /// <c>combatant.touching</c> is fired about it, once until they part, and the ending its triggers ask for is carried out. Whose turn it
    /// is, who walked and whether the other lives don't matter.
    /// </summary>
    private void CheckTouches()
    {
        if (State is CombatState.EndNow or CombatState.EndHold or CombatState.EndFade or CombatState.Pause || Over)
            return;
        foreach (var toucher in _slots)
        {
            if (toucher is null || toucher.Freed || toucher.Sheet.Record.Combat?.Touches is not { } touch)
                continue;
            var touching = Present(touch.Entity) is { } other
                && Vector3.Distance(toucher.Body.Sphere.Position, other.Body.Sphere.Position)
                    <= toucher.Body.ScaledRadius + other.Body.ScaledRadius + touch.Reach;
            if (!touching || toucher.Touching)
            {
                toucher.Touching = touching;
                continue;
            }
            toucher.Touching = true;
            Notify(BattleEvents.Touching, toucher.Entity, toucher);
            if (EndIfAsked())
                return;
        }
    }

    // ---- Joining ----

    /// <summary>The enemy joining while <c>combatant.joining</c> is fired about it, and the walk its triggers set it, which the battle reads after.</summary>
    private sealed class Joiner(Character sheet)
    {
        public Character Sheet { get; } = sheet;
        public RecordId? Seeks { get; set; }
    }

    private Joiner? _joining;

    /// <summary>
    /// <c>combatant.joining</c> about an enemy's sheet, made and armed, before its combatant is (<c>Combatant.Init</c>, <c>0x8005EAE0</c>,
    /// where 1.0 makes the Shadow quick with the Horn of Kynon): whom its triggers set it to walk at (<see cref="ScriptOp.BattleSeek"/>), or none.
    /// </summary>
    private RecordId? Join(Character sheet)
    {
        if (Game is null || !Game.Triggers.Heard(BattleEvents.Joining))
            return null;
        _joining = new Joiner(sheet);
        Notify(BattleEvents.Joining, sheet.Entity);
        var seeks = _joining.Seeks;
        _joining = null;
        return seeks;
    }

    /// <summary>The sheet of the enemy joining, while <c>combatant.joining</c> is fired about it: what a <see cref="ScriptOp.CharacterRaise"/> raises there.</summary>
    internal Character? Joining => _joining?.Sheet;

    /// <summary>The joining enemy's AI walks at <paramref name="target"/>'s combatant (<see cref="ScriptOp.BattleSeek"/>). Whether one is joining.</summary>
    internal bool SeekJoining(RecordId target)
    {
        if (_joining is null)
            return false;
        _joining.Seeks = target;
        return true;
    }

    /// <summary>
    /// A combatant set to walk at another (<see cref="Combatant.Seeks"/>; 1.0's Shadow at Alaron with the Horn of Kynon,
    /// <c>EnemyAI.RunStyle</c>, <c>0x80059628</c>): its goal is that one's cell, whatever its style chose, while one stands.
    /// </summary>
    private (int X, int Z) SeekGoal(EnemyAI ai, (int X, int Z) goal) =>
        ai.Combatant.Seeks is { } target && Present(target) is { } sought ? Cell8(sought) : goal;

    // ---- Sheets a handler reads ----

    /// <summary>
    /// The sheet of <paramref name="entity"/>'s character in the battle, as a Lua handler reads it on an event about <paramref name="about"/>
    /// (docs/systems/lua.md#characters), where several may be of one entity: the enemy joining, the combatant the event is about or the
    /// one whose blow is landing, if it's theirs; else the party member's; else the first combatant's in slot order whose body hasn't gone.
    /// </summary>
    internal Character? SheetOf(RecordId entity, Combatant? about)
    {
        if (Joining is { } joining && joining.Entity == entity)
            return joining;
        if (about?.Entity == entity)
            return about.Sheet;
        if (Blow?.Striker is { } striker && striker.Entity == entity)
            return striker.Sheet;
        return Game.Party.Get(entity) ?? Present(entity)?.Sheet;
    }

    // ---- A trial ----

    /// <summary>
    /// Makes the battle what it is as an event comes about, for a <see cref="Events.Trial"/> to fire it alone: the round, who has fallen, the blow about to land or the enemy joining.
    /// </summary>
    internal void Stage(string on, Combatant? about, int round, int hitsTaken, int damage, RecordId? spell)
    {
        Round = round;
        if (about is not null)
            about.HitsTaken = hitsTaken;
        switch (on)
        {
            case BattleEvents.CombatantDied when about is not null:
                Fell(about);
                break;
            case BattleEvents.Won:
                foreach (var enemy in Combatants.Where(c => c.Hostile))
                    Fell(enemy);
                break;
            case BattleEvents.Lost:
                foreach (var member in Combatants.Where(c => !c.Hostile))
                    Fell(member);
                break;
            case BattleEvents.BlowLanding when about is not null && Combatants.FirstOrDefault(c => c.Hostile != about.Hostile) is { } striker:
                Blow = new Blow(striker, about, damage, spell);
                break;
            case BattleEvents.Joining when about is not null:
                _joining = new Joiner(about.Sheet);
                break;
        }

        static void Fell(Combatant c) => c.Sheet.TakeDamage(c.Sheet.Hp, c);
    }

    // ---- Endings ----

    /// <summary>The ending a trigger asked for (<see cref="ScriptOp.BattleInterrupt"/>), carried out as its firing returns (<see cref="EndIfAsked"/>).</summary>
    private ScriptOp.BattleInterrupt? _ending;

    /// <summary>
    /// The battle is to end as <paramref name="end"/> says (<see cref="ScriptOp.BattleInterrupt"/>). Whether whose ending it is, if it's someone's, is
    /// in the battle; the first ending asked for holds.
    /// </summary>
    internal bool AskEnd(ScriptOp.BattleInterrupt end)
    {
        if (end.Entity is { } entity && Present(entity) is null)
            return false;
        _ending ??= end;
        return true;
    }

    /// <summary>
    /// Carries out the ending a trigger asked for, if one did (<c>Combat.ShadowDissipates</c>, <c>0x800239B4</c>): with no hold it's state
    /// 17, the Shadow's merge; with one it's state 29, its vanishing, the line shown and every body back to its idle. Whether there was one.
    /// </summary>
    private bool EndIfAsked()
    {
        if (_ending is not { } ending)
            return false;
        _ending = null;
        if (ending.Frames is not { } frames)
        {
            State = CombatState.EndNow;
            return true;
        }
        State = CombatState.EndHold;
        if (ending.Text is { } text)
            Write(text);
        _endFrame.Reset();
        _endCount = ending.Entity is { } entity ? Present(entity)?.AuraRounds ?? 0 : 0;
        _endFrames = frames;
        foreach (var c in Combatants.Where(c => !c.Freed))
            c.Body.Request = Body.Idle;
        return true;
    }

    /// <summary>The ticks of state 29 so far, counted to frames.</summary>
    private readonly FrameGate _endFrame = new(Cadence.FrameTicks);

    /// <summary>State 29's count, from the rounds its one's aura hurt at (<c>+0x52C8</c>, which 1.0 shares between the two), to the ending's frames.</summary>
    private int _endCount, _endFrames;

    /// <summary>
    /// State 29 (<c>Combat.StateShadowDissipates</c>, <c>0x800229D8</c>): the field goes on being drawn, the count going on a frame at a
    /// time from the rounds its aura hurt at, to the ending's frames (the Shadow's 60); then the screen fades out (state 30).
    /// </summary>
    private void StepEndHold()
    {
        if (!_endFrame.Tick())
            return;
        if (++_endCount < _endFrames)
            return;
        Fade.Out(FadePerTick);
        State = CombatState.EndFade;
    }

    /// <summary>
    /// The battle a trigger ended leaves, with nothing won, no flag set and the npc or encounter not remembered: state 17 (<c>Combat.StateShadowMerge</c>,
    /// <c>0x800226F8</c>), on its first frame, or state 30 (<c>Combat.StateLeaveAfterShadow</c>, <c>0x80022A2C</c>), once the screen has faded out. What 1.0's
    /// state 17 gives Alaron (<c>Combat.MergeShadow</c>, <c>0x800675C0</c>) is the base plugin's handler's on <c>battle.ending</c>, fired here first
    /// (<see cref="EndAs"/>), and the Shadow's cinematic (game mode <c>0xE</c>) its trigger's on <c>battle.ended</c>.
    /// </summary>
    private void LeaveInterrupted() => EndAs(BattleOutcome.Interrupted, CombatState.Leave);
}
