using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cameras;

/// <summary>
/// A cut-scene's cameras (<c>ScriptCamera_struct</c>): each camera op of a script starts a move that
/// holds the camera for its duration, built on a camera object's (<see cref="CameraMove"/>), aimed at
/// a point the op chose as it ran. Checked in 1.0's code (<c>AllocScriptCamera</c> <c>0x800168f8</c>,
/// <c>ProcessScriptCamera</c> <c>0x80016a50</c>, <c>freeScriptCamera</c> <c>0x800169c0</c>).
/// </summary>
/// <remarks>
/// <para>
/// Several can run at once, each writing the camera in slot order, not by age: slots are reused last
/// freed, first taken. A move that ends leaves the camera where it put it, and nothing moves it again
/// until the next: the follow camera doesn't run in a cut-scene once the last move is freed
/// (<c>PHANDLE.cameraFocus</c> −1).
/// </para>
/// <para>
/// <see cref="Busy"/> is the original's <c>counter1</c>, the tally of the step before, so a script
/// waiting for the camera, and the player's input, carry on a little after the last move ends.
/// </para>
/// <para>
/// The port's: each move is a line's of the scene, the script itself or one of its side tracks (docs/systems/scripts.md#tracks), which waits for its own alone. One line's moves run together as 1.0's
/// do, and where two lines move the camera's place, or its aim, the last to start has it. The camera can also go round something (<see cref="CameraRound"/>).
/// </para>
/// </remarks>
public sealed class ScriptCameras
{
    /// <summary>The original has eight slots and crashes as the eighth is taken.</summary>
    public const int Most = 7;

    private const CameraFlags Moves = CameraFlags.Cut | CameraFlags.Pan | CameraFlags.Sine | CameraFlags.EaseIn | CameraFlags.EaseOut;

    private readonly Running?[] _slots = new Running?[Most + 1];
    /// <summary>Free slots, taken from <see cref="_count"/> up (<c>cameraIndecies</c>).</summary>
    private readonly int[] _free = [0, 1, 2, 3, 4, 5, 6, 7];
    private int _count;
    /// <summary>Each line's tally of moves stepped (<c>counter0</c>, <c>counter1</c>), the script's own first.</summary>
    private readonly List<Tally> _tallies = [new(null)];
    private (CameraRound Move, object? By)? _round;

    /// <summary>How many moves are running.</summary>
    public int Count => _count + (_round is null ? 0 : 1);

    /// <summary>What the camera's going round, if it is.</summary>
    public Vector3? RoundWhat => _round is { Move.HasPlace: true } round ? round.Move.Middle : null;

    /// <summary>
    /// Whether the camera was moved lately (<c>counter1</c>): a script waiting for the camera waits, and
    /// the conversation box takes no input.
    /// </summary>
    public bool Busy => _tallies.Exists(t => t.Last != 0);

    /// <summary>Whether a line's own moves did (<see cref="Busy"/>). One that has no end counts for nothing, so that nothing waits for it for ever.</summary>
    /// <param name="by">The side track, or null for the script itself.</param>
    public bool IsBusy(object? by) => Of(by, make: false) is { Last: not 0 };

    private Tally? Of(object? by, bool make)
    {
        foreach (var tally in _tallies)
        {
            if (ReferenceEquals(tally.By, by))
                return tally;
        }
        if (!make)
            return null;
        var made = new Tally(by);
        _tallies.Add(made);
        return made;
    }

    /// <summary>
    /// Starts a move (<c>DialougCreateScriptCamera</c>), held for <paramref name="ticks"/>. A cut lasts
    /// one step. False, and nothing starts, when all seven are running, where the original crashes.
    /// </summary>
    /// <param name="point">Where it moves the camera or its aim: a reference point, or with none, <paramref name="focus"/>.</param>
    /// <param name="focus">The point the op chose: an actor's eyes, or for the rest, where the speaker stands.</param>
    /// <param name="by">The side track whose move it is, or null for the script's own.</param>
    public bool Start(CameraFlags flags, Vector3? point, Vector3 focus, int ticks, object? by = null)
    {
        var isPlace = (flags & CameraFlags.Position) != 0;
        var isLate = false;
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is not { } other || ReferenceEquals(other.By, by) || other.IsPlace != isPlace)
                continue;
            // Another line's cut is still to be done, and this goes on from where it puts the camera.
            if (other.IsCut && (flags & CameraFlags.Cut) == 0)
                isLate = true;
            else
                Free(i);
        }
        _round?.Move.GiveUp(isPlace, !isPlace);
        if (_count == Most)
            return false;
        var slot = _free[_count++];
        _slots[slot] = new Running(new CameraMove(flags, point, new Vector3(0, 0, ticks)), focus, ticks, by) { IsLate = isLate };
        Of(by, make: true)!.Started();
        return true;
    }

    /// <summary>
    /// Starts the camera going round something, in place of any other move but a cut that's still to be done, which it starts from. It holds the camera's place and its aim until it's over or another
    /// move takes them.
    /// </summary>
    /// <param name="by">As in <see cref="Start"/>.</param>
    public void GoRound(CameraRound round, object? by = null)
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { IsCut: false })
                Free(i);
        }
        _round = (round, by);
        if (round.Ends)
            Of(by, make: true)!.Started();
    }

    /// <summary>Ends a side track's moves, leaving the camera where they have it.</summary>
    public void Stop(object by)
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { } move && ReferenceEquals(move.By, by))
                Free(i);
        }
        if (_round is { } round && ReferenceEquals(round.By, by))
            _round = null;
    }

    /// <summary>
    /// One tick: each move steps in slot order, and those whose time is up are freed. A cut is done in
    /// the step after it starts.
    /// </summary>
    /// <param name="tick">The game's ticks so far, which <see cref="CameraMove"/> keeps its place by.</param>
    public void Step(FollowCamera camera, long tick)
    {
        foreach (var tally in _tallies)
            tally.Turn();
        var hasLate = false;
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is { IsLate: true })
                hasLate = true;
            else
                Step(i, camera, tick);
        }
        for (var i = 0; hasLate && i < _slots.Length; i++)
        {
            if (_slots[i] is not { IsLate: true } late)
                continue;
            late.IsLate = false;
            Step(i, camera, tick);
        }
        if (_round is { } round)
        {
            if (!round.Move.IsOver)
            {
                round.Move.Step(camera);
                if (round.Move.Ends)
                    Of(round.By, make: true)!.Now += 2;
            }
            if (round.Move.IsOver)
                _round = null;
        }
    }

    private void Step(int slot, FollowCamera camera, long tick)
    {
        if (_slots[slot] is not { } running)
            return;
        // ProcessScriptCamera counts each, and processVoxelCamera a mover again.
        Of(running.By, make: true)!.Now += (running.Move.Flags & Moves) != 0 ? 2 : 1;
        // gPlayer is null in a cut-scene, so the goal with no reference point is the focus itself:
        // processVoxelCamera takes 0.5 off for the missing player and adds 0.5 back in a dialogue.
        running.Move.Step(camera, running.Focus, 0.5f, tick, conversation: true);
        if (--running.Ticks < 1)
            Free(slot);
    }

    private void Free(int slot)
    {
        _slots[slot] = null;
        _free[--_count] = slot;
    }

    /// <summary>A line's tally of its moves: this step's, and the last's.</summary>
    private sealed class Tally(object? by)
    {
        public object? By { get; } = by;
        public int Now { get; set; }
        public int Last { get; private set; }

        public void Started()
        {
            Now++;
            Last++;
        }

        public void Turn() => (Last, Now) = (Now, 0);
    }

    private sealed class Running(CameraMove move, Vector3 focus, int ticks, object? by)
    {
        public object? By { get; } = by;
        /// <summary>Whether it moves the camera's place rather than its aim.</summary>
        public bool IsPlace => (Move.Flags & CameraFlags.Position) != 0;
        public bool IsCut => (Move.Flags & CameraFlags.Cut) != 0;
        /// <summary>Whether its first step comes after the others', as it starts from another line's cut.</summary>
        public bool IsLate { get; set; }
        public CameraMove Move { get; } = move;
        public Vector3 Focus { get; } = focus;
        public int Ticks { get; set; } = ticks;
    }
}
