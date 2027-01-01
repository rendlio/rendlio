"""Writes `spec/fixtures/REC/calculated-page/input.xlsx`: a report as a program writes it that calculates nothing.

    python tools/oracle-probe/fs11-calculated-page.py
    pwsh -File tools/oracle-probe/fs11-calculated-page.ps1

The workbook does not say which Excel calculated it, as Apache POI and NPOI write one, and its formulas hold what
such programs leave behind: nothing, 0, or the result of last year. The first line writes it. The second, on a
computer with Excel, opens it and writes `expected.tsv`: how high each row is, what each shape, each chart and its
labels show, and how far each print area goes. Nothing here says what they ought to be.
"""

import pathlib
import re
import zipfile
from xml.sax.saxutils import escape, quoteattr

FIXTURE = pathlib.Path(__file__).resolve().parents[2] / 'spec/fixtures/REC/calculated-page'

M = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
P = 'http://schemas.openxmlformats.org/package/2006'
CT = 'application/vnd.openxmlformats-officedocument'
A = 'http://schemas.openxmlformats.org/drawingml/2006/main'
C = 'http://schemas.openxmlformats.org/drawingml/2006/chart'
C15 = 'http://schemas.microsoft.com/office/drawing/2012/chart'
XDR = 'http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing'
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'

LONG = ('Delivery of two hundred and forty galvanised steel brackets, drilled and painted, '
        'with the bolts and washers that belong to them')
JOINED = f'"{LONG[:60]}"&"{LONG[60:]}"'

# --- how a cell looks ------------------------------------------------------------------------------

# name -> font, number format, alignment
STYLES = {
    'plain': (0, 0, ''),
    'top': (0, 0, '<alignment vertical="top"/>'),
    'wrapped': (0, 0, '<alignment vertical="top" wrapText="1"/>'),
    'low': (0, 0, '<alignment wrapText="1"/>'),
    'large': (1, 0, ''),
    'large wrapped': (1, 0, '<alignment vertical="top" wrapText="1"/>'),
    'turned': (0, 0, '<alignment textRotation="90"/>'),
    'amount': (0, 4, ''),
    'euro': (0, 164, ''),
    'day': (0, 165, ''),
    'ledger': (0, 166, ''),
    'red': (0, 167, ''),
    'hidden': (0, 168, ''),
}
FORMATS = {164: '"EUR" #,##0.00', 165: 'dd.mm.yyyy', 166: '_(* #,##0.00_);_(* (#,##0.00)', 167: '0.00;[Red]-0.00',
           168: ';;;'}

# --- the rows: what each is for, the formula or the typed text, how it looks, what the file holds ----

NOTHING, ZERO = None, 0
ROWS = [
    ('typed', LONG, 'wrapped'),
    ('a formula without a result', '=' + JOINED, 'wrapped', NOTHING),
    ('the same, saved as 0', '=' + JOINED, 'wrapped', ZERO),
    ('at the bottom of its cell', '=' + JOINED, 'low', NOTHING),
    ('a cell that names a typed one', '=B1', 'wrapped', NOTHING),
    ('found by VLOOKUP', '=VLOOKUP("k2",$E$1:$F$3,2,FALSE)', 'wrapped', ZERO),
    ('line feeds', '="one"&CHAR(10)&"two"&CHAR(10)&"three"', 'wrapped', NOTHING),
    ('last year long, now long', '=' + JOINED, 'wrapped', LONG),
    ('last year long, now short', '="paid"', 'wrapped', LONG),
    ('last year short, now long', '=' + JOINED, 'wrapped', 'paid'),
    ('large letters, a formula', '="Total "&2026', 'large', NOTHING),
    ('large letters, wrapped', '=' + JOINED, 'large wrapped', NOTHING),
    ('large letters that show nothing', '=""', 'large', NOTHING),
    ('large letters, typed', 'Total 2026', 'large'),
    ('turned, a formula', '="turned"&" text"', 'turned', NOTHING),
    ('turned, typed', 'turned text', 'turned'),
    ('three typed lines beside it', '="one"', 'wrapped', NOTHING),
    ('a number', '=1+1', 'plain', ZERO),
    ('the end', '', 'plain'),
]
BESIDE = {(17, 3): ('one\ntwo\nthree', 'wrapped'),
          (1, 5): ('k1', 'plain'), (1, 6): ('short', 'plain'), (2, 5): ('k2', 'plain'), (2, 6): (LONG, 'plain'),
          (3, 5): ('k3', 'plain'), (3, 6): ('x', 'plain')}

# --- the board: a cell each, and the shapes that show them -----------------------------------------

BOARD = [
    ('Bolts', 12.5, 'plain'), ('Nuts', 7.25, 'plain'), ('Washers', 30, 'plain'),
    ('Sum', '=SUM(B1:B3)', 'amount'),
    ('Tax', '=B4*0.19', 'plain'),
    ('To pay', '=B4+B5', 'euro'),
    ('a text', '="Total "&B4', 'plain'),
    ('a date', '=DATE(2026,12,31)', 'day'),
    ('an error', '=1/0', 'plain'),
    ('an empty text', '=""', 'plain'),
    ('a truth', '=B4>40', 'plain'),
    ('a third', '=1/3', 'plain'),
    ('a large number', '=123456789*1000003', 'plain'),
    ('a ledger', '=B4*1000', 'ledger'),
    ('a debt', '=-B4', 'red'),
    ('hidden by its format', '=B4', 'hidden'),
    ('a day before 1900', '=-1', 'day'),
    ('300 characters', '=REPT("ten chars ",30)', 'wrapped'),
    ('two lines', '="one"&CHAR(10)&"two"', 'plain'),
]


def field(text='old', kind='TxLink'):
    return (f'<a:fld id="{{B8ADDEFE-BF52-4FD4-8C5D-6B85EF6FF7NN}}" type="{kind}"><a:rPr lang="en-US" sz="900"/>'
            f'<a:pPr/><a:t>{text}</a:t></a:fld>')


def run(text):
    return f'<a:r><a:rPr lang="en-US" sz="900"/><a:t>{text}</a:t></a:r>'


# what a shape is linked to, and its paragraphs
TILES = [
    *((f'Board!$B${row}', [field()]) for row in range(4, 20) if row != 18),
    ('$B$5', [field()]),
    ('B6', [field()]),
    ("'My data'!$B$2", [field()]),
    ('board!$B$6', [field()]),
    ('Board!$B$40', [field()]),
    ('Board!$A$4:$B$6', [field()]),
    ('ToPay', [field()]),
    ('[0]!ToPay', [field()]),
    ('Board!Local', [field()]),
    ('Board!$B$6', [run('old')]),
    ('Board!$B$6', [run('To pay: ') + field()]),
    ('Board!$B$6', [field('')]),
    ('Board!$B$6', [field(), field()]),
    ('Board!$B$6', [run('To pay: '), field()]),
    ('Board!$B$6', ['', field()]),
    ('Board!$B$6', [field() + run(' to pay')]),
    ('Board!$B$6', [field() + field()]),
    ('Board!$B$6', ['<a:br><a:rPr lang="en-US" sz="900"/></a:br>' + field()]),
    ('Board!$B$6', [field(kind='slidenum')]),
    ('', [field()]),
    ('=Board!$B$6', [field()]),
    (' Board!$B$6 ', [field()]),
    ('Board!$B$6+1', [field()]),
    ('(Board!$B$4,Board!$B$6)', [field()]),
    ('Board!#REF!', [field()]),
    ('Gone!$B$6', [field()]),
    ('NoName', [field()]),
    ('Doubled', [field()]),
    ('Local', [field()]),
    ("'Board'!Local", [field()]),
    ('[0]!Local', [field()]),
    ('Rows!ToPay', [field()]),
    ('Board!$B:$B', [field()]),
    ('Board!$5:$5', [field()]),
    ('Rows!$B$2', [field()]),
    ('Both', [field()]),
    ('[0]!Both', [field()]),
    ('Board!Both', [field()]),
    ('Rows!Both', [field()]),
    ('Board!$B$6,Board!$B$4', [field()]),
    ('Board!$B$18', [field()]),
    *((name, [field()]) for name in ('ByOffset', 'ByIndex', 'ByMatch', 'ByIndirect', 'ByChoose', 'ByIf', 'OfAName', 'Block', 'Plus')),
]
NAMES = [('ToPay', 'Board!$B$6'), ('Doubled', 'Board!$B$6*2'), ('Both', 'Board!$B$6'), ('Both', 'Board!$B$4', 1),
         ('Local', 'Board!$B$4', 1),
         ('ByOffset', 'OFFSET(Board!$B$1,5,0)'), ('ByIndex', 'INDEX(Board!$B:$B,6)'),
         ('ByMatch', 'INDEX(Board!$B:$B,MATCH("To pay",Board!$A:$A,0))'), ('ByIndirect', 'INDIRECT("Board!B6")'),
         ('ByChoose', 'CHOOSE(2,Board!$B$4,Board!$B$6)'), ('ByIf', 'IF(Board!$B$4>40,Board!$B$6,Board!$B$4)'), ('OfAName', 'ToPay'),
         ('Block', 'Board!$B$6:$B$8'), ('Plus', 'Board!$B$6+0'),
         # how many months there are is a result, and so is how long the plan is
         ('Months', 'OFFSET(Sales!$A$2,0,0,Sales!$D$2,1)'), ('Amounts', 'OFFSET(Months,0,1)'), ('Caption', 'INDEX(Sales!$1:$1,2)'),
         ('Amounts', 'Sales!$B$2:$B$4', 3), ('OfATable', 'Orders[Amount]'), ('Two', 'Sales!$B$2:$B$3,Sales!$B$6:$B$7'),
         ('NoRows', 'OFFSET(Sales!$A$2,0,0,0,1)'), ('Broken', 'Sales!#REF!'), ('Words', 'Sales!$D$1:$D$2'),
         ('_xlnm.Print_Area', 'OFFSET(Plan!$A$1,0,0,Plan!$D$1,2)', 4),
         ('Notes', 'OFFSET(Sales!$C$2,0,0,Sales!$D$2,1)'),
         ('_xlnm.Print_Area', 'Lines!$A$1:INDEX(Lines!$B:$B,MATCH(9.9E+307,Lines!$B:$B))', 5),
         ('_xlnm.Print_Area', 'OFFSET(List!$A$1,0,0,MAX(ROW(List!$A$1:$A$60)),2)', 6)]

# --- the sales: months, their amounts, and the charts that show them --------------------------------

MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun']
SALES = {(1, 1): ('Month', 'plain'), (1, 2): ('="Sales "&2026', 'plain', ZERO), (1, 4): ('How many', 'plain'), (2, 4): ('=COUNTA(A2:A13)', 'plain', ZERO),
         (1, 6): ('Month', 'plain'), (1, 7): ('Amount', 'plain'),
         **{(n, 1): (month, 'plain') for n, month in enumerate(MONTHS, 2)},
         **{(n, 2): ('=10*ROW()', 'plain', ZERO) for n in range(2, 8)},
         **{(n, 3): (f'=B{n}&" kg"', 'plain', ZERO) for n in range(2, 8)},
         **{(n, 6): (month, 'plain') for n, month in enumerate(MONTHS[:4], 2)},
         **{(n, 7): (f'=B{n}+0.5', 'plain', ZERO) for n in range(2, 6)}}

# the values, the categories, the name of the series, the title, and the labels of those that have some
CHARTS = [
    ('Sales!$B$2:$B$7', 'Sales!$A$2:$A$7', 'Sales!$B$1', 'Sales!$B$1'),
    ('[0]!Amounts', '[0]!Months', '[0]!Caption', '[0]!Caption'),
    ('Sales!Amounts', 'Sales!Months', 'Sales!Caption', 'Sales!Caption'),
    ('Board!Amounts', 'Board!Months', '[0]!Caption', '[0]!Words'),
    ('Orders[Amount]', 'Orders[Month]', 'Orders[[#Headers],[Amount]]', 'Orders[[#Headers],[Amount]]'),
    ('[0]!OfATable', 'Sales!$A$2:$A$5', '[0]!Words', '[0]!Caption'),
    ('[0]!Two', '[0]!Months', '[0]!Caption', '[0]!Caption'),
    ('[0]!NobodyKnows', '[0]!NobodyKnows', '[0]!NobodyKnows', '[0]!NobodyKnows'),
    ('[0]!Broken', '[0]!Broken', '[0]!Broken', '[0]!Broken'),
    ('Amounts', 'Months', 'Caption', 'Caption'),
    ('[0]!NoRows', '[0]!Months', '[0]!Caption', '[0]!Caption'),
    ('[0]!NobodyKnows', '[0]!Months', '[0]!Caption', '[0]!Caption'),
    ('Sales!$B$2:$B$7', 'Sales!$A$2:$A$7', 'Sales!$B$1', 'Sales!$B$1', 'Sales!$C$2:$C$7'),
    ('Sales!$B$2:$B$7', 'Sales!$A$2:$A$7', 'Sales!$B$1', 'Sales!$B$1', '[0]!Notes'),
    ('Sales!$B$2:$B$7', 'Sales!$A$2:$A$7', 'Sales!$B$1', 'Sales!$B$1', ('Sales!$C$2', '[0]!Caption', 'Sales!$A$4:$B$4', ['Sales!$B$5'], ['[0]!ToPay'])),
]

# --- the plan and the lines: how far they go is told by a cell, and by the last number of a column --

PLAN = {**{(n, 1): (f'line {n}', 'plain') for n in range(1, 61)}, **{(n, 2): ('=ROW()*2', 'plain', ZERO) for n in range(1, 61)},
        (1, 4): ('=20+ROUND(2.5,0)', 'plain', ZERO)}
LINES = {**{(n, 1): (f'line {n}', 'plain') for n in range(1, 41)},
         **{(n, 2): ('=IF(ROW()>17,"",ROW()*3)', 'plain', ZERO) for n in range(1, 41)}}

# --- the list: longer than the window, every other text of it calculated ----------------------------

LIST = {**{(n, 1): (f'entry {n}', 'top') for n in range(1, 61)},
        **{(n, 2): ('=' + JOINED, 'wrapped', NOTHING) if n % 2 else ('typed', 'wrapped') for n in range(1, 61)}}


# --- the package -----------------------------------------------------------------------------------

def place(row, column):
    return f'{chr(64 + column)}{row}'


def cell(row, column, value, style, saved=NOTHING):
    head = f'<c r="{place(row, column)}" s="{list(STYLES).index(style)}"'
    if isinstance(value, (int, float)):
        return f'{head}><v>{value}</v></c>'
    if not value.startswith('='):
        return f'{head} t="inlineStr"><is><t xml:space="preserve">{escape(value)}</t></is></c>' if value else ''
    formula = f'<f>{escape(value[1:])}</f>'
    if saved is NOTHING:
        return f'{head}>{formula}</c>'
    if isinstance(saved, str):
        return f'{head} t="str">{formula}<v>{escape(saved)}</v></c>'
    return f'{head}>{formula}<v>{saved}</v></c>'


def sheet(cells, columns, more=''):
    rows = {}
    for (row, column), text in sorted(cells.items()):
        rows.setdefault(row, []).append(text)
    widths = ''.join(f'<col min="{n}" max="{n}" width="{w}" customWidth="1"/>' for n, w in columns.items())
    data = ''.join(f'<row r="{row}">{"".join(texts)}</row>' for row, texts in rows.items() if any(texts))
    return (f'<worksheet xmlns="{M}" xmlns:r="{R}"><sheetViews><sheetView workbookViewId="0"/></sheetViews>'
            f'<sheetFormatPr defaultRowHeight="15"/><cols>{widths}</cols><sheetData>{data}</sheetData>{more}</worksheet>')


def shape(n, link, paragraphs):
    body = ''.join(f'<a:p>{text}</a:p>' for text in paragraphs).replace('NN}', f'{n:02}}}')
    return (f'<xdr:sp macro="" textlink={quoteattr(link)}><xdr:nvSpPr><xdr:cNvPr id="{n + 2}" name="Tile {n + 1}"/>'
            f'<xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="1000000" cy="400000"/></a:xfrm>'
            f'<a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:noFill/><a:ln w="6350"><a:solidFill><a:srgbClr val="808080"/>'
            f'</a:solidFill></a:ln></xdr:spPr><xdr:txBody><a:bodyPr wrap="square" lIns="18000" tIns="18000" rIns="18000" '
            f'bIns="18000" rtlCol="0" anchor="t"/><a:lstStyle/>{body}</xdr:txBody></xdr:sp>')


def tile(n, link, paragraphs):
    row, column = 2 * (n // 3), 3 + 2 * (n % 3)
    content = shape(n, link, paragraphs)
    if n == 0:  # the first one is alone in a group
        box = ''.join(f'<a:{part} x="0" y="0"/><a:{size} cx="1000000" cy="400000"/>'
                      for part, size in (('off', 'ext'), ('chOff', 'chExt')))
        content = (f'<xdr:grpSp><xdr:nvGrpSpPr><xdr:cNvPr id="{len(TILES) + 2}" name="Group"/><xdr:cNvGrpSpPr/></xdr:nvGrpSpPr>'
                   f'<xdr:grpSpPr><a:xfrm>{box}</a:xfrm></xdr:grpSpPr>{content}</xdr:grpSp>')
    return (f'<xdr:twoCellAnchor><xdr:from><xdr:col>{column}</xdr:col><xdr:colOff>60000</xdr:colOff>'
            f'<xdr:row>{row}</xdr:row><xdr:rowOff>30000</xdr:rowOff></xdr:from><xdr:to><xdr:col>{column + 2}</xdr:col>'
            f'<xdr:colOff>0</xdr:colOff><xdr:row>{row + 2}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>'
            f'{content}<xdr:clientData/></xdr:twoCellAnchor>')


def copy(kind, reference, old):
    points = ''.join(f'<c:pt idx="{n}"><c:v>{v}</c:v></c:pt>' for n, v in enumerate(old))
    return (f'<c:{kind}Ref><c:f>{escape(reference)}</c:f><c:{kind}Cache>{"<c:formatCode>General</c:formatCode>" if kind == "num" else ""}'
            f'<c:ptCount val="{len(old)}"/>{points}</c:{kind}Cache></c:{kind}Ref>')


def labels(cells):
    """The labels of a series, and what stands behind its values: a list of cells for all of them, or a cell for each of the first."""
    flags = ''.join(f'<c:{flag} val="{int(flag == "showVal" and not isinstance(cells, str))}"/>'
                    for flag in ('showLegendKey', 'showVal', 'showCatName', 'showSerName', 'showPercent', 'showBubbleSize'))

    def extension(content):
        return f'<c:extLst><c:ext uri="{{CE6537A1-D6FC-4f65-9D91-7224C49458BB}}" xmlns:c15="{C15}">{content}</c:ext></c:extLst>'

    def old(tag, texts):
        points = ''.join(f'<c:pt idx="{n}"><c:v>{text}</c:v></c:pt>' for n, text in enumerate(texts))
        return f'<c15:{tag}><c:ptCount val="{len(texts)}"/>{points}</c15:{tag}>'

    if isinstance(cells, str):
        return (f'<c:dLbls>{flags}{extension("<c15:showDataLabelsRange val=" + chr(34) + "1" + chr(34) + "/>")}</c:dLbls>',
                f'<c:extLst><c:ext uri="{{02D57815-91ED-43cb-92C2-25804820EDAC}}" xmlns:c15="{C15}"><c15:datalabelsRange><c15:f>{escape(cells)}</c15:f>'
                f'{old("dlblRangeCache", [f"old {n}" for n in range(1, 7)])}</c15:datalabelsRange></c:ext></c:extLst>')
    own = ''
    for n, one in enumerate(cells):
        if isinstance(one, str):  # the whole label is linked to cells
            own += f'<c:dLbl><c:idx val="{n}"/><c:tx>{copy("str", one, ["old"])}</c:tx>{flags}</c:dLbl>'
            continue
        guid = f'{{D7B30386-5E52-4B3E-BA0E-16B3C2F4800{n}}}'  # a cell stands within its text
        own += (f'<c:dLbl><c:idx val="{n}"/><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="en-US"/><a:t>now: </a:t></a:r>'
                f'<a:fld id="{guid}" type="CELLREF"><a:rPr lang="en-US"/><a:pPr/><a:t>[CELLREF]</a:t></a:fld></a:p></c:rich></c:tx>{flags}'
                + extension(f'<c15:dlblFieldTable><c15:dlblFTEntry><c15:txfldGUID>{guid}</c15:txfldGUID><c15:f>{escape(one[0])}</c15:f>'
                            f'{old("dlblFieldTableCache", ["old"])}</c15:dlblFTEntry></c15:dlblFieldTable>') + '</c:dLbl>')
    return f'<c:dLbls>{own}{flags}</c:dLbls>', ''


def chart(values, categories, name, title, cells=None):
    shown, behind = labels(cells) if cells else ('', '')

    def axis(kind, own, other, at):
        return (f'<c:{kind}><c:axId val="{own}"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="{at}"/>'
                f'<c:numFmt formatCode="General" sourceLinked="1"/><c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>'
                f'<c:crossAx val="{other}"/><c:crosses val="autoZero"/></c:{kind}>')

    return (f'<c:chartSpace xmlns:c="{C}" xmlns:a="{A}"><c:chart><c:title><c:tx>{copy("str", title, ["old title"])}</c:tx><c:overlay val="0"/></c:title>'
            '<c:autoTitleDeleted val="0"/><c:plotArea><c:layout/><c:barChart><c:barDir val="col"/><c:grouping val="clustered"/><c:varyColors val="0"/>'
            f'<c:ser><c:idx val="0"/><c:order val="0"/><c:tx>{copy("str", name, ["old name"])}</c:tx><c:invertIfNegative val="0"/>{shown}'
            f'<c:cat>{copy("str", categories, ["old 1", "old 2", "old 3"])}</c:cat><c:val>{copy("num", values, [9, 8, 7])}</c:val>{behind}</c:ser>'
            f'<c:gapWidth val="150"/><c:axId val="1"/><c:axId val="2"/></c:barChart>{axis("catAx", 1, 2, "b")}{axis("valAx", 2, 1, "l")}</c:plotArea>'
            '<c:legend><c:legendPos val="r"/><c:overlay val="0"/></c:legend><c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart></c:chartSpace>')


def frame(n):
    column, row = 5 * (n % 3), 14 + 12 * (n // 3)
    return (f'<xdr:twoCellAnchor><xdr:from><xdr:col>{column}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{row}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>'
            f'<xdr:to><xdr:col>{column + 5}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{row + 12}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>'
            f'<xdr:graphicFrame macro=""><xdr:nvGraphicFramePr><xdr:cNvPr id="{n + 2}" name="Chart {n + 1}"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>'
            f'<xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm><a:graphic><a:graphicData uri="{C}"><c:chart xmlns:c="{C}" xmlns:r="{R}" '
            f'r:id="rId{n + 1}"/></a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>')


def parts():
    rows = {(n, 1): cell(n, 1, what, 'top') for n, (what, *_) in enumerate(ROWS, 1)}
    rows.update({(n, 2): cell(n, 2, *rest) for n, (_, *rest) in enumerate(ROWS, 1)})
    rows.update({at: cell(*at, *what) for at, what in BESIDE.items()})
    board = {(n, 1): cell(n, 1, what, 'plain') for n, (what, *_) in enumerate(BOARD, 1)}
    board.update({(n, 2): cell(n, 2, *rest, ZERO) for n, (_, *rest) in enumerate(BOARD, 1)})
    page = '<pageSetup paperSize="8"/>'  # A3
    yield 'xl/worksheets/sheet1.xml', 'spreadsheetml.worksheet', sheet(rows, {1: 30, 2: 28, 6: 12}, page)
    yield 'xl/worksheets/sheet2.xml', 'spreadsheetml.worksheet', sheet(
        board, {1: 20, 2: 14}, page + '<drawing r:id="rId1"/>')
    yield 'xl/worksheets/sheet3.xml', 'spreadsheetml.worksheet', sheet({(2, 2): cell(2, 2, '=Board!B4*2', 'euro', ZERO)}, {2: 14}, page)
    yield 'xl/worksheets/sheet4.xml', 'spreadsheetml.worksheet', sheet(
        {at: cell(*at, *what) for at, what in SALES.items()}, {1: 10}, page + '<drawing r:id="rId1"/><tableParts count="1"><tablePart r:id="rId2"/></tableParts>')
    yield 'xl/worksheets/sheet5.xml', 'spreadsheetml.worksheet', sheet({at: cell(*at, *what) for at, what in PLAN.items()}, {1: 10}, page)
    yield 'xl/worksheets/sheet6.xml', 'spreadsheetml.worksheet', sheet({at: cell(*at, *what) for at, what in LINES.items()}, {1: 10}, page)
    yield 'xl/worksheets/sheet7.xml', 'spreadsheetml.worksheet', sheet({at: cell(*at, *what) for at, what in LIST.items()}, {1: 10, 2: 28}, page)
    yield 'xl/tables/table1.xml', 'spreadsheetml.table', (
        f'<table xmlns="{M}" id="1" name="Orders" displayName="Orders" ref="F1:G5" totalsRowShown="0"><autoFilter ref="F1:G5"/>'
        '<tableColumns count="2"><tableColumn id="1" name="Month"/><tableColumn id="2" name="Amount"/></tableColumns></table>')
    yield 'xl/drawings/drawing1.xml', 'drawing', (
        f'<xdr:wsDr xmlns:xdr="{XDR}" xmlns:a="{A}">'
        + ''.join(tile(n, *one) for n, one in enumerate(TILES)) + '</xdr:wsDr>')
    yield 'xl/drawings/drawing2.xml', 'drawing', (
        f'<xdr:wsDr xmlns:xdr="{XDR}" xmlns:a="{A}">' + ''.join(frame(n) for n in range(len(CHARTS))) + '</xdr:wsDr>')
    for n, one in enumerate(CHARTS, 1):
        yield f'xl/charts/chart{n}.xml', 'drawingml.chart', chart(*one)
    yield 'xl/styles.xml', 'spreadsheetml.styles', (
        f'<styleSheet xmlns="{M}"><numFmts count="{len(FORMATS)}">'
        + ''.join(f'<numFmt numFmtId="{n}" formatCode={quoteattr(code)}/>' for n, code in FORMATS.items())
        + '</numFmts><fonts count="2"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><sz val="24"/>'
        '<name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill>'
        '<fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1">'
        f'<xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="{len(STYLES)}">'
        + ''.join(f'<xf numFmtId="{number}" fontId="{font}" fillId="0" borderId="0" xfId="0" applyFont="1" applyNumberFormat="1" '
                  f'applyAlignment="1">{alignment}</xf>' for font, number, alignment in STYLES.values())
        + '</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>')
    names = ''.join(f'<definedName name="{name}"' + ''.join(f' localSheetId="{n}"' for n in scope) + f'>{escape(text)}</definedName>'
                    for name, text, *scope in NAMES)
    yield 'xl/workbook.xml', 'spreadsheetml.sheet.main', (
        f'<workbook xmlns="{M}" xmlns:r="{R}"><bookViews><workbookView/></bookViews><sheets>'
        '<sheet name="Rows" sheetId="1" r:id="rId1"/><sheet name="Board" sheetId="2" r:id="rId2"/>'
        '<sheet name="My data" sheetId="3" r:id="rId3"/><sheet name="Sales" sheetId="4" r:id="rId4"/><sheet name="Plan" sheetId="5" r:id="rId5"/>'
        f'<sheet name="Lines" sheetId="6" r:id="rId6"/><sheet name="List" sheetId="7" r:id="rId7"/></sheets><definedNames>{names}</definedNames></workbook>')


def write():
    FIXTURE.mkdir(parents=True, exist_ok=True)
    files, types = {}, ''
    for name, kind, text in parts():
        files[name] = text
        types += f'<Override PartName="/{name}" ContentType="{CT}.{kind}+xml"/>'
    files['[Content_Types].xml'] = (
        f'<Types xmlns="{P}/content-types"><Default Extension="rels" '
        'ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        f'<Default Extension="xml" ContentType="application/xml"/>{types}</Types>')

    def links(*all):
        return f'<Relationships xmlns="{P}/relationships">' + ''.join(
            f'<Relationship Id="rId{n}" Type="{R}/{kind}" Target="{target}"/>' for n, (kind, target) in enumerate(all, 1)
        ) + '</Relationships>'

    files['_rels/.rels'] = links(('officeDocument', 'xl/workbook.xml'))
    files['xl/_rels/workbook.xml.rels'] = links(
        *(('worksheet', f'worksheets/sheet{n}.xml') for n in range(1, 8)), ('styles', 'styles.xml'))
    files['xl/worksheets/_rels/sheet2.xml.rels'] = links(('drawing', '../drawings/drawing1.xml'))
    files['xl/worksheets/_rels/sheet4.xml.rels'] = links(('drawing', '../drawings/drawing2.xml'), ('table', '../tables/table1.xml'))
    files['xl/drawings/_rels/drawing2.xml.rels'] = links(*(('chart', f'../charts/chart{n}.xml') for n in range(1, len(CHARTS) + 1)))
    with zipfile.ZipFile(FIXTURE / 'input.xlsx', 'w') as package:
        for name in sorted(files, key=lambda n: (n != '[Content_Types].xml', n)):
            package.writestr(zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0)), HEAD + files[name])


if __name__ == '__main__':
    write()
