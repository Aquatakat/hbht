-- Maren's bounty. Once she has her bow back, she pays for every beast the party brings down: more for a bigger one, and twice as
-- much for one killed in a battle's first two rounds. records/bounty.json hangs onKill on combatant.died, for an enemy, once
-- sample:flag/returned is set.
--
-- A handler is given one table, what the event is about: e.event, e.subject (the dead combatant's entity, as an ID), e.round,
-- e.side. It changes the game only through the ops a trigger runs, as functions of the same names (flag.set, party.addGold,
-- message.show), and only the records its lua op lists in "reads" and "writes". What it asks for happens when it returns; one that
-- fails does nothing. Its file runs afresh each time, so nothing here lasts from one kill to the next: what lasts goes in a flag.

-- What each beast is worth: its entity, what to call it and its bounty in gold.
local bounties = {
  ['aidyn:entity/0x026E'] = { name = 'giant rat', gold = 2 },
  ['aidyn:entity/0x028A'] = { name = 'tomb rat', gold = 3 },
  ['aidyn:entity/0x026D'] = { name = 'giant bat', gold = 3 },
  ['aidyn:entity/0x0279'] = { name = 'wolf', gold = 5 },
  ['aidyn:entity/0x0288'] = { name = 'dire wolf', gold = 8 },
  ['aidyn:entity/0x0269'] = { name = 'boar', gold = 5 },
  ['aidyn:entity/0x0259'] = { name = 'giant boar', gold = 10 },
  ['aidyn:entity/0x0268'] = { name = 'bear', gold = 12 },
  ['aidyn:entity/0x028B'] = { name = 'cave bear', gold = 15 },
}

function onKill(e)
  local beast = bounties[e.subject]
  if beast == nil then
    return
  end
  local gold = beast.gold
  if e.round <= 2 then
    gold = gold * 2
  end
  party.addGold(gold)
  message.show(string.format("Maren's bounty: %d gold for the %s.", gold, beast.name))
  -- The first bounty adds the journal entry, through its flag (quest.json).
  if not flag.isSet('sample:flag/hunted') then
    flag.set('sample:flag/hunted')
  end
end
