using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

// What someone does at the nodes they come to (WanderNodeObject.Errand, docs/systems/wanderers.md#errands): the port's own, which no base node has. Someone whose round has no errand on it
// never gets past HasErrands here, and wanders as the original has them.
public sealed partial class Wanderer
{
    /// <summary>How many ticks an animation is asked for before it's passed over, where the actor never comes to a state that takes it.</summary>
    private const int AsksFor = 600;

    /// <summary>The plugins, for its actor's states and its items' models; none in a test without errands.</summary>
    internal PluginSet? Plugins { get; init; }

    private ActorRecord? Actor => _actor ??= Plugins?.TryGet<ActorRecord>(Look.Actor);

    private ActorRecord? _actor;

    /// <summary>Whether a node it comes to, from its home on, has an errand.</summary>
    private readonly bool _hasErrands;

    /// <summary>The scene of the item in its hand, at its scene's locator 0, or null for nothing. It goes with it as it walks.</summary>
    public RecordId? Held { get; private set; }

    /// <summary>How many times its own size that is (<see cref="ScriptOp.ActorHold.Scale"/>).</summary>
    public float HeldScale { get; private set; } = 1;

    /// <summary>What its errands' sounds keep between ticks: not its footsteps' slots, which would cut them short.</summary>
    internal Audio.BodyAudio ErrandAudio { get; } = new();

    /// <summary>Whether it hasn't done the errand of the node it's come to, or is on its way to.</summary>
    private bool _due;

    /// <summary>Which of the errand's ops it's at, or null while it does none.</summary>
    private int? _doing;

    /// <summary>Whether that op has begun, for one that takes time.</summary>
    private bool _begun;

    /// <summary>What's left of a wait.</summary>
    private int _left;

    /// <summary>The request of the animation it's seeing through, or null; whether its actor has come to it, and whether it's played out; and the ticks it's been asked for.</summary>
    private int? _plays;
    private bool _seen, _over;
    private int _asked;

    /// <summary>The request it keeps up until it goes on, or null.</summary>
    private int? _keeps;

    /// <summary>Whether it was taken from what it was doing, and has yet to turn back to it.</summary>
    private bool _again;

    /// <summary>The way it faced at it.</summary>
    private Vector2 _way;

    /// <summary>The state its actor is in, or -1 where that isn't known.</summary>
    private int _state = -1;

    /// <summary>What its home node's errand leaves of the flags, which it does on its first tick.</summary>
    private List<ScriptOp>? _first;

    /// <summary>The nodes that lead on from its home, that first.</summary>
    private static List<WanderNodeObject> RoundOf(LoadedMap map, RecordId? home)
    {
        var all = new List<WanderNodeObject>();
        if (home is { } id && map[id] is WanderNodeObject node)
            all.Add(node);
        for (var i = 0; i < all.Count; i++)
        {
            foreach (var next in all[i].Next)
            {
                if (map[next] is WanderNodeObject other && !all.Contains(other))
                    all.Add(other);
            }
        }
        return all;
    }

    private Vector2 At => new(Body.Sphere.Position.X, Body.Sphere.Position.Z);

    /// <summary>Whether it's where its node has it be, rather than turned aside or pushed away on the way there.</summary>
    private bool AtNode => Node is { } node && ((node.Flags & WanderFlags.Rotate) != 0 || Vector2.Distance(At, Goal) <= node.WanderRadius + Body.ScaledRadius);

    /// <summary>Whether it's at an errand or keeps something up, and so doesn't turn to the player for his coming near.</summary>
    private bool IsBusy => _doing is not null || _keeps is not null || _due && Node is { Errand.Count: > 0 } && AtNode;

    /// <summary>A new node's errand is still to do, and what was kept up at the last ends.</summary>
    private void Leave()
    {
        (_due, _doing, _plays) = (true, null, null);
        if (_keeps is null)
            return;
        _keeps = null;
        Body.Request = Body.Idle;
    }

    /// <summary>
    /// As it appears at its home node, it's as it would be once that node's errand was done, with nothing played or heard: what's in its hand, the way it faces, what it keeps up, and on its first
    /// tick the flags. In a pose only its hand is.
    /// </summary>
    internal void Appear()
    {
        if (!_hasErrands || Node is not { Errand: { Count: > 0 } errand } || !AtNode)
            return;
        _due = false;
        foreach (var op in errand)
        {
            switch (op)
            {
                case ScriptOp.ActorHold or ScriptOp.ActorPutAway:
                    TakeUp(op);
                    break;
                case ScriptOp.ActorFace face when Pose is null && Toward(face.Mark) is { } way:
                    Body.Heading = way;
                    break;
                case ScriptOp.ActorAnimate animate when Pose is null:
                    _keeps = animate.Continues && CanPlay(Requests.Number(animate.Request)) ? Requests.Number(animate.Request) : null;
                    break;
                case ScriptOp.FlagSet or ScriptOp.FlagClear or ScriptOp.WorldRegate:
                    (_first ??= []).Add(op);
                    break;
            }
        }
        _way = Body.Heading;
    }

    /// <summary>
    /// A tick of its round, once it's not after the player: it finishes a walk it was turned aside from, and does what there is to do at the node it's come to. An errand waits where bodies don't step.
    /// </summary>
    /// <param name="faces">Whether it's turned to the player for his being near, which it stands for till he's gone.</param>
    /// <returns>Whether that's all it does, rather than waiting out its time at the node and going on.</returns>
    private bool RunErrand(in WanderTick tick, bool faces)
    {
        if (!_hasErrands || GoesBack)
            return false;
        // Nothing to do here: it goes on in its stride, as anyone does.
        if (Node is not { Errand.Count: > 0 } && AtNode)
        {
            _due = _again = false;
            return false;
        }
        // Its stick is let go of a step after it stops, and till then takes the request back.
        if (Body.Moving || Body.Turning || Body.Held || Body.Steered)
            return true;
        if (!AtNode)
        {
            if (!faces)
                Resume();
            return true;
        }
        if (!tick.Near(Body))
            return _due || _doing is not null;
        if (_again)
        {
            _again = false;
            if (_doing is not null || _keeps is not null)
            {
                // An animation or a turn starts over; a wait goes on.
                if (_doing is not { } at || Node!.Errand![at] is not ScriptOp.ScriptWait)
                    (_begun, _plays) = (false, null);
                if (!Facing.Arrived(Body.Heading, _way))
                {
                    Body.Face(_way);
                    return true;
                }
            }
        }
        if (_due)
        {
            if (Node is { Errand.Count: > 0 } node)
            {
                if (Party.Faces is { } way && IsHome && !Turns(node) && !Facing.Arrived(Body.Heading, way))
                {
                    Body.Face(way);
                    return true;
                }
                (_doing, _begun) = (0, false);
            }
            _due = false;
        }
        if (_doing is null)
        {
            Keep();
            return false;
        }
        _way = Body.Heading;
        if (!Do(tick))
        {
            if (_plays is null && !Body.Turning)
                Keep();
            return true;
        }
        // It waits there from now, not from when it set off for the node.
        _doing = null;
        Timer = (ushort)Node!.Wait;
        Keep();
        return false;
    }

    private bool IsHome => Party.Home is { } home && Map[home] == Node;

    /// <summary>Whether a node's errand has whoever does it turn to something.</summary>
    private static bool Turns(WanderNodeObject node) => node.Errand?.Any(o => o is ScriptOp.ActorFace) == true;

    /// <summary>Goes on asking for what it keeps up.</summary>
    private void Keep()
    {
        if (_keeps is not { } kept)
            return;
        _way = Body.Heading;
        Ask(kept);
    }

    /// <summary>Does the errand from the op it's at, as far as one that takes time. Returns whether it's done.</summary>
    private bool Do(in WanderTick tick)
    {
        var errand = Node!.Errand!;
        for (; _doing < errand.Count; _doing++, _begun = false)
        {
            switch (errand[_doing.Value])
            {
                case ScriptOp.ActorHold or ScriptOp.ActorPutAway:
                    TakeUp(errand[_doing.Value]);
                    break;
                case ScriptOp.FlagSet or ScriptOp.FlagClear or ScriptOp.WorldRegate or ScriptOp.SoundPlay:
                    tick.Does?.Invoke(this, errand[_doing.Value]);
                    break;
                case ScriptOp.ScriptWait wait:
                    if (!_begun)
                        (_begun, _left) = (true, wait.Ticks);
                    if (_left-- > 0)
                        return false;
                    break;
                case ScriptOp.ActorFace face when !_begun && Toward(face.Mark) is { } way && !Facing.Arrived(Body.Heading, way):
                    _begun = true;
                    Body.Face(way);
                    return false;
                case ScriptOp.ActorAnimate { Continues: true } animate when CanPlay(Requests.Number(animate.Request)):
                    _keeps = Requests.Number(animate.Request);
                    break;
                case ScriptOp.ActorAnimate { Continues: false } animate when CanPlay(Requests.Number(animate.Request)):
                    if (!_begun)
                        (_begun, _keeps, _plays, _seen, _over, _asked) = (true, null, Requests.Number(animate.Request), false, false, 0);
                    if (!_over && (_seen || ++_asked <= AsksFor))
                    {
                        Ask(_plays!.Value);
                        return false;
                    }
                    _plays = null;
                    Body.Request = Body.Idle;
                    break;
            }
        }
        return true;
    }

    /// <summary>An item with no model leaves what's held as it is, as in a cut-scene.</summary>
    private void TakeUp(ScriptOp op)
    {
        if (op is not ScriptOp.ActorHold hold)
            Held = null;
        else if (Plugins?.TryGet<ItemRecord>(hold.Item)?.Model is { } model)
            (Held, HeldScale) = (model, hold.Scale ?? 1);
    }

    /// <summary>The way to a mark of its chunk, or null where it has none or it's stood on.</summary>
    private Vector2? Toward(int mark) => Map.Objects.OfType<ReferencePointObject>().FirstOrDefault(p => p.Mark == mark) is { } point
        && new Vector2(point.Position.X + Map.Origin.X, point.Position.Z + Map.Origin.Z) - At is var way && way.Length() > 0.01f ? Vector2.Normalize(way) : null;

    /// <summary>Whether standing leads its actor to an animation for a request, as a pose asks too.</summary>
    private bool CanPlay(int request) => Actor?.StateFor(request) is not null;

    /// <summary>
    /// Asks its actor for a request once it's in a state that takes it, or plays it already. Asked in the last step of a walk, which takes none, that step's root would carry the body on.
    /// </summary>
    private void Ask(int request) => Body.Request = _state < 0 || Actor?.StateAt(_state)?.Branches.Any(b => b.Number == request) == true || IsFor(request, _state) ? request : Body.Idle;

    private bool IsFor(int request, int state) => Actor?.States.Any(s => s.Branches.Any(b => b.Number == request && b.State == state)) == true;

    /// <summary>After its body's step: how far its actor has got with what it's seeing through, which ends with its state's last frame, whatever's up over trek.</summary>
    internal void Stepped(IRootMotion motion)
    {
        if (!_hasErrands)
            return;
        _state = (motion as IActorMotion)?.State ?? -1;
        if (_plays is not { } request || _over)
            return;
        foreach (var played in Body.Played)
        {
            if (_seen && played.Entered)
                _over = true;
            else if (played.Entered && played.EntryRequest == request && (_state < 0 || IsFor(request, _state)))
                _seen = true;
            _over |= _seen && played.Frame >= played.StateLength;
        }
        if (_over)
            Body.Request = Body.Idle;
    }
}
