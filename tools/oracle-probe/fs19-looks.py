"""FS-19 §2, §4, §5, §6, §9.1 and FS-03 §14.5: outlines, and pictures and shapes that are turned, cut, framed, filled and lit, as Excel prints them.

    python fs19-looks.py author <dir>      # every workbook into <dir>/in: the five of spec/fixtures and two that only ask
    python fs19-shapes.py export <dir>     # Excel's PDF of each, into <dir>/out (take a turn)
    python fs19-looks.py pages <dir>       # for the four Excel opens: its pages as pictures of one pixel to a point, and where each
                                           # frame lies, into <dir>/spec/<area>/<name>/, beside a copy of the workbook
    python fs19-looks.py joins <dir>       # which presets have pointed corners under a line that names no join
    python fs19-looks.py reach <dir>       # how far down each sheet of "reach" is printed

Needs PyMuPDF and numpy for the last three. Dev-time tooling: no gate depends on it.
"""

import importlib.util
import json
import os
import shutil
import struct
import sys
import zipfile
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
SPEC = importlib.util.spec_from_file_location("fs19_shapes", os.path.join(HERE, "fs19-shapes.py"))
shapes = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(shapes)

EMU, ONE, NO_LINE, NO_FILL, rgb = shapes.EMU, shapes.ONE, shapes.NO_LINE, shapes.NO_FILL, shapes.rgb
PALE = rgb("9DC3E6")
R33 = ' rot="1980000"'
STILL = ' rotWithShape="0"'

# --------------------------------------------------------------------------------------------------------------- the pictures


def png(width, height, pixel, alpha=False, dots=3780):
    """A PNG of these pixels; `dots` to the metre in its pHYs, or none."""
    chunk = lambda kind, data: struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    rows = b"".join(b"\0" + b"".join(bytes(pixel(x, y)) for x in range(width)) for y in range(height))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6 if alpha else 2, 0, 0, 0))
            + (chunk(b"pHYs", struct.pack(">IIB", dots, dots, 1)) if dots else b"")
            + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def quarter(x, y, width, height):
    return shapes.QUARTERS[(x >= width / 2) + 2 * (y >= height / 2)]


def ruled(x, y):
    """160 x 100: four quarters, a white line every 20 pixels, a black corner."""
    if x < 24 and y < 16:
        return (0, 0, 0)
    return (255, 255, 255) if x % 20 == 0 or y % 20 == 0 else quarter(x, y, 160, 100)


def veil(x, y):
    """80 x 50: the quarters, from nothing at the left to full at the right."""
    return quarter(x, y, 80, 50) + (round(255 * x / 79),)


def little(x, y):
    return (0, 0, 0) if x < 8 and y < 6 else quarter(x, y, 40, 24)


# 1 the ruled one; 2 of 12 x 8 pixels; 3 with an alpha; 4 to 6 the same 40 x 24 at 96 and at 192 to the inch, and without a word of it.
PICTURES = (png(160, 100, ruled), png(12, 8, lambda x, y: quarter(x, y, 12, 8)), png(80, 50, veil, alpha=True),
            png(40, 24, little), png(40, 24, little, dots=7559), png(40, 24, little, dots=0))


def relation(page, image):
    name = "rIdI%d" % image
    if not any(known[0] == name for known in page.relations):
        page.relations.append((name, shapes.REL + "/image", "../media/image%d.png" % image))
    return name


def picture(page, name, box, geometry="rect", crop="", look="", xfrm="", blip="", image=1, mode="<a:stretch><a:fillRect/></a:stretch>", style=""):
    """An xdr:pic; `look` is everything of its xdr:spPr behind the geometry."""
    x, y, w, h = (round(v * EMU) for v in box)
    number = page._next(name)
    outline = geometry if geometry.startswith("<") else '<a:prstGeom prst="%s"><a:avLst/></a:prstGeom>' % geometry
    return ('<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="%d" name="%s"/><xdr:cNvPicPr/></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="%s">%s</a:blip>'
            '%s%s</xdr:blipFill><xdr:spPr><a:xfrm%s><a:off x="%d" y="%d"/><a:ext cx="%d" cy="%d"/></a:xfrm>%s%s</xdr:spPr>%s</xdr:pic>'
            % (number, name, relation(page, image), blip, crop, mode, xfrm, x, y, w, h, outline, look, style))


# ------------------------------------------------------------------------------------------------------------------ the markup


def srgb(value, alpha=None):
    return '<a:srgbClr val="%s">%s</a:srgbClr>' % (value, "" if alpha is None else '<a:alpha val="%d"/>' % alpha)


def solid(value, alpha=None):
    return "<a:solidFill>%s</a:solidFill>" % srgb(value, alpha)


def thick(width, colour="008000", more="", attributes=""):
    return '<a:ln w="%d"%s>%s%s</a:ln>' % (round(width * EMU), attributes, rgb(colour), more)


def effects(*parts):
    return "<a:effectLst>%s</a:effectLst>" % "".join(parts)


def shadow(blur=0, distance=0, direction=45, alpha=None, more="", colour="000000", kind="outerShdw"):
    return '<a:%s blurRad="%d" dist="%d" dir="%d"%s>%s</a:%s>' % (
        kind, round(blur * EMU), round(distance * EMU), direction * 60000, more, srgb(colour, alpha), kind)


def inner(blur, distance, direction=45, alpha=None):
    return shadow(blur, distance, direction, alpha, kind="innerShdw")


def glow(radius, alpha=None, colour="FF0000"):
    return '<a:glow rad="%d">%s</a:glow>' % (round(radius * EMU), srgb(colour, alpha))


def soft(radius):
    return '<a:softEdge rad="%d"/>' % round(radius * EMU)


def reflection(**more):
    stated = dict(blurRad=0, stA=80000, stPos=0, endA=0, endPos=100000, dist=0, dir=5400000, sy=-100000, algn="bl", rotWithShape=0)
    stated.update(more)
    return "<a:reflection %s/>" % " ".join('%s="%s"' % item for item in stated.items())


def path(points, close=True, grid=(100, 100)):
    steps = "".join('<a:%s><a:pt x="%s" y="%s"/></a:%s>' % (word, x, y, word)
                    for word, (x, y) in zip(["moveTo"] + ["lnTo"] * len(points), points))
    return custom('<a:path w="%d" h="%d">%s%s</a:path>' % (*grid, steps, "<a:close/>" if close else ""))


def run(points, more="", close=True):
    """One path of several, on a grid of its own."""
    steps = "".join('<a:%s><a:pt x="%s" y="%s"/></a:%s>' % (word, x, y, word)
                    for word, (x, y) in zip(["moveTo"] + ["lnTo"] * len(points), points))
    return '<a:path w="100" h="100"%s>%s%s</a:path>' % (more, steps, "<a:close/>" if close else "")


def custom(paths, guides="", rect='<a:rect l="0" t="0" r="r" b="b"/>'):
    return ('<a:custGeom><a:avLst/><a:gdLst>%s</a:gdLst><a:ahLst/><a:cxnLst/>%s<a:pathLst>%s</a:pathLst></a:custGeom>' % (guides, rect, paths))


def arc(width, height, x, y, *arcs):
    grid = ' w="%d" h="%d"' % (width, height) if width else ""
    return custom('<a:path%s><a:moveTo><a:pt x="%d" y="%d"/></a:moveTo>%s</a:path>' % (grid, x, y, "".join(
        '<a:arcTo wR="%d" hR="%d" stAng="%d" swAng="%d"/>' % (wide, high, start * 60000, sweep * 60000) for wide, high, start, sweep in arcs)))


KITE = [(0, 0), (100, 30), (80, 100), (10, 70)]


class Board(shapes.Page):
    """A sheet whose frames stand in rows, each with room for what reaches past it; it remembers where they are."""

    def __init__(self, name, across, step, size, start=(30, 30)):
        # The second number stands past every frame: what is printed ends with it, whatever a frame reaches.
        super().__init__(name, ONE + '<row r="52"><c r="I52"><v>2</v></c></row>')
        self.across, self.step, self.size, self.start, self.places, self.used = across, step, size, start, {}, 0

    def place(self, name, size=None):
        column, row = self.used % self.across, self.used // self.across
        self.used += 1
        box = (self.start[0] + column * self.step[0], self.start[1] + row * self.step[1], *(size or self.size))
        self.places[name] = box
        return box

    def pic(self, name, **more):
        box = self.place(name)
        self.absolute(box, picture(self, name, box, **more))

    def add(self, name, **more):
        self.put(name, self.place(name), **more)

    def grouped(self, name, make, across=1, xfrm=""):
        """A group whose members count `across` times as many points in its width."""
        box = self.place(name)
        self.absolute(box, self.group("group of " + name, box, (box[0], box[1], box[2] * across, box[3]), [make(box)], xfrm=xfrm))


# ------------------------------------------------------------------------------------------------- pictures: FS-03 section 14.5


def picture_looks():
    turned = Board("Turned", 4, (118, 110), (96, 60), (24, 36))
    for degrees in (0, 33, 90, 180, 270, 315):
        turned.pic("turned %d" % degrees, xfrm=' rot="%d"' % (degrees * 60000))
    for name, xfrm in (("flipH", ' flipH="1"'), ("flipV", ' flipV="1"'), ("flipH 33", ' flipH="1"' + R33), ("flipV 90", ' flipV="1" rot="5400000"')):
        turned.pic(name, xfrm=xfrm)
    turned.pic("crop 33", xfrm=R33, crop='<a:srcRect l="25000" t="0" r="0" b="50000"/>')
    turned.pic("few pixels 33", xfrm=R33, image=2)
    turned.pic("veil", image=3)
    turned.pic("veil 33", image=3, xfrm=R33)
    turned.pic("line 33", xfrm=R33, look=thick(4))
    turned.pic("fill 33", xfrm=R33, image=3, look=PALE + thick(2))
    member = lambda width: lambda box: picture(turned, "member", (box[0], box[1], width, 60 if width > 60 else 40), xfrm=R33)
    turned.grouped("in a turned group", member(60), xfrm=' rot="1800000"')
    turned.grouped("in a mirrored group", member(60), xfrm=' flipH="1"')
    turned.grouped("in a pressed group", member(96), across=2)

    cut = Board("Cut", 4, (118, 88), (96, 60), (24, 20))
    for name in ("ellipse", "hexagon", "roundRect", "donut", "line"):
        cut.pic(name, geometry=name)
    cut.pic("round line", geometry="roundRect", look=thick(3))
    cut.pic("ellipse line 33", geometry="ellipse", look=thick(3), xfrm=R33)
    cut.pic("ellipse veil fill", geometry="ellipse", look=PALE, image=3)
    cut.pic("triangle flipH", geometry="rtTriangle", xfrm=' flipH="1"')
    cut.pic("freeform", geometry=path(KITE), look=thick(3))
    cut.pic("open freeform", geometry=path(KITE, close=False), look=thick(3))
    cut.pic("star line", geometry="star5", look=thick(5))
    cut.pic("donut line", geometry="donut", look=thick(4))
    cut.pic("callout", geometry="wedgeRectCallout", look=thick(3))
    cut.pic("dash", geometry="ellipse", look=thick(3, more='<a:prstDash val="dash"/>'))
    outer = '<a:srcRect l="-20000" t="-10000" r="-20000" b="-10000"/>'
    cut.pic("crop out", crop=outer)
    cut.pic("crop out fill", crop=outer, look=PALE + thick(1))
    cut.pic("crop out ellipse", geometry="ellipse", crop=outer, look=PALE)
    cut.pic("half there ellipse", geometry="ellipse", blip='<a:alphaModFix amt="50000"/>')
    cut.pic("fill rectangle", mode='<a:stretch><a:fillRect l="10000" t="-10000" r="20000" b="10000"/></a:stretch>')
    cut.pic("tiled", image=4, mode=tile())
    cut.pic("styled", style=shapes.style(line=1, fill=1, effect=3))
    cut.pic("styled veil", image=3, style=shapes.style(line=1, fill=1))
    cut.grouped("in a pressed group", lambda box: picture(cut, "member", (box[0], box[1], 116, 60), geometry="hexagon", look=thick(3)),
                across=2)

    lit = Board("Effects", 4, (118, 88), (80, 50), (30, 26))
    lit.pic("line 6", look=thick(6))
    lit.pic("line bevel", look=thick(6, more="<a:bevel/>"))
    lit.pic("line half there", geometry="ellipse", look='<a:ln w="76200">%s</a:ln>' % solid("008000", 50000))
    lit.pic("frame", look=thick(8, "FFFFFF", '<a:miter lim="800000"/>') + effects(shadow(4, 4)))
    lit.pic("shadow", look=effects(shadow(0, 8)))
    lit.pic("shadow blurred", look=effects(shadow(15, 12, alpha=40000)))
    lit.pic("shadow ellipse", geometry="ellipse", look=effects(shadow(8, 8, 90, 50000)))
    lit.pic("shadow veil", image=3, look=effects(shadow(4, 8)))
    lit.pic("shadow 33", xfrm=R33, look=effects(shadow(2, 8, 0, 50000)))
    lit.pic("shadow 33 still", xfrm=R33, look=effects(shadow(2, 8, 0, 50000, STILL)))
    lit.pic("shadow of a line", look=thick(4) + effects(shadow(0, 8, alpha=50000)))
    lit.pic("glow", look=effects(glow(10, 40000)))
    lit.pic("glow ellipse", geometry="ellipse", look=effects(glow(10, 60000)))
    lit.pic("glow veil", image=3, look=effects(glow(8)))
    lit.pic("glow and shadow", look=effects(glow(8, 60000), shadow(2, 10)))
    lit.pic("soft", look=effects(soft(10)))
    lit.pic("soft ellipse", geometry="ellipse", look=effects(soft(5)))
    lit.pic("soft veil 33", image=3, xfrm=R33, look=effects(soft(5)))
    lit.pic("soft and shadow", look=effects(shadow(4, 8), soft(5)))
    lit.pic("inner", look=effects(inner(5, 4, alpha=50000)))
    lit.pic("inner of a line", look=thick(4) + effects(inner(0, 4)))
    lit.pic("inner veil", image=3, look=effects(inner(5, 4)))
    lit.pic("reflection", look=effects(reflection(stA=50000, endA=300, endPos=55000, blurRad=6350)))
    lit.pic("reflection ellipse", geometry="ellipse", look=effects(reflection(endPos=60000, dist=50800)))
    lit.pic("reflection of a line", look=thick(4) + effects(reflection()))
    lit.pic("reflection veil", image=3, look=effects(reflection()))
    lit.pic("reflection 33", xfrm=R33, look=effects(reflection()))

    fills = Board("Fills", 4, (118, 84), (96, 60), (20, 20))

    def fill(name, inside, image=1, crop="", blip="", still="", **more):
        fills.add(name, fill='<a:blipFill%s><a:blip r:embed="%s">%s</a:blip>%s%s</a:blipFill>'
                             % (still, relation(fills, image), blip, crop, inside), **more)

    whole = "<a:stretch><a:fillRect/></a:stretch>"
    fill("stretched", whole)
    fill("stretched 33", whole, xfrm=R33)
    fill("stretched 33 still", whole, xfrm=R33, still=STILL)
    fill("stretched flipH", whole, xfrm=' flipH="1"')
    fill("mirrored 33 still", whole, xfrm=' flipH="1"' + R33, still=STILL)
    fill("set in", '<a:stretch><a:fillRect l="10000" t="20000" r="30000"/></a:stretch>')
    fill("set out", '<a:stretch><a:fillRect l="-20000" t="-10000" b="-10000"/></a:stretch>')
    fill("crop", whole, crop='<a:srcRect l="25000" b="50000"/>')
    fill("half there", whole, blip='<a:alphaModFix amt="50000"/>')
    fill("lighter", whole, blip='<a:lum bright="40000"/>')
    fill("ellipse", whole, geometry="ellipse")
    fill("veil", whole, image=3)
    fill("line", whole, line=thick(4))
    fill("no word of a mode", "")
    fill("tiles", tile(), image=4)
    fill("tiles at 192", tile(), image=5)
    fill("tiles without a density", tile(), image=6)
    fill("tiles half as large", tile(sx=50000, sy=50000), image=4)
    fill("tiles moved", tile(tx=10, ty=5), image=4)
    fill("tiles mirrored", tile(flip="xy"), image=4)
    fill("tiles from the middle", tile(algn="ctr"), image=4)
    fill("tiles from the corner", tile(algn="br"), image=4)
    fill("tiles 33", tile(), image=4, xfrm=R33)
    fill("tiles 33 still", tile(), image=4, xfrm=R33, still=STILL)
    fill("tiles flipH", tile(), image=4, xfrm=' flipH="1"')
    fill("tiles crop", tile(), image=4, crop='<a:srcRect l="50000"/>')
    fill("shadow", whole, line=NO_LINE + effects(shadow(3, 5)))

    # Where the line runs on each path of an outline, what a soft edge does to the other effects, lines of dots, a cut tile.
    parts = Board("Parts", 4, (118, 88), (80, 50), (30, 26))
    house, bar = [(0, 40), (50, 0), (100, 40), (100, 100), (0, 100)], [(20, 60), (80, 60)]
    left, right = [(0, 0), (45, 0), (45, 100), (0, 100)], [(55, 0), (100, 0), (100, 100), (55, 100)]
    for name in ("can", "cube", "smileyFace", "borderCallout1", "upArrow"):
        parts.pic(name, geometry=name, look=thick(4))
    parts.pic("one part extruded", geometry=custom(run(left) + run(right, ' extrusionOk="0"')), look=thick(4))
    parts.pic("a crease", geometry=custom(run(house, ' stroke="0"') + run(bar, ' fill="none" extrusionOk="0"', close=False)), look=thick(4))
    parts.pic("a pointer beyond", geometry=custom(run(house) + run([(-15, 50), (60, 50)], ' fill="none"', close=False)), look=thick(4))
    parts.pic("soft and glow", look=effects(glow(9, 60000), soft(9)))
    parts.pic("soft and inner", look=effects(inner(8, 6, alpha=50000), soft(8)))
    parts.pic("soft, a moon and glow", geometry="moon", look=effects(glow(8), soft(5)))
    # On an outline that begins at its highest corner, as Excel's line about a picture does: the dots stand at the same places.
    leaning, dots, dashes = custom(run([(0, 0), (100, 12), (92, 100), (8, 88)])), *('<a:prstDash val="%s"/>' % kind for kind in ("sysDot", "sysDash"))
    parts.pic("round dots and their shadow", geometry=leaning, look=thick(8, more=dots, attributes=' cap="rnd"') + effects(shadow(1, 16)))
    parts.pic("round dots and their glow", geometry=leaning, look=thick(8, more=dots, attributes=' cap="rnd"') + effects(glow(4)))
    parts.pic("round dashes and their shadow", geometry=leaning, look=thick(8, more=dashes, attributes=' cap="rnd"') + effects(shadow(1, 16)))
    parts.pic("square dots of a pattern", geometry=leaning, look=within(8, pattern("lgCheck"), dots, ' cap="sq"'))
    parts.pic("tiles crop", image=4, crop='<a:srcRect l="12500" r="12500"/>', mode=tile())
    return [turned, cut, lit, fills, parts]


def tile(tx=0, ty=0, sx=100000, sy=100000, flip="none", algn="tl"):
    return '<a:tile tx="%d" ty="%d" sx="%d" sy="%d" flip="%s" algn="%s"/>' % (round(tx * EMU), round(ty * EMU), sx, sy, flip, algn)


# --------------------------------------------------------------------------------------------------- shapes: FS-19 sections 5, 6


def shape_looks():
    words = lambda text: shapes.body(shapes.para(text, ' sz="1800" b="1"><a:latin typeface="Arial"/>'))
    cast = Board("Shadows", 4, (118, 84), (80, 50), (30, 24))

    def lay(board, name, *parts, fill=PALE, line=NO_LINE, **more):
        board.add(name, fill=fill, line=line + (effects(*parts) if parts else ""), **more)

    lay(cast, "plain", shadow(0, 8))
    lay(cast, "blur 4", shadow(4))
    lay(cast, "blur 20", shadow(20, 6))
    lay(cast, "grown, middle", shadow(more=' sx="110000" sy="110000" algn="ctr"'))
    lay(cast, "grown, corner", shadow(more=' sx="110000" sy="110000" algn="tl"'))
    lay(cast, "grown, no word", shadow(more=' sx="110000" sy="110000"'))
    lay(cast, "leaning", shadow(more=' sy="50000" kx="-1200000" algn="bl"', alpha=50000))
    lay(cast, "on the ground", shadow(6, 0, 90, 60000, ' sy="23000" kx="-1200000" algn="bl" rotWithShape="0"'))
    lay(cast, "mirrored", shadow(more=' sy="-100000" algn="bl" rotWithShape="0"', alpha=40000))
    lay(cast, "line alone", shadow(0, 8), fill=NO_FILL, line=thick(3))
    lay(cast, "ellipse alone", shadow(0, 8), fill=NO_FILL, line=thick(3), geometry="ellipse")
    lay(cast, "fill and line", shadow(0, 8, alpha=50000), line=thick(6))
    lay(cast, "half there", shadow(0, 8), fill=solid("9DC3E6", 50000))
    lay(cast, "half there and line", shadow(0, 6, alpha=50000), fill=solid("9DC3E6", 40000), line=thick(3))
    lay(cast, "33", shadow(0, 8, 0), xfrm=R33)
    lay(cast, "33 still", shadow(0, 8, 0, more=STILL), xfrm=R33)
    lay(cast, "flipH", shadow(0, 8, 0), xfrm=' flipH="1"')
    lay(cast, "flipH still", shadow(0, 8, 0, more=STILL), xfrm=' flipH="1"')
    lay(cast, "flipH 33", shadow(0, 8, 0), xfrm=' flipH="1"' + R33)
    lay(cast, "grown 33", shadow(more=' sx="120000" algn="l"'), xfrm=R33)
    lay(cast, "grown 33 still", shadow(more=' sx="120000" algn="l" rotWithShape="0"'), xfrm=R33)
    lay(cast, "with a text", shadow(0, 8), text=words("Shadow"))
    lay(cast, "star", shadow(5, 5, 135, 60000, colour="C00000"), geometry="star5")
    lay(cast, "preset", '<a:prstShdw prst="shdw1" dist="101600" dir="2700000">%s</a:prstShdw>' % srgb("000000"))
    member = lambda more: lambda box: cast.shape("member", (box[0], box[1], 60, 36), fill=PALE, line=NO_LINE + effects(shadow(0, 8, 0, more=more)))
    cast.grouped("in a turned group", member(""), xfrm=' rot="1800000"')
    cast.grouped("in a turned group, still", member(STILL), xfrm=' rot="1800000"')
    box = cast.place("connector")
    cast.absolute(box, cast.shape("connector", box, geometry="line", line=thick(3) + effects(shadow(0, 8)), kind="cxnSp"))
    cast.add("of the style", fill=PALE, line="", look=shapes.style(effect=3))
    cast.add("of the style, taken away", fill=PALE, line=effects(), look=shapes.style(effect=3))

    lit = Board("Glows", 4, (118, 100), (80, 50), (30, 30))
    lay(lit, "glow 5", glow(5))
    lay(lit, "glow 20", glow(20, 50000))
    lay(lit, "glow of a line", glow(8), line=thick(4))
    lay(lit, "glow, line alone", glow(5), fill=NO_FILL, line=thick(2))
    lay(lit, "glow star", glow(6, 50000), geometry="star5")
    lay(lit, "glow and shadow", glow(8, 60000), shadow(0, 14))
    lay(lit, "glow and blurred shadow", glow(8), shadow(6, 14, alpha=50000))
    lay(lit, "glow and inner", glow(8), inner(5, 4))
    lay(lit, "soft 5", soft(5))
    lay(lit, "soft 20", soft(20))
    lay(lit, "soft and shadow", shadow(2, 8), soft(5))
    lay(lit, "inner 5", inner(5, 4))
    lay(lit, "inner sharp", inner(0, 6))
    lay(lit, "inner around", inner(8, 0))
    lay(lit, "inner of a line", inner(0, 5), line=thick(4))
    lay(lit, "inner 33", inner(3, 6, 0), xfrm=R33)

    mirror = Board("Reflections", 4, (118, 132), (80, 50), (30, 24))
    lay(mirror, "whole", reflection())
    lay(mirror, "half", reflection(stA=100000, endPos=50000))
    lay(mirror, "between", reflection(stA=100000, stPos=30000, endA=20000, endPos=70000))
    lay(mirror, "away", reflection(stA=100000, dist=127000))
    lay(mirror, "of a line", reflection(stA=60000), line=thick(6))
    lay(mirror, "with a shadow", shadow(4, 6), reflection())
    lay(mirror, "with a glow", glow(6), reflection())
    lay(mirror, "pressed", reflection(sy=-50000))
    lay(mirror, "33", reflection(), xfrm=R33)
    lay(mirror, "33 with it", reflection(rotWithShape=1), xfrm=R33)
    lay(mirror, "blurred", reflection(blurRad=63500))
    lay(mirror, "blurred more", reflection(blurRad=127000))
    lay(mirror, "star", reflection(), geometry="star5")
    lay(mirror, "soft", reflection(), soft(5))
    lay(mirror, "from the top", reflection(algn="tl"))
    lay(mirror, "sideways", reflection(dir=0, dist=254000))
    lay(mirror, "upside down", reflection(), geometry="triangle", xfrm=' flipV="1"')

    arcs = Board("Arcs", 4, (118, 90), (96, 48), (20, 20))
    for name, geometry in (
            ("round grid", arc(1000, 1000, 200, 200, (500, 500, 45, 90))),
            ("flat grid", arc(2000, 1000, 400, 200, (1000, 500, 45, 90))),
            ("tall grid", arc(1000, 2000, 200, 400, (500, 1000, 45, 90))),
            ("in EMU", arc(0, 0, 10 * EMU, 10 * EMU, (48 * EMU, 24 * EMU, 30, 60))),
            ("long", arc(2000, 1000, 400, 200, (800, 400, 45, 300))),
            ("backwards", arc(2000, 1000, 400, 200, (800, 400, 200, -200))),
            ("twice round", arc(2000, 1000, 400, 200, (800, 400, 45, 800))),
            ("from below nought", arc(2000, 1000, 400, 200, (800, 400, -70, 100))),
            ("from past 360", arc(2000, 1000, 400, 200, (800, 400, 400, 100))),
            ("without a height", arc(2000, 1000, 400, 500, (800, 0, 45, 90))),
            ("thin", arc(2000, 1000, 400, 500, (800, 20, 45, 90))),
            ("two", arc(2000, 1000, 400, 200, (800, 400, 200, 130), (300, 600, 300, -250)))):
        arcs.add(name, geometry=geometry, fill=NO_FILL, line=thick(1, "000000"))

    joins = Board("Joins", 6, (78, 72), (56, 40), (20, 20))
    for name in ("star5", "plus", "rightArrow", "chevron", "rect", "triangle"):
        for word, more in (("", ""), (" round", "<a:round/>"), (" bevel", "<a:bevel/>"), (" miter", '<a:miter lim="800000"/>'),
                           (" miter of nought", '<a:miter lim="0"/>'), (" miter without a limit", "<a:miter/>")):
            joins.add(name + word, geometry=name, fill=PALE, line=thick(6, more=more))

    turns = Board("Turns", 5, (96, 106), (70, 36), (14, 34))
    for name, xfrm in (("flipH 33", ' flipH="1"' + R33), ("flipV 33", ' flipV="1"' + R33), ("both 33", ' flipH="1" flipV="1"' + R33),
                       ("flipH 300", ' flipH="1" rot="18000000"'), ("flipV 100", ' flipV="1" rot="6000000"')):
        turns.add(name, geometry="rightArrow", fill=solid("4472C4"), xfrm=xfrm)
    arrow = lambda xfrm: lambda box: turns.shape("member", (box[0], box[1], 48, 27), geometry="rightArrow", fill=solid("4472C4"), xfrm=xfrm)
    turns.grouped("in a group flipH 33", arrow(""), xfrm=' flipH="1"' + R33)
    turns.grouped("flipV 33 in a group flipH 33", arrow(' flipV="1"' + R33), xfrm=' flipH="1"' + R33)
    turns.add("ramp flipH 33", geometry="rtTriangle", xfrm=' flipH="1"' + R33, fill='<a:gradFill><a:gsLst><a:gs pos="0">%s</a:gs><a:gs pos="100000">%s</a:gs>'
              '</a:gsLst><a:lin ang="0"/></a:gradFill>' % (srgb("FF0000"), srgb("0000FF")))
    for eighth in (1, 3, 5, 7):  # where the box a frame is kept by changes from lying to standing
        for name, flip in (("upright", ""), ("flipH", ' flipH="1"'), ("flipV", ' flipV="1"'), ("both", ' flipH="1" flipV="1"')):
            turns.add("%s %d" % (name, 45 * eighth), geometry="rightArrow", fill=solid("4472C4"), xfrm='%s rot="%d"' % (flip, 2700000 * eighth))
    for name, flip in (("upright", ""), ("flipH", ' flipH="1"')):
        turns.grouped("member %s 45" % name, arrow('%s rot="2700000"' % flip), xfrm="")
    return [cast, lit, mirror, arcs, joins, turns]


# --------------------------------------------------------------------------------------- the outlines: FS-19 sections 2.1 to 2.3


def presets():
    with open(os.path.join(HERE, "..", "..", "spec", "drawing", "preset-geometries.json"), encoding="utf-8") as text:
        return json.load(text)["presets"]


# The presets the first 121 of the table left out, and the one the standard's file leaves out.
LATER = ("accentBorderCallout1 accentBorderCallout2 accentBorderCallout3 accentCallout1 accentCallout2 accentCallout3 actionButtonBackPrevious "
         "actionButtonBeginning actionButtonBlank actionButtonDocument actionButtonEnd actionButtonForwardNext actionButtonHelp actionButtonHome "
         "actionButtonInformation actionButtonMovie actionButtonReturn actionButtonSound bevel borderCallout1 borderCallout2 borderCallout3 callout1 "
         "callout2 callout3 can chartPlus chartStar chartX circularArrow cloud cornerTabs cube curvedDownArrow curvedLeftArrow curvedRightArrow "
         "curvedUpArrow ellipseRibbon ellipseRibbon2 flowChartMagneticDisk flowChartMagneticDrum flowChartMagneticTape flowChartOfflineStorage "
         "foldedCorner funnel gear6 gear9 horizontalScroll leftCircularArrow leftRightArrowCallout leftRightCircularArrow leftRightRibbon moon "
         "nonIsoscelesTrapezoid pieWedge plaqueTabs quadArrowCallout ribbon ribbon2 smileyFace squareTabs sun swooshArrow upDownArrowCallout "
         "verticalScroll upArrow").split()


def letters(anchor, more="", text="Ag"):
    return shapes.body(shapes.para(text, ' sz="1200">%s<a:latin typeface="Arial"/>' % rgb("C00000")),
                       'anchor="%s" lIns="0" tIns="0" rIns="0" bIns="0"%s' % (anchor, more))


def adjusted(table, name, factor):
    """What a preset's own adjusts state, times this."""
    stated = table["downArrow" if name == "upArrow" else name].get("avLst", [])
    return "".join('<a:gd name="%s" fmla="val %d"/>' % (each["name"], round(int(each["fmla"].split()[1]) * factor)) for each in stated)


def shape_outlines():
    pages, table = [], presets()
    for title, factor, size, anchor in (("Default", None, (46, 34), "t"), ("Adjusted down", 0.6, (36, 40), "b"), ("Adjusted up", 1.4, (48, 28), "ctr")):
        page = Board(title, 7, (66, 67), size, (32, 10))
        for name in LATER:
            page.add(name, geometry=name, fill=PALE, line=thick(0.75, "000000"), text=letters(anchor),
                     guides="" if factor is None else adjusted(table, name, factor))
        pages.append(page)

    more = Board("Markup", 5, (100, 80), (70, 44), (14, 20))
    straight = lambda word, x, y: '<a:%s><a:pt x="%s" y="%s"/></a:%s>' % (word, x, y, word)
    corner = straight("moveTo", 10, 10) + straight("lnTo", 60, 10) + straight("lnTo", 60, 60)
    grid = '<a:path w="100" h="100">%s</a:path>'
    look = dict(fill=PALE, line=thick(1, "000000"))
    # Not asked here, because Excel opens no such file: a value too many for an operator other than "+-", or one too few.
    inset = straight("moveTo", "a", "a") + straight("lnTo", "x", "a") + straight("lnTo", "x", "y") + straight("lnTo", "a", "y") + "<a:close/>"
    for name, word in (("no value too many", ""), ("a number too many", " 254000"), ("a name too many", " a")):
        more.add(name, geometry=custom("<a:path>%s</a:path>" % inset, "".join(
            '<a:gd name="%s" fmla="%s"/>' % each for each in (("a", "val 127000"), ("x", "+- r 0 a" + word), ("y", "+- b 0 a" + word)))), **look)
    for geometry in ("chartPlus", "line", "own"):
        for anchor in ("t", "ctr", "b"):
            stated = custom(grid % (corner + "<a:close/>"), rect="") if geometry == "own" else geometry
            more.add("%s, text at %s" % (geometry, anchor), geometry=stated, text=letters(anchor, text="Ag b"), **look)
        more.add("%s, text right" % geometry, geometry=stated, text=letters("t", text="Ag b").replace("<a:p>", '<a:p><a:pPr algn="r"/>'), **look)
        more.add("%s, no wrap" % geometry, geometry=stated, text=letters("t", ' wrap="none"', text="Ag b"), **look)
    return pages + [more]


# ------------------------------------------------------------------------- patterns and gradients: FS-19 sections 4, 4.1 and 5


PATTERNS = ("pct5 pct10 pct20 pct25 pct30 pct40 pct50 pct60 pct70 pct75 pct80 pct90 horz vert ltHorz ltVert dkHorz dkVert narHorz narVert "
            "dashHorz dashVert cross dnDiag upDiag ltDnDiag ltUpDiag dkDnDiag dkUpDiag wdDnDiag wdUpDiag dashDnDiag dashUpDiag diagCross smCheck "
            "lgCheck smGrid lgGrid dotGrid smConfetti lgConfetti horzBrick diagBrick solidDmnd openDmnd dotDmnd plaid sphere weave divot "
            "shingle wave trellis zigZag").split()


def pattern(name, front="C00000", back="FFFFE0", front_alpha=None, back_alpha=None):
    colour = lambda word, value, alpha: "<a:%s>%s</a:%s>" % (word, srgb(value, alpha), word) if value else ""
    return "<a:pattFill%s>%s%s</a:pattFill>" % (' prst="%s"' % name if name else "", colour("fgClr", front, front_alpha), colour("bgClr", back, back_alpha))


def ramp(stops, shade, tile="", still=False):
    """Stops are (percent, colour, alpha or None)."""
    return '<a:gradFill rotWithShape="%d"><a:gsLst>%s</a:gsLst>%s%s</a:gradFill>' % (not still, "".join(
        '<a:gs pos="%d">%s</a:gs>' % (percent * 1000, srgb(colour, alpha)) for percent, colour, alpha in stops), shade, tile)


def straight(angle, scaled=0):
    return '<a:lin ang="%d" scaled="%d"/>' % (angle * 60000, scaled)


def about(kind, *focus):
    """An a:path, with its a:fillToRect in percent from the left, the top, the right and the bottom."""
    return '<a:path path="%s">%s</a:path>' % (kind, '<a:fillToRect l="%d" t="%d" r="%d" b="%d"/>' % tuple(each * 1000 for each in focus) if focus else "")


def laid(*insets):
    return '<a:tileRect l="%d" t="%d" r="%d" b="%d"/>' % tuple(each * 1000 for each in insets)


def within(width, fill, more="", attributes=""):
    return '<a:ln w="%d"%s>%s%s</a:ln>' % (round(width * EMU), attributes, fill, more)


THREE = [(0, "FF0000", None), (50, "FFFF00", None), (100, "0000FF", None)]
MIDDLE = (50, 50, 50, 50)
CORNER = ((0, 0, 100, 100), laid(-100, -100, 0, 0))


FROM_GROUP = "<a:grpFill/>"


def shape_fills():
    edge = thick(0.5, "000000")
    each = Board("Patterns", 8, (62, 56), (44, 32), (14, 20))
    for name in PATTERNS:
        each.add(name, fill=pattern(name), line=edge)
    for name, more in (("without a name", dict(name=None)), ("without a foreground", dict(front=None)), ("without a background", dict(back=None)),
                       ("half a foreground", dict(front_alpha=50000)), ("half a background", dict(back_alpha=50000)), ("no background", dict(back_alpha=0))):
        each.add(name, fill=pattern(**dict(dict(name="lgCheck"), **more)), line=edge)

    small = Board("Smaller", 6, (140, 110), (90, 60), (24, 30))
    small.scale = 60
    small.add("upright", fill=pattern("wdUpDiag"), line=edge)
    small.add("turned", fill=pattern("wdUpDiag"), line=edge, xfrm=R33)
    small.add("mirrored", fill=pattern("wdUpDiag"), line=edge, xfrm=' flipH="1"')
    small.add("star", geometry="star5", fill=pattern("smGrid"), line=edge)
    small.add("can", geometry="can", fill=pattern("lgCheck"), line=edge)
    small.grouped("in a pressed group", lambda box: small.shape("member", (box[0], box[1], 180, 60), fill=pattern("lgGrid"), line=edge), across=2)
    small.add("line", fill=NO_FILL, line=within(12, pattern("wdUpDiag")))
    small.add("line of a round one", geometry="ellipse", fill=NO_FILL, line=within(8, pattern("dkVert")))
    small.add("line with ends", geometry="line", line=within(8, pattern("dkHorz"), '<a:headEnd type="oval"/><a:tailEnd type="triangle"/>'))
    small.add("shadow through it", fill=pattern("lgCheck", back_alpha=0), look=effects(shadow(0, 8)))
    small.pic("picture in a line", look=within(10, pattern("smCheck")))
    small.add("shadow of a line", geometry="roundRect", fill=NO_FILL, line=within(8, pattern("dkUpDiag")), look=effects(shadow(0, 8)))

    ways = Board("Contours", 6, (82, 72), (60, 40), (14, 20))
    for kind in ("rect", "circle", "shape"):
        ways.add(kind + " about the middle", fill=ramp(THREE, about(kind, *MIDDLE)))
        ways.add(kind + " from a corner", fill=ramp(THREE, about(kind, *CORNER[0]), CORNER[1]))
        ways.add(kind + " from a corner without a tile", fill=ramp(THREE, about(kind, *CORNER[0])))
        ways.add(kind + " beside the middle", fill=ramp(THREE, about(kind, 20, 30, 60, 50)))
        ways.add(kind + " in half a tile", fill=ramp(THREE, about(kind, *MIDDLE), laid(50, 0, 0, 0)))
        ways.add(kind + " still", fill=ramp(THREE, about(kind, *MIDDLE), still=True), xfrm=R33)
    for name in ("ellipse", "star5", "hexagon"):
        ways.add("shape in " + name, geometry=name, fill=ramp(THREE, about("shape", *MIDDLE)))
    ways.add("without a contour", fill=ramp(THREE, about("", *MIDDLE).replace(' path=""', "")))
    ways.add("without a direction", fill=ramp(THREE, ""))
    ways.add("sun from a corner", geometry="sun", fill=ramp(THREE, about("rect", *CORNER[0]), CORNER[1]))
    ways.add("callout about the middle", geometry="wedgeRectCallout", fill=ramp(THREE, about("rect", *MIDDLE)))
    ways.add("callout downwards", geometry="wedgeRectCallout", fill=ramp(THREE, straight(90)))
    ways.add("can in circles", geometry="can", fill=ramp(THREE, about("circle", *MIDDLE)))
    ways.add("two colours in circles", fill=ramp([THREE[0], THREE[2]], about("circle", *MIDDLE)))
    ways.add("two colours about the middle", fill=ramp([THREE[0], THREE[2]], about("rect", *MIDDLE)))
    ways.add("straight in half a tile", fill=ramp(THREE, straight(0), laid(50, 0, 0, 0)))
    ways.add("aslant in a small tile", fill=ramp(THREE, straight(30), laid(20, 10, 40, 30)))
    ways.add("about a point outside", fill=ramp(THREE, about("rect", -20, 50, 70, 50)))

    clear = Board("Clear", 6, (82, 72), (60, 40), (14, 20))
    for name, stops in (("last clear", [(0, "C00000", None), (100, "C00000", 0)]), ("first clear", [(0, "FFFFFF", 0), (100, "0000FF", None)]),
                        ("middle clear", [(0, "C00000", None), (50, "00C000", 0), (100, "0000FF", None)]),
                        ("ends half", [(0, "FF0000", 50000), (50, "00C000", None), (100, "0000FF", 50000)])):
        clear.add(name, fill=ramp(stops, straight(0)))
        clear.add(name + ", aslant", geometry="ellipse", fill=ramp(stops, straight(35, 1)), line=edge)
        clear.add(name + ", about the middle", fill=ramp(stops, about("rect", *MIDDLE)))
        clear.add(name + ", in circles", fill=ramp(stops, about("circle", *MIDDLE)))
        clear.add(name + ", can", geometry="can", fill=ramp(stops, straight(0)), xfrm=R33)
        clear.add(name + ", line", fill=NO_FILL, line=within(8, ramp(stops, straight(0))))
    clear.add("line about the middle", fill=NO_FILL, line=within(8, ramp(THREE, about("rect", *MIDDLE))))
    clear.add("line in circles", geometry="ellipse", fill=NO_FILL, line=within(8, ramp(THREE, about("circle", *MIDDLE))))
    clear.add("turned line", fill=NO_FILL, line=within(8, ramp(THREE, straight(0))), xfrm=R33)
    clear.add("turned line, still", fill=NO_FILL, line=within(8, ramp(THREE, straight(0), still=True)), xfrm=R33)
    clear.add("line with ends", geometry="line", line=within(6, ramp(THREE, straight(0)), '<a:headEnd type="oval"/><a:tailEnd type="triangle"/>'))
    clear.add("glow of a clear ramp", fill=ramp([(0, "C00000", None), (100, "C00000", 0)], straight(0)), look=effects(glow(5)))

    along = Board("Shared", 6, (80, 72), (64, 40), (16, 20))
    for name in ("donut", "rightArrow", "cube", "foldedCorner", "can"):
        along.add("shape in " + name, geometry=name, fill=ramp(THREE, about("shape", *MIDDLE)))
    along.add("shape in an outline of its own", geometry=path(((0, 0), (100, 0), (100, 60), (60, 60), (60, 100), (0, 100))), fill=ramp(THREE, about("shape", *MIDDLE)))
    for name, fill in (("straight", ramp(THREE, straight(0))), ("in circles", ramp(THREE, about("circle", *MIDDLE))), ("along it", ramp(THREE, about("shape", *MIDDLE)))):
        along.add("callout with a line, " + name, geometry="borderCallout1", fill=fill)
    image = '<a:blipFill rotWithShape="%d"><a:blip r:embed="' + relation(along, 1) + '"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>'
    along.add("callout with a line, picture", geometry="borderCallout1", fill=image % 1)
    along.add("callout with a tail, picture", geometry="wedgeRectCallout", fill=image % 1)
    straightened, middle = ramp(THREE, straight(0)), about("rect", *MIDDLE)
    for name, fill, xfrm in (
            ("group, straight", straightened, ""), ("group, straight, turned", straightened, R33), ("group, straight, still", ramp(THREE, straight(0), still=True), R33),
            ("group, about the middle", ramp(THREE, middle), ""), ("group, about the middle, still", ramp(THREE, middle, still=True), R33),
            ("group, in circles", ramp(THREE, about("circle", *MIDDLE)), ""), ("group, along it", ramp(THREE, about("shape", *MIDDLE)), ""),
            ("group, pattern", pattern("wdUpDiag"), R33), ("group, picture", image % 1, ""), ("group, picture, turned", image % 1, R33),
            ("group, picture, still", image % 0, R33), ("group, mirrored", straightened, ' flipH="1"')):
        x, y, w, h = box = along.place(name)
        members = [along.shape("left", (x, y, 18, h), fill=FROM_GROUP), along.shape("middle", (x + 21, y + 6, 22, 28), geometry="ellipse", fill=FROM_GROUP)]
        within_it = "" if "pattern" in name else R33  # a turned member turns its group's pattern the other way: not drawn yet
        right = along.shape("right", (x + 47, y + 6, 17, 28), fill=FROM_GROUP, xfrm=within_it)
        members.append(along.group("inner", (x + 47, y + 6, 17, 28), (x + 47, y + 6, 17, 28), [right], look=FROM_GROUP))
        along.absolute(box, along.group("group of " + name, box, box, members, xfrm=xfrm, look=fill))
    return [each, small, ways, clear, along]


def unknown_preset():
    """A shape of a name that is no preset, which Excel opens no file with, beside one that is drawn."""
    page = shapes.Page("Unknown", ONE)
    page.put("No such preset", (30, 30, 100, 50), geometry="noSuchShape", fill=PALE, line=thick(1, "000000"), text=letters("t", text="Its text"))
    page.put("Rectangle", (160, 30, 100, 50), fill=PALE, line=thick(1, "000000"))
    return [page]


# ------------------------------------------------------------------------------------------------- two that no fixture is made of


def pointed():
    pages, names = [], list(presets())
    for at in range(0, len(names), 70):
        page = Board("Joins%d" % (at // 70 + 1), 7, (68, 68), (54, 44), (16, 12))
        for name in names[at:at + 70]:
            page.add(name, geometry=name, fill=PALE, line=thick(3))
        pages.append(page)
    return pages


EDGE = 68.4  # where a row of the grid ends, in points under the first


def reach():
    """One frame to a sheet, a little over or under that edge by what reaches past its box."""
    pages = []

    def ask(name, gap, *parts, line=NO_LINE, image=0, geometry="rect", height=20.0, xfrm="", guides="", fill=PALE):
        page = shapes.Page("%s, %g" % (name, gap), ONE, '<printOptions gridLines="1"/>')
        box, look = (30, EDGE - gap - height, 60, height), line + (effects(*parts) if parts else "")
        if image:
            page.absolute(box, picture(page, "it", box, geometry=geometry, look=look, xfrm=xfrm))
        else:
            page.put("it", box, geometry=geometry, fill=fill, line=look, xfrm=xfrm, guides=guides)
        pages.append(page)

    down = lambda distance, blur=0: shadow(blur, distance, 90, more=' algn="t"')
    for gap in (2.5, 3.5):
        ask("line of 6", gap, line=thick(6))
    for gap in (5.5, 6.5):
        ask("line of 6, picture", gap, line=thick(6), image=1)
        ask("shadow 6 away", gap, down(6))
        ask("shadow blurred by 6", gap, down(0, 6))
        ask("glow of 6", gap, glow(6))
        ask("line 6 and shadow 6", gap + 3, down(6), line=thick(6))
        ask("glow 6 and shadow 6", gap + 6, glow(6), down(6))
    for gap in (19.5, 20.5):
        ask("reflection", gap, reflection())
        ask("half a reflection", gap, reflection(endPos=50000))
    for gap in (-3, 1):
        ask("soft edge", gap, soft(10))
        ask("arc in the upper half", gap, geometry="arc", fill="", line=thick(1))
        ask("nothing", gap, fill=NO_FILL)
    return pages


# --------------------------------------------------------------------------------------------------------------------- commands

SPECS = {"IMG/picture-looks": picture_looks, "LAY/shape-looks": shape_looks, "LAY/shape-outlines": shape_outlines,
         "LAY/shape-fills": shape_fills}
PROBES = {"pointed": pointed, "reach": reach, "LAY/unknown-preset": unknown_preset}


def theme():
    """The probe's theme, whose third effect style casts Office's shadow."""
    office = effects(shadow(4.5, 1.5, 90, 63000, ' algn="ctr" rotWithShape="0"'))
    empty = "<a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
    assert empty in shapes.THEME_PART
    return shapes.THEME_PART.replace(empty, "<a:effectStyle>%s</a:effectStyle></a:effectStyleLst>" % office)


def author(directory):
    for name, make in {**SPECS, **PROBES}.items():
        pages = make()
        used = {int(relation[0][4:]) for page in pages for relation in page.relations}
        parts = [("xl/media/image%d.png" % at, None, data) for at, data in enumerate(PICTURES, 1) if at in used]
        shapes.write(os.path.join(directory, "in", name.split("/")[-1] + ".xlsx"), pages, parts=parts, theme=theme(), method=zipfile.ZIP_STORED)


def pages(directory):
    import numpy
    import pymupdf

    for name, make in SPECS.items():
        base, sheets = name.split("/")[-1], make()
        target = os.path.join(directory, "spec", *name.split("/"))
        os.makedirs(target, exist_ok=True)
        shutil.copyfile(os.path.join(directory, "in", base + ".xlsx"), os.path.join(target, "input.xlsx"))
        with pymupdf.open(os.path.join(directory, "out", base + ".pdf")) as book:
            assert len(book) == len(sheets), (name, len(book), len(sheets))
            for number, (sheet, page) in enumerate(zip(sheets, book), 1):
                drawn = page.get_pixmap(dpi=288, clip=pymupdf.Rect(0, 0, 612, 792), alpha=False)
                fine = numpy.frombuffer(drawn.samples, numpy.uint8).reshape(drawn.height, drawn.width, 3).astype(float)
                points = fine[:792 * 4, :595 * 4].reshape(-1, 4, 595, 4, 3).mean((1, 3)).round().astype(numpy.uint8)
                with open(os.path.join(target, "excel-%d.png" % number), "wb") as out:
                    out.write(packed(points))
        with open(os.path.join(target, "excel.json"), "w", encoding="utf-8", newline="\n") as out:
            json.dump([{"sheet": sheet.name, "frames": {key: [round(v * sheet.scale / 100, 2) for v in box] for key, box in sheet.places.items()}}
                       for sheet in sheets], out, indent=1)
            out.write("\n")
        print(name, len(sheets), "sheets,", sum(len(sheet.places) for sheet in sheets), "frames")


def packed(points):
    """A truecolour PNG whose rows say what they add to the row above."""
    height, width, _ = points.shape
    above = points.copy()
    above[1:] -= points[:-1]
    rows = b"".join(b"\2" + row.tobytes() for row in above)
    chunk = lambda kind, data: struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def joins(directory):
    import pymupdf

    found, sheets = [], pointed()
    with pymupdf.open(os.path.join(directory, "out", "pointed.pdf")) as book:
        for sheet, page in zip(sheets, book):
            for name, (x, y, w, h) in sheet.places.items():
                box = pymupdf.Rect(x + 28, y + 28, x + w + 44, y + h + 44)
                if any(path.get("lineJoin") == 0 for path in page.get_drawings() if path["type"] != "f" and path["rect"] in box):
                    found.append(name)
    print(len(found), " ".join(sorted(found)))


def reached(directory):
    import pymupdf

    with pymupdf.open(os.path.join(directory, "out", "reach.pdf")) as book:
        for sheet, page in zip(reach(), book):
            lines = [path["rect"] for path in page.get_drawings() if path["type"] == "f" and path["rect"].height < 1.5]
            print("%-40s %.1f" % (sheet.name, max(line.y1 for line in lines) - 36 if lines else 0))


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("author", "pages", "joins", "reach"):
        sys.exit(__doc__)
    {"author": author, "pages": pages, "joins": joins, "reach": reached}[sys.argv[1]](sys.argv[2])
