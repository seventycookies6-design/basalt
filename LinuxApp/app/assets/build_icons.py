"""Rebuilds BasaltIcons.ttf from Microsoft's open Fluent icons (MIT).

    pip install fonttools
    npm pack @fluentui/svg-icons && tar xzf fluentui-svg-icons-*.tgz
    python build_icons.py package/icons

The code points are the ones the Windows app uses in Segoe Fluent Icons, which
can't be shipped with other software (DesktopApp/Styles/Icons.xaml).
"""
import re
import sys
from pathlib import Path

from fontTools.fontBuilder import FontBuilder
from fontTools.pens.cu2quPen import Cu2QuPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.svgLib.path import parse_path

ICONS = {
    0xE917: "clock_20_regular", 0xE9D2: "data_area_20_regular", 0xE787: "calendar_ltr_20_regular",
    0xE713: "settings_20_regular", 0xE710: "add_20_regular", 0xE70F: "edit_20_regular",
    0xE733: "prohibited_20_regular", 0xE708: "weather_moon_20_regular", 0xE72C: "arrow_clockwise_20_regular",
    0xE76B: "chevron_left_20_regular", 0xE76C: "chevron_right_20_regular", 0xE70D: "chevron_down_20_regular",
    0xE711: "dismiss_20_regular", 0xE712: "more_horizontal_20_regular", 0xE9E9: "options_20_regular",
    0xE768: "play_20_regular", 0xE74A: "arrow_up_20_regular", 0xE72E: "lock_closed_20_regular",
    # Selawik has no arrow or minus sign. These sit in a line of text.
    0x2192: "arrow_right_20_regular", 0x2212: "subtract_20_regular",
}
EM = 2000
IN_TEXT = {0x2192, 0x2212}

glyphs, cmap, metrics = {".notdef": TTGlyphPen(None).glyph()}, {}, {".notdef": (EM, 0)}
for code, name in ICONS.items():
    svg = Path(sys.argv[1], f"{name}.svg").read_text(encoding="utf-8")
    pen = TTGlyphPen(None)
    scale = EM / 20
    # SVG counts down from the top; the glyph fills the em exactly.
    width, rise = EM, EM
    if code in IN_TEXT:
        scale *= 0.72
        width = round(EM * 0.72)
        rise = round(EM * (0.31 + 0.36))  # centred at half the height of a digit
    pen_out = Cu2QuPen(pen, 1.0, reverse_direction=True)
    flip = TransformPen(pen_out, (scale, 0, 0, -scale, 0, rise))
    for path in re.findall(r'<path[^>]* d="([^"]+)"', svg):
        parse_path(path, flip)
    glyphs[name], cmap[code], metrics[name] = pen.glyph(), name, (width, 0)

font = FontBuilder(EM, isTTF=True)
font.setupGlyphOrder(list(glyphs))
font.setupCharacterMap(cmap)
font.setupGlyf(glyphs)
font.setupHorizontalMetrics({n: (w, font.font["glyf"][n].xMin if hasattr(font.font["glyf"][n], "xMin") else 0) for n, (w, _) in metrics.items()})
font.setupHorizontalHeader(ascent=EM, descent=0)
font.setupNameTable({"familyName": "Basalt Icons", "styleName": "Regular", "licenseDescription": "MIT. Microsoft Fluent UI System Icons."})
font.setupOS2(sTypoAscender=EM, sTypoDescender=0, usWinAscent=EM, usWinDescent=0)
font.setupPost()
font.save(Path(__file__).with_name("BasaltIcons.ttf"))
