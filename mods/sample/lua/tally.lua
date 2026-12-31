-- The tally's own Lua (records/tally.json). It isn't a handler: it runs for as long as the menu's up, keeps what it has from one
-- call to the next, and can only read what the menu could show and set the menu's own values.

-- A flag's name in a menu is its ID with "flag." before it and no "flag/" in it.
local beasts = { 'rat', 'tomb_rat', 'bat', 'wolf', 'dire_wolf', 'boar', 'giant_boar', 'bear', 'cave_bear' }

function tick()
  local count = 0
  for _, beast in ipairs(beasts) do
    if menu.get('flag.sample:bagged_' .. beast) then
      count = count + 1
    end
  end
  menu.set('count', count)
end
