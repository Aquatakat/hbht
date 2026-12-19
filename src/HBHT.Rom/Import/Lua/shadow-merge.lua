-- The Shadow merges with Alaron: what he gains from it.
--
-- A trigger on battle.ending calls merge() on the battle's last tick, when a battle with the Shadow in it is
-- interrupted while the party carries the Horn of Kynon. The battle is played out by then, so a member may be
-- raised, and its combatants are still there, so the Shadow can be read.
--
-- The trigger's lua op declares what this touches: it reads the Shadow, and writes Alaron and the flag.
-- Stats, skills and spells need no declaring, so a skill or spell that a mod adds is found by walking them.

local SHADOW = 'aidyn:entity/0x0226'
local ALARON = 'aidyn:entity/0x023F'
local MERGED = 'aidyn:flag/566' -- closes every battle with the Shadow, and has its cinematic play after this one

-- He gains these whatever the Shadow is like.
local STATS = {
  { id = 'aidyn:stat/4', by = 6 },  -- Strength
  { id = 'aidyn:stat/0', by = 3 },  -- Intelligence
  { id = 'aidyn:stat/1', by = 3 },  -- Willpower
  { id = 'aidyn:stat/3', by = 3 },  -- Endurance
  { id = 'aidyn:stat/5', by = 10 }, -- Stamina
}
local PROTECTION = 5

-- Where the Shadow is the better, he catches up with it. Where it isn't, he still gains two levels.
local function gain(its, his)
  if its > his then
    return its - his
  end
  return 2
end

function merge(event)
  for _, stat in ipairs(STATS) do
    character.raiseStat(ALARON, stat.id, stat.by)
  end
  character.raiseProtection(ALARON, PROTECTION)

  -- Every skill the Shadow has any of as it stands, weapon skills and the shield among them, by their base levels.
  for _, skill in ipairs(character.skills(SHADOW)) do
    local his = character.baseSkill(ALARON, skill) -- nil for one he can never learn
    if his and character.skill(SHADOW, skill) > 0 then
      character.raiseSkill(ALARON, skill, gain(character.baseSkill(SHADOW, skill), his))
    end
  end

  -- Every spell it knows. One he doesn't is at level 0, so raising it teaches him it at the Shadow's level.
  for _, spell in ipairs(character.spells(SHADOW)) do
    character.raiseSpell(ALARON, spell, gain(character.spell(SHADOW, spell), character.spell(ALARON, spell)))
  end

  flag.set(MERGED)
end
