# Menus as records (roadmap, Moddable menus)

A menu is a record: what's in it, where, and how large. The game's own are records too, in the base plugin, so a mod changes one as it changes anything else. Every screen the game draws over the world is one, but the title's cards, the credits and a cinematic's captions ([ui](ui.md), [pause menu](pause-menu.md)). [Making a mod](../modding.md#menus) has the format for a mod's author.

| Part | Where | What it does |
| --- | --- | --- |
| The records | `HBHT.Plugins`: `MenuRecord`, `MenuElement`, `MenuStyleRecord`, `MenuLookRecord` | The format, its merging and its checks (`MenuRules`) |
| The styles there are | `HBHT.Core/Menus`: `MenuStyles`, `PickedMenuStyle` | What the options list, and which style answers to one that isn't there |
| The models | `HBHT.Plugins`: `MenuModels` | What each kind of menu can show, by name, declared once |
| The core's state | `HBHT.Core`: for a conversation, `DialogueBox`; for the HUD, `TrekHud`; for a popup, an `IPopup`: `TrekPopup` or `MenuPopup`; for the Theatre, `TheatreMenu`; for the pause menu, `PauseMenu` with its `PauseFrame`; for the Party tab's, an `IPartyWindow`; for the World tab, `WorldMenu`, with `JournalMenu`; for a book, `BackdropPage`; for a battle, `CombatGui` and `CombatMenu` | What's true: the page, what's up of it, the cursor; whether the portraits are up; whether a popup takes presses yet. No place, size, colour or fade |
| A menu's own Lua | `HBHT.Core`: `Lua/MenuLuaHost`, `Menus/OwnModel`, `Menus/MenuTies` | [What it sets, over the model](#a-menus-lua) |
| Switches and flags | `HBHT.Core/Menus`: `ModSettings`, `PlayerSwitches`, `MenuNamed`, `HudsAlongside` | [What a mod lets the player set](#a-players-switches), what menus know by a record's ID, and the HUDs shown together |
| Menus of mods' own | `HBHT.Core/Menus`: `CustomMenus`, `CustomMenu`, `CustomModel`; `GameSession.Menus`; `HBHT.Views`: `CustomMenuViews` | [What's up of them](#a-menu-of-a-mods-own), what they're asked, and their views |
| A model filled | `HBHT.Core/Menus`: `IMenuModel`, `ConversationModel`, `TrekHudModel`, `PopupModel`, `TheatreModel`, `PauseModel`, `PartyModels` for the Party tab's, `WorldModel`, `JournalModel`, `BackdropModel`, and `BattleModel` and `BattleMenuModel` (both in `BattleScreen`) | The state by the models' names, and the ticks it came up and changed at |
| The running part | `HBHT.Core/Menus`: `MenuRun`, over `MenuPlan` and `MenuLayout`, with what moves in it (`MenuMade`, of `MenuMover`, `MenuChanger`, `MenuClip` and the rest), `MenuScroller`, `MenuTracks` and `MenuMinimap` | Lays the menu out, fades and pulses it, moves what moves, and says what's under a point. No Godot in it |
| The view | `HBHT.Views`: `MenuView`, with `MenuSceneView` for its 3D scenes, `MenuPointer` for the mouse on it, `MenuTab` for menus in the pause menu's tabs, `PartyViews` for the Party tab's, and `MenusOver` for popups over all of a view | Draws any menu's pieces, in the game and the editor |
| Their order | `HBHT.Views`: `UiLayers` | [Which is over which](#the-order-theyre-drawn-in), whatever screens they're on |

**A menu asks and never writes.** It reads its model. A press goes to the game as it does with no menu at all, and a pointer says which row it's on, which the session puts the cursor on ([ui](ui.md#input)). So nothing of a menu is in a save or a tape, a tape replays the same under any mod's menu, and a conversation can be got through whatever its menu shows: A is the core's. A menu that draws no list has nothing to aim at, so a click anywhere on it is A.

## The records

**A menu**, such as `aidyn:menu/conversation`, has its `kind`, which says what model it shows; its `resolution`; `fadeIn` and `fadeOut` in ticks; its [`tracks` and `transitions`](#tracks); its `styles`; and its `elements`. `aidyn:game/0`'s `menus` names the one that's used for each kind.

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
| `visible`, `opacity`, `clip` | Whether it's there, how solid it is, and whether it [cuts off what's in it](#edges) |
| `group` | Has it and all in it [fade as one picture](#one-picture) |
| `menu`, `with`, `slot` | Has it hold [a part](#parts) |
| `shift`, `orbit`, `glide`, `ease` | [Moves it](#what-moves-without-laying-out), with what's in it, from where it's laid out |
| `easeBy`, `enter`, `snap` | [How its glide goes each way](#what-moves-without-laying-out), where that brings it in from, and whether it goes on whole units alone |
| `look`, `image`, `text`, `wrap`, `ellipsis`, `textAlign` | What it shows |
| `fill` | A colour of its own for its box, in place of its look's. With no box in its look it's a plain rectangle |
| `ink` | Has its text in [colours of its own, or that the game says](#ink) |
| `scale`, `turn`, `tint` | How its own `image` is drawn: so many times its size, turned about its middle in degrees clockwise, and times a colour, how solid it is too, which its `fill` is taken times as well |
| `map` | Has it show [the minimap](#the-minimap) |
| `scene` | Has it show [a 3D scene](#scenes) |
| `screen` | Has it show [one of the game's own screens](#screens) |

There's no type of element: any can have a box, a picture, a 3D scene, the minimap, a text and others in it, drawn in that order.

### Parts

A **part** is a menu of the kind `Part`, which other menus hold: an element's `menu` names it, and it's laid out in that element, in the units of the menu that holds it. It's what a frame, a button or a member's card is made once as and used in many places. No game screen is a part, so the game record names none.

- **It's told things.** Its `parameters`, by name, each have a `kind` (`Text`, `Flag`, `Image`, `Number`, `Measure`, `Command`), what it is `otherwise`, and whether it `moves`. The element's `with` says each: a value, or a `bind` to what's known where the element is, a list's row among it. In the part they're names like a model's, and there are no others: a part doesn't see the menu it's in. One without an `otherwise` has to be told, but for a picture, which can be none, and a command.
- **A `Command` is what a press in it asks for:** an element in the part has that parameter's name as its [`press`](#what-a-menu-asks-for), and `with` names one of the commands of the menu that holds it, `"asks": "accept"`. It's asked as if the element were there itself, so one that takes a row needs the part to be in that list's row. Where it isn't told, a click does nothing.
- **It has a `slot`,** an element of its own that everything goes in that's in the element holding the part. What's there means what it says where it's written, so a frame can go round anything.
- **It's put in place as the menu is made ready** (`MenuPlan`), so a part costs nothing as it's drawn. Its elements' names have the holder's before them, `card.name`, which is how two uses of one part are told apart, and what the editor's preview says. A mod patches the part, for everywhere it's used, or the `with` of one element.
- **Its `styles` are its own,** by the style that's picked: one with a layout for each has a `root` for each, and one with none shows all of its elements that are in no other. The heights only say how large the editor shows it.
- **A part can hold parts,** down to the 24 deep and 1,024 elements that a menu and all in it come to. One that comes round to itself is refused, and in the editor is left out.
- A part has no lists and no minimap: what draws a list goes in the slot, or the part goes in the list's rows. A part can still show whether there's more of one, as a flag it's told: `"more": { "bind": "films.below" }`.

### One picture

An element with **`group`** fades with all that's in it as one picture, by its own opacity and those of what it's in. Without it, each thing fades by itself, and what's under another shows through. One in another is only faded, and the menu's own `fadeIn` and `fadeOut` do it to every group and everything else apart. It costs a copy of the screen, and only while it's between gone and solid. One that [changes](#a-change) has a picture for each thing it shows. A menu in another's [`screen`](#screens) has none while what it's in is fading as one, as Godot has a single picture for it, so its groups then fade as if they weren't (`MenuView.IsInOne`).

### Tracks

A **track** is a line that something in a menu goes along by itself, a step each tick, with named `stops`. It's a moving value by its name, so whatever can go by one of the model's goes by it, and it's what a scroll unrolls by. `MenuTracks` keeps them, and those of the parts in the menu, whatever the style is.

- **Transitions send them along.** A menu's `transitions`, by the names the game begins them by, `opening` and `closing`, have `moves`, by track: the stop it goes `to`, the one it starts `from`, or none for where it is, and how many ticks it `wait`s first. A part's track is called by the element that holds the part and its own name, `scroll.unroll`, and only the menu itself has transitions.
- **`input`** is how many ticks in the menu takes presses, whatever's still moving; without it, it's once all is where it's going. Only a kind whose opening is the core's goes by it, as others say themselves when they take presses.
- **It always ends.** A transition that isn't there takes no time, and none takes more than 600 ticks. So a menu can be opened and closed whatever its record says.
- **A menu is there until its closing is done,** and then has its `fadeOut`.
- **`toward`**, beside a property's `stops`, has others while the track is going to a stop or is there: `{ "bind": "unroll", "stops": [[2, 0], [13, 1]], "toward": { "below": [[0, 0], [12, 1]] } }`. What fades in as it comes can fade out by another line as it goes. It's typed as JSON in the form.
- **`round`** has it go round by itself in so many ticks, from when the menu came up, with no stops and nothing sending it. What goes by it pulses: `"tracks": { "beat": { "round": 60 } }`.
- **`out` and `back`** are the animations a [scene](#scenes) on the track plays as it goes up and down: each `at` a place, with a `request` or an `animation`, and the frame it's there at, `from`. With no `back`, `out` is played backwards.

### Edges

**`clip`** cuts off what's in an element, not its own box. `{}` is at its edges. `left`, `top`, `right` and `bottom` are how far in from those it is, or by a moving value; below 0 it's past them, where a list that scrolls shows so much of the next row. `follow` has a side go by a part of a scene, `left_end.left_roller`: the element that has the scene, and the part; it's at the part's middle as that's drawn, and the numbers are from there. On a menu of the menus' lines a followed side is on whole pixels.

### Scenes

An element's **`scene`** is a 3D scene drawn in its box, over its picture and under its text, at the menu's own resolution: so what's modelled and what's drawn beside it are as fine as each other, in lines or native.

| Fields | |
| --- | --- |
| `of` | An actor or a scene, the game's or a mod's |
| `show` | The parts that are drawn, or none for all |
| `track`, `holds` | The [track](#tracks) it plays along, and a stop it goes no further than, `while` something is so |
| `request`, `animation` | With no track: what an actor's asked, or the animation, over and over. An actor with neither stands idle |
| `x`, `turn` | How far it's moved to the side, in the scene's units, and turned about its up. Both can go by a moving value |
| `camera` | Where it's seen from: `at`, what it `aim`s at, `fov`, and how `tall` on the screen what that sees is. With none it's from the front, with all of it in sight |
| `light` | With none it's lit from the front. `own` has the lights in the scene itself, `ambient` is from everywhere, and `lamps`, up to four, are far off |

- **A part has a name:** `parts` in the actor's record gives them, as the scroll's `left_roller`, and what the model calls it does as well, `transform 5` or what a mod's author called a bone.
- **`camera.follow`** has the camera go to the side with a part once that's past `left` or `right`, and the picture out by as much, so that something that slides off the screen isn't seen from an angle.
- **The core says what it plays and where it stands** (`MenuShownScene`), and the view poses it (`MenuSceneView`) and is asked where a part is (`IMenuScenes`). None of that reaches the core. It's drawn again only when it's otherwise.
- There are none in a list's rows. Each is a viewport and a copy of its model, so a menu wants few.

### Screens

An element's **`screen`** is one of the game's own screens, in its middle: `system`, `party`, `world` or `journal`, by `show`. The pause menu and a part in it have these. The short pause and the title have `system` too, and the title `cards`, which are what comes before it. No other kind has any. `veil` is how far what's on it is faded into its paper. The view is handed the node (`MenuView.Host`) and says where it is, how large and how far it's veiled. One that it isn't handed, as in the editor, is only its paper.

What it's handed is a `MenuTab`, with a menu or several, one over another, each a kind and a record of its own, shown where the pause menu has that `screen`, whatever a mod makes of either. All of the System tab is that: its list, and over that the options, the saves, the name entry and the Theatre's page. It's cut off by the scroll, faded and moved with what it's in, and the mouse is only on it where it's seen. It has the player's style as any menu has, and is as large as it would be by itself, but it's drawn on the pause menu's screen: one that's native has all of that drawn at the window's own pixels.

### The order they're drawn in

What trek draws over the world has one order: the HUD, the battle screen, the popup that's leaving, the one that's up, the conversation box, and then the scene's fade. `UiLayers` keeps it. They share one screen, at the menus' lines, while they can. A menu that's native, or whose height isn't that many lines, is on a screen of its own, and what comes after it and shares is on another, over that. A screen that isn't the shared one isn't drawn while nothing of it shows (`UiScreen.IsResting`). So with the game's own menus there's one screen, and a mod's native popup is over the HUD and under the box whatever those are.

#### Popups over a menu with the mouse

The pause menu, the title, the short pause and the editor's windows have the mouse on a screen of theirs, and `MenusOver` (Views) puts the popups over it. What's under them is the first layer. `MenusOver` lies over them all on that screen, draws nothing, and has the mouse first while a popup is up, whichever screen that is on. It says what comes of that through `UiPointer`: `Point` for a row, `Accept` for A, and `Ask` for [a command](#what-a-menu-asks-for), as a `MenuTab` does. The wheel over a question steps its cursor, as its answers don't scroll. The pause menu's screen is as tall and as fine as its record says, and a popup that isn't is on one of its own.

### Styles

A **`menustyle`** is what the player picks in the options' [Menu Style](pause-menu.md#options): a size, another layout, other colours, or whatever menus make of it. The game's are `aidyn:menustyle/original`, `smaller` and `smallest`.

| Fields | |
| --- | --- |
| `name`, `order` | What the player reads, and its place in the list. Those with no `order` come last, by ID |
| `lines` | How large it is, as the lines of a screen at that size: 240, 360, 480. The credits are drawn at it, and it's what styles are matched by |
| `looks` | Looks that take the place of others, by ID, in every menu while it's picked. One can give way to another in its turn |

A menu's **`styles`** has an entry by style, at least one: its `height`, how many units tall its screen is, which for a `Lines` menu is its lines, and its `root`, the element on the screen itself that's shown with all that's in it. So each style can have a layout of its own, or several can share one, as the conversation box's three do.

- **Which of a menu's is shown** (`MenuStyles.In`): the picked style's, or the first of the menu's with the same `lines`, or the nearest by `lines`, larger or smaller, and of two as near the one with fewer. First is by `order`, then ID. The picked style's `looks` are used whichever it is.
- **The options list what does something** (`MenuStyles.For`): the styles that a menu in use names, and those with `looks`. One of a mod's own, or alongside the game's, counts only where it has two or more. With one style left, as where mods replace every menu in one style between them, the row isn't shown.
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

A `menulook` is how a box, a picture and a text look: the text's `font`, or with `slim` the game's slim one, whichever that is, `Always` or only where the text is `TooWide` for its element's `maxWidth` in the main one; its `size` and `color`, and a `shadow` under its letters, in a colour and so far off (`x` and `y`, 1 of each unless it says), as solid as the text is; what's different in the row the cursor is on (`chosen`: a `color`, and a `pulse` toward another `color` and back, in so many `ticks`); a `box` drawn from numbers or `slices` of a picture ([ui](ui.md#boxes)), not both; and `picture`, the `corners`, `feather`, `ramp` and `tint` of the element's own `image`, with either. A look's `tint` and the element's multiply, so a mod can recolour a picture whose colour goes by the hour. An element doesn't take the look of what it's in. `BoxStyle`, `NineSlice` and `PictureStyle` are in `HBHT.Plugins`, and what the code draws uses the same ones.

**A box's feather goes out past its edge, and a picture's goes in from it,** as there's nothing of a picture past its edge. So a picture's place and size are what the menu says whatever its look is, and what fades is its own border. Without a `picture` an image is drawn as the game's are, to the edges.

Four looks are for what isn't a menu but is text on the screen: `caption`, a cinematic's captions with their box, and `credits_heading`, `credits_name` and `credits_end` (`MenuLooks`). The code lays those out, and a style's looks don't take their place.

**A picture can pulse too:** `picture.pulse` has it go from the look's `tint` to another `color` and back in so many `ticks`. In a row that the cursor is on it starts as the cursor comes to it, as a text's does, and anywhere else it goes by the menu's own ticks.

### Ink

An element's `ink` has its text in colours in place of its look's: `color`, the text's own; `pulse`, what the cursor's row goes toward, in the ticks that the look's `chosen.pulse` has; and `shadow`, with `shadowX` and `shadowY`. Each is a colour, or goes by a value's `stops`, as a held menu's rows go by what they are, or is one that the game says. Those are data and not the menu's, as each book has its own, and are of the kind `Color`: `{ "color": { "bind": "color" }, "shadow": { "bind": "shadow" } }`. A shadow the game has none of is no shadow, whatever the look has. The rest of the look stays, its font among it, so a style can still change that. `tint` takes such a colour as well.

### Buttons in a text

`{button.use}` in a text is the button for that control now: the first it's bound to on what the player last used, the keyboard with its mouse or a controller. The controls are the Controls page's ([pause menu](pause-menu.md#controls)), the same in every kind of menu, and `MenuButtonNames.Actions` lists them, which a test holds to `GameControls`. One with nothing bound there is what it's called, as plain words. `camera` is what turns it by itself, as the stick that walks turns it only with Camera Hold.

- **A button is a letter of its word** (`TextInset`): it's measured, wraps, is cut short and is lined up as one, with its middle on the letters'. One that's taller than the letters has the text's lines as much further apart, so a text with buttons is a little taller than one without.
- **A look says how they're drawn,** in its `buttons`. Without that each is its name in a small box, a line of the text's colour. `cap` is a look for the box and the name, which gives way to a style's as any does; `height` is in the menu's units; `colors` are for some names, and `pictures` take the place of the box, by the button's own name: `pad.a`, `mouse.left`, `key.e`, `key.wasd` (`Binding.ButtonOf`). A name no controller or mouse has is refused; a key's can't be checked.
- **It's laid out again** as the device or a binding changes, and only a menu that has a button in it (`ButtonPrompts.Version`). The device is the runtime's to say (`Game.TrackDevice`): a button, a stick past half way, a key, or the mouse moved by 4 pixels at once. It's no part of the rules, of a save or of a tape.
- The base's menus have none, as 1.0's don't.

### Values

A text names what it shows in braces, `{speaker.name}`. There's no way to write a brace that isn't one. What a name stands for is put in as it is and not looked through again. A picture is an ID, or `{ "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" }`. There are no expressions.

**`visible`** goes by whether there's any of something: a flag that's on, or a text, picture, number or list that isn't empty, 0 or none. With `is`, a number, one of the names a value may be, or a list of either, it goes by whether it's one of those, and for a list of the model's, whether it has that many rows: `{ "bind": "party", "is": [2, 3, 4] }`.

**A number, a size or a colour goes by a number with `stops`:** `{ "bind": "time.hour", "stops": [[5, 0.3], [7, 0.6]] }`. Each stop is at a number and says what the property is there, with an even way between two, and past the ends it stays. A flag is 0 or 1. For a value that's one of a few names they're at names, `{ "bind": "row.kind", "stops": [["Skill", [0, 128, 225, 255]], ["Spell", [225, 80, 80, 255]]] }`, and one that's left out is as the first. A size's stops are all pixels or all shares. A number with no `stops` is the value as it is. `MenuValue<T>` is the one shape for a property that can be bound (`MenuBinding` works one out).

**Some values move.** The way the camera looks and the hour are different at every frame, so a menu isn't laid out again for them (`MenuValueInfo.IsMoving`): the model's `Version` doesn't go up, and they're asked for as the menu is drawn (`IMenuModel.Moving`). A list's rows can have some too. So only what's worked out then can go by one: `opacity`, `tint`, `fill`, `shift`, `orbit`, `turn`, `clip`, a `scene`'s `x` and `turn`, and a `screen`'s `veil`. Those go by any other number too, and so do `x`, `y`, `width`, `height` and their least and most.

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

A new kind of menu needs a member of `MenuKind`, its model in `MenuModels`, an `IMenuModel` that fills it, situations to [show it in](#seen-in-the-editor), something plain for a new one to begin with (`MenuBeginnings`), and a menu in the base plugin that `aidyn:game/0` names. `MenuRules` then refuses a game without one.

### `Pause`

| Name | | |
| --- | --- | --- |
| `shown` | flag | Whether the menu itself is there: once the world has darkened, until it has gone and the world brightens |
| `tab` | number | Which tab is open or being gone to: 0 is System, 1 Party and 2 World |
| `tab.position` | measure | Where the tabs are, as `tab` counts them: 0.5 is halfway from System to Party. Moving |
| `tabs.system` | flag | Whether there's a System tab |
| `tabs.party` | flag | Whether there's a Party tab, which loot, a shop, training and what a battle came to are as well |
| `tabs.world` | flag | Whether there's a World tab, which there isn't in a battle |
| `tabs.alone` | flag | Whether the tab that's open is the only one |
| `frame.position` | measure | `tab.position`, or 1 where there's a tab alone, for what goes round them. Moving |
| `dark` | measure | How far the world behind has darkened, from 0 to 1. Moving |
| `journal` | measure | How far the journal has come up over the rest, from 0 to 1. Moving |

Its transitions are `opening_system`, `opening_party`, `opening_world` and `opening_alone`, by the tab it opens on, or `opening` for those that it hasn't; and `closing_` the same. They're [the core's](#the-pause-menu).

### `System`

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

### `Options`

The options' pages. The rows are the engine's (`OptionsMenu`), and `setting` says which each is, whatever it's called.

| Name | | |
| --- | --- | --- |
| `where` | choice | Where it's up: Trek or Battle, on the pause menu's paper; Title, on the title screen; or ShortPause, over a cinematic, a cut-scene, a conversation or a battle that's going on |
| `page` | choice | Which page is up: Main, the first, which has the way to the others; Audio, Video, Enhancements, Controls or Mods, which has [the settings of mods' own](#a-players-switches) |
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

### `Saves`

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

### `Naming`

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

### `Title`

The title screen, but for the cards before it.

| Name | | |
| --- | --- | --- |
| `logo` | measure | How much of the logo there is, from 0 to 1, as it comes and as the menu comes in its place. Moving |
| `press_start` | flag | Whether Press Start is on, as it goes on and off until the menu comes up |
| `menu` | flag | Whether the menu is up |

### `ShortPause`

What's round the System tab's list over a cinematic, a cut-scene, a conversation or a battle that's going on.

| Name | | |
| --- | --- | --- |
| `dark` | measure | How far the world behind it has darkened, from 0 to 1. Moving |
| `here` | measure | How much of its menu there is: 1, and on to 0 as it goes. Moving |

### `Party`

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

### `Barter`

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

### `Training`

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

### `Spoils`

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

### `Details`

What comes up over any of those as C-down is held, on the row the cursor is on. What it says is [the core's](pause-menu.md#the-party-tab).

| Name | | |
| --- | --- | --- |
| `name` | text | The name of what they're about, or nothing for a skill or a stat |
| `icon` | picture | Its icon, or none |
| `lines` | list | What there is to say of it, line by line |
| `needs` | list | What a spell or a scroll needs: a rank of Wizard, and a reagent |
| `totals` | list | What the member's armor and shield come to together, and what they would with this one |

### `Crafting`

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

### `Hint`

A few words of help over any of those, as at the first potion.

| Name | | |
| --- | --- | --- |
| `text` | text | What it says |

### What the Party tab's windows share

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

### `World`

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
| `moon.phase` | number | The moon's phase: 0 is new, 1 a crescent, 2 a quarter and 3 full |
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

### `Journal`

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

### `Backdrop`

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

### `Battle`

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

### `BattleMenu`

What C-down or C-up holds up ([ui](ui.md#the-held-menus)).

| Name | | |
| --- | --- | --- |
| `items` | flag | Whether it's the one with potions and items' spells, and not the one with skills and spells |
| `rows` | list, with a cursor | What there is to choose from. With nothing, a popup says so and this menu isn't there |
| `rows`: `text` | text | Its name |
| `rows`: `picture` | picture | Its picture, or none |
| `rows`: `kind` | choice | What it is: Skill, Spell, Potion or ItemSpell, one that an item casts |
| `rows`: `number` | number | Which it is, from 1 |

### `Custom`

What any [menu of a mod's own](#a-menu-of-a-mods-own) knows without declaring it, which is what the trek HUD has that means the same anywhere, by the same names, and besides that what it declares.

| Name | | |
| --- | --- | --- |
| `outdoors` | flag | Whether the player is under an open sky |
| `sky` | flag | Whether the sun and the moon can be told, which they can't in a cave |
| `time.hour` | measure | The hour of the day, from 0 to 24. **Moving** |
| `time` | text | The time of day, as `06:30` |
| `date` | text | The half of the season it is |
| `moon.phase` | number | 0 new, 1 crescent, 2 quarter, 3 full |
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

### `Part`

What it's told, by its `parameters` ([parts](#parts)), and nothing else.

**Every list has** `<list>.above` and `<list>.below` besides, flags for whether [it has scrolled](#a-list-that-scrolls) past rows that way, and every row of one with a cursor has `chosen`, whether that's on it. No model says those.

A list whose model names a `Key` has rows that are known by it wherever they are, such as a member's by who they are. Then what's directly in a row, with a `glide`, [goes from the row's old place in the list](#what-moves-without-laying-out) to its new one. The Party tab's `party` has one, so its portraits change places, and a battle's three have.

### What a menu asks for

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
| `Custom` | `close`, and the menu's own [`commands`](#its-commands) |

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
- **A row that has nothing in it that's visible** has no room and no gap, as if the list hadn't it, whether or not the list scrolls.
- **A list's rows** are as wide as it is in a column, and as tall as it is in a row, and as large as what's in them the other way. A row is pointed at across the whole of the list and down to where the next begins, so there's no gap between two that's on neither. With `gapAfter` the last has the stack's gap after it too, and the list is that much taller.
- **A text** is drawn from the top left of its element within the padding, each line lined up by `textAlign`. Wrapped, it's cut at the right edge as the original's is. Without `wrap` or `ellipsis` it runs past the edge. `clip` cuts an element's picture, text and what's in it to its box.

## What moves without laying out

The layout says where an element goes, and `MenuRun` then works out, at each tick that anything moves, where it's drawn (`MenuMover`, `MenuDrawn`). What's in an element goes with it. A menu that moves is laid out no more often than one that doesn't, and allocates nothing (`MenuMotionTests`, `TrekHudMenuTests`).

- **`shift`** is `x` and `y` from where it's laid out. It takes no room there, as `x` and `y` don't.
- **`orbit`** puts it on a circle about where it's laid out: `angle` in degrees clockwise from the top, and `radius`, with `radiusDown` for an oval. It stays upright.
- **`turn`** and **`tint`** are its own picture's alone, not its box's nor of what's in it.
- **`glide`** is how many ticks it takes to go where a value sends it. As its place in what it's in, its size, or anything of the list above changes by a value that doesn't move, it goes from where it's drawn now, so it doesn't jump. Sent on before it's there, it goes by all its ways at once, each in its own time and by its own ease (`MenuMover.SetOut`), so that a direction that's held doesn't have it stop and start. Sent back to where its last way set out from, it goes back along that at the pace it was going, and takes as long as it had been on its way. The layout is as it will be at the end from the first, so what's stacked beside it is there at once, and one in another that also glides needs a `glide` of its own for its size. A menu that comes up, another style, or a page that starts over has it there at once; a window of another size leaves it as far off as it was. While the menu is gone its glides stand still, and what changed meanwhile is there at once as it comes back.
- **`ease`** is how a glide goes, and a [scroll](#a-list-that-scrolls) and a [change](#a-change): `Even`, `Out`, fast at first, or `InOut`, slow at both ends. Those two are the curves of the original's tweens (`MenuTween`). An element has one for all it does, but `easeBy` has others for its glide's `x`, `y`, `width` and `height`.
- **`enter`** is where its glide brings it from as it comes to be there: an `x` and a `y` in what it's in, a `width`, a `height` and an `opacity`, any of them. That's as the menu comes up, or as its row or what it's in does. One that's made part way in, as a battle's can be, is as far on as it would be. Another style has it there at once.
- **`snap`** has its place, its size and its orbit on whole units, down for the first two and toward the middle for the orbit, as the original's integers are.

A `Lines` menu's boxes and pictures are drawn on quarters of a unit, as 1.0 hands its pictures to the hardware, and its text and the minimap's pieces on whole ones. A native menu's are where they are, its letters on the window's pixels.

### A list that scrolls

`scroll` on the element with `rows` cuts them off at its padding and keeps the cursor's row in sight. It needs a height, or a most, and a width, as it's laid out by those of its rows that are in sight alone; `stack` is `Column`.

| Field | |
| --- | --- |
| `ticks` | How long it takes to get there, 0 for at once, by the element's `ease` |
| `pace` | How many units it goes in a tick, in place of `ticks`, so that a long way takes longer. It keeps to that however often it's sent on, but in a list that's read, which goes faster then, to be there as soon as the longer of the two ways would have been |
| `keep` | `InSight`, only as far as the cursor's row needs, or `Middle`, with it in the middle but near the ends, or `Reading`, [below](#a-list-thats-read) |
| `ends` | Room before the first row and after the last, which goes by with them, for edges that fade |
| `step` | Has it stop only at every so many units, such as a row and its gap, so that no row is cut in two. For `Middle` that's how the game's own pages go |
| `carriesCursor` | Has the wheel bring the cursor along where the pointer is on no row, to the nearest that's wholly in sight. Otherwise it leaves the cursor where it is |

- **The core knows the cursor's row and no more.** Where the view is belongs to `MenuScroller`, and is in no save and on no tape.
- **Rows can be of any height,** a heading in one and a wrapped text in another. One that's taller than the window is seen from its top.
- **Every row is measured, once** for as long as what's in it says the same, and only those that will be in sight on the way are laid out. So one of thousands costs a look at each row's values when the menu changes, and nothing else.
- **It begins at its first row, and with the cursor's in sight,** each time the menu starts on something new (`IMenuModel.StartedFrom`), whatever it was left at.
- **Pressed again on its way, it goes on from there** and the ways add up. One that's further than two windows starts two windows off, as nothing in between could be read.
- **The wheel** turns the list that's under the pointer, a `step` or a row for a notch (`MenuRun.Turn`). **The cursor goes to the row that comes under the pointer** (`MenuCarried`), as where the pointer is on a row that's the cursor's, and what's said of a row is what a click takes. It goes to the core and the tape as a pointed row does, and in a list that takes a while to get there it's the row that will be there. With the pointer on no list, in a tab the wheel turns the one that the cursor is in (`TurnUsed`), and the cursor stays, in sight or not. The view stays where the wheel left it until the cursor is on another row, and a row that's pointed at doesn't move it either (`Hold`). A list with `carriesCursor` that's turned with no pointer on it says which row the cursor is to be on: for a menu whose button chooses the cursor's row as it's let go, so that what's chosen is always seen.
- **`<list>.above` and `.below`** are as it will be once it's there. A layout that those change is gone through once more. A list that two elements show has more if either does, and each scrolls by itself: pointed at in one, the other goes to that row.

#### A list that's read

With `"keep": "Reading"` the list goes by what's in sight and not by the cursor, as the journal does. Down goes to the foot of the first row that isn't wholly in sight, and up to the top of the first above, so each press shows something new, and a row that's taller than the list is read a window at a time with nothing passed over. Held, it goes on with no wait. The core knows nothing of that: the model counts the presses down, less those up (`IMenuModel.Steps`), and says which way is held (`Held`), and `MenuScroller.Read` does the rest. It starts with the cursor's row in sight, at the list's foot where that has it. The wheel is a press for each notch. A menu whose list keeps the cursor in sight instead has the same presses go from row to row.

### Rows with places of their own

A list with no `stack` gives each row all of its room, and what's drawn for a row says where it is by the row's values: an `x` by `stops` of its place's number, or an `orbit` by its bearing. A row that has another place glides there, as the list's rows are known by their key. Such a row is pointed at where what's in it is, and the list doesn't scroll.

### A change

`change` has an element go on showing what it showed as something else comes: `{ "on": "page", "ticks": 15, "how": "Slide", "x": 320 }`. `on` is a value, or a list of them, and once one is another, all that's in the element is new. What was in it is kept as it was laid out (`MenuChanger`), goes on pulsing and moving, its 3D scenes and what fades as one with it, and can't be pointed at.

- **`Fade`** has one go as the other comes. Their shares are always a whole one between them.
- **`Slide`** has them side by side, `x` or `y` apart. They go one way as a number in `on` goes up and the other as it goes down. A text or a picture only ever goes up, so a list that wraps round, or a page known by a name, needs a number from its model for which way.
- **Changed again before it's over, all go on at once,** as the original's menus do in the port. One that's come back to is the same one, not a second.
- **`clip`** cuts off what's in the element at its own edges while it changes, and only then, as a page that slides is cut and a long name on it at rest isn't. For one that's always cut, what it's in has a `clip`.
- Its own place and size are there at once as it changes. What's to glide as well is what it's in.
- A menu that comes up again, or that's on another screen, starts with none of what was there.

### The minimap

`map` has an element show the minimap (`MenuMinimap`), in a kind of menu whose model has one (`MenuModel.HasMap`). It's the engine's, as its pieces slide, brighten and fade by rules of their own ([ui](ui.md#the-minimap)). With `whole` it's the whole plan from the element's top left, and otherwise the player's piece is in its middle; what's past the element's edges is cut off, so it needs a `width` and a `height`. Its `scale` makes it larger. It doesn't mark what's seen: `Minimap` in the core does, whatever is drawn.

## Fades and pulses

`MenuRun` goes by its model's ticks (`IMenuModel.Ticks`), which the core counts as it steps, so a menu moves at the game's pace, stops with it, and shows the same at the same tick whenever it's looked at. A fade takes off or puts on 255 over its ticks at each tick and ends once no more than that is left, as the original's widgets fade (`WidgetFade`), so the base's 4.25 is their 60 a tick. One that comes up again as it fades out goes on from there. A pulse goes evenly to its colour and back in its `ticks`, from the tick the page came up at, with a colour of its own at each tick. A pulse with no colour goes to the text's own from the look's `chosen` one. The menus that aren't records yet step theirs as the original does (`MenuPulse`).

It lays out again only when the model's `Version`, the screen's size or the style changes, and draws again only for that, a step of a fade, another colour of a pulse that's showing, or something that moves and is drawn elsewhere for it. A menu that stands still allocates nothing.

## What validation refuses

`MenuRules`, on loading and in the editor, each problem naming its element:

- A parent that isn't there, a ring of them, more than 256 elements or 24 deep, and a name that isn't letters, digits and `_`.
- A share or `fill` of a parent that's itself as large as its content, but for `fill` along a stack; `at` or `pivot` in a stack; `gap` or `align` without one.
- A name the model hasn't, or of the wrong sort, or a row's outside its rows; a list in another's row.
- Numbers out of range: 4,096 pixels either way, a share past its whole, a fade or a pulse past a minute.
- A `size` for a font that's a picture of its letters, or one that isn't from 1 to 1,000.
- `stops` that aren't from the least number to the most, or two at one, or fewer than two; for a value that's one of a few names, one for what it never is, or a number; a size's of both pixels and shares; and a colour with none.
- A moving value where it can't go, with what can go by it. A number for a flag, `is` with a text or a picture, or with a name the value never is, and `otherwise` on anything but a picture.
- An `enter` or `easeBy` with no `glide`, a `color` with no text, and a `fill` over a look's slices.
- `turn` or `scale` with no picture, `tint` with neither that nor a `fill`, `scale` with a size that the picture is drawn at, and a `map` in a menu with no minimap, in a row, or in an element with no size.
- `scroll` with no rows, or with rows side by side, or on a list that's as large as its rows; a `change` that's for nothing, or a slide that goes nowhere; and a `press` for what the model can't be asked for, or for a row outside its list's.
- A text with no look or whose look has no colour; `wrap` with `ellipsis`; a look with both a box and slices.
- A menu in no style, a root that isn't there or is in another element, and a height out of range: 240 to 1,080 for a `Lines` menu, and 100 to 4,096 for a `Native` one.
- A style with no name, or whose lines aren't from 240 to 1,080. A look in place of itself, or of one that gives way to it in its turn, or one with no colour in place of one that has.
- A part that isn't one, that comes round to itself, or that makes the menu more than 1,024 elements or 24 deep in all; what it isn't told and has to be, what it has no parameter for, and what's of another sort; something in an element whose part has no slot; and `slot` or `parameters` in a menu that's no part.
- `ink` with no text, or a `pulse` in it for a look that has none; a colour the game says with `stops` or an `otherwise`; `pace` with `ticks`, or that isn't above 0; and `Reading` with `carriesCursor`.
- A track or a stop that isn't there, a transition the kind hasn't got or that takes more than ten seconds, and transitions in a part. A scene with no size, in a row, of parts the model hasn't, or whose track plays nothing; a request to what's no actor; and a camera that looks at where it is. A `screen` that the kind hasn't got.
- A game with no menu for a kind, or one of another kind, or alongside, one that's no HUD or is the one used.
- A setting or a flag that there isn't, a flag in a kind that doesn't know them, and the button of a setting with no `control`. A setting with no name, one value or over 20, two of one key, a `start` it can't be, or a `control` that's no one button (`SettingRules`).
- Of a menu of a mod's own: a name the kind has already, more than 100 values, commands or a list's names, a beginning or a row that isn't of its sort, a command that takes a row of no list with a cursor, two for one button, and an op that a trigger couldn't run or that has nothing to run it. `values`, `commands`, `opens`, `heldBy` and `sounds` in a menu of any other kind.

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

`aidyn:menu/theatre`, with the look `theatre_film`. `page` is the original's 320 × 240 frame in the middle of the screen, the root in all three styles, with `title`, the list `films`, and the arrows `above` and `below`. `TheatreMenuTests` holds it to 1.0's arithmetic. Seven rows fit, and with more, which only mods can add, it scrolls: the port's, as 1.0 has four and no more. The cursor's pulse goes smoothly over its 28 ticks. The pause menu shows it [on the System tab](#screens).

## The pause menu

`aidyn:menu/pause` is what's round the tabs: the world darkened, the scroll, and where each tab goes. What's on the tabs is [the game's own screens](#screens), and the popups are [over it](#popups-over-a-menu-with-the-mouse). `PauseMenus` in the importer writes it, and [the pause menu's own doc](pause-menu.md#opening-and-closing) has what 1.0 does.

- **`aidyn:menu/scroll` is a part,** for any menu to hold: a `slot` that's cut off at two rollers. Its track `unroll` goes from `below` the screen (1) by `shut` at its middle (45) and `beside` what's in its middle (55) to `open` (84), a line that all four of 1.0's animations are on. `position` moves it with the tabs, and with `opens_right` off its right end stays `beside`. It fades as one picture.
- **Each end is a scene of its own,** with one roller, as one can be held while the other goes on, each with its own camera past the frame.
- **When presses are taken and when it has closed are the core's** (`PauseFrame`), by the tick: 14 ticks for the world to darken, and then the transition's `input`; closed once its tracks have arrived, with 14 more to brighten. It steps the tracks of the menu that's used, whatever its style or what draws it, so a headless game's pause menu takes as long, and a tape needs nothing of it. With `meanwhile` the menu comes up as the world darkens, or goes as it brightens. **No record can keep it shut or open:** a transition is over in ten seconds whatever it says, and with none it takes no time.
- **Closed before it's all the way open,** it turns back from where it is; the System and World tabs' starts from `open`, which is off the screen.
- **The world isn't in it.** `darkness` is black over a world that's drawn on ([runtime](runtime.md)), and a window narrower than 4:3 has the same past the screen's edges (`UiScreen.Beyond`), as `darkness` is the first thing in the menu, plain, and over all of its screen.
- **It has no `fadeOut`** to speak of, as it's gone once the world is bright. A track does that.

## The System tab

Five menus, `aidyn:menu/system`, `options`, `saves`, `naming` and [the Theatre](#the-theatre), which the pause menu, the title and the short pause all show on their `system` [screen](#screens) (`SystemMenusView`). `SystemMenus` in the importer writes them, `SystemMenusTests` holds them to 1.0's arithmetic, and [the pause menu's doc](pause-menu.md#the-system-tab) has what 1.0 does.

- **Each is there twice, by `where` it's up:** elements that begin `paper_` are on the pause menu's paper, in the original's 320 × 240 frame, and those that begin `boxed_` are in a feathered black box, for the title and the short pause. The two have looks of their own (`options_row` and `title_options_row`).
- **A page comes and goes by two [tracks](#tracks),** `quickly` on the paper and `slowly` in a box, 60 and 20 of 255 a tick, as 1.0 has them. The core counts the same ticks (`SystemMenu.Fading`), and takes presses meanwhile.
- **Where a page has scrolled to is the menu's,** as with [any list](#a-list-that-scrolls). A tape from before that still has the wheel's scroll of a page on it (`Pointed.View`), which does nothing.
- **A save's page slides** by a `change` for `turned`, 30 ticks of 1.0's 60, the user's choice ([the slide](pause-menu.md#saving-and-loading)).

**What a menu shows never changes what's allowed.** Saving where the game can't be saved, loading in a battle and fleeing where that's not to be had are refused by the core, whoever asks.

**No mod can lock a player out of a row.** The stick and the keys go through the core's rows whatever a menu shows. While the cursor is on a row that a mod's list or options have no element for, the game's own menu is up in place of it, and the mod's is back once the cursor is on one that it has (`SystemMenusView.Whole`, by `MenuRun.Has`). The list is only asked while it's up itself, as it has no rows under its own pages. So Controls and Quit can always be had, a mod that leaves a row out sees that it did, and nothing of it is the core's or on a tape. An element that's there and can't be seen, being clear or off the screen, counts as there.

## The title and the short pause

`aidyn:menu/title` has the logo, which comes and goes by the model's `logo`, Press Start, and the System tab's `screen` in the middle. The title's fades from black and to a new game are the runtime's, over it. **The intro cards are the game's own** (`cards`), as one of them is a scene with a camera of its own going round it, which no other menu would want of the format. `aidyn:menu/short_pause` has `darkness`, by the core's `dark`, and the same `screen`.

## The Party tab's menus

Seven kinds, all on one `MenuTab` that `PartyViews` makes, for the pause menu and for the editor's previews of a shop, loot, a trainer and the tab: the windows `aidyn:menu/party`, `barter`, `training` and `spoils`, of which one is up; and over it `crafting`, `details` and `hint`, a skill's popup, C-down's details and the help. `PartyMenus` in the importer writes them, and [the pause menu's own doc](pause-menu.md#the-party-tab) has what 1.0 does.

- **What they have alike is in parts,** so a mod that changes one changes it in all of them: `party_page`, the page with the member shown on it; `party_portrait`; `party_list`, a list with its title and `party_arrows`; `party_steps`, the mouse's arrows by the title; a row each, `party_item`, `party_skill`, `party_stat` and `party_spell`; and `party_parchment`. The looks are `party_row`, `party_words`, `party_number`, `party_gain`, `party_loss`, `party_parchment` and its shadow.
- **The portraits are the `party` list,** in a holder of no size, each placed by `place`, how far round it is from the member shown. As the list's rows are known by `number`, another member shown has each `glide` to its next frame, 15 ticks, in and out.
- **What changes over is counted by the core,** as the original starts its tweens whether or not a number comes out another: `member.changes` for the numbers, and `member.worn.<slot>.changes` for each slot. The name goes by `member.number`, and the icons of the aspect and the school by themselves. Gold changes at once.
- **The lists slide** by `list.number`, which goes on up past the last list, so that they always go the way the stick went. A trainer's go with the member's.
- **A list that isn't used,** the pile or the party's items, has no row that's `chosen`, though its cursor is kept in sight (`IMenuModel.IsUsed`). So has a member's beside a trainer's while they haven't what the trainer's cursor is on.
- **The lists are under the parchment,** whose shadow reaches over their left edge, in all but what a battle came to, which has them over it.
- **The veil** is the page's last picture, over everything in the window, as solid as `veil` says.
- **What's said of a row is lines of words, not pictures of them:** `about.lines`, `about.needs` and `about.totals` in the windows, for a menu that shows it beside the list all the time, and the same with no `about.` in `Details`. The windows' are worked out only if a menu asks for them.
- **What's asked for is a button's work.** `member` is refused in a shop and the loot, as C-left is, and everything is while a popup is up. A click on a row is A on it. With the details up a click does nothing.
- **Two places are the main font's though their text is in the slim one,** as the original measured them so: a popup's title is centred, and who gained a level starts, by a text in the other font that isn't drawn.

`PartyMenusTests` holds them to 1.0's arithmetic.

## The World tab

`aidyn:menu/world`, which the importer writes with the next two (`WorldMenus`), with the looks `world_text`, `world_piece`, `world_ring`, `world_place` and `world_place_chosen`. `WorldMenusTests` holds all three to 1.0's arithmetic: every day of the year, every piece of the map, the journal at each tick as it's held and pressed, and every page of every book. The pause menu shows this one and the journal as [screens](#screens) of its own.

- `world` is the whole screen, the root in all three styles, and `page` the original's frame in the middle, with the picture that has the sea, the calendar and an arrow painted in. `before` and `after` are what's at either side of it, which a click goes to the tab of.
- **What's on the map is at its own place:** each row of `pieces` and `towns` is `piece_place` or `town_place`, with no size, so that all of them are at the corner of the page, and in it a picture at the row's `x` and `y`.
- **`day`** is the square's place by the row and the column, and `today`, in it, a pixel or two to the left by which square it is, as 1.0's table has it for a calendar that's painted a little unevenly.
- **`veil`** is the same page with nothing painted in, over all of it as another tab is the one open. It's a picture of its own, `aidyn:image/0xF0DA`, which the importer makes (`PlainImage`, `WorldMenus.PlainPage`).
- **It differs from 1.0** in the ring and the cursor's title pulsing smoothly, as far as 1.0's go and as long. The ring goes on as the tabs slide.

## The journal

`aidyn:menu/journal`, with the looks `journal_entry`, `journal_entry_new` and `journal_arrow`. `journal` is the whole screen, and takes a click anywhere as A; `book` is the original's frame. `entries` is [read](#a-list-thats-read) at 5 units a tick, and `edge_1` to `edge_8` are strips of the book's picture again, over its ends.

**The core keeps which entry the player is at** (`JournalMenu`), by the presses, and when it has gone. The base's list doesn't go by that, as 1.0's shows every entry that a press can bring in, but a mod's can: one that shows an entry at a time has it as `reading.text`.

**It differs from what the port had:** the arrows come in with the book. With nothing new, a list that's up to 15 taller than its room opens at its top rather than its foot, as its last entry is in sight there.

## Books and help

`aidyn:menu/backdrop`, with the looks `backdrop_darkness`, `backdrop_picture`, `backdrop_text` and `backdrop_choice`. It's one menu for every book, sign and help, and each one's own picture and colours are its backdrop's record's (`aidyn:backdrop/n`), so **a book that a mod adds needs no menu**, and a mod's menu for them all has theirs. It's on a screen of its own over the game (`BackdropLayer`), and darkens the world itself.

- `words` is a column with `text`, which is never less than 21 tall, so that the choices are never above y 55, and `choices`, which scroll in what's left above y 205.
- **When the page has gone is the core's** (`BackdropPage`), 5 ticks after the script ends, whatever the menu's `fadeOut` is: one that's longer is cut short.
- **It differs from 1.0** in where the choices are after a page whose list had moved. 1.0 never puts the list back, so a tall text after a short one has its choices 14 under it and not 4. Here they're always 4 under, as they are when that page comes first. The cursor's choice goes smoothly all the way to its colour, where 1.0's turns back a step short, and the list glides to a choice that's out of sight in 8 ticks.

## The battle screen

`aidyn:menu/battle` is everything over the arena but the held menus, and `aidyn:menu/battle_menu` is those. `BattleMenus` in the importer writes both, with the looks `battle_log`, `battle_radar`, `battle_menu_box` and `battle_menu_row`, and [ui](ui.md#the-battle-screen) has what 1.0 does. `BattleScreenMenuTests` holds them to its arithmetic and the user's captures.

**One kind for the screen, and one for the held menus.** A mod can patch any element of the screen by itself, and a HUD of its own moves the portraits, the log and the radar about together, so they're in one menu. A held menu comes and goes, takes the pointer and has a cursor, so it's its own. Sense Aura's lines, and that there's nothing to choose, are [popups](#the-popup) about `Anything`.

- `battle` is the whole screen. `log` is in the middle of its foot, `radar` at the foot on the right, and each side's column is the original's frame against its own edge, so that a wide screen has the columns at its sides.
- **Each side has three lists,** `party_frames`, `party_portraits` and `party_bars` and the enemies' the same, one over another, as 1.0 draws every frame before any portrait. None has a `stack`: a row is a place by its `number`, and where two portraits cross, whoever came into the battle later is over the other (`MenuListInfo.IsDrawnByKey`).
- **A portrait** comes in from the middle by `enter`, glides 60 ticks between places with its own ease each way (`easeBy`), and is on whole pixels (`snap`). Its skull is always over it, clear until they fall, as one that came up then would be its last size at once.
- **The radar's dots** are on an `orbit` by `bearing` and `distance`, held at 20 pixels by the stops' end, a picture for each thing an aim can make of them. The track `beat` goes round by itself, which is what those that a spell takes throb by.
- **Letting the button go chooses the cursor's row,** whatever is drawn, so the list has `carriesCursor`: the wheel brings the cursor along.

**Under Start Early** the menu goes by the frame that's drawn (`BattleDrawing.Frame`), so a portrait goes to a place as the drawing gets there, and what moves goes by the ticks that have been drawn (`BattleDrawing.Drawn`), which never go back or skip. The skull's fade is by the frame's own clock, `down.for`. Where the drawing jumps on in the middle of a slide, 1.0's sums would have the portrait jump along with it, and here it goes on at its pace.

**It differs from 1.0,** besides where the user chose to put it:

- The cursor's colour goes smoothly there and back in 38 ticks, never more than 7 of 255 from 1.0's 20 steps, and the radar's throb moves each tick rather than every 2.
- A popup fades over 4 ticks, as every popup does.
- A bar may be a pixel taller where the health left comes to a whole number of them exactly, and one dot in some thousands is a pixel off, both by the last digit of a sum.
- A menu style that's picked in the middle of a slide has every portrait in its place at once.

## A menu of a mod's own

A menu of the kind `Custom` is a screen the game never had. It says its own model, and ops bring it up. `CustomMenus`, on the `GameState`, has the ones that are up, each a `CustomMenu` with its values and cursors; `GameSession.Menus` steps them and gives them the player's buttons; `CustomModel` is what the menu's elements see, over the trek HUD's model for what's the game's; and `CustomMenuViews` draws them.

- **`values`**, by name, each have a `kind`: `Text`, `Number`, `Flag`, `Image`, `Measure` or `List`. `start` is what it is to begin with. A `List` has a `row`, the names its rows have and their sorts, `rows` to begin with, whether it has a `cursor`, and the `key` its rows are known by. Names may have dots in them, as the game's do.
- **`commands`**: [below](#its-commands).
- **`opens`** is ops that run as it comes up, before it's first drawn, which fill its values.
- **`heldBy`** is whether the game stands still under it: it does unless this is false. Nothing in the HUD moves then, but what a command changes shows there at once: the HUD's values are read as they always are, and its Lua is given one `tick` for each change (`IMenuModel.IsStill`). Under one it doesn't hold, the world goes on, time and wanderers with it, and the player stands where they are, as the buttons are the menu's.

**`menu.open`, `menu.close` and `menu.set`** are the ops. `menu.open` names a menu and may give it `values`; `menu.set` gives the menu that's up one `value`, `to` something or, for a list, `rows`; `menu.close` closes it. They run in a trigger outside a battle and as a script node's effect, and Lua has them as [`menu`](lua.md#menus). In a battle they're refused, by validation and as they're run. An item's use brings one up by the event [`item.used`](events.md#the-events).

**When it comes up.** Asked for by a menu's own op, it comes up over that menu at once. From anywhere else it waits until trek has nothing up, no conversation, message, window or fade, as `world.regate` does, and the game can't be saved while one waits. The pause menu closes by itself where an item used in it asked for one. Up to four are up over one another and eight wait; past that the op is passed over with a warning, so one that opens itself as it opens stops there. It's over trek only: a cut-scene, a cinematic or a battle closes them all, and a command whose op takes over has its menus closed first and what it asked for a tick later.

**Everything of it goes as it closes.** Its values are the core's while it's up, the game can't be saved then, and no save has any of it: what a menu is to remember goes in a flag.

### Its commands

A command has ops to `do`, as a trigger has, with conditions it runs `if`. So a menu can do what a trigger can and no more, and the ops are carried out by the trigger's own code (`Triggers.Do`). It `takes` nothing, a `Row` of its `list`, or a `Share`. A handler run by one is given `menu`, `command`, and `row`, counted from 1, with that row's `values`, or `share`, from 0 to 1.

An element's `press` asks for one, as in any menu. **A pad has no pointer, so a command says which `button` asks for it**: `Accept`, `Details`, `Appraise`, `Left`, `Right`, `TabPrevious` or `TabNext`, by [what they're called in the controls](ui.md#input). One that takes a row is asked with the row under its list's cursor. Up and down move the cursor of the list that has the `focus`; left and right go to the next list with a cursor where there's more than one and no command has them. A command's own sound is its `sound.play`.

**`sounds`** says what it sounds like. Whatever that leaves out is as the game's menus sound (`MenuSounds`): `opens` as a popup's parchment does, `closes` as B does, `cursor`, `choice` as A, and `refused`, for a command whose `if` doesn't hold or that goes wrong, as a wrong cheat code. Each is `{ "sound": … }`, or `{}` for silence. The pointer moves the cursor silently, as in the game's menus, and one that's closed as something else takes the screen goes silently.

**There's always a way out.** B closes the menu, whatever it shows, unless it has a command called `back`, which B asks for instead. If that goes wrong in any way, a handler that fails or an op that's refused, the menu closes all the same. Start closes it at once whatever its commands say, on a press rather than by being held, as the core isn't told how long a button is down.

**What goes wrong is said and passed over**, as a trigger's is, with the menu and the command named: a value that isn't there, with the nearest that is, one of another sort, a text of over 4,000 letters, a list of over 1,000 rows. The value stays as it was.

**On a tape** are the presses, the pointer's rows with the list they're in, and what was asked for. The menu's records aren't, so a tape plays the same under a version of the menu that looks otherwise.

## A menu's Lua

Any menu that's no part can have Lua of its own, the game's kinds among them: for what's folded open, what's moving, a text put together, a list sorted. It's the view's (`MenuLuaHost`, made by `MenuRun`), so it draws and never plays: it reads what the menu shows, sets values of the menu's own, and changes nothing else.

- **`lua`** has the `file`, as a `lua` op names one, and which functions it `has`, of the four in the table. A file that hasn't one it's said to have is a problem.
- **`own`** declares what it sets, by name, as [`values`](#a-menu-of-a-mods-own) are declared. They bind as the model's do. A `Measure` that `moves` may be set at every tick without the menu being laid out again, and goes where a moving value can.
- **`presses`**, in `lua`, are things an element's `press` can ask it for in place of a command of the game's, with what each `takes`. In a `Custom` menu one can have a `button`.

| Function | When |
| --- | --- |
| `opened()` | The menu has come up, before it's first drawn. The file has just run afresh |
| `tick()` | Sixty times a second while it's up; at most ten at once, where it hasn't been drawn for a while |
| `pressed(what)` | One of its `presses`. `what` has `press`, and `row` with `values`, or `share` |
| `pointed(what)` | The pointer has come to be on something else. `what` has `press`, and `list` with `row`, or is nil where it's on nothing |

| It can call | |
| --- | --- |
| `menu.get(name)` | A value of the model's or its own, or [a player's switch or a flag](#a-players-switches), as `setting.mymod:hints`. A list's is all its rows, a table each |
| `menu.get(list, row, name)` | One value of one row, which makes no tables |
| `menu.count(list)`, `menu.cursor(list)` | How many rows there are, and which has the cursor, or nil |
| `menu.set(name, value)` | Sets one of its own, a list's to a list of tables, and with nil to nothing. The menu is laid out again only where it's another than it was |
| `menu.ask(command [, row or share])` | Asks the game for one of the menu's commands. Only in `pressed` and `pointed`, and eight at once at the most |
| `menu.ticks()` | How many ticks it has been up |

**It can't play the game.** What it asks for goes the way a click's does, `GameSession.Ask`, which does only what the player's buttons could then, and is on the tape as asked. Nothing else of it is, so a tape plays the same without it, and a game with nothing drawn runs none of it. `math.random` draws on a stream of its own, not the game's. `MenuLuaTests` lists all that it can reach.

**It keeps what it has between calls,** where [a handler keeps nothing](lua.md#how-a-call-runs). A handler's leavings would be a part of the game that no save has. A menu's never get to the game, and go with the menu: each time it comes up the file runs afresh. What's to last goes in a flag, by a command.

**The sandbox and the budget are the handlers'** ([lua](lua.md#the-sandbox)), with a tenth of the budget for a `tick`. It may keep 200,000 values, counted whenever it has allocated 8 MB more. One that fails in any way stops there, is said once, and doesn't run again while that view of the menu's there: the menu goes on with its own values as they were. A tick that changes nothing takes some ten microseconds and under a kilobyte.

`OwnModel` is how the menu sees it: the model with the menu's own over it, which only a menu that has any is given.

## More than one HUD

The game record's `menus` names the HUD, and `alongside` names others to show with it, by their ID, each with an `order`: `"alongside": { "mymod:menu/tracker": { "order": 1 } }`. Several mods can each add one, as fields of a record merge. Each is a menu of a HUD's kind (`MenuModels.Huds`), `TrekHud` or `Battle`, over the same model as the game's own of that kind. It's drawn over that and under popups, and a battle's under a held menu, the lowest `order` first and then by ID (`HudsAlongside`). They come and go with the game's own, and one alongside a battle goes by the frame that's drawn as that does.

**A HUD knows the game's flags**, so that a tracker needs nothing else: `flag.mymod:took_job` is the flag `mymod:flag/took_job`, set or not. The battle's are as the game has them now, which under Start Early may be a little ahead of what's drawn. A `Custom` menu knows them too, and no other kind does. A part is told what it needs.

### Two mods and one menu

Patches of one menu by several mods add up, and only the same field of the same element is a conflict. A patch does nothing where another mod has the game use a menu of its own in that place, which no conflict says, so `MenusUnseen` finds those: a menu that isn't used, alongside or a mod's own, nor a part in one that is. The game's log says each as it starts, and `mod check` says those of the mod among all that are installed.

## A player's switches

A `setting` record is a switch that a mod gives the player: a `name`; `values`, each a `key` and a `name`, or none for on and off; and which it `start`s at, the first if it doesn't say. `ModSettings` lists them by mod.

- **The options have a page for them, Mods,** under each mod's name in the order the mods load, and `order` within one. With none there's no such page and no way to it ([pause-menu](pause-menu.md#options)).
- **What the player picks is in `settings.json`**, by the setting's ID (`Settings.ModSettings`). It stays there while the mod is gone. One set to a value that its mod no longer has is as it begins.
- **A menu binds one** as `setting.mymod:hints`, which is `mymod:setting/hints`: a flag for one that's on or off, and otherwise a choice, whose names are the `values`' keys. In a text it's what the player reads. Every kind of menu knows them, and parts.
- **Rules don't read one.** Nothing in the core does but the menus and the options, no op or handler can, and none is on a tape: a tape plays the same whatever they are. They're for how things look.
- **`control`** gives one a `key` and a `button`, by [menus' names for them](#buttons-in-a-text), which step it while the player walks about. It's on the Controls page after the game's, under the mod's name, and `{button.setting.mymod:hints}` shows it. Where a control of the game's or of an earlier mod's has the key, it begins with none (`ControlBindings.Offer`). What the player binds it to is kept as the game's controls are, and while the mod's gone too, but for a key they've given to something else since.

`MenuNamed` is how a menu that's shown knows both. It looks at those it was asked for each time it's updated, and has it laid out again when one is otherwise.

## Seen in the editor

[A menu's page](editor.md#a-menus-page) shows one over a `MenuSample`, a model of made-up values. `MenuSituations` has what there is to pick for each kind, in one place, and the first is what a menu opens with. **A new kind of menu adds its own there**, and a test holds each to have every value its model declares. In the HUD's the hour and the camera go round by themselves, unless they're held, and picking another situation has it glide there (`MenuSample.Become`). The Theatre's `many` is a list that scrolls. One with a `MenuPlay` opens, slides and closes by itself, over and over. A part's `tracks` have its own go out and back, as nothing sends them. Any can be held at a tick, with the page's Tick or `mod picture --ticks`, counted from when it came up, or with `--then` from when it went on to another situation. The page, and `hbht-cli mod picture --style`, show it in any style that makes something of it (`MenuStyles.ToSee`).

`MenuRun` keeps every element's place, those that draw nothing among them, only when it's asked to (`keepsPlaces`), as the game has no use for them. `MenuOutline` says what order the elements are listed in, which is the order they're drawn in, so `MenuPlan` goes by it too.

## What's left

What the title's cards, the credits and the captions of a film look like is still the code's. The sample mod replaces no menu yet ([roadmap](../roadmap.md#moddable-menus)).
