using System.Numerics;
using HBHT.Core.Ui;

namespace HBHT.Core.Combat;

public sealed partial class BattleComposer
{
    /// <summary>
    /// The battle screen (Start Early). It's one tick's, the oldest any action drawing is at (<see cref="Oldest"/>), so the portraits have
    /// the places one moment had them in; over that, each combatant in play stands as it did on the tick its own body is drawn from:
    /// down or not, fleeing, its marks and its hit points; and one drawn past its leaving its slot (dead, and its slot since taken) is
    /// long down, with no hit points. What an aim marks is as the newest action has it, the player's own aim's. The radar is the newest
    /// action's, its bodies where they're drawn, and the log's last line drawn stands with the portrait of its own tick.
    /// </summary>
    /// <remarks>
    /// The newest action is the furthest on, so its screen has deaths and reserves' joinings not drawn yet. And a slot is one
    /// combatant's and then, once it's dead, the reserve's who takes it, so a portrait is told by its index and never by its slot alone.
    /// </remarks>
    private CombatGuiFrame Gui(BattleFrame lead, Dictionary<Combatant, (DrawnBody Body, BattleFrame Frame)> where)
    {
        var from = Oldest(lead);
        var g = from.Gui;
        var portraits = new CombatPortrait[g.Portraits.Count];
        for (var i = 0; i < portraits.Length; i++)
        {
            var p = g.Portraits[i];
            // Only the slot's present occupant's portrait follows its body: a fallen or fled one beside it keeps this tick's.
            portraits[i] = p is { Slot: { } slot, InPlay: true } ? Standing(p, slot) : p;
        }
        return g with
        {
            // One after another, the log's box is the tick's own, as it was recorded.
            Log = Overlaps ? _log : lead.Gui.Log,
            LogPortrait = Overlaps ? _logPortrait : lead.Gui.LogPortrait,
            Portraits = portraits,
            Radar = lead.Gui.Radar is { } radar ? Drawn(radar) : null,
        };

        CombatPortrait Standing(CombatPortrait p, int slot)
        {
            var who = Occupant(from, slot);
            // The tick their own body is drawn from, if it's another.
            if (who is not null && where.TryGetValue(who, out var at) && at.Frame != from)
            {
                var own = at.Frame.Gui;
                if (Occupant(at.Frame, slot) != who || own.Portraits.All(q => q.Slot != slot))
                {
                    p = p with { DownAt = CombatPortrait.LongAgo, Health = null, Effects = [] };
                }
                else
                {
                    var q = own.Portraits[p.Index];
                    // Its moment by this tick's clock: as long before this as it was before its own.
                    p = p with { DownAt = q.DownAt + g.Ticks - own.Ticks, Health = q.Health, Effects = q.Effects, Known = q.Known };
                    if (q.InPlay)
                        p = p with { Fleeing = q.Fleeing, Marks = q.Marks };
                }
            }
            // An aim's marks are the newest action's: the turn the player plays.
            if (lead != from && Occupant(lead, slot) == who && lead.Gui.InPlay(slot) is { Marks: not 0 and var marks })
                p = p with { Marks = marks };
            return p;
        }

        CombatRadarEntries Drawn(CombatRadarEntries radar)
        {
            var bodies = new CombatRadarEntry[radar.Bodies.Count];
            for (var i = 0; i < bodies.Length; i++)
                bodies[i] = radar.Bodies[i] with { Centre = At(radar.Bodies[i].Slot) ?? radar.Bodies[i].Centre };
            return radar with { Bodies = bodies, Centre = At(radar.Owner) ?? radar.Centre };
        }

        Vector3? At(int slot) => Occupant(lead, slot) is { } who && where.TryGetValue(who, out var at) ? at.Body.Centre : null;
    }

    /// <summary>
    /// The frame of the oldest tick any action drawing is at, no later than <paramref name="lead"/>'s: the battle screen's own
    /// (<see cref="Gui"/>), so it shows nothing the drawing hasn't come to.
    /// </summary>
    private BattleFrame Oldest(BattleFrame lead)
    {
        var tick = lead.Tick;
        for (var i = _live; i < _unscheduled; i++)
        {
            var a = _actions.Actions[i];
            if (a.Start is { } s && s <= _drawn && Draws(a))
                tick = Math.Min(tick, Math.Clamp(a.Base(_drawn), Math.Max(a.First, _actions.Kept), _actions.Last));
        }
        return tick == lead.Tick || tick < _actions.Kept ? lead : _actions[tick];
    }

    /// <summary>Who has a slot on a recorded tick: the body on the field with it, one still standing before one freed.</summary>
    private static Combatant? Occupant(BattleFrame frame, int slot)
    {
        Combatant? found = null;
        foreach (var b in frame.Bodies)
        {
            if (b.Combatant.Slot != slot)
                continue;
            if ((b.Standing & BodyState.Freed) == 0)
                return b.Combatant;
            found ??= b.Combatant;
        }
        return found;
    }
}
