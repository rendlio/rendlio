# LAY/links

**Exercises:** FS-03 §15 — what a link of a cell leads to, and where on the page its area lies; FS-01 §4.8, which
reads hyperlinks and `HYPERLINK` formulas; FS-12 T16, the three schemes a document may carry.

**Registered under:** `F-PARSE-hyperlinks` (FS-01) and `F-SEC-hyperlink-scheme` (FS-12).

## Sheets

| sheet | holds |
|---|---|
| `Addresses` | one hyperlink a row: web and mail addresses in odd spellings, addresses that are neither, and links without a target |
| `Formulas` | one `HYPERLINK` formula a row, and one that is filled down, which the file has once |
| `Areas` | links of a repeated title, a merged range, several cells, a hidden row, over a page break, and of texts that run over |
| `Places` | one hyperlink a row to a place in the workbook |
| `Long`, `Anna's list`, `Secret` | where those lead: a sheet of two pages, one with a print area, and a hidden one |

## Ground truth

Excel 16.0.20625, `en-US`, printed on 2026-12-30, the links read out of its PDF.

- Excel writes every address of `Addresses`, `file:`, `javascript:` and `prices.xlsx` included; only the row without
  a target has no link. Ours has the web and mail addresses alone.
- They are the same addresses, in another spelling: Excel writes a space and `ü` as they are, and a no-break space
  behind an address as two characters of nonsense. A space in front spoils the address there: `https:/shop.example/lead`.
- On `Formulas` Excel calculates, so the rows this program reports as `approximated` are links there too.
- Of `Places` Excel writes nothing, and of the places in `Formulas` `#Long!B60`, as if it were a web address.
- An area of Excel is as large as the text, one for each line.

The tables in `tests/Rendlio.Layout.Tests/LinksFixtureTests.cs` say what comes of each row here. The same file writes
the workbook:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests -f net10.0 --filter FullyQualifiedName~LinksFixtureTests
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.
