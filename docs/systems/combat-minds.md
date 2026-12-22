# Combat: how the enhanced AI thinks

Under the Enhanced [Battle AI](combat-paths.md#the-setting) an enemy decides its turn by a mind of the port's own. It notices what was done, weighs what it could do, and does what it dares. The original's AI acts whenever it can and rests by accident ([combat-ai](combat-ai.md#stuck-and-resting-for-no-visible-reason)); its rests are a reprieve the balance leans on. Enhanced enemies always find a way ([combat-paths](combat-paths.md)), so they hold back by choice instead, for a reason that can be seen, and that the player can bring about.

Morale and flight stay the original's ([combat-ai](combat-ai.md#morale)). Sholeh plays by a mind too. Not so the bot's own party (`EnemyAI.KeepsToOriginal`), and one sent after someone as it joined (`battle.seek`, the Shadow), which goes by the styles over Enhanced's ways. Nothing here runs under Original, but for the deeds being kept, which draw on nothing.

## The turn

`Battle.Think` (`Battle.Minds.cs`) has a `MindScene` made, `Mind.Decide` choose a `Plan` from it, the walk set off, and `Carry` do the rest where the walk ends. A strike or a cast goes through the battle's own target sets and `CanAttack`, so a mind can't do what the rules don't allow; if someone has come between, it takes whoever else it can.

1. **Notice.** What has been done since its last turn moves its resolve ([below](#resolve)).
2. **Weigh.** For every foe, the best place to strike or shoot from among all it can reach (`Paths.Reaches`); for every spell it can cast, whom or where to cast it; the other weapon; and if none of those, the way toward someone.
3. **Dare.** Every plan asks something of its resolve. It does the best plan it dares. If that isn't the best, it has to be worth at least 0.4 of it; else it holds back. Where it may not hold back ([the guards](#the-guards)), it does what it dares or its best.

Plans are weighed in **lives**: the share of all the target's hit points a blow should take, by its chance, plus 0.35 for felling them. To that come how it's drawn to the target (`Pull`), the harm the place lays it open to (as far as its wits go), the walk, and a spell's cost.

## What it knows

A mind is handed a `MindScene` and nothing else, which is what keeps it honest: there's no way from it to a party member's sheet. It holds the mind's own sheet, everyone else as `Seen` (where they stand and face, what's in their hand, how hurt they look to an eighth, whether they're held or at grips), and `Knowledge`. Its own chance to hit and its blows are reckoned against a copy of itself, until it has seen how they land on that target.

`Deeds` is the battle's memory: who did what to whom, with what harm, from how far, and who was within sight and 10 cells of it. `Knowledge` is one combatant's share of it:

- **dull** (`Temper.Dull`): what was done to it and by it;
- **between**: also what it was near enough to see;
- **clever** (`Temper.Clever`): all that its side has seen.

So a caster is nobody special until they cast; an archer's reach is unknown until they shoot; and a ward against a school is worth casting only once someone has cast from it. A life's size is learned from how far a bar fell for the number that showed. When a reserve takes a fallen one's slot, what's known of the fallen is dropped.

`BattleMindsTests` holds it: a party with every spell and a full pack gets the same decisions to the last digit as one with none, until it uses them.

## Temper

Two numbers from the sheet (`Temper.Of`): **wits**, from base Intelligence between the levers `dull` and `clever`, and **might**, from Strength and hit points. With what's in its hand and what it can cast they make the kinds, none of which the code names:

| Kind | What it does |
| --- | --- |
| Bull (strong, dull) | Goes for whoever's nearest or last hurt it, however many there are; hardly thinks of danger; hesitates between two. |
| Captain, duellist (strong, clever) | Picks whoever matters: a healer, a caster it has seen cast, one who's nearly down, a back that's turned. Won't walk into several at once. |
| Pest (weak, dull) | Joins in where a friend already has someone busy; alone or hurt it shrinks back. A walk unsettles its blow. |
| Archer | Shoots from where it's safe, rather not into its friends' fight nor after a long walk; else takes a place for the next shot. Takes its blade at grips, if it has one. |
| Caster, dull | Casts at the nearest, and tires itself. |
| Caster, clever | Places a blast to catch the most foes and no friends, keeps out of reach, wards against what it has seen, and draws breath between harmful spells. |

`MindTests` puts each in a made-up spot.

## Resolve

An enemy's resolve (`Mind.Steady`) is what its morale gives, a little for might, what it has lost and won (`Heart`), and who's beside it. A boss has 0.4 more, and the fearless lose none. What moves it is what a player can do:

- a blow, by the share of its life it took;
- a friend felled in its sight, or its leader wherever it is;
- the first great spell it sees: one that catches several, or takes a third of a life;
- a friend near, up to three, the leader counting twice; or being left alone after having had company;
- a blow of its own that lands, and twice that for felling someone.

Half of what it has lost comes back each turn that nobody hurts it.

A plan **asks** for resolve by the harm it lays the mind open to by the end of the round (`Open`): who could get at it there, by what it knows of their blows. The clever ask more of themselves for it than the dull, the weak more than the strong. A shot, a cast and a weak one's blow ask more after a walk; a blow at someone its friends are round already asks more, a shot into them twice that; and a harmful spell asks more on the turn after another. Someone at grips asks nothing of itself to fight on, but a cast there asks as ever.

## Held turns

A turn held back by choice has a reason (`HeldReason`). Each is told by where the body goes, whom it looks at, and one line in the log:

| Reason | When | What it does | The line |
| --- | --- | --- | --- |
| `Shaken` | its resolve is under what it came with, by hurt or loss | gives a little ground, facing them | shrinks back |
| `Wary` | the odds are bad | stops at the edge of their reach, and sidles | hangs back warily |
| `NoRoom` | its friends are round whoever it's after | waits a step behind them | waits for an opening |
| `Dithers` | dull, and drawn to two alike | looks from one to the other | hesitates |
| `Regroups` | far from its friends | goes back toward them, never nearer a foe | falls back to regroup |
| `Bides` | an archer or caster with no shot it dares | goes where it means to shoot from, or out of the way | watches and waits |

- **The words** are the port's own, since the original has no such turns, and are data: the AI record's `mind.lines`, with `{name}` for its name. They're written as the turn begins, over "begins action", and there's one a turn.
- **The body** stands a second once it's there, turning to each thing it looks at. Regrouping and waiting for an opening, an actor that has a talking or gesturing animation plays it, for a second and a half at most. The attack requests (7 to 10) aren't used: Start Early reads them as beats.
- **Under Start Early** a turn with nothing to strike lets the next begin at once, and its line was gone in a tick or two. A line of `LineKind.Held` therefore stands for `StartEarlyPacing.LineLeast` (45 drawn ticks) against another turn's beginning, or another held turn's line, which waits. Anything that happens takes the box at once, and the line it cut short comes back. The player's turn ends all that, as the box then shows the battle's own line (`BattleComposer`, `StartEarlyTests.ATurnHeldBackIsToldAndSoonOver`).

### The guards

- No more than `mostHeld` (2) turns running by one enemy.
- Never by someone at grips, nor cornered: with nowhere to give ground to, it fights.
- Never by all of a side in one round. The last able one acts, so one alone never holds back.
- One hurt from afar who can't answer ends its turn out of the shooter's sight, or goes for them.
- A boss has more resolve, and a plan asks about a third of it that it asks of another, so it seldom holds back.

`BattleMindsTests` counts them all over 48 real battles.

## The levers

`MindRules`, the AI record's optional `mind`. The base plugin has none and gets the defaults in code, so the importer writes nothing for it. A mod gives one creature its own by an AI record of its own, or changes everyone's by patching `aidyn:ai/0`. They're global on purpose: there's no number for a monster or an encounter.

What each does is on the record. For tuning:

- `resolve` and `exposure` set how often enemies hold back, and past a quarter of the turns idle hardly move the damage: those who hold back are the ones who'd have done least.
- `unsteady`, `crowd` and `spent` move the damage more, since they take away the good turns: long charges, ganging up and shooting into it, and a spell every turn.
- `caution`, `blur` and `torn` change how it looks more than how hard it is.

`hbht-cli battle balance` measures them and `hbht-cli battle tell` shows them at work ([battle-balance](battle-balance.md#a-battle-told)).

## Traps

- **A mind's chance is its own stream**, seeded from the combat stream at the first decision (`_whims`), so a tape replays and nothing it weighs moves the battle's draws.
- **What a mind thinks it can do and what the battle allows must agree.** A blow's line and a bow's is the grid's (`WalkClear`) or failing that sight's, as a spell's is; but a spell's leaves out its own body while a weapon's doesn't: the cells a wide body takes up can stand in its own blow's way, and then a friend beyond the target does too, as `HasSight`'s line runs on past its ends. Where it stands, the mind asks `CanAttack` itself. `battle tell` shows a disagreement as a plan with nothing after it.
- `Combatant.Cell` runs ahead of the body on a walk; the scene goes by bodies.
- A decision takes 0.4 ms at the middle and 1.1 at the 95th percentile over the balance set's fights, and up to about 14 with a wide body in the open.
