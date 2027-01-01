# Making menus

Nearly everything the game draws over the world is a **menu**: the conversation box, the HUD, the popups, the title, the pause menu and all its pages, shops, books and the battle screen. Each is a record that a mod can change a little, change wholly, or put another in the place of, and a mod can add menus the game never had. This guide goes from the smallest change to a whole screen. [Making a mod](modding.md) has what a mod is, its files and IDs, and how to begin one.

| To | Read |
| --- | --- |
| Move, resize or recolour something | [By sight](#changing-one-by-sight), [by its fields](#changing-one-by-its-fields), [looks](#how-things-look) |
| Give the player another set of colours to pick | [A style](#a-style-to-pick) |
| Redo a screen of the game's | [One in the game's place](#one-in-the-games-place), then its own part of [screen by screen](#screen-by-screen) |
| Add a screen, such as a shop's order book | [A screen of your own](#a-screen-of-your-own) |
| Add something small to the HUD | [Something alongside the HUD](#something-alongside-the-hud) |
| See what you've made | [Trying it](#trying-it) |

The examples are of a mod whose ID is `mymod`, and go in a file of its `records` folder, any name ending in `.json`. Each stands by itself, but where it says it goes on from another. In place of a file, `hbht-cli mod write example.json -m mymod` takes one in and says what's wrong with it.

The sample mod in [`mods/sample`](../mods/sample) has one of each of the last two, small and commented: `ledger.json` and `tally.json`.

## What a menu is

- **A menu** is a record such as `aidyn:menu/conversation`. It's made of **elements**, each with a name, such as `box`, `portrait` and `line`. An element can have a box, a picture, a text and other elements in it, and that's all there is to build with.
- **How an element looks**, its colours, its font, its border, is in another record, a **menu look**, such as `aidyn:menulook/conversation_box`. Several elements can share one.
- **What a menu shows**, the game tells it, by name: `{line}` in a text is what's being said. Each kind of menu knows its own names, and [the tables](systems/menu-models.md) have them all.
- **A style** is what the player picks as *Menu Style* in the options: the game's three sizes, and any that mods add.

**A menu is only how something looks.** The game still decides what's said, which choices there are and what a press does. So a menu of yours can't break a conversation or a shop, and a save doesn't mind which menus it was made with.

These are the game's, each with `aidyn:menu/` before it:

| On the screen | Its menus |
| --- | --- |
| Exploring | `trek_hud`, `conversation`, `popup` |
| In a battle | `battle`, `battle_menu` |
| The pause menu | `pause`, which is what's round the tabs, and `scroll` |
| Its System tab | `system`, `options`, `saves`, `naming`, `theatre` |
| Its Party tab | `party`, `details`, `crafting`, `hint` |
| In the Party tab's place | `barter` for shops and loot, `training`, `spoils` after a battle |
| Its World tab | `world`, `journal` |
| Before the game, and Start in a battle or a cut-scene | `title`, `short_pause` |
| Books, plaques and help | `backdrop` |

## Changing one by sight

With [a mod open in the editor](modding.md#in-the-editor), find `menu/conversation` in the list and open it. Its **Preview** shows it as the game draws it, and is where you change it. The first list above it is what's being said: a short line, a long one, choices, someone with no portrait. The last is the [style](#a-style-to-pick) it's in. The list beside it has every element, also those that draw nothing or are hidden just then.

1. **Click the box** near its left edge, where nothing's in front of it. Anywhere else picks what is, and clicking again what's behind that; or pick `box` in the list. It has handles now.
2. **Drag it** up a little. A line shows where it's level with something, and holding Alt lets you past that. Let go, and your mod has the box's new `x` and `y`, and nothing else. The arrow keys move it a pixel at a time. Ctrl+Z puts it back.
3. **Drag its right side** to make it wider. The bottom has a hollow handle, as the box is as tall as what's in it. *Give it a height* under the preview changes that.
4. **Turn on Space**, and the handles are for the room inside an element, round it, and between things in a stack.
5. **Drag `portrait` onto `words`** in the list of elements, and read what it says before you let go: `words` stacks what's in it, so the portrait would take its turn there. Escape changes your mind.
6. **Try it for real** with [Play here](modding.md#trying-it-in-the-game), and talk to somebody.

Turn the wheel to look closer, and hold the right button to move about. Over a list that scrolls the wheel turns the list, so hold Ctrl to look closer there. Something that belongs to a [part](#parts-made-once-used-in-many-places) can't be changed where it's held: click it twice, and *Open its menu* takes you to where it can. F2 renames an element, Ctrl+D makes another like it, and Ctrl+C and Ctrl+V take it to another menu.

*+ Element* adds one, in what the menu shows, and asks what to call it. *Take out* takes out the one you've picked, with what's in it.

**What you do to one of the game's menus is a patch**, and says only what's different. So two mods can change the same menu, and they conflict only where they change the same field of the same element. To change most of it, press *Make a copy to change*: the copy is yours, and the game uses it.

## Changing one by its fields

Beside the preview, under the list, are the fields of what's picked, which is what dragging changes. In a file it's a patch that names the elements to change, and what's different about each. This moves the box up and puts the speaker's name over it:

```jsonc
[
  { "id": "mymod:menulook/name", "color": [255, 220, 140, 255] },
  { "patch": "aidyn:menu/conversation", "elements": {
    "box": { "y": -24 },
    "name": { "parent": "box", "order": 2, "at": [0, 0], "pivot": [0, 1], "x": 62, "text": "{speaker.name}", "look": "mymod:menulook/name" }
  } }
]
```

- **`parent`** is the element it's in. One with none is on the screen itself. What's in an element is drawn over it, by `order`.
- **`at`** is a point of its parent, from 0 to 1 across and down: `[0, 0]` is the top left, and `[0.5, 1]` the middle of the bottom. **`pivot`** is the point of the element itself that goes there, and is the same as `at` unless you say. So the name's bottom left corner is at the box's top left. `x` and `y` then move it, in pixels.
- **`{speaker.name}`** in a text is something the game knows. A name it doesn't know is refused, with those it does.
- **To take an element out**, patch it to `null`. To hide one some of the time, give it a `visible`: `"visible": { "bind": "speaker.name" }` is there only while there's a name to show.

Pixels are the menus' own: a screen is 240 of them tall, or 360 or 480 if the player picked a smaller [style](#a-style-to-pick), and as wide as the window's shape.

**How large** an element is, `width` and `height`, is a number of pixels, a share of its parent such as `"50%"`, `"fill"` for all the room there is, or `"content"` for as large as what's in it, which it is if you leave it out. **`stack`** puts what's in an element side by side (`Row`) or one under another (`Column`), with a `gap` between; in a stack, `"fill"` is what the others leave. **`padding`** is room inside an element's edges, and **`margin`** room outside them. [The format](systems/menus.md#the-records) has every field.

## How things look

The conversation has four looks: `aidyn:menulook/conversation_box`, `conversation_line` for what's said, `conversation_choice` for the choices and `conversation_portrait` for the portrait's frame. To recolour it, patch those, or open one in the editor, where you see it on a menu that uses it:

```jsonc
[
  { "patch": "aidyn:menulook/conversation_box", "box": { "fill": [20, 30, 70, 200] } },
  { "patch": "aidyn:menulook/conversation_line", "color": [225, 235, 255, 255] },
  { "patch": "aidyn:menulook/conversation_choice", "color": [120, 200, 255, 255], "chosen": { "color": [255, 255, 255, 255], "pulse": null } }
]
```

A colour is red, green, blue and how solid it is, each from 0 to 255. `chosen` is what's different about the choice the cursor is on. The game has it `pulse` toward another colour and back. Here it doesn't pulse, and is white instead. For a pulse of your own, write `"pulse": { "color": [255, 120, 60, 255], "ticks": 60 }`: the colour it goes to, and how long it takes there and back, in ticks of a 60th of a second. It can have a `box` as well, and a `picture`, each in place of the look's own in that row, so a row that lights up is one element with one look.

- **A box** (`box`) has a `fill`, a `border` with its `borderColor`, rounded `corners`, and a `feather`, which fades it out past its edge, over so many pixels a side.
- **A text** has a `color`, a `font`, and a `shadow`: `"shadow": { "color": [0, 0, 0, 160] }`. With `"slim": "Always"` it's in the game's slim font, and with `"TooWide"` only where it wouldn't fit its element's `maxWidth`.
- **A picture** (`picture`) has a `tint` that it's multiplied by, `corners`, and a `feather`, which fades it in from its edge.

**A look belongs to everything that uses it**, so a patch of one changes all of those, and another mod's too. Where yours changes one altogether, say so in your mod's description, as players may have another that does.

## A style to pick

**Menu Style** in the options, on the Enhancements page, is a list that mods can add to. The game's three are sizes: `aidyn:menustyle/original`, `smaller` and `smallest`, 240, 360 and 480 lines tall. A style can be anything you like, and the player reads its `name` there.

The simplest needs no menu of yours at all. A style's `looks` are looks to use in place of others while it's picked, in every menu there is:

```jsonc
[
  { "id": "mymod:menulook/night_box", "box": { "fill": [10, 14, 40, 220], "feather": { "left": 16, "top": 10, "right": 16, "bottom": 12 } } },
  { "id": "mymod:menulook/night_line", "color": [190, 205, 255, 255] },
  { "id": "mymod:menustyle/night", "name": "Night", "lines": 360,
    "looks": { "aidyn:menulook/conversation_box": "mymod:menulook/night_box", "aidyn:menulook/conversation_line": "mymod:menulook/night_line" } }
]
```

`lines` is how large it is, as the game's are: this one is as large as *Smaller*. It works over another mod's box as well, if you name that mod's looks. There's one list of styles, so your colours at each of three sizes are three styles.

A menu can also be laid out in another way in each: [in more than one size](#in-more-than-one-size). A style is in the list as soon as it has `looks`, or a menu that's used names it.

## Making one of your own

### One in the game's place

To replace the whole of a screen, make a menu and have the game use that one: `menus` in `aidyn:game/0` says which menu is used for what.

In the editor, New… and *Menu* asks what to begin with: something plain of the kind you pick, or a copy of a menu there is. *Have the game use it*, on its Preview, does the rest. The plain ones have one element, `screen`, for all else to be in, and only the game's Original style, which is all a menu needs.

This is a conversation box with a border, the portrait on the right, a plate with the name on it and a font of its own. The font is a file of yours, `story.ttf`, which you [bring in](modding.md#fonts) first. To do without one, leave out the first record and each `"font"`.

```jsonc
[
  { "id": "mymod:font/story", "label": "Story", "fallback": "aidyn:font/0", "outline": { "file": "mymod:typeface/story", "size": 9, "lineHeight": 12, "smooth": true } },

  { "id": "mymod:menulook/frame", "box": { "fill": [18, 20, 38, 235], "border": 1, "borderColor": [190, 160, 90, 255], "corners": { "topLeft": 5, "topRight": 5, "bottomRight": 5, "bottomLeft": 5 } } },
  { "id": "mymod:menulook/face", "box": { "fill": [18, 20, 38, 235], "border": 1, "borderColor": [190, 160, 90, 255], "corners": { "topLeft": 5, "topRight": 5, "bottomRight": 5, "bottomLeft": 5 } },
    "picture": { "corners": { "topLeft": 3, "topRight": 3, "bottomRight": 3, "bottomLeft": 3 } } },
  { "id": "mymod:menulook/words", "font": "mymod:font/story", "color": [235, 230, 215, 255] },
  { "id": "mymod:menulook/answers", "font": "mymod:font/story", "color": [160, 160, 170, 255], "chosen": { "color": [255, 215, 120, 255] } },
  { "id": "mymod:menulook/plate", "font": "mymod:font/story", "color": [255, 215, 120, 255],
    "box": { "fill": [18, 20, 38, 255], "border": 1, "borderColor": [190, 160, 90, 255], "corners": { "topLeft": 3, "topRight": 3, "bottomRight": 3, "bottomLeft": 3 } } },

  { "id": "mymod:menustyle/framed", "name": "Framed", "lines": 240 },

  { "id": "mymod:menu/talk", "label": "A framed conversation", "kind": "Conversation", "resolution": "Native", "fadeIn": 8, "fadeOut": 8,
    "styles": { "mymod:menustyle/framed": { "height": 240, "root": "talk" } },
    "elements": {
      "talk": { "at": [0.5, 1], "y": -14, "width": 304 },

      "frame": { "parent": "talk", "width": "fill", "stack": "Row", "gap": 8, "padding": { "left": 10, "top": 10, "right": 8, "bottom": 8 }, "look": "mymod:menulook/frame" },
      "words": { "parent": "frame", "width": "fill", "stack": "Column", "gap": 5 },
      "line": { "parent": "words", "width": "fill", "text": "{line}", "wrap": true, "visible": { "bind": "speaking" }, "look": "mymod:menulook/words" },
      "choices": { "parent": "words", "order": 1, "width": "fill", "stack": "Column", "gap": 3, "rows": { "bind": "choices", "as": "choice" } },
      "choice": { "parent": "choices", "width": "fill", "text": "{choice.number}. {choice.text}", "wrap": true, "look": "mymod:menulook/answers" },
      "portrait": { "parent": "frame", "order": 1, "width": 44, "height": 44, "padding": { "left": 2, "top": 2, "right": 2, "bottom": 2 }, "look": "mymod:menulook/face",
        "image": { "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" } },

      "plate": { "parent": "talk", "order": 1, "at": [0, 0], "pivot": [0, 0.5], "x": 10, "padding": { "left": 6, "top": 1, "right": 6, "bottom": 1 }, "text": "{speaker.name}",
        "visible": { "bind": "speaker.name" }, "look": "mymod:menulook/plate" }
    } },

  { "patch": "aidyn:game/0", "menus": { "Conversation": "mymod:menu/talk" } }
]
```

- **`styles`** says what the menu is in each [style](#a-style-to-pick) the player can pick. This one has a style of its own, and that's all it needs: whatever the player picks, the menu is as it says there. `height` is how many pixels tall its screen is, and `root` the element that's shown, with all that's in it.
- **`resolution`**: `Lines` draws the menu at the menus' own size and scales it up, as the game's are. `Native` draws it at the window's own pixels, which is what a font file and a rounded corner want. Everything is in the same place and the same size either way.
- **`frame`** has no `height`, so it grows with what's said.
- **`rows`** has what's in an element drawn once for each of a list. This list is the choices, each of them called `choice` in there. The cursor and the mouse work by it.
- **`visible`** shows the element only while something is so. The line isn't up while the player chooses an answer to it, and most signs have no speaker to name.
- **`image`** is a picture, by its ID, or as here one the game knows, with the one to show when there's none.
- **A look's `picture`** is for the picture itself, where `box` is for what's behind it. The portrait's `corners` are rounded there to sit inside its frame's. A large number, such as 100, makes a square picture round. `feather` fades it out toward each side, over so many pixels in from its edge: `"picture": { "feather": { "left": 8, "top": 8, "right": 8, "bottom": 8 } }`. A box's `feather` is the other way, and goes out past the box.

If a menu leaves out the choices, the player can't see them, but the buttons still work as they do in the game's.

### In more than one size

A menu doesn't have to have every style. In one that it hasn't got, it's as it is in the one of its own that has the same `lines`, or the nearest. To follow the game's sizes, name those three. They can share a layout, or have one each. This has the box above at the first two, and at the smallest a plain strip along the foot of the screen, with no portrait:

```jsonc
"styles": {
  "aidyn:menustyle/original": { "height": 240, "root": "talk" },
  "aidyn:menustyle/smaller": { "height": 360, "root": "talk" },
  "aidyn:menustyle/smallest": { "height": 480, "root": "strip" }
},
"elements": {
  // What's there already, and:
  "strip": { "at": [0, 1], "width": "100%", "stack": "Column", "gap": 3, "padding": { "left": 40, "top": 8, "right": 40, "bottom": 10 }, "look": "mymod:menulook/frame" },
  "says": { "parent": "strip", "width": "fill", "text": "{line}", "wrap": true, "visible": { "bind": "speaking" }, "look": "mymod:menulook/words" },
  "answers": { "parent": "strip", "order": 1, "width": "fill", "stack": "Column", "rows": { "bind": "choices", "as": "choice" } },
  "answer": { "parent": "answers", "width": "fill", "text": "{choice.text}", "wrap": true, "look": "mymod:menulook/answers" }
}
```

### Finer than the game's pixels

A `Native` menu can be as many units tall as you like. At 1,080, everything you write is in 1,080ths of the screen's height, so there's room for a thin line or a small step. Name it in the game record, as above, to have it used:

```jsonc
{ "id": "mymod:menu/fine", "label": "A fine-lined box", "kind": "Conversation", "resolution": "Native",
  "styles": { "mymod:menustyle/framed": { "height": 1080, "root": "talk" } },
  "elements": {
    "talk": { "at": [0.5, 1], "y": -60, "width": 1300, "stack": "Row", "gap": 32, "padding": { "left": 40, "top": 36, "right": 40, "bottom": 36 }, "look": "mymod:menulook/fine_box" },
    "portrait": { "parent": "talk", "image": { "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" } },
    "words": { "parent": "talk", "order": 1, "width": "fill", "stack": "Column", "gap": 20 },
    "line": { "parent": "words", "width": "fill", "text": "{line}", "wrap": true, "visible": { "bind": "speaking" }, "look": "mymod:menulook/fine_words" },
    "choices": { "parent": "words", "order": 1, "width": "fill", "stack": "Column", "gap": 10, "rows": { "bind": "choices", "as": "choice" } },
    "choice": { "parent": "choices", "width": "fill", "text": "{choice.text}", "wrap": true, "look": "mymod:menulook/fine_answers" }
  } }
```

with looks in the same units, where `size` is how tall the text is:

```jsonc
[
  { "id": "mymod:menulook/fine_box", "box": { "fill": [12, 14, 28, 235], "border": 2, "borderColor": [190, 160, 90, 255], "corners": { "topLeft": 18, "topRight": 18, "bottomRight": 18, "bottomLeft": 18 } } },
  { "id": "mymod:menulook/fine_words", "font": "mymod:font/story", "size": 34, "color": [235, 230, 215, 255] },
  { "id": "mymod:menulook/fine_answers", "font": "mymod:font/story", "size": 34, "color": [160, 160, 170, 255], "chosen": { "color": [255, 215, 120, 255] } }
]
```

The portrait has no width or height here, and a picture without is as large as it is in the game's menus, whatever the menu's height: 40 pixels of a 240-line screen, so 180 of these. So is text with no `size`, which only a font from a font file can have.

### A screen of your own

A menu whose `kind` is `Custom` is a screen that the game never had. It says itself what it shows, its **`values`**, and what the player can do on it, its **`commands`**. Whatever you can show with a box, a picture and a text can be one: a map with pins, a letter, a list of what's been found. Nothing opens it until you say so, by the op `menu.open`: in a trigger, in a conversation's effect, or when an item's used.

This is a notice board with three jobs on it. A job that's taken is a flag, so a save keeps it, and the board is filled from the flags whenever it's opened. It's two files, `records/board.json`:

```jsonc
[
  { "id": "mymod:flag/rats", "label": "Took the job in the cellar" },
  { "id": "mymod:flag/parcel", "label": "Took the parcel" },
  { "id": "mymod:flag/wolves", "label": "Took the wolves" },

  { "id": "mymod:menulook/board", "box": { "fill": [96, 62, 34, 245], "border": 2, "borderColor": [48, 28, 14, 255], "corners": { "topLeft": 4, "topRight": 4, "bottomRight": 4, "bottomLeft": 4 } } },
  { "id": "mymod:menulook/paper", "box": { "fill": [226, 208, 166, 255] },
    "chosen": { "box": { "fill": [255, 244, 206, 255], "border": 1, "borderColor": [150, 60, 30, 255] } } },
  { "id": "mymod:menulook/title", "color": [246, 226, 180, 255] },
  { "id": "mymod:menulook/ink", "color": [60, 36, 24, 255] },

  { "id": "mymod:menu/board", "label": "The notice board", "kind": "Custom", "resolution": "Lines", "fadeIn": 8, "fadeOut": 8,
    "values": {
      "left": { "kind": "Number" },
      "jobs": { "kind": "List", "cursor": true, "row": { "name": "Text", "pay": "Number", "taken": "Flag" } }
    },
    "commands": {
      "take": { "label": "Takes the job", "takes": "Row", "list": "jobs", "button": "Accept",
        "do": [{ "op": "lua", "file": "mymod:board.lua", "handler": "take", "writes": ["mymod:flag/rats", "mymod:flag/parcel", "mymod:flag/wolves"] }] }
    },
    "opens": [{ "op": "lua", "file": "mymod:board.lua", "handler": "fill", "reads": ["mymod:flag/rats", "mymod:flag/parcel", "mymod:flag/wolves"] }],
    "styles": { "aidyn:menustyle/original": { "height": 240, "root": "screen" } },
    "elements": {
      "screen": { "width": "100%", "height": "100%" },
      "board": { "parent": "screen", "at": [0.5, 0.5], "width": 220, "stack": "Column", "align": [0.5, 0], "gap": 6, "padding": { "left": 10, "top": 8, "right": 10, "bottom": 8 }, "look": "mymod:menulook/board" },
      "title": { "parent": "board", "text": "Work, {left} going", "look": "mymod:menulook/title" },
      "jobs": { "parent": "board", "order": 1, "width": "fill", "stack": "Column", "gap": 4, "rows": { "bind": "jobs", "as": "job" } },
      "job": { "parent": "jobs", "width": "fill", "height": 22, "look": "mymod:menulook/paper", "press": "take" },
      "name": { "parent": "job", "order": 1, "at": [0, 0.5], "x": 8, "text": "{job.name}", "maxWidth": 134, "ellipsis": true, "look": "mymod:menulook/ink", "opacity": { "bind": "job.taken", "stops": [[0, 1], [1, 0.4]] } },
      "pay": { "parent": "job", "order": 1, "at": [1, 0.5], "x": -8, "text": "{job.pay} gold", "look": "mymod:menulook/ink", "visible": { "bind": "job.taken", "inverted": true } },
      "gone": { "parent": "job", "order": 1, "at": [1, 0.5], "x": -8, "text": "Taken", "look": "mymod:menulook/ink", "visible": { "bind": "job.taken" }, "opacity": 0.4 },
      "keys": { "parent": "board", "order": 2, "text": "{button.menu_accept} Take   {button.menu_back} Leave", "look": "mymod:menulook/title" }
    } },

  { "id": "mymod:trigger/board", "on": "item.used", "subject": "aidyn:item/0x0100", "do": [{ "op": "menu.open", "menu": "mymod:menu/board" }] }
]
```

and `lua/board.lua`:

```lua
local board = {}

local jobs = {
  { name = 'Rats in the cellar', pay = 10, flag = 'mymod:flag/rats' },
  { name = 'A parcel for Erromon', pay = 25, flag = 'mymod:flag/parcel' },
  { name = 'Wolves on the road', pay = 60, flag = 'mymod:flag/wolves' },
}

function board.fill()
  local rows, left = {}, 0
  for i, job in ipairs(jobs) do
    local taken = flag.isSet(job.flag)
    if not taken then left = left + 1 end
    rows[i] = { name = job.name, pay = job.pay, taken = taken }
  end
  menu.set('jobs', rows)
  menu.set('left', left)
end

function board.take(e)
  if e.values.taken then
    message.show("You've taken that one.")
    return
  end
  flag.set(jobs[e.row].flag)
  board.fill()
  message.show(e.values.name .. ': ' .. e.values.pay .. ' gold when it\'s done.')
end

return board
```

- **`values`** each have a `kind`: `Text`, `Number`, `Flag`, `Image`, `Measure` or `List`. One can have a `start`. An element binds one as it binds the game's in any menu, and a list's rows are bound by `rows`. `job.chosen` is there without your saying so, as `cursor` gives the list one.
- **`opens`** is ops that run before it's first drawn, and here that's what fills the list.
- **A command** has ops to `do`, as a trigger has, and can have an `if`. This one takes a row of `jobs`, so its handler is given `e.row`, counted from 1, and that row's `e.values`. The `press` on `job` asks for it with a click, and its `button` with a pad or a key.
- **`menu.set`** changes what the menu shows. Without Lua it's an op: `{ "op": "menu.set", "value": "left", "to": 2 }`.
- **The player can always leave.** Start closes it whatever you do, and so does B, unless a command called `back` has B do something else.
- **It sounds like the game's menus,** as it comes up and goes, as the cursor moves, and as a command is done or refused. `"sounds": { "opens": { "sound": "mymod:sequence/creak" }, "cursor": {} }` has it creak open, and the cursor silent.
- **Its values go when it closes.** What's to be remembered is a flag.
- **The world waits** while it's up, unless you give it `"heldBy": false`.
- **The trigger** has the game's Letter to Txomin open it, `aidyn:item/0x0100`, once it's used in the pause menu. For a board on a wall, put the same `menu.open` in the effect of a sign's script. It comes up once the conversation is over.

**To see it**, *Open it in the game* on its Preview starts the game with it up, filled by its Lua, with nothing to walk to or use first. So does `hbht-cli mod play --open mymod:menu/board`. `--set mymod:flag/rats` starts with that job taken, and `--picture board.png` draws it and closes the game again. In the editor, *Use it* on the Preview has your clicks press things, and says what each would do; the rows there are made up, as only the game fills them.

**If all it does is show things**, it needs no commands. The sample mod's ledger is one: the cursor goes down the beasts, by the stick or the pointer, and the page beside them is the same list again, with only the row that's `chosen` to be seen.

### Something alongside the HUD

A mod that puts its own HUD in the game's place takes the place from every other mod's. One that only adds something needn't. **`alongside`** in the game record has a HUD of yours shown with the game's, whichever that is, and with other mods' too. It's of the kind `TrekHud` or, for a battle, `Battle`. This one says what jobs have been taken from the [board](#a-screen-of-your-own) above. A job that's taken there is in it at once, though the board has the world stand still. `records/tracker.json`:

```jsonc
[
  { "id": "mymod:setting/tracker", "name": "Job Tracker", "control": { "key": "key.j" },
    "values": [{ "key": "all", "name": "Every Job" }, { "key": "count", "name": "How Many" }, { "key": "off", "name": "Off" }] },

  { "id": "mymod:menulook/tracker", "color": [250, 236, 200, 255], "box": { "fill": [0, 0, 0, 110], "feather": { "left": 10, "top": 6, "right": 10, "bottom": 6 } } },
  { "id": "mymod:menulook/to_do", "color": [250, 236, 200, 255] },

  { "id": "mymod:menu/tracker", "label": "The jobs that have been taken", "kind": "TrekHud", "resolution": "Native",
    "lua": { "file": "mymod:tracker.lua", "has": ["Tick"] },
    "own": { "count": { "kind": "Number" }, "any": { "kind": "Flag" } },
    "styles": { "aidyn:menustyle/smaller": { "height": 360, "root": "hud" } },
    "elements": {
      "hud": { "width": "100%", "height": "100%", "visible": { "bind": "setting.mymod:tracker", "is": ["all", "count"] } },
      "tracker": { "parent": "hud", "at": [1, 0], "x": -14, "y": 14, "stack": "Column", "gap": 3, "padding": { "left": 8, "top": 5, "right": 8, "bottom": 5 }, "look": "mymod:menulook/tracker", "visible": { "bind": "any" } },
      "count": { "parent": "tracker", "text": "Jobs: {count}", "look": "mymod:menulook/to_do" },
      "list": { "parent": "tracker", "order": 1, "stack": "Column", "gap": 2, "visible": { "bind": "setting.mymod:tracker", "is": "all" } },
      "rats": { "parent": "list", "text": "Rats in the cellar", "look": "mymod:menulook/to_do", "visible": { "bind": "flag.mymod:rats" } },
      "parcel": { "parent": "list", "order": 1, "text": "A parcel for Erromon", "look": "mymod:menulook/to_do", "visible": { "bind": "flag.mymod:parcel" } },
      "wolves": { "parent": "list", "order": 2, "text": "Wolves on the road", "look": "mymod:menulook/to_do", "visible": { "bind": "flag.mymod:wolves" } }
    } },

  { "patch": "aidyn:game/0", "alongside": { "mymod:menu/tracker": {} } }
]
```

and `lua/tracker.lua`:

```lua
function tick()
  local count = 0
  for _, job in ipairs({ 'rats', 'parcel', 'wolves' }) do
    if menu.get('flag.mymod:' .. job) then count = count + 1 end
  end
  menu.set('count', count)
  menu.set('any', count > 0)
end
```

- **`flag.mymod:rats`** is the flag `mymod:flag/rats`: its ID with `flag.` before it and no `flag/` in it. A HUD and a menu of your own know every flag, the game's too.
- **`setting.mymod:tracker`** is a switch for the player, by a `setting` record. The options have a page for them, **Mods**, under your mod's name, and what the player picks is kept with their settings. Without `values` one is on or off, and a menu has it as a flag. With them it's one of a few, and `is` asks which. In a text it's what the player reads: `{setting.mymod:tracker}` is *Every Job*.
- **It's only for how things look.** No trigger, script or handler can ask what one is.
- **`control`** gives it a key, which steps it while the player walks about, and they can change it on the Controls page. If the game or another mod has the key already, yours begins with none.
- **`lua`** here is of another sort than a handler. It's the menu's own: it runs while the menu's up and [keeps what it has](systems/menus.md#a-menus-lua) from one call to the next, and it draws and can't touch the game. `menu.get` reads what the menu could show, and `menu.set` sets what the menu has as its `own`. `has` says which functions are in the file: `Opened`, `Tick`, `Pressed` and `Pointed`.
- **To see it with some jobs taken,** *Play* with their flags set, or `hbht-cli mod picture mymod:menu/tracker tracker.png --set flag.mymod:rats=true,flag.mymod:wolves=true`, or tick them under *Values* on its Preview.
- **`order`** in `alongside`, `{ "order": 1 }`, puts one over another.

## What any menu can have

### Things that go by a number

A size, a place or a colour can go by a number that the game knows. This puts a health bar under each portrait of the HUD:

```jsonc
[
  { "id": "mymod:menulook/bar", "box": { "fill": [0, 0, 0, 150] } },
  { "id": "mymod:menulook/health", "box": { "fill": [200, 40, 30, 220] } },
  { "patch": "aidyn:menu/trek_hud", "elements": {
    "bar": { "parent": "frame", "at": [0.5, 1], "y": 2, "width": 32, "height": 4, "padding": { "left": 1, "top": 1, "right": 1, "bottom": 1 },
      "visible": { "bind": "member.there" }, "look": "mymod:menulook/bar" },
    "health": { "parent": "bar", "width": { "bind": "member.health", "each": "100%" }, "height": "fill", "glide": 20, "look": "mymod:menulook/health" }
  } }
]
```

- **`frame`** is in the party's list, so what's in it is there for each of them, and each is called `member`.
- **`each`** is how much there is for each one of the number, and `from`, where you write it, what there is at 0: `"x": { "bind": "ally.number", "from": -10, "each": 28 }` puts the first of them at 18 and the next at 46. `member.health` is from 0 to 1, so at `"100%"` for each the bar is empty at 0 and full at 1.
- **`stops`** are for anything less even, and for colours: they say what something is at some of the numbers it goes by, from the least to the most, as `"stops": [[0, 56], [1, -8]]`. In between two it's in between, and past the ends it stays. Something that's so or not, as `raised` is, counts as 1 or 0.
- **A look or a picture** can go by something that's so or not, or that's one of a few names, by the same `stops`: `"look": { "bind": "raised", "stops": [[0, "mymod:menulook/plain"], [1, "mymod:menulook/lit"]] }`. There's nothing in between two of them.
- **`glide`** has it take its time over a change, here 20 ticks, a third of a second. Without one it's there at once.
- **`visible`** can ask for a number too: `{ "bind": "party", "is": [2, 3, 4] }` is only there in a party of so many, but as the party's list has its four places always, `member.there` is what to ask in this one.

**Some of what the game knows is never still:** the way the camera looks (`heading`, in degrees from north) and the hour (`time.hour`). They can be in `turn`, `orbit`, `shift`, `tint` and `opacity`, which are only how something's drawn. They can't be in a size or a place, and `mod check` says so. This has a dial that turns under one needle, in place of the compass's letters:

```jsonc
{ "patch": "aidyn:menu/trek_hud", "elements": {
  "north": null, "south": null, "west": null, "east": null,
  "compass": { "image": null, "width": 60, "height": 60 },
  "dial": { "parent": "compass", "width": 60, "height": 60, "image": "mymod:image/dial", "turn": { "bind": "heading", "each": -1 } },
  "needle": { "parent": "compass", "order": 1, "at": [0.5, 0], "y": -6, "image": "mymod:image/needle" }
} }
```

- **`turn`** turns an element's own picture about its middle, in degrees clockwise. Looking east is 90, and north is then to the left, so the dial goes the other way, one degree back for each.
- **`orbit`** is how the game's own letters go round and stay upright: `"orbit": { "angle": { "bind": "heading", "each": -1 }, "radius": 25 }`.
- **`shift`** moves something from where it is, by `x` and `y`, and **`tint`** is a colour for the picture, times the look's.

### Long lists, and things to click

This keeps a conversation's choices to four lines or so, however many there are, and has each new line fade in over the last:

```jsonc
{ "patch": "aidyn:menu/conversation", "elements": {
  "choices": { "maxHeight": 56, "scroll": { "ticks": 8 }, "ease": "Out" },
  "more": { "parent": "box", "order": 3, "at": [0, 1], "x": 24, "y": -8, "text": "more", "look": "aidyn:menulook/conversation_choice", "visible": { "bind": "choices.below" } },
  "line": { "change": { "on": "line", "ticks": 10 } }
} }
```

- **`scroll`** has a list show as many rows as there's room for and follow the cursor, here in 8 ticks. The mouse's wheel turns it too, and the cursor goes to the row that comes under the pointer. The list needs a `width`, and a `height` or a `maxHeight`.
- **A list with no cursor** is a page to read, and has a `pace` in place of `ticks`, as [the journal](#the-map-the-journal-and-books) does.
- **`choices.above`** and **`choices.below`** are there for every list, and say whether it has more that way.
- **`ease`** is how it gets there: `Even`, `Out`, which slows down as it arrives, or `InOut`.
- **`change`** has what was there go as something new comes, whenever what `on` names is different. It fades, or with `"how": "Slide"` and an `x` or a `y` moves out as the new one moves in beside it. Put whatever it slides in an element with `"clip": {}`, or it's seen going all the way.

`press` makes something of your menu a button for the mouse, that asks the game for one of [the things that kind of menu can](systems/menu-models.md#what-a-menu-asks-for). This is a cross in the corner of a message that closes it:

```jsonc
{ "patch": "aidyn:menu/popup", "elements": {
  "cross": { "parent": "message", "order": 1, "at": [1, 0], "x": 10, "y": -8, "text": "x", "look": "aidyn:menulook/popup_message", "press": "back" }
} }
```

To see any of it on its way: `hbht-cli mod picture aidyn:menu/conversation half.png --situation short-line --then long-line --ticks 5`.

### Buttons in a text

A text can show the button for something, in any kind of menu: `"text": "{button.use} Talk"`. It's whatever that's bound to on what the player last used, so it's Space on a keyboard and A on a controller, and it changes as they do or as they pick another in the options. If nothing's bound to it, its name is there instead, such as *Camera Left*.

| While | Its names |
| --- | --- |
| Exploring | `move`, `camera`, `camera_hold`, `camera_left`, `camera_right`, `walk`, `sneak`, `use`, `portraits`, `pause` |
| In menus, conversations and popups | `menu_cursor`, `menu_accept`, `menu_back`, `menu_close`, `menu_details`, `menu_appraise`, `menu_member_left`, `menu_member_right`, `menu_tab_previous`, `menu_tab_next`, `menu_member_1`, `menu_member_2`, `menu_member_3`, `menu_member_4` |
| In battle | `battle_target`, `battle_attack`, `battle_cancel`, `battle_skip`, `battle_spells`, `battle_items`, `battle_ranged_left`, `battle_ranged_right`, `battle_pause` |

A button is drawn as its name with a line round it, until the text's look says otherwise in `buttons`:

- **`cap`** is another look, for the box and the name in it.
- **`colors`** gives some of them a colour, as the A and B of [this HUD](#a-hud-of-your-own) have.
- **`pictures`** has your own art in place of both: `"pictures": { "pad.a": "mymod:image/a_button", "key.space": "mymod:image/space" }`. Those you leave out are still drawn as a name in a box.
- **`height`** is how tall they are, in the menu's units.

A controller's are `pad.a`, `pad.b`, `pad.x`, `pad.y`, `pad.lb`, `pad.rb`, `pad.lt`, `pad.rt`, `pad.start`, `pad.view`, `pad.left_stick`, `pad.right_stick` and `pad.dpad`, and `pad.ls` and `pad.rs` are the sticks pressed in. The mouse's are `mouse.left`, `mouse.right`, `mouse.middle` and `mouse.move`. A key is `key.` and its name: `key.e`, `key.space`, `key.wasd`.

In the editor, *Controller* over a menu's Preview shows them as a controller's, and `mod picture` does with `--pad`.

### Parts: made once, used in many places

A frame, a button or a member's card that several menus have can be a menu of its own, whose kind is `Part`. Others hold it, and tell it what's different each time. Here's a plate with a title over whatever's put in it. The conversation box has two of them over it, one round the speaker's portrait and a fainter one round what they say:

```jsonc
[
  { "id": "mymod:menulook/part_plate", "color": [255, 225, 150, 255], "box": { "fill": [20, 30, 70, 255], "border": 1, "borderColor": [190, 160, 90, 255] } },
  { "id": "mymod:menu/plate", "kind": "Part", "resolution": "Lines",
    "parameters": {
      "title": { "kind": "Text", "label": "What it says at the top" },
      "solid": { "kind": "Measure", "otherwise": 1 }
    },
    "elements": {
      "plate": { "stack": "Column", "gap": 2, "padding": { "left": 4, "top": 4, "right": 4, "bottom": 4 }, "look": "mymod:menulook/part_plate", "group": true, "opacity": { "bind": "solid" } },
      "title": { "parent": "plate", "text": "{title}", "look": "aidyn:menulook/conversation_line" },
      "inside": { "parent": "plate", "order": 1, "slot": true }
    } },
  { "patch": "aidyn:menu/conversation", "elements": {
      "who": { "parent": "box", "at": [0, 0], "pivot": [0, 1], "y": -8, "menu": "mymod:menu/plate", "with": { "title": { "bind": "speaker.name" } } },
      "who_face": { "parent": "who", "image": { "bind": "speaker.portrait", "otherwise": "aidyn:image/0x0125" } },
      "note": { "parent": "box", "at": [1, 0], "pivot": [1, 1], "y": -8, "menu": "mymod:menu/plate", "with": { "title": "Said", "solid": 0.6 } },
      "note_text": { "parent": "note", "width": 80, "wrap": true, "text": "{line}", "look": "aidyn:menulook/conversation_line" }
    } }
]
```

- **`parameters`** are what it's told, each with its kind: `Text`, `Flag`, `Image`, `Number`, `Measure` for a number that needn't be whole, or `Command` for [what a click asks for](#long-lists-and-things-to-click). In the part they're names like any other. `otherwise` is what one is if it isn't told, and one without has to be, but for a picture or a command.
- **`menu`** has an element hold the part, and **`with`** tells it: a value, or a `bind` to something the menu knows. For what changes all the time, as `heading` does, the parameter needs `"moves": true`.
- **`slot`** is where everything goes that's in the element holding the part, as the portrait is in `who`. What's there can go by anything the menu knows. The part itself knows only what it's told.
- **`group`** has the plate fade as one picture. Without it, at 0.6 the blue would show through the text, and anything under anything else would show through that.
- A part can hold others. The editor shows one by itself, with each parameter's label where it isn't told anything.

### Something in 3D

An element can show an actor or a scene, the game's or [your own](modding.md#models), with `scene`. This has Alaron walking beside the conversation box, in a plate that opens like a pair of doors as the box comes up:

```jsonc
[
  { "id": "mymod:menulook/stage", "box": { "fill": [40, 50, 80, 255] } },
  { "patch": "aidyn:menu/conversation",
    "tracks": { "doors": { "stops": { "shut": 0, "open": 20 } } },
    "transitions": { "opening": { "moves": [{ "track": "doors", "from": "shut", "to": "open" }] }, "closing": { "moves": [{ "track": "doors", "to": "shut" }] } },
    "elements": {
      "doors": { "parent": "box", "at": [1, 0], "pivot": [1, 1], "y": -8, "width": 70, "height": 100,
        "clip": { "left": { "bind": "doors", "stops": [[0, 35], [20, 0]] }, "right": { "bind": "doors", "stops": [[0, 35], [20, 0]] } } },
      "stage": { "parent": "doors", "width": "fill", "height": "fill", "look": "mymod:menulook/stage",
        "scene": { "of": "aidyn:actor/0x25F9", "request": "aidyn:request/2", "turn": 30 } }
    } }
]
```

- **`of`** is what's shown. An actor does what `request` asks, over and over, or stands idle; a scene plays an `animation`.
- With no **`camera`** all of it is in sight, from the front. `"camera": { "at": [0, 1.6, 2], "aim": [0, 1.5, 0] }` puts one somewhere, in the model's own units.
- With no **`light`** it's lit from the front. `ambient` and `lamps` are for your own: `"light": { "ambient": [90, 90, 120, 255], "lamps": [{ "color": [255, 220, 160, 255], "from": [1, 1, 1] }] }`.
- **`show`** has only some of its parts drawn, by the names in its model, or those that `parts` in the actor's record gives them.
- **`tracks`** are lines that things move along, a step a tick, and **`transitions`** send them from stop to stop as the menu opens and closes. Anything that can go by the way the camera looks can go by one: `opacity`, `shift`, `turn` and the rest.
- **`clip`** cuts off what's in the element at its edges, or further in. An edge can go by a part of a 3D scene too: [the format](systems/menus.md#edges) has how.

## Screen by screen

Each of these has the names that its menu knows in a table of [the format](systems/menu-models.md), and its situations, which the first list over its Preview has, for `mod picture`'s `--situation`.

### The HUD

What's along the foot of the screen while you explore is `aidyn:menu/trek_hud`: the sundial, the party's portraits, and the compass or the minimap. Its Preview has the time go by and the camera go round, until you tick *Hold still*, and shows it by night, in a cave, with the minimap and so on.

Its colours are looks, as the conversation's are, each with a `tint` that its pictures are multiplied by: `aidyn:menulook/hud_ring`, `hud_moon`, `hud_sun`, `hud_letter`, `hud_portrait` and `hud_minimap`. This has the compass's letters green:

```jsonc
{ "patch": "aidyn:menulook/hud_letter", "picture": { "tint": [120, 255, 190, 255] } }
```

To do without the minimap, take its elements out: `"minimap": null, "plan": null, "plan_edges": null`.

### A HUD of your own

This is a whole HUD in one file, `records/hud.json`, with none of your own art in it: hints at the top, a sundial, the party together in one frame, and a compass, or the minimap where there is one.

```jsonc
[
  { "id": "mymod:menulook/panel", "box": { "fill": [18, 14, 12, 225], "border": 2, "borderColor": [178, 128, 62, 255], "corners": { "topLeft": 6, "topRight": 6, "bottomRight": 6, "bottomLeft": 6 } } },
  { "id": "mymod:menulook/hud_face", "box": { "fill": [52, 40, 96, 255], "border": 1, "borderColor": [214, 172, 96, 255] } },
  { "id": "mymod:menulook/hud_name", "color": [240, 226, 196, 255] },
  { "id": "mymod:menulook/hud_bar", "box": { "fill": [0, 0, 0, 200], "border": 1, "borderColor": [90, 64, 36, 255] } },
  { "id": "mymod:menulook/hud_health", "box": { "fill": [196, 44, 32, 255] } },
  { "id": "mymod:menulook/ring", "picture": { "tint": [255, 206, 120, 190] } },
  { "id": "mymod:menulook/hint", "color": [246, 240, 226, 255], "box": { "fill": [0, 0, 0, 96], "feather": { "left": 14, "top": 14, "right": 14, "bottom": 14 } },
    "buttons": { "cap": "mymod:menulook/cap", "colors": { "pad.a": [130, 230, 120, 255], "pad.b": [250, 110, 96, 255] } } },
  { "id": "mymod:menulook/cap", "color": [255, 255, 255, 255], "box": { "fill": [40, 44, 56, 235], "border": 1, "borderColor": [170, 176, 190, 255], "corners": { "topLeft": 4, "topRight": 4, "bottomRight": 4, "bottomLeft": 4 } } },

  { "id": "mymod:menu/hud", "label": "A framed HUD", "kind": "TrekHud", "resolution": "Native",
    "styles": { "aidyn:menustyle/smaller": { "height": 360, "root": "hud" } },
    "elements": {
      "hud": { "width": "fill", "height": "fill" },

      "hints": { "parent": "hud", "x": 18, "y": 16, "look": "mymod:menulook/hint",
        "text": "{button.move} Walk\n{button.camera} Camera\n{button.use} Talk, open, search\n{button.portraits} Party\n{button.sneak} + {button.move} Sneak\n{button.pause} Pause menu" },

      "sundial": { "parent": "hud", "at": [0, 1], "x": 24, "y": -22, "look": "mymod:menulook/ring", "image": "aidyn:image/0x001B" },
      "rays": { "parent": "sundial", "at": [0.5, 0.5], "image": "aidyn:image/0x01BA", "tint": [255, 214, 150, 110] },
      "moon": { "parent": "sundial", "order": 1, "at": [0.5, 0.5], "visible": { "bind": "sky" }, "image": { "bind": "moon.picture" }, "tint": [190, 200, 255, 200] },
      "sun": { "parent": "sundial", "order": 2, "at": [0.5, 0.5], "visible": { "bind": "sky" }, "image": "aidyn:image/0x01BB",
        "orbit": { "angle": { "bind": "time.hour", "stops": [[0, 180], [24, 540]] }, "radius": 26 },
        "tint": { "bind": "time.hour", "stops": [[5, [120, 100, 190, 120]], [7, [255, 200, 130, 255]], [19, [255, 200, 130, 255]], [21, [120, 100, 190, 120]]] } },

      "party": { "parent": "hud", "order": 1, "at": [0.5, 1], "y": { "bind": "raised", "stops": [[0, 90], [1, -10]] }, "glide": 28, "look": "mymod:menulook/panel",
        "padding": { "left": 5, "top": 7, "right": 5, "bottom": 6 }, "stack": "Row", "rows": { "bind": "party", "as": "member" } },
      "place": { "parent": "party", "visible": { "bind": "member.there" }, "margin": { "left": 3, "right": 3 }, "stack": "Column", "align": [0.5, 0], "gap": 2 },
      "face": { "parent": "place", "width": 48, "height": 48, "padding": { "left": 2, "top": 2, "right": 2, "bottom": 2 }, "look": "mymod:menulook/hud_face", "image": { "bind": "member.portrait" },
        "tint": { "bind": "member.dead", "stops": [[0, [255, 255, 255, 255]], [1, [90, 80, 90, 255]]] } },
      "name": { "parent": "place", "order": 1, "maxWidth": 48, "ellipsis": true, "text": "{member.name}", "look": "mymod:menulook/hud_name" },
      "bar": { "parent": "place", "order": 2, "width": 48, "height": 5, "padding": { "left": 1, "top": 1, "right": 1, "bottom": 1 }, "look": "mymod:menulook/hud_bar" },
      "health": { "parent": "bar", "width": { "bind": "member.health", "each": "100%" }, "height": "fill", "glide": 20, "look": "mymod:menulook/hud_health" },

      "compass": { "parent": "hud", "order": 2, "at": [1, 1], "x": -24, "y": -22, "visible": { "bind": "minimap", "inverted": true }, "look": "mymod:menulook/ring", "image": "aidyn:image/0x001B" },
      "north": { "parent": "compass", "at": [0.5, 0.5], "image": "aidyn:image/0x0018", "orbit": { "angle": { "bind": "heading", "each": -1 }, "radius": 27 },
        "tint": { "bind": "heading.north", "stops": [[-1, [255, 255, 255, 60]], [1, [255, 255, 255, 255]]] } },
      "east": { "parent": "compass", "at": [0.5, 0.5], "image": "aidyn:image/0x0017", "orbit": { "angle": { "bind": "heading", "from": 90, "each": -1 }, "radius": 27 },
        "tint": { "bind": "heading.east", "stops": [[-1, [255, 255, 255, 60]], [1, [255, 255, 255, 255]]] } },
      "south": { "parent": "compass", "at": [0.5, 0.5], "image": "aidyn:image/0x0019", "orbit": { "angle": { "bind": "heading", "from": 180, "each": -1 }, "radius": 27 },
        "tint": { "bind": "heading.south", "stops": [[-1, [255, 255, 255, 60]], [1, [255, 255, 255, 255]]] } },
      "west": { "parent": "compass", "at": [0.5, 0.5], "image": "aidyn:image/0x001A", "orbit": { "angle": { "bind": "heading", "from": 270, "each": -1 }, "radius": 27 },
        "tint": { "bind": "heading.west", "stops": [[-1, [255, 255, 255, 60]], [1, [255, 255, 255, 255]]] } },

      "minimap": { "parent": "hud", "order": 2, "at": [1, 1], "x": -16, "y": -14, "width": 84, "height": 84, "padding": { "left": 3, "top": 3, "right": 3, "bottom": 3 },
        "visible": { "bind": "minimap" }, "look": "mymod:menulook/panel" },
      "plan": { "parent": "minimap", "width": "fill", "height": "fill", "map": {} }
    } },
  { "patch": "aidyn:game/0", "menus": { "TrekHud": "mymod:menu/hud" } }
]
```

- **It has one style,** 360 units tall, so it's that whichever menu style the player picks. The game's font and pictures come in at the size they have in *Smaller*, which has 360 lines.
- **`hints`** is one text with a `\n` between its lines, with [buttons](#buttons-in-a-text) in it.
- **`sundial`**: the sun's `orbit` takes it once round in a day, from the foot at midnight to the top at noon, and its `tint` dims it by night. `rays` and `moon` are in the ring, so they go where it goes.
- **`party`** is the frame, and its rows are the four places in the party. `place` is only there with someone in it, and the frame is as wide as those there are. That's why the room between them is `place`'s `margin`: a `gap` would be there for an empty place too.
- **`face`** has both a box and the portrait, and its `padding` keeps the picture off the box's line. Someone who's dead is darker, by the `tint`.
- **`y`** goes by `raised`, so that B puts the party away and walking brings it down, as in the game's own HUD, and `glide` is how long that takes.
- **`compass`**: each letter goes round by the way the camera looks, and is brightest at the top, where it's looking. `heading.north` is 1 when that's north and −1 when it's south.
- The last record has the game use it.

To see it: `hbht-cli mod picture mymod:menu/hud hud.png --situation night --pad`.

### Hints that a key hides

The HUD above has its hints up for good. With this beside it, in a file whose name comes after, the player can be rid of them:

```jsonc
[
  { "id": "mymod:setting/hints", "name": "Button Hints", "control": { "key": "key.h", "button": "pad.rs" } },
  { "patch": "mymod:menu/hud", "elements": {
    "hints": { "visible": { "bind": "setting.mymod:hints" },
      "text": "{button.move} Walk\n{button.camera} Camera\n{button.use} Talk, open, search\n{button.portraits} Party\n{button.sneak} + {button.move} Sneak\n{button.pause} Pause menu\n{button.setting.mymod:hints} Hide these" }
  } }
]
```

- **`{button.setting.mymod:hints}`** is the button for it, as `{button.use}` is for the game's. It's whatever the player has made it.

### Popups

A message such as how much gold you picked up, what a trap did, and a question such as a trap's are all `aidyn:menu/popup`, wherever they come up: over the world, the pause menu, a shop or the title. Its `text` is what's said and its `choices` are the answers, as a conversation's are, and [the table](systems/menu-models.md#popup) has the rest. This makes the message's box blue, with a line round it, and its text gold. The game's box fades out past its edge, and has little room inside, so one with a line round it needs more. The menu has two boxes, one for a message and one for a question:

```jsonc
[
  { "patch": "aidyn:menulook/popup_box", "box": { "fill": [20, 30, 70, 220], "feather": null, "border": 1, "borderColor": [190, 160, 90, 255] } },
  { "patch": "aidyn:menulook/popup_message", "color": [255, 225, 150, 255] },
  { "patch": "aidyn:menu/popup", "elements": {
    "message": { "padding": { "left": 8, "top": 7, "right": 8, "bottom": 7 } },
    "question": { "padding": { "left": 8, "top": 7, "right": 8, "bottom": 7 } }
  } }
]
```

If you make one of your own, give it somewhere to show `choices`. Without them the player can't see what they're answering, though the buttons still work. To have some look different from the rest, go by `about`, which names what the popup is about: `"visible": { "bind": "about", "is": "MustTake" }` is only for what must be taken. `fadeIn` and `fadeOut` are only how it looks: the game takes a press a fifteenth of a second after it comes up, and goes on as soon as it's closed.

### The pause menu

`aidyn:menu/pause` is what's round the tabs: the world darkened, the scroll they're on, and how they slide. What's on them it puts somewhere with `screen`: [the System tab's](#saves-options-and-the-title), [the Party tab](#the-party-tab-and-shops), and [the World tab and the journal](#the-map-the-journal-and-books), each a menu of its own. The scroll is a part of its own, `aidyn:menu/scroll`, so a change to it is a small one. This lights its rollers blue:

```jsonc
[
  { "patch": "aidyn:menu/scroll",
    "elements": {
      "left_end": { "scene": { "light": { "own": false, "ambient": [60, 70, 130, 255], "lamps": [{ "color": [150, 180, 255, 255], "from": [-1, 1, 0] }] } } },
      "right_end": { "scene": { "light": { "own": false, "ambient": [60, 70, 130, 255], "lamps": [{ "color": [150, 180, 255, 255], "from": [1, 1, 0] }] } } }
    } }
]
```

The paper's edges go with the rollers. For one that stays where it is instead, take its roller away and give the edge a place: `"left_end": null, "paper": { "clip": { "left": 40, "follow": { "left": null } } }` starts the paper 40 from the screen's left, and it unrolls to the right.

And this has no scroll at all: a dark window at the screen's own pixels that comes up as the world darkens, whose tabs fade from one to the next:

```jsonc
[
  { "id": "mymod:menulook/night", "box": { "fill": [8, 10, 30, 255] } },
  { "id": "mymod:menulook/window", "box": { "fill": [60, 50, 40, 255], "corners": { "topLeft": 40, "topRight": 40, "bottomLeft": 40, "bottomRight": 40 }, "border": 3, "borderColor": [200, 170, 110, 255] } },
  { "id": "mymod:menu/pause", "kind": "Pause", "resolution": "Native",
    "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "screen" } },
    "tracks": { "up": { "stops": { "away": 0, "there": 15 } } },
    "transitions": {
      "opening": { "moves": [{ "track": "up", "from": "away", "to": "there" }], "input": 10, "meanwhile": true },
      "closing": { "moves": [{ "track": "up", "to": "away" }], "meanwhile": true }
    },
    "elements": {
      "screen": { "width": "100%", "height": "100%" },
      "dark": { "parent": "screen", "width": "100%", "height": "100%", "look": "mymod:menulook/night", "opacity": { "bind": "dark", "stops": [[0, 0], [1, 0.7]] } },
      "window": { "parent": "screen", "order": 1, "at": [0.5, 0.5], "width": 1460, "height": 1040, "look": "mymod:menulook/window", "visible": { "bind": "shown" }, "group": true,
        "opacity": { "bind": "up", "stops": [[0, 0], [15, 1]] }, "shift": { "y": { "bind": "up", "stops": [[0, 60], [15, 0]] } }, "clip": {} },
      "system": { "parent": "window", "at": [0.5, 0.5], "width": 1440, "height": 1080, "visible": { "bind": "tabs.system" }, "opacity": { "bind": "tab.position", "stops": [[0, 1], [0.5, 0]] }, "screen": { "show": "system" } },
      "party": { "parent": "window", "at": [0.5, 0.5], "width": 1440, "height": 1080, "visible": { "bind": "tabs.party" }, "opacity": { "bind": "tab.position", "stops": [[0.5, 0], [1, 1], [1.5, 0]] }, "screen": { "show": "party" } },
      "world": { "parent": "window", "at": [0.5, 0.5], "width": 1440, "height": 1080, "visible": { "bind": "tabs.world" }, "opacity": { "bind": "tab.position", "stops": [[1.5, 0], [2, 1]] }, "screen": { "show": "world" } },
      "journal": { "parent": "screen", "order": 2, "width": "100%", "height": "100%", "visible": { "bind": "shown" }, "screen": { "show": "journal" } }
    } },
  { "patch": "aidyn:game/0", "menus": { "Pause": "mymod:menu/pause" } }
]
```

- **A tab is as large as the game's,** 320 by 240 of its pixels. The original style has 240 of those to a screen, so here, where the screen is 1,080 tall, it's 1,440 by 1,080.
- **`tab.position`** is 0 on the System tab, 1 on the Party tab and 2 on the World tab, and between them as they slide. `tabs.system` and the others say which there are, as a battle has no World tab and a shop has only the Party tab.
- **`input`** is how many ticks it is before the player can press anything. `meanwhile` has it come up while the world darkens, rather than after.
- **`opening` and `closing`** are for every tab. `opening_system`, `opening_party`, `opening_world` and `opening_alone`, a shop's, are for one, and there's a `closing_` for each.
- **It opens and closes whatever you write:** nothing takes longer than ten seconds, and with no transitions it's there at once.

`hbht-cli mod picture mymod:menu/pause up.png --situation opening --ticks 8` is a picture of it 8 ticks in, and the editor's page of it opens, slides and closes it, and can be held at any tick.

### Saves, options and the title

The System tab's pages are each a menu: `aidyn:menu/system` is its list, and `options`, `saves` and `naming` are what it opens. They're also what the title and the short pause show, in a dark box rather than on the paper, and it's the same elements in both: move or recolour one, and it's so everywhere. `aidyn:menu/title` and `aidyn:menu/short_pause` are what's round them.

**`where`** says which it is: `Trek` and `Battle` are on the paper, `Title` and `ShortPause` in the box. What's different goes by it. The looks come in twos, `aidyn:menulook/options_row` for the paper and `title_options_row` for the box, and an element names both: `"look": { "bind": "where", "stops": [["Trek", "aidyn:menulook/options_row"], ["Title", "aidyn:menulook/title_options_row"], ["ShortPause", "aidyn:menulook/title_options_row"]] }`. One that's left out, as `Battle` is here, is as the first. A number, a size or a colour can go by it too, and so can `fadeIn`, `fadeOut` and a `change`'s `ticks`. Each menu's `menu` element is the box itself, and its `title` is the picture at the top. In the options, `links`, `volumes`, `settings` and `controls` are what's under that, by page.

**A save screen that shows every save.** The game's has one at a time. This is a list of them all at the screen's own pixels, and a click on one picks it:

```jsonc
[
  { "id": "mymod:menulook/sheet", "box": { "fill": [222, 200, 168, 255], "border": 3, "borderColor": [90, 60, 50, 255] } },
  { "id": "mymod:menulook/save", "color": [90, 60, 50, 255], "chosen": { "color": [20, 10, 5, 255] } },
  { "id": "mymod:menulook/save_row", "chosen": { "box": { "fill": [130, 80, 50, 60], "border": 3, "borderColor": [130, 80, 50, 255] } } },
  { "id": "mymod:menu/saves", "kind": "Saves", "resolution": "Native",
    "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "page" } },
    "elements": {
      "page": { "at": [0.5, 0.5], "width": 1440, "height": 1080 },
      "sheet": { "parent": "page", "at": [0.5, 0], "y": 125, "width": 960, "height": 790, "look": "mymod:menulook/sheet" },
      "list": { "parent": "page", "order": 1, "at": [0.5, 0], "y": 150, "width": 900, "height": 660, "stack": "Column", "gap": 12, "rows": { "bind": "saves", "as": "one" }, "scroll": { "ticks": 10 }, "ease": "Out" },
      "save": { "parent": "list", "width": "fill", "height": 102, "press": "show", "look": "mymod:menulook/save_row" },
      "picture": { "parent": "save", "order": 1, "at": [0, 0.5], "x": 10, "width": 112, "height": 84, "image": { "bind": "one.picture" } },
      "name": { "parent": "save", "order": 1, "x": 145, "y": 8, "width": 480, "text": "{one.name}", "look": "mymod:menulook/save", "ellipsis": true },
      "hours": { "parent": "save", "order": 1, "x": 145, "y": 54, "text": "{one.hours}", "look": "mymod:menulook/save" },
      "leader": { "parent": "save", "order": 1, "at": [1, 0.5], "x": -10, "width": 84, "height": 84, "image": { "bind": "one.portrait.1" } },
      "does": { "parent": "page", "order": 1, "at": [0.5, 0], "y": 840, "stack": "Row", "gap": 90, "rows": { "bind": "actions", "as": "action" } },
      "action": { "parent": "does", "text": "{action.text}", "look": "mymod:menulook/save" }
    } },
  { "patch": "aidyn:game/0", "menus": { "Saves": "mymod:menu/saves" } }
]
```

- **`saves`** has every one, with the same to say of each. `save.name`, `save.picture` and so on are the one that's picked, which is what the actions are for.
- **`one.there`** is off for the new save at the head of the save screen, which has a name and no picture.
- **The stick's left and right** go from save to save, and up and down through the actions, however your menu lays them out.

**Options in two columns.** The options are rows as well, and each says which it is, so a list can show only some of them. This has the Video page's in twos, with what each is set to under its name:

```jsonc
{ "patch": "aidyn:menu/options", "elements": {
  "settings": { "visible": { "bind": "page", "is": ["Enhancements", "Mods"] } },
  "columns": { "parent": "menu", "order": 1, "width": 256, "margin": { "top": 40, "bottom": 6 }, "padding": { "left": 10 }, "stack": "Row", "gap": 8, "visible": { "bind": "page", "is": "Video" } },
  "first": { "parent": "columns", "width": 114, "stack": "Column", "gap": 14, "rows": { "bind": "rows", "as": "row" } },
  "second": { "parent": "columns", "order": 1, "width": 114, "stack": "Column", "gap": 14, "rows": { "bind": "rows", "as": "row" } },
  "in_first": { "parent": "first", "width": "fill", "stack": "Column", "visible": { "bind": "row.number", "is": [1, 3, 5, 7, 9, 11, 13, 15] } },
  "in_second": { "parent": "second", "width": "fill", "stack": "Column", "visible": { "bind": "row.number", "is": [2, 4, 6, 8, 10, 12, 14, 16] } },
  "first_name": { "parent": "in_first", "maxWidth": 114, "text": "{row.text}", "look": { "bind": "where", "stops": [["Trek", "aidyn:menulook/options_row"], ["Title", "aidyn:menulook/title_options_row"], ["ShortPause", "aidyn:menulook/title_options_row"]] } },
  "first_value": { "parent": "in_first", "order": 1, "x": 8, "maxWidth": 106, "text": "{row.value}", "look": { "bind": "where", "stops": [["Trek", "aidyn:menulook/options_row"], ["Title", "aidyn:menulook/title_options_row"], ["ShortPause", "aidyn:menulook/title_options_row"]] }, "press": "step" },
  "second_name": { "parent": "in_second", "maxWidth": 114, "text": "{row.text}", "look": { "bind": "where", "stops": [["Trek", "aidyn:menulook/options_row"], ["Title", "aidyn:menulook/title_options_row"], ["ShortPause", "aidyn:menulook/title_options_row"]] } },
  "second_value": { "parent": "in_second", "order": 1, "x": 8, "maxWidth": 106, "text": "{row.value}", "look": { "bind": "where", "stops": [["Trek", "aidyn:menulook/options_row"], ["Title", "aidyn:menulook/title_options_row"], ["ShortPause", "aidyn:menulook/title_options_row"]] }, "press": "step" }
} }
```

- **The options' look is in the slim font** where a text is wider than its `maxWidth` (`"slim": "TooWide"`), so what's long fits its column.
- **Each column has a row for every option,** and shows half of them. A row with nothing in it to see takes no room, and has no `gap`.
- **The game's `settings`** are the list of the Video page, Enhancements and Mods. Here it's left to the last two, and what's yours is there on the first.
- **`row.setting`** names an option whatever it's called, to give one a place or a picture of its own: `"visible": { "bind": "row.setting", "is": "Audio" }`.
- **A row that you leave out is still there.** The stick goes to it, and while it's on one that your menu has nothing for, the game's own menu is up instead. So nobody is kept from their controls, or from Quit.
- **Up and down go through the rows in order,** whatever shape they're in, and here that's from one column to the other.

**The name entry's keys** are a list, `keys`, and up and down go by how many are in a row. That's 13, and to lay them out in tens, say so in the game's record beside your menu: `{ "patch": "aidyn:game/0", "nameColumns": 10 }`. Each key then has its `key.row` and `key.column`.

### The Party tab, and shops

The Party tab is `aidyn:menu/party`, and three more take its place: `aidyn:menu/barter` for shops and loot, `aidyn:menu/training`, and `aidyn:menu/spoils` for what a battle came to. Over them come `aidyn:menu/details`, `aidyn:menu/crafting` for a skill's choices, and `aidyn:menu/hint`. The page with the member shown on it, the lists' rows and the parchment are parts that they share, such as `aidyn:menu/party_page` and `aidyn:menu/party_item`, so a change to one is in all of them.

This gives a shop, and the loot, a larger picture of what the cursor is on, with its name:

```jsonc
{ "patch": "aidyn:menu/barter", "elements": {
  "chosen": { "parent": "window", "order": 9, "x": 30, "y": 182, "stack": "Row", "gap": 6, "visible": { "bind": "about.icon" } },
  "chosen_picture": { "parent": "chosen", "width": 32, "height": 32, "image": { "bind": "about.icon" } },
  "chosen_name": { "parent": "chosen", "order": 1, "width": 88, "y": 10, "text": "{about.name}", "wrap": true, "look": "aidyn:menulook/party_words" }
} }
```

And this is a Party tab at the screen's own pixels that has everyone side by side with what they wear, and one list under them:

```jsonc
[
  { "id": "mymod:menulook/one", "box": { "fill": [60, 40, 30, 40], "border": 2, "borderColor": [130, 80, 80, 255], "corners": { "topLeft": 16, "topRight": 16, "bottomLeft": 16, "bottomRight": 16 } } },
  { "id": "mymod:menulook/shown", "box": { "fill": [130, 80, 80, 50], "corners": { "topLeft": 16, "topRight": 16, "bottomLeft": 16, "bottomRight": 16 } } },
  { "id": "mymod:menulook/hollow", "box": { "fill": [60, 40, 30, 70], "corners": { "topLeft": 8, "topRight": 8, "bottomLeft": 8, "bottomRight": 8 } } },
  { "id": "mymod:menulook/blood", "box": { "fill": [160, 40, 40, 255] } },
  { "id": "mymod:menu/slot", "kind": "Part", "resolution": "Native", "parameters": { "icon": { "kind": "Image" } }, "elements": {
      "hollow": { "width": 70, "height": 70, "look": "mymod:menulook/hollow" },
      "icon": { "parent": "hollow", "at": [0.5, 0.5], "width": 64, "height": 64, "image": { "bind": "icon" } }
    } },
  { "id": "mymod:menu/company", "kind": "Party", "resolution": "Native",
    "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "all" } },
    "elements": {
      "all": { "at": [0.5, 0.5], "width": 1440, "height": 1080, "opacity": { "bind": "veil", "stops": [[0, 1], [1, 0]] }, "group": true },
      "page": { "parent": "all", "width": "100%", "height": "100%", "image": "aidyn:image/0xF0D9" },
      "company": { "parent": "all", "order": 1, "x": 70, "y": 100, "stack": "Row", "gap": 8, "rows": { "bind": "party", "as": "one" } },
      "one": { "parent": "company", "width": 322, "height": 540, "look": "mymod:menulook/one", "press": "member" },
      "one_shown": { "parent": "one", "width": "100%", "height": "100%", "look": "mymod:menulook/shown", "visible": { "bind": "one.place", "is": 0 } },
      "one_portrait": { "parent": "one", "order": 1, "x": 10, "y": 10, "width": 130, "height": 130, "image": { "bind": "one.portrait" } },
      "one_name": { "parent": "one", "order": 1, "x": 150, "y": 14, "width": 164, "text": "{one.name}", "ellipsis": true, "look": "aidyn:menulook/party_words" },
      "one_health": { "parent": "one", "order": 1, "x": 150, "y": 64, "text": "{one.health.now}/{one.health.most}", "look": "aidyn:menulook/party_words" },
      "one_bar": { "parent": "one", "order": 1, "x": 150, "y": 118, "width": 160, "height": 16, "look": "mymod:menulook/hollow" },
      "one_left": { "parent": "one_bar", "width": { "bind": "one.health", "each": "100%" }, "height": "fill", "glide": 15, "look": "mymod:menulook/blood" },
      "gear": { "parent": "one", "order": 1, "x": 9, "y": 160 },
      "weapon": { "parent": "gear", "x": 0, "y": 0, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.weapon" } } },
      "shield": { "parent": "gear", "x": 78, "y": 0, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.shield" } } },
      "helmet": { "parent": "gear", "x": 156, "y": 0, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.helmet" } } },
      "armor": { "parent": "gear", "x": 234, "y": 0, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.armor" } } },
      "gloves": { "parent": "gear", "x": 0, "y": 78, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.gloves" } } },
      "boots": { "parent": "gear", "x": 78, "y": 78, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.boots" } } },
      "cloak": { "parent": "gear", "x": 156, "y": 78, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.cloak" } } },
      "belt": { "parent": "gear", "x": 234, "y": 78, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.belt" } } },
      "amulet": { "parent": "gear", "x": 0, "y": 156, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.amulet" } } },
      "ring1": { "parent": "gear", "x": 78, "y": 156, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.ring1" } } },
      "ring2": { "parent": "gear", "x": 156, "y": 156, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.ring2" } } },
      "wand": { "parent": "gear", "x": 234, "y": 156, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.wand" } } },
      "scroll1": { "parent": "gear", "x": 0, "y": 234, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.scroll1" } } },
      "scroll2": { "parent": "gear", "x": 78, "y": 234, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.scroll2" } } },
      "scroll3": { "parent": "gear", "x": 156, "y": 234, "menu": "mymod:menu/slot", "with": { "icon": { "bind": "one.worn.scroll3" } } },
      "items": { "parent": "all", "order": 2, "x": 70, "y": 660, "width": 620, "height": 300, "stack": "Column", "rows": { "bind": "items", "as": "item" }, "scroll": { "ticks": 8 }, "ease": "Out", "visible": { "bind": "list", "is": "Inventory" } },
      "item": { "parent": "items", "width": "fill", "height": 50, "stack": "Row", "gap": 12 },
      "item_icon": { "parent": "item", "width": 46, "height": 46, "image": { "bind": "item.icon" } },
      "item_name": { "parent": "item", "order": 1, "width": "fill", "text": "{item.name}", "ellipsis": true, "look": "aidyn:menulook/party_row" },
      "skills": { "parent": "all", "order": 2, "x": 70, "y": 660, "width": 620, "height": 300, "stack": "Column", "rows": { "bind": "skills", "as": "skill" }, "scroll": { "ticks": 8 }, "ease": "Out", "visible": { "bind": "list", "is": "Skills" } },
      "skill": { "parent": "skills", "width": "fill", "height": 50, "text": "{skill.name} {skill.value}", "look": "aidyn:menulook/party_row" },
      "spells": { "parent": "all", "order": 2, "x": 70, "y": 660, "width": 620, "height": 300, "stack": "Column", "rows": { "bind": "spells", "as": "spell" }, "scroll": { "ticks": 8 }, "ease": "Out", "visible": { "bind": "list", "is": "Spells" } },
      "spell": { "parent": "spells", "width": "fill", "height": 50, "text": "{spell.name} {spell.rank}", "look": "aidyn:menulook/party_row" },
      "stats": { "parent": "all", "order": 2, "x": 70, "y": 660, "width": 620, "height": 300, "stack": "Column", "rows": { "bind": "stats", "as": "stat" }, "scroll": { "ticks": 8 }, "ease": "Out", "visible": { "bind": "list", "is": "Stats" } },
      "stat": { "parent": "stats", "width": "fill", "height": 50, "text": "{stat.name} {stat.value}", "look": "aidyn:menulook/party_row" },
      "about": { "parent": "all", "order": 2, "x": 740, "y": 660, "width": 630, "height": 300, "stack": "Row", "gap": 20 },
      "about_picture": { "parent": "about", "width": 128, "height": 128, "image": { "bind": "about.icon" }, "visible": { "bind": "about.icon" } },
      "about_name": { "parent": "about", "order": 1, "width": "fill", "text": "{about.name}", "wrap": true, "look": "aidyn:menulook/party_words" }
    } },
  { "patch": "aidyn:game/0", "menus": { "Party": "mymod:menu/company" } }
]
```

- **`party`** is a list of everyone, and what's under `one` is there for each of them: `one.name`, `one.worn.shield`. `one.place` is 0 for the member shown, and `"press": "member"` shows whoever's clicked.
- **`list`** is which of the four is open, as the buttons turn them. Show all four, as this does, or the player opens one they can't see.
- **`about`** is what the cursor is on. `about.lines` has what the details say of it, for a screen with room for them all the time.
- **What can be done stays the game's:** what can be worn, and by whom, what's refused in a battle, and prices. A menu only shows and asks.
- **`aidyn:image/0xF0D9`** is the tab's parchment with nothing painted on it.
- **`veil`** goes from 0 to 1 as the player turns to the next tab. The game's fades into its paper, and this one fades away.

To see the shop and the tab: `hbht-cli mod picture aidyn:menu/barter shop.png --situation buying`, and `hbht-cli mod picture mymod:menu/company party.png --situation inventory --size 1440x1080`.

### The map, the journal and books

The pause menu's World tab, the journal over it, and the page that books, signs and help share are menus of their own, `aidyn:menu/world`, `aidyn:menu/journal` and `aidyn:menu/backdrop`.

**The journal** is a page of text that the player scrolls, its entries one under another. This has it in a window at the screen's own pixels, the newest entry in gold:

```jsonc
[
  { "id": "mymod:menulook/journal", "box": { "fill": [30, 26, 40, 245], "corners": { "topLeft": 30, "topRight": 30, "bottomLeft": 30, "bottomRight": 30 }, "border": 3, "borderColor": [200, 170, 110, 255] } },
  { "id": "mymod:menulook/journal_text", "font": "aidyn:font/0", "color": [235, 228, 210, 255] },
  { "id": "mymod:menu/journal", "kind": "Journal", "resolution": "Native", "fadeIn": 8, "fadeOut": 5,
    "styles": { "aidyn:menustyle/original": { "height": 540, "root": "screen" } },
    "elements": {
      "screen": { "width": "100%", "height": "100%" },
      "window": { "parent": "screen", "at": [0.5, 0.5], "width": 680, "height": 480, "look": "mymod:menulook/journal" },
      "entries": { "parent": "window", "x": 30, "y": 26, "width": 620, "height": 390, "stack": "Column", "gap": 16, "rows": { "bind": "entries", "as": "entry" }, "scroll": { "pace": 14 } },
      "entry": { "parent": "entries", "width": "fill", "text": "{entry.number}. {entry.text}", "wrap": true, "look": "mymod:menulook/journal_text",
        "ink": { "color": { "bind": "entry.new", "stops": [[0, [235, 228, 210, 255]], [1, [255, 210, 120, 255]]] } } },
      "none": { "parent": "window", "x": 30, "y": 26, "width": 620, "text": "{none}", "wrap": true, "look": "mymod:menulook/journal_text" },
      "more": { "parent": "window", "order": 1, "at": [0.5, 1], "y": -20, "text": "More below", "visible": { "bind": "entries.below" }, "look": "mymod:menulook/journal_text" },
      "close": { "parent": "window", "order": 1, "at": [1, 1], "x": -30, "y": -20, "text": "Close", "press": "back", "look": "mymod:menulook/journal_text" }
    } },
  { "patch": "aidyn:game/0", "menus": { "Journal": "mymod:menu/journal" } }
]
```

- **`pace`** is how many of the menu's units the page goes in a tick while up or down is held, so 14 here is more than the whole window in a second. It gets up to that and slows to a stop by itself. A tap moves it a few lines, and the mouse's wheel a quarter of what's in sight. It's for a list with no cursor: one with a cursor follows it, in so many `ticks`.
- **It opens** with the newest entry in sight, or at its end.
- **Your own pages can have it too:** in a [menu of your own](#a-screen-of-your-own) where no list has a cursor, up and down scroll any list that has a `pace`.
- **For letters of your own,** give the look [your font](modding.md#fonts) and a `size`.

**The map** is `pieces`, those the party has found, each with a picture and a place on the game's page, 320 by 240. To have it larger, stretch the places with `each`, how many pixels there are for each of the page's, and the pictures with `scale` by as much. This is a map as tall as the screen, a fifth larger than the game's, with the date, the moon and the choices beside it. The holder with no size keeps every piece at the same corner:

```jsonc
[
  { "id": "mymod:menulook/map", "color": [70, 40, 30, 255], "font": "aidyn:font/0", "chosen": { "color": [170, 60, 40, 255] } },
  { "id": "mymod:menulook/map_paper", "box": { "fill": [214, 186, 160, 255] } },
  { "id": "mymod:menu/world", "kind": "World", "resolution": "Lines",
    "styles": { "aidyn:menustyle/original": { "height": 1080, "root": "screen" } },
    "elements": {
      "screen": { "width": "100%", "height": "100%", "look": "mymod:menulook/map_paper" },
      "map": { "parent": "screen", "at": [0, 0.5], "x": 60, "width": 850, "height": 1080, "clip": {} },
      "sheet": { "parent": "map", "y": -81, "width": 1728, "height": 1296, "image": "aidyn:image/0x00DA" },
      "pieces": { "parent": "sheet", "width": "100%", "stack": "Column", "rows": { "bind": "pieces", "as": "piece" } },
      "piece_place": { "parent": "pieces", "width": 0, "height": 0 },
      "piece": { "parent": "piece_place", "x": { "bind": "piece.x", "each": 5.4 }, "y": { "bind": "piece.y", "each": 5.4 }, "scale": 1.2, "image": { "bind": "piece.picture" }, "look": "aidyn:menulook/world_piece" },
      "towns": { "parent": "sheet", "order": 1, "width": "100%", "stack": "Column", "rows": { "bind": "towns", "as": "town" } },
      "town_place": { "parent": "towns", "width": 0, "height": 0 },
      "town": { "parent": "town_place", "x": { "bind": "town.x", "each": 5.4 }, "y": { "bind": "town.y", "each": 5.4 }, "scale": 1.2, "image": { "bind": "town.picture" } },
      "ring": { "parent": "sheet", "order": 2, "x": { "bind": "here.x", "each": 5.4 }, "y": { "bind": "here.y", "each": 5.4 }, "scale": 1.2, "image": { "bind": "here.picture" }, "visible": { "bind": "here" }, "look": "aidyn:menulook/world_ring" },
      "side": { "parent": "screen", "order": 1, "at": [0, 0.5], "x": 960, "width": 460, "stack": "Column", "gap": 30 },
      "date": { "parent": "side", "width": "fill", "text": "{season}, day {day}", "wrap": true, "look": "mymod:menulook/map" },
      "moon": { "parent": "side", "order": 1, "scale": 2, "image": { "bind": "moon.picture" } },
      "places": { "parent": "side", "order": 2, "width": "fill", "stack": "Column", "gap": 16, "rows": { "bind": "places", "as": "place" } },
      "place": { "parent": "places", "text": "{place.text}", "press": "accept", "look": "mymod:menulook/map" }
    } },
  { "patch": "aidyn:game/0", "menus": { "World": "mymod:menu/world" } }
]
```

It's still on the scroll, as [the pause menu](#the-pause-menu) is what decides where a tab goes. A picture with no size of its own is as large on the screen as it is in the game's menus however many units those have, which is why `scale` is 1.2 and not 5.4.

**A book** you add needs no menu: its script names a `backdrop`, whose record has its picture and its colours. A menu for books gets those as `picture`, `color` and `shadow`, and an element's `ink` puts them on its text in place of the look's: `"ink": { "color": { "bind": "color" }, "shadow": { "bind": "shadow" } }`. For another font in every book there is, patch the looks: `{ "patch": "aidyn:menulook/backdrop_text", "font": "mymod:font/book" }`, and `backdrop_choice` likewise. The credits and the captions of a cinematic aren't menus, but have looks to patch as well: `credits_heading`, `credits_name`, `credits_end` and `caption`.

### A battle's screen

In a battle there are two menus. `Battle` is all that's over the arena: the portraits with their bars, the log and the radar. `BattleMenu` is the list of spells or potions that comes up while its button is held. The game's own, `aidyn:menu/battle` and `aidyn:menu/battle_menu`, can be [patched](#changing-one-by-its-fields) like any other. This makes the log's box a little taller:

```jsonc
{ "patch": "aidyn:menu/battle", "elements": { "log": { "height": 60 } } }
```

Or make one of your own. This has the party along the foot with their health in numbers, the enemies along the top with those still to come under them, and a larger radar in the corner. It's one file, `records/battle.json`, with no art or font of its own:

```jsonc
[
  { "id": "mymod:menulook/card", "box": { "fill": [14, 16, 26, 215], "border": 2, "borderColor": [96, 104, 132, 255], "corners": { "topLeft": 10, "topRight": 10, "bottomRight": 10, "bottomLeft": 10 } } },
  { "id": "mymod:menulook/glow", "box": { "fill": [255, 206, 110, 30], "border": 4, "borderColor": [255, 206, 110, 255], "corners": { "topLeft": 12, "topRight": 12, "bottomRight": 12, "bottomLeft": 12 } } },
  { "id": "mymod:menulook/round", "picture": { "corners": { "topLeft": 8, "topRight": 8, "bottomRight": 8, "bottomLeft": 8 } } },
  { "id": "mymod:menulook/battle_words", "color": [232, 234, 242, 255], "shadow": { "color": [0, 0, 0, 200], "x": 2, "y": 2 } },
  { "id": "mymod:menulook/dial", "box": { "fill": [14, 16, 26, 190], "border": 2, "borderColor": [96, 104, 132, 255], "corners": { "topLeft": 110, "topRight": 110, "bottomRight": 110, "bottomLeft": 110 } } },

  { "id": "mymod:menu/battle", "label": "A battle HUD", "kind": "Battle", "resolution": "Native",
    "styles": { "aidyn:menustyle/smallest": { "height": 1080, "root": "hud" } },
    "elements": {
      "hud": { "width": "fill", "height": "fill" },

      "party": { "parent": "hud", "at": [0.5, 1], "y": -28, "stack": "Row", "gap": 14, "rows": { "bind": "party", "as": "ally" } },
      "ally": { "parent": "party", "width": 220, "height": 92, "y": { "bind": "ally.turn", "stops": [[0, 0], [1, -14]] }, "glide": 14, "ease": "Out", "look": "mymod:menulook/card",
        "visible": { "bind": "ally.there" }, "opacity": { "bind": "ally.down", "stops": [[0, 1], [1, 0.45]] } },
      "ally_glow": { "parent": "ally", "order": 1, "width": "fill", "height": "fill", "look": "mymod:menulook/glow", "opacity": { "bind": "ally.turn", "stops": [[0, 0], [1, 1]] }, "glide": 14 },
      "ally_face": { "parent": "ally", "x": 10, "y": 10, "width": 72, "height": 72, "image": { "bind": "ally.portrait", "otherwise": "aidyn:image/0x0125" }, "look": "mymod:menulook/round" },
      "ally_name": { "parent": "ally", "x": 92, "y": 8, "width": 120, "text": "{ally.name}", "ellipsis": true, "look": "mymod:menulook/battle_words" },
      "ally_bar": { "parent": "ally", "x": 92, "y": 40, "width": 116, "height": 12, "fill": [0, 0, 0, 220] },
      "ally_lost": { "parent": "ally_bar", "width": { "bind": "ally.health", "each": "100%" }, "height": "fill", "glide": 90, "ease": "InOut", "fill": [240, 226, 190, 255] },
      "ally_health": { "parent": "ally_bar", "order": 1, "width": { "bind": "ally.health", "each": "100%" }, "height": "fill", "glide": 20, "ease": "Out",
        "fill": { "bind": "ally.health", "stops": [[0, [214, 48, 40, 255]], [0.5, [226, 176, 52, 255]], [1, [84, 190, 96, 255]]] } },
      "ally_points": { "parent": "ally", "x": 92, "y": 58, "text": "{ally.health.now} / {ally.health.most}", "look": "mymod:menulook/battle_words" },

      "enemies": { "parent": "hud", "at": [0.5, 0], "y": 24, "stack": "Row", "gap": 14, "rows": { "bind": "enemies", "as": "enemy" } },
      "enemy": { "parent": "enemies", "width": 250, "height": 74, "look": "mymod:menulook/card", "visible": { "bind": "enemy.fighting" }, "enter": { "y": -90, "opacity": 0 }, "glide": 24, "ease": "Out" },
      "enemy_face": { "parent": "enemy", "x": 9, "y": 9, "width": 56, "height": 56, "image": { "bind": "enemy.portrait", "otherwise": "aidyn:image/0x0125" }, "look": "mymod:menulook/round" },
      "enemy_name": { "parent": "enemy", "x": 76, "y": 8, "width": 166, "text": "{enemy.name}", "ellipsis": true, "look": "mymod:menulook/battle_words",
        "ink": { "color": { "bind": "enemy.mark", "stops": [["Nothing", [232, 234, 242, 255]], ["Fleeing", [240, 176, 40, 255]], ["CanAttack", [150, 214, 150, 255]], ["CanCast", [224, 150, 150, 255]], ["Attacked", [70, 255, 90, 255]], ["Cast", [255, 74, 74, 255]]] } } },
      "enemy_bar": { "parent": "enemy", "x": 76, "y": 36, "width": 160, "height": 8, "fill": [0, 0, 0, 220] },
      "enemy_lost": { "parent": "enemy_bar", "width": { "bind": "enemy.health", "each": "100%" }, "height": "fill", "glide": 90, "ease": "InOut", "fill": [240, 226, 190, 255] },
      "enemy_health": { "parent": "enemy_bar", "order": 1, "width": { "bind": "enemy.health", "each": "100%" }, "height": "fill", "glide": 20, "ease": "Out", "fill": [206, 58, 50, 255] },
      "enemy_points": { "parent": "enemy", "order": 1, "x": 172, "y": 45, "text": "of {enemy.hidden.health.most}", "visible": { "bind": "enemy.health.known" }, "look": "mymod:menulook/battle_words" },

      "waiting": { "parent": "hud", "at": [0.5, 0], "y": 110, "stack": "Row", "gap": 6, "rows": { "bind": "enemies", "as": "enemy" } },
      "waits": { "parent": "waiting", "width": 36, "height": 36, "visible": { "bind": "enemy.reserve" }, "image": { "bind": "enemy.portrait", "otherwise": "aidyn:image/0x0125" }, "look": "mymod:menulook/round",
        "opacity": { "bind": "enemy.down", "stops": [[0, 0.9], [1, 0.3]] } },

      "log": { "parent": "hud", "order": 1, "at": [0.5, 1], "y": -148, "width": 720, "padding": { "left": 20, "top": 10, "right": 20, "bottom": 10 }, "look": "mymod:menulook/card" },
      "line": { "parent": "log", "width": "fill", "text": "{line}", "wrap": true, "textAlign": "Center", "look": "mymod:menulook/battle_words" },

      "radar": { "parent": "hud", "order": 2, "at": [1, 1], "x": -28, "y": -28, "width": 220, "height": 220, "look": "mymod:menulook/dial" },
      "ahead": { "parent": "radar", "at": [0.5, 0], "y": 8, "width": 4, "height": 16, "fill": [160, 168, 196, 255] },
      "bodies": { "parent": "radar", "width": "fill", "height": "fill", "rows": { "bind": "bodies", "as": "body" } },
      "body": { "parent": "bodies", "at": [0.5, 0.5], "width": 10, "height": 10, "orbit": { "angle": { "bind": "body.bearing" }, "radius": { "bind": "body.distance", "stops": [[0, 0], [40, 98]] } },
        "fill": { "bind": "body.side", "stops": [["Middle", [255, 214, 90, 255]], ["Party", [96, 214, 110, 255]], ["Others", [230, 66, 58, 255]]] },
        "opacity": { "bind": "body.aimed", "stops": [["Unaimed", 1], ["Passed", 0.4], ["Taken", 1]] } }
    } },

  { "patch": "aidyn:game/0", "menus": { "Battle": "mymod:menu/battle" } }
]
```

- **It's `Native` and 1,080 units tall,** so its lines are fine and its corners round. Its style is the game's *Smallest*, so the game's font and pictures come in at that size, which suits so much on the screen.
- **`party` and `enemies`** are lists with a row for everyone. In `enemies` the first four are on the field and the rest wait, so `enemies` shows those who are `fighting`, and `waiting` those in `reserve`. A row that isn't shown takes no room, and has no `gap`.
- **The bars** `glide` to where they belong. `ally_lost` is the same bar under it in a pale colour, and slower, so what a blow took stays for a moment.
- **A row goes by who's in it, not by its place.** When someone comes on, their card comes down from the top by its `enter`.
- **`fill` and `ink`'s `color`** can go by names, as `mark`'s do: what the player is aiming at someone.
- **`radar`**: each body is on an `orbit` by its `bearing` and its `distance`, 0 to 40 steps, held at the edge past that.
- **What starts with `hidden`** is what the game doesn't tell the player, such as an enemy's hit points in numbers or whose turn is next. It's yours to show, but it makes the game easier. This one shows an enemy's most hit points only where `health.known` is set, once Sense Aura has told the player.

For the held menu, whatever yours shows, letting the button go chooses the row that the cursor is on. Give its list `"scroll": { "carriesCursor": true }`, so that the mouse's wheel takes the cursor along.

To see it: `hbht-cli mod picture mymod:menu/battle battle.png --situation aim-attack --size 1920x1080`. [What a battle's menus know](systems/menu-models.md#battle) is all there.

## Trying it

- **In the editor**, a menu's Preview changes as you do, with *Hold still* and *Tick* for what moves. *Values* has what it shows, to change for a look.
- **In the game**: [Play here](modding.md#trying-it-in-the-game) for a menu that a place brings up, *Open it in the game* for a screen of your own.
- **By command**: `hbht-cli mod picture aidyn:menu/popup popup.png` draws one with something made up in it. `--situation` picks what, `--style smallest` the style, `--size 1920x1080` the window, `--set gold=250` a value, and `--pad` has a controller's buttons in its text. `hbht-cli mod play --open mymod:menu/board --picture board.png` draws the game itself.
- **With another mod's.** Changes to the same menu add up. But if another mod has the game use a menu of its own there, what you changed of the game's isn't seen, and nothing's wrong with either. The game's log says so as it starts, and `hbht-cli mod check` says it for all that are installed. Where both are wanted, the later mod can patch the other's menu, if it [depends](modding.md#a-plugin) on it.

## If something's wrong

A menu with a mistake is refused by the game. In the editor its Preview still shows what it can, and the Problems panel and `hbht-cli mod check` say which element and what to do about it:

```
elements.line.parent: line is in "wrods", and the menu has no element called that.
elements.choice.text: choice goes by "choice.txt", and the conversation box knows nothing called that. There's line, speaker.name, choice.text, choice.number.
elements.portrait.at: frame is a stack, which places what's in it one after another, so portrait has no at of its own: frame's align places them all, and x and y move this one.
```
