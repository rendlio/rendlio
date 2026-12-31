"""FS-03 section 11: which header Excel prints on which page, in which colours, where a line wraps and how high it is, where a picture stands,
and which of the header, the sheet and the footer lies on top (section 12).

    python fs03-headers.py author <dir>    # the workbooks, one per question about a whole print
    python fs03-headers.py export <dir>    # Excel's own PDF of each, through a hidden Excel of its own
    python fs03-headers.py read <dir> [workbook ...]    # what stands in the margins of every page
    python fs03-headers.py fixtures <dir>  # the workbooks of spec/fixtures/LAY that hold Excel's answer, under their names
    python fs03-headers.py answers <dir>   # after `export <dir>`: writes that answer, `excel.json`, beside each of them

`read` prints for each run of text its baseline, where it begins and ends, its font, size and colour, and for each
picture its rectangle, and for each page the order in which Excel paints the header, the sheet and the footer. Coordinates are points from the top
left of the page.

A second export of a workbook, with the sheets that EXPORTS names or from one page to another, is `<name>.<which>.pdf`.

Standard library to author, PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import json
import os
import shutil
import struct
import subprocess
import sys
import zipfile
import zlib
from xml.sax.saxutils import escape

HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
BUILD = "16.0.20625"
MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
OFFICE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
OPC = "http://schemas.openxmlformats.org/package/2006/"
SHEETML = "application/vnd.openxmlformats-officedocument.spreadsheetml."
THEME = ["FAF0E6", "101820", "E0F0D0", "203050", "4472C4", "ED7D31", "A5A5A5", "FFC000", "5B9BD5", "70AD47", "0563C1", "954F72"]
SLOTS = ["lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"]


def png(width, height, colour):
    rows = b"".join(b"\0" + b"".join(bytes(colour(x, y)) for x in range(width)) for y in range(height))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def quarters(x, y):
    """Red, green, blue and yellow, so that a cut and a turned picture show."""
    return ((220, 40, 40), (40, 160, 60), (40, 60, 200), (240, 200, 40))[(x >= 60) + 2 * (y >= 30)]


def ramps(x, y):
    """Every tenth of each channel, for the effects that change colours."""
    step = x * 255 // 119
    return ((step, step, step), (step, 0, 0), (0, step, 0), (0, 0, step), (255, step, 0), (step, 128, 255 - step))[y // 10]


MEDIA = {"quarters.png": png(120, 60, quarters), "ramps.png": png(120, 60, ramps)}


class Sheet:
    def __init__(self, name, pages=1, area=200.0, left=None, right=None, scale=None, number=None, state=None,
                 rtl=False, chart=False, shapes=None, part=True, header=36.0, footer=36.0, landscape=False, keep=False, cells=0, **strings):
        self.name, self.pages, self.number, self.scale, self.state, self.rtl = name, pages, number, scale, state, rtl
        self.chart, self.shapes, self.part, self.header, self.footer = chart, shapes, part, header, footer
        self.landscape, self.space = landscape, ' xml:space="preserve"' if keep else ""
        self.cells, self.edge = cells, "1.5" if cells else "2"
        self.width = 792.0 if landscape else 612.0
        self.left = (self.width - area) / 2 if left is None else left
        self.right = self.width - area - self.left if right is None else right
        self.attributes = {k: v for k, v in strings.items() if k in ("differentFirst", "differentOddEven", "scaleWithDoc", "alignWithMargins")}
        self.strings = {k: v for k, v in strings.items() if k not in self.attributes}

    def setup(self):
        order = ["oddHeader", "oddFooter", "evenHeader", "evenFooter", "firstHeader", "firstFooter"]
        header = "".join("<%s%s>%s</%s>" % (k, self.space, escape(self.strings[k]).replace("\n", "&#10;"), k)
                         for k in order if k in self.strings)
        return ('<pageMargins left="%r" right="%r" top="%s" bottom="%s" header="%r" footer="%r"/>'
                '<pageSetup paperSize="1"%s orientation="%s"%s/><headerFooter%s>%s</headerFooter>') % (
            self.left / 72, self.right / 72, self.edge, self.edge, self.header / 72, self.footer / 72,
            ' scale="%d"' % self.scale if self.scale else "", "landscape" if self.landscape else "portrait",
            ' firstPageNumber="%d" useFirstPageNumber="1"' % self.number if self.number is not None else "",
            "".join(' %s="%d"' % kv for kv in self.attributes.items()), header)

    def xml(self):
        legacy = '<legacyDrawingHF r:id="rId1"/>' if self.shapes is not None and self.part else ""
        if self.chart:
            return ('%s<chartsheet xmlns="%s" xmlns:r="%s"><sheetViews><sheetView workbookViewId="0"/></sheetViews>%s'
                    '<drawing r:id="rId9"/>%s</chartsheet>') % (HEAD, MAIN, OFFICE, self.setup(), legacy)
        rows = "".join('<row r="%d"><c r="A%d" t="inlineStr"><is><t>%s %d</t></is></c></row>' % (n, n, self.name, n)
                       for n in range(1, self.pages + 1))
        if self.cells:
            # Six columns to the foot of the page; one row in three has a fill and a border, and a bar stands over all of them.
            rows = "".join('<row r="%d">%s</row>' % (n, "".join(
                '<c r="%s%d"%s t="inlineStr"><is><t>cell %d</t></is></c>' % (c, n, ' s="1"' if n % 3 == 1 else "", n) for c in "ABCDEF"))
                for n in range(1, self.cells + 1))
        breaks = "".join('<brk id="%d" max="16383" man="1"/>' % n for n in range(1, self.pages))
        return ('%s<worksheet xmlns="%s" xmlns:r="%s"><sheetViews><sheetView %sworkbookViewId="0"/></sheetViews>'
                '<sheetFormatPr defaultRowHeight="15"/><sheetData>%s</sheetData>%s%s%s%s%s</worksheet>') % (
            HEAD, MAIN, OFFICE, 'rightToLeft="1" ' if self.rtl else "", rows, '<printOptions gridLines="1"/>' if self.cells else "", self.setup(),
            '<rowBreaks count="%d" manualBreakCount="%d">%s</rowBreaks>' % (self.pages - 1, self.pages - 1, breaks) if breaks else "",
            '<drawing r:id="rId9"/>' if self.cells else "", legacy)

    def vml(self):
        """`shapes`: the id of the shape -> (style, attributes of v:imagedata, picture or None, attributes of the shape)."""
        x = ['<xml xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" '
             'xmlns:x="urn:schemas-microsoft-com:office:excel"><o:shapelayout v:ext="edit"><o:idmap v:ext="edit" data="1"/>'
             '</o:shapelayout><v:shapetype id="_x0000_t75" coordsize="21600,21600" o:spt="75" o:preferrelative="t" '
             'path="m@4@5l@4@11@9@11@9@5xe" filled="f" stroked="f"><v:stroke joinstyle="miter"/><v:formulas>'
             + "".join('<v:f eqn="%s"/>' % f for f in FRAME) + '</v:formulas><v:path o:extrusionok="f" gradientshapeok="t" '
             'o:connecttype="rect"/><o:lock v:ext="edit" aspectratio="t"/></v:shapetype>']
        for n, (name, (style, data, picture, shape)) in enumerate(self.shapes.items()):
            x.append('<v:shape id="%s" o:spid="_x0000_s%d" type="#_x0000_t75" style="position:absolute;margin-left:0;'
                     'margin-top:0;%s;z-index:%d"%s><v:imagedata%s o:title="picture"%s/><o:lock v:ext="edit" rotation="t"/></v:shape>'
                     % (name, 1025 + n, style, n + 1, shape,
                        ' o:relid="rId%s"' % picture if picture is not None else "", data))
        return "".join(x) + "</xml>"


SIZE = "width:60pt;height:30pt"
PLAIN = (SIZE, "", "1", "")


# The outline of a picture frame, as Excel writes it. Without these formulas Excel does not survive the part.
FRAME = ["if lineDrawn pixelLineWidth 0", "sum @0 1 0", "sum 0 0 @1", "prod @2 1 2", "prod @3 21600 pixelWidth",
         "prod @3 21600 pixelHeight", "sum @0 0 1", "prod @6 1 2", "prod @7 21600 pixelWidth", "sum @8 21600 0",
         "prod @7 21600 pixelHeight", "sum @10 21600 0"]


def shapes(*names, style=SIZE, data="", picture="1", shape=""):
    return {name: (style, data, picture, shape) for name in names}


def reaching(name, cells=38, **more):
    """A sheet whose header and footer, a text of three lines and a picture each, reach over its cells."""
    lines = "&L&24first line\nsecond line\nthird line&C&G"
    return Sheet(name, area=400.0, cells=cells, shapes=shapes("CH", "CF", style="width:200pt;height:150pt"), oddHeader=lines, oddFooter=lines, **more)


ALL = [a + b for b in "HF" for a in "LCR"]
QUICK = "The quick brown fox jumps over the lazy dog and runs into the wood before the sun goes down again"
SIGNS = "-/,;.:!?)(_\\|%+=*~@#'\"]}><" + "".join(map(chr, (0x2013, 0x2014, 0x2026, 0xAD, 0xA0, 0x200B, 0x2010, 0x2011, 0xB7, 0x2022)))
ODD_EVEN = dict(oddHeader="&Codd &A &P", evenHeader="&Ceven &A &P", oddFooter="&Lodd foot", evenFooter="&Leven foot")
FIRST = dict(firstHeader="&Cfirst &A &P", firstFooter="&Lfirst foot")
EVERY = dict(ODD_EVEN, differentOddEven=1, differentFirst=1, **FIRST)

WORKBOOKS = {
    "variants": [Sheet("One", 3, **ODD_EVEN), Sheet("Two", 3, number=10, **EVERY), Sheet("Hidden", 2, state="hidden", **EVERY),
                 Sheet("Chart", chart=True, **EVERY), Sheet("Empty", 0, **EVERY),
                 Sheet("Five", 3, differentFirst=1, **ODD_EVEN, **FIRST), Sheet("Six", 2, differentOddEven=1, **ODD_EVEN)],
    "first-number": [Sheet("One", 4, number=4, **EVERY), Sheet("Two", 3, **EVERY)],
    "first-empty": [Sheet("Empty", 0, **EVERY), Sheet("Hidden", 2, state="hidden", **EVERY), Sheet("Two", 3, **EVERY)],
    "first-odd-number": [Sheet("One", 2, number=7, differentOddEven=1, **ODD_EVEN), Sheet("Two", 2, number=1, differentOddEven=1, **ODD_EVEN)],
    "first-zero": [Sheet("One", 3, number=0, differentOddEven=1, **ODD_EVEN)],
    "colours": [
        Sheet("Index", area=500.0, oddHeader="&L" + "".join("&K%02d+000 i%02d" % (n, n) for n in range(12))),
        Sheet("Lighter", area=500.0, oddHeader="&L" + "".join("&K04+%03d l%03d" % (n, n) for n in (1, 10, 25, 40, 50, 60, 80, 99, 100))),
        Sheet("Darker", area=500.0, oddHeader="&L" + "".join("&K04-%03d d%03d" % (n, n) for n in (1, 10, 24, 25, 50, 75, 99, 100))),
        Sheet("Light0", area=500.0, oddHeader="&L" + "".join("&K00-%03d d%03d" % (n, n) for n in (5, 15, 25, 35, 50))),
        Sheet("Dark1", area=500.0, oddHeader="&L" + "".join("&K01+%03d l%03d" % (n, n) for n in (50, 35, 25, 15, 5))),
        Sheet("Others", area=500.0, oddHeader="&L&K05+040 a&K07-025 b&K09+060 c&K03+015 d&K02-010 e&K11+033 f&K10-017 g"),
        *[Sheet("Odd%d" % n, area=500.0, oddHeader="&L&KFF0000red " + s) for n, s in enumerate([
            "&K12+000 twelve", "&K99+000 many", "&K04+150 over", "&K04-150 under", "&K4-024 one digit", "&K04-24 two digits",
            "&K04024 no sign", "&KFF00 four", "&KGGGGGG letters", "&K blank", "&K", "&k04-024 lower", "&K04-0245 five", "&K04-024&Bbold&B no",
            "&K04-024&K05+000next", "&Kff8000 small", "&K04-024&P of &N", "&K04 024 space", "&K04+00 short", "&K04-0", "&K04+0A0 hex", "&KZZ9z01 more letters", "&KFF00",
            "&K12&Rright", "&K04-0&Rright", "&K00FG00 one letter", "&KFF00é0 accent",
            "&K1c344a lower", "&K9a9a9a lower", "&K12&P"])]],
    "wrap": [
        Sheet("Left", oddHeader="&L" + QUICK), Sheet("Centre", oddHeader="&C" + QUICK), Sheet("Right", oddHeader="&R" + QUICK),
        Sheet("FootLeft", oddFooter="&L" + QUICK), Sheet("FootCentre", oddFooter="&C" + QUICK), Sheet("FootRight", oddFooter="&R" + QUICK),
        Sheet("AllThree", oddHeader="&L" + QUICK[:60] + "&C" + QUICK[:70] + "&R" + QUICK[:80]),
        Sheet("LongWord", oddHeader="&CDonaudampfschifffahrtsgesellschaftskapitaenswitwenversicherungsgesellschaftshaus"),
        Sheet("ShortLong", oddHeader="&CThe ship Donaudampfschifffahrtsgesellschaftskapitaenswitwenversicherung sails"),
        Sheet("Blanks", oddHeader="&L   leading blanks and  double   blanks    between     the words of      a long line   "),
        Sheet("BlanksRight", oddHeader="&R   leading blanks and  double   blanks    between     the words of      a long line   "),
        Sheet("Breaks", oddHeader="&C" + QUICK[:50] + "\nsecond line\n\n" + QUICK[:60]),
        Sheet("Hyphens", oddHeader="&Lnorth-north-west-by-north/south-south-east-by-east,west;or.any:other(way)of-the/compass"),
        Sheet("Sizes", oddHeader="&LThe small line &20goes on big and &8then very small again until it &14ends in the middle of the page"),
        Sheet("Styles", oddHeader="&LThe &Bquick brown fox jum&Bps over the &Ulazy dog and runs into the&U wood before &Ithe sun goes&I down"),
        Sheet("Chinese", oddHeader="&L" + "春眠不觉晓，处处闻啼鸟。夜来风雨声，花落知多少。" * 2),
        Sheet("Half", scale=50, oddHeader="&L" + QUICK + " " + QUICK), Sheet("HalfWhole", scale=50, scaleWithDoc=0, oddHeader="&L" + QUICK),
        Sheet("Double", scale=200, oddHeader="&L" + QUICK[:60]), Sheet("Unaligned", left=100, right=250, alignWithMargins=0, oddHeader="&L" + QUICK + " " + QUICK),
        Sheet("UnalignedRight", left=100, right=250, alignWithMargins=0, oddHeader="&R" + QUICK + " " + QUICK),
        Sheet("UnalignedCentre", left=100, right=250, alignWithMargins=0, oddHeader="&Cshort"),
        Sheet("RightToLeft", rtl=True, oddHeader="&L" + QUICK + "&Rright"), Sheet("Narrow", area=20.0, oddHeader="&LThe quick brown fox"),
        Sheet("Tiny", area=3.0, oddHeader="&LThe fox"),
        *[Sheet("Fit%s%d" % ("Less" if d < 0 else "More", abs(d)), area=25 * 5.5752 + 4 * 2.486 + d / 4,
                oddHeader="&L" + "00000 " * 4 + "00000&C&8" + str(d)) for d in (-12, -8, -4, -2, -1, 0, 1, 2, 4, 8, 12)],
        *[Sheet("Pair%s%d" % ("Less" if d < 0 else "More", abs(d)), area=30 * 5.5752 + 2.486 + d / 4,
                oddHeader="&L" + "0" * 20 + " " + "0" * 10) for d in (-12, -8, -4, -2, -1, 0, 1, 2, 4, 8, 12)]],
    # One long word with a sign in the middle, on a line that holds all of it but the last three letters.
    "breaks": [
        *[Sheet("Letters%d" % n, area=127.0, oddHeader="&L" + "n" * 12 + sign + "n" * 12) for n, sign in enumerate(SIGNS)],
        *[Sheet("Digits%d" % n, area=124.0, oddHeader="&L" + "0" * 12 + sign + "0" * 12) for n, sign in enumerate("-/,.:")],
        Sheet("Dashes", area=127.0, oddHeader="&L" + "n" * 10 + " - " + "n" * 10 + "--" + "n" * 10),
        Sheet("Hanging", area=114.0, oddHeader="&L" + "0" * 20 + " " + "0" * 10), Sheet("HangingMany", area=114.0, oddHeader="&L" + "0" * 20 + " " * 12 + "0" * 10),
        Sheet("Chinese", area=56.0, oddHeader="&L春眠不觉晓，处处闻啼（鸟）夜来"),
        Sheet("ChineseWords", area=70.0, oddHeader="&L春眠abc def不觉abcdefgh处处"),
        Sheet("TurnedBack", area=400.0, oddHeader="&L&Bbold&B&Cplain&R&K000000black&K000000", oddFooter="&L&B&Bplain&C&KFF0000red&K000000&Rplain &8"),
        Sheet("Trailing", oddHeader="&Lleft   &C  middle   &Rright   "), Sheet("TrailingLines", oddHeader="&Rright   \nand below   &C  x  \n  y  "),
        Sheet("HangingRight", area=114.0, oddHeader="&R" + "0" * 20 + " " * 12 + "0" * 10),
        Sheet("HangingCentre", area=114.0, oddHeader="&C" + "0" * 20 + " " * 12 + "0" * 10),
        Sheet("TrailingBold", oddHeader="&R&Bbold&B text   &Cplain &Bbold   &Lx"), Sheet("Kept", keep=True, oddHeader="&Rright   "),
        Sheet("KeptLead", keep=True, oddHeader="   lead   "), Sheet("Lead", oddHeader="   lead   "),
        Sheet("UnalignedLandscape", landscape=True, area=700.0, alignWithMargins=0, oddHeader="&LL&CC&RR"),
        Sheet("UnalignedNarrow", area=590.0, alignWithMargins=0, scale=50, oddHeader="&LL&CC&RR", oddFooter="&LL&CC&RR")],
    # Two lines and one line of each font: how high a line is, and where its baseline lies.
    "fonts": [Sheet("Font%d" % n, area=400.0, oddHeader=text, oddFooter=text) for n, text in enumerate(
        '&L&"%s,%s"&%dFirst line\nsecond&R&"%s,%s"&%dplain' % (f, style, size, f, style, size) for f, style, size in [
            ("Arial", "Regular", 8), ("Arial", "Bold", 10), ("Arial", "Regular", 14), ("Calibri", "Bold", 9), ("Calibri", "Regular", 24),
            ("Aptos Narrow", "Regular", 11), ("Cambria", "Bold", 16), ("Times New Roman", "Regular", 10), ("Verdana", "Regular", 8),
            ("Segoe UI", "Regular", 9), ("Segoe UI", "Bold", 14), ("Tahoma", "Regular", 10), ("Consolas", "Regular", 11), ("Georgia", "Italic", 12)])]
    + [Sheet("Tables%d" % n, area=400.0, oddHeader="".join(
        '&%s&"%s"&%dFirst\nsecond' % (side, font, size) for side, size in zip("LCR", sizes)))
       for n, (font, sizes) in enumerate((font, sizes) for font in (
           "Arial,Regular", "Arial,Bold", "Times New Roman,Regular", "Times New Roman,Bold", "Arial Narrow,Regular", "Book Antiqua,Regular")
           for sizes in ((8, 9, 10), (11, 12, 13), (14, 16, 20)))]
    + [Sheet("Raised", area=400.0, oddHeader="&Lbase&Xup&X base\nsecond&Rbase&Ydown&Y base\nsecond")],
    "pictures": [
        Sheet("Six", shapes=shapes(*ALL), oddHeader="&L&G&C&G&R&G", oddFooter="&L&G&C&G&R&G"),
        Sheet("InText", area=400.0, shapes=shapes(*ALL), oddHeader="&L&G after&Cbefore &G&Rmid &G mid", oddFooter="&L&G after&Cbefore &G&Rmid &G mid"),
        Sheet("InLines", area=400.0, shapes=shapes(*ALL), oddHeader="&L&G\nbelow&Cabove\n&G&Rtop\n&G\nend", oddFooter="&L&G\nbelow&Cabove\n&G&Rtop\n&G\nend"),
        Sheet("InBig", area=400.0, shapes=shapes(*ALL), oddHeader="&L&36Big &G&C&6small &G&R&G&36", oddFooter="&L&36Big &G&C&6small &G&R&G&36"),
        Sheet("Beside", area=400.0, shapes=shapes("CH"), oddHeader="&Lplain&C&G&Rplain"),
        Sheet("Half", scale=50, shapes=shapes(*ALL), oddHeader="&L&G&C&G&R&G", oddFooter="&L&G&C&G&R&G"),
        Sheet("HalfWhole", scale=50, scaleWithDoc=0, shapes=shapes(*ALL), oddHeader="&L&G&C&G&R&G", oddFooter="&L&G&C&G&R&G"),
        Sheet("Double", scale=200, shapes=shapes(*ALL), oddHeader="&L&G&C&G&R&G", oddFooter="&L&G&C&G&R&G"),
        Sheet("NoPart", shapes=shapes(*ALL), part=False, oddHeader="&Lthere &G text"),
        Sheet("NoShape", shapes=shapes("RH"), oddHeader="&Lthere &G text&R&G"),
        Sheet("NoCode", shapes=shapes(*ALL), oddHeader="&Lonly text"),
        Sheet("NoPicture", shapes=shapes("LH", picture=None), oddHeader="&Lthere &G text"),
        Sheet("NoTarget", shapes=shapes("LH", picture="77"), oddHeader="&Lthere &G text"),
        Sheet("Twice", area=400.0, shapes=shapes("LH"), oddHeader="&Lone &G two &G three"),
        Sheet("Wide", shapes=shapes("LH", "CH", "RH", style="width:300pt;height:30pt"), oddHeader="&L&G&C&G&R&G"),
        Sheet("Glued", shapes=shapes("LH", "RF", style="width:150pt;height:30pt"), oddHeader="&L&GCompanyname and more", oddFooter="&RCompanyname&G"),
        Sheet("WideText", shapes=shapes("LH", style="width:150pt;height:30pt"), oddHeader="&LSome words before &G and some behind it"),
        Sheet("Cut", shapes=shapes("LH", data=' cropleft="16384f" cropbottom="21845f"'), oddHeader="&L&G"),
        Sheet("CutTop", shapes=shapes("LH", data=' croptop=".25" cropright="13107f"'), oddHeader="&L&G"),
        Sheet("Grown", shapes=shapes("LH", data=' cropleft="-16384f" croptop="-16384f"'), oddHeader="&L&G"),
        Sheet("Grey", shapes=shapes("LH", data=' grayscale="t"', picture="2"), oddHeader="&L&G"),
        Sheet("TwoLevels", shapes=shapes("LH", data=' grayscale="t" bilevel="t"', picture="2"), oddHeader="&L&G"),
        Sheet("Washout", shapes=shapes("LH", data=' gain="19661f" blacklevel="22938f"', picture="2"), oddHeader="&L&G"),
        Sheet("Contrast", shapes=shapes("LH", data=' gain="109227f"', picture="2"), oddHeader="&L&G"),
        Sheet("Bright", shapes=shapes("LH", data=' blacklevel="6554f"', picture="2"), oddHeader="&L&G"),
        Sheet("Key", shapes=shapes("LH", data=' chromakey="#dc2828"'), oddHeader="&L&G"),
        Sheet("Units", shapes={"LH": ("width:1in;height:.5in", "", "1", ""), "CH": ("width:96px;height:48px", "", "1", ""),
                               "RH": ("width:2cm;height:10mm", "", "1", "")}, oddHeader="&L&G&C&G&R&G"),
        Sheet("NoUnit", shapes={"LH": ("width:60;height:30", "", "1", ""), "CH": ("width:60pt", "", "1", ""), "RH": ("height:30pt", "", "1", "")},
              oddHeader="&L&G&C&G&R&G"),
        Sheet("NoSize", shapes={"LH": ("left:0", "", "1", ""), "RH": ("width:0;height:30pt", "", "1", "")}, oddHeader="&L&G&R&G"),
        Sheet("Huge", shapes=shapes("LH", style="width:20000pt;height:30pt"), oddHeader="&L&G"),
        Sheet("Turned", shapes=shapes("LH", style=SIZE + ";rotation:90"), oddHeader="&L&G"),
        Sheet("Outline", shapes=shapes("LH", shape=' stroked="t" strokecolor="#ff00ff" strokeweight="3pt"'), oddHeader="&L&G"),
        Sheet("Invisible", shapes=shapes("LH", style=SIZE + ";visibility:hidden"), oddHeader="&L&G"),
        Sheet("OtherCase", shapes=shapes("lh", "ch"), oddHeader="&L&G&C&g"),
        Sheet("Unaligned", left=100, right=250, alignWithMargins=0, shapes=shapes(*ALL), oddHeader="&L&G&C&G&R&G"),
        Sheet("RightToLeft", rtl=True, shapes=shapes("LH", "RF"), oddHeader="&L&G", oddFooter="&R&G"),
        Sheet("ChartSheet", chart=True, shapes=shapes("LH"), oddHeader="&L&G&Cchart sheet")],
    "picture-variants": [
        Sheet("One", 4, shapes=shapes("LHFIRST", "CHEVEN", "RH"), differentFirst=1, differentOddEven=1, firstHeader="&L&Gfirst",
              evenHeader="&C&Geven", oddHeader="&R&Godd"),
        Sheet("Two", 3, shapes=shapes("LH"), differentOddEven=1, evenHeader="&L&Geven", oddHeader="&L&Godd")],
    "escapes": [
        Sheet("Label", area=400.0, oddHeader='&C&"Calibri"&10&K000000 Internal use&1#_x000D_', oddFooter='&L_x000D_&1#&"Calibri"&10&K000000 Internal use'),
        Sheet("Letters", area=400.0, oddHeader="&La_x0041_b&Rsmall _x000d_ letters", oddFooter="&Lfoot_x0026_Rright&C8/12_x005F_x000D_"),
        Sheet("Breaks", area=400.0, oddHeader="&Lone_x000D__x000A_two&Cone_x000A_two&Rone_x000D_two"),
        Sheet("None", area=400.0, oddHeader="&L_x000D no&C_x00D_ no&R_X000D_ no")],
    "order": [
        reaching("Whole"), reaching("Half", 76, scale=50), reaching("HalfWhole", 76, scale=50, scaleWithDoc=0), reaching("TwoPages", 60),
        reaching("RightToLeft", rtl=True), Sheet("ChartSheet", area=400.0, chart=True, shapes=shapes("CH", "CF", style="width:200pt;height:250pt"),
                                                 oddHeader="&Lheader&C&G", oddFooter="&Lfooter&C&G")],
}

# The workbook of spec/fixtures/LAY/hf-letterhead: every rule once, in one print.
LETTERHEAD = [
    Sheet("Letter", 2, area=400.0, shapes=shapes("LHFIRST", "RF"), differentFirst=1,
          firstHeader='&L&G&C&"-,Bold"&14&K04-024Letterhead && co&R&8&K05+039Page &P of &N', oddHeader="&R&8&K05+039Page &P of &N",
          oddFooter="&Lfoot&R&G"),
    Sheet("Offer", 3, number=10, differentFirst=1, differentOddEven=1, firstHeader="&Cfirst of its sheet", oddHeader="&Codd &P",
          evenHeader="&Ceven &P"),
    Sheet("Hidden", state="hidden", oddHeader="&Chidden"),
    Sheet("Nothing", 0, oddHeader="&Cno page"),
    Sheet("Long", area=150.0, oddHeader="&LThe quick brown fox jumps over the lazy dog and runs into the wood",
          oddFooter="&Rone twelve-month long-distance agreement\nDonaudampfschifffahrtsgesellschaft"),
    Sheet("Codes", area=400.0, oddHeader="&L&K04-024&Bdark&B &K07+080light&C&KFF0000red&K12-050 first&R&K1C344Ahex",
          oddFooter="&L&Bbold&B&Cplain&R&14big\n&8small"),
    Sheet("Half", scale=50, area=300.0, shapes=shapes("LH", "CF"), oddHeader="&L&G\nbelow the picture&Rplain", oddFooter="&Cbefore &G after"),
    Sheet("Unaligned", left=100.0, right=250.0, alignWithMargins=0, oddHeader="&LL&CC&RR"),
    Sheet("NoPicture", oddHeader="&Lthere &G text"),
    reaching("Under")]

# The fixtures that hold Excel's answer, and how far from the edge of the paper a header or footer may stand in each.
FIXTURES = {"hf-letterhead": 144.0, "hf-variants": 54.0, "hf-align-margins": 54.0}
STORE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "spec", "fixtures", "LAY")

# A second print of a workbook: the sheets that are chosen, or the first and the last page.
EXPORTS = {"variants": {"two-sheets": "Two,Six", "last-sheets": "Five,Six", "pages-5-9": "5-9"}, "first-number": {"second-sheet": "Two"}}

CHART = ('%s<c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart><c:plotArea><c:layout/><c:barChart>'
         '<c:barDir val="col"/><c:grouping val="clustered"/><c:ser><c:idx val="0"/><c:order val="0"/><c:val><c:numLit>'
         '<c:ptCount val="2"/><c:pt idx="0"><c:v>1</c:v></c:pt><c:pt idx="1"><c:v>2</c:v></c:pt></c:numLit></c:val></c:ser>'
         '<c:axId val="1"/><c:axId val="2"/></c:barChart><c:catAx><c:axId val="1"/><c:scaling/><c:axPos val="b"/><c:crossAx val="2"/></c:catAx>'
         '<c:valAx><c:axId val="2"/><c:scaling/><c:axPos val="l"/><c:crossAx val="1"/></c:valAx></c:plotArea></c:chart></c:chartSpace>') % HEAD
DRAWING = ('%s<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" '
           'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><xdr:absoluteAnchor><xdr:pos x="0" y="0"/>'
           '<xdr:ext cx="6000000" cy="4000000"/><xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="Chart 1"/>'
           '<xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic>'
           '<a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart xmlns:c="http://schemas.openxmlformats.org/'
           'drawingml/2006/chart" xmlns:r="%s" r:id="rId1"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/>'
           '</xdr:absoluteAnchor></xdr:wsDr>') % (HEAD, OFFICE)


BAR = ('%s<xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" '
       'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><xdr:absoluteAnchor><xdr:pos x="1524000" y="0"/>'
       '<xdr:ext cx="254000" cy="7112000"/><xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="2" name="Bar 1"/><xdr:cNvSpPr/></xdr:nvSpPr>'
       '<xdr:spPr><a:xfrm><a:off x="1524000" y="0"/><a:ext cx="254000" cy="7112000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>'
       '<a:solidFill><a:srgbClr val="7030A0"/></a:solidFill><a:ln><a:noFill/></a:ln></xdr:spPr></xdr:sp><xdr:clientData/>'
       '</xdr:absoluteAnchor></xdr:wsDr>') % HEAD


def relationships(rows):
    return '%s<Relationships xmlns="%srelationships">%s</Relationships>' % (HEAD, OPC, "".join(
        '<Relationship Id="%s" Type="%s/%s" Target="%s"/>' % (id_, OFFICE, kind, target) for id_, kind, target in rows))


def theme():
    def colour(slot, rgb):
        return '<a:%s><a:srgbClr val="%s"/></a:%s>' % (slot, rgb, slot)
    order = ["dk1", "lt1", "dk2", "lt2"] + SLOTS[4:]
    font = '<a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/>'
    fill = '<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>'
    line = '<a:ln w="6350"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>'
    return ('%s<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Probe"><a:themeElements>'
            '<a:clrScheme name="Probe">%s</a:clrScheme><a:fontScheme name="Probe"><a:majorFont>%s</a:majorFont><a:minorFont>%s</a:minorFont>'
            '</a:fontScheme><a:fmtScheme name="Probe"><a:fillStyleLst>%s</a:fillStyleLst><a:lnStyleLst>%s</a:lnStyleLst><a:effectStyleLst>%s'
            '</a:effectStyleLst><a:bgFillStyleLst>%s</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>') % (
        HEAD, "".join(colour(s, THEME[SLOTS.index(s)]) for s in order), font, font, fill * 3, line * 3,
        "<a:effectStyle><a:effectLst/></a:effectStyle>" * 3, fill * 3)


def parts_of(sheets):
    parts = {"xl/theme/theme1.xml": theme(), "xl/styles.xml": (
        '%s<styleSheet xmlns="%s"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>'
        '<fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>'
        '<fill><patternFill patternType="solid"><fgColor rgb="FFFFF2CC"/><bgColor indexed="64"/></patternFill></fill></fills>'
        '<borders count="2"><border/><border><left/><right/><top style="thin"><color rgb="FF000000"/></top>'
        '<bottom style="thin"><color rgb="FF000000"/></bottom><diagonal/></border></borders><cellStyleXfs count="1"><xf/></cellStyleXfs>'
        '<cellXfs count="2"><xf xfId="0"/><xf fontId="0" fillId="2" borderId="1" xfId="0" applyFill="1" applyBorder="1"/></cellXfs>'
        '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>') % (HEAD, MAIN)}
    types, workbook = [], []
    for n, s in enumerate(sheets, 1):
        kind = "chartsheet" if s.chart else "worksheet"
        part = "xl/%ss/sheet%d.xml" % (kind, n)
        parts[part] = s.xml()
        types.append((part, SHEETML + kind + "+xml"))
        workbook.append(("rId%d" % n, kind, part[3:]))
        rows = []
        if s.shapes is not None and s.part:
            rows.append(("rId1", "vmlDrawing", "../drawings/vmlDrawing%d.vml" % n))
            parts["xl/drawings/vmlDrawing%d.vml" % n] = s.vml()
            parts["xl/drawings/_rels/vmlDrawing%d.vml.rels" % n] = relationships(
                [("rId%d" % (m + 1), "image", "../media/" + name) for m, name in enumerate(MEDIA)])
        if s.cells:
            rows.append(("rId9", "drawing", "../drawings/drawing%d.xml" % n))
            parts["xl/drawings/drawing%d.xml" % n] = BAR
            types.append(("xl/drawings/drawing%d.xml" % n, "application/vnd.openxmlformats-officedocument.drawing+xml"))
        if s.chart:
            rows.append(("rId9", "drawing", "../drawings/drawing%d.xml" % n))
            parts["xl/drawings/drawing%d.xml" % n], parts["xl/charts/chart%d.xml" % n] = DRAWING, CHART
            parts["xl/drawings/_rels/drawing%d.xml.rels" % n] = relationships([("rId1", "chart", "../charts/chart%d.xml" % n)])
            types.append(("xl/drawings/drawing%d.xml" % n, "application/vnd.openxmlformats-officedocument.drawing+xml"))
            types.append(("xl/charts/chart%d.xml" % n, "application/vnd.openxmlformats-officedocument.drawingml.chart+xml"))
        if rows:
            parts["xl/%ss/_rels/sheet%d.xml.rels" % (kind, n)] = relationships(rows)
    if any(s.shapes for s in sheets):
        parts.update(("xl/media/" + name, data) for name, data in MEDIA.items())
    workbook += [("rIdStyles", "styles", "styles.xml"), ("rIdTheme", "theme", "theme/theme1.xml")]
    types += [("xl/workbook.xml", SHEETML + "sheet.main+xml"), ("xl/styles.xml", SHEETML + "styles+xml"),
              ("xl/theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml")]
    parts["xl/workbook.xml"] = '%s<workbook xmlns="%s" xmlns:r="%s"><sheets>%s</sheets></workbook>' % (HEAD, MAIN, OFFICE, "".join(
        '<sheet name="%s" sheetId="%d"%s r:id="rId%d"/>' % (s.name, n, ' state="%s"' % s.state if s.state else "", n)
        for n, s in enumerate(sheets, 1)))
    parts["xl/_rels/workbook.xml.rels"] = relationships(workbook)
    parts["_rels/.rels"] = relationships([("rId1", "officeDocument", "xl/workbook.xml")])
    parts["[Content_Types].xml"] = (
        '%s<Types xmlns="%scontent-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/>'
        '<Default Extension="vml" ContentType="application/vnd.openxmlformats-officedocument.vmlDrawing"/>%s</Types>') % (
        HEAD, OPC, "".join('<Override PartName="/%s" ContentType="%s"/>' % t for t in types))
    return parts


def write(path, sheets):
    with zipfile.ZipFile(path, "w") as target:
        for part, data in parts_of(sheets).items():
            # One date for every part, so that the same sheets are the same file.
            target.writestr(zipfile.ZipInfo(part, (2000, 1, 1, 0, 0, 0)), data)


def author(directory):
    os.makedirs(directory, exist_ok=True)
    for name, sheets in WORKBOOKS.items():
        write(os.path.join(directory, name + ".xlsx"), sheets)


def fixtures(directory):
    os.makedirs(directory, exist_ok=True)
    os.makedirs(os.path.join(STORE, "hf-letterhead"), exist_ok=True)
    write(os.path.join(STORE, "hf-letterhead", "input.xlsx"), LETTERHEAD)
    for name in FIXTURES:
        shutil.copyfile(os.path.join(STORE, name, "input.xlsx"), os.path.join(directory, name + ".xlsx"))


EXPORT = r"""
$ErrorActionPreference = 'Stop'
Add-Type -Namespace Fs03 -Name Win -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint process);
'@
$excel = New-Object -ComObject Excel.Application
$own = [uint32]0
[void][Fs03.Win]::GetWindowThreadProcessId([IntPtr]$excel.Hwnd, [ref]$own)
$map = $null
try {
    $excel.Visible = $false; $excel.DisplayAlerts = $false; $excel.AskToUpdateLinks = $false
    $excel.AutomationSecurity = 3
    $map = $excel.MapPaperSize; $excel.MapPaperSize = $false
    "Excel $($excel.Version).$($excel.Build), pid $own"
    foreach ($line in $env:PROBE_PRINTS -split '\|') {
        $file, $which, $what = $line -split '='
        $pdf = Join-Path $env:PROBE_DIR ($file + $(if ($which) { ".$which" } else { '' }) + '.pdf')
        try {
            $book = $excel.Workbooks.Open((Join-Path $env:PROBE_DIR "$file.xlsx"), 0, $true)
            if (-not $what) { $book.ExportAsFixedFormat(0, $pdf, 0, $true, $false) }
            elseif ($what -match '^(\d+)-(\d+)$') { $book.ExportAsFixedFormat(0, $pdf, 0, $true, $false, [int]$Matches[1], [int]$Matches[2]) }
            else {
                [void]$book.Sheets.Item([object[]]($what -split ',')).Select()
                $book.ActiveSheet.ExportAsFixedFormat(0, $pdf, 0, $true, $false)
            }
            "$($file) $($which): printed"
            $book.Close($false)
        } catch { "$($file) $($which): $_" }
    }
}
finally {
    if ($null -ne $map) { $excel.MapPaperSize = $map }
    $excel.Quit()
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($excel)
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    $p = Get-Process -Id $own -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -eq 'EXCEL' -and -not $p.WaitForExit(5000)) { Stop-Process -Id $own -Force -ErrorAction SilentlyContinue }
}
"""


def export(directory):
    """A new Excel for every workbook, so that one which it does not survive costs no other its pages."""
    failed = 0
    for name in sorted(f[:-5] for f in os.listdir(directory) if f.endswith(".xlsx")):
        prints = ["%s=%s=%s" % (name, which, what) for which, what in [("", "")] + list(EXPORTS.get(name, {}).items())]
        # Excel is ended by its own number: one that somebody else has open is never touched.
        done = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", EXPORT],
                              env=dict(os.environ, PROBE_DIR=os.path.abspath(directory), PROBE_PRINTS="|".join(prints)),
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace",
                              creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        print(done.stdout.strip(), flush=True)
        failed |= done.returncode
    return failed


def painted(page, band):
    """The order in which a page is painted. A cell, a path, and whatever stands between the two bands is the sheet's."""
    texts, order = {}, []
    for span in page.get_texttrace():
        texts.setdefault(span["seqno"], ("".join(chr(c[0]) for c in span["chars"]), span["chars"][0][2][1]))
    for n, (kind, box) in enumerate(page.get_bboxlog()):
        text, at = texts.get(n, ("", box[1] if box[1] < page.rect.height / 2 else box[3]))
        sheet = kind.endswith("path") or text.startswith("cell ") or band <= at <= page.rect.height - band
        name = "sheet" if sheet else "header" if at < page.rect.height / 2 else "footer"
        if order[-1:] != [name]:
            order.append(name)
    return order


def answers(directory):
    """Per page the texts [text, left, baseline, right, colour], the pictures [left, top, right, bottom], in points, and the order of painting."""
    import pymupdf
    for name, band in FIXTURES.items():
        pages = []
        for page in pymupdf.open(os.path.join(directory, name + ".pdf")):
            spans = [s for b in page.get_text("dict")["blocks"] for line in b.get("lines", ()) for s in line["spans"] if s["text"].strip()]
            pages.append({
                "texts": [[s["text"].strip(), round(s["bbox"][0], 2), round(s["origin"][1], 2), round(s["bbox"][2], 2), "%06X" % s["color"]]
                          for s in spans if not band < s["origin"][1] < page.rect.height - band and not s["text"].startswith("cell ")],
                "pictures": [[round(v, 2) for v in image["bbox"]] for image in page.get_image_info()],
                "order": painted(page, band)})
        with open(os.path.join(STORE, name, "excel.json"), "w", encoding="utf-8", newline="\n") as target:
            target.write('{"build":"%s","pages":[\n%s\n]}\n' % (
                BUILD, ",\n".join(json.dumps(p, ensure_ascii=False, separators=(",", ":")) for p in pages)))


def read(directory, wanted):
    import pymupdf
    for file in sorted(f for f in os.listdir(directory) if f.endswith(".pdf")):
        if wanted and file[:-4] not in wanted:
            continue
        for page in pymupdf.open(os.path.join(directory, file)):
            print("== %s, page %d" % (file[:-4], page.number + 1))
            for block in page.get_text("dict")["blocks"]:
                for line in block.get("lines", ()):
                    for s in line["spans"]:
                        print("text  %7.2f  %7.2f to %7.2f  %s %.2f #%06X  %r" % (
                            s["origin"][1], s["bbox"][0], s["bbox"][2], s["font"], s["size"], s["color"], s["text"]))
            for image in page.get_image_info():
                print("image %s  %d x %d" % (" ".join("%.2f" % v for v in image["bbox"]), image["width"], image["height"]))
            print("order " + ", ".join(painted(page, 144.0)))


if __name__ == "__main__":
    if len(sys.argv) < 3 or sys.argv[1] not in ("author", "export", "read", "fixtures", "answers"):
        sys.exit(__doc__)
    if sys.argv[1] == "read":
        sys.exit(read(sys.argv[2], sys.argv[3:]))
    sys.exit({"author": author, "export": export, "fixtures": fixtures, "answers": answers}[sys.argv[1]](sys.argv[2]))
