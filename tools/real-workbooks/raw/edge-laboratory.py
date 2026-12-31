"""A laboratory's export, as a program writes it and not Excel.

    python -I edge-laboratory.py <the folder with the hard workbooks>/edge-program-laboratory/input.xlsx
    python -I edge-laboratory.py out.xlsx strict     writes the same export in the strict form of the format

Days counted from 1904, dates as text, numbers with seventeen digits, formulas without their results, shared formulas,
colours in every notation the format has, white space and control characters that have to stay, a table, a drawing with
alternate content, and targets written from the root and from beside. The same bytes on every run; says the line for hard.json. The parts are written
down in the strict form and turned into the common one; Excel opens both and prints the same pages, so only one is kept.
"""
import hashlib, math, pathlib, re, struct, sys, zipfile, zlib
from xml.sax.saxutils import escape, quoteattr

P = "http://purl.oclc.org/ooxml/"
S, R, A, XDR, C = P + "spreadsheetml/main", P + "officeDocument/relationships", P + "drawingml/main", P + "drawingml/spreadsheetDrawing", P + "drawingml/chart"
MC = "http://schemas.openxmlformats.org/markup-compatibility/2006"
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'
state = 1904


def roll(low, high):
    global state
    state = (state * 1103515245 + 12345) % 2147483648
    return low + state * (high - low + 1) // 2147483648


# ---- styles: every look is asked for by name and gets its number when it is first used ----
fonts, fills, borders, formats, looks = [], [], [], [], []


def number(of, what):
    if what not in of:
        of.append(what)
    return of.index(what)


def font(size=10, name="Calibri", color='theme="1"', more=""):
    return f'<font>{more}<sz val="{size}"/><color {color}/><name val="{name}"/><family val="2"/></font>'


def solid(color):
    return f'<fill><patternFill patternType="solid"><fgColor {color}/><bgColor indexed="64"/></patternFill></fill>'


def sides(style, color, which=("start", "end", "top", "bottom")):
    # The strict form says start and end where the other one says left and right.
    parts = [f'<{s} style="{style}"><color {color}/></{s}>' if s in which else f"<{s}/>" for s in ("start", "end", "top", "bottom")]
    return "<border>" + "".join(parts) + "<diagonal/></border>"


NONE = "<border><start/><end/><top/><bottom/><diagonal/></border>"
number(fonts, font()); number(fills, '<fill><patternFill patternType="none"/></fill>'); number(fills, '<fill><patternFill patternType="gray125"/></fill>')
number(borders, NONE)


def look(f=None, fill=None, border=None, code=None, align=""):
    f, l, b = number(fonts, f or font()), number(fills, fill) if fill else 0, number(borders, border or NONE)
    n = 0 if code is None else code if isinstance(code, int) else 164 + number(formats, code)
    return number(looks, f'<xf numFmtId="{n}" fontId="{f}" fillId="{l}" borderId="{b}" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1"'
                  + (f' applyAlignment="1"><alignment {align}/></xf>' if align else "/>"))


look()
strings = []


def shared(xml):
    return number(strings, xml)


def text(at, words, s=0):
    return f'<c r="{at}" s="{s}" t="s"><v>{shared("<si><t xml:space=" + chr(34) + "preserve" + chr(34) + ">" + escape(words) + "</t></si>")}</v></c>'


def col(n):
    return (col((n - 1) // 26) if n > 26 else "") + chr(65 + (n - 1) % 26)


def rows(cells, more={}):
    """cells: {row: [xml of its cells, from left to right]}"""
    return "<sheetData>" + "".join(f'<row r="{r}"{more.get(r, "")}>' + "".join(cells[r]) + "</row>" for r in sorted(cells)) + "</sheetData>"


def sheet(body, views="", cols="", fmt='<sheetFormatPr defaultRowHeight="13.5" customHeight="1"/>', props="", extra=""):
    return HEAD + f'<worksheet xmlns="{S}" xmlns:r="{R}" xmlns:mc="{MC}"{extra}>{props}<sheetViews><sheetView workbookViewId="0"{views}</sheetViews>{fmt}{cols}{body}</worksheet>'


def widths(*all_):
    return "<cols>" + "".join(f'<col min="{n}" max="{n}" width="{w}" customWidth="1"/>' for n, w in enumerate(all_, 1)) + "</cols>"


grid = sides("hair", 'rgb="FF8A9BA8"')
box = sides("thin", 'theme="4" tint="-0.249977111117893"')
title = look(font(18, "Cambria", 'theme="4" tint="-0.499984740745262"', "<b/>"))
head = look(font(10, "Calibri", 'indexed="9"', "<b/>"), solid('rgb="FF1F4E5F"'), box, None, 'horizontal="center" vertical="center" wrapText="1"')
label = look(font(10, "Calibri", 'theme="1" tint="0.349986266670736"'), None, grid, None, 'horizontal="left" indent="1"')
plain = look(None, None, grid)
wrap = look(None, None, grid, None, 'vertical="top" wrapText="1"')

# ---- 1 Protocol ----
rich = shared('<si><r><rPr><b/><sz val="12"/><color rgb="FF9C2B2B"/><rFont val="Cambria"/><family val="1"/></rPr><t xml:space="preserve">Result: </t></r>'
              '<r><rPr><sz val="12"/><rFont val="Cambria"/></rPr><t xml:space="preserve">nitrate 48.7 mg NO</t></r><r><rPr><vertAlign val="subscript"/><sz val="12"/><rFont val="Cambria"/></rPr><t>3</t></r>'
              '<r><rPr><vertAlign val="superscript"/><sz val="12"/><rFont val="Cambria"/></rPr><t>−</t></r><r><rPr><i/><u val="double"/><sz val="12"/><rFont val="Cambria"/></rPr><t xml:space="preserve"> per litre, below the limit of 50</t></r></si>')
one = {1: [text("A1", "Protocol 1904/77: wells of the Aurach valley", title)], 2: [text("A2", "Written by the instrument's own program. Days count from 1 January 1904.", look(font(9, "Calibri", 'auto="1"', "<i/>")))]}
day = look(None, None, grid, "[$-809]dddd, d mmmm yyyy", 'horizontal="left"')
facts = [("Taken on", f'<c r="B4" s="{day}" t="d"><v>2026-02-28</v></c>'), ("Measured at", f'<c r="B5" s="{look(None, None, grid, "yyyy-mm-dd hh:mm:ss.000", "horizontal=" + chr(34) + "left" + chr(34))}" t="d"><v>2026-03-01T06:05:04.250</v></c>'),
         ("Day nought", f'<c r="B6" s="{day}"><v>0</v></c>'), ("Day before it", f'<c r="B7" s="{day}"><v>-1</v></c>'),
         ("Longest run", f'<c r="B8" s="{look(None, None, grid, "[h]:mm:ss", "horizontal=" + chr(34) + "left" + chr(34))}"><v>4.1666666666666661</v></c>'),
         ("Before midnight", f'<c r="B9" s="{look(None, None, grid, "[h]:mm", "horizontal=" + chr(34) + "left" + chr(34))}"><v>-0.25</v></c>'),
         ("Wells", f'<c r="B10" s="{look(None, None, grid, None, "horizontal=" + chr(34) + "left" + chr(34))}"><f>COUNTA(Readings!A5:A204)</f></c>'),
         ("Highest mean", f'<c r="B11" s="{look(None, None, grid, "0.000&quot; mg/l&quot;", "horizontal=" + chr(34) + "left" + chr(34))}"><f>MAX(Readings!F5:F204)</f></c>')]
for n, (words, cell) in enumerate(facts, 4):
    one[n] = [text(f"A{n}", words, label), cell] + [f'<c r="{c}{n}" s="{plain}"/>' for c in "CD"]
one[13] = [f'<c r="A13" s="{look(None, solid("rgb=" + chr(34) + "FFFFF4D6" + chr(34)), box, None, "vertical=" + chr(34) + "center" + chr(34) + " horizontal=" + chr(34) + "center" + chr(34) + " wrapText=" + chr(34) + "1" + chr(34))}" t="s"><v>{rich}</v></c>'] + [f'<c r="{c}13" s="{look(None, None, box)}"/>' for c in "BCDEFGH"]
one[15] = [text("A15", "Sheets of this protocol", head)] + [f'<c r="{c}15" s="{head}"/>' for c in "BCD"]
for n, (name, what) in enumerate([("Readings", "200 wells, three runs each, with mean and deviation"), ("Colours", "every way to name a colour"), ("Signs", "white space and signs that have to stay"), ("Numbers", "how wide a number is, and how narrow a column")], 16):
    link = look(font(10, "Calibri", 'theme="10"', "<u/>"), None, grid)
    one[n] = [text(f"A{n}", name, link), text(f"B{n}", what, plain)] + [f'<c r="{c}{n}" s="{plain}"/>' for c in "CD"]
protocol = sheet(
    rows(one, {1: ' ht="30" customHeight="1"', 13: ' ht="40" customHeight="1"'})
    + '<mergeCells count="14">' + "".join(f'<mergeCell ref="B{n}:D{n}"/>' for n in list(range(4, 12)) + [16, 17, 18, 19]) + '<mergeCell ref="A13:H13"/><mergeCell ref="A15:D15"/></mergeCells>'
    + '<hyperlinks>' + "".join(f'<hyperlink ref="A{n}" location="{name}!A1" display="{name}"/>' for n, name in enumerate(("Readings", "Colours", "Signs", "Numbers"), 16)) + "</hyperlinks>"
    + '<printOptions horizontalCentered="1"/><pageMargins left="0.6" right="0.6" top="0.9" bottom="0.8" header="0.4" footer="0.4"/><pageSetup paperSize="9" orientation="portrait" fitToHeight="1"/>'
    '<headerFooter differentFirst="1"><oddHeader>&amp;Lnot printed</oddHeader><firstHeader>&amp;L&amp;"Cambria,Bold"&amp;11&amp;K1F4E5FHydrological Laboratory&amp;R&amp;8Protocol 1904/77</firstHeader><firstFooter>&amp;C&amp;P / &amp;N</firstFooter></headerFooter>'
    '<drawing r:id="rId7"/>', views=' showGridLines="0" tabSelected="1"/>', cols=widths(18, 14, 14, 14, 12, 12, 12, 12), props='<sheetPr><tabColor rgb="FF1F4E5F"/><pageSetUpPr fitToPage="1"/></sheetPr>')

# ---- 2 Readings: a table, shared formulas, half of the results missing ----
digits = look(None, None, grid, "0.0000"); general = look(None, None, grid, 0)
two = {1: [text("A1", "Nitrate in mg/l, three runs", title)], 2: [text("A2", "Limit"), f'<c r="B2" s="{digits}"><v>50</v></c>', text("D2", "Names of columns come from the table; every second mean came without its result."),]}
two[4] = [text(f"{col(n)}4", w, head) for n, w in enumerate(("Well", "Drawn", "Run 1", "Run 2", "Run 3", "Mean", "Of the limit", "Deviation", "Verdict"), 1)]
when = look(None, None, grid, "dd/mm/yy hh:mm", 'horizontal="center"')
for r in range(5, 205):
    base = roll(200, 6100) / 100 + 1 / 3
    runs = [base + roll(-90, 90) / 97 for _ in range(3)]
    if r == 31: runs = [4.9406564584124654e-324, 1.7976931348623157e308, -1.5]
    if r == 57: runs = [0.0, -0.0, 0.0]
    cells = [f'<c r="A{r}" s="{plain}" t="inlineStr"><is><t>W-{r - 4:03}{" (dry)" if r % 41 == 0 else ""}</t></is></c>', f'<c r="B{r}" s="{when}" t="d"><v>2026-02-{r % 28 + 1:02}T{r % 24:02}:{r * 7 % 60:02}:00Z</v></c>'.replace("Z<", "<")]
    for n, v in enumerate(runs, 3):
        if r % 41 == 0: cells.append(f'<c r="{col(n)}{r}" s="{digits}" t="e"><v>#N/A</v></c>')
        elif r % 23 == n: cells.append(f'<c r="{col(n)}{r}" s="{digits}"/>')
        elif r % 29 == n: cells.append(f'<c r="{col(n)}{r}" s="{digits}" t="str"><v>&lt; 0.5</v></c>')
        else: cells.append(f'<c r="{col(n)}{r}" s="{digits if r % 10 else general}"><v>{v!r}</v></c>')
    known = [v for n, v in enumerate(runs, 3) if r % 23 != n and r % 29 != n]
    fine = r % 2 and r % 41 and r not in (31, 57)
    mean = math.fsum(known) / len(known)
    cells.append(f'<c r="F{r}" s="{digits}"><f' + (' t="shared" ref="F5:F204" si="0">AVERAGE(C5:E5)</f>' if r == 5 else ' t="shared" si="0"/>') + (f"<v>{mean!r}</v>" if fine else "") + "</c>")
    share = look(None, None, grid, "0.0%")
    cells.append(f'<c r="G{r}" s="{share}"><f' + (' t="shared" ref="G5:G204" si="1">F5/$B$2</f>' if r == 5 else ' t="shared" si="1"/>') + (f"<v>{mean / 50!r}</v>" if fine else "") + "</c>")
    cells.append(f'<c r="H{r}" s="{digits}"><f>IFERROR(STDEV(C{r}:E{r}),"")</f></c>')
    cells.append(f'<c r="I{r}" s="{plain}" t="str"><f>IF(ISERROR(F{r}),"no water",IF(G{r}&gt;1,"above the limit",IF(G{r}&gt;0.8,"near","")))</f></c>')
    two[r] = cells
two[205] = [text("A205", "All wells", head)] + [f'<c r="{c}205" s="{head}"/>' for c in "BCDE"] + [f'<c r="F205" s="{look(font(10, "Calibri", "theme=" + chr(34) + "1" + chr(34), "<b/>"), None, sides("double", "auto=" + chr(34) + "1" + chr(34), ("top", "bottom")), "0.0000")}"><f>AGGREGATE(1,6,F5:F30,F32:F204)</f></c>']
bar = ('<conditionalFormatting sqref="G5:G204"><cfRule type="dataBar" priority="4"><dataBar minLength="0" maxLength="100"><cfvo type="num" val="0"/><cfvo type="num" val="1.25"/><color rgb="FF7FB7BE"/></dataBar></cfRule></conditionalFormatting>')
readings = sheet(
    rows(two, {1: ' ht="26" customHeight="1"', 4: ' ht="30" customHeight="1"'})
    + '<conditionalFormatting sqref="I5:I204"><cfRule type="cellIs" dxfId="0" priority="1" operator="equal"><formula>"above the limit"</formula></cfRule><cfRule type="beginsWith" dxfId="1" priority="2" operator="beginsWith" text="near"><formula>LEFT(I5,4)="near"</formula></cfRule></conditionalFormatting>'
    '<conditionalFormatting sqref="C5:E204"><cfRule type="expression" dxfId="2" priority="3" stopIfTrue="1"><formula>ISTEXT(C5)</formula></cfRule><cfRule type="containsErrors" dxfId="3" priority="5"><formula>ISERROR(C5)</formula></cfRule></conditionalFormatting>' + bar
    + '<pageMargins left="0.5" right="0.5" top="0.8" bottom="0.8" header="0.4" footer="0.4"/><pageSetup paperSize="9" scale="92" orientation="portrait" pageOrder="overThenDown"/>'
    '<headerFooter differentOddEven="1"><oddHeader>&amp;R&amp;A</oddHeader><oddFooter>&amp;R&amp;P</oddFooter><evenHeader>&amp;L&amp;A</evenHeader><evenFooter>&amp;L&amp;P</evenFooter></headerFooter>'
    '<rowBreaks count="1" manualBreakCount="1"><brk id="104" min="0" max="16383" man="1"/></rowBreaks><tableParts count="1"><tablePart r:id="rId1"/></tableParts>',
    views='><pane ySplit="4" topLeftCell="A5" activePane="bottomLeft" state="frozen"/><selection pane="bottomLeft" activeCell="A5" sqref="A5"/></sheetView>', cols=widths(13, 15, 11, 11, 11, 11, 13, 11, 15))
table = HEAD + f'<table xmlns="{S}" id="1" name="Wells" displayName="Wells" ref="A4:I204" totalsRowShown="0"><autoFilter ref="A4:I204"/><tableColumns count="9">' + "".join(
    f'<tableColumn id="{n}" name="{w}"/>' for n, w in enumerate(("Well", "Drawn", "Run 1", "Run 2", "Run 3", "Mean", "Of the limit", "Deviation", "Verdict"), 1)) + '</tableColumns><tableStyleInfo name="TableStyleLight11" showFirstColumn="1" showLastColumn="0" showRowStripes="1" showColumnStripes="0"/></table>'

# ---- 3 Colours ----
three = {1: [text("A1", "Every way to name a colour", title)]}
small = font(8, "Arial")
tints = (-0.9, -0.499984740745262, -0.249977111117893, 0, 0.3999755851924192, 0.7999816888943144, 0.999)
three[3] = [text("A3", "Theme and tint", head)] + [text(f"{col(n)}3", f"{t:+.2f}", head) for n, t in enumerate(tints, 2)]
for t in range(12):
    three[4 + t] = [text(f"A{4 + t}", f"theme {t}", label)] + [text(f"{col(n)}{4 + t}", "Ag 7", look(font(9, "Arial", f'theme="{1 if tint > 0.3 else 0}"'), solid(f'theme="{t}" tint="{tint}"'), sides("thin", f'theme="{t}" tint="-0.5"'))) for n, tint in enumerate(tints, 2)]
three[17] = [text("A17", "By number", head)] + [f'<c r="{col(n)}17" s="{head}"/>' for n in range(2, 9)]
for r in range(9):
    three[18 + r] = [text(f"{col(c + 1)}{18 + r}", f"{r * 8 + c}", look(font(8, "Arial", 'indexed="9"' if (r * 8 + c) in (0, 8, 16, 18, 32, 54, 56, 58, 59, 60, 61, 62, 63) else 'indexed="8"'), solid(f'indexed="{r * 8 + c}"'), sides("dotted", 'indexed="64"'))) for c in range(8) if r * 8 + c < 66]
three[28] = [text("A28", "By its parts", head)] + [f'<c r="{col(n)}28" s="{head}"/>' for n in range(2, 9)]
for r, group in enumerate((("FF008B8B", "00008B8B", "80008B8B", "ff008b8b"), ("FFFFFFFF", "FF000000", "00000000", "FFFFFF00")), 29):
    three[r] = [text(f"{col(c * 2 + 1)}{r}", g, look(font(9, "Courier New", 'rgb="FFB03A2E"'), solid(f'rgb="{g}"'), sides("medium", f'rgb="{g}"'))) for c, g in enumerate(group)]
patterns = ("darkGray", "mediumGray", "lightGray", "gray0625", "darkHorizontal", "darkVertical", "darkDown", "darkUp", "darkGrid", "darkTrellis", "lightHorizontal", "lightVertical", "lightDown", "lightUp", "lightGrid", "lightTrellis")
three[32] = [text("A32", "Pattern of two", head)] + [f'<c r="{col(n)}32" s="{head}"/>' for n in range(2, 9)]
for n, p in enumerate(patterns):
    r = 33 + n // 8
    three.setdefault(r, []).append(text(f"{col(n % 8 + 1)}{r}", p, look(small, f'<fill><patternFill patternType="{p}"><fgColor theme="{4 + n % 6}"/><bgColor {"rgb=" + chr(34) + "FFFDF6E3" + chr(34) if n % 3 else "indexed=" + chr(34) + "65" + chr(34)}/></patternFill></fill>', None, None, 'horizontal="center" vertical="center"')))
three[36] = [text("A36", "From one to another", head)] + [f'<c r="{col(n)}36" s="{head}"/>' for n in range(2, 9)]
stops = '<stop position="0"><color rgb="FF1F4E5F"/></stop><stop position="0.35"><color theme="5" tint="0.4"/></stop><stop position="1"><color indexed="13"/></stop>'
kinds = ('type="linear" degree="0"', 'type="linear" degree="90"', 'type="linear" degree="45"', 'type="linear" degree="225"', 'type="path" left="0.5" right="0.5" top="0.5" bottom="0.5"', 'type="path"', 'type="path" left="1" right="1" top="0" bottom="0"', 'type="path" left="0.2" right="0.2" top="0.8" bottom="0.8"')
three[37] = [text(f"{col(n)}37", str(n), look(font(11, "Arial", 'rgb="FFFFFFFF"', "<b/>"), f"<fill><gradientFill {k}>{stops}</gradientFill></fill>", box, None, 'horizontal="center" vertical="center"')) for n, k in enumerate(kinds, 1)]
three[39] = [text("A39", "Line", head)] + [f'<c r="{col(n)}39" s="{head}"/>' for n in range(2, 9)]
lines = ("thin", "medium", "thick", "double", "hair", "dotted", "dashed", "mediumDashed", "dashDot", "mediumDashDot", "dashDotDot", "mediumDashDotDot", "slantDashDot")
for n, k in enumerate(lines):
    r = 41 + n // 4 * 2
    three.setdefault(r, []).append(text(f"{col(n % 4 * 2 + 1)}{r}", k, look(small, None, sides(k, f'theme="{4 + n % 6}"') if n % 2 else sides(k, 'auto="1"'))))
diagonal = '<border diagonalUp="1" diagonalDown="1"><start/><end/><top/><bottom/><diagonal style="double"><color rgb="FFC0392B"/></diagonal></border>'
three[47].append(text("C47", "crossed out", look(small, None, diagonal)))
colours = sheet(rows(three, {1: ' ht="26" customHeight="1"', 33: ' ht="28" customHeight="1"', 34: ' ht="28" customHeight="1"', 37: ' ht="44" customHeight="1"', **{r: ' ht="18" customHeight="1"' for r in (41, 43, 45, 47)}})
                + '<printOptions headings="1" gridLines="1"/><pageMargins left="0.7" right="0.7" top="0.75" bottom="0.75" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="portrait"/>', views='/>', cols=widths(15, *[10.5] * 7))

# ---- 4 Signs ----
keep = 'xml:space="preserve"'
signs = [
    ("Three spaces before", f"<t {keep}>   here</t>"), ("Three spaces before, not kept", "<t>   here</t>"), ("Five in the middle", f"<t {keep}>left     right</t>"), ("Spaces behind, then an end", f"<t {keep}>end     </t>"),
    ("Only spaces", f"<t {keep}>      </t>"), ("Nothing at all", "<t/>"), ("A tab", f"<t {keep}>one\ttwo</t>"), ("A tab by its number", f"<t {keep}>one_x0009_two</t>"), ("Two lines", f"<t {keep}>upper\nlower</t>"),
    ("Two lines, as Windows ends them", f"<t {keep}>upper_x000D_\nlower</t>"), ("Return alone", f"<t {keep}>upper_x000D_lower</t>"), ("A bell and an escape", f"<t {keep}>ring_x0007_, leave_x001B_.</t>"),
    ("The escape itself", "<t>_x005F_x0041_ stays as it is written</t>"), ("Not an escape", "<t>_x41_ and _xZZZZ_ and x0041_</t>"), ("An A by its number", "<t>_x0041__x0042_</t>"), ("No-break space, thin space", "<t>12\u00a0345\u2009678</t>"),
    ("Soft hyphen in a narrow cell", "<t>Donau\u00addampf\u00adschiff\u00adfahrts\u00adgesell\u00adschafts\u00adkapi\u00adtän in Rufbereitschaft</t>"), ("Joined by nothing", "<t>zero\u200bwidth\u200dhere\ufeffand here</t>"), ("Marks above letters", "<t>e\u0301 a\u030a n\u0303 o\u0308 = é å ñ ö</t>"),
    ("From right to left", "<t>שלום 123 abc عالم</t>"), ("Entities", "<t>&lt;tag a=&quot;1&quot;&gt; &amp;amp; &#x20AC; &#8364;</t>"), ("Characters as they come", "<t><![CDATA[<b>not bold</b> & more]]></t>"), ("Quote first", "<t>'007</t>"), ("Looks like a formula", "<t>=1+1</t>"),
    ("Signs of a printer", "<t>„low“ ‚single‘ — – ‑ … • ‰ ′ ″ ½ ⅓ № ™</t>"), ("Greek, Cyrillic", "<t>μέτρηση; измерение; ΣΔΩ</t>"), ("One long word", "<t>" + "NitratNitrit" * 14 + "</t>"),
    ("A long text", "<t>" + escape(" ".join(f"Sentence {n} says that the sample was kept cold & dark until it was measured." for n in range(1, 41))) + "</t>")]
four = {1: [text("A1", "Signs that have to stay", title)], 3: [text(c + "3", w, head) for c, w in (("A", "What"), ("B", "Wrapped"), ("C", "In one line"), ("D", "Right"))]}
right = look(None, None, grid, None, 'horizontal="right" vertical="top"'); flat = look(None, None, grid, None, 'vertical="top"'); quoted = look(None, None, grid, None, 'vertical="top"')
for r, (what, xml) in enumerate(signs, 4):
    n = shared(f"<si>{xml}</si>")
    four[r] = [text(f"A{r}", what, wrap), f'<c r="B{r}" s="{wrap}" t="s"><v>{n}</v></c>', f'<c r="C{r}" s="{flat}" t="s"><v>{n}</v></c>', f'<c r="D{r}" s="{right}" t="inlineStr"><is>{xml}</is></c>']
last = 3 + len(signs)
signs_sheet = sheet(rows(four, {1: ' ht="26" customHeight="1"', last: ' ht="300" customHeight="1"'}) + '<pageMargins left="0.6" right="0.6" top="0.75" bottom="0.75" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="landscape"/>',
                    views='/>', cols=widths(28, 34, 34, 28), fmt='<sheetFormatPr baseColWidth="10" defaultRowHeight="13.5"/>')

# ---- 5 Numbers ----
values = ["0.1", "0.10000000000000001", "0.30000000000000004", "3.1415926535897931", "123456789012345678", "12345678901", "999999999999", "99999999999.5", "1E+100", "-1E-100", "1.7976931348623157E+308", "2.2250738585072014E-308", "4.9406564584124654E-324", "-0", "00042", "1e3", ".5", "5.", "0.00001", "0.0001", "-123456.789", "1234567.891", "0.99999999999999994", "2.5", "-2.5", "0.005", "1.005"]
codes = [0, "0.00", "#,##0;[Red]-#,##0;&quot;nil&quot;", "0.00E+00", "##0.0E+0", "# ?/?", "# ??/16", "0%", "#,##0.0,,&quot; M&quot;", "[&lt;1]&quot;below one&quot;;[&gt;=1000000]0.0E+0;0.0"]
shown = ["General", "0.00", "#,##0", "0.00E+00", "##0.0E+0", "# ?/?", "# ??/16", "0%", "millions", "by size"]
five = {1: [text("A1", "How wide a number is", title)], 3: [text("A3", "As written", head)] + [text(f"{col(n)}3", w, head) for n, w in enumerate(shown, 2)] + [text("L3", "Narrow", head), text("M3", "Narrower", head), text("N3", "Shrunk", head)]}
for r, v in enumerate(values, 4):
    five[r] = [text(f"A{r}", v, label)] + [f'<c r="{col(n)}{r}" s="{look(None, None, grid, c)}"><v>{v}</v></c>' for n, c in enumerate(codes, 2)] + [f'<c r="L{r}" s="{general}"><v>{v}</v></c>', f'<c r="M{r}" s="{digits}"><v>{v}</v></c>', f'<c r="N{r}" s="{look(None, None, grid, 0, "shrinkToFit=" + chr(34) + "1" + chr(34))}"><v>{v}</v></c>']
r = 5 + len(values)
five[r] = [text(f"A{r}", "Days from 1904", head)] + [f'<c r="{col(n)}{r}" s="{head}"/>' for n in range(2, 12)]
for k, (v, code) in enumerate([("0", "d mmm yyyy"), ("1", "ddd d mmm yy"), ("59", "d mmm yyyy"), ("60", "d mmm yyyy"), ("44620.999988425923", "yyyy-mm-dd hh:mm:ss"), ("44620.5", "h:mm AM/PM"), ("-1462", "d mmm yyyy"), ("2957003", "d mmm yyyy"), ("2957004", "d mmm yyyy"), ("0.999999", "h:mm:ss"), ("1.5", "[mm]:ss"), ("-1.5", "[h]:mm:ss"), ("44620", "[$-407]dddd, d. mmmm yyyy"), ("44620", "[$-40C]dddd d mmmm yyyy"), ("44620", "mmmmm yy")]):
    c = k % 5 * 2 + 1
    five.setdefault(r + 1 + k // 5, []).extend([text(f"{col(c)}{r + 1 + k // 5}", v, label), f'<c r="{col(c + 1)}{r + 1 + k // 5}" s="{look(None, None, grid, code)}"><v>{v}</v></c>'])
r += 5
five[r] = [text(f"A{r}", "Every error", head)] + [f'<c r="{col(n)}{r}" t="e" s="{look(font(10, "Calibri", "rgb=" + chr(34) + "FFB03A2E" + chr(34)), None, grid)}"><v>{e}</v></c>' for n, e in enumerate(("#NULL!", "#DIV/0!", "#VALUE!", "#REF!", "#NAME?", "#NUM!", "#N/A", "#GETTING_DATA"), 2)]
five[r + 1] = [text(f"A{r + 1}", "True and false", head), f'<c r="B{r + 1}" t="b" s="{general}"><v>1</v></c>', f'<c r="C{r + 1}" t="b" s="{digits}"><v>0</v></c>', f'<c r="D{r + 1}" t="b" s="{general}"><f>B{r + 1}=C{r + 1}</f></c>', f'<c r="L{r + 1}" t="b" s="{general}"><v>0</v></c>']
numbers = sheet(rows(five, {1: ' ht="26" customHeight="1"'}) + '<pageMargins left="0.5" right="0.5" top="0.75" bottom="0.75" header="0.3" footer="0.3"/><pageSetup paperSize="9" orientation="landscape" fitToHeight="0" errors="dash"/><headerFooter><oddFooter>&amp;C&amp;A, page &amp;P of &amp;N</oddFooter></headerFooter>',
                views=' showZeros="0"/>', cols=widths(24, 12, 14, 14, 11, 11, 11, 11, 11, 11, 12, 5, 3, 6), props='<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>')

# ---- drawing: a chart, a picture, a shape only the newer program knows ----
run = '<a:r><a:rPr lang="en-GB" sz="1000" b="1"><a:solidFill><a:schemeClr val="bg1"/></a:solidFill></a:rPr><a:t>{}</a:t></a:r>'


def shape(n, name, preset, fill, words):
    return (f'<xdr:sp macro="" textlink=""><xdr:nvSpPr><xdr:cNvPr id="{n}" name="{name}"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm rot="600000"><a:off x="0" y="0"/><a:ext cx="1500000" cy="700000"/></a:xfrm><a:prstGeom prst="{preset}"><a:avLst/></a:prstGeom>'
            f'<a:solidFill><a:schemeClr val="{fill}"><a:lumMod val="75%"/><a:alpha val="85%"/></a:schemeClr></a:solidFill><a:ln w="19050"><a:solidFill><a:srgbClr val="1F4E5F"/></a:solidFill><a:prstDash val="sysDash"/></a:ln></xdr:spPr>'
            f'<xdr:txBody><a:bodyPr anchor="ctr"/><a:lstStyle/><a:p><a:pPr algn="ctr"/>{run.format(words)}</a:p></xdr:txBody></xdr:sp>')


def anchor(a, b, inner):
    place = lambda tag, p: f"<xdr:{tag}><xdr:col>{p[0]}</xdr:col><xdr:colOff>{p[1]}</xdr:colOff><xdr:row>{p[2]}</xdr:row><xdr:rowOff>{p[3]}</xdr:rowOff></xdr:{tag}>"
    return f"<xdr:twoCellAnchor>{place('from', a)}{place('to', b)}{inner}<xdr:clientData/></xdr:twoCellAnchor>"


drawing = HEAD + (
    f'<xdr:wsDr xmlns:xdr="{XDR}" xmlns:a="{A}" xmlns:mc="{MC}">'
    + anchor((0, 0, 20, 60000), (8, 0, 42, 0), f'<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="2" name="Means"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr><xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="{C}"><c:chart xmlns:c="{C}" xmlns:r="{R}" r:id="rId1"/></a:graphicData></a:graphic></xdr:graphicFrame>')
    + anchor((4, 100000, 3, 0), (7, 500000, 11, 0), f'<xdr:pic><xdr:nvPicPr><xdr:cNvPr id="3" name="Spectrum" descr="Absorption of the sample"/><xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr></xdr:nvPicPr><xdr:blipFill><a:blip xmlns:r="{R}" r:embed="rId2"/><a:srcRect l="5%" t="0%" r="5%" b="10%"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></a:xfrm><a:prstGeom prst="roundRect"><a:avLst><a:gd name="adj" fmla="val 12000"/></a:avLst></a:prstGeom><a:ln w="12700"><a:solidFill><a:srgbClr val="1F4E5F"/></a:solidFill></a:ln></xdr:spPr></xdr:pic>')
    + f'<mc:AlternateContent><mc:Choice xmlns:future="http://example.org/a-shape-of-2031" Requires="future">' + anchor((4, 0, 13, 0), (6, 0, 17, 0), shape(4, "Of 2031", "rect", "accent2", "CHOICE: not to be seen")) + '</mc:Choice><mc:Fallback>'
    + anchor((5, 100000, 14, 40000), (7, 500000, 18, 90000), shape(5, "Of today", "hexagon", "accent2", "accredited")) + "</mc:Fallback></mc:AlternateContent></xdr:wsDr>")


def series(n, name, column, color, more=""):
    points = lambda ref: f"<c:numRef><c:f>{ref}</c:f></c:numRef>"
    return (f'<c:ser><c:idx val="{n}"/><c:order val="{n}"/><c:tx><c:strRef><c:f>Readings!${column}$4</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>{name}</c:v></c:pt></c:strCache></c:strRef></c:tx><c:spPr>{color}</c:spPr>{more}'
            f'<c:cat><c:strRef><c:f>Readings!$A$5:$A$28</c:f></c:strRef></c:cat><c:val>{points(f"Readings!${column}$5:${column}$28")}</c:val></c:ser>')


axis = lambda n, other, tag, where, more: f'<c:{tag}><c:axId val="{n}"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="{where}"/>{more}<c:crossAx val="{other}"/>'
words = '<c:txPr><a:bodyPr rot="{}"/><a:lstStyle/><a:p><a:pPr><a:defRPr sz="800"/></a:pPr><a:endParaRPr lang="en-GB"/></a:p></c:txPr>'
chart = HEAD + (
    f'<c:chartSpace xmlns:c="{C}" xmlns:a="{A}" xmlns:r="{R}"><c:date1904 val="1"/><c:roundedCorners val="0"/><c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz="1200" b="1"/></a:pPr><a:r><a:rPr lang="en-GB" sz="1200" b="1"/><a:t>The first 24 wells: mean, and share of the limit</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title><c:autoTitleDeleted val="0"/><c:plotArea><c:layout/>'
    '<c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/>' + series(0, "Mean", "F", '<a:solidFill><a:schemeClr val="accent1"><a:lumMod val="60%"/><a:lumOff val="40%"/></a:schemeClr></a:solidFill>') + '<c:gapWidth val="60"/><c:axId val="11"/><c:axId val="12"/></c:barChart>'
    '<c:lineChart><c:grouping val="standard"/><c:varyColors val="0"/>' + series(1, "Of the limit", "G", '<a:ln w="22225"><a:solidFill><a:srgbClr val="B03A2E"/></a:solidFill></a:ln>', '<c:marker><c:symbol val="diamond"/><c:size val="6"/></c:marker>') + '<c:marker val="1"/><c:axId val="21"/><c:axId val="22"/></c:lineChart>'
    + axis(11, 12, "catAx", "b", '<c:numFmt formatCode="General" sourceLinked="0"/><c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>' + words.format(-2700000)) + "</c:catAx>"
    + axis(12, 11, "valAx", "l", '<c:majorGridlines><c:spPr><a:ln w="6350"><a:solidFill><a:srgbClr val="D5DADF"/></a:solidFill></a:ln></c:spPr></c:majorGridlines><c:numFmt formatCode="0" sourceLinked="0"/><c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>' + words.format(0)) + '<c:crosses val="autoZero"/></c:valAx>'
    + axis(21, 22, "catAx", "b", "").replace('<c:delete val="0"/>', '<c:delete val="1"/>') + "</c:catAx>"
    + axis(22, 21, "valAx", "r", '<c:numFmt formatCode="0%" sourceLinked="0"/><c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>' + words.format(0)) + '<c:crosses val="max"/></c:valAx>'
    '</c:plotArea><c:legend><c:legendPos val="b"/><c:overlay val="0"/></c:legend><c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart></c:chartSpace>')


def png(width, height):
    lines_ = []
    for y in range(height):
        line = bytearray([0])
        for x in range(width):
            top = height * (0.92 - 0.7 * math.exp(-((x - width * 0.33) / (width * 0.08)) ** 2) - 0.4 * math.exp(-((x - width * 0.68) / (width * 0.13)) ** 2))
            red, green, blue = int(255 * x / width), int(190 - 120 * abs(x / width - 0.5)), int(255 - 255 * x / width)
            line += bytes((red, green, blue, 255) if y > top else (246, 248, 250, 255) if (x % 60 and y % 40) else (205, 212, 218, 255))
        lines_.append(bytes(line))
    part = lambda kind, data: struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    return b"\x89PNG\r\n\x1a\n" + part(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)) + part(b"IDAT", zlib.compress(b"".join(lines_), 9)) + part(b"IEND", b"")


# ---- the parts around them ----
palette = "".join(f'<rgbColor rgb="00{c}"/>' for c in (
    "000000 FFFFFF FF0000 00FF00 0000FF FFFF00 FF00FF 00FFFF 000000 FFFFFF FF0000 00FF00 0000FF FFF200 FF00FF 00FFFF 800000 008000 000080 808000 800080 008080 C0C0C0 808080 "
    "9999FF 993366 FFFFCC CCFFFF 660066 FF8080 0066CC CCCCFF 000080 FF00FF FFFF00 00FFFF 800080 800000 008080 0000FF 00CCFF CCFFFF CCFFCC FFFF99 99CCFF FF99CC CC99FF FFCC99 "
    "3366FF 33CCCC 99CC00 FFCC00 FF9900 FF6600 666699 969696 003366 339966 003300 333300 993300 993366 333399 7A5C3E").split())
dxfs = ('<dxf><font><b/><color rgb="FF9C0006"/></font><fill><patternFill><bgColor rgb="FFFFC7CE"/></patternFill></fill></dxf>', '<dxf><font><color rgb="FF9C5700"/></font><fill><patternFill patternType="solid"><fgColor rgb="FF00FF00"/><bgColor rgb="FFFFEB9C"/></patternFill></fill></dxf>',
        '<dxf><font><i/><color theme="0" tint="-0.5"/></font></dxf>', '<dxf><fill><patternFill patternType="lightUp"><fgColor rgb="FFB03A2E"/><bgColor auto="1"/></patternFill></fill></dxf>')
styles = HEAD + (f'<styleSheet xmlns="{S}"><numFmts count="{len(formats)}">' + "".join(f'<numFmt numFmtId="{164 + n}" formatCode="{c if "&quot;" in c or "&lt;" in c else escape(c, {chr(34): "&quot;"})}"/>' for n, c in enumerate(formats))
    + f'</numFmts><fonts count="{len(fonts)}">' + "".join(fonts) + f'</fonts><fills count="{len(fills)}">' + "".join(fills) + f'</fills><borders count="{len(borders)}">' + "".join(borders)
    + '</borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>' + f'<cellXfs count="{len(looks)}">' + "".join(looks)
    + f'</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles><dxfs count="{len(dxfs)}">' + "".join(dxfs) + f'</dxfs><tableStyles count="0"/><colors><indexedColors>{palette}</indexedColors><mruColors><color rgb="FF1F4E5F"/></mruColors></colors></styleSheet>')
slots = zip("dk1 lt1 dk2 lt2 accent1 accent2 accent3 accent4 accent5 accent6 hlink folHlink".split(), "1B2631 FFFFFF 1F4E5F EAF2F4 2E86AB C8553D 588B8B F28F3B 6D597A 93B7BE 1565C0 6A1B9A".split())
fill3, line3, fx3 = '<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>' * 3, '<a:ln w="9525"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln>' * 3, "<a:effectStyle><a:effectLst/></a:effectStyle>" * 3
face = lambda tag, name: f'<a:{tag}><a:latin typeface="{name}"/><a:ea typeface=""/><a:cs typeface=""/></a:{tag}>'
theme = HEAD + (f'<a:theme xmlns:a="{A}" name="Aurach"><a:themeElements><a:clrScheme name="Aurach">' + "".join(f'<a:{s}>' + (f'<a:sysClr val="window" lastClr="{c}"/>' if s == "lt1" else f'<a:srgbClr val="{c}"/>') + f"</a:{s}>" for s, c in slots)
    + '</a:clrScheme><a:fontScheme name="Aurach">' + face("majorFont", "Cambria") + face("minorFont", "Calibri") + f'</a:fontScheme><a:fmtScheme name="Aurach"><a:fillStyleLst>{fill3}</a:fillStyleLst><a:lnStyleLst>{line3}</a:lnStyleLst><a:effectStyleLst>{fx3}</a:effectStyleLst><a:bgFillStyleLst>{fill3}</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>')
names = "Protocol Readings Colours Signs Numbers".split()
workbook = HEAD + (f'<workbook xmlns="{S}" xmlns:r="{R}" conformance="strict"><workbookPr date1904="1" defaultThemeVersion="124226"/><bookViews><workbookView xWindow="0" yWindow="0" windowWidth="20000" windowHeight="12000"/></bookViews><sheets>'
    + "".join(f'<sheet name="{name}" sheetId="{n * 3}" r:id="s{n}"/>' for n, name in enumerate(names, 1)) + '</sheets><definedNames><definedName name="_xlnm.Print_Titles" localSheetId="1">Readings!$4:$4</definedName><definedName name="Limit">Readings!$B$2</definedName></definedNames></workbook>')


def links(*all_):
    return HEAD + '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' + "".join(f'<Relationship Id="{i}" Type="{t if t.startswith("http") else R + "/" + t}" Target="{to}"/>' for i, t, to in all_) + "</Relationships>"


ooxml = "application/vnd.openxmlformats-officedocument."
types = {"/xl/workbook.xml": "spreadsheetml.sheet.main", "/xl/styles.xml": "spreadsheetml.styles", "/xl/sharedStrings.xml": "spreadsheetml.sharedStrings", "/xl/theme/theme1.xml": "theme", "/xl/tables/table1.xml": "spreadsheetml.table",
         "/xl/drawings/drawing1.xml": "drawing", "/xl/charts/chart1.xml": "drawingml.chart", **{f"/xl/worksheets/sheet{n}.xml": "spreadsheetml.worksheet" for n in range(1, 6)}}
parts = {
    "[Content_Types].xml": HEAD + '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Default Extension="PNG" ContentType="image/png"/>'
    + "".join(f'<Override PartName="{p}" ContentType="{ooxml}{t}+xml"/>' for p, t in types.items()) + "</Types>",
    "_rels/.rels": links(("rId1", "officeDocument", "/xl/workbook.xml")),
    "xl/workbook.xml": workbook,
    "xl/_rels/workbook.xml.rels": links(("s1", "worksheet", "/xl/worksheets/sheet1.xml"), ("s2", "worksheet", "worksheets/sheet2.xml"), ("s3", "worksheet", "./worksheets/sheet3.xml"), ("s4", "worksheet", "../xl/worksheets/sheet4.xml"), ("s5", "worksheet", "/xl/worksheets/sheet5.xml"),
                                        ("t", "theme", "theme/theme1.xml"), ("y", "styles", "styles.xml"), ("z", "sharedStrings", "/xl/sharedStrings.xml")),
    "xl/worksheets/sheet1.xml": protocol, "xl/worksheets/sheet2.xml": readings, "xl/worksheets/sheet3.xml": colours, "xl/worksheets/sheet4.xml": signs_sheet, "xl/worksheets/sheet5.xml": numbers,
    "xl/worksheets/_rels/sheet1.xml.rels": links(("rId7", "drawing", "../drawings/drawing1.xml")), "xl/worksheets/_rels/sheet2.xml.rels": links(("rId1", "table", "/xl/tables/table1.xml")), "xl/tables/table1.xml": table,
    "xl/drawings/drawing1.xml": drawing, "xl/drawings/_rels/drawing1.xml.rels": links(("rId1", "chart", "/xl/charts/chart1.xml"), ("rId2", "image", "../media/spectrum.png")), "xl/charts/chart1.xml": chart, "xl/media/spectrum.png": png(480, 260),
    "xl/styles.xml": styles, "xl/theme/theme1.xml": theme, "xl/sharedStrings.xml": HEAD + f'<sst xmlns="{S}" uniqueCount="{len(strings)}">' + "".join(strings) + "</sst>"}



def common(xml):
    """The same part in the form Excel itself writes: other names, left and right for start and end, shares in thousandths."""
    for strict, other in ((S, "http://schemas.openxmlformats.org/spreadsheetml/2006/main"), (R, "http://schemas.openxmlformats.org/officeDocument/2006/relationships"), (XDR, "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"),
                          (C, "http://schemas.openxmlformats.org/drawingml/2006/chart"), (A, "http://schemas.openxmlformats.org/drawingml/2006/main")):
        xml = xml.replace(strict, other)
    xml = re.sub(r'(<c:gapWidth val=")(\d+)%', r"\1\2", xml.replace(' conformance="strict"', ""))
    xml = re.sub(r'(<a:[^<>]*)', lambda tag: re.sub(r'="(\d+)%"', lambda m: f'="{int(m[1]) * 1000}"', tag[1]), xml)
    return re.sub(r"<(/?)end\b", r"<\1right", re.sub(r"<(/?)start\b", r"<\1left", xml))


file, strict = pathlib.Path(sys.argv[1]), sys.argv[2:] == ["strict"]
file.parent.mkdir(parents=True, exist_ok=True)
with zipfile.ZipFile(file, "w", zipfile.ZIP_DEFLATED) as out:
    for name, content in parts.items():
        entry = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
        entry.compress_type = zipfile.ZIP_DEFLATED
        out.writestr(entry, content if isinstance(content, bytes) else (content if strict else common(content)).encode("utf-8"))
if not strict:
    print('"edge-program-laboratory": "%s"' % hashlib.sha256(file.read_bytes()).hexdigest())
