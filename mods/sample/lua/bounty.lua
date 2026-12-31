-- Maren's bounty. Once she has her bow back, she pays for every beast the party brings down: more for a bigger one, and twice as
-- much for one killed in a battle's first two rounds. records/bounty.json hangs onKill on combatant.died, for an enemy, once
-- sample:flag/returned is set. Her ledger, records/ledger.json, is filled by openLedger from the same table.
--
-- A handler is given one table, what the event is about: e.event, e.subject (the dead combatant's entity, as an ID), e.round,
-- e.side. It changes the game only through the ops a trigger runs, as functions of the same names (flag.set, party.addGold,
-- message.show), and only the records its lua op lists in "reads" and "writes". What it asks for happens when it returns; one that
-- fails does nothing. Its file runs afresh each time, so nothing here lasts from one kill to the next: what lasts goes in a flag.

-- What each beast is worth, in the ledger's order: its entity, what to call it, its bounty in gold, the flag that says one has
-- been brought down, and for the ledger its portrait and what Maren has to say of it.
local bounties = {
  { entity = 'aidyn:entity/0x026E', name = 'giant rat', gold = 2, flag = 'sample:flag/bagged_rat', face = 'aidyn:image/0x0163',
    says = "They come in numbers. Keep your back to something and take them one by one." },
  { entity = 'aidyn:entity/0x028A', name = 'tomb rat', gold = 3, flag = 'sample:flag/bagged_tomb_rat', face = 'aidyn:image/0x0163',
    says = "A rat that's fed among the dead. I'd not let one near my boots." },
  { entity = 'aidyn:entity/0x026D', name = 'giant bat', gold = 3, flag = 'sample:flag/bagged_bat', face = 'aidyn:image/0x0110',
    says = "Quick, and never where you aimed. Let it come to you." },
  { entity = 'aidyn:entity/0x0279', name = 'wolf', gold = 5, flag = 'sample:flag/bagged_wolf', face = 'aidyn:image/0x0176',
    says = "Where you see one, count on three. The goats never do." },
  { entity = 'aidyn:entity/0x0269', name = 'boar', gold = 5, flag = 'sample:flag/bagged_boar', face = 'aidyn:image/0x0114',
    says = "It only knows the one way: straight at you. Don't be there." },
  { entity = 'aidyn:entity/0x0288', name = 'dire wolf', gold = 8, flag = 'sample:flag/bagged_dire_wolf', face = 'aidyn:image/0x0176',
    says = "I met one the winter my knee went. Bring friends." },
  { entity = 'aidyn:entity/0x0259', name = 'giant boar', gold = 10, flag = 'sample:flag/bagged_giant_boar', face = 'aidyn:image/0x0114',
    says = "An arrow only makes it cross. Two make it crosser." },
  { entity = 'aidyn:entity/0x0268', name = 'bear', gold = 12, flag = 'sample:flag/bagged_bear', face = 'aidyn:image/0x0112',
    says = "Leave her be if there are cubs. If there aren't, stay out of reach." },
  { entity = 'aidyn:entity/0x028B', name = 'cave bear', gold = 15, flag = 'sample:flag/bagged_cave_bear', face = 'aidyn:image/0x0112',
    says = "My father took one with this very bow. So he said." },
}

function onKill(e)
  local beast
  for _, one in ipairs(bounties) do
    if one.entity == e.subject then beast = one end
  end
  if beast == nil then
    return
  end
  local gold = beast.gold
  if e.round <= 2 then
    gold = gold * 2
  end
  party.addGold(gold)
  message.show(string.format("Maren's bounty: %d gold for the %s.", gold, beast.name))
  -- The first of its kind, for the ledger and the tally.
  if not flag.isSet(beast.flag) then
    flag.set(beast.flag)
  end
  -- The first bounty adds the journal entry, through its flag (quest.json).
  if not flag.isSet('sample:flag/hunted') then
    flag.set('sample:flag/hunted')
  end
end

-- The ledger's "opens" calls this, before it's first drawn. A list is given as a table for each row, with the names that the
-- menu's own "row" has.
function openLedger()
  local rows, count = {}, 0
  for i, beast in ipairs(bounties) do
    local bagged = flag.isSet(beast.flag)
    if bagged then
      count = count + 1
    end
    rows[i] = {
      name = beast.name:sub(1, 1):upper() .. beast.name:sub(2),
      gold = beast.gold, face = beast.face, says = beast.says, bagged = bagged,
    }
  end
  menu.set('beasts', rows)
  menu.set('count', count)
end
