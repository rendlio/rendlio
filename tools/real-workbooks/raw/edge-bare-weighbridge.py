"""The list of a weighbridge, written by a small program that knows the least a workbook needs.

    python -I edge-bare-weighbridge.py <the folder with the hard workbooks>/edge-bare-weighbridge/input.xlsx

No styles, no theme, no shared strings, no address on rows and cells, prefixes nobody expects, one sheet in UTF-16, parts
with names of their own in a file that is not compressed, and four hundred formulas without a result, over whole columns
and between the sheets. The same bytes on every run; says the line for hard.json.
"""
import hashlib, pathlib, sys, zipfile
from xml.sax.saxutils import escape, quoteattr

OUT = pathlib.Path(sys.argv[1])
S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
state = 88


def roll(low, high):
    global state
    state = (state * 1103515245 + 12345) % 2147483648
    return low + state * (high - low + 1) // 2147483648


def cell(v, p="", at=""):
    """One cell as such a program writes it: a text, a number, true or false, or a formula (starts with =)."""
    at = f' r="{at}"' if at else ""
    if v is None: return f"<{p}c{at}/>"
    if isinstance(v, bool): return f'<{p}c{at} t="b"><{p}v>{int(v)}</{p}v></{p}c>'
    if isinstance(v, (int, float)): return f"<{p}c{at}><{p}v>{v!r}</{p}v></{p}c>"
    if v.startswith("="): return f"<{p}c{at}><{p}f>{escape(v[1:])}</{p}f></{p}c>"
    if v.startswith("#"): return f'<{p}c{at} t="e"><{p}v>{v}</{p}v></{p}c>'
    return f'<{p}c{at} t="inlineStr"><{p}is><{p}t xml:space="preserve">{escape(v)}</{p}t></{p}is></{p}c>'


def row(values, p="", more=""):
    return f"<{p}row{more}>" + "".join(cell(v, p) for v in values) + f"</{p}row>"


carriers = [("Brandt & Söhne", "HH", 14.5), ("Ostkai Schüttgut", "HB", 13.25), ("De Vlaamse Kraan", "NL", 15), ("Kiesgrube Mell <Nord>", "SH", 9.8), ("O'Hara \"Bulk\"", "IE", 21.125), ("Skov", "DK", 0)]
goods = [("Gravel 0/16", 1.62), ("Sand, washed", 1.45), ("Split 8/11", 1.51), ("Rock salt", 1.2), ("Bark", 0.31), ("Scrap iron", 3.9)]

# ---- 1: the tickets, in the prefix "wägen" ----
p = "wägen:"
tickets = [row(["Weighbridge Mell, tickets of March"], p), row(["As the scale wrote them. Weights in kg."], p), f"<{p}row/>", row(["Ticket", "Day", "Carrier", "Goods", "Gross", "Tare", "Net", "Tons", "Volume in m³", "Price", "To pay", "Remark"], p)]
for n in range(1, 241):
    r = n + 4
    gross, tare = roll(18000, 41000) // 20 * 20, roll(11000, 15500) // 20 * 20
    line = [f"M-{n:04}", f"2026-03-{(n - 1) // 8 + 1:02}", carriers[roll(0, 5)][0], goods[roll(0, 5)][0], gross, tare, f"=E{r}-F{r}", f"=ROUND(G{r}/1000,2)", f"=H{r}/VLOOKUP(D{r},Goods!$A$2:$B$7,2,FALSE)",
            f"=INDEX(Carriers!$C:$C,MATCH(C{r},Carriers!$A:$A,0))", f"=ROUND(H{r}*J{r},2)", None]
    if n == 12: line[4], line[11] = None, "Driver left before the second weighing"
    if n == 30: line[3], line[11] = "Unknown stuff", "Goods not in the list: the volume cannot be known"
    if n == 77: line[4], line[11] = "broken", "Display broken"
    if n == 100: line[11] = " two spaces  inside, one before "
    if n == 140: line[4] = 999999
    if n == 199: line[2] = "#REF!"
    tickets.append(row(line, p, ' spans="1:12"' if n % 3 else ' hidden="true"' if n % 60 == 0 else ""))
tickets.append(row(["Sum", None, None, None, "=SUM(E5:E244)", "=SUM(F5:F244)", "=SUMIF(G5:G244,\">0\")", "=SUMIF(H5:H244,\">0\")", "=SUMIF(I5:I244,\">0\")", None, "=SUMIF(K5:K244,\">0\")"], p))
sheet1 = (f'<?xml version="1.0"?>\n<!-- written by the scale --><{p}worksheet xmlns:wägen="{S}"><{p}sheetPr><{p}pageSetUpPr fitToPage="true"/></{p}sheetPr><{p}cols><{p}col min="1" max="2" width="11"/><{p}col min="3" max="3" width="22" bestFit="1"/><{p}col min="4" max="4" width="13.7109375"/><{p}col min="5" max="11" width="10"/>'
          f'<{p}col min="12" max="12" width="30"/></{p}cols><{p}sheetData>' + "\n".join(tickets) + f'</{p}sheetData><{p}mergeCells><{p}mergeCell ref="A1:L1"/><{p}mergeCell ref="A2:L2"/></{p}mergeCells><{p}printOptions gridLines="true"/>'
          f'<{p}pageMargins left="0.5" right="0.5" top="0.7" bottom="0.7" header="0.3" footer="0.3"/><{p}pageSetup orientation="landscape" fitToHeight="0"/><{p}headerFooter><{p}oddHeader>&amp;LMell&amp;R&amp;A</{p}oddHeader><{p}oddFooter>Page &amp;P of &amp;N</{p}oddFooter></{p}headerFooter></{p}worksheet>')

# ---- 2: what the office makes of them: nothing but formulas ----
T = "'Tickets, March'!"
sums = [["Per carrier and goods, in tons"] , [None] + [g for g, _ in goods] + ["All"]]
for r, (name, *_rest) in enumerate(carriers, 3):
    sums.append([f"=Carriers!A{r - 1}"] + [f"=SUMIFS({T}$H:$H,{T}$C:$C,$A{r},{T}$D:$D,{c}$2,{T}$H:$H,\">0\")" for c in "BCDEFG"] + [f"=SUM(B{r}:G{r})"])
sums.append(["All"] + [f"=SUM({c}3:{c}8)" for c in "BCDEFGH"])
sums += [[], ["Per day: loads, tons, heaviest, median, to pay"], ["Day", "Loads", "Tons", "Heaviest", "Median", "To pay", "Of the month", "To date"]]
for r in range(13, 43):
    d = f'"2026-03-{r - 12:02}"'
    first = 5 + (r - 13) * 8
    block = lambda c: f"{T}{c}{first}:{c}{first + 7}"
    sums.append([f"={d}", f"=COUNTIF({T}B:B,A{r})", f"=SUMIFS({T}H:H,{T}B:B,A{r},{T}H:H,\"<100\")", f"=_xlfn.AGGREGATE(14,6,{block('G')},1)", f"=IFERROR(MEDIAN({block('H')}),\"?\")", f"=IFERROR(SUM({block('K')}),0)", f"=F{r}/SUM(F$13:F$42)", f"=SUM(F$13:F{r})"])
sums += [[], ["Questions of the office"]]
asks = [("Tickets in all", f"=COUNTA({T}A:A)-4"), ("Best day", "=INDEX(A13:A42,MATCH(MAX(F13:F42),F13:F42,0))"), ("Carriers without a load", "=COUNTIF(H3:H8,0)"), ("Words in the second remark", f"=LEN({T}L104)-LEN(SUBSTITUTE({T}L104,\" \",\"\"))"),
        ("Mean price, weighted", f"=SUMPRODUCT(Carriers!C2:C7,H3:H8)/H9"), ("A date from its text", f'=TEXT(DATEVALUE({T}B5),"dddd, d mmmm yyyy")'), ("In words", '=IF(H9>1000,"more than a thousand","less")&" tons"'), ("Is it so", "=AND(H9>0,NOT(H9<0))"),
        ("Divided by nothing", "=H9/0"), ("Not in the list", '=VLOOKUP("Coal",Goods!A:B,2,FALSE)'), ("Root", "=SQRT(2)"), ("Large", "=2^1000"), ("Small", "=2^-1000"), ("Roman", "=ROMAN(2026)"), ("Turned round, by a name too old", '=TEXTJOIN(", ",TRUE,Goods!A2:A7)'), ("By an older way", "=SUM((Goods!B2:B7>1)*1)"),
        ("Empty text", '=""'), ("An empty cell", "=J1"), ("Characters", '=CHAR(65)&CHAR(10)&_xlfn.UNICHAR(8364)&" "&REPT("=",12)'), ("Sum over two sheets", "=SUM(Goods:Carriers!B2:C7)"), ("The name", "=Ton_price*2"), ("A name of this sheet", "=Here")]
sums += [[a, b] for a, b in asks]


def second():
    # Every other row says where it is, and in those every other cell does; what stands between has to follow from it.
    out = []
    for r, values in enumerate(sums, 1):
        if not values: continue
        gap = r > 1 and not sums[r - 2]
        cells_ = []
        for n, v in enumerate(values):
            if values[0] == "By an older way" and n == 1: cells_.append(f'<c r="B{r}"><f t="array" ref="B{r}">{escape(v[1:])}</f></c>')
            else: cells_.append(cell(v, "", f"{chr(65 + n)}{r}" if n % 2 == r % 2 else ""))
        out.append(f"<row" + (f' r="{r}"' if r % 2 or gap else "") + ">" + "".join(cells_) + "</row>")
    return "".join(out)


sheet2 = (f'<worksheet xmlns="{S}"><sheetFormatPr defaultRowHeight="15"/><cols><col min="1" max="1" width="26" customWidth="1"/><col min="2" max="8" width="13" customWidth="1"/></cols><sheetData>{second()}</sheetData><pageMargins left="0.7" right="0.7" top="0.75" bottom="0.75" header="0.3" footer="0.3"/>'
          '<pageSetup paperSize="9"/><rowBreaks count="1"><brk id="44" max="16383" man="1"/></rowBreaks></worksheet>')

# ---- 3 and 4: the lists; 5: the log, in UTF-16 ----
sheet3 = f'<ns0:worksheet xmlns:ns0="{S}"><ns0:sheetData>' + row(["Goods", "Tons per m³"], "ns0:") + "".join(row(g, "ns0:") for g in goods) + "</ns0:sheetData></ns0:worksheet>"
sheet4 = f'<x:worksheet xmlns:x="{S}"><x:cols><x:col min="1" max="1" width="24" customWidth="1"/></x:cols><x:sheetData>' + row(["Carrier", "From", "Price per ton"], "x:") + "".join(row(c, "x:") for c in carriers) + '</x:sheetData><x:pageSetup scale="200"/></x:worksheet>'
log = []
for n in range(1, 71):
    what = ("Scale set to zero", "Load on the bridge moved while it was weighed; second try", "Kälte: Anzeige träge, Wägung wiederholt", "Paper changed", "Весы проверены", "Ζυγός εντάξει")[roll(0, 5)]
    log.append(row([n, f"{6 + n // 8:02}:{n * 7 % 60:02}", what, bool(n % 3), roll(-40, 40) / 10]))
sheet5 = ('<?xml version="1.0" encoding="UTF-16"?>' + f'<worksheet xmlns="{S}"><cols><col min="3" max="3" width="52" customWidth="1"/></cols><sheetData>' + row(["No", "Time", "What happened", "Well?", "Drift in kg"]) + "".join(log) + '</sheetData><pageSetup paperSize="11" orientation="landscape"/></worksheet>').encode("utf-16")

names = [("Tickets, March", "t1"), ("Office", "o"), ("Goods", "g"), ("Carriers", "c"), ("Log", "l")]
workbook = (f'<q:workbook xmlns:q="{S}" xmlns:to="{R}"><q:sheets>' + "".join(f"<q:sheet name={quoteattr(n)} sheetId=\"{k}\" to:id=\"{i}\"/>" for k, (n, i) in enumerate(names, 7)) + '</q:sheets><q:definedNames><q:definedName name="_xlnm.Print_Titles" localSheetId="0">\'Tickets, March\'!$A:$A,\'Tickets, March\'!$4:$4</q:definedName>'
            '<q:definedName name="Here" localSheetId="1">Office!$H$9</q:definedName><q:definedName name="Ton_price">AVERAGE(Carriers!$C$2:$C$7)</q:definedName></q:definedNames></q:workbook>')
targets = [("t1", "tickets.scale"), ("o", "/office/sums.scale"), ("g", "../office/goods.scale"), ("c", "/office/carriers.scale"), ("l", "log%201.scale")]
rels = lambda items: '<rel:Relationships xmlns:rel="http://schemas.openxmlformats.org/package/2006/relationships">' + "".join(f'<rel:Relationship Target="{to}" Type="{R}/{kind}" Id="{i}"/>' for i, kind, to in items) + "</rel:Relationships>"
main = "application/vnd.openxmlformats-officedocument.spreadsheetml."
parts = [
    ("yard/tickets.scale", sheet1), ("office/sums.scale", sheet2), ("office/goods.scale", sheet3), ("office/carriers.scale", sheet4), ("yard/log%201.scale", sheet5), ("yard/book.xml", workbook),
    ("yard/_rels/book.xml.rels", rels([(i, "worksheet", to) for i, to in targets])), ("_rels/.rels", rels([("only", "officeDocument", "yard/book.xml")])),
    ("[Content_Types].xml", f'<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="{main}sheet.main+xml"/><Default Extension="scale" ContentType="{main}worksheet+xml"/></Types>')]

OUT.parent.mkdir(parents=True, exist_ok=True)
with zipfile.ZipFile(OUT, "w", zipfile.ZIP_STORED) as out:
    for name, content in parts:
        out.writestr(zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0)), content if isinstance(content, bytes) else content.encode("utf-8"))
print('"edge-bare-weighbridge": "%s"' % hashlib.sha256(OUT.read_bytes()).hexdigest())
