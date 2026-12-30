"""Writes `spec/fixtures/REC/format-eval-rules/input.xlsx`: one formula rule per column.

    python tools/oracle-probe/fs11-format-eval-rules.py
    pwsh -File tools/oracle-probe/fs11-format-eval-rules.ps1

The first line writes the workbook and `rules.tsv` with the rules in it. The second, on a computer
with Excel, opens the workbook and adds to every rule the cells Excel paints. Nothing here says what
Excel ought to do.

The package is written by hand, part by part, because the texts of the rules and names are the
subject: no library and no Excel save may rewrite them. It holds no author, no date and no folder.
"""

import pathlib
import zipfile
from xml.sax.saxutils import escape

FIXTURE = pathlib.Path(__file__).resolve().parents[2] / 'spec/fixtures/REC/format-eval-rules'

M = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
P = 'http://schemas.openxmlformats.org/package/2006'
CT = 'application/vnd.openxmlformats-officedocument.spreadsheetml'
HEAD = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'

ROWS = 20           # every rule of the sheet Rules covers rows 1 to 20 of its own column
FIRST = 20          # the first of those columns, T


class Text(str):
    """The text a formula answered: `t="str"`."""


class Error(str):
    """A cached error."""


# --- the sheet Rules: the cells the rules read ----------------------------------------------------

cells = {}
for r in range(1, 13):
    cells[r, 1] = r
    cells[r, 2] = r
    cells[r, 3] = 46000 + r                 # 10 December 2025 and on
for r, text in enumerate(['abx', 'abxx', 'abxxx'], 1):
    cells[r, 4] = text
MIXED = [1, '1', True, Text(''), None, Error('#N/A'), 'abc', 0, -1, 'TRUE', False, 5, 'ABC',
         Error('#GETTING_DATA'), '5.0', ' ']
for r, value in enumerate(MIXED, 1):
    if value is not None:
        cells[r, 5] = value

rules = []


def add(*formulas):
    rules.extend(formulas)


# A value operator over several cells. `ROW()-1` reads the value off: the painted row says it.
add('SUM($A$1:$A$3*$B$1:$B$3)=ROW()-1', 'SUM($A$1:$A$3*$B$1:$B$3)>0',
    'SUMPRODUCT(($A$1:$A$3=2)*$B$1:$B$3)=ROW()-1',
    'SUMPRODUCT(--($A$1:$A$3>1),$B$1:$B$3)=ROW()-1', 'MAX(($A$1:$A$12=$A1)*$B$1:$B$12)=$A1',
    'AND($A$1:$A$3>0)', 'AND($A$1:$A$3>1)', 'OR($A$1:$A$3=ROW())', '$A$1:$A$3=2', '$A$1:$A$3=1',
    '$A$1:$A$3>0', '$A$1:$A$3', '$A$2:$A$4>2', '$A$4:$A$6=ROW()',
    'SUM(IF($A$1:$A$3>1,$B$1:$B$3,0))=ROW()-1', 'SUM(IF($A$1:$A$3>1,$B$1:$B$3))=ROW()-1',
    'SUM(($D$1:$D$3="abx")*1)=ROW()-1', 'SUM(-$A$1:$A$3)=1-ROW()',
    'SUMPRODUCT(($A$1:$A$3&"x"="2x")*1)=ROW()-1', 'SUM(COUNTIF($A$1:$A$3,$A$1:$A$3))=ROW()-1',
    'SUMPRODUCT(1/COUNTIF($A$1:$A$3,$A$1:$A$3))=ROW()-1',
    'SUMPRODUCT(COUNTIF($A$1:$A$3,$A$1:$A$3))=ROW()-1',
    'MATCH(1,($A$1:$A$12=$A1)*($B$1:$B$12=$B1),0)=ROW()', 'SUM($A$1:$B$2+$A$1:$A$2)=ROW()-1',
    'SUM($A1:$B1*2)=ROW()*4', '$A1:$B1>3', '$A1:$B1=3')

# A function of one value over several cells: inside SUM, inside SUMPRODUCT, and on its own.
for f in ('LEN($D$1:$D$3)', 'ROW($A$1:$A$3)', 'COLUMN($A$1:$C$1)', 'ABS($A$1:$A$3)',
          'INT($A$1:$A$3)', 'MOD($A$1:$A$3,2)', 'IFERROR($A$1:$A$3,0)', 'DAY($C$1:$C$3)',
          'WEEKDAY($C$1:$C$3)', 'MONTH($C$1:$C$3)', 'ROUND($A$1:$A$3,0)', 'N(+$A$1:$A$3)',
          'INDEX($A$1:$B$3,0,1)', 'INDEX($A$1:$B$3,2,0)', 'CHOOSE(1,$A$1:$A$3)',
          'IF(TRUE,$A$1:$A$3)', 'IF(1,$A$1:$A$3,0)', 'MATCH($A$1:$A$3,$A$1:$A$12,0)',
          'SUMIF($A$1:$A$3,$A$1:$A$3)', 'VLOOKUP($A$1:$A$3,$A$1:$B$12,2,FALSE)',
          'LOOKUP($A$1:$A$3,$A$1:$B$12)', 'VALUE($A$1:$A$3&"0")', 'FIND("x",$D$1:$D$3)',
          'YEAR($C$1:$C$3)-2024', 'EDATE($C$1:$C$3,0)-46000'):
    add(f'SUM({f})=ROW()-1', f'SUMPRODUCT({f})=ROW()-1', f'{f}=ROW()-1')
add('SUMPRODUCT(--(LEN($D$1:$D$3)>3))=ROW()-1', 'SUMPRODUCT(--ISNUMBER($E$1:$E$12))=ROW()-1',
    'SUMPRODUCT(--(LEFT($D$1:$D$3,1)="a"))=ROW()-1',
    'SUMPRODUCT(--(TEXT($C$1:$C$3,"yyyy")="2025"))=ROW()-1',
    'SUMPRODUCT(--ISERROR($E$1:$E$12))=ROW()-1', 'SUMPRODUCT(--ISBLANK($E$1:$E$12))=ROW()-1',
    'OR(ISNUMBER(SEARCH($D$1:$D$3,$D1)))', 'SUMPRODUCT(--ISNUMBER(SEARCH($D$1:$D$3,$D1)))=ROW()-1',
    'OR(EXACT($D$1:$D$3,$D1))', 'AND(ISNUMBER($A$1:$A$3))', 'SUM(1*ISTEXT($E$1:$E$12))=ROW()-1',
    'AND(LEN($D$1:$D$3)>3)', 'OR(LEN($D$1:$D$3)>4)', 'NOT($A$1:$A$3>1)',
    'COUNT($E$1:$E$12)=ROW()-1', 'COUNTA($E$1:$E$12)=ROW()-1')

# Every kind of value against every kind.
for op in ('=', '<>', '<', '>', '<=', '>='):
    add(*(f'$E1{op}$E${k}' for k in range(1, 17)))
    add(*(f'$E1{op}{k}' for k in ('1', '"1"', 'TRUE', 'FALSE', '""', '0', '5', '"abc"', '-1', '"b"')))

# A number as a text, and what a rule makes of each kind of answer.
add('ISERROR($E1&"x")', '$E1&""="1"', '$E1&""=""', '$E1&""="TRUE"', '$E1&""="#N/A"', 'ISNA($E1&"x")',
    'LEN($E1&"")=ROW()', '($A1/3)&""="0.333333333333333"', '$A1&"-"&$B1="2-2"', '(0.1+0.2)&""="0.3"',
    '1E+20&""="1E+20"', '100000000000&""="100000000000"', '-0.5&""="-0.5"')
add('$E1', '$E1+0', '--$E1', '+$E1', '$E1%', '$E1*1=1', 'IF($E1,TRUE,FALSE)', 'IF($E1,TRUE)', 'NOT($E1)',
    'AND($E1)', 'OR($E1)', 'AND($E1,TRUE)', 'OR($E1,FALSE)', '"TRUE"', '"abc"', '""', '"1"', '2', '-1',
    '0', '0.4', 'NA()', '1/0', '$K1', '$A1', '$A1-3', 'ISERROR($E1)', 'ISNA($E1)', 'ISBLANK($E1)',
    'IFERROR($E1,TRUE)', 'ISNUMBER($E1)', 'ISTEXT($E1)', 'ISLOGICAL($E1)', 'LEN($E1)=0', 'LEN($E1)>0',
    'LEN(TRIM($E1))=0', 'COUNTIF($E1,"")=1', 'COUNTIF($E$1:$E$16,$E1)>1', 'COUNTIF($E$1:$E$16,"<>0")=ROW()',
    'COUNTIF($E$1:$E$16,"")=ROW()', 'COUNTIF($A:$A,"")>1000000', 'COUNTIF($A$1:$A1,$A1)=1')

# TEXT, format by format, on the fifth row: Sunday 14 December 2025, and 5.
for fmt, said in (('d', '14'), ('dd', '14'), ('ddd', 'Sun'), ('dddd', 'Sunday'), ('m', '12'),
                  ('mm', '12'), ('mmm', 'Dec'), ('mmmm', 'December'), ('yy', '25'), ('yyyy', '2025'),
                  ('yyyymm', '202512'), ('yyyymmdd', '20251214'), ('yyyy-mm-dd', '2025-12-14'),
                  ('dd.mm.yyyy', '14.12.2025'), ('mm/dd/yyyy', '12/14/2025'), ('mmm yyyy', 'Dec 2025')):
    add(f'TEXT($C1,"{fmt}")="{said}"')
add('TEXT($A1/2,"0")="3"', 'TEXT($A1/8,"0.00")="0.63"', 'TEXT($A1*1000.5,"#,##0")="5,003"',
    'TEXT($A1*1000.001,"#,##0.00")="5,000.01"', 'TEXT($A1/8,"0%")="63%"', 'TEXT($A1/8,"0.0%")="62.5%"',
    'TEXT($K1,"yyyy")="1900"', 'TEXT($E1,"0")="abc"')

# --- names ----------------------------------------------------------------------------------------

names = [('relRow', None, 'Rules!$A1'), ('relCol', None, 'Rules!A$1'), ('relBoth', None, 'Rules!A1'),
         ('fourDown', None, 'Rules!$A5'), ('oneUp', None, 'Rules!$A1048576'),
         ('oneLeft', None, 'Rules!XFD$1'), ('thisRow', None, 'ROW()'), ('thisColumn', None, 'COLUMN()'),
         ('sumOfTwo', None, 'Rules!$A1+Rules!$B1'), ('rowRange', None, 'Rules!$A1:$B1'),
         ('block', None, 'Rules!$A$1:$B$3'), ('big', None, 'Rules!$A1>3'),
         ('noSheet', None, '!$A1'), ('wholeColumn', None, 'Rules!$A:$A'), ('wholeRow', None, 'Rules!$2:$2'),
         ('twoAreas', None, 'Rules!$A$1:$A$2,Rules!$B$1'), ('five', None, '5'), ('word', None, '"abx"'),
         ('now_', None, 'TODAY()'), ('inner', None, 'Rules!$A1'), ('outer', None, 'inner*2'),
         ('sumOfLengths', None, 'SUM(LEN(Rules!$D$1:$D$3))'),
         ('sumOfProducts', None, 'SUM(Rules!$A$1:$A$3*Rules!$B$1:$B$3)'),
         ('doubled', None, 'Rules!$A$1:$A$3*2'),
         ('between', None, 'Rules!A$1=MEDIAN(Rules!A$1,Rules!$A1,Rules!$A1+Rules!$B1-1)'),
         ('betweenAndSet', None, 'between*(Rules!$A1>1)'),
         # one spelling with two scopes, read directly and through another name
         ('here', None, 'Other!$A$2'), ('here', 0, 'Rules!$A$3'), ('readsHere', None, 'here+0'),
         ('ownReadsHere', 0, 'here+0'), ('ownReadsHere', 1, 'here+0'),
         ('there', None, 'Other!$A$5'), ('there', 1, 'Other!$A$7'), ('readsThere', None, 'there+0'),
         ('toIndex', None, 'Rules!$A$1:INDEX(Rules!$A$1:$A$12,3)')]
add('relRow=ROW()', 'relRow', 'relCol=COLUMN()', 'relBoth=ROW()', 'relBoth=COLUMN()', 'fourDown=ROW()+4',
    'oneUp=ROW()-1', 'oneLeft=COLUMN()-1', 'thisRow=ROW()', 'thisColumn=COLUMN()', 'sumOfTwo=ROW()*2',
    'SUM(rowRange)=ROW()*2', 'rowRange=3', 'INDEX(block,2,2)=ROW()', 'INDEX(block,$A1,1)=ROW()', 'big',
    'NOT(big)', 'noSheet=ROW()', 'COUNTIF(wholeColumn,$A1)=1', 'SUM(wholeColumn)=ROW()+70',
    'SUM(wholeRow)=46004', 'SUM(twoAreas)=ROW()', 'COUNT(twoAreas)=ROW()', 'five=ROW()', 'word=$D1',
    'now_=TODAY()', 'outer=ROW()*2', 'sumOfLengths=ROW()', 'sumOfProducts=ROW()', 'SUM(doubled)=ROW()',
    'between', 'betweenAndSet', 'here=ROW()', 'ownReadsHere=ROW()', 'readsHere=ROW()', 'there=ROW()',
    'readsThere=ROW()', 'SUM(toIndex)=ROW()', 'relRow+$A1=ROW()*2', 'MATCH($A1,block,0)=ROW()',
    'SUM(INDEX(block,0,1))=ROW()', 'block=2', 'block', 'ROW(relRow)=ROW()', 'ISBLANK(relRow)')
add('"true"', '"True"', '0.1+0.2=0.3')


def column(n):
    s = ''
    while n:
        n, r = divmod(n - 1, 26)
        s = chr(65 + r) + s
    return s


sheets = [('Rules', cells, [(f'{column(FIRST + i)}1:{column(FIRST + i)}{ROWS}', f) for i, f in enumerate(rules)])]

# The same names read from another sheet.
sheets.append(('Other', {(r, 1): r * 100 for r in range(1, 13)}, [
    (f'{column(FIRST + i)}1:{column(FIRST + i)}{ROWS}', f) for i, f in enumerate((
        'relRow=ROW()', 'here=ROW()*100', 'here=ROW()', 'ownReadsHere=ROW()*100', 'ownReadsHere=ROW()',
        'readsHere=ROW()*100', 'readsHere=ROW()', 'there=ROW()*100', 'readsThere=ROW()*100',
        'noSheet=ROW()*100', 'noSheet=ROW()', 'Rules!$A1=ROW()', 'inner=ROW()', 'outer=ROW()*2'))]))

# A rule over several areas: which cell its references were written for.
sheets.append(('Areas', {**{(r, 1): r for r in range(1, 21)}, (5, 23): 1, (3, 22): 1, (3, 23): 1,
                         (20, 30): 7, (20, 31): 7, (20, 33): 7}, [
    ('T10:T12 T3:T5', '$A3=ROW()'), ('U10:U12 U3:U5', '$A10=ROW()'), ('W5:W6 V3:V4', 'W5=1'),
    ('Z9 Z7 Z5 Z3', '$A3=ROW()'), ('AB9 AB7 AB5 AB3', '$A9=ROW()'), ('AE5:AF6 AD8:AD9', 'AE$20=7'),
    ('AH5:AI6 AG8:AG9', 'AG$20=7')]))


def small(name, columns, *formulas):
    """A sheet of twelve rows: `columns` hold the cells from A on, and each rule has a column from T."""
    values = {(r, c): v for c, column_ in enumerate(columns, 1) for r, v in enumerate(column_, 1)
              if v is not None}
    sheets.append((name, values, [(f'{column(FIRST + i)}1:{column(FIRST + i)}12', f)
                                  for i, f in enumerate(formulas)]))


# What is left when numbers cancel: a zero with a minus, and the last digits of a sum.
small('Numbers', [
    [0, None, 5, -0.4, 99.99, 0.1, 1234.56, 1000000.1, 0.3, 0.1 + 0.2, 2.9, 7],
    [0, 3, -5, 0, -100, 0.2, -1000.11, -1000000, -0.3, -0.3, 1, 0],
    [None, -3, 0, 0, 0.01, -0.3, -234.45, -0.1, None, None, None, None]],
    '-$A1<0', '-$A1=0', '$A1*-1<0', '0/-5=0', 'ROUND($A1,0)=0', 'ROUND($A1+$B1,0)<0',
    'ROUND(SUM($A1:$C1),2)<0', 'SUM($A1:$C1)=0', 'SUM($A1:$C1)<>0', 'AVERAGE($A1:$C1)=0',
    'SUMPRODUCT($A1:$C1)=0', '$A1+$B1+$C1=0', '$A1+$B1+$C1', '($A1+$B1+$C1)', 'SUM($A1:$C1,0)=0',
    'MATCH($A1,$A$1:$A$12,0)=ROW()', 'COUNTIF($A$1:$A$12,$A1)=ROW()-8', 'COUNTIF($A$1:$A$12,">0.3")=ROW()',
    'RANK($A1,$A$1:$A$12)=ROW()', 'LARGE($A$1:$A$12,$A$11-1)=7', 'SMALL($A$1:$A$12,1.9)=-0.4',
    'ISERROR(LARGE($A$1:$A$12,0.9))', 'CHOOSE($A$11,1,2,3)=2', 'ISERROR(0^$B1)', '2^3^2=64', '(-8)^(1/3)=-2',
    '12345678901234567&""="12345678901234500"', 'MOD(1000000000000000,7)>1')

# A cell that a function hands back is that cell still, with nothing, a text or an error in it.
small('Cells', [
    [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12],
    ['7', True, 7, None, Text(''), 'x', 0, Error('#REF!'), Error('#N/A'), None, 0.5, -1],
    [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120]],
    'SUM(INDEX($B$1:$B$7,$A1),1)=1', 'SUM(INDEX($B$1:$B$7,$A1),1)', 'COUNT(INDEX($B$1:$B$12,$A1))=1',
    'MAX(IF($A1>0,$B$1),0)=0', 'SUM(CHOOSE(1,$B1),1)=1', 'SUM(IFERROR($B1,0),1)=1', 'COUNTA(IF(TRUE,$B1))=0',
    'ISBLANK(INDEX($B$1:$B$12,$A1))', 'INDEX($B$1:$B$12,$A1)=""', 'ISERROR(INDEX($B$1:$B$12,$A1))',
    'ISERROR(INDEX($B$1:$B$6,$A1))', 'ISBLANK(INDEX($B$1:$B$30,$A1+8))', 'SUM(INDEX($A$1:$C$12,$A1,0))=ROW()*11',
    'ISERROR(INDEX($A$1:$C$12,$A1))', 'VLOOKUP($A1,$A$1:$C$12,2,FALSE)=""', 'VLOOKUP($A1,$A$1:$C$12,2)=""',
    'VLOOKUP($A1,$A$1:$C$12,$A$2,FALSE())=""', 'ISBLANK(VLOOKUP($A1,$A$1:$C$12,2,FALSE))',
    'HLOOKUP(10,$C$1:$C$12,1,FALSE)=10', 'HLOOKUP(1,$A$1:$B$12,$A1,FALSE)=ROW()',
    'HLOOKUP("7",$A$1:$B$12,$A1,FALSE)=""', 'SUM(IF($A$1:$A$6>0,$B$1:$B$6))=ROW()',
    'SUM(1*(IF($A$1:$A$6>0,$B$1:$B$6)=""))=ROW()', 'MIN(IFERROR($B1,1),1)=0',
    'SUMPRODUCT(($A$1:$A$7>0)*1,$B$1:$B$7)=ROW()', 'SUMPRODUCT($B$1:$B$7)=ROW()', 'SUMPRODUCT(--($B$1:$B$7>0))=ROW()',
    'MAX(VLOOKUP($A1,$A$1:$C$12,2,FALSE),0)=0', 'COUNTA(IFERROR($B1,1))=1', 'COUNT(1/0,$B1)=1',
    'ABS(INDEX($C$1:$C$12,0.5))=10',
    # ROW() is a list of one, and SUM passes over a truth value in a list
    'SUM(ROW()>3)=0', 'SUM($A1>3)=1', 'COUNT(IF(ROW()>0,$B1))=1', 'AND(IF(ROW()>0,$B1),TRUE)')

# What COUNTIF and its kind count: a space at the end, a number and a text that shows it, <>.
small('Lists', [
    ['Smith', 'Smith ', 'smith ', 'Jones ', 'Jones', 'Kim ', None, Text(''), 'Straße', 'STRASSE', 'a\\b', 'TRUE'],
    [7, '7', '007', '7.0', '5%', 0.05, True, False, 'TRUE', Error('#N/A'), '#N/A', None],
    [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]],
    'COUNTIF($A$1:$A$12,$A1)>1', 'COUNTIF($A$1:$A$12,$A1)=1', 'COUNTIF($A:$A,$A1)>1',
    'COUNTIF($A$1:$A$12,"smith")=ROW()', 'COUNTIF($A$1:$A$12,"smith ")=ROW()', 'COUNTIF($A$1:$A$12,"smith*")=ROW()',
    'COUNTIF($A$1:$A$12,"<>Smith ")=ROW()', 'COUNTIF($A$1:$A$12,"*")=ROW()', 'COUNTIF($A$1:$A$12,"?*")=ROW()',
    'COUNTIF($A$1:$A$12,"<>")=ROW()', 'COUNTIF($A$1:$A$12,"=")=ROW()', 'COUNTIF($A$1:$A$12,"")=ROW()',
    'COUNTIF($B$1:$B$12,$B1)=ROW()', 'COUNTIF($B$1:$B$12,7)=ROW()', 'COUNTIF($B$1:$B$12,"<>7")=ROW()',
    'COUNTIF($B$1:$B$12,TRUE)=ROW()', 'COUNTIF($B$1:$B$12,"TRUE")=ROW()', 'COUNTIF($B$1:$B$12,"T*")=ROW()',
    'COUNTIF($B$1:$B$12,"#N/A")=ROW()', 'COUNTIF($B$1:$B$12,">0")=ROW()', 'COUNTIF($B$1:$B$12,"*7*")=ROW()',
    'COUNTIF($B1,"*"&$B$1&"*")', 'COUNTIF($B1,"*"&$D$1&"*")', 'SUMIF($A$1:$A$12,$A1,$C$1:$C$12)=ROW()',
    'SUMIF($B$1:$B$12,7,$C$1:$C$12)=ROW()', 'COUNTIFS($A$1:$A$12,"<>",$C$1:$C$12,">3")=ROW()',
    'COUNTIFS($A$1:$A$12,$A1,$C$1:$C$12,"<="&$C1)=2', 'ISERROR(COUNTIFS($A$1:$A$12,"*",$C$1:$C$11,">3"))',
    'ISERROR(SUMIFS($C$1:$C$12,$A$1:$A$11,"*"))', 'COUNTIF($A$1:$A$12,"a~*b")=0', 'COUNTIF($A$1:$A$12,">k")>0',
    'SUMIF($A$1:$A$12,"<>",$C$1:$C$12)=ROW()')

# A text where a number is wanted: the first column reads the same everywhere, the second by the
# settings of the computer. And the search for nothing, and characters of two units.
small('Texts', [
    ['7', '-1.5', '5%', '2026-01-15', '1901-3-1', 'Room 5', 'v1.2', '10.5.3', 'abc', ' 8 ', None, 'TRUE'],
    ['1,000', '$5', '(5)', '15 Jan 2026', '1/2/2026', '10:30', '5 PM', '10-12', '7', 'abc', None, None],
    ['Berlin', 'BERN', None, Text(''), ' ', 'a\u00a0', 'École', '\U0001f600ab', 'b', 'x  y', 12, True]],
    'ISERROR($A1+0)', '$A1*1=46037', '-$A1<0', 'ISERROR(ABS($A1))', 'ROUND($A1,0)=7', 'MONTH($A1)=1', 'YEAR($A1)=2026',
    'WEEKDAY($A1,2)=4', 'EOMONTH($A1,0)=46053', 'TEXT($A1,"yyyy")="2026"', 'TEXT($A1,"0")="7"', 'VALUE($A1)=0.05',
    'ISERROR(VALUE($A1))', 'ISNUMBER(DATEVALUE($A1))', 'SUM($A1+0,1)=8', 'SUM($A1,1)=1', '$B1+0>0', 'MONTH($B1)=1',
    'ISERROR($B1*1)', 'COUNTIF($B$1:$B$12,$B1)=1', 'COUNTIF($B$1:$B$12,5)=ROW()', 'COUNTIF($B$1:$B$12,100000000)=0',
    'ISNUMBER(SEARCH($D$1,$C1))', 'ISNUMBER(FIND($D$1,$C1))', 'ISNUMBER(SEARCH("\u00c9",$C1))',
    'ISNUMBER(SEARCH("ber",$C1))', 'LEN($C1)=4', 'LEN(TRIM($C1))=2', 'TRIM($C1)="x y"', 'LEFT($C1,1)="b"',
    'LEFT($C1,2)="\U0001f600a"', 'MID($C1,3,1)="a"', 'FIND("b",$C1)=4', 'TEXT($C1,"0")="TRUE"')

# The first days Excel has and the last, and what the functions of the old add-in do not take.
small('Days', [[None, 0, 1, 31, 46037, 46053, 2958465, 2958466, -1, True, 46037.75, 'x']],
      'EDATE($A1,1)=31', 'EDATE($A1,2)=60', 'EDATE($A1,-1)=46006', 'ISERROR(EDATE($A1,1))', 'EOMONTH($A1,0)=31',
      'EOMONTH($A1,1)=59', 'ISERROR(EOMONTH($A1,-1))', 'WORKDAY($A1,1)=2', 'ISERROR(WORKDAY($A1,1))',
      'NETWORKDAYS($A1,7)=5', 'NETWORKDAYS($A1,100)=ROW()*71', 'NETWORKDAYS($A1,46038)>5', 'WEEKDAY($A1)=1',
      'ISERROR(WEEKDAY($A1))', 'ISERROR(ISEVEN($A1))', 'ISEVEN($A1)', 'YEAR($A1)=1900', 'ISERROR(TEXT($A1,"yyyy"))',
      'TEXT($A1,"dd.mm.yyyy")="15.01.2026"', 'DATE(2026,1,15)=$A1', 'ISERROR(DATE(9999,12,32))',
      'TEXT(-0.0004,"0.00")="0.00"', 'TEXT(-0.4,"0")="0"', 'rules!$A1=ROW()', '$A1>TODAY()-20000')

# Texts with signs in them, some of which are signs of a pattern to a criterion, a lookup or a search.
small('Signs', [
    ['ID_1', 'ID-1', '5% VAT', '5 kg VAT', 'what?', 'a*b', 'a~b', 'n\u00f6t', 'co-op', 'coop', '1/2/2026', '3/2/2026'],
    [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12],
    ['x' * 255, 'x' * 256, 'x' * 256, '=a', '>', None, '1/2/2026', '3 May', 'aXb', 'coor', 'NA\u00cfVE', '5,0%']],
    'COUNTIF($A$1:$A$12,$A1)=1', 'COUNTIF($A$1:$A$12,$A1)>1', 'COUNTIF($A1,"*%*")', 'COUNTIF($A1,"*_*")',
    'COUNTIF($A$1:$A$12,"ID_*")=ROW()', 'COUNTIF($A1,"*~?")', 'COUNTIF($A1,"a~*b")', 'COUNTIF($A1,"a~b")',
    'SUMIF($A$1:$A$12,"<>ID_1",$B$1:$B$12)=77', 'SUMIFS($B$1:$B$12,$A$1:$A$12,"*VAT")=ROW()',
    'COUNTIF($A$1:$A$12,">b")=ROW()', 'COUNTIF($A$1:$A$12,"<=co-op")=ROW()', 'COUNTIF($C$1:$C$12,$C1)=1',
    'ISERROR(COUNTIF($C$1:$C$12,$C1))', 'COUNTIF($C$1:$C$12,">")=0', 'ISNUMBER(SEARCH("~?",$A1))',
    'ISNUMBER(SEARCH("~*",$A1))', 'ISNUMBER(SEARCH("a~*b",$A1))', 'SEARCH("_",$A1)=3', 'FIND("",$A1,3)=3',
    'ISERROR(SEARCH("",$A1,5))', 'MATCH("a~*b",$A$1:$A$12,0)=ROW()', 'MATCH("5%*",$A$1:$A$12,0)=ROW()',
    'MATCH($A1,$A$1:$A$12,0)=ROW()', 'ISERROR(MATCH($C1,$C$1:$C$12,0))', '$A1>"co-op"', '$A1<"nou"', '$A1>=$C1',
    'EXACT(UPPER($A1),"N\u00d6T")', 'EXACT(LOWER($C1),"na\u00efve")')

# Amounts that balance down a column, an account of each, and cells with an error in them.
AMOUNTS = [1953.11, -3120.44, 877.02, 4410.95, -120.64, -4000.0, 0.1, 0.2, -0.3, 57.35, -57.35, 0.0]
small('Ledger', [
    AMOUNTS, ['K1', 'K1', 'K1', 'K1', 'K1', 'K1', 'K2', 'K2', 'K2', 'K3', 'K3', 'K4'],
    [120, 80, Error('#N/A'), 50, 75, 60, 200, Error('#DIV/0!'), 0.1 + 0.2, 7, 7, 10],
    ['7', 2, 'x', 3, True, None, 1, 0, 4, 5, 6, '5%'], [0.1 + 0.2, 0.3, 5, 7, 1, 2, 3, 4, 6, 8, 9, 10]],
    'SUM($A$1:$A1)=0', 'SUM($A$1:$A$12)<>0', 'SUM($A$1:$A1)<0', 'AVERAGE($A$1:$A$9)=0', 'SUM($A$1:$A1)=ROUND(SUM($A$1:$A1),2)',
    'SUMIF($B$1:$B$12,$B1,$A$1:$A$12)=0', 'SUMIFS($A$1:$A$12,$B$1:$B$12,$B1)>0', 'SUMIF($B$1:$B$12,"<>K1",$A$1:$A$12)=0',
    'SUMPRODUCT(($B$1:$B$12=$B1)*$A$1:$A$12)=0', 'SUMIF($B$1:$B$12,$B1,$C$1:$C$12)>10',
    'ISERROR(SUMIF($B$1:$B$12,$B1,$C$1:$C$12))', 'SUMIF($C$1:$C$12,">70")=475', 'RANK($C1,$C$1:$C$12)<=3',
    'ISERROR(RANK($C1,$C$1:$C$12))', 'RANK($E1,$E$1:$E$12)=ROW()', 'RANK($E1,$E$1:$E$12,1)<=2',
    'SUMPRODUCT($D$1:$D$4,$E$1:$E$4)=21.6', 'SUMPRODUCT($D$1:$D$4)=5', 'SUMPRODUCT($D$1:$D$12,$E$1:$E$12)>90')

# Lookups in order over cells that are not in order, and over some of another kind.
small('Places', [
    [30, 10, 50, 20, 90, 40, 100, 60, 80, 70], ['Head', 10, None, 'x', 40, 50, Text(''), 70, None, 90, 'end', None],
    ['d', 'a', 'j', 'b', 'c', 'h', 'e', 'i', 'g', 'f'], [100, 90, 80, 70, 60, 50, 40, 30, 20, 10],
    [5, 25, 30, 65, 100, 101, 1, 50, 9.99e307, 45, 10, 90], ['a', 'bb', 'zz', 'c', 'A', 'J', 'm', 'x', 'e', 'k', 'b', 'end']],
    'MATCH($E1,$A$1:$A$10)=ROW()', 'MATCH($E1,$A$1:$A$10,1)>5', 'ISNA(MATCH($E1,$A$1:$A$10,1))',
    'ISNA(MATCH($E1,$A$1:$A$10,-1))', 'MATCH($E1,$D$1:$D$10,-1)=ROW()', 'MATCH($E1,$D$1:$D$10,1)>5',
    'ROW()=MATCH(9.99E+307,$A:$A)', 'ROW()=MATCH(9.99E+307,$B:$B)', 'ROW()=MATCH("zzz",$B:$B)', 'ROW()=MATCH("zzz",$C:$C)',
    'MATCH($F1,$C$1:$C$10)>5', 'ISNA(MATCH($F1,$C$1:$C$10))', 'VLOOKUP($E1,$A$1:$C$10,3)="b"',
    'ISNA(VLOOKUP($E1,$A$1:$C$10,3))', 'HLOOKUP(60,$A$1:$D$10,ROW())=$A1', 'VLOOKUP($E1,$A$1:$C$10,3,0)="a"',
    'MATCH($A1,$A$1:$A$10,0.5)=ROW()', 'MATCH($A1,$D$1:$D$10,-0.5)=11-ROW()')

# Where a number is cut to a whole one, where a day ends, and the calendar of 1900.
small('Edges', [
    [3, 3 - 1e-15, 3 - 1e-12, 3 - 1e-7, 3 - 1e-6, 2.5, 0, 1, None, 4, 2, 4.35 * 100],
    [46386, 46386 - 0.3 / 86400, 46386 - 0.7 / 86400, False, True, 1, 59, 60, 61, None, 0.75, 46385.5],
    [1.005, 2.345, -1.005, 8.915, 548096955.05, -655.33, 0.5, 1.5, 2.5, 99.995, 0.285, 1]],
    'INDEX($D$1:$D$12,$A1)=0', 'LEN(LEFT("abcdef",$A1))=3', 'LEN(MID("abcdef",1,$A1))=3', 'CHOOSE($A1,1,2,3,4)=3',
    'INT($A1)=3', 'ISEVEN($A1)', 'DATE(2026,$A1,1)=46082', 'EDATE(46023,$A1)=46113', 'DAY($B1)=30', 'DAY($B1)=0',
    'MONTH($B1)=1', 'WEEKDAY($B1)=4', 'TEXT($B1,"dd.mm.yyyy")="30.12.2026"', 'EDATE($B1,0)=46385', 'DATE(1900,1,$B1)=$B1',
    'DATE(1900,3,1-$A1)=58', 'WORKDAY($B1,5)<70', 'NETWORKDAYS($B1,100)>30', 'ROUND($C1,$A1)=$C1',
    'ROUNDUP($C1,$A1)=$C1', 'TRUNC($C1,$A1)=$C1', 'ROUND($C1,2)=ROUND($C1,$A$11)')

# A plan drawn with cells: seventeen tasks over thirty periods, its bars made of names that read
# names. E and F are when a task was to begin and how long, G and H when it began and took, I how much
# is done; row 4 numbers the periods from K on. Every rule has a sheet of its own, because they cover
# the same cells, and reads the first one.
plan = {(2, 11): 4}
for c in range(1, 31):
    plan[4, 10 + c] = c
TASKS = [(1, 5, 1, 4, .25), (1, 6, 1, 6, 1), (2, 4, 2, 5, .35), (4, 8, 4, 6, .1), (4, 2, 4, 8, .85),
         (3, 3, 4, 6, .85), (5, 4, 5, 3, .5), (5, 2, 5, 5, .6), (7, 2, 5, 6, .75), (6, 5, 6, 7, 1),
         (6, 1, 5, 8, .6), (9, 3, 9, 3, 0), (9, 6, 9, 7, .5), (12, 3, 9, 1, 0), (9, 4, 8, 5, .01),
         (10, 5, 10, 3, .8), (0, 2, 0, 5, 0)]
for i, task in enumerate(TASKS):
    plan[5 + i, 4] = f'Task {i + 1}'
    for c, value in enumerate(task):
        plan[5 + i, 5 + c] = value
S = "'Plan 1'!"
names += [
    ('in_plan', None, f'{S}A$4=MEDIAN({S}A$4,{S}$E1,{S}$E1+{S}$F1-1)'),
    ('in_fact', None, f'{S}A$4=MEDIAN({S}A$4,{S}$G1,{S}$G1+{S}$H1-1)'),
    ('planned', None, f'in_plan*({S}$E1>0)'),
    ('done', None, f'in_fact*({S}A$4<INT({S}$G1+{S}$H1*{S}$I1))*({S}$I1>0)'),
    ('done_in_plan', None, 'done*in_plan'),
    ('late', None, f'in_fact*({S}$G1>0)*(1-in_plan)'),
    ('chosen', None, f'{S}$K$2')]
for i, f in enumerate(('done_in_plan', 'done', 'late', 'planned', 'K$4=chosen', 'MOD(COLUMN(),2)',
                       'AND(K$4>=$E5,K$4<$E5+$F5)', 'AND($I5<1,$G5+$H5<=chosen+4)')):
    sheets.append((f'Plan {i + 1}', plan, [('K5:AN21', f)]))


# --- the sheet Columns: a column looked at whole for every cell, blocks of other sizes, whole lines -----

listed = {}
for r, row in enumerate([
        ('North', 120.5, 46385, 1.7976931348623157e308), ('South', 80, 46320, 5), ('North', 99, 46391, -1.7976931348623157e308),
        ('East', None, 46385, 1e308), ('South', 310, 46300, 1.7976931348623157e308), ('east', 'n/a', 46022, 0),
        ('North', 120.5, None, 7), ('West', -4, 46401, None), ('South', 310, 46385, 5), (None, 15, 46355, 3)], 1):
    for c, v in enumerate(row, 1):
        if v is not None:
            listed[r, c] = v
sheets.append(('Columns', listed, [(f'{column(FIRST + i)}1:{column(FIRST + i)}10', f) for i, f in enumerate([
    'COUNTIF($D$1:$D$10,$D1)>1', 'COUNTIFS($D$1:$D$10,$D1,$A$1:$A$10,"<>")=1', 'SUMIF($D$1:$D$10,$D1,$B$1:$B$10)>300',
    '$D1=$D$1', '$D1<$D$1', 'MATCH($D1,$D$1:$D$10,0)=ROW()',
    '$B1=MAX(IF($A$1:$A$10=$A1,$B$1:$B$10))', '$B1=MIN(IF($A$1:$A$10=$A1,IF($B$1:$B$10>0,$B$1:$B$10)))',
    'SUM(IF($A$1:$A$10=$A1,$B$1:$B$10,0))>300', 'COUNT(IF($B$1:$B$10,$C$1:$C$10,"x"))=ROW()',
    'SUMPRODUCT(--(MONTH($C$1:$C$10)=MONTH($C1)))>2', 'SUMPRODUCT((LEN($A$1:$A$10)>LEN($A1))*$C$1:$C$10)>200000',
    'SUMPRODUCT(--ISNUMBER(SEARCH($A1,$A$1:$A$10)))>2', 'MAX(($A$1:$A$10=$A1)*$C$1:$C$10)=$C1',
    'SUM(($A$1:$A$10=$A1)*(LEN($A$1:$A$10)^2))>50', 'SUM(IF(MONTH($C$1:$C$10)=12,$B$1:$B$10))=$B1+629.5',
    'SUMPRODUCT($C$1:$C$10,$D1)', 'ISERROR(SUMPRODUCT($C$1:$C$10,$C1))', 'ISERROR(SUMPRODUCT($C$1:$C$10*1,$C$1:$C$9))',
    'COUNT($C$1:$C$3*$C$1:$C$5)=3', 'MATCH(1,($A$1:$A$3=$A1)*($C$1:$C$10=$C1),0)=ROW()', 'ISNA(MATCH(46385,$B$1:$C$10,0))',
    'ISNA(MATCH(46385,$B$1:$C$10*1,0))', 'ISNA(MATCH($C1,$C1+0,0))', 'ROW($5:$5)=ROW()', 'ROW(1:1)>5',
    'COLUMN($C:$C)=$D1', 'COUNTIF($A$1:$A$10,">"&$A1)<4'])]))

# --- the package ----------------------------------------------------------------------------------

def cell(ref, v):
    if isinstance(v, Error):
        return f'<c r="{ref}" t="e"><v>{escape(v)}</v></c>'
    if isinstance(v, Text):
        return f'<c r="{ref}" t="str"><v>{escape(v)}</v></c>'
    if isinstance(v, bool):
        return f'<c r="{ref}" t="b"><v>{int(v)}</v></c>'
    if isinstance(v, str):
        return f'<c r="{ref}" t="inlineStr"><is><t xml:space="preserve">{escape(v)}</t></is></c>'
    return f'<c r="{ref}"><v>{v!r}</v></c>'


def worksheet(values, painted):
    rows = {}
    for (r, c), v in values.items():
        rows.setdefault(r, {})[c] = v
    data = ''.join(
        f'<row r="{r}">' + ''.join(cell(f'{column(c)}{r}', rows[r][c]) for c in sorted(rows[r])) + '</row>'
        for r in sorted(rows))
    formats = ''.join(
        f'<conditionalFormatting sqref="{sqref}"><cfRule type="expression" dxfId="0" priority="{i}">'
        f'<formula>{escape(f)}</formula></cfRule></conditionalFormatting>'
        for i, (sqref, f) in enumerate(painted, 1))
    return f'{HEAD}<worksheet xmlns="{M}"><sheetData>{data}</sheetData>{formats}</worksheet>'


def main():
    count = len(sheets)
    parts = {
        '[Content_Types].xml': f'{HEAD}<Types xmlns="{P}/content-types">'
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/>'
        f'<Override PartName="/xl/workbook.xml" ContentType="{CT}.sheet.main+xml"/>'
        f'<Override PartName="/xl/styles.xml" ContentType="{CT}.styles+xml"/>'
        + ''.join(f'<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="{CT}.worksheet+xml"/>'
                  for i in range(1, count + 1)) + '</Types>',
        '_rels/.rels': f'{HEAD}<Relationships xmlns="{P}/relationships"><Relationship Id="rId1" '
        f'Type="{R}/officeDocument" Target="xl/workbook.xml"/></Relationships>',
        'xl/_rels/workbook.xml.rels': f'{HEAD}<Relationships xmlns="{P}/relationships">'
        + ''.join(f'<Relationship Id="rId{i}" Type="{R}/worksheet" Target="worksheets/sheet{i}.xml"/>'
                  for i in range(1, count + 1))
        + f'<Relationship Id="rId{count + 1}" Type="{R}/styles" Target="styles.xml"/></Relationships>',
        'xl/workbook.xml': f'{HEAD}<workbook xmlns="{M}" xmlns:r="{R}"><sheets>'
        + ''.join(f'<sheet name="{escape(s[0])}" sheetId="{i}" r:id="rId{i}"/>' for i, s in enumerate(sheets, 1))
        + '</sheets><definedNames>'
        + ''.join(f'<definedName name="{n}"' + (f' localSheetId="{s}"' if s is not None else '')
                  + f'>{escape(t)}</definedName>' for n, s, t in names)
        + '</definedNames></workbook>',
        'xl/styles.xml': f'{HEAD}<styleSheet xmlns="{M}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/>'
        '</font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill>'
        '<patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders>'
        '<cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="1"><xf/></cellXfs><dxfs count="1"><dxf>'
        '<fill><patternFill><bgColor rgb="FFFF0000"/></patternFill></fill></dxf></dxfs></styleSheet>',
    }
    for i, (_, values, painted) in enumerate(sheets, 1):
        parts[f'xl/worksheets/sheet{i}.xml'] = worksheet(values, painted)

    FIXTURE.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(FIXTURE / 'input.xlsx', 'w') as package:
        for name, text in parts.items():
            entry = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            entry.compress_type = zipfile.ZIP_STORED      # spec/fixtures/README.md §3
            package.writestr(entry, text.encode('utf-8'))

    lines = [f'{sheet}\t{sqref}\t{f}\t?' for sheet, _, painted in sheets for sqref, f in painted]
    (FIXTURE / 'rules.tsv').write_text('\n'.join(lines) + '\n', encoding='utf-8', newline='\n')
    print(len(lines), 'rules on', count, 'sheets')


if __name__ == '__main__':
    main()
