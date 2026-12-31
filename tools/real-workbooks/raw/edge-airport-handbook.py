"""The reading aids of the handbook of the airport: small letters over Japanese words.

    python -I tools/real-workbooks/raw/edge-airport-handbook.py <the folder with the hard workbooks>/edge-airport-handbook/input.xlsx

An Excel without Japanese editing takes no reading aid from its object model, and prints none of those a file holds:
that is what the workbook asks, since files from Japan are full of them. So this runs after `make.ps1 -Only
edge-airport-handbook` and adds them to the workbook that one wrote, with the standard library only and the same bytes
on every run. A second run changes nothing. Says the line for hard.json.
"""
import hashlib, io, re, sys, zipfile

BOOK = sys.argv[1]
SHEET = "xl/worksheets/sheet5.xml"

# Cell: (its text, [(from, to, reading)], kind of letters, alignment, shown).
AIDS = {
    "B3": ("東京", [(0, 2, "トウキョウ")], "fullwidthKatakana", "left", True),
    "C3": ("大阪", [(0, 1, "オオ"), (1, 2, "サカ")], "Hiragana", "center", True),
    "D3": ("出発", [(0, 2, "シュッパツ")], "halfwidthKatakana", "distributed", True),
    "E3": ("到着", [(0, 2, "トウチャク")], "Hiragana", "noControl", True),
    "B4": ("案内所は一階です", [(0, 3, "アンナイジョ"), (4, 6, "イッカイ")], "Hiragana", "center", True),
    "D4": ("隠された読み", [(0, 1, "カク"), (4, 5, "ヨ")], "Hiragana", "left", False),
}

with zipfile.ZipFile(BOOK) as book:
    parts = [(item.filename, book.read(item)) for item in book.infolist()]
texts = dict(parts)
strings = texts["xl/sharedStrings.xml"].decode("utf-8")
sheet = texts[SHEET].decode("utf-8")
if "<rPh" in strings:
    sys.exit("The reading aids are there already.")

for cell, (word, readings, kind, alignment, shown) in AIDS.items():
    aids = "".join(f'<rPh sb="{a}" eb="{b}"><t>{reading}</t></rPh>' for a, b, reading in readings)
    old = f"<si><t>{word}</t>"
    assert strings.count(old) == 1, (cell, word, strings.count(old))
    strings = re.sub(re.escape(old) + "(<phoneticPr[^>]*/>)?", f'{old}{aids}<phoneticPr fontId="1" type="{kind}" alignment="{alignment}"/>', strings)
    if shown:
        sheet, count = re.subn(rf'<c r="{cell}"', f'<c r="{cell}" ph="1"', sheet)
        assert count == 1, cell

texts["xl/sharedStrings.xml"] = strings.encode("utf-8")
texts[SHEET] = sheet.encode("utf-8")
new = io.BytesIO()
with zipfile.ZipFile(new, "w", zipfile.ZIP_DEFLATED) as book:
    for name, _ in parts:
        book.writestr(zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0)), texts[name], zipfile.ZIP_DEFLATED)
with open(BOOK, "wb") as file:
    file.write(new.getvalue())
print('"edge-airport-handbook": "%s"' % hashlib.sha256(new.getvalue()).hexdigest())
