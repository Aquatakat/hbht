# Branding

The drawings, all SVG, with their letters drawn for HBHT, so there's no font to have a licence for:

| Drawing | Where it goes |
| --- | --- |
| `logo.svg` | The logo: the letters in a row over the four schools of magic, Star, Naming, Necromancy and Elemental. For a page's header and anywhere wide |
| `icon.svg` | The game's icon, from 32 pixels up |
| `icon-small.svg` | The game's icon under 32 pixels, where the letters can't be read: the four schools |
| `editor-icon.svg` | The editor's icon, from 32 pixels up: a quill in the schools' place, on brown, so the two are told apart at a glance |
| `editor-icon-small.svg` | The editor's icon under 32 pixels: the quill |

`python tools/icons.py` makes the icon files from them, with Pillow and Chrome or Edge. Run it after changing a drawing, and commit what it writes: `icon.ico`, `icon.png`, `icon.icns`, `editor.ico` and `editor.png` in `src/HBHT`, and the landing page's `logo.svg`, `icon.svg` and `icon.png` in `site`. Where the program uses each is in [releases](../../docs/systems/releases.md#the-icons).
