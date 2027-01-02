"""FS-19 §5, §6.1 and §7.7: lines of several strips, shapes with a light and a bevel, and the letters of WordArt, as Excel prints them.

    python fs19-wordart.py author <dir>    # the workbooks of LAY/shape-relief and LAY/wordart into <dir>/in
    python fs19-shapes.py export <dir>     # Excel's PDF of each, into <dir>/out (take a turn)
    python fs19-wordart.py pages <dir>     # its pages as pictures of one pixel to a point, and where each frame lies, into
                                           # <dir>/spec/LAY/<name>/, beside a copy of the workbook

`pages` needs PyMuPDF and numpy. Dev-time tooling: no gate depends on it.
"""

import importlib.util
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SPEC = importlib.util.spec_from_file_location("fs19_looks", os.path.join(HERE, "fs19-looks.py"))
looks = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(looks)

Board, NO_FILL, NO_LINE, PALE, R33 = looks.Board, looks.NO_FILL, looks.NO_LINE, looks.PALE, looks.R33
effects, shadow, inner, glow, soft, reflection = looks.effects, looks.shadow, looks.inner, looks.glow, looks.soft, looks.reflection
rgb, solid, thick, ramp, straight = looks.rgb, looks.solid, looks.thick, looks.ramp, looks.straight
GREEN = solid("3B8753")
STRIPS = ("dbl", "thickThin", "thinThick", "tri")

# ----------------------------------------------------------------------------------- lines of several strips: FS-19 section 5


def strips(kind, width=8, more="", fill=None):
    return '<a:ln w="%d" cmpd="%s">%s%s</a:ln>' % (round(width * looks.EMU), kind, fill or solid("203864"), more)


def corner(degrees):
    """An open path whose two sides enclose this angle, in a box of 54 by 36."""
    half = 43.2 * math.tan(math.radians(degrees / 2)) / 0.36
    return looks.path([(0, round(50 - half)), (80, 50), (0, round(50 + half))], close=False)


def rounded(radius):
    return '<a:prstGeom prst="roundRect"><a:avLst><a:gd name="adj" fmla="val %d"/></a:avLst></a:prstGeom>' % round(radius / 36 * 100000)


def striped():
    board = Board("Strips", 6, (78, 66), (54, 36), (22, 30))
    for kind in STRIPS:
        for geometry in ("rect", "ellipse", "triangle", "line"):
            board.add("%s %s" % (kind, geometry), geometry=geometry, fill=NO_FILL if geometry == "line" else PALE, line=strips(kind))
    board.add("dashed", fill=PALE, line=strips("dbl", 6, '<a:prstDash val="dash"/>'))
    board.add("dotted", geometry="ellipse", fill=PALE, line=strips("tri", 6, '<a:prstDash val="sysDot"/>'))
    for name, xfrm in (("flipH", ' flipH="1"'), ("flipV", ' flipV="1"'), ("both", ' flipH="1" flipV="1"'), ("turned", R33), ("turned flipH", R33 + ' flipH="1"')):
        board.add("thickThin arc " + name, geometry="arc", fill=NO_FILL, line=strips("thickThin"), xfrm=xfrm)
    board.add("with heads", geometry="line", fill=NO_FILL, line=strips("dbl", 6, '<a:headEnd type="triangle"/><a:tailEnd type="oval"/>'))
    board.add("star", geometry="star5", fill=PALE, line=strips("tri", 6))
    board.add("pointed star", geometry="star5", fill=PALE, line=strips("dbl", 6, '<a:miter lim="800000"/>'))
    board.add("open", geometry=looks.path(looks.KITE, close=False), fill=PALE, line=strips("thinThick"))
    board.add("ramp", fill=PALE, line=strips("dbl", 8, fill=ramp(looks.THREE, straight(0))))
    board.add("half seen", fill=PALE, line=strips("dbl", 8, fill=solid("203864", 50000)))
    board.add("thin", fill=PALE, line=strips("dbl", 0.75))
    for name, degrees, join in (("round 36", 36, ""), ("round 42", 42, ""), ("cut 42", 42, "<a:bevel/>"), ("pointed 42", 42, '<a:miter lim="800000"/>'),
                                ("pointed 13", 13, '<a:miter lim="800000"/>'), ("pointed 16", 16, '<a:miter lim="800000"/>')):
        board.add("corner " + name, geometry=corner(degrees), fill=NO_FILL, line=strips("dbl", 6, join))
    board.add("turning in less than its width", geometry=rounded(2), fill=NO_FILL, line=strips("dbl", 12))
    board.grouped("thinThick in a mirrored group", lambda box: board.shape("mirrored", box, geometry="arc", fill=NO_FILL, line=strips("thinThick")), xfrm=' flipH="1"')
    return board


# --------------------------------------------------------------------------------------- the light and the bevel: section 6.1


def scene(rig="threePt", way="t", turn=None, camera="orthographicFront"):
    stated = "" if turn is None else '<a:rot lat="%d" lon="%d" rev="%d"/>' % tuple(60000 * angle for angle in turn)
    return '<a:scene3d><a:camera prst="%s"/><a:lightRig rig="%s" dir="%s">%s</a:lightRig></a:scene3d>' % (camera, rig, way, stated)


def body(width=None, height=None, form="", face="bevelT", more=""):
    if width is None:
        return "<a:sp3d%s/>" % more
    return '<a:sp3d%s><a:%s w="%d" h="%d"%s/></a:sp3d>' % (
        more, face, round(width * looks.EMU), round(height * looks.EMU), ' prst="%s"' % form if form else "")


BEVELS = ("circle relaxedInset slope cross angle softRound convex coolSlant divot riblet hardEdge artDeco").split()
RIGS = ("threePt balanced soft harsh flood contrasting morning sunrise sunset chilly freezing flat twoPt glow brightRoom legacyFlat1 legacyFlat2 "
        "legacyFlat3 legacyFlat4 legacyNormal1 legacyNormal2 legacyNormal3 legacyNormal4 legacyHarsh1 legacyHarsh2 legacyHarsh3 legacyHarsh4").split()


def bevelled():
    board = Board("Bevels", 6, (78, 66), (54, 36), (22, 30))
    for form in BEVELS:
        board.add(form, fill=GREEN, line=NO_LINE + scene() + body(12, 6, form))
    edge = thick(2, "203864")
    for name, geometry, line, bevel in (
            ("as wide as it is", "rect", edge, body(30, 12)), ("high", "rect", edge, body(6, 20)), ("ellipse", "ellipse", edge, body(10, 8)),
            ("star", "star5", edge, body(6, 6)), ("donut", "donut", edge, body(5, 5)), ("thick line", "roundRect", thick(8, "C55A11"), body(10, 6)),
            ("dashed line", "rect", thick(5, "C55A11", '<a:prstDash val="dash"/>'), body(6, 6)), ("double line", "rect", strips("dbl", 8), body(6, 6)),
            ("folded corner", "foldedCorner", edge, body(5, 5)), ("below alone", "rect", edge, body(8, 8, face="bevelB")),
            ("height alone", "rect", edge, body(more=' extrusionH="63500" z="63500"'))):
        board.add(name, geometry=geometry, fill=GREEN, line=line + scene() + bevel)
    board.add("a line alone", geometry="roundRect", fill=NO_FILL, line=thick(12, "C55A11") + scene() + body(5, 5))
    board.add("a line that turns in less than its width", geometry=rounded(3), fill=NO_FILL, line=thick(14, "C55A11") + scene() + body(6, 6))
    board.add("an open line", geometry="arc", fill=NO_FILL, line=thick(12, "C55A11") + scene() + body(5, 5))
    board.add("a ramp", fill=ramp(looks.THREE, straight(0)), line=NO_LINE + scene() + body(10, 8))
    board.add("half seen", fill=solid("3B8753", 50000), line=edge + scene() + body(10, 8))
    for name in ("matte", "plastic", "softEdge"):
        board.add(name, fill=GREEN, line=NO_LINE + scene() + body(10, 8, more=' prstMaterial="%s"' % name))
    board.pic("picture", look=thick(4, "C55A11") + scene() + body(8, 8), image=4)
    return board


def lit():
    board, ball = Board("Lights", 8, (58, 58), (38, 38), (22, 30)), body(20, 20)
    add = lambda name, light, **more: board.add(name, geometry="ellipse", fill=solid("808080"), line=NO_LINE + light + ball, **more)
    for rig in RIGS:
        add(rig, scene(rig))
    for way in ("tr", "r", "br", "b", "bl", "l", "tl"):
        add("from " + way, scene("balanced", way))
    for name, way, turn in (("turned by nothing", "l", (0, 0, 0)), ("rev", "t", (0, 0, 30)), ("lat", "r", (40, 0, 0)), ("lon", "t", (0, 40, 0)), ("all three", "b", (20, 40, 60))):
        add("rot " + name, scene("threePt", way, turn))
    add("shape turned", scene("balanced"), xfrm=R33)
    add("shape mirrored", scene("balanced", "l"), xfrm=' flipH="1"')
    add("shape upside down", scene("balanced"), xfrm=' flipV="1"')
    return board


def bodies():
    board = Board("Bodies", 6, (78, 66), (54, 36), (22, 30))
    cases = (("light alone", scene()), ("body alone", body(6, 6)), ("empty body", scene() + body()), ("flat bevel", scene() + body(0, 0)),
             ("height", scene() + body(more=' extrusionH="63500"')), ("bevel", scene() + body(6, 6)), ("bevel below", scene() + body(6, 6, face="bevelB")))
    for name, look in cases:
        board.add(name + ", soft edge", fill=GREEN, line=NO_LINE + effects(soft(5)) + look)
        board.add(name + ", inner shadow", fill=GREEN, line=NO_LINE + effects(inner(3, 4)) + look)
    board.pic("picture, light and soft edge", look=effects(soft(5)) + scene(), image=4)
    board.pic("picture, bevel and soft edge", look=effects(soft(5)) + scene() + body(6, 6), image=4)
    board.add("shadow", fill=GREEN, line=NO_LINE + effects(shadow(4, 4)) + scene() + body(6, 6))
    board.add("glow", fill=GREEN, line=NO_LINE + effects(glow(5)) + scene() + body(6, 6))
    board.add("reflection", fill=GREEN, line=NO_LINE + effects(reflection()) + scene() + body(6, 6))
    for name, group, own in (("group flipH", ' flipH="1"', ""), ("group flipV", ' flipV="1"', ""), ("group turned flipV", ' flipV="1" rot="1980000"', ""),
                             ("group flipV, turned", ' flipV="1"', R33), ("group flipH, turned", ' flipH="1"', R33)):
        board.grouped(name, lambda box, own=own: board.shape("member", (box[0] + 6, box[1] + 8, 42, 20), geometry="homePlate", fill=GREEN,
                                                             line=NO_LINE + scene("threePt", "tl") + body(7, 7), xfrm=own), xfrm=group)
    return board


def shape_relief():
    return [striped(), bevelled(), lit(), bodies()]


# ------------------------------------------------------------------------------------------ the letters of WordArt: section 7.7

WARPS = ("textPlain textStop textTriangle textTriangleInverted textChevron textChevronInverted textRingInside textRingOutside textArchUp "
         "textArchDown textCircle textButton textArchUpPour textArchDownPour textCirclePour textButtonPour textCurveUp textCurveDown textCanUp "
         "textCanDown textWave1 textWave2 textDoubleWave1 textWave4 textInflate textDeflate textInflateBottom textDeflateBottom textInflateTop "
         "textDeflateTop textDeflateInflate textDeflateInflateDeflate textFadeRight textFadeLeft textFadeUp textFadeDown textSlantUp "
         "textSlantDown textCascadeUp textCascadeDown").split()
ORANGE = solid("C55A11")


def word(text, size=24, fill=ORANGE, line="", look="", more=""):
    return '<a:r><a:rPr lang="en-US" sz="%d"%s>%s%s%s<a:latin typeface="Arial"/></a:rPr><a:t>%s</a:t></a:r>' % (round(size * 100), more, line, fill, look, text)


def paragraph(*runs, algn="ctr", more="", inside=""):
    return '<a:p><a:pPr algn="%s"%s>%s</a:pPr>%s</a:p>' % (algn, more, inside, "".join(runs))


def text(paragraphs, warp="", attributes='wrap="none"', inside="", **adjusts):
    bent = '<a:prstTxWarp prst="%s"><a:avLst>%s</a:avLst></a:prstTxWarp>' % (
        warp, "".join('<a:gd name="%s" fmla="val %d"/>' % each for each in adjusts.items())) if warp else ""
    return '<xdr:txBody><a:bodyPr lIns="0" tIns="0" rIns="0" bIns="0" %s>%s%s</a:bodyPr><a:lstStyle/>%s</xdr:txBody>' % (attributes, bent, inside, paragraphs)


def warped():
    board = Board("Warps", 5, (94, 78), (76, 44), (20, 30))
    for name in WARPS:
        board.add(name, fill=NO_FILL, text=text(paragraph(word("Hop")), name))
    return board


def blocks():
    board = Board("Blocks", 5, (94, 72), (76, 44), (20, 30))
    add = lambda name, content, geometry="rect", xfrm="": board.add(name, geometry=geometry, fill=NO_FILL, text=content, xfrm=xfrm)
    for name, warp, adjusts in (("wave", "textWave1", dict(adj1=20000, adj2=8000)), ("chevron", "textChevron", dict(adj=60000)), ("can", "textCanUp", dict(adj=66667)),
                                ("fade", "textFadeRight", dict(adj=10000)), ("ring", "textRingInside", dict(adj=70000))):
        add("adjusted " + name, text(paragraph(word("Hop")), warp, **adjusts))
    two = paragraph(word("One", 12)) + paragraph(word("longer", 20))
    add("two lines", text(two, "textInflate"))
    add("two lines, two pairs", text(two, "textDeflateInflate"))
    four = "".join(paragraph(word(each, 12), algn=side) for each, side in (("one", "l"), ("longer", "ctr"), ("three", "r"), ("four", "l")))
    add("four lines, two pairs", text(four, "textDeflateInflate"))
    add("four lines, three pairs", text(four, "textButtonPour"))
    add("lines of one side", text(paragraph(word("One", 12), algn="r") + paragraph(word("longer", 12), algn="r"), "textPlain"))
    add("wrapped", text(paragraph(word("four words that wrap", 16)), "textPlain", 'wrap="square"'))
    empty = '<a:p><a:pPr algn="%s"/><a:endParaRPr lang="en-US" sz="2400"><a:latin typeface="Arial"/></a:endParaRPr></a:p>'
    add("an empty line above", text(empty % "ctr" + paragraph(word("Hop")), "textPlain"))
    add("an empty line at the right", text(paragraph(word("Hop"), algn="l") + empty % "r", "textPlain"))
    add("blanks before", text(paragraph(word("   Hop"), algn="l"), "textPlain"))
    add("blanks behind", text(paragraph(word("Hop   "), algn="l"), "textPlain"))
    add("blanks alone", text(paragraph(word("  ")) + paragraph(word("Hop")), "textPlain"))
    add("underlined", text(paragraph(word("Hop", more=' u="sng"')), "textCanUp"))
    add("in an ellipse", text(paragraph(word("Hop")), "textPlain"), "ellipse")
    for name in ("vert", "vert270", "eaVert", "mongolianVert"):
        add(name, text(paragraph(word("Hop")), "textFadeRight", 'wrap="none" vert="%s"' % name))
    for name, xfrm in (("flipH", ' flipH="1"'), ("flipV", ' flipV="1"'), ("turned", R33), ("turned flipV", R33 + ' flipV="1"')):
        add(name, text(paragraph(word("Hop")), "textFadeRight"), xfrm=xfrm)
    for name, xfrm in (("turned", ' rot="5400000"'), ("flipH", ' flipH="1"'), ("turned flipV", ' rot="10800000" flipV="1"')):
        add("upright, " + name, text(paragraph(word("Hop")), "textFadeRight", 'wrap="none" upright="1"'), xfrm=xfrm)
    add("body turned", text(paragraph(word("Hop")), "textPlain", 'wrap="none" rot="1200000"'))
    return board


def along():
    board = Board("Paths", 5, (94, 84), (76, 50), (20, 40))
    add = lambda name, content, xfrm="": board.add(name, fill=NO_FILL, text=content, xfrm=xfrm)
    long = "a line that is much too long for one path to hold"
    for warp in ("textArchUp", "textArchDown", "textCircle", "textButton"):
        kind = warp[4:]
        add(kind + ", left", text(paragraph(word("Hop", 14), algn="l"), warp))
        add(kind + ", right", text(paragraph(word("Hop", 14), algn="r"), warp))
        add(kind + ", two lines", text(paragraph(word("One", 10)) + paragraph(word("longer", 14)), warp))
        add(kind + ", three lines", text("".join(paragraph(word(each, 10)) for each in ("one", "longer", "three")), warp))
        add(kind + ", too long", text(paragraph(word(long, 12)), warp))
    margins = ' marL="254000" marR="127000"'
    for side in ("l", "ctr", "r"):
        add("margins, " + side, text(paragraph(word("Hop", 14), algn=side, more=margins), "textArchUp"))
    add("margins, too long", text(paragraph(word(long, 12), algn="l", more=margins), "textArchUp"))
    add("indent and bullet", text(paragraph(word("Hop", 14), algn="l", more=' marL="254000" indent="-127000"', inside='<a:buChar char="-"/>'), "textArchUp"))
    add("adjusted arch", text(paragraph(word("Hop", 14)), "textArchUp", adj=13000000))
    add("adjusted circle", text(paragraph(word("Hop", 14)), "textCircle", adj=15000000))
    add("underlined", text(paragraph(word("Hop", 14, more=' u="sng"')), "textArchUp"))
    add("mirrored", text(paragraph(word("Hop", 14)), "textArchUp"), ' flipH="1"')
    add("turned", text(paragraph(word("Hop", 14)), "textArchUp"), R33)
    return board


STOPS = [(0, "FFC000", None), (100, "C00000", None)]


def pen(width=1, fill=None, kind=""):
    return '<a:ln w="%d"%s>%s</a:ln>' % (round(width * looks.EMU), ' cmpd="%s"' % kind if kind else "", fill or solid("203864"))


def dressed(title, warp):
    """The looks of letters: of level ones, whose effects are smaller than stated, and of bent ones."""
    board = Board(title, 5, (94, 72), (76, 44), (20, 30))

    def add(name, xfrm="", shape="", behind=NO_FILL, **look):
        board.add(name, fill=behind, line=NO_LINE + shape, xfrm=xfrm, text=text(paragraph(word("Hop", 32, **look)), warp))

    add("line", line=pen())
    add("line alone", fill=NO_FILL, line=pen())
    add("double line alone", fill=NO_FILL, line=pen(3, kind="dbl"))
    add("line of a ramp", fill=NO_FILL, line=pen(2, ramp(STOPS, straight(90))))
    add("ramp down", fill=ramp(STOPS, straight(90)))
    add("ramp across", fill=ramp(STOPS, straight(0)))
    add("ramp, turned", fill=ramp(STOPS, straight(90)), xfrm=R33)
    add("ramp, still, turned", fill=ramp(STOPS, straight(90), still=True), xfrm=R33)
    add("pattern", fill=looks.pattern("wdUpDiag"))
    add("fill of the group", fill=looks.FROM_GROUP, line=pen(), behind=PALE)
    add("shadow", look=effects(shadow(0, 6)))
    add("blurred shadow", look=effects(shadow(6, 6)))
    add("shadow, still, turned", look=effects(shadow(0, 6, more=looks.STILL)), xfrm=R33)
    add("shadow, still, mirrored", look=effects(shadow(0, 6, more=looks.STILL)), xfrm=' flipH="1"')
    add("half as high a shadow", look=effects(shadow(0, 0, 90, more=' sy="50000" algn="b"')))
    add("glow", look=effects(glow(6)))
    add("soft edge", look=effects(soft(2)))
    add("inner shadow", look=effects(inner(0, 4)))
    add("reflection", look=effects(reflection()))
    add("reflection away", look=effects(reflection(dist=76200)))
    add("reflection, blurred", look=effects(reflection(blurRad=50800, endPos=60000)))
    add("several", line=pen(0.75), look=effects(glow(3, 60000, "FFC000"), shadow(3, 4), reflection()))
    add("of an unfilled shape", shape=effects(shadow(0, 6), reflection()))
    add("of a filled shape", shape=effects(shadow(0, 6), reflection()), behind=PALE)
    add("underlined", line=pen(0.75), look=effects(shadow(0, 6)), more=' u="sng"')
    board.add("two looks", fill=NO_FILL, text=text(paragraph(
        word("H", 32, look=effects(shadow(0, 6))), word("op", 32, fill=ramp(STOPS, straight(90)), line=pen(0.75))), warp))
    return board


def shown():
    """The text of a shape in the shadow and in the reflection of the shape."""
    board = Board("Thrown", 5, (94, 110), (76, 44), (20, 30))
    pale, green, both = solid("9DC3E6", 40000), solid("3B8753"), lambda *parts: NO_LINE + effects(*parts)

    def add(name, fill, line, lines=1, xfrm="", letters=ORANGE, look="", warp=""):
        board.add(name, fill=fill, line=line, xfrm=xfrm, text=text(paragraph(word("Hop", 24, fill=letters, look=look)) * lines, warp))

    add("under a full face", green, both(shadow(0, 6)))
    add("beyond a full face", green, both(shadow(0, 12)), lines=3)
    add("through a faint face", pale, both(shadow(0, 12)))
    add("beyond a faint face", pale, both(shadow(0, 12)), lines=3)
    add("faint letters", pale, both(shadow(0, 12)), letters=solid("C55A11", 50000))
    add("blurred", pale, both(shadow(6, 8)))
    add("through a fading face", ramp([(0, "9DC3E6", None), (100, "9DC3E6", 0)], straight(0)), both(shadow(0, 8)))
    add("no fill, a line", NO_FILL, thick(3) + effects(shadow(0, 8)))
    add("no fill, and a shadow of its own", NO_FILL, both(shadow(0, 14)), look=effects(shadow(0, 10, 0, colour="C00000")))
    add("glow and inner shadow", pale, both(glow(5), inner(0, 4)))
    add("mirrored", green, both(reflection()))
    add("mirrored, beyond", green, both(reflection()), lines=3)
    add("mirrored with a shadow of its own", green, both(reflection()), look=effects(shadow(0, 12)))
    add("mirrored with a glow of its own", green, both(reflection()), look=effects(glow(6)))
    add("mirrored, no fill, a line", NO_FILL, thick(3) + effects(reflection()))
    add("mirrored, turned with it", green, both(reflection(rotWithShape=1)), xfrm=R33)
    add("mirrored without its light", green, both(reflection()) + scene() + body(6, 6))
    add("shadow and reflection", NO_FILL, thick(3) + effects(shadow(0, 8), reflection()))
    add("bent", pale, both(shadow(0, 8)), warp="textSlantUp")
    add("bent and mirrored", green, both(reflection()), warp="textSlantUp")
    return board


def sizes():
    """How the effects of a run grow with its line."""
    board = Board("Sizes", 4, (118, 96), (84, 60))
    for size in (8, 12, 18, 30, 44):
        for name, look in (("shadow", shadow(0, 12)), ("glow", glow(8)), ("inner shadow", inner(0, 8)), ("reflection", reflection(dist=101600))):
            board.add("%s at %d" % (name, size), fill=NO_FILL, text=text(paragraph(word("Ho", size, look=effects(look)))))
    return board


def wordart():
    return [warped(), blocks(), along(), dressed("Letters", ""), dressed("Bent letters", "textSlantUp"), sizes(), shown()]


looks.SPECS, looks.PROBES = {"LAY/shape-relief": shape_relief, "LAY/wordart": wordart}, {}

if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("author", "pages"):
        sys.exit(__doc__)
    {"author": looks.author, "pages": looks.pages}[sys.argv[1]](sys.argv[2])
