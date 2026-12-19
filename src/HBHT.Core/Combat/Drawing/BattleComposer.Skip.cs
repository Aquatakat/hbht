namespace HBHT.Core.Combat;

public sealed partial class BattleComposer
{
    /// <summary>
    /// The fewest ticks of a walk a press skips under Start Early: less is no skip the player would see, and the press hurries the drawing
    /// instead (<see cref="BattleDrawing.Hastened"/>). A quarter of a second.
    /// </summary>
    public const int LeastSkip = 15;

    /// <summary>
    /// A in an AI's walk: each action drawing that's in its walk is taken on toward its walk's last tick, as Original's A skips one walk,
    /// and plays on from there. Whether any was.
    /// </summary>
    /// <remarks>
    /// Under Start Early a walk is taken only as far as skips no result and crowds none, its own or another action's
    /// (<see cref="Skippable"/>), the user's choice: what an enemy does is always seen. The actions not yet begun are placed again after
    /// it, so what waited on the walk comes as much sooner. Nothing is skipped while the player's turn draws.
    /// </remarks>
    public bool SkipWalks()
    {
        _stamp++;
        if (!Overlaps)
            return SkipWalkInTurn();
        var any = false;
        Unbegun(() =>
        {
            // One taken on can make room for another, whose result waited behind its own.
            for (var (pass, moved) = (0, true); moved && pass < 4; pass++)
            {
                moved = false;
                foreach (var a in DrawingNow().ToList())
                {
                    if (Skippable(a) is not (var ticks and > 0))
                        continue;
                    Forward(a, a.Base(_drawn) + ticks);
                    any = moved = true;
                }
            }
            return any;
        });
        return any;
    }

    /// <summary>Whether A would skip a walk drawing now under Start Early (<see cref="SkipWalks"/>).</summary>
    public bool WalkToSkip
    {
        get
        {
            var any = false;
            if (Walking)
            {
                Unbegun(() =>
                {
                    any = DrawingNow().Any(a => Skippable(a) > 0);
                    return false;
                });
            }
            return any;
        }
    }

    /// <summary>
    /// Runs <paramref name="skip"/> with the actions scheduled but not yet begun drawing unscheduled, so they hold back no walk; they're
    /// scheduled anew if it says it changed what draws, or put back as they were.
    /// </summary>
    private void Unbegun(Func<bool> skip)
    {
        var (from, search) = (_unscheduled, _search);
        while (from > _live + 1 && _actions.Actions[from - 1].Start > _drawn)
            from--;
        var starts = new int?[_unscheduled - from];
        for (var i = 0; i < starts.Length; i++)
            (starts[i], _actions.Actions[from + i].Start) = (_actions.Actions[from + i].Start, null);
        _unscheduled = from;
        if (skip())
            return;
        for (var i = 0; i < starts.Length; i++)
            _actions.Actions[from + i].Start = starts[i];
        (_unscheduled, _search) = (from + starts.Length, search);
    }

    /// <summary>
    /// How many ticks an action's walk drawing now may be taken on under Start Early, or 0 where that's none or fewer than
    /// <see cref="LeastSkip"/>: the most, no further than the walk's last tick, that
    /// <list type="bullet">
    /// <item>passes no result of its own, nor any of one still held on the screen;</item>
    /// <item>has each body it involves finish its episodes in earlier actions first, so none of those is hurried;</item>
    /// <item>strikes its results a hold and a camera's travel from every other action's (<see cref="BeatsClear"/>);</item>
    /// <item>draws nothing through what another action draws (<see cref="Clear"/>), as its start was searched for.</item>
    /// </list>
    /// </summary>
    private int Skippable(DrawnAction a)
    {
        if (Live is not null || WalkEnd(a) is not { } end)
            return 0;
        var now = a.Base(_drawn);
        var most = a.First + a.Offset(end, DrawnAction.OwnPart) - now;
        var strikes = new List<Beat>();
        foreach (var beat in a.Beats)
        {
            var strike = a.First + a.Offset(beat.From, beat.Part);
            if (strike > now)
            {
                strikes.Add(beat);
                most = Math.Min(most, strike - 1 - now);
            }
            else if (a.First + a.Offset(Shown(beat), beat.Part) >= now)
            {
                return 0;
            }
        }
        foreach (var e in a.Episodes)
        {
            foreach (var earlier in _actions.EpisodesOf(e.Body))
            {
                if (earlier.Action.Index >= a.Index)
                    break;
                if (earlier.Action.Start is not null && earlier.Action.DrawnAt(earlier.To, earlier.Part) is var ends && ends >= _drawn)
                    most = Math.Min(most, a.DrawnAt(e.From, e.Part) - 1 - ends);
            }
        }
        if (most < LeastSkip)
            return 0;

        // Against what the others draw, as if this one weren't there.
        var start = a.Start!.Value;
        a.Start = null;
        try
        {
            var beats = BeatsNear(_drawn);
            if (!Settled(a))
            {
                // What the walk comes to isn't recorded yet: it may strike as the walk ends.
                foreach (var (_, from, _) in beats)
                    most = Math.Min(most, start + a.Offset(end, DrawnAction.OwnPart) - from - Pacing.OutcomeHold);
            }
            Searching? search = null;
            _shapes.Clear();
            for (var ticks = most; ticks >= LeastSkip; ticks--)
            {
                var placed = search ?? new Searching(a, start, 0, [], [], beats, strikes);
                if (!BeatsClear(placed, start - ticks))
                    continue;
                if (search is null)
                {
                    // Their drawn ticks from the next on, and this one's own from the next on, as far on as it might be taken.
                    var theirs = new List<Placed>[Math.Max(_drawn, Window()) - _drawn];
                    for (var i = 0; i < theirs.Length; i++)
                        theirs[i] = Others(_drawn + 1 + i);
                    var mine = new List<Placed>[theirs.Length + most];
                    for (var i = 0; i < mine.Length; i++)
                        mine[i] = Mine(a, now + 1 - a.First + i);
                    search = new Searching(a, start, 0, mine, Pairs(theirs, mine), beats, strikes);
                }
                if (Clear(search, -ticks))
                    return ticks;
            }
            return 0;
        }
        finally
        {
            a.Start = start;
        }
    }

    /// <summary>The last tick of the AI's walk an action is drawing now, as far as it's recorded; null if it draws none.</summary>
    private int? WalkEnd(DrawnAction a)
    {
        var t = a.TickAt(_drawn);
        if (t > a.Last || t < Math.Max(a.First, _actions.Kept) || !_actions[t].Walking)
            return null;
        while (t < Math.Min(a.Last, _actions.Last) && _actions[t + 1].Walking)
            t++;
        return t;
    }

    /// <summary>
    /// <see cref="SkipWalks"/> under the original turns, drawn one after another: the walk drawing is taken to its last tick, as 1.0's A
    /// takes it, and what follows begins as it now ends, every body idling brought there too, as the battle's own frame has them.
    /// </summary>
    private bool SkipWalkInTurn()
    {
        var any = false;
        foreach (var a in DrawingNow().ToList())
        {
            if (a == Live || WalkEnd(a) is not { } end)
                continue;
            Forward(a, a.First + a.Offset(end, DrawnAction.OwnPart));
            for (var i = a.Index + 1; i < _unscheduled; i++)
                _actions.Actions[i].Start = a.Start + (_actions.Actions[i].First - a.First);
            Snap(end, _skipped);
            any = true;
        }
        return any;
    }
}
