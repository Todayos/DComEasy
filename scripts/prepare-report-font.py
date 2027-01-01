"""Create static, OFL-licensed application/report faces from Noto Sans SC.

Usage: python prepare-report-font.py INPUT.ttf OUTPUT.ttf [400|700]
Requires fonttools only on the developer machine, not in the shipped app.
"""
import sys
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

font = TTFont(sys.argv[1])
weight = int(sys.argv[3]) if len(sys.argv) > 3 else 400
if weight not in (400, 700):
    raise ValueError("Only the shipped Regular (400) and Bold (700) faces are supported")
style = "Bold" if weight == 700 else "Regular"
font = instantiateVariableFont(font, {"wght": weight}, inplace=True)
for record in font["name"].names:
    names = {1: "DComEasy Report Sans", 2: style, 3: "DComEasyReportSans-" + style,
             4: "DComEasy Report Sans " + style, 6: "DComEasyReportSans-" + style,
             16: "DComEasy Report Sans", 17: style}
    if record.nameID in names:
        record.string = names[record.nameID].encode(record.getEncoding())
# Keep Windows/GDI style linking consistent with the renamed static faces.
font["OS/2"].usWeightClass = weight
font["OS/2"].fsSelection = (font["OS/2"].fsSelection & ~0x60) | (0x20 if weight == 700 else 0x40)
font["head"].macStyle = (font["head"].macStyle & ~1) | (1 if weight == 700 else 0)
font.save(sys.argv[2])
