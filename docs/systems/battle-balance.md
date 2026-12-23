# Battle balance

`hbht-cli battle` plays the game's fights over and over headless and says how hard they are: who wins, the damage each way, and what the enemies' turns come to. It's for changing how the enemies play ([combat-ai](combat-ai.md)) without changing how hard the game is, so it can play the same fights under two variants of the settings and say how the second differs. It isn't part of `dotnet test`.

The difficulty rests on more than numbers. An enemy that can't find a way, sticks on a body or has nobody in reach does nothing with its turn, and that's a reprieve the player gets. So the tool counts those turns, and says why each came to nothing.

The code is in `src/HBHT.Core/Balance`, the command in `src/HBHT.Cli/BattleReport.cs`, and the tests are `BattleBalanceTests` and `EstimateTests`.

## Running it

```
hbht-cli battle fights                         the fights, once: about ten minutes
hbht-cli battle balance --seeds 40             the whole set by both policies
hbht-cli battle balance --variant original --variant smoother --out out/battle-balance/smoother
```

`fights` writes the set to `out/battle-balance/fights`, and `balance` reads it from there (`--fights` names another). The set comes out of the ROM's data, so it stays in the gitignored `out/`. `balance` prints its report, and with `--out` writes `report.txt`, `results.json` (every number by group and by fight) and `battles.csv` (a line a battle). `--only <text>` takes the fights whose names have the text, `--party` one policy, and `--first-seed` seeds an earlier run didn't have. It uses all the machine's threads but four (`--threads`).

A battle is played by its fight, seed, policy and variant alone, so a run gives the same numbers on any number of threads. A seed gives a fight the same arena, enemies and places under every variant and policy.

## The fights

`battle fights` plays [the bot](playthrough.md) from a new game to the ending and keeps every battle it's cued, with the save as it was cued (`FightCollector`, in `met.json`): 187 real encounters, where they happen, with the party as it had grown. `battle choose <dir>` does the rest, and can be run again by itself (`FightChooser`):

1. **What the bot never met.** For each kind of enemy it didn't fight, an encounter of the base data that has it is added, with the party from the bot's nearest fight on that map set.
2. **A party that can win.** Each fight is tried eight times by both policies. The bot walks into places a player would come back to, and hardly trains, so a fight nobody won is tried again with the party the bot had later, up to the run's last. The fight says whose party it has (`partyOf`) and takes that party's stage.
3. **Left out**, each with its reason in `fights.json`: the Goblin Ambush and the Shadow's battle, which the story means to be lost or no blow can win; a fight no party of the bot's ever won (the dryads at Overworld H12/1, Lugash, the Firelord, the Marquis, the hellhounds at P23/2 and Pochanargat); the same encounter met again; and the rest, for being like others that are in.
4. **60 are taken**, 20 each from the early, middle and late game (thirds of the run), one at a time, each the one that adds the most of what the set has least of: kinds of enemies, AI styles, how many come, ambushes, and fights that can go either way.

Every AI style an encounter uses is in. No encounter uses 7 (`ArcherCaster`).

The party starts a fight rested, since how hurt the bot came says more about the bot; `--as-cued` leaves it as it was.

## Who plays the party

Two policies (`PartyPolicies`), neither of which knows what plays the enemies. A conclusion that holds under one alone depends on the player.

- **`ai`**: the original's AI, as the bot hands it the party. It fails to act as the enemies do.
- **`player`** (`SensibleParty`): a simple player, by the stick and the presses a player has. It finds real ways round (`FieldPaths`), strikes the weakest it can get to, casts a damaging spell that should do more than its weapon, drinks when it's badly hurt, heals an ally in reach, and otherwise closes in. It doesn't flee, hold back for the others, place an area, throw a flask or change weapons, so it's no expert: it comes at a crowd in ones and twos.

## What it measures

`TurnRecorder` listens to a battle through `IBattleWatch` (`Battle.Watch`), which is told as turns begin, pass and end, what the AI met, and who acts on whom. It's only told, and nothing listens in play. A battle watched plays to the tick as one unwatched, with every random stream the same after it, which a test holds.

- **A fight's:** wins, stalemates (nobody's hit points change for three minutes, or half an hour goes by, as the bot's), the damage taken and dealt, as shares of the party's hit points as it began and of the enemies' who came, members downed, rounds and turns. Stamina is hit points, so what an act costs its own user isn't damage.
- **An enemy's turn:** it attacked, cast at the party or its own, changed weapons, fled, walked only, rested, or was held. **Idle** is walked only or rested.
- **Why an idle turn was** (`IdleReason`), the first thing that went wrong: no path, its first step blocked, its walk cut short by a body or a slope or where its field ends, its walk given up, or nothing in reach where it ended.
- **Avoidable:** whether a real search over the grid, within its field, found a cell to strike or cast from as the turn began (`FieldPaths.CouldAct`). It's how many of the idle turns proper pathing would take away.
- **Runs** of idle turns by one enemy, and **targets**: how often it struck the nearest, the weakest or the last to hurt it, where it had a choice.

Fights count alike, so a group's number is the mean of its fights' means, and its error is the seeds' alone, the fights being the ones wanted (`Estimate`). Turns' shares are over all the turns, with the battle as what's drawn, since a battle's turns go together. A long fight therefore weighs more in the turns' table than in the fights', whose idle share is the mean of each battle's.

## Variants

`Variants` names the settings a run can play under, each a `SessionSettings`. A battle takes what it plays by from them in `Battle.Play`, as a session's does. **Another enemy AI** is a setting on `SessionSettings`, a line in `Battle.Play` and a line in `Variants` (with its name in `BattleReport.Usage`), and what it does on purpose with a turn is a `TurnNote` of its own that `TurnRecorder.Why` reads. The enhanced AI's are its [held turns](combat-minds.md#held-turns), each an `IdleReason`, and `OutOfReach`, a walk toward someone it couldn't have got at that turn.

A comparison is of the same fights and seeds, the second less the first. Playing the same seed takes away little of the noise, since the battles part at the first draw that differs.

## A battle told

```
hbht-cli battle tell 013 --seed 1 --party player
```

plays one battle of a fight and prints it turn by turn (`BattleTale`): the log's lines, and for each combatant with a mind what it knew, its wits, might and resolve with what has moved it, its best plans with what each is worth and asks, what it chose, and how that went. It's for judging whether a player could tell why an enemy did what it did, so read the quoted lines and the places first and the numbers after. A chosen strike or cast with no "acts on" or "casts" after it is one the battle didn't allow.

## Seeds

Over the whole set by one policy, a change of 5 points in the win rate takes about 10 seeds a fight to be seen four times in five, and one of 5% in the damage taken about 25, so the 40 a run takes unless told are enough. A stage is a third of the fights and needs three times as many, about 75. `balance` works both out for each run from its own spread. It prints many differences, and one in twenty clears its 95% interval by chance, so a lone star among them says little.

60 fights by both policies for 40 seeds are 4,800 battles, a minute and a half to three on 16 threads.

## What the original's AI does

From 100 seeds of every fight under Original movement, which the enhanced AI is tuned against; `ai`'s number first, then `player`'s.

- **A quarter of the enemies' turns are idle** (27%, 23%), and with weapon swaps and holds a third or a quarter do nothing to anyone. In the mean fight it's a fifth (21%, 22%).
- **Half of that is bad pathing.** Of the idle turns, 47% and 44% had a cell in reach to act from: 13% and 10% of all turns. An AI that only pathed well would act in about a fifth and a seventh more of its turns than now. The rest are the field's size: nobody could be got at that turn.
- **Why:** nothing free in the greedy path's way (30%, 18%), the field ending short (22%, 27%), the walk given up against a body (19%, 19%), and arriving to find nothing in reach (16%, 17%). Nearly all of the last were avoidable, and few of the first two.
- **It's the dull and the large who idle.** The brutes (style 0) idle in 36% and 40% of turns and mostly can't help it; the melee casters in 30% and 20%, two in three avoidable; the archers in 19% and 16%, nearly all avoidable, and they spend a fifth of their turns more changing weapons. Shooters under Intelligence 15, the skirmishing casters and the archer bosses hardly idle. By Intelligence it's a third under 15, and a quarter to a sixth from 20.
- **It comes in long runs.** 37% and 27% of the idle turns are in runs of six or more by the same enemy: one stuck out of the fight, more than all of them pausing now and then.
- **A crowd idles more than one alone:** 13% and 10% for a lone enemy, 30% and 25% where there are five or more, reserves included.
- **They go for the nearest** (76%, 73%, where 30% would be chance), and the weakest and the last to hurt them somewhat more than chance (43%, and 52–53%), much of which is that the nearest is often both.

**Smoother movement** hardly changes the balance: about one point fewer idle turns, and over the set neither the wins nor the damage by more than 2%.

## Where the enhanced AI stands

The aim is to be near enough the original's that the game needn't be rebalanced: wins within 5 points, damage taken within a tenth, fights' length within a seventh. [Its levers](combat-minds.md#the-levers) are global, with none for a monster or an encounter, and what a player can read in an enemy comes before the last point. Enhanced less Original, from 40 seeds (from 1001) that it wasn't tuned on:

| | `ai`: wins | taken | rounds | `player`: wins | taken | rounds |
| --- | --- | --- | --- | --- | --- | --- |
| all | −7 | +18% | +3% | −1 | −1% | −12% |
| early | −3 | +10% | −1% | 0 | +5% | +8% |
| middle | −7 | +17% | −12% | 0 | 0% | −6% |
| late | −12 | +29% | +17% | −3 | −4% | −26% |

- **Under `player` it's there**, but for the late game's fights being shorter: the wraiths and wyverns that stalemate under Original (J18/12) no longer do.
- **Under `ai` it's harder, and more so the later.** The party there is the original's AI, which wards, casts and stands about while its enemies are stuck too; Enhanced's enemies aren't. The gap is a few fights', the middle one being 2 points of damage worse: the two elementals at 9/D01 (won 90%, now none; and none for 47% by `player`), the bandit bosses at J18/10, Sheridan. None of the levers tried closed it.
- **The two gryphons on the boat** (`087`) are far harder: `player` won all of 40 and now 42%, taking 90% of the party's life for 22%; `ai` stalemated them all without a blow either way, and now loses them all. The original's gryphons mostly can't get at anybody there. None of the levers tried brought it near without spoiling the rest.
- **The two Dracoverns at Q19/3** (`046`) are too, under both: won 68% to 18% by `player`. The original's reach nobody in three turns of four. Both fights stay hard, the user's call: the story builds the gryphons up as a hard fight, and nobody has to pass the Dracoverns.
- **By style**, casters fall short of the original's harm under `player` (the wraiths and the skirmishing casters, by a fifth to a quarter), and the few clever, skirmishing and boss archers' fights are harder under both.

`202` (Chaos Isle's E01) can't be met in play, since no ground the player reaches is near it. Both variants play it alike, so it only dilutes a total.

## Limits

- **The arenas' grids stop short.** The original sizes a battle's grid by the collision's extent but counts its cells from the chunk's corner, not the collision's (`ArenaGrid.Init`), so an arena whose collision starts in from its corner loses that much on the far sides. I11 (terrain 18) has all 40 of its spawns off the grid and no free cell on it: two AIs only stalemate there, where a player walks over. Of the other 27 arenas, C11, E01 and E03 have three spawns off it, K01 and K03 four, and seven more one or two. The AI finds no path to or from off the grid, and `Avoidable` says none is there, so an AI with real paths needs a grid of its own or the bodies' walking.
- **Avoidable** goes by cells, not bodies. In a member's turn that began with nobody in reach, a cell it named was walked to and acted from 19 times in 20. A caster's spells are tried from every seventh cell, so it may miss a cell.
- **The party** has the bot's builds and equipment, and neither policy plays as well as a person. `player` wins less than `ai` in the late game, by coming at crowds in ones and twos and casting less. The win rates compare variants, and aren't what a player meets.
- **Fights the bot's party never wins** aren't in, so the hardest of the game is underweight.
- **One fight can fill the turns' table:** Overworld J18/12's wraiths and wyverns stalemate under `player` and are a quarter of its enemy turns.
- **The runner** has no session: no triggers after the battle, and no camera or drawing, which the rules don't read. Over all 187 of the bot's fights, as cued and by `ai`, it wins 65.2% ± 0.6, and the bot won 65.2% of them in its sessions.
