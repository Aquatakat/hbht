"""Makes the program's and the site's icons from the drawings in assets/branding (assets/branding/README.md).

Usage: python tools/icons.py

Needs Pillow, and Chrome or Edge, which draws the SVGs, out of sight.
"""
import os
import shutil
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from PIL import Image

REPO = Path(__file__).resolve().parent.parent
BRANDING, PROGRAM, SITE = REPO / "assets/branding", REPO / "src/HBHT", REPO / "site"

# Under this many pixels across, an icon is its small drawing: the letters can't be read there.
LETTERS_FROM = 32
# 16, 32, 48, 64, 128 and 256 are what Godot puts in an exported program; 20, 24 and 40 are for a display scaled up.
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
DRAWN = 1024


def browser() -> str:
    found = [shutil.which(n) for n in ("google-chrome", "chromium", "chrome", "msedge")]
    for folder in filter(None, map(os.environ.get, ("ProgramFiles", "ProgramFiles(x86)", "LocalAppData"))):
        found += [str(p) for p in (Path(folder, "Google/Chrome/Application/chrome.exe"), Path(folder, "Microsoft/Edge/Application/msedge.exe")) if p.exists()]
    return next(filter(None, found), None) or sys.exit("It needs Chrome or Edge to draw the SVGs.")


def draw(name: str) -> Image.Image:
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        page, png = Path(folder, "page.html"), Path(folder, "drawn.png")
        page.write_text(f'<body style="margin:0"><img src="{(BRANDING / name).as_uri()}" width="{DRAWN}" height="{DRAWN}" style="display:block">')
        subprocess.run([browser(), "--headless=new", "--disable-gpu", "--hide-scrollbars", "--allow-file-access-from-files", f"--user-data-dir={folder}/profile",
                        "--default-background-color=00000000", f"--window-size={DRAWN},{DRAWN}", f"--screenshot={png}", page.as_uri()],
                       check=True, timeout=60, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        with Image.open(png) as image:
            return image.convert("RGBA")


def at(image: Image.Image, size: int) -> Image.Image:
    return image.resize((size, size), Image.Resampling.LANCZOS)


def ico(large: Image.Image, small: Image.Image, to: Path) -> None:
    frames = [at(small if s < LETTERS_FROM else large, s) for s in SIZES]
    frames[-1].save(to, sizes=[(s, s) for s in SIZES], append_images=frames[:-1])


with ThreadPoolExecutor() as pool:
    icon, icon_small, editor, editor_small = pool.map(draw, ("icon.svg", "icon-small.svg", "editor-icon.svg", "editor-icon-small.svg"))

ico(icon, icon_small, PROGRAM / "icon.ico")
ico(editor, editor_small, PROGRAM / "editor.ico")
at(icon, 256).save(PROGRAM / "icon.png", optimize=True)
at(editor, 256).save(PROGRAM / "editor.png", optimize=True)
icon.save(PROGRAM / "icon.icns")

at(icon_small, 48).save(SITE / "icon.png", optimize=True)
for name in ("logo.svg", "icon-small.svg"):
    shutil.copyfile(BRANDING / name, SITE / name.replace("-small", ""))
