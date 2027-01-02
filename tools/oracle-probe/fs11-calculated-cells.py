"""Writes `spec/fixtures/REC/calculated-cells/input.xlsx`: a workbook as a program writes it.

    python tools/oracle-probe/fs11-calculated-cells.py
    pwsh -File tools/oracle-probe/fs11-calculated-cells.ps1

`results.tsv` holds the formulas, one on a line: the sheet, the cell or the cells of an array formula, the
formula, and what Excel has in each of these cells. `^` is the formula of the cell above, shared with it. The
first line writes the workbook with these formulas and without a result for any. The second, on a computer with
Excel, opens it and fills in the results. Nothing here says what they ought to be.

A formula is added as a line with `?` for its result.
"""

import pathlib
import re
import zipfile
from xml.sax.saxutils import escape, quoteattr

FIXTURE = pathlib.Path(__file__).resolve().parents[2] / 'spec/fixtures/REC/calculated-cells'

M = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
P = 'http://schemas.openxmlformats.org/package/2006'
CT = 'application/vnd.openxmlformats-officedocument.spreadsheetml'
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'


class Error(str):
    """An error somebody typed."""


# --- the cells the formulas read ------------------------------------------------------------------

# One column for each kind of argument, from A on. The formulas of `Functions` take theirs from here.
KINDS = [
    # numbers, whole numbers, positive ones, rates and amounts
    [0, 1, -1, 2.5, -2.5, 0.1, 12345.678, 1e10, 100, 3, 7, -0.004, 1.005, 0.5, None, 'abc', '5', True,
     Error('#DIV/0!'), 1e-7, 999999.995, -12.345],
    [0, 1, 2, 3, 4, 5, 6, 10, 12, -1, -3, 25, 1.9, None, '3', True, False, 'x', Error('#N/A')],
    [1, 2, 3, 10, 12, 24, 360, 0.5, 100, 2500, 0],
    [0.05, 0.1, 0.004, 0, 0.0833, 1, -0.02, 0.19],
    [1000, -1000, 250000, 0, 99.5, -20, 1e6],
    # days, times and texts
    [46385, 46022, 45000.75, 1, 60, 61, 0, 44620.9999, 2958465, '2026-02-28', None, 367.5, 46081, 45351,
     45382.5, -1, 'x'],
    [0.5, 0.25, 0.999999, 46385.123456, 0, 1.75, 0.0423611111, 0.7083333333, None, 'x', 0.000011574],
    ['abc', 'Hello World', '', ' two  spaces ', '12.5', 'ÄÖü ß', 'a,b,c', 'x', 'MIXED case tExt', None, 123.45,
     True, "O'Neil mc-donald", '1/2/2026', 'été', 'aaa', 'line\nbreak', Error('#VALUE!')],
    ['a', 'b', ' ', ',', 'l', 'World', '', 'A', None, 1],
    # columns to look through, to add up and to compare
    [10, 20, 30, 40, 50, 60, 70, 80],
    ['ant', 'bee', 'cat', 'dog', 'elk', 'fox', 'gnu', 'hen'],
    [5.5, 3, None, 'txt', 8, -2, True, 3],
    [1, 2, 3, 4, 5, 6, 7, 8],
    [2, 4, 5, 4, 5, 7, 8, 9],
    ['a', 'b', 'a', 'c', 'B', 'a', None, 'ab'],
    [1.5, Error('#REF!'), 2, 3, 4, 5, 6, 7],
    ['a', '>3', '<>a', 3, '=5', '', '*', 'a*', '<=4', None, '>=b', '?', '<>'],
    [-1000, 300, 420, 680, 100, 50, 25, 10],
]
GRID = {(r, c): v for c, column in enumerate(KINDS, 1) for r, v in enumerate(column, 1) if v is not None}

ITEMS = ['Paper', 'Pens', 'Desk', 'Lamp', 'Chair']
ORDERS = {(1, c): t for c, t in enumerate(['Day', 'Item', 'Quantity', 'Price', 'Amount', 'Tax'], 1)}
for r in range(2, 22):
    ORDERS.update({(r, 1): 46000 + 9 * r, (r, 2): ITEMS[r * 7 % 5], (r, 3): r * 3 % 11 + 1, (r, 4): r * 7.35 + 0.99})
ORDERS[22, 2] = 'Total'

REPORT = {(1, 1): 'Item', (1, 2): 'Quantity', (1, 3): 'Amount', (1, 4): 'Share'}
for r, item in enumerate(ITEMS, 2):
    REPORT[r, 1] = item
for r in range(20, 32):
    REPORT.update({(r, 1): 46022 + 31 * (r - 20), (r, 2): (r * 37 % 23) * 10.5, (r, 3): ['x', 'y'][r % 2]})
REPORT.update({(40, 1): 'Step', (40, 2): 'Left'})
for r in range(41, 47):
    REPORT[r, 1] = r - 40

STOCK = {(1, c): t for c, t in enumerate(['Item', 'Quantity', 'Price, net', 'Value', 'Maß!'], 1)}
for r, (item, quantity, price) in enumerate([('Paper', 4, 49.5), ('Pens', 1, 210), ('Desk', 6.5, 18.25)], 2):
    STOCK.update({(r, 1): item, (r, 2): quantity, (r, 3): price})
STOCK[5, 1] = 'Total'

MONTHS = {'Jan': 1, 'Feb': 2, 'Mar': 3}

# name -> cells, rows a filter hides, and what follows the cells
SHEETS = {
    'Functions': (GRID, (), ''),
    'Nested': (GRID, (), ''),
    'Arrays': (GRID, (), ''),
    'Orders': (ORDERS, (), '<tableParts count="1"><tablePart r:id="rId1"/></tableParts>'),
    'Report': (REPORT, (), '<tableParts count="1"><tablePart r:id="rId1"/></tableParts>'),
    'Filtered': ({(r, c): v for (r, c), v in GRID.items() if c in (10, 11, 12, 13)}, (3, 6),
                 '<autoFilter ref="J1:M8"><filterColumn colId="0"><filters><filter val="20"/></filters>'
                 '</filterColumn></autoFilter>'),
    **{name: ({(r, 1): n * r * 1.25 for r in range(1, 9)}, (), '') for name, n in MONTHS.items()},
    'More': (GRID, (), ''),
    **{f'{name} 2026': ({(r, 1): n * r * 2.5 for r in range(1, 4)}, (), '') for name, n in MONTHS.items()},
    'Stock': (STOCK, (), '<tableParts count="1"><tablePart r:id="rId1"/></tableParts>'),
}

# The sheet -> the table on it: its name, its cells, what its columns have below them, and the columns. Excel opens
# a formula below a column only where the column says the same.
TABLES = {
    'Orders': ('Orders', 'A1:F22', {2: ('label', 'Total'), 5: ('function', 'sum')}, ['Day', 'Item', 'Quantity', 'Price',
               ('Amount', 'Orders[[#This Row],[Quantity]]*Orders[[#This Row],[Price]]'),
               ('Tax', 'ROUND(Orders[[#This Row],[Amount]]*TaxRate,2)')]),
    'Report': ('Plan', 'A40:B46', {}, ['Step', 'Left']),
    # As ClosedXML writes one: its formulas do not name their table.
    'Stock': ('Stock', 'A1:E5', {1: ('label', 'Total'), 2: ('function', 'sum'), 3: ('function', 'average'),
                                 4: ('function', 'sum'), 5: ('formula', 'SUM([[Quantity]:[Price, net]])*ROWS([#All])')},
              ['Item', 'Quantity', 'Price, net', 'Value', 'Maß!']),
}

NAMES = [
    ('TaxRate', '0.19'), ('Prices', 'Orders!$D$2:$D$21'), ('Weights', '{1,2,3}'), ('LeftOf', 'Report!XFD1'),
    ('Total', 'SUM(Orders!$E$2:$E$21)'), ('Gross', 'Total*(1+TaxRate)'), ('Local', 'Report!$B$20', 4),
    ('Nameless', 'IFERROR(SUM([Quantity]),8)'), ('Held', 'Stock[[#This Row],[Quantity]]'),
    ('Level', 'Jan!$A$1'), ('Level', 'Feb!$A$1', 4), ('TenLevels', 'Level*10', 4), ('Levels', 'Level*100'),
]


# --- the package ----------------------------------------------------------------------------------

def column(n):
    name = ''
    while n:
        n, r = divmod(n - 1, 26)
        name = chr(65 + r) + name
    return name


def place(address):
    letters, row = re.fullmatch(r'([A-Z]+)([0-9]+)', address).groups()
    n = 0
    for letter in letters:
        n = n * 26 + ord(letter) - 64
    return int(row), n


def cell(at, value):
    at = f'{column(at[1])}{at[0]}'
    if isinstance(value, Error):
        return f'<c r="{at}" t="e"><v>{value}</v></c>'
    if isinstance(value, bool):
        return f'<c r="{at}" t="b"><v>{int(value)}</v></c>'
    if isinstance(value, (int, float)):
        return f'<c r="{at}"><v>{value!r}</v></c>'
    return f'<c r="{at}" t="inlineStr"><is><t xml:space="preserve">{escape(value)}</t></is></c>'


def formulas():
    """The sheet, the cells and the text of every formula, and the group it shares its text with."""
    group, above = 0, {}
    lines = [line.split('\t') for line in (FIXTURE / 'results.tsv').read_text('utf-8').splitlines()]
    shared = {(s, *place(a)) for s, a, f, *_ in lines if f == '^'}
    for sheet, cells, formula, *_ in lines:
        first, _, last = cells.partition(':')
        (row, col) = place(first)
        text = formula.replace('\\n', '\n').replace('\\\\', '\\')
        attributes = f' t="array" ref="{cells}"' if last else ''
        if formula == '^':
            text, attributes = '', f' t="shared" si="{above[sheet, row - 1, col]}"'
            above[sheet, row, col] = above[sheet, row - 1, col]
        elif (sheet, row + 1, col) in shared:
            end = row
            while (sheet, end + 1, col) in shared:
                end += 1
            attributes = f' t="shared" ref="{first}:{column(col)}{end}" si="{group}"'
            above[sheet, row, col] = group
            group += 1
        yield sheet, (row, col), f'<c r="{first}"><f{attributes}>{escape(text)}</f></c>'


def table(name):
    title, area, below, columns = TABLES[name]
    number = list(TABLES).index(name) + 1
    parts = []
    for n, one in enumerate(columns, 1):
        text = '' if isinstance(one, str) else f'<calculatedColumnFormula>{escape(one[1])}</calculatedColumnFormula>'
        kind, what = below.get(n, ('', ''))
        total = {'label': f' totalsRowLabel="{what}"', 'function': f' totalsRowFunction="{what}"',
                 'formula': ' totalsRowFunction="custom"'}.get(kind, '')
        if kind == 'formula':
            text += f'<totalsRowFormula>{escape(what)}</totalsRowFormula>'
        name = quoteattr(one if isinstance(one, str) else one[0])
        parts.append(f'<tableColumn id="{n}" name={name}{total}>{text}</tableColumn>')
    totals = 'totalsRowCount="1"' if below else 'totalsRowShown="0"'
    return (f'<table xmlns="{M}" id="{number}" name="{title}" displayName="{title}" ref="{area}" {totals}>'
            f'<tableColumns count="{len(columns)}">{"".join(parts)}</tableColumns></table>')


def write():
    calculated = {}
    for sheet, at, text in formulas():
        calculated.setdefault(sheet, {})[at] = text
    parts = {}
    types, sheets, links = [], [], []
    for n, (name, (held, hidden, after)) in enumerate(SHEETS.items(), 1):
        cells = {at: cell(at, value) for at, value in held.items()} | calculated.pop(name, {})
        rows = {}
        for at in sorted(cells):
            rows.setdefault(at[0], []).append(cells[at])
        hide = {r: ' hidden="1"' for r in hidden}
        data = ''.join(f'<row r="{r}"{hide.get(r, "")}>{"".join(row)}</row>' for r, row in rows.items())
        parts[f'xl/worksheets/sheet{n}.xml'] = (
            f'<worksheet xmlns="{M}" xmlns:r="{R}"><sheetData>{data}</sheetData>{after}</worksheet>')
        types.append((f'/xl/worksheets/sheet{n}.xml', f'{CT}.worksheet+xml'))
        sheets.append(f'<sheet name="{name}" sheetId="{n}" r:id="rId{n}"/>')
        links.append(f'<Relationship Id="rId{n}" Type="{R}/worksheet" Target="worksheets/sheet{n}.xml"/>')
        if name in TABLES:
            t = list(TABLES).index(name) + 1
            parts[f'xl/tables/table{t}.xml'] = table(name)
            types.append((f'/xl/tables/table{t}.xml', f'{CT}.table+xml'))
            parts[f'xl/worksheets/_rels/sheet{n}.xml.rels'] = (
                f'<Relationships xmlns="{P}/relationships"><Relationship Id="rId1" Type="{R}/table" '
                f'Target="../tables/table{t}.xml"/></Relationships>')
    assert not calculated, f'no such sheet: {list(calculated)}'

    names = ''.join(
        f'<definedName name="{name}"' + ''.join(f' localSheetId="{sheet}"' for sheet in scope) + f'>{escape(text)}</definedName>'
        for name, text, *scope in NAMES)
    parts['xl/workbook.xml'] = (f'<workbook xmlns="{M}" xmlns:r="{R}"><sheets>{"".join(sheets)}</sheets>'
                                f'<definedNames>{names}</definedNames></workbook>')
    parts['xl/_rels/workbook.xml.rels'] = f'<Relationships xmlns="{P}/relationships">{"".join(links)}</Relationships>'
    parts['_rels/.rels'] = (f'<Relationships xmlns="{P}/relationships"><Relationship Id="rId1" '
                            f'Type="{R}/officeDocument" Target="xl/workbook.xml"/></Relationships>')
    types.append(('/xl/workbook.xml', f'{CT}.sheet.main+xml'))
    overrides = ''.join(f'<Override PartName="{part}" ContentType="{kind}"/>' for part, kind in types)
    parts['[Content_Types].xml'] = (
        f'<Types xmlns="{P}/content-types"><Default Extension="rels" '
        'ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        f'<Default Extension="xml" ContentType="application/xml"/>{overrides}</Types>')

    with zipfile.ZipFile(FIXTURE / 'input.xlsx', 'w') as package:
        for name in sorted(parts, key=lambda n: (n != '[Content_Types].xml', n)):
            entry = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            package.writestr(entry, HEAD + parts[name])


if __name__ == '__main__':
    write()
