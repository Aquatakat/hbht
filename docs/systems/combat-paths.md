# Combat: the enhanced AI's paths

The options' **Battle AI** (Original, Enhanced) says whose rules the enemies play a [battle](combat.md) by, and Sholeh. Under Original they're [1.0's](combat-ai.md), to the tick and the draw. Under Enhanced they [decide by minds of their own](combat-minds.md), and get there by a path finder of the port's own: over the ground a body can really stand on, round the bodies really there, along a curve. 1.0's plans over a grid of 1-unit cells that knows neither, and about a quarter of its walks stop short of where they were going, [stuck](combat-ai.md#stuck-and-resting-for-no-visible-reason).

An enemy that always gets there acts far more often: in fights the AI played both sides of, the turns only rested through fell from 42% to 7%, with about 10% walked and then rested through under either. 1.0's balance leans on those rests, so the minds hold back by choice. Enhanced is still somewhat harder, so it isn't in the Enhanced preset, and Original is what a new player gets.

## The setting

`Settings.BattleAi`, through `SessionSettings` (so in a session's tape) to `Battle.AiMode`, and `--battle-ai enhanced` for a run. It's read as each of the AI's turns begins: changed in a battle, it takes effect at the next turn, and a walk that has begun ends as it began.

## The floor

`ArenaFloor` is an arena's ground as points 0.25 apart, each with the topmost ground's height (`ModernRules.Ground`) and how far the nearest wall is, up to 4. A wall is any face that isn't ground between 0.3 and 1.5 over the floor there, from either side. Triangles a body passes through are left out; ones only sight passes through count. A point is worked out when first asked for, and an arena's floor is kept for as long as the program runs, shared by every battle on the same collision.

It reads the arena's collision, not its grid. I11's grid, 12 × 48, lies mostly outside its ground, so there 1.0's AI never walks at all and the enhanced one does.

## The ways

`ArenaPaths` finds a `Way`, a list of points and whether it arrives, for a `Walker`: where it stands, its collision sphere's radius (what walls stop) and its scaled one (what bodies do), the bodies about it, and if the caller likes, what a unit of ground costs beyond its length as a function of place.

- `To` goes to a place, or the nearest to it that can be stood on and got to. `ToReach` goes to within a distance of a target with no wall between, near a side if one's given. `Reaches` gives every place within a circle with its cost, and `WayTo` the way to one.
- The search is A\* over the points. Its way is pulled straight wherever that costs no more, then bent: each point moves again and again to where the way turns least sharply, while the walker still fits. So it swings out before what it passes, as a person does who sees it coming.
- It keeps 0.1 clear of everything, and would rather keep 0.6. A walker that starts closer than that, as one beside whom it just fought does, may leave by where the room grows.
- With no way there, it's the way to the nearest place there is one to. It gives up on ways 40 longer than twice the straight.
- It draws on no random stream, and the same question has the same answer.

A plan takes about a quarter of a millisecond in a battle. One to somewhere that can't be reached searches everything that can, tens of milliseconds the first time in an arena.

## The walk

`Battle.Paths.cs` takes over from `Act` and `WalkPath` once a goal is chosen: a mind's, or for those without one a style's (`WalkOrAct`).

- **Who's in the way** (`WalkerFor`): everyone on the field where their body is; where one still running out its last step or stepping back from a blow's lunge will be (`ActorMotion.RootLeft`); and the cell of one whose body isn't there, so a friend's chosen end is kept for it.
- **Where to:** a mind's place; or within reach of an opponent the style chose, 0.3 inside it, on the side it chose; else the place.
- **The leg** (`Leg`) is the way as far as the field holds the body, a sphere about where the turn began ([combat](combat.md#a-turn)), and to an aura's edge. It then acts if anything's in reach, as 1.0's does after its leg.
- **The body** runs through the leg's points. An enhanced walk (`Body.KeepsToPath`) always steers at its next point, where 1.0's steers only while it comes nearer, and passes one it has run by. It gives up after 60 ticks with no progress, over 1.0's 30, and the battle's stuck timer doesn't count.
- **The rules' place** is the leg's end from the start, on the grid too, as 1.0's is. Target sets, spells and footprints read it as ever.
- **A fidget** is dropped as the walk begins; 1.0's body stands through it until the walk is given up.
- **One whose actor has no run walks** (the two Dryads, which 1.0's never move). One with neither gait, or no field, acts where it stands.
- **A flight** goes to the flee point 1.0's picks and leaves by 1.0's rules ([combat-ai](combat-ai.md#fleeing)). In arenas 12 and 13, whose flee point is off the grid, it leaves at once as 1.0's does. M11's third can't be walked to, so it goes as near as it can.

`BattlePathsTests` plays the AI against itself in all 15 arenas, with small, middling and the widest bodies, under both movements, and holds Original to fights recorded before there was another. `ArenaPathsTests` has the made-up ground.

## Traps

- **A body can fall out of the world** under the original's movement, whichever AI: a sphere exactly over a seam between two of the floor's triangles is on neither. A long run of battles has a few, each on its arena's middle line (M15's, M19's).
- **M11 has a sharp rock** whose corner can fling a body back about 1.5 units under the original's movement. It's the one walk the finder planned well that was seen to fail.
- `Way` is measured from where the body is, `Combatant.Cell` is where it will be. A caller planning mid-turn wants the first.
- `ArenaPaths` holds one search at a time, so a `Reachable` keeps its own copy of what it found; two threads can't share a finder. They can share a floor.
- `HBHT_ENHANCED_AI=1` has `StartEarlyTests` play every fight by the enhanced AI. The composer's rules hold; tests that pin one fight's shots or cuts don't.
