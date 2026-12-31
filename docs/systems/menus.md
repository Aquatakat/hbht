# Menus as records (roadmap, Moddable menus)

A menu is a record: what's in it, where, and how large. The game's own are records too, in the base plugin, so a mod changes one as it changes anything else. The conversation box is the first, and the rest follow a screen at a time ([roadmap](../roadmap.md#moddable-menus)); until then they're views of their own ([ui](ui.md), [pause menu](pause-menu.md)). [Making a mod](../modding.md#menus) has the format for a mod's author.

| Part | Where | What it does |
| --- | --- | --- |
| The records | `HBHT.Plugins`: `MenuRecord`, `MenuElement`, `MenuStyleRecord`, `MenuLookRecord` | The format, its merging and its checks (`MenuRules`) |
| The styles there are | `HBHT.Core/Menus`: `MenuStyles`, `PickedMenuStyle` | What the options list, and which style answers to one that isn't there |
| The models | `HBHT.Plugins`: `MenuModels` | What each kind of menu can show, by name, declared once |
| The core's state | `HBHT.Core`: for a conversation, `DialogueBox` | What's true: the page, what's up of it, the cursor. No place, size, colour or fade |
| A model filled | `HBHT.Core/Menus`: `IMenuModel`, `ConversationModel` | The state by the models' names, and the ticks it came up and changed at |
| The running part | `HBHT.Core/Menus`: `MenuRun`, over `MenuPlan` and `MenuLayout` | Lays the menu out, fades and pulses it, and says what's under a point. No Godot in it |
| The view | `HBHT.Views`: `MenuView` | Draws any menu's pieces, in the game and the editor |

**A menu asks and never writes.** It reads its model. A press goes to the game as it does with no menu at all, and a pointer says which row it's on, which the session puts the cursor on ([ui](ui.md#input)). So nothing of a menu is in a save or a tape, a tape replays the same under any mod's menu, and a conversation can be got through whatever its menu shows: A is the core's. A menu that draws no list has nothing to aim at, so a click anywhere on it is A.

## The records

**A menu**, such as `aidyn:menu/conversation`, has its `kind`, which says what model it shows; its `resolution`; `fadeIn` and `fadeOut` in ticks; its `styles`; and its `elements`. `aidyn:game/0`'s `menus` names the one that's used for each kind.

**`resolution`** is `Lines`, drawn in as many lines as its [style](#styles) is tall and scaled up by the player's filter, or `Native`, drawn at the window's own pixels ([ui](ui.md#a-native-screen)). The layout is the same either way, in whole units of the menu's own. A menu that's native, or whose height isn't the lines of the screen it would share with the views that aren't records, is on a screen of its own straight over that (`MenuView.PutOn`), which isn't drawn while nothing of the menu shows (`UiScreen.IsResting`).

**`elements`** is one flat map by name, each naming its `parent`, rather than a tree. So two mods can patch one menu: a map's objects merge by their fields ([plugins](plugins.md)), and only the same field of the same element conflicts, as `elements.box.y`. `null` takes an element out.

| Fields | |
| --- | --- |
| `parent`, `order` | The element it's in, or the screen, and its place among those in there: by `order`, then by name |
| `at`, `pivot`, `x`, `y` | Where it is |
| `width`, `height`, `minWidth`, `maxWidth`, `minHeight`, `maxHeight` | How large |
| `stack`, `gap`, `align` | Puts what's in it side by side or one under another |
| `padding`, `margin` | Room inside its edges and outside them, by side |
| `rows` | Has what's in it drawn once for each row of a list |
| `visible`, `opacity`, `clip` | Whether it's there, how solid it is, and whether it cuts off what's in it |
| `look`, `image`, `text`, `wrap`, `ellipsis`, `textAlign` | What it shows |

There's no type of element: any can have a box, a picture, a text and others in it, drawn in that order.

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

A `menulook` is how a box, a picture and a text look: the text's `font`, `size` and `color`; what's different in the row the cursor is on (`chosen`: a `color`, and a `pulse` toward another `color` and back, in so many `ticks`); a `box` drawn from numbers or `slices` of a picture ([ui](ui.md#boxes)), not both; and `picture`, the `corners`, `feather` and `ramp` of the element's own `image`, with either. An element doesn't take the look of what it's in. `BoxStyle`, `NineSlice` and `PictureStyle` are in `HBHT.Plugins`, and what the code draws uses the same ones.

**A box's feather goes out past its edge, and a picture's goes in from it,** as there's nothing of a picture past its edge. So a picture's place and size are what the menu says whatever its look is, and what fades is its own border. Without a `picture` an image is drawn as the game's are, to the edges.

### Values

A text names what it shows in braces, `{speaker.name}`. There's no way to write a brace that isn't one. What a name stands for is put in as it is and not looked through again. A picture is an ID, or `{ "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" }`. `MenuValue<T>` is the one shape for a property that can be bound; only `image` is one so far, as no model has a number or a colour to give. `visible` goes by whether there's any of something: a flag that's on, or a text, picture, number or list that isn't empty, 0 or none. There are no expressions.

In the form and on the command line a bound value is typed on one line, `{speaker.portrait} or aidyn:image/0x0125`, and a size as `120`, `50%`, `content` or `fill`.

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

A new kind of menu needs a member of `MenuKind`, its model in `MenuModels`, an `IMenuModel` that fills it, situations to [show it in](#seen-in-the-editor), and a menu in the base plugin that `aidyn:game/0` names. `MenuRules` then refuses a game without one.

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

## Fades and pulses

`MenuRun` goes by its model's ticks (`IMenuModel.Ticks`), which the core counts as it steps, so a menu moves at the game's pace, stops with it, and shows the same at the same tick whenever it's looked at. A fade takes off or puts on 255 over its ticks at each tick and ends once no more than that is left, as the original's widgets fade (`WidgetFade`), so the base's 4.25 is their 60 a tick. One that comes up again as it fades out goes on from there. A pulse goes evenly to its colour and back in its `ticks`, from the tick the page came up at, with a colour of its own at each tick. The menus that aren't records yet step theirs as the original does (`MenuPulse`).

It lays out again only when the model's `Version`, the screen's size or the style changes, and draws again only for that, a step of a fade or another colour of a pulse that's showing. A menu that stands still allocates nothing.

## What validation refuses

`MenuRules`, on loading and in the editor, each problem naming its element:

- A parent that isn't there, a ring of them, more than 256 elements or 24 deep, and a name that isn't letters, digits and `_`.
- A share or `fill` of a parent that's itself as large as its content, but for `fill` along a stack; `at` or `pivot` in a stack; `gap` or `align` without one.
- A name the model hasn't, or of the wrong sort, or a row's outside its rows; a list in another's row, or with no `stack`.
- Numbers out of range: 4,096 pixels either way, a share past its whole, a fade or a pulse past a minute.
- A `size` for a font that's a picture of its letters, or one that isn't from 1 to 1,000.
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

## Seen in the editor

[A menu's page](editor.md#a-menus-page) shows one over a `MenuSample`, a model of made-up values. `MenuSituations` has what there is to pick for each kind, in one place, and the first is what a menu opens with. **A new kind of menu adds its own there**, and a test holds each to have every value its model declares. The page, and `hbht-cli mod picture --style`, show it in any style that makes something of it (`MenuStyles.ToSee`).

`MenuRun` keeps every element's place, those that draw nothing among them, only when it's asked to (`keepsPlaces`), as the game has no use for them. `MenuOutline` says what order the elements are listed in, which is the order they're drawn in, so `MenuPlan` goes by it too.

## What's left

Only what the conversation box needs is here. Scrolling lists, components with slots, transitions other than a fade, 3D scenes, presses and Lua come with the menus that need them ([roadmap](../roadmap.md#moddable-menus)). Backdrops and the help menu keep their own view until then.
