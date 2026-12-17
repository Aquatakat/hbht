using HBHT.Core.Ui;

namespace HBHT.Core.Combat;

public sealed partial class BattleComposer
{
    /// <summary>
    /// The battle screen (Start Early). Its frames, portraits and HP bars are those of one tick, the oldest any action drawing is at
    /// (<see cref="Oldest"/>), so they're laid out as one moment had them; over that, each combatant in play then has the skull, the
    /// frame's colour and the HP bar of the tick its own body is drawn from, and one drawn past its leaving its slot (dead, and
    /// its slot since taken) is under its skull with no bar. The frames an aim colours take the newest action's colours, the
    /// player's own aim's. The radar is the newest action's, its dots where the bodies are drawn, and the log's last line drawn stands
    /// with the portrait of its own tick.
    /// </summary>
    /// <remarks>
    /// It was the newest action's screen, with each slot's frame, portrait and bar swapped for those of the tick the slot's body was
    /// drawn from, places and all. The newest action is the furthest on, so its screen had deaths and reserves' joinings not drawn
    /// yet; a slot is one combatant's and then, once it's dead, the reserve's who takes it, and the two were told apart only by slot;
    /// and a portrait swapped in came with the place it had on its own tick, mid-slide or in a reserve's small frame. So a frame
    /// stood empty with its bar, reserves' portraits came and went, and they flickered through the enemies' turns.
    /// </remarks>
    private CombatGuiFrame Gui(BattleFrame lead, Dictionary<Combatant, (DrawnBody Body, BattleFrame Frame)> where)
    {
        var from = Oldest(lead);
        var g = from.Gui;
        // Who has a slot's portrait on the screen laid out, and the tick their own body is drawn from if it's another: null where
        // the slot is theirs on both; the frame, where they've left it there.
        (Combatant? Who, BattleFrame? Own, bool Left) Of(int slot)
        {
            if (Occupant(from, slot) is not { } who || !where.TryGetValue(who, out var at) || at.Frame == from)
                return (null, null, false);
            return (who, at.Frame, Occupant(at.Frame, slot) != who || at.Frame.Gui.Portraits.All(q => q.Slot != slot));
        }

        var frames = new List<(HudSprite, bool)>(g.Frames.Count);
        for (var i = 0; i < g.Frames.Count; i++)
        {
            var mine = g.Frames[i];
            if (i < g.FrameSlots.Count && g.FrameSlots[i] is { } slot)
            {
                var (who, own, left) = Of(slot);
                if (own is not null && !left && Sprite(own.Gui, slot) is { } theirs)
                    mine = (mine.Sprite with { Color = theirs.Sprite.Color }, mine.Party);
                // An aim's colours are the newest action's: the turn the player plays.
                if (lead != from && Occupant(lead, slot) == (who ?? Occupant(from, slot)) && Sprite(lead.Gui, slot) is { } aimed
                    && aimed.Sprite.Color != CombatGui.FrameColor && aimed.Sprite.Color != CombatGui.FledColor)
                    mine = (mine.Sprite with { Color = aimed.Sprite.Color }, mine.Party);
            }
            frames.Add(mine);
        }
        var portraits = new List<CombatGuiPortrait>(g.Portraits.Count);
        foreach (var p in g.Portraits)
        {
            var mine = p;
            // Only the slot's present occupant's portrait follows its body: a fallen or fled one beside it keeps this tick's.
            if (p is { Slot: { } slot, InPlay: true })
            {
                var (_, own, left) = Of(slot);
                if (own is not null && left)
                    mine = p with { Skull = true, SkullAlpha = 255 };
                else if (own is not null)
                {
                    foreach (var q in own.Gui.Portraits)
                    {
                        if (q.Index == p.Index)
                        {
                            mine = p with { Skull = q.Skull, SkullAlpha = q.SkullAlpha };
                            break;
                        }
                    }
                }
            }
            portraits.Add(mine);
        }
        var bars = new List<(HudFill, bool)>(g.HpBars.Count);
        var barSlots = new List<int>(g.HpSlots.Count);
        for (var i = 0; i < g.HpBars.Count; i++)
        {
            var slot = i < g.HpSlots.Count ? g.HpSlots[i] : -1;
            var mine = g.HpBars[i];
            var (_, own, left) = Of(slot);
            if (own is not null)
            {
                // The same fill of the slot's pair there, the black and then the colour; none where it has none (it's dead there).
                var nth = i > 0 && g.HpSlots[i - 1] == slot ? 1 : 0;
                var at = left ? -1 : IndexOf(own.Gui.HpSlots, slot);
                if (at < 0 || at + nth >= own.Gui.HpBars.Count)
                    continue;
                mine = own.Gui.HpBars[at + nth];
            }
            bars.Add(mine);
            barSlots.Add(slot);
        }
        var radar = lead.Gui.Radar is { } entries
            ? CombatRadar.Dots(entries, 0, 0, e => Occupant(lead, e.Slot) is { } who && where.TryGetValue(who, out var at) ? at.Body.Centre : e.Centre,
                Occupant(lead, entries.Owner) is { } owner && where.TryGetValue(owner, out var centre) ? centre.Body.Centre : null)
            : lead.Gui.RadarDots;
        return g with
        {
            // One after another, the log's box is the tick's own, as it was recorded.
            Log = Overlaps ? _log : lead.Gui.Log, LogPortrait = Overlaps ? _logPortrait : lead.Gui.LogPortrait, RadarDots = radar, RadarRing = lead.Gui.RadarRing, Radar = lead.Gui.Radar, Frames = frames,
            Portraits = portraits, HpBars = bars, FrameSlots = g.FrameSlots, HpSlots = barSlots,
        };

        static (HudSprite Sprite, bool Party)? Sprite(CombatGuiFrame gui, int slot)
        {
            for (var j = 0; j < gui.FrameSlots.Count && j < gui.Frames.Count; j++)
            {
                if (gui.FrameSlots[j] == slot)
                    return gui.Frames[j];
            }
            return null;
        }

        static int IndexOf(IReadOnlyList<int> slots, int slot)
        {
            for (var j = 0; j < slots.Count; j++)
            {
                if (slots[j] == slot)
                    return j;
            }
            return -1;
        }
    }

    /// <summary>
    /// The frame of the oldest tick any action drawing is at, no later than <paramref name="lead"/>'s: what the battle screen is laid
    /// out by (<see cref="Gui"/>), so it shows nothing the drawing hasn't come to.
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
