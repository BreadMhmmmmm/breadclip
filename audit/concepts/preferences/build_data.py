"""Read the real presets from the app source, and cut the pet images out of an audit screenshot."""
import json, pathlib, re, sys
from PIL import Image, ImageDraw

here = pathlib.Path(__file__).resolve().parent
tray = here.parents[2] / "Tray"
read = lambda name: (tray / name).read_text(encoding="utf-8-sig")
hexes = lambda values: ["#" + v[2:].zfill(6) for v in values]

themes = [dict(name=n, about=a, light=t == "Light", accent=hexes([c])[0], canvas=hexes([b])[0])
          for n, a, t, c, b in re.findall(r'new\("([^"]+)", "([^"]+)", AppTheme\.(\w+), (0x\w+), (0x\w+)', read("AppearancePresets.cs"))]
next(t for t in themes if t["name"] == "Breadify")["accent"] = "#45d07a"  # the app draws this preset with green accents
styles = [dict(name=n, visual=v, shape=s, colours=hexes([a, b, c]), opacity=int(o), wave=not w)
          for n, v, s, a, b, c, o, w in re.findall(r'new\("([^"]+)",IndicatorVisual\.(\w+),IndicatorShape\.(\w+),(0x\w+),(0x\w+),(0x\w+),(\d+)(,false)?\)', read("IndicatorStyles.cs"))]
palettes = [dict(name=n, colours=hexes([a, b, c])) for n, a, b, c in re.findall(r'new\("([^"]+)",\s*(0x\w+),\s*(0x\w+),\s*(0x\w+)', read("IndicatorColourPresets.cs"))]
fonts = re.findall(r'"([^"]+)"', re.search(r"Options = \[(.*?)\]", read("UiFonts.cs")).group(1))

pets = ["Follow theme", "Golden Bread", "Night Toast", "Breadify", "OLED", "Daylight", "Canvas", "Matcha", "Porcelain", "Rose Milk", "Espresso", "Tidal",
        "After Hours", "Blurple", "Blurple Night", "Toaster", "Liverpool FC", "Man City", "Chelsea", "Man United", "Spurs", "Arsenal"]
shot = Image.open(sys.argv[1]).convert("RGBA")
sheet = Image.new("RGBA", (56 * len(pets), 56))
for i in range(len(pets)):
    x, y = 150 + 143 + 144 * (i % 12), 300 + 217 + 108 * (i // 12)
    tile = shot.crop((x - 28, y - 28, x + 28, y + 28))
    for corner in ((0, 0), (55, 0), (0, 55), (55, 55)):
        ImageDraw.floodfill(tile, corner, (0, 0, 0, 0), thresh=26)
    sheet.paste(tile, (56 * i, 0))
sheet.save(here / "pets.png")
data = dict(themes=themes, styles=styles, palettes=palettes, fonts=fonts, pets=pets)
print({k: len(v) for k, v in data.items()})
assert len(themes) == 14 and len(styles) == 16 and palettes and len(fonts) == 13
(here / "data.js").write_text("const DATA = " + json.dumps(data, indent=1) + ";\n", encoding="utf-8")
