# Menus as records (roadmap, Moddable menus)

A menu is a record: what's in it, where, and how large. The game's own are records too, in the base plugin, so a mod changes one as it changes anything else. The conversation box, trek's HUD, every popup and the Theatre are the first, and the rest follow a screen at a time ([roadmap](../roadmap.md#moddable-menus)); until then they're views of their own ([ui](ui.md), [pause menu](pause-menu.md)). [Making a mod](../modding.md#menus) has the format for a mod's author.

| Part | Where | What it does |
| --- | --- | --- |
| The records | `HBHT.Plugins`: `MenuRecord`, `MenuElement`, `MenuStyleRecord`, `MenuLookRecord` | The format, its merging and its checks (`MenuRules`) |
| The styles there are | `HBHT.Core/Menus`: `MenuStyles`, `PickedMenuStyle` | What the options list, and which style answers to one that isn't there |
| The models | `HBHT.Plugins`: `MenuModels` | What each kind of menu can show, by name, declared once |
| The core's state | `HBHT.Core`: for a conversation, `DialogueBox`; for the HUD, `TrekHud`; for a popup, an `IPopup`: `TrekPopup` or `MenuPopup`; for the Theatre, `TheatreMenu` | What's true: the page, what's up of it, the cursor; whether the portraits are up; whether a popup takes presses yet. No place, size, colour or fade |
| A model filled | `HBHT.Core/Menus`: `IMenuModel`, `ConversationModel`, `TrekHudModel`, `PopupModel`, `TheatreModel` | The state by the models' names, and the ticks it came up and changed at |
| The running part | `HBHT.Core/Menus`: `MenuRun`, over `MenuPlan` and `MenuLayout`, with `MenuMover` and `MenuMinimap` | Lays the menu out, fades and pulses it, moves what moves, and says what's under a point. No Godot in it |
| The view | `HBHT.Views`: `MenuView` | Draws any menu's pieces, in the game and the editor |
| Their order | `HBHT.Views`: `UiLayers` | [Which is over which](#the-order-theyre-drawn-in), whatever screens they're on |

**A menu asks and never writes.** It reads its model. A press goes to the game as it does with no menu at all, and a pointer says which row it's on, which the session puts the cursor on ([ui](ui.md#input)). So nothing of a menu is in a save or a tape, a tape replays the same under any mod's menu, and a conversation can be got through whatever its menu shows: A is the core's. A menu that draws no list has nothing to aim at, so a click anywhere on it is A.

## The records

**A menu**, such as `aidyn:menu/conversation`, has its `kind`, which says what model it shows; its `resolution`; `fadeIn` and `fadeOut` in ticks; its `styles`; and its `elements`. `aidyn:game/0`'s `menus` names the one that's used for each kind.

**`resolution`** is `Lines`, drawn in as many lines as its [style](#styles) is tall and scaled up by the player's filter, or `Native`, drawn at the window's own pixels ([ui](ui.md#a-native-screen)). The layout is the same either way, in whole units of the menu's own.

**`elements`** is one flat map by name, each naming its `parent`, rather than a tree. So two mods can patch one menu: a map's objects merge by their fields ([plugins](plugins.md)), and only the same field of the same element conflicts, as `elements.box.y`. `null` takes an element out.

| Fields | |
| --- | --- |
| `parent`, `order` | The element it's in, or the screen, and its place among those in there: by `order`, then by name |
| `at`, `pivot`, `x`, `y` | Where it is |
| `width`, `height`, `minWidth`, `maxWidth`, `minHeight`, `maxHeight` | How large |
| `stack`, `gap`, `align` | Puts what's in it side by side or one under another |
| `padding`, `margin` | Room inside its edges and outside them, by side |
| `rows`, `scroll` | Has what's in it drawn once for each row of a list, and has [the list scroll](#a-list-that-scrolls) in the room there is |
| `press` | [What a click on it asks the game for](#what-a-menu-asks-for) |
| `change` | Has what it showed go as [something else comes](#a-change) |
| `visible`, `opacity`, `clip` | Whether it's there, how solid it is, and whether it cuts off what's in it |
| `shift`, `orbit`, `glide`, `ease` | [Moves it](#what-moves-without-laying-out), with what's in it, from where it's laid out |
| `look`, `image`, `text`, `wrap`, `ellipsis`, `textAlign` | What it shows |
| `scale`, `turn`, `tint` | How its own `image` is drawn: so many times its size, turned about its middle in degrees clockwise, and times a colour, how solid it is too |
| `map` | Has it show [the minimap](#the-minimap) |

There's no type of element: any can have a box, a picture, the minimap, a text and others in it, drawn in that order.

### The order they're drawn in

What trek draws over the world has one order: the HUD, the battle screen, the popup that's leaving, the one that's up, the conversation box, and then the scene's fade. `UiLayers` keeps it. They share one screen, at the menus' lines, while they can. A menu that's native, or whose height isn't that many lines, is on a screen of its own, and what comes after it and shares is on another, over that. A screen that isn't the shared one isn't drawn while nothing of it shows (`UiScreen.IsResting`). So with the game's own menus there's one screen, and a mod's native popup is over the HUD and under the box whatever those are.

#### Over the views that aren't records

The pause menu, the title, the short pause and the editor's windows are views of their own still, and `MenusOver` (Views) puts the menus that are records over one: its pages, such as the Theatre's, and the popups over those. All of the old view goes in one holder, the first layer, and `MenusOver` lies over them all on the view's own screen, draws nothing, and has the mouse first while a menu of its is up, whichever screen that is on. It says what comes of that through `UiPointer`: `Point` for a row, `Accept` for A, and `Ask` for [a command](#what-a-menu-asks-for). The wheel over a question steps its cursor, as its answers don't scroll.

### Styles

A **`menustyle`** is what the player picks in the options' [Menu Style](pause-menu.md#options): a size, another layout, other colours, or whatever menus make of it. The game's are `aidyn:menustyle/original`, `smaller` and `smallest`.

| Fields | |
| --- | --- |
| `name`, `order` | What the player reads, and its place in the list. Those with no `order` come last, by ID |
| `lines` | How large it is, as the lines of a screen at that size: 240, 360, 480. The views that aren't records yet are drawn at it, and so are the credits, and it's what styles are matched by |
| `looks` | Looks that take the place of others, by ID, in every menu while it's picked. One can give way to another in its turn |

A menu's **`styles`** has an entry by style, at least one: its `height`, how many units tall its screen is, which for a `Lines` menu is its lines, and its `root`, the element on the screen itself that's shown with all that's in it. So each style can have a layout of its own, or several can share one, as the conversation box's three do.

- **Which of a menu's is shown** (`MenuStyles.In`): the picked style's, or the first of the menu's with the same `lines`, or the nearest by `lines`, larger or smaller, and of two as near the one with fewer. First is by `order`, then ID. The picked style's `looks` are used whichever it is.
- **The options list what does something** (`MenuStyles.For`): the styles that a menu in use names, and those with `looks`. While there are views that aren't records, those count as naming the game's three. With one style left the row isn't shown.
- **A setting keeps the style's `lines` beside its ID** (`PickedMenuStyle`), so one whose mod is gone is matched in the same way, and is back when the mod is. An older `settings.json` has `uiLines`, which is the game's style of that size.
- **There's one list,** so three palettes at three sizes would be nine styles. The user accepts that: the three sizes are there because the game's art was drawn for a small television, and a mod's own menus needn't have them.
- **A change of style lays a menu out again at once** (`MenuView.Restyle`), and it goes on fading and pulsing from where it was. Nothing of a style is in a save, and all that's on a tape is its lines, for the credits.

### Units

**Everything in a menu and its looks is in the menu's own units,** of which its screen is `height` tall: places, sizes, gaps, borders, feathers and corners. A native menu 1,080 tall can put a line a pixel wide on a 1080p screen, where one of 240 has units of four and a half.

**What's brought into it is as large on the screen as it would be in the game's own menus of that style.** A font, a picture with no `width` or `height`, and the cuts of a nine-slice are measured in pixels of a screen of the style's `lines`, and there are `height` / `lines` of the menu's units to one (`MenuRun.Scale`). So a 40-pixel portrait, a sixth of a screen of 240 lines, is 180 units of 1,080.

- **A look's `size`** is its text's in the menu's units, for a font made from a font file. It takes the place of the font's own `outline.size`, and its lines' height and what fills in for it are larger or smaller by as much.
- **A text is measured at the size it's drawn** (`FontFace.At`): each letter's width, the lines' height and the gap are rounded to whole units by themselves. So on a taller menu a line may break at another word than on one of 240. A word's letters are spread over the room it takes, as [an outline's](ui.md#a-native-screen) are.
- **At a scale of 1, which the game's own three are,** nothing is measured or drawn any differently.

### Looks

A `menulook` is how a box, a picture and a text look: the text's `font`, `size` and `color`, and a `shadow` under its letters, in a colour and so far off (`x` and `y`, 1 of each unless it says), as solid as the text is; what's different in the row the cursor is on (`chosen`: a `color`, and a `pulse` toward another `color` and back, in so many `ticks`); a `box` drawn from numbers or `slices` of a picture ([ui](ui.md#boxes)), not both; and `picture`, the `corners`, `feather`, `ramp` and `tint` of the element's own `image`, with either. A look's `tint` and the element's multiply, so a mod can recolour a picture whose colour goes by the hour. An element doesn't take the look of what it's in. `BoxStyle`, `NineSlice` and `PictureStyle` are in `HBHT.Plugins`, and what the code draws uses the same ones.

**A box's feather goes out past its edge, and a picture's goes in from it,** as there's nothing of a picture past its edge. So a picture's place and size are what the menu says whatever its look is, and what fades is its own border. Without a `picture` an image is drawn as the game's are, to the edges.

### Buttons in a text

`{button.use}` in a text is the button for that control now: the first it's bound to on what the player last used, the keyboard with its mouse or a controller. The controls are the Controls page's ([pause menu](pause-menu.md#controls)), the same in every kind of menu, and `MenuButtonNames.Actions` lists them, which a test holds to `GameControls`. One with nothing bound there is what it's called, as plain words. `camera` is what turns it by itself, as the stick that walks turns it only with Camera Hold.

- **A button is a letter of its word** (`TextInset`): it's measured, wraps, is cut short and is lined up as one, with its middle on the letters'. One that's taller than the letters has the text's lines as much further apart, so a text with buttons is a little taller than one without.
- **A look says how they're drawn,** in its `buttons`. Without that each is its name in a small box, a line of the text's colour. `cap` is a look for the box and the name, which gives way to a style's as any does; `height` is in the menu's units; `colors` are for some names, and `pictures` take the place of the box, by the button's own name: `pad.a`, `mouse.left`, `key.e`, `key.wasd` (`Binding.ButtonOf`). A name no controller or mouse has is refused; a key's can't be checked.
- **It's laid out again** as the device or a binding changes, and only a menu that has a button in it (`ButtonPrompts.Version`). The device is the runtime's to say (`Game.TrackDevice`): a button, a stick past half way, a key, or the mouse moved by 4 pixels at once. It's no part of the rules, of a save or of a tape.
- The base's menus have none, as 1.0's don't.

### Values

A text names what it shows in braces, `{speaker.name}`. There's no way to write a brace that isn't one. What a name stands for is put in as it is and not looked through again. A picture is an ID, or `{ "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" }`. There are no expressions.

**`visible`** goes by whether there's any of something: a flag that's on, or a text, picture, number or list that isn't empty, 0 or none. With `is`, a number, one of the names a value may be, or a list of either, it goes by whether it's one of those, and for a list of the model's, whether it has that many rows: `{ "bind": "party", "is": [2, 3, 4] }`.

**A number, a size or a colour goes by a number with `stops`:** `{ "bind": "time.hour", "stops": [[5, 0.3], [7, 0.6]] }`. Each stop is at a number and says what the property is there, with an even way between two, and past the ends it stays. A flag is 0 or 1. A size's stops are all pixels or all shares. A number with no `stops` is the value as it is. `MenuValue<T>` is the one shape for a property that can be bound (`MenuBinding` works one out).

**Some values move.** The way the camera looks and the hour are different at every frame, so a menu isn't laid out again for them (`MenuValueInfo.IsMoving`): the model's `Version` doesn't go up, and they're asked for as the menu is drawn (`IMenuModel.Moving`). So only what's worked out then can go by one: `opacity`, `tint`, `shift`, `orbit` and `turn`. Those go by any other number too, and so do `x`, `y`, `width`, `height` and their least and most.

In the form and on the command line a bound value is typed on one line, `{speaker.portrait} or aidyn:image/0x0125` and `{raised} 0: 42; 1: -14`, and a size as `120`, `50%`, `content` or `fill`.

## Models

What a menu can show. A row's values come after what the element with `rows` calls a row: in one with `"as": "choice"`, `choice.text`.

### `Conversation`

| Name | | |
| --- | --- | --- |
| `line` | text | What's said. It's still there while the choices are up alone, for a menu that shows both |
| `speaking` | flag | Whether the line is up. It isn't while the player chooses an answer to a line that showed alone first |
| `speaker.name` | text | Who is shown: whoever says the line, or the player while the choices are up alone. The player's is the name they gave him |
| `speaker.portrait` | picture | Their portrait, or none |
| `choices` | list, with a cursor | The choices that are up: none while a line shows alone before them |
| `choices`: `text` | text | What the choice says |
| `choices`: `number` | number | Its place, from 1 |

### `TrekHud`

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
| `moon.phase` | number | 0 new, 1 crescent, 2 quarter, 3 full |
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

### `Popup`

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

### `Theatre`

The System tab's Theater page ([cinematics](cinematics.md#the-theatre)), in its one list, `films`, with a cursor.

| Name | | |
| --- | --- | --- |
| `films`: `text` | text | What it's called, with the space the DB ends a title with, or 16 dashes for one that hasn't been seen |
| `films`: `seen` | flag | Whether it has been seen, so that it can be watched |
| `films`: `number` | number | Its place, from 1 |

A new kind of menu needs a member of `MenuKind`, its model in `MenuModels`, an `IMenuModel` that fills it, situations to [show it in](#seen-in-the-editor), and a menu in the base plugin that `aidyn:game/0` names. `MenuRules` then refuses a game without one.

**Every list has** `<list>.above` and `<list>.below` besides, flags for whether [it has scrolled](#a-list-that-scrolls) past rows that way, and every row of one with a cursor has `chosen`, whether that's on it. No model says those.

A list whose model names a `Key` has rows that are known by it wherever they are, such as a member's by who they are. Then what's directly in a row, with a `glide`, [goes from the row's old place in the list](#what-moves-without-laying-out) to its new one. None of the models above has one.

### What a menu asks for

A menu never writes to the core. An element's `press` names one of the commands its model declares (`MenuCommandInfo`), and a click on it asks for that, by what's drawn last there (`MenuRun.PressAt`).

| Kind | Commands |
| --- | --- |
| `Conversation` | `accept` |
| `Popup` | `accept`, `back` |
| `Theatre` | `accept`, `back` |

A command takes nothing, a `Row` of a list, or a `Share`: how far across the element within its padding the press was, in thousandths. An element in a list's row has the cursor go to that row before it asks. `GameSession.Ask` takes what's asked, and does it only while the kind of menu is up and would take the player's buttons: whatever a mod's menu shows, it can't have the game do what a controller couldn't then. A tape has [what was asked](recordings.md), never where.

A click on no element with a `press` is on the row under it, or in a menu with no rows is A, as it always was.

## Laying out

`MenuLayout` works in passes: widths from the screen in, as a text's height hangs on its width; heights from what's in an element out, then from the screen in; then places. All are whole [units](#units) of the menu's.

- **A place** is a point of the parent, `at`, and the same point of the element, or its `pivot`. Both are shares, across and down, taken of the parent within its padding and of the element with its margin. Half a pixel goes left and up, as the original's divisions do. `x` and `y` then move it, and nothing else.
- **A size** each way is a number; a share of the parent; `fill`, all of the parent but the element's margin; or its content's, which is what leaving it out means. The least and the most bound it, and the least wins.
- **Content** is the largest of its picture, its text and what's in it with their margins, or in a stack all of them one after another with the gaps, and its padding. A text that wraps or is cut short is as wide as it is, up to the room there is or its `maxWidth`.
- **A stack** places what's in it, so that has no `at`. `align` is the share of the room left over that goes before it, both ways: `[0, 1]` in a column is against the left and the bottom. Along a stack, `fill` is what the others leave, shared evenly, the odd pixels to the first. In one that's as large as its content, `fill` is the element's own content first and then what the stack's `minHeight` leaves over, which is how the conversation's line starts at the top of a box its choices end at the foot of.
- **A margin** can be below 0, to hang over. Padding and a gap can't.
- **What's hidden** (`visible`) takes no room and no gap. What's at `opacity` 0 keeps its room, and neither it nor a list in it is pointed at.
- **A list's rows** are as wide as it is in a column, and as tall as it is in a row, and as large as what's in them the other way. A row is pointed at across the whole of the list and down to where the next begins, so there's no gap between two that's on neither.
- **A text** is drawn from the top left of its element within the padding, each line lined up by `textAlign`. Wrapped, it's cut at the right edge as the original's is. Without `wrap` or `ellipsis` it runs past the edge. `clip` cuts an element's picture, text and what's in it to its box.

## What moves without laying out

The layout says where an element goes, and `MenuRun` then works out, at each tick that anything moves, where it's drawn (`MenuMover`, `MenuDrawn`). What's in an element goes with it. A menu that moves is laid out no more often than one that doesn't, and allocates nothing (`MenuMotionTests`, `TrekHudMenuTests`).

- **`shift`** is `x` and `y` from where it's laid out. It takes no room there, as `x` and `y` don't.
- **`orbit`** puts it on a circle about where it's laid out: `angle` in degrees clockwise from the top, and `radius`, with `radiusDown` for an oval. It stays upright.
- **`turn`** and **`tint`** are its own picture's alone, not its box's nor of what's in it.
- **`glide`** is how many ticks it takes to go where a value sends it. As its place in what it's in, its size, or anything of the list above changes by a value that doesn't move, it goes from where it's drawn now, so turned back half way it doesn't jump. Sent back to where it set out from it goes at the pace it was going, and takes as long as it had been on its way; sent anywhere else, it takes the whole time. The layout is as it will be at the end from the first, so what's stacked beside it is there at once, and one in another that also glides needs a `glide` of its own for its size. A menu that comes up, another style, or a page that starts over has it there at once; a window of another size leaves it as far off as it was. While the menu is gone its glides stand still, and what changed meanwhile is there at once as it comes back.
- **`ease`** is how a glide goes, and a [scroll](#a-list-that-scrolls) and a [change](#a-change): `Even`, `Out`, fast at first, or `InOut`, slow at both ends. Those two are the curves of the original's tweens (`MenuTween`). An element has one for all it does; two of them take two elements.

A `Lines` menu's boxes and pictures are drawn on quarters of a unit, as 1.0 hands its pictures to the hardware, and its text and the minimap's pieces on whole ones. A native menu's are where they are, its letters on the window's pixels.

### A list that scrolls

`scroll` on the element with `rows` cuts them off at its padding and keeps the cursor's row in sight. It needs a height, or a most, and a width, as it's laid out by those of its rows that are in sight alone; `stack` is `Column`.

| Field | |
| --- | --- |
| `ticks` | How long it takes to get there, 0 for at once, by the element's `ease` |
| `keep` | `InSight`, only as far as the cursor's row needs, or `Middle`, with it in the middle but near the ends |
| `step` | Has it stop only at every so many units, such as a row and its gap, so that no row is cut in two. For `Middle` that's how the game's own pages go |
| `carriesCursor` | Has the wheel bring the cursor along, to the nearest row that's wholly in sight. Otherwise it leaves the cursor where it is |

- **The core knows the cursor's row and no more.** Where the view is belongs to `MenuScroller`, and is in no save and on no tape.
- **Rows can be of any height,** a heading in one and a wrapped text in another. One that's taller than the window is seen from its top.
- **Every row is measured, once** for as long as what's in it says the same, and only those that will be in sight on the way are laid out. So one of thousands costs a look at each row's values when the menu changes, and nothing else.
- **Pressed again on its way, it goes on from there** and the ways add up. One that's further than two windows starts two windows off, as nothing in between could be read.
- **The wheel** turns the list that's under the pointer, a `step` or a row for a notch (`MenuRun.Turn`). The cursor stays, in sight or not, and the view stays where the wheel left it until the cursor is on another row. A row that's pointed at doesn't move the view either (`Hold`). A list with `carriesCursor` says which row the cursor is to be on (`MenuCarried`), which goes to the core and the tape as a pointed row does: for a menu whose button chooses the cursor's row as it's let go, so that what's chosen is always seen.
- **`<list>.above` and `.below`** are as it will be once it's there. A layout that those change is gone through once more.

### A change

`change` has an element go on showing what it showed as something else comes: `{ "on": "page", "ticks": 15, "how": "Slide", "x": 320 }`. `on` is a value, or a list of them, and once one is another, all that's in the element is new. What was in it is kept as it was laid out (`MenuChanger`), goes on pulsing and moving, and can't be pointed at.

- **`Fade`** has one go as the other comes. Their shares are always a whole one between them.
- **`Slide`** has them side by side, `x` or `y` apart. They go one way as a number in `on` goes up and the other as it goes down. A text or a picture only ever goes up, so a list that wraps round, or a page known by a name, needs a number from its model for which way.
- **Changed again before it's over, all go on at once,** as the original's menus do in the port. One that's come back to is the same one, not a second.
- An element that changes cuts nothing off: what it's in has `clip`.
- Its own place and size are there at once as it changes. What's to glide as well is what it's in.
- A menu that comes up again, or that's on another screen, starts with none of what was there.

### The minimap

`map` has an element show the minimap (`MenuMinimap`), in a kind of menu whose model has one (`MenuModel.HasMap`). It's the engine's, as its pieces slide, brighten and fade by rules of their own ([ui](ui.md#the-minimap)). With `whole` it's the whole plan from the element's top left, and otherwise the player's piece is in its middle; what's past the element's edges is cut off, so it needs a `width` and a `height`. Its `scale` makes it larger. It doesn't mark what's seen: `Minimap` in the core does, whatever is drawn.

## Fades and pulses

`MenuRun` goes by its model's ticks (`IMenuModel.Ticks`), which the core counts as it steps, so a menu moves at the game's pace, stops with it, and shows the same at the same tick whenever it's looked at. A fade takes off or puts on 255 over its ticks at each tick and ends once no more than that is left, as the original's widgets fade (`WidgetFade`), so the base's 4.25 is their 60 a tick. One that comes up again as it fades out goes on from there. A pulse goes evenly to its colour and back in its `ticks`, from the tick the page came up at, with a colour of its own at each tick. The menus that aren't records yet step theirs as the original does (`MenuPulse`).

It lays out again only when the model's `Version`, the screen's size or the style changes, and draws again only for that, a step of a fade, another colour of a pulse that's showing, or something that moves and is drawn elsewhere for it. A menu that stands still allocates nothing.

## What validation refuses

`MenuRules`, on loading and in the editor, each problem naming its element:

- A parent that isn't there, a ring of them, more than 256 elements or 24 deep, and a name that isn't letters, digits and `_`.
- A share or `fill` of a parent that's itself as large as its content, but for `fill` along a stack; `at` or `pivot` in a stack; `gap` or `align` without one.
- A name the model hasn't, or of the wrong sort, or a row's outside its rows; a list in another's row, or with no `stack`.
- Numbers out of range: 4,096 pixels either way, a share past its whole, a fade or a pulse past a minute.
- A `size` for a font that's a picture of its letters, or one that isn't from 1 to 1,000.
- `stops` that aren't from the least number to the most, or two at one, or fewer than two; a size's of both pixels and shares; and a colour with none.
- A moving value where it can't go, with what can go by it. A number for a flag, `is` with a text or a picture, or with a name the value never is, and `otherwise` on anything but a picture.
- `turn`, `tint` or `scale` with no picture, `scale` with a size that the picture is drawn at, and a `map` in a menu with no minimap, in a row, or in an element with no size.
- `scroll` with no rows, or with rows side by side, or on a list that's as large as its rows; a `change` that's for nothing, or a slide that goes nowhere; and a `press` for what the model can't be asked for, or for a row outside its list's.
- A text with no look or whose look has no colour; `wrap` with `ellipsis`; a look with both a box and slices.
- A menu in no style, a root that isn't there or is in another element, and a height out of range: 240 to 1,080 for a `Lines` menu, and 100 to 4,096 for a `Native` one.
- A style with no name, or whose lines aren't from 240 to 1,080. A look in place of itself, or of one that gives way to it in its turn, or one with no colour in place of one that has.
- A game with no menu for a kind, or one of another kind.

**The game refuses to start with a mod whose menu has a problem,** as with any other ([plugins](plugins.md)). The editor goes on: a patch with something in it that can't be read doesn't apply, a menu that can't be had gives way to the base game's (`MenuPlan.Used`), and one that can be read but not worked out loses the elements that are in nothing, with a share of nothing taken as 0. One with no root to go by shows every element that's in no other. Laying out never throws, and always ends: `MenuLayoutTests` gives it thousands of random menus and texts.

## The conversation box

`aidyn:menu/conversation`, with the looks `conversation_box`, `conversation_line`, `conversation_choice` and `conversation_portrait`, which the importer writes (`Menus` in `HBHT.Rom/Engine`) from what 1.0's code lays out ([ui](ui.md#the-conversation-box)). `ConversationMenuTests` holds it to 1.0's arithmetic on every page of every conversation, at three sizes.

- It has an entry for each of the game's three styles, 240, 360 and 480 lines tall, all with the root `box`.
- `box` is the band, `words` the column in it with the `line` and the `choices`, and `portrait` the frame and whoever speaks.
- **`chooser`** is the portrait while the choices are up alone. 1.0 leaves it where the line had put it, whatever size the box is by then. All 64 such lines are short enough to fit the box at its smallest, so that's at the box's foot. A mod that moves `portrait` moves `chooser` too.
- **It differs from 1.0** in a mod's line of 5 or more before choices that show alone, after which 1.0's portrait would stay higher than the foot, and in a line of 21 or more on its own, which no conversation has: 1.0 starts one at y 180 and lets it run off the foot of the screen, and here the box stops at the top of the screen and the line starts there.
- **The cursor's choice pulses smoothly,** the user's choice, all the way to its colour and back in 92 ticks, which is how long 1.0's takes: that goes a step every 2 ticks, of a 24th of the way in whole numbers, and turns back a step short. The two stay in step, and no channel is ever more than 22 of 255 from 1.0's.

## The trek HUD

`aidyn:menu/trek_hud`, with the looks `hud_ring`, `hud_moon`, `hud_sun`, `hud_letter`, `hud_portrait` and `hud_minimap`, whose tints are its pictures' colours. `TrekHudMenuTests` holds it to 1.0's arithmetic ([ui](ui.md#the-trek-hud)) for every minute of a day, all round the compass, and in every chunk that has a piece of a minimap.

- `hud` is the whole screen, the root in all three styles, and `sundial`, `party`, `compass` and `minimap` are each kept to their own part of its foot.
- **The sun** is two pictures, `sun` and `sun_by_night`, on one `orbit` that goes round twice in 24 hours, each seen by its `tint`'s stops.
- **A letter** of the compass is on an `orbit` whose angle is its own way less the `heading`, and as solid as the camera looks its way.
- **`plan`** is the minimap in its box, and `plan_edges` the dark vignette over it. All of them glide in 28 ticks, as `party` does.

**It differs from 1.0** only on its way from one place to another. It moves every tick, where 1.0's moves every 2, a rendered frame. The minimap's box may be a pixel and a half from 1.0's, which cuts its edges to whole pixels one by one. A minimap turned back half way keeps its pace, as the portraits do, where 1.0's takes its 28 ticks from there. And where the player goes into another floor's piece as the minimap is growing or shrinking, the new plan goes with the box, and 1.0's is where it will end up before the box is. Some letters are a quarter of a pixel off, at the few headings where their place is that near to the next quarter.

## The popup

`aidyn:menu/popup`, with the looks `popup_box`, `popup_message`, `popup_damage`, `popup_question` and `popup_answer`, and for the pause menu's `popup_asked`, `popup_option` and `popup_save_option`. `PopupMenuTests` holds it to 1.0's arithmetic, for every text the game puts in one. The rules are [the map objects'](map-objects.md#popups) over the world, and [the pause menu's](pause-menu.md#the-party-tabs-actions) there.

- `popup` is the whole screen, the root in all three styles. In its middle is one of these, by what the popup is `about`: `message`, `damage`, `made` (which `made_size` gives its size, as 1.0 measures the text narrower than it draws it) and `must_take`, in `notice`; and `question`, `ask` (with `ask_gap` over a warning's answers), `save` and `amount`, in `asking`.
- **When it takes presses and when it's gone are the core's.** Over the world (`TrekPopup.IsOpen`, `IsGone`) that's 4 ticks after it comes up and 4 after the press that closes it. In the pause menu (`MenuOverlay`) a message takes them after 3 and holds what's under it for 3, and a question takes them at once. The menu's own `fadeIn` and `fadeOut` only draw. The base's are 4 ticks too, so it's whole when it opens. One with a longer `fadeOut` goes on fading after the core has dropped it, over a game that's going again.
- **The one leaving is under the one that's up:** two runs of one menu, each over its own popup (`PopupMenus`), as a question's answer may bring up a message at once.
- **It differs from 1.0** in fading every tick rather than every 2, and in the pause menu in 4 ticks rather than 3, with the questions fading too, the user's choice. The cursor's answer pulses smoothly in 76 ticks, as long as 1.0's takes, and is never more than 25 of 255 from it; in the pause menu it takes 38. A long answer goes on under itself, where 1.0's would be over the next, and none of the game's is that long.

## The Theatre

`aidyn:menu/theatre`, with the look `theatre_film`. `page` is the original's 320 × 240 frame in the middle of the screen, the root in all three styles, with `title`, the list `films`, and the arrows `above` and `below`. `TheatreMenuTests` holds it to 1.0's arithmetic. Seven rows fit, and with more, which only mods can add, it scrolls: the port's, as 1.0 has four and no more. The cursor's pulse goes smoothly over its 28 ticks. The pause menu shows it over the System tab, cut and faded as that is (`PauseMenuView.Place`).

## Seen in the editor

[A menu's page](editor.md#a-menus-page) shows one over a `MenuSample`, a model of made-up values. `MenuSituations` has what there is to pick for each kind, in one place, and the first is what a menu opens with. **A new kind of menu adds its own there**, and a test holds each to have every value its model declares. In the HUD's the hour and the camera go round by themselves, unless they're held, and picking another situation has it glide there (`MenuSample.Become`). The Theatre's `many` is a list that scrolls. The page, and `hbht-cli mod picture --style`, show it in any style that makes something of it (`MenuStyles.ToSee`).

`MenuRun` keeps every element's place, those that draw nothing among them, only when it's asked to (`keepsPlaces`), as the game has no use for them. `MenuOutline` says what order the elements are listed in, which is the order they're drawn in, so `MenuPlan` goes by it too.

## What's left

Only what these menus need is here, with what the lists still to come do. Components with slots, 3D scenes and Lua come with the menus that need them ([roadmap](../roadmap.md#moddable-menus)). Backdrops and the help menu keep their own view until then.
