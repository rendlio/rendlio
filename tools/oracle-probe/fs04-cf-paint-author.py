"""Authors the workbook of the FS-04 paint probe: what desktop Excel puts into a cell that a
conditional-formatting rule or a sparkline draws in. Standard library only.

    python -I tools/oracle-probe/fs04-cf-paint-author.py <output.xlsx>

Every sheet puts a grey fill (D9D9D9) into the cells it measures, so that the exported page states each
cell's own rectangle beside the ink. fs04-cf-paint.ps1 opens the workbook in Excel and exports it.
"""
import sys
import zipfile

NS = ('xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" '
      'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"')
X14 = 'xmlns:x14="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main"'
XM = 'xmlns:xm="http://schemas.microsoft.com/office/excel/2006/main"'
XML = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
REL = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships/'

sheets = []


def col(n):
    s = ""
    while n:
        n, r = divmod(n - 1, 26)
        s = chr(65 + r) + s
    return s


class Sheet:
    def __init__(self, name):
        self.name, self.cells, self.widths, self.heights = name, {}, {}, {}
        self.cf, self.x14, self.spark, self.merges, self.grid, self.prio, self.zoom = [], [], [], [], False, 0, 100
        self.hidden = set()  # rows
        sheets.append(self)

    def put(self, r, c, v=None, s=0):
        self.cells[r, c] = (v, s)

    def rule(self, sqref, body, attrs, twin=None, xref=None):
        self.prio += 1
        ext = ""
        if twin is not None:
            guid = "{6D2E4B10-9C57-4A83-B1F0-0E5A%04X%04X}" % (sheets.index(self), self.prio)
            ext = ('<extLst><ext uri="{B025F937-C7B1-47D3-B67F-A62EFF666E3E}" %s><x14:id>%s</x14:id></ext></extLst>'
                   % (X14, guid))
            self.x14.append('<x14:conditionalFormatting %s><x14:cfRule type="dataBar" id="%s">%s</x14:cfRule>'
                            '<xm:sqref>%s</xm:sqref></x14:conditionalFormatting>' % (XM, guid, twin, xref or sqref))
        self.cf.append('<conditionalFormatting sqref="%s"><cfRule priority="%d" %s>%s%s</cfRule></conditionalFormatting>'
                       % (sqref, self.prio, attrs, body, ext))

    def always(self, sqref, dxf):
        """A rule every cell of these sheets matches, a blank one too, and that needs no formula engine."""
        self.rule(sqref, '<formula>"-"</formula>', 'type="cellIs" operator="notEqual" dxfId="%d"' % dxf)

    def bar(self, sqref, lo=("num", 0), hi=("num", 100), rgb="FF0000FF", show=1, classic=(0, 100), x=None,
            xlo=None, xhi=None, extra="", xref=None):
        def cfvo(t, twin=False):
            v = t[1] if len(t) > 1 else None
            if twin:
                return '<x14:cfvo type="%s">%s</x14:cfvo>' % (t[0], '' if v is None else '<xm:f>%s</xm:f>' % v)
            return '<cfvo type="%s"%s/>' % (t[0], '' if v is None else ' val="%s"' % v)

        hide = '' if show else ' showValue="0"'
        lengths = '' if classic is None else ' minLength="%d" maxLength="%d"' % classic
        body = '<dataBar%s%s>%s%s<color rgb="%s"/></dataBar>' % (lengths, hide, cfvo(lo), cfvo(hi), rgb)
        twin = None
        if x is not None:
            twin = '<x14:dataBar %s%s>%s%s%s</x14:dataBar>' % (
                x, hide, cfvo(xlo or lo, True), cfvo(xhi or hi, True), extra)
        self.rule(sqref, body, 'type="dataBar"', twin, xref)

    def icons(self, sqref, name="3TrafficLights1", n=3):
        steps = ''.join('<cfvo type="percent" val="%d"/>' % (100 * i // n) for i in range(n))
        self.rule(sqref, '<iconSet iconSet="%s">%s</iconSet>' % (name, steps), 'type="iconSet"')

    def scale(self, sqref, stops):
        self.rule(sqref, '<colorScale>%s%s</colorScale>' % (
            ''.join('<cfvo type="%s"%s/>' % (t, '' if v is None else ' val="%s"' % v) for t, v, _ in stops),
            ''.join('<color rgb="%s"/>' % c for _, _, c in stops)), 'type="colorScale"')

    def sparkgroup(self, attrs, items, colours=None, dates=None):
        c = dict(Series="FF376092", Negative="FFD00000", Axis="FF000000", Markers="FFD00000",
                 First="FFD00000", Last="FFD00000", High="FFD00000", Low="FFD00000")
        c.update(colours or {})
        c = {k: v for k, v in c.items() if v}
        here = lambda f: f if '!' in f else '%s!%s' % (self.name, f)
        self.spark.append('<x14:sparklineGroup %s>%s%s<x14:sparklines>%s</x14:sparklines></x14:sparklineGroup>' % (
            attrs, ''.join('<x14:color%s rgb="%s"/>' % kv for kv in c.items()),
            '' if dates is None else '<xm:f>%s</xm:f>' % here(dates),
            ''.join('<x14:sparkline><xm:f>%s</xm:f><xm:sqref>%s</xm:sqref></x14:sparkline>' % (here(f), h) for f, h in items)))

    def newer(self, sqref, name, steps=3, attrs='', icons=(), prio=None):
        """An icon rule of the x14 half alone; prio 0 states none."""
        self.prio += 1
        if isinstance(steps, int):
            steps = [('percent', 100 * i // steps, '') for i in range(steps)]
        self.x14.append(
            '<x14:conditionalFormatting %s><x14:cfRule type="iconSet"%s id="{7D2E4B10-9C57-4A83-B1F0-0E5A%04X%04X}">'
            '<x14:iconSet iconSet="%s"%s>%s%s</x14:iconSet></x14:cfRule><xm:sqref>%s</xm:sqref></x14:conditionalFormatting>' % (
                XM, '' if prio == 0 else ' priority="%d"' % (prio or self.prio), sheets.index(self), self.prio, name, attrs,
                ''.join('<x14:cfvo type="%s"%s><xm:f>%s</xm:f></x14:cfvo>' % (t, x, v) for t, v, x in steps),
                ''.join('<x14:cfIcon iconSet="%s" iconId="%d"/>' % i for i in icons), sqref))

    def cell(self, r, c, v, s):
        ref = col(c) + str(r)
        if v is None:
            return '<c r="%s" s="%d"/>' % (ref, s)
        if isinstance(v, tuple):  # ('e', error), ('b', 0 or 1), ('f', formula)
            if v[0] == 'f':
                return '<c r="%s" s="%d"><f>%s</f></c>' % (ref, s, v[1])
            return '<c r="%s" s="%d" t="%s"><v>%s</v></c>' % (ref, s, v[0], v[1])
        if isinstance(v, str):
            inner = v if v.startswith('<is>') else '<is><t>%s</t></is>' % v
            return '<c r="%s" s="%d" t="inlineStr">%s</c>' % (ref, s, inner)
        return '<c r="%s" s="%d"><v>%r</v></c>' % (ref, s, v)

    def xml(self):
        o = [XML, '<worksheet %s><sheetViews><sheetView workbookViewId="0"/></sheetViews>'
             '<sheetFormatPr defaultRowHeight="15"/>' % NS]
        if self.widths:
            o.append('<cols>%s</cols>' % ''.join('<col min="%d" max="%d" width="%s" customWidth="1"/>' % (c, c, w)
                                                 for c, w in sorted(self.widths.items())))
        o.append('<sheetData>')
        for r in sorted({k[0] for k in self.cells} | set(self.heights)):
            h = self.heights.get(r)
            o.append('<row r="%d"%s%s>' % (r, '' if h is None else ' ht="%s" customHeight="1"' % h,
                                           ' hidden="1"' if r in self.hidden else ''))
            o += [self.cell(r, c, v, s) for (rr, c), (v, s) in sorted(self.cells.items(), key=lambda kv: kv[0]) if rr == r]
            o.append('</row>')
        o.append('</sheetData>')
        if self.merges:
            o.append('<mergeCells count="%d">%s</mergeCells>' % (
                len(self.merges), ''.join('<mergeCell ref="%s"/>' % m for m in self.merges)))
        o += self.cf
        if self.grid:
            o.append('<printOptions gridLines="1"/>')
        o.append('<pageMargins left="0.5" right="0.5" top="0.5" bottom="0.5" header="0.3" footer="0.3"/>'
                 '<pageSetup paperSize="9"%s orientation="landscape"/>' % (
                     '' if self.zoom == 100 else ' scale="%d"' % self.zoom))
        ext = ''
        if self.x14:
            ext += ('<ext uri="{78C0D931-6437-407d-A8EE-F0AAD7539E65}" %s><x14:conditionalFormattings>%s'
                    '</x14:conditionalFormattings></ext>' % (X14, ''.join(self.x14)))
        if self.spark:
            ext += ('<ext uri="{05C60535-1F16-4fd2-B633-F4F36F0B64E0}" %s><x14:sparklineGroups %s>%s'
                    '</x14:sparklineGroups></ext>' % (X14, XM, ''.join(self.spark)))
        if ext:
            o.append('<extLst>%s</extLst>' % ext)
        return ''.join(o) + '</worksheet>'


FONTS = ['<font><sz val="11"/><name val="Calibri"/><family val="2"/></font>']
XFS = [(0, 0, 0, 0, ''), (0, 2, 0, 0, '')]  # 0 plain, 1 grey
FILLS = ['<patternFill patternType="none"/>', '<patternFill patternType="gray125"/>',
         '<patternFill patternType="solid"><fgColor rgb="FFD9D9D9"/></patternFill>']


def fill(content):
    if content not in FILLS:
        FILLS.append(content)
    return FILLS.index(content)


def xf(font=0, fill=2, border=0, fmt=0, align=''):
    k = (font, fill, border, fmt, align)
    if k not in XFS:
        XFS.append(k)
    return XFS.index(k)


def font(size):
    f = '<font><sz val="%s"/><name val="Calibri"/><family val="2"/></font>' % size
    if f not in FONTS:
        FONTS.append(f)
    return FONTS.index(f)


def align(h='', v='', i=0):
    return '<alignment%s%s%s/>' % (h and ' horizontal="%s"' % h, v and ' vertical="%s"' % v,
                                   ' indent="%d"' % i if i else '')


SIDES = ('left', 'right', 'top', 'bottom')


def edges(style, rgb, sides=SIDES):
    return ''.join('<%s style="%s"><color rgb="%s"/></%s>' % (e, style, rgb, e) if e in sides else '<%s/>' % e for e in SIDES)


BORDERS = ['', edges('medium', 'FF0000FF')]


def border(style, rgb, side):
    b = edges(style, rgb, (side,))
    if b not in BORDERS:
        BORDERS.append(b)
    return BORDERS.index(b)


FG, BG = '<fgColor rgb="FFFF0000"/>', '<bgColor rgb="FF0000FF"/>'
DXFS = [
    '<font><b/><color rgb="FF008000"/></font>',
    '<fill><patternFill><bgColor rgb="FFFFC7CE"/></patternFill></fill>',
    '<fill><patternFill patternType="none"/></fill>',
    '<fill><gradientFill degree="90"><stop position="0"><color rgb="FFFF0000"/></stop>'
    '<stop position="1"><color rgb="FF0000FF"/></stop></gradientFill></fill>',
    '<border>%s</border>' % edges('thin', 'FFFF0000'),
    '<font><i/><strike/><u/></font><numFmt numFmtId="170" formatCode="0.000&quot; kg&quot;"/>',
    '<fill><patternFill patternType="lightGray"><fgColor rgb="FFFF0000"/><bgColor rgb="FFFFFFFF"/></patternFill></fill>',
    '<border><left/><right/><top/><bottom/></border>',
    # 8 to 14: the spellings of a dxf fill. fg is red, bg is blue.
    '<fill><patternFill>%s%s</patternFill></fill>' % (FG, BG),
    '<fill><patternFill>%s</patternFill></fill>' % FG,
    '<fill><patternFill patternType="solid">%s%s</patternFill></fill>' % (FG, BG),
    '<fill><patternFill patternType="solid">%s</patternFill></fill>' % FG,
    '<fill><patternFill patternType="solid">%s</patternFill></fill>' % BG,
    '<fill><patternFill patternType="mediumGray">%s</patternFill></fill>' % BG,
    '<fill><patternFill patternType="mediumGray">%s</patternFill></fill>' % FG,
]



def dxf(content):
    if content not in DXFS:
        DXFS.append(content)
    return DXFS.index(content)


SOLID = 'minLength="0" maxLength="100" gradient="0" axisPosition="none"'
GRADIENT = 'minLength="0" maxLength="100" axisPosition="none"'
MIDDLE = 'minLength="0" maxLength="100" gradient="0" axisPosition="middle"'
AUTO = 'minLength="0" maxLength="100" gradient="0"'
FULL = 'minLength="0" maxLength="100"'
SIGNS = '<x14:negativeFillColor rgb="FFFF0000"/><x14:axisColor rgb="FF008000"/>'

# The band and the two ends of a bar at eight row heights; the axis under `middle` and `automatic`.
s = Sheet('BarH')
for c in range(1, 8):
    s.widths[c] = 14
for r, h in enumerate([9, 12, 15, 20, 30, 45, 60, 100], 1):
    s.heights[r] = h
    for c, v in enumerate([100, 100, 100, 50, -50, 100, -50], 1):
        s.put(r, c, v, 1)
s.bar('A1:A8', x=SOLID)
s.bar('B1:B8', x=GRADIENT)
s.bar('C1:C8', x=SOLID + ' border="1"', extra='<x14:borderColor rgb="FFFF0000"/>')
s.bar('D1:D8', ('num', -100), x=MIDDLE, extra=SIGNS)
s.bar('E1:E8', ('num', -100), x=MIDDLE, extra=SIGNS)
s.bar('F1:F8', ('num', -100), x=AUTO, extra=SIGNS)
s.bar('G1:G8', ('num', -100), x=AUTO, extra=SIGNS)

# The same at seven column widths and five lengths.
s = Sheet('BarW')
for c, w in enumerate([1, 2, 4, 8, 12, 20, 40], 1):
    s.widths[c] = w
    for r, v in enumerate([100, 50, 25, 10, 1], 1):
        s.put(r, c, v, 1)
s.bar('A1:G5', x=SOLID, show=0)

# The far colour of a gradient, over fills with channels at neither extreme.
s = Sheet('Tip')
s.widths[1] = 40
for r, c in enumerate(["FF4080C0", "FFFF0000", "FF008000", "FF808080", "FF051933", "FFFFFF00", "FFF0F0F0",
                       "FF638EC6", "FF000000", "FFFFB628"], 1):
    s.put(r, 1, 100)
    s.bar('A%d' % r, x=GRADIENT, rgb=c, show=0)

# FS-04 Open 13: a twin's thresholds against the classic pair. 20, 40, 60, 80, 100 in every column.
s = Sheet('Twin')
for c in range(1, 13):
    s.widths[c] = 10
    for r, v in enumerate([20, 40, 60, 80, 100], 1):
        s.put(r, c, v, 1)
s.put(7, 1, 30)
s.put(7, 2, 60)
CELLS = (('formula', '$A$7'), ('formula', '$B$7'))
s.bar('A1:A5', ('num', 20), ('num', 80), x=SOLID, xlo=('num', 0), xhi=('num', 200), show=0)
s.bar('B1:B5', ('min',), ('max',), x=SOLID, xlo=('num', 0), xhi=('num', 200), show=0)
s.bar('C1:C5', ('num', 0), ('num', 200), x=SOLID, xlo=('min',), xhi=('max',), show=0)
s.bar('D1:D5', *CELLS, x=SOLID, show=0)
s.bar('E1:E5', ('min',), ('max',), x=SOLID, xlo=CELLS[0], xhi=CELLS[1], show=0)
s.bar('F1:F5', ('min',), ('max',), x=SOLID, xlo=('autoMin',), xhi=('autoMax',), show=0)
s.bar('G1:G5', ('min',), ('num', 200), x=SOLID, xlo=('autoMin',), show=0)
s.bar('H1:H5', ('min',), ('max',), x=SOLID, xlo=('percent', 50), xhi=('percent', 100), show=0)
s.bar('I1:I5', ('min',), ('max',), x=SOLID, xlo=('percentile', 25), xhi=('percentile', 75), show=0)
s.bar('J1:J5', *CELLS, x=SOLID, xlo=('autoMin',), xhi=('autoMax',), show=0)
s.bar('K1:K5', ('num', 20), ('num', 80), x=SOLID, xlo=CELLS[0], xhi=CELLS[1], show=0)
s.bar('L1:L5', ('min',), ('max',), show=0, classic=None)

# The arms no earlier probe drew.
s = Sheet('Arms')
SPAN = [-100, -50, 0, 50, 100]
HUGE = 9.99999999999999e307
for c in range(1, 12):
    s.widths[c] = 10
    values = {3: SPAN, 4: SPAN, 5: SPAN, 9: SPAN, 6: [20, 40, 60, 80, 100], 10: [20, 40, 60, 80, 100],
              8: [-HUGE, -1.0, 0, 1.0, HUGE]}.get(c, [-100, -80, -60, -40, -20])
    for r, v in enumerate(values, 1):
        s.put(r, c, v, 1)
AUTOS = dict(xlo=('autoMin',), xhi=('autoMax',))
s.bar('A1:A5', ('min',), ('max',), x=FULL, show=0, extra=SIGNS, **AUTOS)
s.bar('B1:B5', ('min',), ('num', -10), x=FULL, show=0, extra=SIGNS)
s.bar('C1:C5', ('num', -50), ('num', 50), x=MIDDLE, show=0, extra=SIGNS)
s.bar('D1:D5', ('min',), ('max',), x=FULL + ' direction="rightToLeft"', show=0, extra=SIGNS, **AUTOS)
s.bar('E1:E5', ('min',), ('max',), x='minLength="10" maxLength="90" gradient="0"', show=0, extra=SIGNS)
s.bar('F1:F5', ('min',), ('max',), x='minLength="10" maxLength="90" gradient="0"', xlo=('autoMin',), show=0, extra=SIGNS)
s.bar('G1:G5', ('min',), ('max',), x=SOLID, show=0, extra=SIGNS)
s.bar('H1:H5', ('min',), ('max',), x=AUTO, show=0, extra=SIGNS)
s.bar('I1:I5', ('min',), ('max',), x=FULL + ' border="1" negativeBarBorderColorSameAsPositive="0"', show=0, extra=(
    '<x14:borderColor rgb="FF00FF00"/><x14:negativeFillColor rgb="FFFF0000"/>'
    '<x14:negativeBorderColor rgb="FF800080"/><x14:axisColor rgb="FF000000"/>'), **AUTOS)
s.bar('J1:J5', ('num', 20), ('num', 100), x=AUTO, show=0, extra=SIGNS)
s.bar('K1:K5', ('num', -100), ('num', 0), x=MIDDLE, show=0, extra=SIGNS)

# FS-04 Opens 18 and 19: an icon beside its value, at seven font sizes, four alignments, three short rows.
s = Sheet('Icons')
for c in range(1, 9):
    s.widths[c] = 12
row = 1
for size in (6, 8, 11, 14, 18, 24, 36):
    s.heights[row] = 48
    for c, a in enumerate(['', align('left'), align('center'), align('right'), align('left', '', 1)], 1):
        s.put(row, c, 50, xf(font(size), 2, 0, 0, a))
    row += 1
for h in (9, 12, 15):
    s.heights[row] = h
    for c, v in enumerate(['top', 'center', 'bottom', 'justify'], 1):
        s.put(row, c, 50, xf(0, 2, 0, 0, align('', v)))
    row += 1
s.icons('A1:H%d' % (row - 1))

# ... and in columns too narrow for the number, for the glyph, for either.
s = Sheet('IconW')
for c, w in enumerate([1, 1.5, 2, 2.5, 3, 3.5, 4, 5, 6], 1):
    s.widths[c] = w
    for r, v in enumerate([5, 50, 500, 5000], 1):
        s.put(r, c, v, 1)
s.icons('A1:I4')

# A rule's font, number format, fill and border against the cell's own. Column B has the rule, A or D the control.
s = Sheet('Dxf')
for c in range(1, 7):
    s.widths[c] = 16
RICH = ('<is><r><rPr><sz val="11"/><color rgb="FFFF0000"/><rFont val="Calibri"/></rPr><t>red</t></r>'
        '<r><rPr><b/><i/><sz val="11"/><rFont val="Calibri"/></rPr><t> bold</t></r></is>')
BOXED = xf(0, 0, 1)
RED_NEGATIVE = xf(0, 0, 0, 165)
for r, v, style in ((1, RICH, 0), (2, -5, RED_NEGATIVE), (3, 7, 1), (4, 7, 1), (5, 7, 1), (9, 7, 0)):
    s.put(r, 1, v, style)
    s.put(r, 2, v, style)
for r in (7, 11):
    s.put(r, 2, 7, BOXED)
    s.put(r, 4, 7, BOXED)
for r, d in ((1, 0), (2, 0), (3, 2), (4, 3), (5, 6), (7, 4), (9, 5), (11, 7)):
    s.always('B%d' % r, d)

# Printed gridlines round a filled cell, a rule's fill, a bar, a colour scale, a rule that clears nothing.
s = Sheet('Grid')
s.grid = True
for c in range(1, 12):
    s.widths[c] = 8
    for r in range(1, 6):
        s.put(r, c, r * c)
s.put(3, 2, 6, 1)
s.always('D3', 1)
s.bar('F3', x=SOLID)
s.scale('H3', [('num', 0, 'FFFFFF00'), ('num', 50, 'FF00FF00')])
s.always('J3', 2)

# Merged ranges: a bar, an icon, a fill on the anchor alone, a fill on another member alone.
s = Sheet('Merge')
for c in range(1, 7):
    s.widths[c] = 10
for r in (1, 4, 7, 10):
    for rr in (r, r + 1):
        for c in (2, 3):
            s.put(rr, c, 60 if (rr, c) == (r, 2) else None, 1)
    s.merges.append('B%d:C%d' % (r, r + 1))
s.bar('B1:C2', x=SOLID)
s.icons('B4:C5')
s.always('B7', 1)
s.always('C11', 1)

# The colour scale's rounding: 41 steps over channels none of which is trivial.
s = Sheet('Scale')
s.widths[1] = s.widths[2] = 10
for r in range(1, 42):
    s.put(r, 1, r - 1)
    s.put(r, 2, r - 1)
s.scale('A1:A41', [('min', None, 'FF000AFF'), ('max', None, 'FFFFC800')])
s.scale('B1:B41', [('min', None, 'FFF8696B'), ('percentile', 50, 'FFFFEB84'), ('max', None, 'FF63BE7B')])


def sparks(name, width, height, groups, data):
    s = Sheet(name)
    n = max(len(d) for d in data)
    for c in range(1, n + 1):
        s.widths[c] = 6
    s.widths[n + 1] = width
    for r, d in enumerate(data, 1):
        s.heights[r] = height
        for c, v in enumerate(d, 1):
            if v is not None:
                s.put(r, c, v)
        s.put(r, n + 1, None, 1)
    for attrs, rows, colours in groups:
        s.sparkgroup(attrs, [('A%d:%s%d' % (r, col(n), r), '%s%d' % (col(n + 1), r)) for r in rows], colours)


# FS-04 Open 38: the plot box at four cell sizes.
MIXED, POSITIVE, SIGN = [-40, 10, 55, 100, 25, -15], [25, 50, 75, 100, 60, 30], [-1, 1, 1, -1, 0, 1]
NEGATIVE = [-v for v in POSITIVE]
GAP = ' displayEmptyCellsAs="gap"'
for i, (w, h) in enumerate([(10, 15), (20, 30), (40, 90), (60, 160)], 1):
    sparks('Sp%d' % i, w, h, [('type="line"' + GAP, [1], None), ('type="column"' + GAP, [2], None),
                              ('type="stacked" negative="1"' + GAP, [3], None)], [MIXED, POSITIVE, SIGN])

# Opens 40 and 41: which colour a point takes that is several things at once, and the marker's shape.
RUNGS = dict(Series="FF000000", Negative="FFFF0000", Axis="FF808080", Markers="FF00FF00", First="FF0000FF",
             Last="FFFF00FF", High="FF00FFFF", Low="FFFFA500")
ALL = ' markers="1" high="1" low="1" first="1" last="1" negative="1"' + GAP
TIES, ENDS = [-40, 10, 55, 100, 25, -40], [100, 10, 55, 100, 25, 10]
sparks('SpMarks', 60, 90, [('type="line"' + ALL, [1, 2, 3], RUNGS), ('type="column"' + ALL, [4, 5], RUNGS)],
       [TIES, ENDS, [5] * 6, TIES, ENDS])

# Open 39: where the axis is drawn.
RED = dict(Axis="FFFF0000")
AXIS = ' displayXAxis="1"' + GAP
sparks('SpAxis', 60, 60, [('type="line"' + AXIS, [1, 2, 3], RED), ('type="column"' + AXIS, [4, 5, 6], RED),
                          ('type="stacked"' + AXIS, [7], RED)],
       [MIXED, POSITIVE, NEGATIVE, MIXED, POSITIVE, NEGATIVE, SIGN])

# Open 34: an empty cell in a column group.
sparks('SpEmpty', 60, 60, [
    ('type="column"' + GAP, [1], None), ('type="column" displayEmptyCellsAs="span"', [2], None),
    ('type="column"', [3], None), ('type="line" markers="1"' + GAP, [4], None),
    ('type="line" markers="1" displayEmptyCellsAs="span"', [5], None), ('type="line" markers="1"', [6], None),
], [[20, None, 60, 100, None, 40]] * 6)

# Opens 35 and 37: a group axis, a custom axis, right to left.
LOW, HIGH = [10, 20, 30, 40, 50, 60], [50, 60, 70, 80, 90, 100]
CUSTOM = ' minAxisType="custom" maxAxisType="custom" manualMin="0" manualMax="%d"' + GAP
sparks('SpRange', 60, 60, [
    ('type="column" minAxisType="group" maxAxisType="group"' + GAP, [1, 2], None),
    ('type="column"' + CUSTOM % 200, [3], None), ('type="line"' + CUSTOM % 80, [4], None),
    ('type="column" rightToLeft="1"' + GAP, [5], None), ('type="line" rightToLeft="1"' + GAP, [6], None),
], [LOW, HIGH, LOW, HIGH, LOW, LOW])

# What a dxf's fill paints, spelling by spelling.
s = Sheet('DxfFill')
for c, d in enumerate(range(8, 15), 1):
    s.widths[c] = 10
    s.put(1, c, 7)
    s.always('%s1' % col(c), d)

# Bars whose bounds coincide or cross, and what a cell without a number shows of an axis.
s = Sheet('BarEdge')
for c in range(1, 9):
    s.widths[c] = 10
    for r in range(1, 4):
        s.put(r, c, 5, 1)
s.bar('A1:A3', ('min',), ('max',), x=SOLID, show=0)
s.bar('B1:B3', ('min',), ('max',), x=SOLID, show=0, **AUTOS)
s.bar('C1:C3', ('num', 5), ('num', 5), x=SOLID, show=0)
s.bar('D1:D3', ('num', 10), ('num', 0), x=SOLID, show=0)
s.bar('E1:E3', ('min',), ('max',), x=AUTO, show=0, extra=SIGNS, **AUTOS)
for r, v in enumerate([-5, None, 'text'], 1):
    s.put(r, 6, v, 1)
    s.put(r, 7, v, 1)
s.put(4, 6, 5, 1)
s.put(4, 7, 5, 1)
s.bar('F1:F4', ('min',), ('max',), x=AUTO, extra=SIGNS, **AUTOS)
s.bar('G1:G4', ('min',), ('max',), x=MIDDLE, extra=SIGNS)
s.bar('H1:H3', ('min',), ('max',), show=0, classic=None)

# A bar and an icon in one cell; a colour scale under both.
s = Sheet('BarIcon')
for c in range(1, 4):
    s.widths[c] = 14
    for r, v in enumerate([100, 50, 10], 1):
        s.put(r, c, v)
s.scale('C1:C3', [('num', 0, 'FFFFFF00'), ('num', 100, 'FF00FF00')])
s.bar('A1:C3', x=SOLID)
s.icons('A1:B3')

# Open 39's rest: an axis with a zero among values of one sign, and under values that are all equal.
sparks('SpZero', 60, 60, [('type="line"' + AXIS, [1, 2, 3], RED), ('type="column"' + AXIS, [4, 5, 6], RED)],
       [[0, 10, 20, 30, 40, 50], [5] * 6, [-5] * 6] * 2)
sparks('SpWeight', 60, 90, [('type="line" markers="1" lineWeight="%s"%s' % (w, GAP), [r], RUNGS)
                            for r, w in enumerate(['0.25', '0.5', '1', '2.25', '4.5'], 1)], [MIXED] * 5)

# A sparkline whose host is a merged range.
sparks('SpMerge', 10, 30, [('type="column"' + GAP, [1], None)], [POSITIVE, []])
s = sheets[-1]
s.put(1, 8, None, 1)
s.put(2, 7, None, 1)
s.put(2, 8, None, 1)
s.widths[8] = 10
s.merges.append('G1:H2')

# Printed at half size: whether the frame round a bar, an icon and a sparkline is printed at half size too.
sparks('Half', 20, 30, [('type="column"' + GAP, [1], None), ('type="line" markers="1"' + GAP, [2], None)], [POSITIVE, MIXED])
s = sheets[-1]
s.zoom = 50
for c, v in ((8, 100), (9, 50), (10, 50)):
    s.widths[c] = 14
    for r in (1, 2):
        s.put(r, c, v, 1)
s.bar('H1:H2', x=SOLID + ' border="1"', extra='<x14:borderColor rgb="FFFF0000"/>')
s.bar('I1:I2', ('num', -100), x=AUTO, extra=SIGNS)
s.icons('J1:J2')

# Which of the two elements' lengths a bar takes: classic by twin, under each axis.
CLASSIC = (None, (0, 100), (20, 60))
TWIN = ('', 'minLength="0" maxLength="100" ', 'minLength="30" maxLength="70" ')
for name, axis, lo, values in (('LenAuto', 'automatic', -100, [-100, -50, 0, 50, 100]),
                               ('LenPlus', 'automatic', 0, [0, 25, 50, 75, 100]),
                               ('LenMinus', 'automatic', -100, [-100, -75, -50, -25, 0]),
                               ('LenMiddle', 'middle', -100, [-100, -50, 0, 50, 100]),
                               ('LenNone', 'none', 0, [0, 25, 50, 75, 100])):
    s = Sheet(name)
    hi = 0 if name == 'LenMinus' else 100
    for c in range(1, 10):
        s.widths[c] = 12
        for r, v in enumerate(values, 1):
            s.put(r, c, v, 1)
        s.bar('%s1:%s5' % (col(c), col(c)), ('num', lo), ('num', hi), show=0, classic=CLASSIC[(c - 1) // 3],
              x=TWIN[(c - 1) % 3] + 'gradient="0" axisPosition="%s"' % axis, extra=SIGNS)

# A bar's four colours, with one or another of them not stated.
s = Sheet('BarColour')
FOUR = (('border', 'FF00B050'), ('negativeFill', 'FFFF00FF'), ('negativeBorder', 'FFFFC000'), ('axis', 'FF008080'))
OWN = 'negativeBarColorSameAsPositive="0" negativeBarBorderColorSameAsPositive="0"'
for c, (attrs, left) in enumerate([('border="1" ' + OWN, ''), ('border="1" ' + OWN, 'border'), ('border="1" ' + OWN, 'negativeFill'),
                                   ('border="1" ' + OWN, 'negativeBorder'), ('border="1" ' + OWN, 'axis'),
                                   ('border="1" ' + OWN, 'border negativeFill negativeBorder axis'),
                                   ('border="1" negativeBarColorSameAsPositive="1"', ''), ('border="0" ' + OWN, ''),
                                   ('border="0" ' + OWN, 'border negativeBorder'),
                                   ('border="0" negativeBarColorSameAsPositive="1"', 'border negativeFill negativeBorder')], 1):
    s.widths[c] = 12
    for r, v in enumerate([-100, -50, 0, 50, 100], 1):
        s.put(r, c, v, 1)
    s.bar('%s1:%s5' % (col(c), col(c)), ('num', -100), x='minLength="0" maxLength="100" gradient="0" ' + attrs, show=0,
          extra=''.join('<x14:%sColor rgb="%s"/>' % (k, v) for k, v in FOUR if k not in left.split()))

# A twin whose range is another one than its rule's.
s = Sheet('TwinRange')
for c, other in enumerate(('A1:A3', 'Z1:Z5'), 1):
    s.widths[c] = 12
    for r, v in enumerate([20, 40, 60, 80, 100], 1):
        s.put(r, c, v, 1)
    s.bar('%s1:%s5' % (col(c), col(c)), x=SOLID, show=0, xref=other)

# A rule type that writes its own formula: without one, with one that says something else, with its own.
# The first cell is what the type names, the second is what the other formula names.
s = Sheet('Formula')
NAMED = (('containsText', 'operator="containsText" text="AL"', 'ALPHA', 'x', 'NOT(ISERROR(SEARCH("AL",%s)))'),
         ('notContainsText', 'operator="notContains" text="x"', 'ALPHA', 'x', 'ISERROR(SEARCH("x",%s))'),
         ('beginsWith', 'operator="beginsWith" text="AL"', 'ALPHA', 'x', 'LEFT(%s,2)="AL"'),
         ('endsWith', 'operator="endsWith" text="HA"', 'ALPHA', 'x', 'RIGHT(%s,2)="HA"'),
         ('containsBlanks', '', None, 'x', 'LEN(TRIM(%s))=0'),
         ('notContainsBlanks', '', 'ALPHA', None, 'LEN(TRIM(%s))&gt;0'),
         ('containsErrors', '', ('e', '#N/A'), 'x', 'ISERROR(%s)'),
         ('notContainsErrors', '', 'ALPHA', ('e', '#N/A'), 'NOT(ISERROR(%s))'),
         ('timePeriod', 'timePeriod="today"', ('f', 'TODAY()'), 'x', 'FLOOR(%s,1)=TODAY()'))
for c, (kind, attrs, first, second, own) in enumerate(NAMED, 1):
    s.widths[c] = 8
    for block, body in enumerate(('', '<formula>NOT(%s)</formula>' % own, '<formula>%s</formula>' % own)):
        top = '%s%d' % (col(c), 1 + 3 * block)
        s.put(1 + 3 * block, c, first)
        s.put(2 + 3 * block, c, second)
        s.rule('%s:%s%d' % (top, col(c), 2 + 3 * block), body.replace('%s', top), 'type="%s" dxfId="1" %s' % (kind, attrs))

# The same rules, each with its own formula, over one cell of every kind.
s = Sheet('Kinds')
KINDS = ['ALPHA', 'x', ('e', '#N/A'), ('b', 1), 2024, None, '<is><t xml:space="preserve"> </t></is>', '<is><t></t></is>']
FIND, SAME_AS = 'SEARCH("%s",{0})', '{0}({1},LEN("%s"))="%s"'
RULES = ([('containsText', t, 'NOT(ISERROR(' + FIND % t + '))') for t in ('AL', 'TRUE', '#N/A', '', 'A*H', 'A?P', '20', 'A~*')]
         + [('notContainsText', t, 'ISERROR(' + FIND % t + ')') for t in ('AL', '')]
         + [('beginsWith', t, SAME_AS.format('LEFT', '{0}') % (t, t)) for t in ('20', '', 'al')]
         + [('endsWith', t, SAME_AS.format('RIGHT', '{0}') % (t, t)) for t in ('24', 'TRUE')]
         + [('containsBlanks', None, 'LEN(TRIM({0}))=0'), ('notContainsBlanks', None, 'LEN(TRIM({0}))&gt;0'),
            ('containsErrors', None, 'ISERROR({0})'), ('notContainsErrors', None, 'NOT(ISERROR({0}))')])
for c, (kind, text, own) in enumerate(RULES, 1):
    s.widths[c] = 6
    for r, v in enumerate(KINDS, 1):
        s.put(r, c, v)
    s.rule('%s1:%s8' % (col(c), col(c)), '<formula>%s</formula>' % own.format(col(c) + '1'),
           'type="%s" dxfId="1"%s' % (kind, '' if text is None else ' operator="%s" text="%s"' % (
               kind.replace('notContainsText', 'notContains'), text)))

# A colour scale whose thresholds are not in order.
s = Sheet('ScaleCross')
TWO, THREE = ('FFFF0000', 'FF0000FF'), ('FFFF0000', 'FF00FF00', 'FF0000FF')
for c, (stops, colours) in enumerate([((100, 0), TWO), ((0, 80, 40), THREE), ((20, 5, 60), THREE), ((90, 50, 10), THREE)], 1):
    for r, v in enumerate([0, 5, 10, 20, 40, 50, 60, 80, 90, 100], 1):
        s.put(r, c, v)
    s.scale('%s1:%s10' % (col(c), col(c)), [('num', t, rgb) for t, rgb in zip(stops, colours)])

# What counts as the same value.
s = Sheet('Same')
SAME = [(('e', '#N/A'), ('e', '#N/A')), (('e', '#N/A'), ('e', '#DIV/0!')), (('b', 1), ('b', 1)), ('1e0', 1), ('50%', 0.5),
        ('1,000', 1000), ('$1', 1), ('(5)', -5), ('1/1/2024', 45292), (' 1', 1), ('a ', 'a'), ('a*', 'ab'), ('<is><t></t></is>', None),
        ('<is><t></t></is>', '<is><t></t></is>'), (0, None), ('0', 0), ('-0', 0), ('TRUE', ('b', 1)), ('#N/A', ('e', '#N/A')),
        ('<is><t xml:space="preserve">a </t></is>', 'a'), ('a?', 'ab'), ('a~*', 'a*'), ('&lt;5', 3), ('=a', 'a'), ('TRUE', 'true')]
for c, (a, b) in enumerate(SAME, 1):
    s.widths[c] = 6
    s.put(1, c, a)
    s.put(2, c, b)
    s.put(3, c, 77 if c != 12 else 'q')
    s.rule('%s1:%s3' % (col(c), col(c)), '', 'type="duplicateValues" dxfId="1"')

# A rule over blank cells round the only value of the sheet.
s = Sheet('Blank')
s.put(4, 4, 5)
s.rule('B2:F7', '<formula>7</formula>', 'type="cellIs" operator="notEqual" dxfId="1"')

# Where the printed block begins when nothing is in the first rows and columns: a value alone, a value
# with a filled cell before it, a sparkline alone, a rule over blank cells before and after the value.
s = Sheet('LeadValue')
s.put(4, 4, 5)
s = Sheet('LeadFill')
s.put(4, 4, 5)
s.put(2, 2, None, 1)
s.put(6, 6, None, 1)
s = Sheet('LeadSpark')
s.heights[3] = 30
for c in range(4, 8):
    s.put(3, c, c)
s.sparkgroup('type="column"' + GAP, [('D3:G3', 'I5')])
s = Sheet('LeadRule')
s.put(4, 4, 5)
s.put(2, 6, None, 0)
s.rule('A1:H9', '<formula>7</formula>', 'type="cellIs" operator="notEqual" dxfId="1"')

# Where the printed block ends after an empty text: a formula's, and one the cell states.
for name, last in (('EndFormula', ('f', '""')), ('EndText', '<is><t></t></is>')):
    s = Sheet(name)
    s.put(2, 2, 5)
    s.put(4, 4, last)
    s.always('A1:H9', 1)

# A colour scale's, a bar's and an icon's rule over the blank cells before the value paint nothing there.
s = Sheet('LeadScale')
s.put(4, 4, 5)
s.scale('A1:H9', [('num', 0, 'FFFFFF00'), ('num', 10, 'FF00FF00')])

# A sparkline whose group states no colour, or only the first.
NONE = dict.fromkeys(RUNGS)
FIRST = dict(NONE, Series='FF1F77B4')
sparks('SpColour', 60, 60, [('type="line"' + ALL + ' displayXAxis="1"', [1], NONE), ('type="line"' + ALL + ' displayXAxis="1"', [2], FIRST),
                            ('type="column" negative="1" displayXAxis="1"' + GAP, [3], NONE),
                            ('type="column" negative="1" high="1" displayXAxis="1"' + GAP, [4], FIRST),
                            ('type="stacked" negative="1" displayXAxis="1"' + GAP, [5], NONE),
                            ('type="stacked" negative="1" displayXAxis="1"' + GAP, [6], FIRST)], [MIXED] * 4 + [SIGN] * 2)

# An icon set stated with more or fewer thresholds than it has icons, and one Excel's classic element does
# not know. Values from below zero to the highest.
s = Sheet('IconCount')
PERCENT = lambda *t: [('percent', v, 1) for v in t]
for c, (name, steps) in enumerate([('4Rating', PERCENT(0, 33, 67)), ('4Rating', PERCENT(0)), ('4Rating', PERCENT(0, 33)),
                                   ('5Arrows', PERCENT(0, 33, 67)), ('3Arrows', PERCENT(0, 25, 50, 75)),
                                   ('4Rating', [('num', -100, 1), ('num', 10, 1), ('num', 60, 1)]),
                                   ('3Triangles', PERCENT(0, 33, 67)), ('5Boxes', PERCENT(0, 20, 40, 60, 80)),
                                   ('7Bogus', PERCENT(0, 25, 50, 75)), ('3Stars', PERCENT(0, 50)),
                                   ('5Quarters', PERCENT(0, 20, 40, 60))], 1):
    s.widths[c] = 8
    for r, v in enumerate([-100, -50, -1, 0, 1, 25, 50, 100], 1):
        s.put(r, c, v)
    s.rule('%s1:%s8' % (col(c), col(c)), '<iconSet iconSet="%s">%s</iconSet>' % (name, ''.join(
        '<cfvo type="%s" val="%s"%s/>' % (t, v, '' if gte else ' gte="0"') for t, v, gte in steps)), 'type="iconSet"')

# A rule's edge, red, against the neighbour's own edge, blue, and against another rule's, green. Every pair
# of five styles: rows 2 and 3 the rule above, rows 5 and 6 below, rows 8 and 9 a rule on both sides; and
# from row 11 the rule on the left and on the right.
s = Sheet('RuleEdge')
STYLES = ('hair', 'dotted', 'thin', 'medium', 'double')
RED_EDGE = lambda style, side: dxf('<border>%s</border>' % edges(style, 'FFFF0000', (side,)))
OWN_EDGE = lambda style, side: xf(fill=0, border=border(style, 'FF0000FF', side))
s.widths[1] = 1
for n, (ruled, own) in enumerate((a, b) for a in STYLES for b in STYLES):
    c = 2 + 2 * n
    s.widths[c], s.widths[c + 1] = 1.7, 1
    s.always('%s2' % col(c), RED_EDGE(ruled, 'bottom'))
    s.put(3, c, None, OWN_EDGE(own, 'top'))
    s.put(5, c, None, OWN_EDGE(own, 'bottom'))
    s.always('%s6' % col(c), RED_EDGE(ruled, 'top'))
    s.always('%s8' % col(c), RED_EDGE(ruled, 'bottom'))
    s.always('%s9' % col(c), dxf('<border>%s</border>' % edges(own, 'FF00B050', ('top',))))
    r = 11 + n
    s.always('B%d' % r, RED_EDGE(ruled, 'right'))
    s.put(r, 3, None, OWN_EDGE(own, 'left'))
    s.put(r, 6, None, OWN_EDGE(own, 'right'))
    s.always('G%d' % r, RED_EDGE(ruled, 'left'))
s.put(40, 52, 1)

# Bars over values that are all one number, at each axis, with Excel's lengths and with the classic ones.
SIGNED = '<x14:negativeFillColor rgb="FFFF0000"/><x14:axisColor rgb="FF000000"/>'
AXES = ('none', 'automatic', 'middle')
s = Sheet('BarEqual')
for c, (v, lengths, axis) in enumerate([(v, n, a) for v in (0, 7, -7) for n in ((0, 100), (10, 90)) for a in AXES], 1):
    s.widths[c] = 7
    for r in (1, 2):
        s.put(r, c, v, 1)
    s.bar('%s1:%s2' % (col(c), col(c)), ('min',), ('max',), classic=lengths, show=0, extra=SIGNED,
          x='minLength="%d" maxLength="%d" gradient="0" axisPosition="%s"' % (lengths + (axis,)))

# Bars whose two bounds are one number, or stand the wrong way round. Three axes to each pair.
CROSSED = [(5, 5), (8, 2), (-5, -5), (-2, -8), (8, -2), (0, 0)]
for name, lengths in (('BarCross', (0, 100)), ('BarCrossShort', (10, 90))):
    s = Sheet(name)
    for c, (lo, hi, axis) in enumerate([pair + (a,) for pair in CROSSED for a in AXES], 1):
        s.widths[c] = 7
        for r, v in enumerate((-10, -8, -5, -2, 0, 2, 5, 8, 10), 1):
            s.put(r, c, v, 1)
        s.bar('%s1:%s9' % (col(c), col(c)), ('num', lo), ('num', hi), classic=lengths, show=0, extra=SIGNED,
              x='minLength="%d" maxLength="%d" gradient="0" axisPosition="%s"' % (lengths + (axis,)))

# Bars whose greatest length is more than the cell, and whose least is more than their greatest.
s = Sheet('BarLong')
LONGS = [((0, 150), 'none', -100), ((0, 150), 'automatic', -100), ((0, 150), 'automatic', 0), ((0, 150), 'automatic', 20), ((0, 150), 'middle', -100),
         ((90, 10), 'none', -100), ((90, 10), 'automatic', -100), ((90, 10), 'automatic', 0), ((90, 10), 'automatic', 20), ((90, 10), 'middle', -100)]
for c, (lengths, axis, lo) in enumerate(LONGS, 1):
    s.widths[2 * c - 1], s.widths[2 * c] = 7, 4
    for r, v in enumerate([-100, -50, 0, 20, 50, 100], 1):
        s.put(r, 2 * c - 1, v, 1)
    s.bar('%s1:%s6' % (col(2 * c - 1), col(2 * c - 1)), ('num', lo), classic=lengths, show=0, extra=SIGNED,
          x='minLength="%d" maxLength="%d" gradient="0" axisPosition="%s"' % (lengths + (axis,)))

# The hatched fills of a dxf, red on white.
HATCHES = ('gray0625', 'gray125', 'lightGray', 'mediumGray', 'darkGray', 'lightHorizontal', 'lightVertical', 'lightDown', 'lightUp',
           'lightGrid', 'lightTrellis', 'darkHorizontal', 'darkVertical', 'darkDown', 'darkUp', 'darkGrid', 'darkTrellis')
PATTERN = lambda kind, colours='': dxf('<fill><patternFill%s>%s</patternFill></fill>' % (kind and ' patternType="%s"' % kind, colours))
YELLOW = '<bgColor rgb="FFFFFF00"/>'
s = Sheet('Hatch')
for c, kind in enumerate(HATCHES, 1):
    s.widths[c] = 7
    s.put(1, c, 7)
    s.always('%s1' % col(c), PATTERN(kind, FG + '<bgColor rgb="FFFFFFFF"/>'))

# ... and over a cell that has a fill of its own: none, solid, solid with a second colour, hatched, a gradient.
s = Sheet('HatchOwn')
OWNED = (0, fill('<patternFill patternType="solid"><fgColor rgb="FF00B0F0"/></patternFill>'),
         fill('<patternFill patternType="solid"><fgColor rgb="FF00B0F0"/><bgColor rgb="FFFFC000"/></patternFill>'),
         fill('<patternFill patternType="lightVertical"><fgColor rgb="FF00B050"/><bgColor rgb="FFFFC000"/></patternFill>'),
         fill('<gradientFill><stop position="0"><color rgb="FF00B0F0"/></stop><stop position="1"><color rgb="FF00B050"/></stop></gradientFill>'))
STATED = [('lightUp', ''), ('lightUp', FG), ('lightUp', YELLOW), ('lightUp', FG + YELLOW), ('darkGray', ''), ('solid', ''), ('solid', FG),
          ('solid', YELLOW), ('', ''), ('', FG), ('', YELLOW), ('none', ''), ('none', YELLOW)]
for c, (kind, colours) in enumerate(STATED, 1):
    s.widths[c] = 8
    for r, own in enumerate(OWNED, 1):
        s.put(r, c, 7, xf(fill=own))
    s.always('%s1:%s%d' % (col(c), col(c), len(OWNED)), PATTERN(kind, colours))

# Two rules that state a part of a fill each, the first of a pair before the second; and a hatch and a colour scale.
s = Sheet('HatchTwo')
PAIRS = [(('lightUp', ''), ('', YELLOW)), (('', YELLOW), ('lightUp', FG)), (('lightUp', FG), ('', YELLOW)), (('', FG), ('lightUp', '')),
         (('lightUp', ''), ('darkGrid', FG + YELLOW)), (('solid', ''), ('lightUp', FG + YELLOW)),
         (('', YELLOW), ('darkGrid', FG + '<bgColor rgb="FF00B0F0"/>')), (('lightUp', ''), None), (None, ('lightUp', ''))]
for c, pair in enumerate(PAIRS, 1):
    s.widths[c] = 8
    s.put(1, c, 7)
    for part in pair:
        if part is None:
            s.scale('%s1' % col(c), [('num', 0, 'FFFFFF00'), ('num', 10, 'FFFFFF00')])
        else:
            s.always('%s1' % col(c), PATTERN(*part))

# ... and a rule that clears a fill, a colour scale and a gradient among them, over no fill, a solid one and a hatched one.
BLUE = '<bgColor rgb="FF00B0F0"/>'
STOPS = dxf('<fill><gradientFill><stop position="0"><color rgb="FFFF99CC"/></stop><stop position="1"><color rgb="FFFF99CC"/></stop></gradientFill></fill>')
MORE = [(('', YELLOW), ('none', '')), (('', YELLOW), ('none', FG + BLUE)), (('none', ''), ('', YELLOW)), (('lightUp', ''), ('none', '')),
        (None, ('none', '')), (('none', ''), None), (None, ('', BLUE)), (None, ('solid', BLUE)), (('', BLUE), None), (('solid', ''), None),
        (None,), (STOPS, ('lightUp', '')), (('lightUp', ''), STOPS), (STOPS, ('', YELLOW)), (('', YELLOW), STOPS), (STOPS,)]
CLEAR = [(('none', ''), ('lightUp', '')), (('none', ''), ('lightUp', FG + YELLOW)), (('none', ''), ('lightUp', FG)), (('none', ''), ('', FG)),
         (('none', ''), ('solid', BLUE)), (('none', ''), ('solid', '')), (('none', ''), STOPS), (('', FG), ('none', '')),
         (None, ('none', ''), ('', BLUE)), (('none', ''), None, ('', BLUE)), (('', BLUE), ('none', ''), None), (None, STOPS), (STOPS, None),
         (None, ('none', YELLOW)), (('', YELLOW), ('solid', '')), (('', YELLOW), ('solid', BLUE)), (('none', ''),), (('none', BLUE), ('', YELLOW))]
for name, cases in (('HatchMore', MORE), ('HatchNone', CLEAR)):
    s = Sheet(name)
    for c, rules in enumerate(cases, 1):
        s.widths[c] = 7
        for r in range(3):
            s.put(r + 1, c, 7, xf(fill=OWNED[(0, 1, 3)[r]]))
        where = '%s1:%s3' % (col(c), col(c))
        for part in rules:
            if part is None:
                s.scale(where, [('num', 0, 'FFFFFF00'), ('num', 10, 'FFFFFF00')])
            else:
                s.always(where, part if isinstance(part, int) else PATTERN(*part))

# An icon that stands alone, under eleven alignments and three font sizes, and in narrow columns; row 4 has its value.
ALIGNED = ['', align('left'), align('center'), align('right'), align('centerContinuous'), align('fill'), align('justify'),
           align('distributed'), align('left', '', 1), align('right', '', 1), align('center', 'center')]
ALONE = '<iconSet%s>' + ''.join('<cfvo type="percent" val="%d"/>' % v for v in (0, 33, 67)) + '</iconSet>'
s = Sheet('IconAlone')
for c in range(1, len(ALIGNED) + 1):
    s.widths[c] = 10
for r, size in enumerate((8, 11, 18, 11), 1):
    s.heights[r] = 30
    for c, a in enumerate(ALIGNED, 1):
        s.put(r, c, 50, xf(font(size), 2, 0, 0, a))
s.rule('A1:K3', ALONE % ' showValue="0"', 'type="iconSet"')
s.rule('A4:K4', ALONE % '', 'type="iconSet"')
s = Sheet('IconAloneW')
for c, w in enumerate((1, 1.5, 2, 3, 5), 1):
    s.widths[c] = w
    for r, a in enumerate(('center', 'right'), 1):
        s.put(r, c, 50, xf(0, 2, 0, 0, align(a)))
s.rule('A1:E2', ALONE % ' showValue="0"', 'type="iconSet"')

# A bar and an icon on one cell, or two of a kind: which of them decides that the value is not shown. In rows 1 to
# 3 the first of a list comes first in the file and in priority. In rows 5 to 7 it is still the first of the file, and
# the number is its priority: the other order in four columns, the same number twice in the next four.
s = Sheet('TwoHide')
ORDERS = [('b1', 'i0'), ('b0', 'i1'), ('i0', 'b1'), ('i1', 'b0'), ('b1', 'b0'), ('b0', 'b1'), ('i1', 'i0'), ('i0', 'i1'), ('b1', 'i1', 'b0')]
OTHER = [('b12', 'i01'), ('b02', 'i11'), ('i02', 'b11'), ('i12', 'b01'), ('b11', 'i01'), ('b01', 'i11'), ('i01', 'b11'), ('i11', 'b01')]
for top, orders in ((1, ORDERS), (5, OTHER)):
    for c, order in enumerate(orders, 1):
        s.widths[c] = 9
        for r, a in enumerate(('', align('left'), align('center')), top):
            s.put(r, c, 50, xf(0, 2, 0, 0, a))
        where, base = '%s%d:%s%d' % (col(c), top, col(c), top + 2), s.prio
        for kind, show, *priority in order:
            if priority:
                s.prio = base + int(priority[0]) - 1
            if kind == 'b':
                s.bar(where, x=SOLID, show=int(show))
            else:
                s.rule(where, ALONE % ('' if int(show) else ' showValue="0"'), 'type="iconSet"')
        s.prio = base + len(order)

# Which cells an average, a standard deviation and a top ten mark, with an error, a text or a boolean among the values.
s = Sheet('Average')
MARKS = ['', 'aboveAverage="0" stdDev="1"', 'stdDev="1"', 'aboveAverage="0"', 'rank="3"', 'rank="30" percent="1"']
for c, (attrs, more) in enumerate([(a, m) for a in MARKS for m in (None, ('e', '#N/A'), 'text', ('b', 1))], 1):
    s.widths[c] = 5
    for r, v in enumerate([10, 19, 30, 40, 50, 61, 70, more], 1):
        if v is not None:
            s.put(r, c, v)
    s.rule('%s1:%s8' % (col(c), col(c)), '', 'type="%s" dxfId="1" %s' % ('top10' if 'rank' in attrs else 'aboveAverage', attrs))
# ... and over one value, and over values that are all equal.
s = Sheet('AverageFew')
FEW = ['stdDev="1" equalAverage="1"', 'aboveAverage="0" stdDev="1" equalAverage="1"', 'stdDev="1"', 'aboveAverage="0" stdDev="1"', 'equalAverage="1"', '']
for c, (attrs, values) in enumerate([(a, v) for a in FEW for v in ([5], [5, 5, 5])], 1):
    s.widths[c] = 5
    for r, v in enumerate(values, 1):
        s.put(r, c, v)
    s.rule('%s1:%s4' % (col(c), col(c)), '', 'type="aboveAverage" dxfId="1" ' + attrs)

# ... and where a value stands on the bound itself: the mean is 5 and the deviation 2, or 0 and 1.
s = Sheet('AverageEdge')
for c, (attrs, values) in enumerate([('stdDev="1"', [2, 4, 4, 4, 5, 5, 7, 9]), ('stdDev="2"', [2, 4, 4, 4, 5, 5, 7, 9]),
                                     ('aboveAverage="0" stdDev="1"', [8, 6, 6, 6, 5, 5, 3, 1]), ('aboveAverage="0" stdDev="2"', [8, 6, 6, 6, 5, 5, 3, 1]),
                                     ('stdDev="1"', [-1, 1]), ('aboveAverage="0" stdDev="1"', [-1, 1])], 1):
    s.widths[c] = 5
    for r, v in enumerate(values, 1):
        s.put(r, c, v)
    s.rule('%s1:%s8' % (col(c), col(c)), '', 'type="aboveAverage" dxfId="1" ' + attrs)

# A tilde before an ordinary character: in a text rule, and in the duplicates.
s = Sheet('Tilde')
for c, t in enumerate(('A~L', 'x~', '~x', 'A~~L', '~', '~~', 'A~*L', '~A~L', 'A~'), 1):
    for r, v in enumerate(('AL', 'A~L', 'A~~L', 'A*L', 'x~'), 1):
        s.put(r, c, v)
    s.rule('%s1:%s5' % (col(c), col(c)), '<formula>NOT(ISERROR(SEARCH("%s",%s1)))</formula>' % (t, col(c)),
           'type="containsText" dxfId="1" operator="containsText" text="%s"' % t)
s = Sheet('TildeSame')
for c, (a, b) in enumerate([('~10', '~10'), ('~a', 'a'), ('a~', 'a~'), ('a~', 'a'), ('~', '~'), ('a~b', 'a~b'), ('a~b', 'ab')], 1):
    s.put(1, c, a)
    s.put(2, c, b)
    s.put(3, c, 'q')
    s.rule('%s1:%s3' % (col(c), col(c)), '', 'type="duplicateValues" dxfId="1"')


class Charts:
    """A sheet of small charts, a case to a row: the data in A:F, the chart in G, its name in I, and the
    dates of a case, if it has any, in the row below."""

    def __init__(self, name):
        self.s, self.r = Sheet(name), 0
        for c in range(1, 7):
            self.s.widths[c] = 6
        self.s.widths[7] = self.s.widths[8] = 40

    def row(self, values, height=60):
        self.r += 1
        self.s.heights[self.r] = height
        for c, v in enumerate(values, 1):
            if v is not None:
                self.s.put(self.r, c, v)
        if height > 15:
            self.s.put(self.r, 7, None, 1)
        return 'A%d:F%d' % (self.r, self.r)

    def case(self, name, attrs, rows, dates=None):
        """dates: a list of them, or a range as text."""
        items = [(self.row(values), 'G%d' % self.r) for values in rows]
        self.s.put(self.r, 9, name)
        if isinstance(dates, list):
            dates = self.row(dates, 15)
        self.s.sparkgroup(attrs, items, dict(RUNGS, Series='FF376092'), dates)


LINE, COLUMN, STACKED = 'type="line" markers="1"' + AXIS, 'type="column"' + AXIS, 'type="stacked" negative="1"' + AXIS
FIVES, SEVENS, ZEROS = [5] * 6, [7] * 6, [0] * 6
FALLING = [-v for v in LOW]


def ends(low=None, high=None):
    return ''.join(' %sAxisType="custom" manual%s="%s"' % (k.lower(), k, v) for k, v in (('Min', low), ('Max', high)) if v is not None)


# Open 35: one axis for a group, whole and one end alone.
SHARED = ' minAxisType="group" maxAxisType="group"'
b = Charts('SpGroup')
for kind in (COLUMN, LINE):
    b.case('shared', kind + SHARED, [LOW, HIGH])
    b.case('shared, one below zero', kind + SHARED, [MIXED, LOW])
    b.case('shared, both below zero', kind + SHARED, [FALLING, [v - 40 for v in FALLING]])
    b.case('lower end', kind + ' minAxisType="group"', [LOW, HIGH])
    b.case('upper end', kind + ' maxAxisType="group"', [LOW, HIGH])
    b.case('all one number', kind + SHARED, [FIVES, SEVENS])
    b.case('one without values', kind + SHARED, [LOW, [None] * 6])
b.case('win and loss', STACKED + SHARED, [MIXED, LOW])

# One shared end where a blank cell counts as zero, and what takes the zero away again.
b = Charts('SpEnd')
NA = ('e', '#N/A')
UPPER, LOWER = ' maxAxisType="group"', ' minAxisType="group"'
SPREAD = [46000 + d for d in (0, 1, 2, 5, 9, 10)]
for kind in ('type="column" displayXAxis="1"', 'type="line" markers="1" displayXAxis="1"'):
    for name, attrs, rows in [
            ('lower end', LOWER, [LOW]), ('upper end, all below zero', UPPER, [FALLING]), ('lower end of two', LOWER, [LOW, HIGH]),
            ('lower end, gap', LOWER + GAP, [LOW]), ('lower end, span', LOWER + ' displayEmptyCellsAs="span"', [LOW]), ('both ends', SHARED, [LOW]),
            ('lower end, upper one 200', LOWER + ends(high=200), [LOW]), ('upper end, lower one -200', UPPER + ends(-200), [FALLING]),
            ('lower end, upper one 0', LOWER + ends(high=0), [LOW]), ('upper end, lower one 0', UPPER + ends(0), [FALLING]),
            ('lower end, upper one 0, below zero', LOWER + ends(high=0), [FALLING]), ('lower end, upper one -5', LOWER + ends(high=-5), [LOW]),
            ('lower end, one of #N/A alone', LOWER, [LOW, [NA] * 6]), ('the same, #N/A first', LOWER, [[NA] * 6, LOW]),
            ('of three one is #N/A', LOWER, [LOW, HIGH, [NA] * 6]), ('upper end, one of #N/A alone', UPPER, [FALLING, [NA] * 6]),
            ('lower end, one of blanks alone', LOWER, [HIGH, [None] * 6]), ('lower end, #N/A among the values', LOWER, [LOW, [50, NA, 70, 80, 90, 100]]),
            ('lower end, two values at the end of #N/A', LOWER, [HIGH, [NA, NA, NA, NA, 90, 100]]), ('both ends, one of #N/A alone', SHARED, [LOW, [NA] * 6])]:
        b.case(name, kind + attrs, rows)
    b.case('at dates', kind + LOWER + ' dateAxis="1"', [LOW], SPREAD)
# The same over values of another sheet, in rows so low that the screen shows them all: * is a chart whose values
# stand beside it. Without the screen Excel leaves some of them out.
b, away = Charts('SpEndAway'), Sheet('SpEndData')
for r, values in enumerate([LOW, HIGH, FALLING, [NA] * 6, SPREAD], 1):
    for c, v in enumerate(values, 1):
        away.put(r, c, v)
kind = 'type="column" displayXAxis="1"'
for name, attrs, items, dates in [
        ('lower end', LOWER, [1], None), ('lower end of two', LOWER, [1, 2], None), ('upper end, all below zero', UPPER, [3], None),
        ('lower end, gap', LOWER + GAP, [1], None), ('both ends', SHARED, [1], None), ('lower end, upper one 200', LOWER + ends(high=200), [1], None),
        ('lower end, * with it', LOWER, [1, '*'], None), ('lower end, #N/A alone last', LOWER, [1, 4], None), ('lower end, #N/A alone first', LOWER, [4, 1], None),
        ('at dates of that sheet', LOWER + ' dateAxis="1"', [1], 'SpEndData!A5:F5'), ('at dates beside the chart', LOWER + ' dateAxis="1"', [1], SPREAD)]:
    hosts = []
    for item in items:
        here = b.row(HIGH if item == '*' else [], 30)
        hosts.append((here if item == '*' else 'SpEndData!A%d:F%d' % (item, item), 'G%d' % b.r))
    b.s.put(b.r, 9, name)
    b.s.sparkgroup(kind + attrs, hosts, dict(RUNGS, Series='FF376092'), b.row(dates, 15) if isinstance(dates, list) else dates)

# The negative points of a line, alone and beside each of the other marks, and past a stated end.
b = Charts('SpNegative')
for flags in ('', ' high="1"', ' low="1"', ' first="1"', ' last="1"', ' markers="1"'):
    b.case('negative' + flags.replace('"', ''), 'type="line" negative="1"' + flags + GAP, [MIXED])
b.case('below a stated end', 'type="line" negative="1"' + GAP + ends(-20), [MIXED])
b.case('a zero', 'type="line" negative="1"' + GAP, [[10, 0, -5, 0, 5, -10]])
b.case('without the colour', 'type="line" negative="1"' + GAP, [MIXED])
b.s.spark[-1] = b.s.spark[-1].replace('<x14:colorNegative rgb="FFFF0000"/>', '')

# Open 35: stated ends, with values inside, at, below and above them, and ends that are one number or crossed.
b = Charts('SpCustom')
for kind in (COLUMN, LINE):
    for low, high, values in ((0, 200, LOW), (0, None, LOW), (None, 100, LOW), (30, 200, LOW), (0, 35, LOW), (25, 45, LOW), (-50, 100, LOW),
                              (None, 0, FALLING), (-80, -5, FALLING), (100, 200, LOW), (20, 100, MIXED), (-100, -5, MIXED), (60, 10, LOW),
                              (200, None, LOW), (None, 5, LOW), (0, None, FIVES), (5, None, FIVES), (None, 5, FIVES), (5, 5, FIVES),
                              (None, 10, FIVES), (0, None, ZEROS), (None, 0, ZEROS), (0, 0, ZEROS), (0, None, [-5, -4, -3, -2, -1, 0]),
                              (None, 0, [5, 4, 3, 2, 1, 0]), (0, 0, LOW)):
        b.case('%s to %s' % (low, high), kind + ends(low, high), [values])
b.case('type without a number', COLUMN + ' minAxisType="custom"', [LOW])
b.case('numbers without the type', COLUMN + ' manualMin="-50" manualMax="200"', [LOW])
b.case('win and loss', STACKED + ends(0, 200), [MIXED])

# Open 37: from right to left, with a gap, with dates.
b = Charts('SpRight')
FIRST_LAST = ' first="1" last="1" rightToLeft="1"'
b.case('columns', COLUMN + FIRST_LAST, [LOW])
b.case('line', LINE + FIRST_LAST, [[10, 20, None, 40, 50, 60]])
b.case('win and loss', STACKED + FIRST_LAST, [MIXED])
b.case('columns at dates', COLUMN + FIRST_LAST + ' dateAxis="1"', [LOW], SPREAD)
b.case('line at dates', LINE + FIRST_LAST + ' dateAxis="1"', [LOW], SPREAD)

# Open 36: the unit of a date axis, what a point without a date, twice at a date or out of order does.
b = Charts('SpDate')
DATED = ' dateAxis="1" first="1" last="1"'
JAN = 45658  # 1 January 2025
days = lambda *d: [None if v is None else v if isinstance(v, (str, tuple)) else JAN + v for v in d]
for name, dates in [('days', days(0, 1, 2, 5, 9, 10)), ('weeks', days(0, 7, 14, 21, 28, 35)), ('27 days', days(0, 27, 54, 81, 108, 135)),
                    ('28 days', days(0, 28, 56, 84, 112, 140)), ('first of months', days(0, 31, 59, 90, 120, 151)),
                    ('last of months', days(30, 58, 89, 119, 150, 180)), ('one pair a day apart', days(0, 31, 59, 90, 120, 121)),
                    ('quarters', days(0, 90, 181, 273, 365, 455)), ('364 days', days(0, 364, 728, 1092, 1456, 1820)),
                    ('years', days(0, 365, 730, 1095, 1461, 1826)), ('years and a gap', days(0, 365, 730, 1095, 1461, 3287)),
                    ('hours', days(0, .1, .2, .3, .4, .5)), ('28 days with hours', days(.75, 28.75, 59, 90, 120, 151)),
                    ('28 days less an hour', days(.75, 28.7, 59.9, 90.9, 121, 151.9)), ('out of order', days(5, 0, 3, 1, 9, 7)),
                    ('twice at a date', days(0, 0, 1, 1, 2, 2)), ('all at one', days(3, 3, 3, 3, 3, 3)), ('one without', days(0, 1, None, 3, 4, 5)),
                    ('one a text', days(0, 1, 'text', 3, 4, 5)), ('one TRUE', days(0, 1, ('b', 1), 3, 4, 5)),
                    ('one #N/A', days(0, 1, ('e', '#N/A'), 3, 4, 5)), ('none', [None] * 6), ('one alone', days(0, None, None, None, None, None)),
                    ('serials from 0', [0, 31, 60, 91, 121, 152]), ('below 0', [-61, -31, 0, 31, 60, 91]),
                    ('last day of 9999', [JAN, JAN + 1, 2958465, None, None, None])]:
    b.case(name, COLUMN + DATED, [[30, 20, 60, 40, 50, 10]], dates)
b.case('line', LINE + DATED, [[30, 20, 60, 40, 50, 10]], days(0, 1, 2, 5, 9, 10))
b.case('line, no value at both ends', LINE + DATED, [[None, 20, 10, 40, 30, None]], days(0, 1, 2, 5, 9, 10))
b.case('no range of dates', COLUMN + DATED, [LOW])
b.case('a range without the flag', COLUMN, [LOW], days(0, 1, 2, 5, 9, 10))
b.case('shared axis, the 600 without a date', COLUMN + DATED + SHARED, [LOW, [1, 2, 3, 4, 5, 600]], days(0, 1, 2, 3, 4, None))

# What a cell without a number counts for, and the first and the last point when they have no value.
b = Charts('SpKinds')
for name, v in [('text', 'abc'), ('empty text', '<is><t></t></is>'), ('digits', '55'), ('TRUE', ('b', 1)), ('FALSE', ('b', 0)), ('#N/A', ('e', '#N/A')),
                ('#DIV/0!', ('e', '#DIV/0!')), ('blank', None)]:
    for kind in ('type="line" markers="1" low="1"', 'type="column" low="1"', 'type="stacked" low="1"'):
        for empty in (GAP, ' displayEmptyCellsAs="span"', ''):
            b.case(name, kind + empty, [[20, 30, v, 40, 50, 60]])
b.case('#N/A below zero', 'type="line" markers="1" high="1" low="1"', [[-20, -30, ('e', '#N/A'), -40, -50, -60]])
b.case('no value at both ends', LINE + ' first="1" last="1"', [[None, 20, 10, 40, 30, None]])
b.case('highest over a hundred times the lowest', 'type="column"' + AXIS, [[1, 20, 50, 80, 110, 150]])
b.case('markers on columns', 'type="column" markers="1" high="1"' + GAP, [LOW])

# Hidden rows: of the data, of the dates alone, of the data alone, and of a chart that shares its axis.
hidden, shown = Sheet('SpRows'), Sheet('SpRowsShown')
for r, (v, d) in enumerate(zip(LOW, SPREAD), 1):
    for s in (hidden, shown):
        s.put(r, 1, v)
        s.put(r, 2, d)
hidden.hidden = {3}
b = Charts('SpHide')
for name, attrs, items, dates in [
        ('data', COLUMN, ['SpRows!A1:A6'], None), ('data, shown all the same', COLUMN + ' displayHidden="1"', ['SpRows!A1:A6'], None),
        ('data and dates', COLUMN + DATED, ['SpRows!A1:A6'], 'SpRows!B1:B6'),
        ('data alone', COLUMN + DATED, ['SpRows!A1:A6'], 'SpRowsShown!B1:B6'),
        ('dates alone', COLUMN + DATED, ['SpRowsShown!A1:A6'], 'SpRows!B1:B6')]:
    b.row([])
    b.s.put(b.r, 9, name)
    b.s.sparkgroup(attrs, [(f, 'G%d' % b.r) for f in items], dict(RUNGS, Series='FF376092'), dates)
b = Charts('SpHideOne')
b.case('its second chart in a hidden row', COLUMN + SHARED, [LOW, HIGH])
b.row([])
b.s.put(b.r, 9, 'the same, with values that are shown')
b.row([])
b.s.sparkgroup(COLUMN + SHARED, [('SpRowsShown!A1:A6', 'G3'), ('SpRowsShown!B1:B6', 'G4')], dict(RUNGS, Series='FF376092'))
b.s.hidden = {2, 4}

# Icon rules of the x14 half, over eight values: the three sets it alone has, sets put together, flags, thresholds.
EIGHT = [0, 10, 25, 40, 55, 70, 85, 100]


def eight(s, r, name, values=EIGHT):
    s.heights[r] = 18
    s.put(r, 9, name)
    for c, v in enumerate(values, 1):
        s.widths[c] = 9
        s.put(r, c, v)
    return 'A%d:H%d' % (r, r)


MIX, OWN_SET = [('3Flags', 2), ('NoIcons', 0), ('3Triangles', 0)], ' custom="1"'
STEPS = lambda *t: [('percent', 0, '')] + list(t)
s = Sheet('NewerIcons')
for r, (name, how) in enumerate([
        ('3Stars', {}), ('3Triangles', {}), ('5Boxes', dict(steps=5)), ('5Boxes', dict(steps=5, attrs=' showValue="0" reverse="1"')),
        ('3TrafficLights1', dict(attrs=OWN_SET, icons=MIX)), ('3TrafficLights1', dict(attrs=OWN_SET + ' showValue="0"', icons=MIX)),
        ('5Arrows', dict(steps=5, attrs=OWN_SET, icons=[('5Quarters', 0), ('3Stars', 1), ('4RedToBlack', 3), ('5Boxes', 4), ('3Signs', 0)])),
        ('3TrafficLights1', dict(attrs=OWN_SET + ' reverse="1"', icons=[('3Flags', 0), ('3Stars', 1), ('3Triangles', 2)])),
        ('3Arrows', dict(attrs=OWN_SET + ' reverse="1"', icons=[('3Flags', 0)])), ('3Stars', dict(attrs=OWN_SET)),
        ('3TrafficLights1', dict(attrs=OWN_SET, icons=MIX + [('3Stars', 2)])), ('3Arrows', dict(icons=MIX)), ('NoIcons', {}),
        ('5Boxes', {}), ('3Stars', dict(steps=STEPS(('num', 40, ' gte="0"'), ('num', 70, ' gte="0"')))),
        ('3Stars', dict(steps=STEPS(('percentile', 50, ''), ('percentile', 90, '')))),
        ('3Stars', dict(steps=STEPS(('formula', '$C$1', ''), ('formula', '$C$1*3', '')))),
        ('3Stars', dict(steps=STEPS(('num', '$C$1', ''), ('num', '$G$1', '')))), ('3Stars', dict(prio=0))], 1):
    s.newer(eight(s, r, name + ' ' + str(how).replace('<', '')), name, **how)
s.newer(eight(s, 20, 'every kind of cell', [0, 'text', None, ('b', 1), ('e', '#N/A'), 50, '100', 100]), '3Stars')

# Which of two icon rules has a cell: by priority, by half, by place; and a set whose places are all empty.
s = Sheet('IconOrder')
for r, (name, newer, classic) in enumerate([('x14 first', 1, 2), ('classic first', 4, 3), ('one priority', 5, 5)], 1):
    q = eight(s, r, name)
    s.newer(q, '3Stars', prio=newer)
    s.prio = classic - 1
    s.icons(q, '3Arrows')
q = eight(s, 4, 'x14 with an empty place first')
s.newer(q, '3TrafficLights1', attrs=OWN_SET, icons=MIX, prio=6)
s.icons(q, '3Arrows')
q = eight(s, 5, 'two of x14, one priority')
s.newer(q, '3Stars', prio=20)
s.newer(q, '5Boxes', 5, prio=20)

# The first threshold, and a value that reaches none: beside a later icon rule, a bar and a left-aligned text.
s = Sheet('IconFirst')
FROM_20 = [('num', 20, ''), ('num', 40, ''), ('num', 70, '')]
CLASSIC = lambda steps, name='3Arrows', attrs='': '<iconSet iconSet="%s"%s>%s</iconSet>' % (name, attrs, ''.join(
    '<cfvo type="%s"%s%s/>' % (t, '' if v is None else ' val="%s"' % v, x) for t, v, x in steps))
REST = FROM_20[1:]
r = 0
for name, steps, attrs in [
        ('from 20', FROM_20, ''), ('above 25', [('num', 25, ' gte="0"')] + REST, ''), ('from 20, turned over', FROM_20, ' reverse="1"'),
        ('from 20, no value', FROM_20, ' showValue="0"'), ('percent 10', [('percent', 10, '')] + REST, ''),
        ('above percent 0', [('percent', 0, ' gte="0"')] + REST, ''), ('percentile 50', [('percentile', 50, '')] + REST, ''),
        ('from 50, the second from 40', [('num', 50, '')] + REST, ''), ('one alone', FROM_20[:1], ''),
        ('min', [('min', None, '')] + REST, ''), ('max', [('max', None, '')] + REST, ''), ('min with 20', [('min', 20, '')] + REST, ''),
        ('max with 20', [('max', 20, '')] + REST, ''), ('min second', [('percent', 0, ''), ('min', None, ''), ('num', 70, '')], ''),
        ('max second', [('percent', 0, ''), ('max', None, ''), ('num', 70, '')], ''), ('max third', [('percent', 0, ''), ('num', 40, ''), ('max', None, '')], ''),
        ('min second with 40', [('percent', 0, ''), ('min', 40, ''), ('num', 70, '')], '')]:
    r += 1
    s.rule(eight(s, r, name, [-10] + EIGHT[1:]), CLASSIC(steps, attrs=attrs), 'type="iconSet"')
for name, how in [('x14 from 20', {}), ('x14 with own icons', dict(attrs=OWN_SET, icons=[('3Flags', 2), ('3Signs', 0), ('5Boxes', 4)])),
                  ('x14 without the values', dict(attrs=' showValue="0"'))]:
    r += 1
    s.newer(eight(s, r, name), '3Stars', FROM_20, **how)
BEHIND = [('percent', 0, ''), ('percent', 33, ''), ('percent', 67, '')]
for name, attrs in [('a later rule', ''), ('a later rule, no value in the first', ' showValue="0"')]:
    r += 1
    q = eight(s, r, name)
    s.rule(q, CLASSIC(FROM_20, attrs=attrs), 'type="iconSet"')
    s.rule(q, CLASSIC(BEHIND, '3Flags'), 'type="iconSet"')
for name, attrs, show in [('icons without the value, then a bar', ' showValue="0"', 1), ('icons, then a bar without the value', '', 0)]:
    r += 1
    q = eight(s, r, name)
    s.rule(q, CLASSIC(FROM_20, attrs=attrs), 'type="iconSet"')
    s.bar(q, show=show)
r += 1
s.rule(eight(s, r, 'on the left'), CLASSIC(FROM_20), 'type="iconSet"')
for c, v in enumerate(EIGHT, 1):
    s.put(r, c, v, xf(fill=0, align=align('left')))


def styles():
    xfs = ''.join('<xf numFmtId="%d" fontId="%d" fillId="%d" borderId="%d" xfId="0" applyNumberFormat="1" applyFont="1" '
                  'applyFill="1" applyBorder="1"%s' % (n, f, i, b, ' applyAlignment="1">%s</xf>' % a if a else '/>')
                  for f, i, b, n, a in XFS)
    return ''.join([
        XML, '<styleSheet %s>' % NS,
        '<numFmts count="1"><numFmt numFmtId="165" formatCode="0.0;[Red]-0.0"/></numFmts>',
        '<fonts count="%d">%s</fonts>' % (len(FONTS), ''.join(FONTS)),
        '<fills count="%d">%s</fills>' % (len(FILLS), ''.join('<fill>%s</fill>' % f for f in FILLS)),
        '<borders count="%d">%s</borders>' % (len(BORDERS), ''.join('<border>%s<diagonal/></border>' % (
            b or '<left/><right/><top/><bottom/>') for b in BORDERS)),
        '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>',
        '<cellXfs count="%d">%s</cellXfs>' % (len(XFS), xfs),
        '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>',
        '<dxfs count="%d">%s</dxfs></styleSheet>' % (len(DXFS), ''.join('<dxf>%s</dxf>' % d for d in DXFS)),
    ])


def package(path):
    numbers = range(1, len(sheets) + 1)
    kind = 'application/vnd.openxmlformats-officedocument.spreadsheetml.%s+xml'
    override = '<Override PartName="/xl/%s.xml" ContentType="' + kind + '"/>'
    relation = '<Relationship Id="rId%d" Type="' + REL + '%s" Target="%s"/>'
    relations = XML + '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">%s</Relationships>'
    parts = {
        '[Content_Types].xml': XML + '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/>%s</Types>' % ''.join(
            [override % ('workbook', 'sheet.main'), override % ('styles', 'styles')]
            + [override % ('worksheets/sheet%d' % i, 'worksheet') for i in numbers]),
        '_rels/.rels': relations % (relation % (1, 'officeDocument', 'xl/workbook.xml')),
        'xl/workbook.xml': XML + '<workbook %s><sheets>%s</sheets></workbook>' % (NS, ''.join(
            '<sheet name="%s" sheetId="%d" r:id="rId%d"/>' % (x.name, i, i) for i, x in zip(numbers, sheets))),
        'xl/_rels/workbook.xml.rels': relations % ''.join(
            [relation % (i, 'worksheet', 'worksheets/sheet%d.xml' % i) for i in numbers]
            + [relation % (len(sheets) + 1, 'styles', 'styles.xml')]),
        'xl/styles.xml': styles(),
    }
    for i, x in zip(numbers, sheets):
        parts['xl/worksheets/sheet%d.xml' % i] = x.xml()
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_STORED) as z:
        for name, text in parts.items():
            z.writestr(zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0)), text.encode('utf-8'))


package(sys.argv[1])
print(len(sheets), 'sheets:', ', '.join(x.name for x in sheets))
