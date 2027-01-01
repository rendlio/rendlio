"""FS-01 section 6.12: what a pivot table's style does to its cells, on Excel's page.

    python fs01-pivot-paint.py author <dir> [name ...]    # Excel makes the pivot tables, and they are given their styles
    python fs01-pivot-paint.py ask <dir> [name ...]       # Excel's PDF of each workbook
    python fs01-pivot-paint.py read <dir> <name> [sheet ...]    # its rectangles, in the names of the parts
    python fs01-pivot-paint.py fixture <dir> <fixtures> [name ...]    # what was asked in <dir>, with Excel's answers

Excel lays out each pivot table itself, from one small list; nobody writes such a part by hand. Every part of the styles
states colours nobody else has, so a colour on the page names the part and the property that gave it. `author` and `ask`
take no turn at the computer's Excel by themselves. PyMuPDF to read. Dev-time tooling: no gate depends on it.
"""

import importlib.util
import json
import os
import re
import subprocess
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
loaded = importlib.util.spec_from_file_location("fs01_table_paint", os.path.join(HERE, "fs01-table-paint.py"))
tables = importlib.util.module_from_spec(loaded)
loaded.loader.exec_module(tables)

SIDES = tables.SIDES
PARTS = ("wholeTable headerRow totalRow firstColumn lastColumn firstRowStripe secondRowStripe firstColumnStripe secondColumnStripe "
         "firstHeaderCell firstSubtotalColumn secondSubtotalColumn thirdSubtotalColumn firstSubtotalRow secondSubtotalRow "
         "thirdSubtotalRow blankRow firstColumnSubheading secondColumnSubheading thirdColumnSubheading firstRowSubheading "
         "secondRowSubheading thirdRowSubheading pageFieldLabels pageFieldValues").split()
FLAGS = ("showRowHeaders", "showColHeaders", "showRowStripes", "showColStripes", "showLastColumn")
STRIPES = PARTS[5:9]

# The four styles: what lies under and what lies over, so that every part is seen, and all of it together.
STYLES = {
    "Under": PARTS[0:2] + PARTS[3:4] + PARTS[5:10],
    "Between": PARTS[10:17],
    "Over": PARTS[2:3] + PARTS[4:5] + PARTS[17:],
    "All": PARTS,
    # With the values in front the lines of an empty row stand otherwise in the first column (FS-01 section 6.12).
    "Filled": PARTS[10:17],
    "Ends": PARTS[3:5],
    # Two rectangles of one part that touch: the line of the first is the heavier one, or the darker of two thin ones.
    "Heavier": PARTS[10:16] + PARTS[17:23],
    "Darker": PARTS[10:16] + PARTS[17:23],
}
ALL = "rcRCl"

COMPACT, TABULAR, OUTLINE = 0, 1, 2
VALUES_ON_ROWS = 1
BELOW, ABOVE = 2, 1


def looks():
    """Style -> part -> property -> colour; and colour -> its name."""
    said, names = {}, {}
    for style, parts in STYLES.items():
        for part in parts:
            n = PARTS.index(part)
            for k, what in enumerate(("fill", "text") + SIDES):
                # A blank row's right line stands otherwise in its first cell, and no style of Excel's has the part.
                if (part, what) != ("blankRow", "right") and not (style == "Filled" and part == "blankRow" and what in SIDES):
                    green = 235 - k * 22 if style == "Darker" and what in SIDES else 60 + k * 22
                    colour = "%02X%02X%02X" % (255 - n * 5, green, (n * 47 + k * 11) % 256)
                    said.setdefault(style, {}).setdefault(part, {})[what] = colour
                    names[colour] = part + "." + what
    return said, names


def data():
    rows = [["Land", "Town", "Kind", "Year", "Ship", "Port", "Amount", "Weight"]]
    for land, towns in (("Ash", ("Alm", "Arn")), ("Birch", ("Bay", "Bek")), ("Cedar", ("Cley",))):
        for town in towns:
            for kind in ("grain", "salt"):
                for year in ("Y1", "Y2"):
                    for ship in ("Gull", "Tern"):
                        n = len(rows)
                        rows.append([land, town, kind, year, ship, "P%d" % (n % 3 + 1), n * 7 % 90 + 10, n * 13 % 50 + 1])
    return rows


class Book:
    """The pivot tables that Excel is asked to make, and what becomes of the workbook afterwards."""

    def __init__(self, name, fixture, even=None, styles=True, own=False, face=None):
        """`even`: columns of so many pixels; `own`: the pages stay as they are set up in Excel; `face`: the theme's for texts."""
        self.name, self.fixture, self.even, self.styles, self.own, self.face = name, fixture, even, styles, own, face
        self.pivots, self.style, self.hidden, self.sizes, self.low, self.wide = [], {}, {}, {}, set(), set()

    def pivot(self, sheet, at, style=None, flags=ALL, **case):
        """One pivot table; `flags`: r and c for the headers of rows and columns, R and C for their stripes, l for the last column."""
        name = "p%d" % (len(self.pivots) + 1)
        self.pivots.append(dict(case, name=name, sheet=sheet, at=at))
        self.style[name] = (style, flags)

    def three(self, sheet, columns, row=3, down=0, styles=("Under", "Between", "Over"), **case):
        """One pivot table three times, beside or under each other, with what lies under, between and over."""
        for at, style in enumerate(styles):
            self.pivot(sheet, column(2 + at * (columns + 1) if columns else 2) + str(row + at * (down + 1)), style, **case)


def column(n):
    return ("" if n <= 26 else chr(64 + (n - 1) // 26)) + chr(65 + (n - 1) % 26)


def parts_book():
    b = Book("parts", "STY/pivot-style-parts", even=80)
    b.three("Compact", 9, rows=["Land", "Town"], cols=["Year", "Ship"], data=["Amount"])
    b.three("Outline", 7, rows=["Land", "Town", "Kind"], cols=["Year"], data=["Amount"], layout=OUTLINE, subtotals=BELOW,
            fields={"Land": {"LayoutBlankLine": True}})
    b.three("Tabular", 9, rows=["Land", "Town"], cols=["Year", "Ship"], data=["Amount"], layout=TABULAR)
    b.three("Merged", 9, rows=["Land", "Town"], cols=["Year", "Ship"], data=["Amount"], layout=TABULAR, set={"MergeLabels": True})
    b.three("FourDeep", 5, rows=["Land", "Kind", "Year", "Ship"], cols=["Port"], data=["Amount"])
    b.three("FourWide", 0, down=11, rows=["Land"], cols=["Kind", "Year", "Ship", "Port"], data=["Amount"])
    b.three("ValuesBeside", 7, rows=["Land", "Town"], cols=["Year"], data=["Amount", "Weight"])
    b.three("ValuesBelow", 5, rows=["Land", "Town"], cols=["Year"], data=["Amount", "Weight"], valuesOnRows=2)
    b.three("ValuesFirst", 5, rows=["Land"], cols=["Year"], data=["Amount", "Weight"], valuesOnRows=1,
            styles=("Under", "Filled", "Over"))
    b.three("ValuesBefore", 8, rows=["Land"], cols=["Year"], data=["Amount", "Weight"], do="Put $pt.DataPivotField 'Position' ([int] 1)", flags="rcRC")
    b.three("Filters", 5, row=8, rows=["Land"], cols=["Year"], data=["Amount"], page=["Kind", "Ship", "Port"])
    b.three("FiltersOver", 9, row=8, rows=["Land"], cols=["Year"], data=["Amount"], page=["Kind", "Ship", "Port", "Town"],
            set={"PageFieldOrder": 2, "PageFieldWrapCount": 3})
    b.three("Hidden", 9, rows=["Land", "Town"], cols=["Year", "Ship"], data=["Amount"])
    b.hidden["Hidden"] = ((3, 7, 13), (5, 10, 15, 20, 25, 30))
    # The second of two columns of labels, where a part begins. Under the heading of the first the lines are others (FS-01 section 6.12).
    b.three("HiddenLabels", 7, rows=["Land", "Town"], cols=["Year"], data=["Amount"], layout=OUTLINE, subtotals=BELOW, styles=("Between", "Over"))
    b.hidden["HiddenLabels"] = ((), (3, 11))
    # Hidden where a part of many rows ends, and where one begins: its first row has the line of its end there, the others the one within it.
    b.pivot("HiddenEnds", "B3", "Ends", rows=["Land", "Town"], cols=["Year"], data=["Amount", "Weight"], layout=OUTLINE)
    b.hidden["HiddenEnds"] = ((), (3, 8))
    b.low.add("MergedLow")
    b.pivot("MergedLow", "B3", "Under", rows=["Land", "Town"], cols=["Year"], data=["Amount"], layout=TABULAR, set={"MergeLabels": True},
            do="Put $pt.TableRange1 'HorizontalAlignment' ([int] -4131)")
    for n, flags in enumerate(("", "r", "c", "R", "C", "l", "rc", "RC")):
        b.pivot("Switches", column(2 + n % 4 * 8) + str(3 + n // 4 * 14), "All", flags, rows=["Land", "Town"], cols=["Year"], data=["Amount", "Weight"])
    for n, more in enumerate((dict(rows=["Land"], data=["Amount"]), dict(rows=["Land"], data=["Amount", "Weight"]), dict(rows=["Land", "Town"]),
                              dict(cols=["Year", "Ship"], data=["Amount"]), dict(data=["Amount"]), dict(data=["Amount", "Weight"]),
                              dict(rows=["Land"], cols=["Year"]),
                              dict(rows=["Land"], cols=["Year"], data=["Amount"], set={"RowGrand": False}),
                              dict(rows=["Land"], cols=["Year"], data=["Amount"], set={"ColumnGrand": False}),
                              dict(rows=["Land"], data=["Amount"], set={"RowGrand": False}),
                              dict(rows=["Land"], data=["Amount"], set={"ColumnGrand": False}),
                              dict(rows=["Land"], cols=["Year"], data=["Amount"], set={"DisplayFieldCaptions": False}))):
        b.pivot("Few", column(2 + n % 4 * 8) + str(3 + n // 4 * 12), "All", **more)
    # One row of values under the names of the columns: a grand total only where it has a label beside it.
    for n, more in enumerate((dict(cols=["Year"], data=["Amount", "Weight"]), dict(cols=["Land"], data=["Amount", "Weight"], set={"RowGrand": False}),
                              dict(data=["Amount", "Weight"], layout=TABULAR, set={"InGridDropZones": True}),
                              dict(cols=["Year"], data=["Amount"], layout=TABULAR, set={"InGridDropZones": True}))):
        b.pivot("OneRow", column(2 + n % 2 * 9) + str(3 + n // 2 * 8), "All", **more)
    # Subtotals that are none: of a list without a value field, and the functions of an innermost field.
    for n, more in enumerate((dict(rows=["Land", "Town"], layout=TABULAR), dict(rows=["Land", "Town", "Kind"], layout=TABULAR),
                              dict(rows=["Land", "Town"], layout=TABULAR, set={"InGridDropZones": True}))):
        b.pivot("Lists", column(2 + n * 5) + "3", "All", ALL if n < 2 else "cRCl", **more)
    some = "Put $pt.PivotFields('%s') 'Subtotals' ([object[]] (@($false, $true, $false, $true) + @($false) * 8))"
    b.wide |= {"Functions", "Touching"}    # Excel leaves the letters out that stand beyond a cell.
    b.pivot("Functions", "B3", "All", rows=["Land", "Town"], cols=["Year"], data=["Amount"], do=some % "Town")
    b.pivot("Functions", "H3", "Between", rows=["Land"], cols=["Year", "Ship"], data=["Amount"], do=some % "Ship")
    b.three("ValuesWide", 0, down=11, rows=["Land"], cols=["Year", "Ship", "Port"], data=["Amount", "Weight"])
    for n, style in enumerate(("Heavier", "Darker")):
        folded = "foreach ($i in $pt.PivotFields('Town').PivotItems()) { Put $i 'ShowDetail' $false }"
        b.pivot("Touching", "B%d" % (3 + n * 30), style, rows=["Land", "Town"], cols=["Year", "Ship"], data=["Amount", "Weight"], valuesOnRows=3)
        b.pivot("Touching", "K%d" % (3 + n * 30), style, rows=["Land"], cols=["Year", "Ship"], data=["Amount", "Weight"])
        b.pivot("Touching", "K%d" % (13 + n * 30), style, rows=["Land", "Town", "Kind"], cols=["Year"], data=["Amount"], do=folded)
    # Neither values nor the headers of the rows, which lie over the stripes.
    b.pivot("Few", "B42", "All", "cRCl", rows=["Land", "Town"])
    for n, style in enumerate(("ALL", "pivotstylemedium9", "PivotStyleLight16", "TableStyleMedium2", "NotForPivots", "Nowhere")):
        b.pivot("Names", column(2 + n % 3 * 6) + str(3 + n // 3 * 10), style, rows=["Land"], cols=["Year"], data=["Amount"])
    for n, sizes in enumerate(((2, 1), (1, 2), (3, 2))):
        b.sizes["Bands%d" % n] = sizes
        b.pivot("Bands", column(2 + n * 11) + "3", "Bands%d" % n, "RC", rows=["Land", "Town"], cols=["Year", "Ship"], data=["Amount"])
    return b


def built_in_book():
    b = Book("built-in", "STY/pivot-style-built-in", styles=False)
    kinds = [kind + str(n) for kind, numbers in (("Light", (1, 8, 15, 16, 22)), ("Medium", (2, 8, 9, 15, 22)), ("Dark", (1, 8, 15, 23)))
             for n in numbers]
    for n, kind in enumerate(kinds):
        b.pivot("Styles%d" % (n // 5 + 1), column(2 + n % 5 // 2 * 6) + str(3 + n % 2 * 18), "PivotStyle" + kind, ("rcR", "rcRl", "rcC")[n % 3],
                rows=["Land", "Town"], cols=["Year"], data=["Amount"])
    # The room of the button before a label: who has it, and how wide it is.
    deep = dict(rows=["Land", "Town", "Kind"], cols=["Year", "Ship"], data=["Amount"])
    b.pivot("Buttons", "B3", "PivotStyleLight16", "rc", **deep)
    b.pivot("Buttons", "K3", "PivotStyleLight16", "rc", **deep, layout=TABULAR)
    b.pivot("Steps", "B3", "PivotStyleLight16", "rc", rows=["Land", "Town", "Kind"], data=["Amount"], set={"CompactRowIndent": 0})
    b.pivot("Steps", "E3", "PivotStyleLight16", "rc", rows=["Land", "Town", "Kind"], data=["Amount"], set={"CompactRowIndent": 3})
    b.pivot("Steps", "H3", "PivotStyleLight16", "rc", rows=["Land", "Town", "Kind"], data=["Amount"], set={"ShowDrillIndicators": False})
    b.pivot("Steps", "K3", "PivotStyleLight16", "rc", rows=["Land", "Town", "Kind"], data=["Amount"],
            set={"CompactLayoutRowHeader": "Rows"}, do="Put $pt.TableRange1.Font 'Size' 18.0; [void] $pt.TableRange1.EntireColumn.AutoFit()")
    b.pivot("Steps", "N3", "PivotStyleLight16", "rc", rows=["Land"], data=["Amount", "Weight"], valuesOnRows=2)
    # What a cell says itself, and a rule bound to the pivot table, over the style.
    b.pivot("Over", "B3", "PivotStyleMedium9", "rcRl", rows=["Land", "Town"], cols=["Year"], data=["Amount"], do=(
        "$c = $sheet.Range('C6'); Put $c.Interior 'Color' 0x99E6FF; Put $c.Font 'Color' 0x0000C0; "
        "Put $sheet.Range('D7').Font 'Bold' $true; Put $sheet.Range('E5').Font 'Bold' $false; Put $sheet.Range('B8') 'HorizontalAlignment' ([int] -4108); "
        "Put $sheet.Range('B9') 'HorizontalAlignment' ([int] -4152)"))
    b.pivot("Over", "H3", "PivotStyleMedium9", "rcRl", rows=["Land", "Town"], cols=["Year"], data=["Amount"], do=(
        "$scale = $sheet.Range('I6').FormatConditions.AddColorScale(2); Put $scale 'ScopeType' 2; "
        "Put $scale.ColorScaleCriteria.Item(1).FormatColor 'Color' 0xFFFFFF; Put $scale.ColorScaleCriteria.Item(2).FormatColor 'Color' 0x50B000"))
    # A number format with a colour in it takes the style's colour from every number, not only from those it colours itself.
    b.pivot("Over", "N3", "PivotStyleDark1", "rcRl", rows=["Land", "Town"], cols=["Year"], data=["Amount"],
            do="Put $pt.DataFields(1) 'NumberFormat' '#,##0;[Red]-#,##0'")
    # A rule that is worked out for each group of the rows or of the columns: the cells of one field under one item of the field before.
    top, average = "'AddTop10'; Put $f 'Rank' ([int] 1)", "'AddAboveAverage'"
    rows_of, columns_of = 1, 2
    for sheet, at, how, groups, cell, more in (
            ("Groups", "B3", top, rows_of, (2, 1), dict(rows=["Land", "Town"], cols=["Year"])),
            ("Groups", "H3", top, columns_of, (1, 1), dict(rows=["Land"], cols=["Year", "Ship"])),
            ("Groups", "R3", top + "; Put $f 'TopBottom' ([int] 0)", rows_of, (2, 1), dict(rows=["Land", "Town"], data=["Amount", "Weight"])),
            ("Groups", "B18", average, rows_of, (2, 1), dict(rows=["Land", "Town"], cols=["Year"])),
            ("Groups", "H18", average, columns_of, (1, 1), dict(rows=["Land"], cols=["Year", "Ship"])),
            ("Groups", "R18", top, rows_of, (3, 1), dict(rows=["Land", "Town"], cols=["Year"], data=["Amount", "Weight"], valuesOnRows=3)),
            # Where a cell of a group is empty the average paints none of it.
            ("GroupsEmpty", "B3", average, rows_of, (1, 1), dict(rows=["Town", "Kind", "Ship"], cols=["Port"], layout=TABULAR)),
            ("GroupsEmpty", "J3", top, rows_of, (1, 1), dict(rows=["Town", "Kind", "Ship"], cols=["Port"], layout=TABULAR))):
        b.pivot(sheet, at, "PivotStyleLight16", "rc", **dict(dict(data=["Amount"]), **more), do=(
            "$f = Call $pt.DataBodyRange.Cells.Item(%d, %d).FormatConditions %s; Put $f 'ScopeType' ([int] 1); "
            "Put $f 'CalcFor' ([int] %d); Put $f.Interior 'Color' 65535.0" % (*cell, how, groups)))
    return b


PAGE = "$p = $sheet.PageSetup; Put $p 'PaperSize' ([int] 9); Put $p 'LeftHeader' '&A'; "


def pages_book():
    """What a pivot table does to the pages: where they end, and which labels stand once more at the head of the next."""
    b = Book("pages", "LAY/pivot-pages", styles=False, own=True)

    def pivot(sheet, breaks=(), do="", rows=("Land", "Town", "Kind"), cols=("Year",), values=("Amount",), layout=TABULAR, **more):
        broken = 'foreach ($r in %s) { [void] $sheet.HPageBreaks.Add($sheet.Range("A$r")) }; ' % ", ".join(map(str, breaks)) if breaks else ""
        b.pivot(sheet, "B3", "PivotStyleLight16", "rc", rows=list(rows), cols=list(cols), data=list(values), layout=layout,
                do=PAGE + "Put $pt.TableRange1 'ColumnWidth' 13.0; " + broken + do, **more)

    ends = {"LayoutPageBreak": True}
    pivot("Tabular", (6, 7, 8, 11, 13, 23))
    pivot("Outline", (6, 7, 8, 9, 10), layout=OUTLINE, subtotals=BELOW)
    pivot("Compact", (6, 7), layout=COMPACT)
    pivot("Mixed", (6, 7, 8, 9), layout=COMPACT, fields={"Town": {"LayoutForm": 1, "LayoutCompactRow": False}})
    pivot("Blank", (6, 8, 9, 10), fields={"Town": {"LayoutBlankLine": True}})
    pivot("ValuesLast", (6, 7, 10), rows=("Land", "Town"), values=("Amount", "Weight"), valuesOnRows=3)
    pivot("ValuesFirst", (6, 7, 8), rows=("Land", "Town"), values=("Amount", "Weight"), valuesOnRows=1)
    pivot("Repeated", (6, 7), fields={"Land": {"RepeatLabels": True}})
    pivot("Off", (6, 7), set={"RepeatItemsOnEachPrintedPage": False})
    pivot("Buttonless", (6, 7), set={"ShowDrillIndicators": False})
    pivot("Titles", (6, 8), "Put $p 'PrintTitleRows' '$3:$4'")
    pivot("Area", (), "Put $p 'PrintArea' 'B9:F20'")
    pivot("Hidden", (6, 8), "Put $sheet.Rows.Item(6) 'Hidden' $true; Put $sheet.Rows.Item(8) 'Hidden' $true")
    pivot("Formats", (6, 7), "Put $sheet.Range('B5').Font 'Color' ([int] 192); Put $sheet.Range('C6').Font 'Color' ([int] 49152); "
          "Put $sheet.Range('C5') 'HorizontalAlignment' ([int] -4152)")
    across = 'foreach ($c in "%s") { [void] $sheet.VPageBreaks.Add($sheet.Range("${c}1")) }; '
    here = across % '", "'.join("DEG")
    ships = dict(rows=("Land",), cols=("Year", "Ship"))
    pivot("Columns", (), here, **ships)
    pivot("ColumnsCompact", (), here, layout=COMPACT, **ships)
    pivot("ColumnsDeep", (), across % '", "'.join("DEFGIK"), rows=("Land",), cols=("Year", "Ship", "Kind"))
    pivot("ColumnsValues", (), here, rows=("Land",), values=("Amount", "Weight"))
    pivot("ColumnsHidden", (), here + "Put $sheet.Columns.Item(4) 'Hidden' $true", **ships)
    pivot("ColumnsTitles", (6, 7), here + "Put $p 'PrintTitleColumns' '$B:$C'; Put $p 'PrintTitleRows' '$3:$5'", cols=("Year", "Ship"))
    pivot("ColumnsTall", (), here + "Put $sheet.Range('A4') 'RowHeight' ([double] 80)", **ships)
    pivot("ColumnsAuto", rows=("Land", "Town"), values=("Amount", "Weight"))
    pivot("ColumnsWide", rows=("Land",), cols=("Year", "Ship", "Kind"))
    pivot("ColumnsRows", (), here, rows=("Land", "Town"), cols=("Year", "Ship"))
    pivot("ColumnsBoth", (), here, rows=("Land", "Town"), values=("Amount", "Weight"))
    three = dict(cols=("Year", "Ship", "Kind"))
    pivot("ColumnsThree", (), across % '", "'.join("EFGHI"), rows=("Land", "Town"), **three)
    pivot("ColumnsSix", (), across % '", "'.join("FGHIJ"), **three)
    pivot("ColumnsFlat", (), across % '", "'.join("DEFGH"), rows=("Land", "Town"), layout=COMPACT, **three)
    inner = dict(cols=("Year", "Ship"), values=("Amount", "Weight"))
    each = across % '", "'.join("DEFGHIJ")
    pivot("ColumnsInner", (), each, layout=COMPACT, **inner)
    pivot("ColumnsInnerTwo", (), each, rows=("Land", "Town"), layout=COMPACT, **inner)
    pivot("ColumnsInnerRows", (), across % '", "'.join("EFGHIJK"), rows=("Land", "Town"), valuesOnRows=3, cols=("Year", "Ship", "Kind"), values=("Amount", "Weight"))
    pivot("ColumnsOnRows", (), here, rows=("Land",), valuesOnRows=2, layout=COMPACT, **inner)
    pivot("ColumnsLone", (), "Put $pt.TableRange1 'ColumnWidth' 19.0", rows=("Land",), cols=("Year", "Ship"), values=("Amount", "Weight"))
    pivot("ColumnsOff", (), here, set={"RepeatItemsOnEachPrintedPage": False}, **ships)
    pivot("Ends", layout=COMPACT, fields={"Land": ends})
    pivot("EndsInner", fields={"Town": ends})
    pivot("EndsBoth", layout=OUTLINE, fields={"Land": dict(ends, LayoutBlankLine=True), "Town": ends})
    pivot("EndsNone", fields={"Kind": ends})
    fold = "Put $pt.PivotFields('Town').PivotItems('Alm') 'ShowDetail' $false; "
    pivot("EndsFolded", (), fold, fields={"Land": ends, "Town": ends})
    pivot("EndsFoldedInner", (), fold, layout=COMPACT, fields={"Town": ends})
    pivot("EndsValues", rows=("Land", "Town"), values=("Amount", "Weight"), valuesOnRows=3, fields={"Town": ends})
    # What is left of an item on the page after the one that its rows fill: one row, two, and one with a full page behind it.
    high = "Put $sheet.Range('%s') 'RowHeight' ([double] %s); "
    # A page that begins with the last item of a field and its subtotal, of the field that never ends one.
    pivot("EndsLast", (), high % ("A3:A9", 115), fields={"Kind": ends})
    pivot("LeftOne", (), high % ("A3:A11", 80), layout=COMPACT, fields={"Land": ends})
    pivot("LeftTwo", (), high % ("A3:A11", 95), layout=COMPACT, fields={"Land": ends})
    pivot("LeftThen", (), high % ("A3:A11", 80) + high % ("A12:A18", 120), layout=COMPACT, fields={"Land": ends})
    pivot("LeftTotal", (), high % ("A3:A11", 80), rows=("Land", "Town"), values=("Amount", "Weight"), fields={"Land": ends})
    pivot("LeftSubtotal", (), high % ("A3:A11", 80), fields={"Land": ends})
    pivot("LeftBlank", (), high % ("A3:A12", 75), layout=COMPACT, fields={"Land": dict(ends, LayoutBlankLine=True)})
    pivot("LeftManual", (11,), layout=COMPACT, fields={"Land": ends})
    pivot("LeftTwice", (), high % ("A3:A11", 80) + high % ("A12:A18", 85), layout=COMPACT, fields={"Land": ends})
    pivot("LeftHidden", (), high % ("A3:A9", 120) + "Put $sheet.Rows.Item(8) 'Hidden' $true")
    pivot("LeftBoth", (), high % ("A3:A11", 95), fields={"Land": ends})
    pivot("LeftNone", (), high % ("A3:A23", 80), fields={"Kind": ends})
    pivot("LeftInner", (), high % ("A3:A11", 80), layout=COMPACT, fields={"Town": ends})
    pivot("LeftArea", (), "Put $p 'PrintArea' 'B11:F23'", layout=COMPACT, fields={"Land": ends})
    pivot("EndsColumn", rows=("Land",), cols=("Year", "Ship"), fields={"Year": ends})
    off = "Put $pt.PivotFields('%s') 'Subtotals' ([object[]] (@($false) * 12)); "
    pivot("SinglesOff", (), off % "Town", rows=("Town", "Land"), fields={"Town": ends})
    pivot("SinglesFirst", (), off % "Land" + "Put $pt.PivotFields('Town').PivotItems('Arn') 'Visible' $false", rows=("Land", "Town"), fields={"Land": ends})
    pivot("SinglesFolded", (), off % "Town" + "Put $pt.PivotFields('Town').PivotItems('Bay') 'ShowDetail' $false", rows=("Town", "Kind"), fields={"Town": ends})
    pivot("Singles", rows=("Town", "Land"), fields={"Town": ends})
    pivot("SinglesFull", (), high % ("A3:A20", 80), rows=("Town", "Land"), layout=COMPACT, fields={"Town": ends})
    fit = "Put $p 'Zoom' $false; Put $p 'FitToPagesWide' ([int] 1); Put $p 'FitToPagesTall' %s"
    pivot("Fitted", (), fit % "([int] 1)", layout=COMPACT, fields={"Land": ends})
    pivot("FittedWide", (), fit % "$false", layout=COMPACT, fields={"Land": ends})
    return b


def breaks_book():
    """A page for every row and every column: which of the lines between two of them stand on both pages."""
    b = Book("breaks", "STY/pivot-style-breaks", own=True)
    rows = "foreach ($r in 4..18) { [void] $sheet.HPageBreaks.Add($sheet.Range(\"A$r\")) }"
    columns = "foreach ($c in 3..9) { [void] $sheet.VPageBreaks.Add($sheet.Cells.Item(1, $c)) }"
    for style in ("Under", "Between", "Over", "All"):
        b.pivot("Rows" + style, "B3", style, rows=["Land", "Town"], cols=["Year"], data=["Amount"], layout=OUTLINE, subtotals=BELOW,
                fields={"Land": {"LayoutBlankLine": True}}, do=PAGE + rows)
        b.pivot("Columns" + style, "B3", style, rows=["Land"], cols=["Year", "Ship"], data=["Amount"], do=PAGE + columns)
    return b


def buttons_book():
    """Pivot charts with their field buttons."""
    b = Book("buttons", "CHT/pivot-field-buttons", styles=False, own=True, face="Calibri")
    right, left, top, bottom, corner, column, bar, pie = -4152, -4131, -4160, -4107, 2, 51, 57, 5

    def chart(sheet, rows=("Land",), cols=("Year",), values=("Amount",), page=(), kind=column, legend=right, title=False, w=400, h=220, do="", **more):
        b.pivot(sheet, "B4" if page else "B1", "PivotStyleLight16", "rc", rows=list(rows), cols=list(cols), data=list(values), page=list(page), do=PAGE + (
            "$s = $sheet.Shapes.AddChart2(201, %d, 12, 480, %d, %d); $c = $s.Chart; [void] $c.SetSourceData($pt.TableRange1); "
            "Put $c 'HasTitle' $%s; Put $c 'HasLegend' $%s; " % (kind, w, h, str(title).lower(), str(bool(legend)).lower())
            + ("Put $c.Legend 'Position' ([int] %d); " % legend if legend else "") + do), **more)

    font = "$f = $c.ChartArea.Format.TextFrame2.TextRange.Font; "
    two, both, port, kinds = ("Land", "Town"), ("Year", "Ship"), ("Port",), ("Year", "Ship", "Kind")
    chart("Column")
    chart("All", two, both, page=("Port", "Kind"), title=True)
    chart("Bottom", two, both, page=port, legend=bottom)
    chart("Top", two, both, title=True, legend=top)
    chart("Left", two, both, legend=left)
    chart("NoLegend", two, legend=None)
    chart("Corner", legend=corner)
    chart("CornerFull", cols=both, legend=corner)
    chart("Bar", kind=bar)
    chart("BarBottom", two, both, kind=bar, legend=bottom, page=port)
    chart("BarThree", two + ("Kind",), kind=bar)
    chart("Pie", cols=(), kind=pie, title=True)
    chart("PieTwo", two, cols=(), kind=pie, title=True)
    chart("PieColumns", kind=pie, title=True)
    chart("Line", two, both, kind=4)
    chart("Values", cols=(), values=("Amount", "Weight"), do="Put $pt.DataPivotField 'Caption' 'Figures'")
    chart("ValuesBelow", cols=(), values=("Amount", "Weight"), valuesOnRows=2)
    chart("Long", fields={"Year": {"Caption": "Year of the trip"}})
    chart("LongBottom", fields={"Year": {"Caption": "Year of the trip"}}, legend=bottom)
    chart("Filtered", two, page=port, do="Put $pt.PivotFields('Land').PivotItems('Birch') 'Visible' $false; Put $pt.PivotFields('Port') 'CurrentPage' 'P2'")
    chart("Placed", do="Put $c.Legend 'Left' 60.0; Put $c.Legend 'Top' 40.0")
    for h in (110, 140, 170):
        chart("Three%d" % h, cols=kinds, h=h)
    # Eight names in rows of two or three. Their own captions make the columns wider, and the chart with them: its size once more.
    def names(w, h, **more):
        chart(w=w, h=h, rows=("Port",), cols=("Kind", "Ship"), page=("Land",), values=("Amount", "Weight"), do=(
            "Put $pt.DataFields(1) 'Caption' 'Sum Amount'; Put $pt.DataFields(2) 'Caption' 'Sum Weight'; "
            "Put $s 'Width' ([single] %d); Put $s 'Height' ([single] %d)" % (w, h)), **more)

    names(360, 216, sheet="LegendRows", legend=bottom, title=True)
    names(300, 170, sheet="LegendTwo", legend=bottom, title=True)
    names(300, 170, sheet="LegendTop", legend=top)
    chart("Some", two, both, page=port, do="Put $c 'ShowReportFilterFieldButtons' $false; Put $c 'ShowLegendFieldButtons' $false")
    chart("Others", two, both, page=port, do="Put $c 'ShowValueFieldButtons' $false; Put $c 'ShowAxisFieldButtons' $false")
    chart("None", two, both, page=port, do="Put $c 'ShowAllFieldButtons' $false")
    for size in (8, 12, 18):
        chart("Size%d" % size, two, both, page=port, do=font + "Put $f 'Size' ([single] %d)" % size)
    chart("Coloured", two, both, page=port, do=font + "Put $f 'Bold' ([int] -1); Put $f.Fill.ForeColor 'RGB' ([int] 192)")
    return b


BOOKS = [parts_book(), built_in_book(), breaks_book(), pages_book(), buttons_book()]
CAPTIONS = {"Amount": "Paid", "Weight": "Tons"}

AUTHOR = r"""
$ErrorActionPreference = 'Stop'
. $env:PROBE_LIB
function Call($on, $name) { [RealWorkbooks.Com]::Call($on, $name, [object[]] $args) }
function Put($on, $name, $value) { [RealWorkbooks.Com]::Set($on, $name, $value) }
$plan = Get-Content -Raw $env:PROBE_PLAN | ConvertFrom-Json
foreach ($one in $plan.books) {
    $excel = Start-Excel
    try {
        Set-Limit $excel 4
        $book = $excel.App.Workbooks.Add(-4167)
        $normal = $book.Styles.Item('Normal'); Put $normal.Font 'Name' 'Calibri'; Put $normal.Font 'Size' 11.0
        if ($one.face) { Put $book.Theme.ThemeFontScheme.MinorFont.Item(1) 'Name' ([string] $one.face) }
        $data = $book.Worksheets.Item(1); $data.Name = 'Data'
        $h = $plan.data.Count; $w = $plan.data[0].Count
        $cells = [object[,]]::new($h, $w)
        for ($r = 0; $r -lt $h; $r++) { for ($c = 0; $c -lt $w; $c++) { $v = $plan.data[$r][$c]; $cells[$r, $c] = $v -is [string] ? $v : [double] $v } }
        Put $data.Range($data.Cells.Item(1, 1), $data.Cells.Item($h, $w)) 'Value2' $cells
        $cache = $book.PivotCaches().Create(1, "Data!R1C1:R${h}C${w}", 8)
        $made = @{}
        foreach ($case in $one.pivots) {
            if (-not $made[$case.sheet]) {
                $sheet = $book.Worksheets.Add([Type]::Missing, $book.Worksheets.Item($book.Worksheets.Count)); $sheet.Name = $case.sheet
                $made[$case.sheet] = $true
            }
            $sheet = $book.Worksheets.Item([string] $case.sheet)
            $pt = $cache.CreatePivotTable($sheet.Range($case.at), $case.name, $true, 8)
            Put $pt 'ManualUpdate' $true
            foreach ($f in $case.page) { Put $pt.PivotFields($f) 'Orientation' 3 }
            foreach ($f in $case.rows) { Put $pt.PivotFields($f) 'Orientation' 1 }
            foreach ($f in $case.cols) { Put $pt.PivotFields($f) 'Orientation' 2 }
            foreach ($f in $case.data) { [void] $pt.AddDataField($pt.PivotFields($f), [string] $plan.captions.$f, -4157) }
            if ($null -ne $case.layout) { [void](Call $pt 'RowAxisLayout' ([int] $case.layout)) }
            if ($case.valuesOnRows) { Put $pt.DataPivotField 'Orientation' 1; Put $pt.DataPivotField 'Position' ([int] $case.valuesOnRows) }
            foreach ($p in $case.set.PSObject.Properties) { $v = $p.Value; Put $pt $p.Name ($v -is [long] ? [int] $v : $v) }
            if ($null -ne $case.subtotals) { [void](Call $pt 'SubtotalLocation' ([int] $case.subtotals)) }
            foreach ($field in $case.fields.PSObject.Properties) {
                foreach ($p in $field.Value.PSObject.Properties) { $v = $p.Value; Put $pt.PivotFields($field.Name) $p.Name ($v -is [long] ? [int] $v : $v) }
            }
            Put $pt 'ManualUpdate' $false
            if ($case.do) {
                try { . ([scriptblock]::Create($case.do)) } catch { "$($case.sheet): $($_.Exception.Message)"; $failed++ }
            }
        }
        $book.SaveAs((Join-Path $env:PROBE_DIR "$($one.name).raw.xlsx"), 51)
        "$($one.name) : made, $([int] ([DateTime]::Now - $excel.Born).TotalSeconds) s"
        $book.Close($false)
    }
    finally { $f = $pt = $p = $s = $c = $scale = $sheet = $cache = $data = $normal = $book = $null; Stop-Excel $excel }
}
if ($failed) { exit 1 }
"""

ASK = r"""
$ErrorActionPreference = 'Stop'
. $env:PROBE_LIB
foreach ($name in $env:PROBE_NAMES -split ';') {
    $excel = Start-Excel
    try {
        Set-Limit $excel 3
        $book = [RealWorkbooks.Com]::Call($excel.App.Workbooks, 'Open', (Join-Path $env:PROBE_DIR "$name.xlsx"), 0, $true, $null, 'x', 'x', $true,
            $null, $null, $null, $false, $null, $false, $null, 0)
        $book.ExportAsFixedFormat(0, (Join-Path $env:PROBE_DIR "$name.pdf"), 0, $true, $false)
        "$name : asked, $([int] ([DateTime]::Now - $excel.Born).TotalSeconds) s"
        $book.Close($false)
    }
    finally { $book = $null; Stop-Excel $excel }
}
"""


def excel(script, directory, **more):
    done = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", script], stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                          stdin=subprocess.DEVNULL,
                          env=dict(os.environ, PROBE_DIR=os.path.abspath(directory),
                                   PROBE_LIB=os.path.join(HERE, "..", "real-workbooks", "lib", "excel.ps1"), **more),
                          creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    print(done.stdout.decode("utf-8", "replace"))
    return done.returncode


def author(directory, books):
    os.makedirs(directory, exist_ok=True)
    plan = os.path.join(os.path.abspath(directory), "plan.json")
    with open(plan, "w", encoding="utf-8") as out:
        json.dump(dict(data=data(), captions=CAPTIONS, books=[dict(name=b.name, face=b.face, pivots=b.pivots) for b in books]), out)
    code = excel(AUTHOR, directory, PROBE_PLAN=plan)
    for b in books:
        if code == 0:
            dress(b, os.path.join(directory, b.name + ".raw.xlsx"), os.path.join(directory, b.name + ".xlsx"))
    return code


def clean(name, text):
    """Nobody's name and nobody's folder."""
    for pattern, new in ((r'<mc:AlternateContent[^>]*><mc:Choice Requires="x15"><x15ac:absPath.*?</mc:AlternateContent>', ""),
                         (r"(?<=<dc:creator>)[^<]*", "Rendlio"), (r"(?<=<cp:lastModifiedBy>)[^<]*", "Rendlio"),
                         (r"<(Company|Manager)>[^<]*</\1>", ""), (r'(?<= refreshedBy=")[^"]*', "Rendlio")):
        text = re.sub(pattern, new, text, flags=re.S)
    return text


def dxf(says, heavy=()):
    fill = '<fill><patternFill patternType="solid"><fgColor rgb="FF{0}"/><bgColor rgb="FF{0}"/></patternFill></fill>'.format(says["fill"])
    lines = "".join('<%s style="%s"><color rgb="FF%s"/></%s>' % (s, "medium" if s in heavy else "thin", says[s], s) for s in SIDES if s in says)
    return '<dxf><font><color rgb="FF%s"/></font>%s<border>%s</border></dxf>' % (says["text"], fill, lines)


def styles_of(book, text):
    """styles.xml with the styles of the probe and no others."""
    said, _ = looks()
    for name, (first, second) in book.sizes.items():
        said[name] = {part: dict(said["All"][part], size=size) for part, size in zip(STRIPES, (first, second, first, second))}
    # One of the workbook under a name of Excel's, and one that it keeps for tables.
    said["PivotStyleLight16"] = said["NotForPivots"] = {part: said["All"][part] for part in ("wholeTable", "headerRow", "firstColumn")}
    dxfs, elements = [], ""
    for name, parts in said.items():
        inner = ""
        for part in PARTS:
            if part in parts:
                size = ' size="%d"' % parts[part]["size"] if "size" in parts[part] else ""
                inner += '<tableStyleElement type="%s"%s dxfId="%d"/>' % (part, size, len(dxfs))
                dxfs.append(dxf(parts[part], ("right", "bottom") if name == "Heavier" else ()))
        elements += '<tableStyle name="%s" %s="0" count="%d">%s</tableStyle>' % (
            name, "pivot" if name == "NotForPivots" else "table", len(parts), inner)
    text = re.sub(r"<dxfs[^>]*/>|<dxfs.*?</dxfs>", '<dxfs count="%d">%s</dxfs>' % (len(dxfs), "".join(dxfs)), text, flags=re.S)
    return re.sub(r"<tableStyles[^>]*/>|<tableStyles.*?</tableStyles>",
                  '<tableStyles count="%d" defaultTableStyle="TableStyleMedium2" defaultPivotStyle="PivotStyleLight16">%s</tableStyles>'
                  % (len(said), elements), text, flags=re.S)


def sheet_of(book, name, text):
    """A sheet with its name in the header, all of it on one page if the probe asks for no other."""
    if book.own:
        return re.sub(r' (tabSelected="1"|x14ac:dyDescent="[^"]*")', "", re.sub(r'(<pageSetup [^>]*?) r:id="[^"]*"', r"\1", text))
    if book.even:
        width = "%.6g" % ((book.even + (30 if name in book.wide else 0) - 5) / 7 + 5 / 7)
        rows, columns = book.hidden.get(name, ((), ()))
        text = re.sub(r"<cols>.*?</cols>", "", text, flags=re.S)
        text = re.sub(r"<sheetFormatPr[^>]*/>", '<sheetFormatPr defaultRowHeight="15"/><cols>%s</cols>' % "".join(
            '<col min="%d" max="%d" width="%s" customWidth="1"%s/>' % (c, c, width, ' hidden="1"' if c in columns else "") for c in range(1, 105)), text)
        text = re.sub(r"(<row [^>]*?)( ht=\"[^\"]*\"| customHeight=\"1\")+", r"\1", text)
        for r in rows:
            text = text.replace('<row r="%d"' % r, '<row r="%d" hidden="1"' % r)
        if name in book.low:
            text = text.replace("<row ", '<row ht="9" customHeight="1" ')
    text = re.sub(r' (tabSelected="1"|x14ac:dyDescent="[^"]*")', "", text)
    text = re.sub(r"<pageSetup[^>]*/>|<pageMargins[^>]*/>|<headerFooter.*?</headerFooter>", "", text, flags=re.S)
    scale = book.even and (40 if name in ("FourWide", "ValuesWide") else 50) or 100
    page = ('<pageMargins left="0.5" right="0.25" top="0.75" bottom="0.25" header="0.3" footer="0.1"/><pageSetup paperSize="8" scale="%d" '
            'orientation="landscape"/><headerFooter><oddHeader>&amp;L&amp;A</oddHeader></headerFooter>') % scale
    at = min(i for i in (text.find(t) for t in ("<drawing", "<legacyDrawing", "<tableParts", "<extLst", "</worksheet>")) if i > 0)
    return text[:at] + page + text[at:]


def dress(book, raw, target):
    source = zipfile.ZipFile(raw)
    names, relations = {}, source.read("xl/_rels/workbook.xml.rels").decode("utf-8")
    for name, part in re.findall(r'<sheet [^>]*?name="([^"]*)"[^>]*?r:id="([^"]*)"', source.read("xl/workbook.xml").decode("utf-8")):
        to = re.search(r'<Relationship [^>]*?Id="%s"[^>]*>' % part, relations)[0]
        names["xl/" + re.search(r'Target="([^"]*)"', to)[1]] = name
        # In the order of the sheets: some of the tests take the parts by it.
        relations = relations.replace(to, "").replace("</Relationships>", to + "</Relationships>")
    with zipfile.ZipFile(target, "w", zipfile.ZIP_STORED) as out:
        for part in source.namelist():
            data = source.read(part)
            if re.match(r"xl/printerSettings/|xl/charts/(style|colors)\d", part):
                continue    # The name of a printer stands in the first; Excel reads the others only to offer them again.
            if part.endswith((".xml", ".rels")):
                text = clean(part, data.decode("utf-8"))
                text = re.sub(r'<Relationship [^>]*?/(printerSettings|chartStyle|chartColorStyle)"[^>]*>', "", text)
                text = re.sub(r'<Override PartName="/xl/charts/(style|colors)\d+\.xml"[^>]*>', "", text)
                if part == "xl/styles.xml" and book.styles:
                    text = styles_of(book, text)
                elif part == "xl/workbook.xml":
                    text = re.sub(r'(<sheet name="Data")', r'\1 state="hidden"', text)
                    text = re.sub(r"<workbookView [^>]*/>", '<workbookView activeTab="1" firstSheet="1"/>', text)
                elif part == "xl/_rels/workbook.xml.rels":
                    text = relations
                elif part in names:
                    text = sheet_of(book, names[part], text)
                elif part.startswith("xl/pivotTables/pivotTable"):
                    style, flags = book.style[re.search(r' name="([^"]*)"', text)[1]]
                    text = re.sub(r"<pivotTableStyleInfo[^>]*/>", '<pivotTableStyleInfo name="%s" %s/>' % (
                        style, " ".join('%s="%d"' % (f, k in flags) for f, k in zip(FLAGS, ALL))), text)
                data = text.encode("utf-8")
            out.writestr(zipfile.ZipInfo(part, (1980, 1, 1, 0, 0, 0)), data)


def read(directory, name, wanted):
    import pymupdf
    _, known = looks()
    for page in pymupdf.open(os.path.join(directory, name + ".pdf")):
        sheet = page.get_text("words")[0][4]
        if not wanted or sheet in wanted:
            print("== %s, page %d" % (sheet, page.number + 1))
            for box, colour in tables.painted(page):
                print("%7.2f %7.2f %7.2f %7.2f  %s" % (*box, known.get(colour, colour)))


def field_buttons(pdf, own):
    """Excel's field buttons as excel.json: [x, y, width, height, name, colour, bold, size] in points, from the chart's corner."""
    import pymupdf
    pages = []
    for page in pymupdf.open(pdf):
        drawn = [(d["rect"], d) for d in page.get_drawings()]
        chart = next((box for box, d in drawn if 0 < box.x0 < 65 and box.width > 140 and box.height > 90), None)
        if not chart:
            continue    # A wide pivot table goes on there, or the rest of the chart.
        boxes = []
        for box, d in drawn:
            if d["fill"] == (1.0, 1.0, 1.0) and 13 < box.height < 15 and all(abs(box.x0 - x) + abs(box.y0 - y) > 1 for x, y, _ in boxes):
                boxes.append((box.x0, box.y0, box))
        said = [t for t in tables.texts(page)]
        out = []
        for x, y, box in sorted(boxes, key=lambda b: (round(b[1]), b[0])):
            _, _, text, colour, bold, _, size = max((t for t in said if abs(t[0] - x) < 1 and y < t[1] < y + 19), key=lambda t: t[1])
            out.append([round(x - chart.x0, 1), round(y - chart.y0, 1), round(box.width, 1), round(box.height, 1), text, colour, bold, size])
        sheet = page.get_text("words")[0][4]
        pages.append({"sheet": sheet, "buttons": out})
        if sheet.startswith("Legend"):
            # A name of the legend has the names of its items and of its value in it, and no other text of the chart has both.
            names = [t[2] for t in said if chart.contains((t[0], t[1])) and " - " in t[2]]
            pages[-1]["legend"] = sorted(names)
    with open(os.path.join(own, "excel.json"), "w", encoding="utf-8", newline="\n") as out:
        out.write('{"build":"16.0.20625","pages":[\n%s\n]}\n' % ",\n".join(json.dumps(page, separators=(",", ":")) for page in pages))


def fixture(directory, target, books):
    for b in books:
        own = os.path.join(target, b.fixture)
        os.makedirs(own, exist_ok=True)
        with open(os.path.join(directory, b.name + ".xlsx"), "rb") as source, open(os.path.join(own, "input.xlsx"), "wb") as out:
            out.write(source.read())
        (field_buttons if b.name == "buttons" else tables.answers)(os.path.join(directory, b.name + ".pdf"), own)


def named(names):
    return [b for b in BOOKS if not names or b.name in names]


if __name__ == "__main__":
    what, where = (sys.argv + ["", ""])[1:3]
    if what == "author" and where:
        sys.exit(author(where, named(sys.argv[3:])))
    if what == "ask" and where:
        sys.exit(excel(ASK, where, PROBE_NAMES=";".join(b.name for b in named(sys.argv[3:]))))
    if what == "fixture" and len(sys.argv) > 3:
        sys.exit(fixture(where, sys.argv[3], named(sys.argv[4:])))
    if what == "read" and len(sys.argv) > 3:
        sys.exit(read(where, sys.argv[3], sys.argv[4:]))
    sys.exit(__doc__)
