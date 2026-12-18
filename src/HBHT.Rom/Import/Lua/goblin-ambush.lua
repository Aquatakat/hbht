-- The Goblin Ambush (encounter flag 978), the base plugin's one-offs that 1.0 keys by its flag (docs/systems/combat.md#a-battles-own-rules).
-- The importer copies this file into aidyn.base/lua/ and writes a trigger on each of the battle's events about flag 978 that calls it
-- (docs/systems/events.md#the-base-plugins). It's the port's own code: the line Alaron says as the party falls is the ROM's, so the
-- trigger on battle.lost gives it as args.line.

local ambush = {}

-- Combat.Init (0x80022D1C) heals the party's first member as the battle begins.
function ambush.started(event)
  battle.heal()
end

-- TurnOrder.Victory (0x8006A804) writes no victory line.
function ambush.won(event)
  battle.victoryLine()
end

-- Combat.NonLethal (0x800DA0DC): the loss isn't the game's end, and once faded out the party wakes at 6:00 the next day, whatever the
-- hour (Combat.StateDefeat, 0x80022590, through World.SetDate, 0x8007B914). Combat.StateDefeatWait (0x80022998) holds the field 120
-- frames before the fade. Where the party fell (TurnOrder.Defeat, 0x8006A780), Alaron's words are held over the party's line, under
-- his portrait; where the leader's death lost it (TurnOrder.Advance), which the event is then about, no line is written.
function ambush.lost(event)
  battle.spare(6)
  battle.hold(120)
  if event.side == nil then
    battle.lockLine(event.args.line, 'aidyn:entity/0x023F')
  end
end

return ambush
