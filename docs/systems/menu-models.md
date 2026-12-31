# What each kind of menu knows

What a menu can show. A row's values come after what the element with `rows` calls a row: in one with `"as": "choice"`, `choice.text`.

## `Conversation`

| Name | | |
| --- | --- | --- |
| `line` | text | What's said. It's still there while the choices are up alone, for a menu that shows both |
| `speaking` | flag | Whether the line is up. It isn't while the player chooses an answer to a line that showed alone first |
| `speaker.name` | text | Who is shown: whoever says the line, or the player while the choices are up alone. The player's is the name they gave him |
| `speaker.portrait` | picture | Their portrait, or none |
| `choices` | list, with a cursor | The choices that are up: none while a line shows alone before them |
| `choices`: `text` | text | What the choice says |
| `choices`: `number` | number | Its place, from 1 |

## `TrekHud`

| Name | | |
| --- | --- | --- |
| `raised` | flag | Whether the party's portraits are up and the minimap whole. B raises and lowers them, and walking lowers them |
| `outdoors` | flag | Whether the player is under an open sky, where there's a compass |
| `sky` | flag | Whether the sun and the moon can be told, which they can't in a cave |
| `minimap` | flag | Whether there's a piece of the minimap for where the player is |
| `heading` | measure | Which way the camera looks, in degrees clockwise from north. **Moving**, as are the next four |
| `heading.north` | measure | How far north it looks: 1 is north, 0 east or west, and -1 south |
| `heading.east` | measure | The same for east |
| `heading.south` | measure | The same for south |
| `heading.west` | measure | The same for west |
| `time.hour` | measure | The hour of the day, from 0 to 24, in thirtieths, which are the sundial's degrees. **Moving** |
| `time` | text | The time of day, as `06:30` |
| `date` | text | The half of the season it is, as the World tab has it |
| `moon.phase` | choice | `New`, `Crescent`, `Quarter` or `Full` |
| `moon.waxing` | flag | Whether a crescent or a quarter is on its way to full |
| `moon.picture` | picture | The game's picture of it |
| `gold` | number | The party's |
| `party` | list | Its four places, those with no one in them too |
| `party`: `there` | flag | Whether there's someone in it. If not, the rest is empty or 0 |
| `party`: `name` | text | Their name |
| `party`: `portrait` | picture | Their portrait, or none |
| `party`: `health` | measure | How much of their health they have, from 0 to 1 |
| `party`: `health.now` | number | Their hit points |
| `party`: `health.most` | number | The most they can have |
| `party`: `dead` | flag | Whether they're dead |
| `party`: `number` | number | Which place it is, from 1 |

A **measure** needn't be whole, and no text shows one. A **choice** is one of a few names, which `is` goes by. There's no name for where the player is, as the game shows none. What it has is changed all over the game, so `TrekHudModel` looks it over each time it's asked for its `Version`, which allocates nothing, and counts the time and the date only once a menu has shown them.

## `Popup`

A message, what a trap did, or a question, over the world, the pause menu, a shop or the loot, training, the title or the short pause.

| Name | | |
| --- | --- | --- |
| `text` | text | What it says or asks |
| `lines` | number | How many lines that has, before any is too long for its room |
| `room` | number | The widest the game wants the text to be, in pixels of the original's screen: 150 for most messages and the pause menu's questions, 155 for what must be taken, 160 for how many to sell, 180 for a question over the world, and 4,096 for as wide as it is |
| `damage` | flag | Whether it says what a trap did, with a line for each it hurt |
| `about` | choice | What it's about: `Trap`, what one did; `Making`, how making or healing went; `MustTake`; `Question`, one in the pause menu; `Warning`, one that says first what an answer would lose; `Save`, the save screens'; `Amount`, how many to sell or drop; or `Anything` (`PopupAbout`) |
| `choices` | list, with a cursor | The answers to a question, none in a message |
| `choices`: `text` | text | What the answer says |
| `choices`: `number` | number | Its place, from 1 |

## `Theatre`

The System tab's Theater page ([cinematics](cinematics.md#the-theatre)), in its one list, `films`, with a cursor.

| Name | | |
| --- | --- | --- |
| `films`: `text` | text | What it's called, with the space the DB ends a title with, or 16 dashes for one that hasn't been seen |
| `films`: `seen` | flag | Whether it has been seen, so that it can be watched |
| `films`: `number` | number | Its place, from 1 |

A new kind of menu needs a member of `MenuKind`, its model in `MenuModels`, an `IMenuModel` that fills it, situations to [show it in](menus.md#seen-in-the-editor), something plain for a new one to begin with (`MenuBeginnings`), and a menu in the base plugin that `aidyn:game/0` names. `MenuRules` then refuses a game without one.

## `Pause`

| Name | | |
| --- | --- | --- |
| `shown` | flag | Whether the menu itself is there: once the world has darkened, until it has gone and the world brightens |
| `tab` | choice | Which tab is open or being gone to: `System`, `Party` or `World` |
| `tab.position` | measure | Where the tabs are: 0 is on System, 1 on Party and 2 on World, and 0.5 is halfway from System to Party. Moving |
| `tabs.system` | flag | Whether there's a System tab |
| `tabs.party` | flag | Whether there's a Party tab, which loot, a shop, training and what a battle came to are as well |
| `tabs.world` | flag | Whether there's a World tab, which there isn't in a battle |
| `tabs.alone` | flag | Whether the tab that's open is the only one |
| `frame.position` | measure | `tab.position`, or 1 where there's a tab alone, for what goes round them. Moving |
| `dark` | measure | How far the world behind has darkened, from 0 to 1. Moving |
| `journal` | measure | How far the journal has come up over the rest, from 0 to 1. Moving |

Its transitions are `opening_system`, `opening_party`, `opening_world` and `opening_alone`, by the tab it opens on, or `opening` for those that it hasn't; and `closing_` the same. They're [the core's](menus.md#the-pause-menu).

## `System`

The System tab's list, in the pause menu, a battle, the title and the short pause. All of the tab's kinds say `where` they're up.

| Name | | |
| --- | --- | --- |
| `where` | choice | Where it's up: Trek or Battle, on the pause menu's paper; Title, on the title screen; or ShortPause, over a cinematic, a cut-scene, a conversation or a battle that's going on |
| `page` | choice | What's up: List, the list itself; or one of the menus over it, which are Options, Saves, Rename and Theatre |
| `version` | text | Which release of HBHT it is, on the title. Empty anywhere else |
| `veil` | measure | How far the tab has faded into its paper as it's beside the one that's open, from 0 to 1. The pause menu's own menu says how far that is. Moving |
| `items` | list, with a cursor | What there is to choose |
| `items`: `item` | choice | Which it is |
| `items`: `text` | text | What it's called |
| `items`: `number` | number | Which it is, from 1 |

## `Options`

The options' pages. The rows are the engine's (`OptionsMenu`), and `setting` says which each is, whatever it's called.

| Name | | |
| --- | --- | --- |
| `where` | choice | Where it's up: Trek or Battle, on the pause menu's paper; Title, on the title screen; or ShortPause, over a cinematic, a cut-scene, a conversation or a battle that's going on |
| `page` | choice | Which page is up: Main, the first, which has the way to the others; Audio, Video, Enhancements, Controls or Mods, which has [the settings of mods' own](menus.md#a-players-switches) |
| `message` | text | What a change to the controls came to, for a while after it. Empty the rest of the time |
| `hint` | text | What clears the control that the cursor is on. Empty on anything else, and while one waits for a button |
| `rows` | list, with a cursor | The page's rows |
| `rows`: `setting` | choice | Which option it is, whatever it's called. All that's bound to a button is Control, and every setting of a mod's is ModSetting |
| `rows`: `kind` | choice | What sort of row it is: Volume; Choice, one of a few; Link, the way to something; Binding, a control's buttons; or Command, something that's done at once |
| `rows`: `text` | text | What it's called |
| `rows`: `value` | text | What it's set to, or which buttons a control has. For the one that waits for a button, that it does, and for how long |
| `rows`: `values` | text | All that it can be set to, each on a line of its own |
| `rows`: `share` | measure | How loud a volume is, from 0 to 1 |
| `rows`: `heading` | text | What it and those after it are for, on the first of them. Empty on the rest |
| `rows`: `heading.next` | text | The heading of the row after it, for a menu that has headings at the foot of the row before |
| `rows`: `gap` | flag | Whether it's the last of its sort, so that the row after it is set off from it |
| `rows`: `waiting` | flag | Whether it's a control that's waiting for a button |
| `rows`: `number` | number | Which it is, from 1 |

## `Saves`

The save and load screens. What's shown is `save.name` and so on, and `saves` has the same of every one, so a menu can be a list or a grid of them. A save's picture is a file of the player's with an ID of the engine's, `hbht:image/save_…`, which the model finds the file of (`IMenuModel.FileOf`). One is read as it comes in sight, one each time the menu's drawn, and all but the last 16 to go out of it are let go of (`MenuPictures`), so a list of hundreds opens at once.

| Name | | |
| --- | --- | --- |
| `where` | choice | Where it's up: Trek or Battle, on the pause menu's paper; Title, on the title screen; or ShortPause, over a cinematic, a cut-scene, a conversation or a battle that's going on |
| `saving` | flag | Whether it's to save the game. If not, it's to load one |
| `count` | number | How many there are, a new one still to be made among them |
| `slot` | number | Which is shown, from 1, or 0 with none |
| `turned` | number | How far the player has turned through them since the screen came up: more for each one on, and less for each back. A game that's saved or deleted leaves it, so what slides by it doesn't then |
| `before` | flag | Whether there's one before the one that's shown |
| `after` | flag | Whether there's one after it |
| `asking` | flag | Whether there's a question over it |
| `save.there` | flag | Whether it's a save. If not, it's a new one still to be made, as the save screen has first, and has a name and no more |
| `save.name` | text | The name of whoever leads the party, or what the save is called |
| `save.hours` | text | How long it was played for: Hours: 18:04:28 |
| `save.picture` | picture | Its picture of the game as it was saved, or none |
| `save.portrait.1` | picture | The portrait of number 1 of its party, or none |
| `save.portrait.2` | picture | The portrait of number 2 of its party, or none |
| `save.portrait.3` | picture | The portrait of number 3 of its party, or none |
| `save.portrait.4` | picture | The portrait of number 4 of its party, or none |
| `saves` | list, with a cursor | Every save, the newest first. The cursor is on the one that's shown, which is what the actions are for |
| `saves`: `there` | flag | Whether it's a save. If not, it's a new one still to be made, as the save screen has first, and has a name and no more |
| `saves`: `name` | text | The name of whoever leads the party, or what the save is called |
| `saves`: `hours` | text | How long it was played for: Hours: 18:04:28 |
| `saves`: `picture` | picture | Its picture of the game as it was saved, or none |
| `saves`: `portrait.1` | picture | The portrait of number 1 of its party, or none |
| `saves`: `portrait.2` | picture | The portrait of number 2 of its party, or none |
| `saves`: `portrait.3` | picture | The portrait of number 3 of its party, or none |
| `saves`: `portrait.4` | picture | The portrait of number 4 of its party, or none |
| `saves`: `number` | number | Which it is, from 1 |
| `actions` | list, with a cursor | What can be done with the one that's shown |
| `actions`: `action` | choice | Which it is |
| `actions`: `text` | text | What it's called |
| `actions`: `number` | number | Which it is, from 1 |

## `Naming`

The name entry. **How many keys are in a row is `nameColumns` of `aidyn:game/0`,** 13 unless it's said, which up and down go by. A menu is told where that puts each key, so a mod that lays them out in another shape changes the number and its menu together.

| Name | | |
| --- | --- | --- |
| `where` | choice | Where it's up: Trek or Battle, on the pause menu's paper; Title, on the title screen; or ShortPause, over a cinematic, a cut-scene, a conversation or a battle that's going on |
| `name` | text | The name as it stands, with the letter that the cursor is on at its end |
| `most` | number | The most letters it can have |
| `pulse` | measure | From 0 to 1 and back, over and over, for what's to brighten and darken with the letter that's being chosen. Moving |
| `letters` | list, with a cursor | The name's letters, and where the next goes. The cursor is on the one being chosen. Pointing at one does nothing |
| `letters`: `text` | text | The letter, or nothing where the next goes |
| `letters`: `there` | flag | Whether there's one yet |
| `letters`: `space` | flag | Whether it's a space, which no text by itself has any width for |
| `letters`: `number` | number | Which it is, from 1 |
| `keys` | list, with a cursor | The keys to choose from |
| `keys`: `text` | text | What it writes, or for the last three the sign that the font has for what they do |
| `keys`: `does` | choice | What it does: Letter, writes what it says; RubOut, rubs out the last; Cancel, leaves the name as it was; and Ok, takes it |
| `keys`: `row` | number | Which row it's in, from 0, as up and down go. The game record's nameColumns says how many are in one |
| `keys`: `column` | number | How far along its row it is, from 0 |
| `keys`: `number` | number | Which it is, from 1 |

## `Title`

The title screen, but for the cards before it.

| Name | | |
| --- | --- | --- |
| `logo` | measure | How much of the logo there is, from 0 to 1, as it comes and as the menu comes in its place. Moving |
| `press_start` | flag | Whether Press Start is on, as it goes on and off until the menu comes up |
| `menu` | flag | Whether the menu is up |

## `ShortPause`

What's round the System tab's list over a cinematic, a cut-scene, a conversation or a battle that's going on.

| Name | | |
| --- | --- | --- |
| `dark` | measure | How far the world behind it has darkened, from 0 to 1. Moving |
| `here` | measure | How much of its menu there is: 1, and on to 0 as it goes. Moving |

## `Party`

The pause menu's Party tab. It, and the three windows that take its place, know [what they share](#what-the-party-tabs-windows-share) besides.

| Name | | |
| --- | --- | --- |
| `list` | choice | Which list is open |
| `list.number` | number | A number that goes up as the next list opens, and down as the one before does, for a change that slides to know which way to go |
| `items` | list, with a cursor | What the party wears, the member shown's first, and what it carries |
| `spells` | list, with a cursor | The spells the member knows |
| `skills` | list, with a cursor | The skills the member has |
| `stats` | list, with a cursor | The member's stats, but for the level |
| `experience` | list | The member's experience, in three lines: what there is to spend, all of it, and what the next level needs |

## `Barter`

Loot, and a shop, which are one window in the game.

| Name | | |
| --- | --- | --- |
| `shop` | flag | Whether it's a shop, and not what was found |
| `using` | choice | Which list the cursor works in: Pile, the loot or the shop's stock, or Items, the party's |
| `summary` | text | The line under the pile, in the game's words: the gold that was found, or in a shop what the chosen row costs or brings |
| `found` | number | The gold that was found, or 0 in a shop |
| `price` | number | What the chosen row costs or brings in a shop, or 0 |
| `pile` | list, with a cursor | What was found, or what the shop sells |
| `items` | list, with a cursor | What the party wears and carries |

## `Training`

A trainer.

| Name | | |
| --- | --- | --- |
| `list` | choice | Which lists are open: Skills or Spells |
| `list.number` | number | A number that goes up as the next list opens, and down as the one before does, for a change that slides to know which way to go |
| `cost.experience` | text | What the row costs in experience, in the game's words |
| `cost.remaining` | text | What the member has to spend |
| `cost.gold` | text | What it costs in gold, or a space from a trainer who asks for none |
| `taught.skills` | list, with a cursor | The skills the trainer teaches |
| `taught.spells` | list, with a cursor | The spells the trainer teaches |
| `skills` | list, with a cursor | The member's own, whose cursor is on the one that the trainer's is on |
| `spells` | list, with a cursor | The member's own, whose cursor is on the one that the trainer's is on |

## `Spoils`

What a battle came to, before its loot.

| Name | | |
| --- | --- | --- |
| `list` | choice | Which list is open: Spells, Skills or Stats |
| `list.number` | number | A number that goes up as the next list opens, and down as the one before does, for a change that slides to know which way to go |
| `earned` | text | What experience each member earned, in the game's words |
| `cost.experience` | text | What the row costs in experience, in the game's words |
| `cost.remaining` | text | What the member has to spend |
| `levelled` | list | Those who gained a level |
| `levelled`: `text` | text | That they did, in the game's words |
| `spells` | list, with a cursor | The spells the member knows |
| `skills` | list, with a cursor | The skills the member has |
| `stats` | list, with a cursor | The member's stats, but for the level |
| `experience` | list | The member's experience, in three lines: what there is to spend, all of it, and what the next level needs |

## `Details`

What comes up over any of those as C-down is held, on the row the cursor is on. What it says is [the core's](pause-menu.md#the-party-tab).

| Name | | |
| --- | --- | --- |
| `name` | text | The name of what they're about, or nothing for a skill or a stat |
| `icon` | picture | Its icon, or none |
| `lines` | list | What there is to say of it, line by line |
| `needs` | list | What a spell or a scroll needs: a rank of Wizard, and a reagent |
| `totals` | list | What the member's armor and shield come to together, and what they would with this one |

## `Crafting`

What a skill can do or make, over the Party tab.

| Name | | |
| --- | --- | --- |
| `title` | text | What it's for: the skill's action |
| `task` | choice | What its rows are: Potions and Armor, recipes; Actions, what the skill can do; Members, whom to do it to; and Stats, which of theirs to restore |
| `rows` | list, with a cursor | What there is to choose from |
| `rows`: `text` | text | What it's called |
| `rows`: `icon` | picture | The icon of what a recipe makes, or none |
| `rows`: `portrait` | picture | A member's portrait, or none |
| `rows`: `health` | text | A member's health, in the game's words, or nothing |
| `rows`: `number` | number | Which it is, from 1 |

## `Hint`

A few words of help over any of those, as at the first potion.

| Name | | |
| --- | --- | --- |
| `text` | text | What it says |

## What the Party tab's windows share

| Name | | |
| --- | --- | --- |
| `member.name` | text | Their name |
| `member.portrait` | picture | Their portrait, or none |
| `member.number` | number | Which place in the party they're in, from 1 |
| `member.aspect` | picture | Their aspect's icon, the sun's or the moon's |
| `member.school` | picture | Their school of magic's icon, or none |
| `member.level` | number | Their level |
| `member.health` | measure | How much of their health they have, from 0 to 1 |
| `member.health.now` | number | Their hit points |
| `member.health.most` | number | The most hit points they can have |
| `member.dead` | flag | Whether they're dead |
| `member.worn.weapon` | picture | What they wear there, or none, and so for `gloves`, `ring1`, `helmet`, `amulet`, `cloak`, `armor`, `belt`, `boots`, `shield`, `wand`, `ring2`, `scroll1`, `scroll2` and `scroll3` |
| `member.worn.weapon.name` | text | What that's called, or nothing |
| `member.changes` | number | How many times their numbers have changed over: to another member's, or as a potion, an item, a skill or training may have changed them. It's for a change to go by, as the numbers may come out the same |
| `member.worn.weapon.changes` | number | How many times that slot has changed so that it shows: as something was put on or taken off, or for a member who wears something there where the last wore nothing, or the other way round |
| `gold` | number | The party's gold |
| `battle` | flag | Whether a battle is paused |
| `mouse` | flag | Whether the mouse is being used, with nothing up over the window, so that there's a use for arrows to click |
| `veil` | measure | How far the tab has faded into its paper as it's beside the one that's open, from 0 to 1. The pause menu's own menu says how far that is. Moving |
| `window.opacity` | measure | How solid what's in the window is, from 0 to 1, which only what a battle came to and the loot after it are ever less than 1: one goes and the other comes, with the member shown staying. Moving |
| `about.name` | text | The name of what the row that the cursor is on is for, or nothing for a skill or a stat |
| `about.icon` | picture | Its icon, or none |
| `party` | list | The party's members, in their places |
| `party`: `name` | text | Their name |
| `party`: `portrait` | picture | Their portrait, or none |
| `party`: `number` | number | Which place in the party they're in, from 1 |
| `party`: `aspect` | picture | Their aspect's icon, the sun's or the moon's |
| `party`: `school` | picture | Their school of magic's icon, or none |
| `party`: `level` | number | Their level |
| `party`: `health` | measure | How much of their health they have, from 0 to 1 |
| `party`: `health.now` | number | Their hit points |
| `party`: `health.most` | number | The most hit points they can have |
| `party`: `dead` | flag | Whether they're dead |
| `party`: `worn.weapon` | picture | What they wear in the weapon slot, or none |
| `party`: `worn.weapon.name` | text | What that's called, or nothing |
| `party`: `place` | number | How far round the party from the member shown they are: 0 is that member |
| `about.lines` | list | What there is to say of it, line by line |
| `about.needs` | list | What a spell or a scroll needs: a rank of Wizard, and a reagent |
| `about.totals` | list | What the member's armor and shield come to together, and what they would with this one |
| `items`, `pile`: `name` | text | What it's called |
| `items`, `pile`: `icon` | picture | Its icon |
| `items`, `pile`: `count` | number | How many there are, or 0 for a shop's stock, which never runs out |
| `items`, `pile`: `wearer` | picture | The portrait of whoever wears it, or none |
| `items`, `pile`: `wearer.name` | text | Their name, or nothing |
| `items`, `pile`: `price` | number | In a shop, what one costs or brings. Otherwise 0 |
| `items`, `pile`: `number` | number | Which row it is, from 1 |
| `spells`, `taught.spells`: `name` | text | The spell's name |
| `spells`, `taught.spells`: `icon` | picture | Its icon |
| `spells`, `taught.spells`: `rank` | number | Their rank of it |
| `spells`, `taught.spells`: `aspect` | picture | The icon of the aspect that whoever it's cast on needs, or none |
| `spells`, `taught.spells`: `school` | picture | Its school's icon |
| `spells`, `taught.spells`: `number` | number | Which row it is, from 1 |
| `skills`, `taught.skills`, `stats`: `name` | text | Its name |
| `skills`, `taught.skills`: `icon` | picture | A skill's icon. The weapons' and the shield's have none |
| `skills`, `taught.skills`, `stats`: `value` | number | What it is by itself |
| `skills`, `taught.skills`, `stats`: `change` | number | How much gear and spells add to it, below 0 for how much they take |
| `skills`, `taught.skills`, `stats`: `raised` | flag | Whether they add to it |
| `skills`, `taught.skills`, `stats`: `lowered` | flag | Whether they take from it |
| `skills`, `taught.skills`, `stats`: `number` | number | Which row it is, from 1 |
| `experience`: `label` | text | What the line is about |
| `experience`: `value` | text | How much, or the game's word for the last level |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `text` | text | What it says, at the left |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `wraps` | flag | Whether that's a description, which goes on under itself |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `indented` | flag | Whether it's about the line above, and so is set in |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `icon` | picture | A small picture after what it says, of the reagent a spell takes, or none |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `subject` | text | What that's of, or nothing |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `value` | text | The number or the word at the right, or nothing |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `total` | text | What that would be with the armor or the shield on, or nothing |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `raised` | flag | Whether that's more than it is now |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `lowered` | flag | Whether it's less |
| `about.lines`, `about.needs`, `about.totals`, `lines`, `needs`, `totals`: `aspect` | picture | The icon of an aspect at the right, or none |

## `World`

The pause menu's [World tab](pause-menu.md#the-world-tab).

| Name | | |
| --- | --- | --- |
| `open` | flag | Whether the tab is the one that's open, or being gone to. While it isn't, some of it may still be in sight at the side, and none of its choices is the one chosen |
| `settled` | flag | Whether the tabs have come to a stop at this one. It stays so until they've stopped at another, for something to come in once the player is here |
| `veil` | measure | How far the tab has faded into its paper as it's beside the one that's open, from 0 to 1. The pause menu's own menu says how far that is. Moving |
| `season` | text | The half of the season it is: LATE EARTH SEASON |
| `day` | number | The day of that half, from 1 to 28 |
| `day.row` | number | Which row of the calendar the day is in, from 0 to 4 |
| `day.column` | number | Which column it's in, from 0 to 6. The calendar's first day is in column 3 |
| `day.square` | number | Which square that is, counted along the rows from 0 to 34, for a picture whose squares aren't quite even |
| `moon.phase` | choice | The moon's phase: `New`, `Crescent`, `Quarter` or `Full` |
| `moon.waxing` | flag | Whether a crescent or a quarter is on its way to full |
| `moon.picture` | picture | The game's picture of the moon as it is |
| `here` | flag | Whether the party is somewhere that's on the map: under the open sky in its country |
| `here.x` | number | Where the left of the picture that marks them goes, as a piece's x |
| `here.y` | number | Where its top goes |
| `here.picture` | picture | The picture that marks them, a ring, as the map's record has it |
| `pieces` | list | The pieces of the map that the party has found, in the order they're drawn. Each is placed on a picture 320 by 240, which the World tab's page is |
| `pieces`: `picture` | picture | Its picture |
| `pieces`: `x` | number | How far across that its left is |
| `pieces`: `y` | number | How far down it its top is |
| `towns` | list | The names of the towns with their dots, found or not, placed as the pieces are |
| `towns`: `picture` | picture | Its picture |
| `towns`: `x` | number | How far across that its left is |
| `towns`: `y` | number | How far down it its top is |
| `places` | list, with a cursor | What there is to choose: Camp, and then the Journal |
| `places`: `what` | choice | Which it is: Camp or Journal |
| `places`: `text` | text | What it's called |
| `places`: `number` | number | Which it is, from 1 |

## `Journal`

| Name | | |
| --- | --- | --- |
| `reading.text` | text | The entry that the cursor is on, for a page that shows one at a time. Empty with none |
| `reading.new` | flag | Whether it's the newest |
| `reading.number` | number | Which it is, from 1, or 0 with none |
| `none` | text | What's said while there are none, and otherwise nothing |
| `entries` | list, with a cursor | The journal's entries, in the order they came. The cursor starts on the newest, or the last |
| `entries`: `text` | text | What it says |
| `entries`: `new` | flag | Whether it's the newest, which hasn't been read before |
| `entries`: `number` | number | Which it is, from 1 |

## `Backdrop`

A book's page, a sign's that's a picture, or the [help menu's](ui.md#books-and-the-help-menu).

| Name | | |
| --- | --- | --- |
| `text` | text | What the page says |
| `picture` | picture | The picture under it, by its backdrop's record |
| `color` | color | The colour of the text |
| `pulse.from` | color | The colour that the cursor's choice pulses from |
| `pulse.to` | color | The colour it pulses toward |
| `shadow` | color | The colour of the shadow under the text, or none for no shadow |
| `shadow.x` | number | How far right of the text that is, or 0 |
| `shadow.y` | number | How far below it, or 0 |
| `narrow` | flag | Whether the picture leaves the text less room at its right |
| `help` | flag | Whether it's the help menu, where B goes back a page |
| `choices` | list, with a cursor | What can be chosen on the page, or none, where A goes on |
| `choices`: `text` | text | What the choice says |
| `choices`: `number` | number | Which it is, from 1 |

## `Battle`

The battle screen ([ui](ui.md#the-battle-screen)), as it stands on the tick that's drawn, which under Start Early isn't the battle's own. What the game doesn't tell the player is called `hidden`.

| Name | | |
| --- | --- | --- |
| `line` | text | The last line of the battle's log |
| `speaking` | flag | Whether there's anyone beside the line, which there isn't before the first turn |
| `speaker.name` | text | The name of whoever is beside the line: whose turn it is, or whom the line is about |
| `speaker.portrait` | picture | Their portrait, or none for someone without one |
| `aiming` | choice | What the player is aiming: Nothing; Attack, a skill or a potion too; Throw, which a bow is as well; Spell; or Area, a spell's |
| `targets` | number | How many are aimed at |
| `target.name` | text | The name of the first of them, or nothing |
| `target.portrait` | picture | Their portrait, or none |
| `target.health` | measure | How much of their health they have, from 0 to 1 |
| `hidden.next.name` | text | Whose turn is next in this round, or nothing at its end, as the next round's order isn't drawn yet. The game doesn't tell the player |
| `hidden.next.portrait` | picture | Their portrait, or none. The game doesn't tell the player |
| `radar` | flag | Whether there's anyone on the radar |
| `radar.aiming` | flag | Whether a spell, its area or a throw is being aimed, when the game dims everyone it wouldn't take |
| `party` | list | The party's places, and under them one for each who fights beside the party and isn't in it |
| `party`: `key` | number | Which portrait it is, the same all through the battle, wherever it goes |
| `party`: `there` | flag | Whether there's someone in the place. If not, the rest is empty or 0 |
| `party`: `name` | text | Their name |
| `party`: `portrait` | picture | Their portrait, or none for someone without one |
| `party`: `number` | number | Which place it is, from 1 |
| `party`: `reserve` | flag | Whether it's one of the reserves' places. An enemy who has fallen goes to one as a reserve takes theirs |
| `party`: `guest` | flag | Whether it's a place for someone who's in neither the party nor the enemies, as whoever is summoned is |
| `party`: `hostile` | flag | Whether they fight against the party, which someone summoned by an enemy does |
| `party`: `fighting` | flag | Whether they're in the fight: not waiting to come in, dead or fled |
| `party`: `turn` | flag | Whether it's their turn |
| `party`: `health` | measure | How much of their health they have, from 0 to 1 |
| `party`: `down` | flag | Whether they're dead or have fled |
| `party`: `down.for` | measure | How many ticks ago that was, or 0. There are 60 in a second. **Moving** |
| `party`: `fled` | flag | Whether they have fled |
| `party`: `fleeing` | flag | Whether they're on their way out |
| `party`: `mark` | choice | What marks them: Nothing; Fleeing, for one who has fled too; CanAttack and CanCast, whom an attack or a spell that's aimed could be at; Attacked and Cast, whom it's at. It's the last of these that's so |
| `party`: `health.now` | number | Their hit points, or 0 once they're out of the fight |
| `party`: `health.most` | number | The most hit points they can have |
| `party`: `effects` | text | The spells and potions working on them, by name, with commas between |
| `enemies` | list | The enemies' places: four for those on the field, and then the reserves' |
| `enemies`: `key` | number | The same, of an enemy |
| `enemies`: `there` | flag | The same, of an enemy |
| `enemies`: `name` | text | The same, of an enemy |
| `enemies`: `portrait` | picture | The same, of an enemy |
| `enemies`: `number` | number | The same, of an enemy |
| `enemies`: `reserve` | flag | The same, of an enemy |
| `enemies`: `guest` | flag | The same, of an enemy |
| `enemies`: `hostile` | flag | The same, of an enemy |
| `enemies`: `fighting` | flag | The same, of an enemy |
| `enemies`: `turn` | flag | The same, of an enemy |
| `enemies`: `health` | measure | The same, of an enemy |
| `enemies`: `down` | flag | The same, of an enemy |
| `enemies`: `down.for` | measure | The same, of an enemy. **Moving** |
| `enemies`: `fled` | flag | The same, of an enemy |
| `enemies`: `fleeing` | flag | The same, of an enemy |
| `enemies`: `mark` | choice | The same, of an enemy |
| `enemies`: `health.known` | flag | Whether Sense Aura has told the player their hit points in this battle |
| `enemies`: `hidden.health.now` | number | Their hit points, or 0 once they're out of the fight. The game doesn't tell the player, but for how much of it is left |
| `enemies`: `hidden.health.most` | number | The most hit points they can have. The game doesn't tell the player, but by Sense Aura |
| `enemies`: `hidden.effects` | text | The spells and potions working on them, by name, with commas between. The game doesn't tell the player |
| `bodies` | list | Everyone on the radar |
| `bodies`: `key` | number | Which body it is, the same for as long as it's there |
| `bodies`: `side` | choice | Whose it is: Middle, whoever the radar is about; Party; or Others |
| `bodies`: `aimed` | choice | What a spell or a throw that's aimed makes of them: Unaimed, with none; Passed, for one it wouldn't take; or Taken |
| `bodies`: `bearing` | measure | Which way they are from the middle, in degrees clockwise from the way the camera looks, from -180 to 180. **Moving** |
| `bodies`: `distance` | measure | How far they are from the middle. A step is about 1, and the original's radar goes to 40. **Moving** |

The fighters' lists go by `key`, so that a portrait whose place changes goes there: a reserve who takes a fallen one's, and the fallen one to the reserve's. A radar's bodies do too. `BattleModel` compares what each frame says with the last, and only a difference counts as a change: the bearings, the distances and `down.for` never do.

## `BattleMenu`

What C-down or C-up holds up ([ui](ui.md#the-held-menus)).

| Name | | |
| --- | --- | --- |
| `items` | flag | Whether it's the one with potions and items' spells, and not the one with skills and spells |
| `rows` | list, with a cursor | What there is to choose from. With nothing, a popup says so and this menu isn't there |
| `rows`: `text` | text | Its name |
| `rows`: `picture` | picture | Its picture, or none |
| `rows`: `kind` | choice | What it is: Skill, Spell, Potion or ItemSpell, one that an item casts |
| `rows`: `number` | number | Which it is, from 1 |

## `Custom`

What any [menu of a mod's own](menus.md#a-menu-of-a-mods-own) knows without declaring it, which is what the trek HUD has that means the same anywhere, by the same names, and besides that what it declares.

| Name | | |
| --- | --- | --- |
| `outdoors` | flag | Whether the player is under an open sky |
| `sky` | flag | Whether the sun and the moon can be told, which they can't in a cave |
| `time.hour` | measure | The hour of the day, from 0 to 24. **Moving** |
| `time` | text | The time of day, as `06:30` |
| `date` | text | The half of the season it is |
| `moon.phase` | choice | `New`, `Crescent`, `Quarter` or `Full` |
| `moon.waxing` | flag | Whether a crescent or a quarter is on its way to full |
| `moon.picture` | picture | The game's picture of it |
| `gold` | number | The party's |
| `focus` | text | The name of the list that the stick moves in, of those it declares with a cursor |
| `party` | list | Its four places, those with no one in them too |
| `party`: `there` | flag | Whether there's someone in it |
| `party`: `name` | text | Their name |
| `party`: `portrait` | picture | Their portrait, or none |
| `party`: `health` | measure | How much of their health they have, from 0 to 1 |
| `party`: `health.now` | number | Their hit points |
| `party`: `health.most` | number | The most they can have |
| `party`: `dead` | flag | Whether they're dead |
| `party`: `number` | number | Which place it is, from 1 |

## `Part`

What it's told, by its `parameters` ([parts](menus.md#parts)), and nothing else.

**Every list has** `<list>.above` and `<list>.below` besides, flags for whether [it has scrolled](menus.md#a-list-that-scrolls) past rows that way, and every row of one with a cursor has `chosen`, whether that's on it. No model says those.

A list whose model names a `Key` has rows that are known by it wherever they are, such as a member's by who they are. Then what's directly in a row, with a `glide`, [goes from the row's old place in the list](menus.md#what-moves-without-laying-out) to its new one. The Party tab's `party` has one, so its portraits change places, and a battle's three have.

## What a menu asks for

A menu never writes to the core. An element's `press` names one of the commands its model declares (`MenuCommandInfo`), and a click on it asks for that, by what's drawn last there (`MenuRun.PressAt`).

| Kind | Commands |
| --- | --- |
| `Conversation` | `accept` |
| `Popup` | `accept`, `back` |
| `Theatre` | `accept`, `back` |
| `System` | `accept`, `back`, `tab.previous`, `tab.next` |
| `Options` | `accept`, `back`, `choose` (a row), `step` and `volume` (a share) |
| `Saves` | `accept`, `back`, `previous`, `next`, `show` (a row) |
| `Naming` | `accept`, `back` |
| `Title` | `accept` |
| `Party`, `Training`, `Spoils` | `accept`, `back`, `member` of a row of `party`, `list.next`, `list.previous`, `tab.next`, `tab.previous` |
| `Barter` | `accept`, `back`, `member`, `tab.next`, `tab.previous`, `appraise` |
| `Crafting`, `Hint` | `accept`, `back` |
| `BattleMenu` | `accept`, which is letting go of the button that holds it up |
| `World` | `accept`, `back`, and `tab.previous` and `tab.next` for the tab at either side |
| `Journal` | `accept`, `back`, and `read`, which takes an entry and puts the cursor on it |
| `Backdrop` | `accept`, `back` |
| `Custom` | `close`, and the menu's own [`commands`](menus.md#its-commands) |

A command takes nothing, a `Row` of a list, or a `Share`: how far across the element within its padding the press was, in thousandths. An element in a list's row has the cursor go to that row before it asks. `GameSession.Ask` takes what's asked, and does it only while the kind of menu is up and would take the player's buttons: whatever a mod's menu shows, it can't have the game do what a controller couldn't then. A tape has [what was asked](recordings.md), never where.

A click on no element with a `press` is on the row under it, or in a menu with no rows is A, as it always was.
