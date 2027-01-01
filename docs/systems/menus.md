# Menus as records

A menu is a record: what's in it, where, and how large. The game's own are records too, in the base plugin, so a mod changes one as it changes anything else. Every screen the game draws over the world is one, but the title's cards, the credits and a cinematic's captions ([ui](ui.md), [pause menu](pause-menu.md)). [Making menus](../modding-menus.md) is the guide for a mod's author, and [menu models](menu-models.md) has what each kind of menu knows.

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

**A menu**, such as `aidyn:menu/conversation`, has its `kind`, which says what model it shows; its `resolution`; [`fadeIn` and `fadeOut`](#fades-and-pulses); its [`tracks` and `transitions`](#tracks); its `styles`; and its `elements`. `aidyn:game/0`'s `menus` names the one that's used for each kind.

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
| `press` | [What a click on it asks the game for](menu-models.md#what-a-menu-asks-for) |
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
- **A `Command` is what a press in it asks for:** an element in the part has that parameter's name as its [`press`](menu-models.md#what-a-menu-asks-for), and `with` names one of the commands of the menu that holds it, `"asks": "accept"`. It's asked as if the element were there itself, so one that takes a row needs the part to be in that list's row. Where it isn't told, a click does nothing.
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

The pause menu, the title, the short pause and the editor's windows have the mouse on a screen of theirs, and `MenusOver` (Views) puts the popups over it. What's under them is the first layer. `MenusOver` lies over them all on that screen, draws nothing, and has the mouse first while a popup is up, whichever screen that is on. It says what comes of that through `UiPointer`: `Point` for a row, `Accept` for A, and `Ask` for [a command](menu-models.md#what-a-menu-asks-for), as a `MenuTab` does. The wheel over a question steps its cursor, as its answers don't scroll. The pause menu's screen is as tall and as fine as its record says, and a popup that isn't is on one of its own.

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

A `menulook` is how a box, a picture and a text look: the text's `font`, or with `slim` the game's slim one, whichever that is, `Always` or only where the text is `TooWide` for its element's `maxWidth` in the main one; its `size` and `color`, and a `shadow` under its letters, in a colour and so far off (`x` and `y`, 1 of each unless it says), as solid as the text is; what's different in the row the cursor is on ([`chosen`](#the-cursors-row)); a `box` drawn from numbers or `slices` of a picture ([ui](ui.md#boxes)), not both; and `picture`, the `corners`, `feather`, `ramp` and `tint` of the element's own `image`, with either. A look's `tint` and the element's multiply, so a mod can recolour a picture whose colour goes by the hour. An element doesn't take the look of what it's in. `BoxStyle`, `NineSlice` and `PictureStyle` are in `HBHT.Plugins`, and what the code draws uses the same ones.

**A box's feather goes out past its edge, and a picture's goes in from it,** as there's nothing of a picture past its edge. So a picture's place and size are what the menu says whatever its look is, and what fades is its own border. Without a `picture` an image is drawn as the game's are, to the edges.

Four looks are for what isn't a menu but is text on the screen: `caption`, a cinematic's captions with their box, and `credits_heading`, `credits_name` and `credits_end` (`MenuLooks`). The code lays those out, and a style's looks don't take their place.

**A picture can pulse too:** `picture.pulse` has it go from the look's `tint` to another `color` and back in so many `ticks`. In a row that the cursor is on it starts as the cursor comes to it, as a text's does, and anywhere else it goes by the menu's own ticks.

#### The cursor's row

A look's `chosen` is what it is in the row the cursor is on: a `color` for the text, a `pulse` of it toward another `color` and back in so many `ticks`, a `box` in place of the look's own box or slices, and a `picture` in place of its own `picture`. What it doesn't say is as it is anywhere else. So a row that's lit is one element, and not two of which one is there at a time. A look with only `chosen.box` has a box in the cursor's row alone. It's any element in the row that has it, not only the row's own (`MenuPlan.LookParts`).

#### One of several

An element's `look`, and its `image`, can go by a value that's one of a few names, or by a flag: `{ "bind": "where", "stops": [["Trek", "aidyn:menulook/options_row"], ["Title", "aidyn:menulook/title_options_row"]] }`. There's nothing between two of them, a name that's left out is as the first, and a flag's are at 0 and 1. A style's `looks` take the place of whichever comes of it. Each is a look the element uses (`MenuValues.All`), so all of them are checked, followed as a look is given another ID, and said where a look says what uses it.

### Ink

An element's `ink` has its text in colours in place of its look's: `color`, the text's own; `chosen`, what that is in the cursor's row; `pulse`, what the cursor's row goes toward, in the ticks that the look's `chosen.pulse` has; and `shadow`, with `shadowX` and `shadowY`. Each is a colour, or goes by a value's `stops`, as a held menu's rows go by what they are, or is one that the game says. Those are data and not the menu's, as each book has its own, and are of the kind `Color`: `{ "color": { "bind": "color" }, "shadow": { "bind": "shadow" } }`. A shadow the game has none of is no shadow, whatever the look has. The rest of the look stays, its font among it, so a style can still change that. `tint` takes such a colour as well.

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

**Where it's so much for each one of a number,** that's `each`, and `from` what it is at 0, or 0 if it isn't said: `{ "bind": "ally.number", "from": -10, "each": 28 }` is 18 for the first and 46 for the second. Both can be fractions, and what comes of them is whole where the property is, as with stops. For a size they're pixels, or both shares: `{ "bind": "member.health", "each": "100%" }`. Anything that can go by stops can have it but a colour, a look and a picture, and it can't be with `stops`. It has no ends to stay at, so a number that goes past what's wanted is one for stops.

**Some values move.** The way the camera looks and the hour are different at every frame, so a menu isn't laid out again for them (`MenuValueInfo.IsMoving`): the model's `Version` doesn't go up, and they're asked for as the menu is drawn (`IMenuModel.Moving`). A list's rows can have some too. So only what's worked out then can go by one: `opacity`, `tint`, `fill`, `shift`, `orbit`, `turn`, `clip`, a `scene`'s `x` and `turn`, and a `screen`'s `veil`. Those go by any other number too, and so do `x`, `y`, `width`, `height` and their least and most.

In the form and on the command line a bound value is typed on one line, `{speaker.portrait} or aidyn:image/0x0125`, `{raised} 0: 42; 1: -14`, `{ally.number} from -10 each 28` and `{where} Trek: aidyn:menulook/options_row; Title: aidyn:menulook/title_options_row`, and a size as `120`, `50%`, `content` or `fill`. A look or a picture in the form is picked as any [link](editor.md#the-form) is, and its `{ }`, or a brace typed on it, opens the line to type.

## Models

What each kind of menu can show and ask for is in [menu models](menu-models.md): a table for each kind, by name, and [the commands](menu-models.md#what-a-menu-asks-for).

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
- **`ease`** is how a glide goes, and a [scroll](#a-list-that-scrolls) and a [change](#a-change): `Even`, `Out`, fast at first, or `InOut`, slow at both ends. Those two are the curves of the original's tweens (`MenuEasing`). An element has one for all it does, but `easeBy` has others for its glide's `x`, `y`, `width` and `height`.
- **`enter`** is where its glide brings it from as it comes to be there: an `x` and a `y` in what it's in, a `width`, a `height` and an `opacity`, any of them. That's as the menu comes up, or as its row or what it's in does. One that's made part way in, as a battle's can be, is as far on as it would be. Another style has it there at once.
- **`snap`** has its place, its size and its orbit on whole units, down for the first two and toward the middle for the orbit, as the original's integers are.

A `Lines` menu's boxes and pictures are drawn on quarters of a unit, as 1.0 hands its pictures to the hardware, and its text and the minimap's pieces on whole ones. A native menu's are where they are, its letters on the window's pixels.

### A list that scrolls

`scroll` on the element with `rows` cuts them off at its padding. It needs a height, or a most, and a width, as it's laid out by those of its rows that are in sight alone; `stack` is `Column`. A list with a cursor keeps the cursor's row in sight, and one with none is [scrolled freely](#a-list-thats-scrolled-freely), by its `pace`.

| Field | |
| --- | --- |
| `ticks` | How long it takes to be at rest, however far it has to go, 0 for at once, by the element's `ease` |
| `pace` | For a list with no cursor: how many units it goes in a tick while up or down is held |
| `keep` | `InSight`, only as far as the cursor's row needs, or `Middle`, with it in the middle but near the ends |
| `ends` | Room before the first row and after the last, which goes by with them, for edges that fade |
| `step` | Has it stop only at every so many units, such as a row and its gap, so that no row is cut in two. For `Middle` that's how the game's own pages go |
| `carriesCursor` | Has the wheel bring the cursor along where the pointer is on no row, to the nearest that's wholly in sight. Otherwise it leaves the cursor where it is |

- **The core knows the cursor's row and no more,** or for a list with none, which way is held. Where the view is belongs to `MenuScroller`, and is in no save and on no tape.
- **Rows can be of any height,** a heading in one and a wrapped text in another. One that's taller than the window is seen from its top.
- **Every row is measured, once** for as long as what's in it says the same, and only those that will be in sight on the way are laid out. So one of thousands costs a look at each row's values when the menu changes, and nothing else.
- **It begins at its first row, and with the cursor's in sight,** each time the menu starts on something new (`IMenuModel.StartedFrom`), whatever it was left at.
- **Pressed again on its way, it goes on from there** and the ways add up. One that's further than two windows starts two windows off, as nothing in between could be read.
- **The wheel** turns the list that's under the pointer, a `step` or a row for a notch (`MenuRun.Turn`). **The cursor goes to the row that comes under the pointer** (`MenuCarried`), as where the pointer is on a row that's the cursor's, and what's said of a row is what a click takes. It goes to the core and the tape as a pointed row does, and in a list that takes a while to get there it's the row that will be there. With the pointer on no list, in a tab the wheel turns the one that the cursor is in (`TurnUsed`), and the cursor stays, in sight or not. The view stays where the wheel left it until the cursor is on another row, and a row that's pointed at doesn't move it either (`Hold`). A list with `carriesCursor` that's turned with no pointer on it says which row the cursor is to be on: for a menu whose button chooses the cursor's row as it's let go, so that what's chosen is always seen.
- **`<list>.above` and `.below`** are as it will be once it's there. A layout that those change is gone through once more. A list that two elements show has more if either does, and each scrolls by itself: pointed at in one, the other goes to that row.

#### A list that's scrolled freely

A list with no cursor is a page to read, as the journal is: it moves by `pace` for as long as up or down is held and stops where it is once let go, with no row chosen or stopped at. `ticks`, `keep`, `step` and `carriesCursor` go by a cursor, so validation refuses them here.

- **It's up to its pace in 6 ticks and stops in 6** (`MenuFreeScroll`), and it slows down the same way before either end, so nothing starts, stops or lands with a jolt.
- **A tap goes on for 6 ticks** however short it is (`ScrollHold`), which comes to six times the pace: 36 units in the journal, about three lines. A key's own repeats while it's held add nothing.
- **The wheel** sends it on by a quarter of what's in sight for a notch, fast at first, and notches add up. In a tab, one with the pointer on no list turns it too, if no list has a cursor in use.
- **It starts** with the row in sight that the model says (`IMenuModel.Start`), at the top or as near as the list's end lets it be, and stays there till the player moves it.
- **Its rows aren't pointed at,** so a click on them is whatever a click on what they're in is.
- **Which way is held is the model's to say** (`IMenuModel.Held`). The journal's does, and a menu of a mod's own does while none of its lists has a cursor. In any other kind up and down have something else to do, so there only the wheel moves such a list.

### Rows with places of their own

A list with no `stack` gives each row all of its room, and what's drawn for a row says where it is by the row's values: an `x` by `stops` of its place's number, or an `orbit` by its bearing. A row that has another place glides there, as the list's rows are known by their key. Such a row is pointed at where what's in it is, and the list doesn't scroll.

### A change

`change` has an element go on showing what it showed as something else comes: `{ "on": "page", "ticks": 15, "how": "Slide", "x": 320 }`. `on` is a value, or a list of them, and once one is another, all that's in the element is new. `ticks` can go by a value as the fades can, `{ "bind": "where", "stops": [["Trek", 5], ["Title", 13]] }`, and is what that is as of now. What was in it is kept as it was laid out (`MenuChanger`), goes on pulsing and moving, its 3D scenes and what fades as one with it, and can't be pointed at.

- **`Fade`** has one go as the other comes. Their shares are always a whole one between them.
- **`Slide`** has them side by side, `x` or `y` apart. They go one way as a number in `on` goes up and the other as it goes down. One of a few names goes up to a later one in its table and down to an earlier. A text or a picture only ever goes up, so a list that wraps round needs a number from its model for which way.
- **Changed again before it's over, all go on at once,** as the original's menus do in the port. One that's come back to is the same one, not a second.
- **`clip`** cuts off what's in the element at its own edges while it changes, and only then, so what hangs over them at rest isn't cut. For one that's always cut, what it's in has a `clip`.
- Its own place and size are there at once as it changes. What's to glide as well is what it's in.
- A menu that comes up again, or that's on another screen, starts with none of what was there.

### The minimap

`map` has an element show the minimap (`MenuMinimap`), in a kind of menu whose model has one (`MenuModel.HasMap`). It's the engine's, as its pieces slide, brighten and fade by rules of their own ([ui](ui.md#the-minimap)). With `whole` it's the whole plan from the element's top left, and otherwise the player's piece is in its middle; what's past the element's edges is cut off, so it needs a `width` and a `height`. Its `scale` makes it larger. It doesn't mark what's seen: `Minimap` in the core does, whatever is drawn.

## Fades and pulses

`MenuRun` goes by its model's ticks (`IMenuModel.Ticks`), which the core counts as it steps, so a menu moves at the game's pace, stops with it, and shows the same at the same tick whenever it's looked at. `fadeIn` and `fadeOut` are whole ticks, at once where they're left out, and can go by a value as anything else that's a number can, but for one that moves: `{ "bind": "where", "stops": [["Trek", 5], ["Title", 13]] }`. A fade is even: gone at 0, and whole after just its ticks. One that's turned back on its way goes on from where it was at the same rate. The game's own waits, as for a popup's closing, are the core's and go by no menu's fade. A pulse goes evenly to its colour and back in its `ticks`, from the tick the page came up at, with a colour of its own at each tick. A pulse with no colour goes to the text's own from the look's `chosen` one.

It lays out again only when the model's `Version`, the screen's size or the style changes, and draws again only for that, a step of a fade, another colour of a pulse that's showing, or something that moves and is drawn elsewhere for it. A menu that stands still allocates nothing.

## What validation refuses

`MenuRules`, on loading and in the editor, each problem naming its element:

- A parent that isn't there, a ring of them, more than 256 elements or 24 deep, and a name that isn't letters, digits and `_`.
- A share or `fill` of a parent that's itself as large as its content, but for `fill` along a stack; `at` or `pivot` in a stack; `gap` or `align` without one.
- A name the model hasn't, or of the wrong sort, or a row's outside its rows; a list in another's row.
- Numbers out of range: 4,096 pixels either way, a share past its whole, a fade or a pulse past a minute.
- A `size` for a font that's a picture of its letters, or one that isn't from 1 to 1,000.
- `stops` that aren't from the least number to the most, or two at one, or fewer than two; for a value that's one of a few names, one for what it never is, or a number; a size's of both pixels and shares; and a colour, a look or a picture by a flag with none, or a flag's anywhere but at 0 and 1.
- `from` without `each`, either with `stops`, for one of a few names or for a colour, one in pixels and the other a share, a share for what's no size, and either past 36,000.
- A moving value where it can't go, with what can go by it. A number for a flag, `is` with a text or a picture, or with a name the value never is, and `otherwise` on anything but a picture, and a look or a picture by what's neither a flag nor one of a few names.
- An `enter` or `easeBy` with no `glide`, a `color` with no text, and a `fill` over a look's slices.
- `turn` or `scale` with no picture, `tint` with neither that nor a `fill`, `scale` with a size that the picture is drawn at, and a `map` in a menu with no minimap, in a row, or in an element with no size.
- `scroll` with no rows, or with rows side by side, or on a list that's as large as its rows; a `change` that's for nothing, or a slide that goes nowhere; and a `press` for what the model can't be asked for, or for a row outside its list's.
- A text with no look or whose look has no colour; `wrap` with `ellipsis`; a look with both a box and slices.
- A menu in no style, a root that isn't there or is in another element, and a height out of range: 240 to 1,080 for a `Lines` menu, and 100 to 4,096 for a `Native` one.
- A style with no name, or whose lines aren't from 240 to 1,080. A look in place of itself, or of one that gives way to it in its turn, or one with no colour in place of one that has.
- A part that isn't one, that comes round to itself, or that makes the menu more than 1,024 elements or 24 deep in all; what it isn't told and has to be, what it has no parameter for, and what's of another sort; something in an element whose part has no slot; and `slot` or `parameters` in a menu that's no part.
- `ink` with no text, a `pulse` in it for a look that has none, or a `chosen` where there's no cursor's row; a colour the game says with `stops` or an `otherwise`; a `pace` that isn't above 0, or on a list with a cursor; and a list with none that has no `pace`, or has what goes by a cursor.
- A track or a stop that isn't there, a transition the kind hasn't got or that takes more than ten seconds, and transitions in a part. A scene with no size, in a row, of parts the model hasn't, or whose track plays nothing; a request to what's no actor; and a camera that looks at where it is. A `screen` that the kind hasn't got.
- A game with no menu for a kind, or one of another kind, or alongside, one that's no HUD or is the one used.
- A setting or a flag that there isn't, a flag in a kind that doesn't know them, and the button of a setting with no `control`. A setting with no name, one value or over 20, two of one key, a `start` it can't be, or a `control` that's no one button (`SettingRules`).
- Of a menu of a mod's own: a name the kind has already, more than 100 values, commands or a list's names, a beginning or a row that isn't of its sort, a command that takes a row of no list with a cursor, two for one button, and an op that a trigger couldn't run or that has nothing to run it. `values`, `commands`, `opens`, `heldBy` and `sounds` in a menu of any other kind.

**The game refuses to start with a mod whose menu has a problem,** as with any other ([plugins](plugins.md)). The editor goes on: a patch with something in it that can't be read doesn't apply, a menu that can't be had gives way to the base game's (`MenuPlan.Used`), and one that can be read but not worked out loses the elements that are in nothing, with a share of nothing taken as 0. One with no root to go by shows every element that's in no other. Laying out never throws, and always ends: `MenuLayoutTests` gives it thousands of random menus and texts.

## The conversation box

`aidyn:menu/conversation`, with the looks `conversation_box`, `conversation_line`, `conversation_choice` and `conversation_portrait`, which the importer writes (`Menus` in `HBHT.Rom/Engine`) from what 1.0's code lays out ([ui](ui.md#the-conversation-box)). `ConversationMenuTests` holds its texts to 1.0's arithmetic on every page of every conversation, at three sizes.

- It has an entry for each of the game's three styles, 240, 360 and 480 lines tall, all with the root `box`.
- `box` is the band, `words` the column in it with the `line` and the `choices`, and `portrait` the frame and whoever speaks, or who's choosing while the choices are up alone, always at the top of the box.
- **It differs from 1.0** while the choices are up alone, as 1.0 leaves the portrait where the line had put it, whatever size the box is by then. It differs too in a line of 21 or more on its own, which no conversation has: 1.0 starts one at y 180 and lets it run off the foot of the screen, and here the box stops at the top of the screen and the line starts there.
- **The cursor's choice pulses smoothly,** the user's choice, all the way to its colour and back in 92 ticks, which is how long 1.0's takes: that goes a step every 2 ticks, of a 24th of the way in whole numbers, and turns back a step short. The two stay in step, and no channel is ever more than 22 of 255 from 1.0's.

## The trek HUD

`aidyn:menu/trek_hud`, with the looks `hud_ring`, `hud_moon`, `hud_sun`, `hud_letter`, `hud_portrait` and `hud_minimap`, whose tints are its pictures' colours. `TrekHudMenuTests` holds it to 1.0's arithmetic ([ui](ui.md#the-trek-hud)) for every minute of a day, all round the compass, and in every chunk that has a piece of a minimap.

- `hud` is the whole screen, the root in all three styles, and `sundial`, `party`, `compass` and `minimap` are each kept to their own part of its foot.
- **The sun** is two pictures, `sun` and `sun_by_night`, on one `orbit` that goes round twice in 24 hours, each seen by its `tint`'s stops.
- **A letter** of the compass is on an `orbit` whose angle is its own way less the `heading`, and as solid as the camera looks its way.
- **`plan`** is the minimap in its box, and `plan_edges` the dark vignette over it. All of them glide in 28 ticks, as `party` does.

**It differs from 1.0** only on its way from one place to another. It moves every tick, where 1.0's moves every 2, a rendered frame. The minimap's box may be a pixel and a half from 1.0's, which cuts its edges to whole pixels one by one. A minimap turned back half way keeps its pace, as the portraits do, where 1.0's takes its 28 ticks from there. And where the player goes into another floor's piece as the minimap is growing or shrinking, the new plan goes with the box, and 1.0's is where it will end up before the box is. Some letters are a quarter of a pixel off, at the few headings where their place is that near to the next quarter.

## The popup

`aidyn:menu/popup`, with the looks `popup_box`, `popup_message`, `popup_question` and `popup_answer`. `PopupMenuTests` lays out every text the game puts in one. The rules are [the map objects'](map-objects.md#popups) over the world, and [the pause menu's](pause-menu.md#the-party-tabs-actions) there.

- `popup` is the whole screen, the root in all three styles. In its middle is `message`, which is as wide as its text up to 180, or if there are answers `question`, always 180 wide, with `question_text` over the `answers`. A question that says nothing, as Quit Game's with nothing to lose, is its answers alone. Every popup is one of the two, whatever it's `about`, which is there for a mod to go by.
- **When it takes presses and when it's gone are the core's.** Over the world (`TrekPopup.IsOpen`, `IsGone`) that's 4 ticks after it comes up and 4 after the press that closes it. In the pause menu (`MenuOverlay`) a message takes them after 3 and holds what's under it for 3, and a question takes them at once. The menu's own `fadeIn` and `fadeOut` only draw. The base's are 4 ticks too, so it's whole when it opens. One with a longer `fadeOut` goes on fading after the core has dropped it, over a game that's going again.
- **The one leaving is under the one that's up:** two runs of one menu, each over its own popup (`PopupMenus`), as a question's answer may bring up a message at once.
- **It differs from 1.0** in fading every tick rather than every 2, and in the pause menu in 4 ticks rather than 3, with the questions fading too, the user's choice. The cursor's answer pulses smoothly in 76 ticks, as long as 1.0's takes, and is never more than 25 of 255 from it. 1.0 also has a size, a gap or a colour of its own for what a trap did, what was made, what must be taken, the save questions and how many to sell, and here they're all alike. A long answer goes on under itself, where 1.0's would be over the next, and none of the game's is that long.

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

Five menus, `aidyn:menu/system`, `options`, `saves`, `naming` and [the Theatre](#the-theatre), which the pause menu, the title and the short pause all show on their `system` [screen](#screens) (`SystemMenusView`). `SystemMenus` in the importer writes them, `SystemMenusTests` holds them to where they're to be, and [the pause menu's doc](pause-menu.md#the-system-tab) has what 1.0 does.

- **Each is one set of elements, on the paper and in a box.** On the pause menu's paper it's in the original's 320 × 240 frame, and for the title and the short pause in a feathered black box, and where a thing is in the one, it is in the other. What's otherwise goes [by `where`](#one-of-several): each look, as `options_row` and `title_options_row`, the arrows' colour, and for the options how tall they are and how far right, as on the paper a roller covers as far as x 66. `system_box` is the look behind each, which has nothing in it on the paper.
- **A page comes and goes by `fadeIn`, `fadeOut` and a [change](#a-change)'s `ticks`,** each by `where`: 5 on the paper and 13 in a box, for 1.0's 60 and 20 of 255 a tick. The core counts the same ticks (`SystemMenu.Fading`), and takes presses meanwhile.
- **Where a page has scrolled to is the menu's,** as with [any list](#a-list-that-scrolls). An older tape has the wheel's scroll of a page on it (`Pointed.View`), which does nothing.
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

`PartyMenusTests` holds them to 1.0's arithmetic.

## The World tab

`aidyn:menu/world`, which the importer writes with the next two (`WorldMenus`), with the looks `world_text`, `world_piece`, `world_ring`, `world_place` and `world_place_chosen`. `WorldMenusTests` holds all three to 1.0's arithmetic: every day of the year, every piece of the map, the journal at each tick as it's held and pressed, and every page of every book. The pause menu shows this one and the journal as [screens](#screens) of its own.

- `world` is the whole screen, the root in all three styles, and `page` the original's frame in the middle, with the picture that has the sea, the calendar and an arrow painted in. `before` and `after` are what's at either side of it, which a click goes to the tab of.
- **What's on the map is at its own place:** each row of `pieces` and `towns` is `piece_place` or `town_place`, with no size, so that all of them are at the corner of the page, and in it a picture at the row's `x` and `y`.
- **`day`** is the square's place by the row and the column, and `today`, in it, a pixel or two to the left by which square it is, as 1.0's table has it for a calendar that's painted a little unevenly.
- **`veil`** is the same page with nothing painted in, over all of it as another tab is the one open. It's a picture of its own, `aidyn:image/0xF0DA`, which the importer makes (`PlainImage`, `WorldMenus.PlainPage`).
- **It differs from 1.0** in the ring and the cursor's title pulsing smoothly, as far as 1.0's go and as long. The ring goes on as the tabs slide.

## The journal

`aidyn:menu/journal`, with the looks `journal_entry`, `journal_entry_new` and `journal_arrow`. `journal` is the whole screen, and takes a click anywhere as A; `book` is the original's frame. `entries` is [scrolled freely](#a-list-thats-scrolled-freely) at 6 units a tick, and `edge_1` to `edge_8` are strips of the book's picture again, over its ends.

**The pace is the port's,** picked so that a long journal is quick to go through: what's in sight goes by in about half a second, all 71 of the game's entries in some ten, and a hundred in about fifteen.

**The core keeps which way it's scrolled** (`JournalMenu`), by the presses and what's held, and when the journal has gone. Where it's scrolled to is the menu's.

The arrows come in with the book. It opens with the newest entry in sight, which as the last is at its foot, or with nothing new at its foot.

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

The title's cards, the credits and the captions of a film are laid out by the code, and only their looks are records.
