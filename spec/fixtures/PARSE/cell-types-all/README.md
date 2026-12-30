# PARSE/cell-types-all

**Exercises:** FS-01 §4.3 — the whole `c/@t` table in one worksheet: every type it names, all
fourteen error literals, one literal outside them, and each row's documented failure branch.

**Registered under:** `F-PARSE-cell-values` (FS-01 — "typed cell values incl. all error literals
and `t=\"d\"`").

## Intent

One sheet (`Types`), one pass, every `@t`. A per-type unit test can pass while the dispatch is
wrong; one sheet holding all of them at once cannot. Every failing case sits **beside a
succeeding one of the same type** — `t="s"` in range and out of it, `t="d"` convertible and not
— so an implementation that reported the failure by failing everything would not pass either.

### Row 1 — §4.3's table, top to bottom

| cell | markup | §4.3 rule | expected |
|---|---|---|---|
| `A1` | `t="s"` `v=0` | shared string, 0-based index | `Text("shared-zero")` from the `sst` |
| `B1` | `t="s"` `v=99` | "out of range → `Blank` + **W1017**" | `Blank`, W1017 located at `B1` and **not** quoting `99`, one `skipped` occurrence |
| `C1` | `t="str"` `v="cached-string"` | "plain single-run `Text`" | `Text("cached-string")` |
| `D1` | `t="inlineStr"` `<is><t>inline-text</t></is>` | "`is` element, same structure as `si` (§5)" | `Text("inline-text")` |
| `E1` | `t="b"` `v=1` | "`v` ∈ {0,1,false,true}" | `Boolean(true)` |
| `F1` | `t="b"` `v=0` | same | `Boolean(false)` |
| `G1` | *no* `@t`, `v=42.5` | "absent or `n`" | `Number(42.5)` |
| `H1` | `t="n"` `v=-1.25E+2` | same row, explicit, exponent form | `Number(-125)` |
| `I1` | `v=not-a-number` | "parse failure → `Text(raw)` + **W1019**" | `Text("not-a-number")`, W1019 |
| `J1` | `t="d"` `v=2026-03-05T06:00:00` | "converted to a serial per §4.4 inverse" | `Number(46086.25)` — parts (2026, 3, 5) + ¼ day |
| `K1` | `t="d"` `v=1899-12-31` | "date before the system epoch → `Text` + **W1022**" | `Text("1899-12-31")`, W1022 |
| `L1` | `t="zzz"` `v=7` | *not in §4.3's table* — FS-01 **OPEN-30 (d)** | `Text("7")`, **W2010** naming `c/@t` |

### Row 2 — the error literals

`A2`…`N2` carry §4.3's fourteen in the order the table spells them (`#NULL!`, `#DIV/0!`,
`#VALUE!`, `#REF!`, `#NAME?`, `#NUM!`, `#N/A`, `#GETTING_DATA`, `#SPILL!`, `#CALC!`, `#FIELD!`,
`#CONNECT!`, `#BLOCKED!`, `#PYTHON!`) and must map to the fourteen `CellError` members exactly.
`O2` carries `#WHAT!`: "anything else → `Unknown` **carrying that text** on
`CellValue.Error.Literal`, which FS-02 §13 renders, **W1018**". The literal is asserted on the
*value* and asserted **absent** from the warning — FS-01 **OPEN-30 (e)** settled the carrier, and
FS-01 §Warning codes then made the value the only place it travels, because FS-09 §5 keeps cell
contents out of the compat report. That is what lets `Fs01Fs02ErrorLiteralCompositionTests` run
§4.3→§13 end to end over the FS-02 fixture that shares this literal, and it is why the composition
matters rather than merely being convenient: with the warning silent, the model is the only route
the characters have out of the parse.

**Four of this fixture's warnings quote nothing** — W1017, W1018, W1019 and W1022 carry no value
hole at all, and the `t="b"` reading of W2010 (not exercised here; `E1`/`F1` are in range) passes
the `(withheld)` marker. Each is located at the cell instead, which is where a reader who is
entitled to the workbook looks.

### What this fixture deliberately does not carry

No `c/@ph`. §4.3 routes that flag to §4.9's detect-only channel, and §4.9's rule is that the flag
**on a rendered cell** is "displayed": W1025 escalated to warn, `F-PARSE-phonetic` `unsupported`,
exit 2. Every branch this fixture *is* about is `approximated` or `skipped` (exit 1), so one `@ph`
cell would flip the whole workbook's verdict and say nothing about §4.3. FS-01's own test plan
keeps the `unsupported`-class constructs out of fixtures whose subject is something else, and
`tests/Rendlio.Ooxml.Tests/DetectOnlyContentTests.cs` already pins `c/@ph`. The assertion here is
the negative one: nothing in this workbook is `unsupported`.

## Excel ground truth

**Desktop Excel refuses this workbook, by design.** Ledger row:
`spec/excel-verdicts.json` → `refuses-by-design`, observed on Excel 16.0.20326.

Two cells cause it, and each was isolated by probing a variant that keeps that one cell and
nothing else (Excel 16.0.20326, `Workbooks.Open` read-only, alerts off — the
`tools/fixture-verdicts` settings):

| cell | markup | probed alone |
|---|---|---|
| `B1` | `t="s"` `v=99` against a one-entry `sst` | **refuses** |
| `I1` | numeric cell whose `v` is `not-a-number` | **refuses** |

Every other cell opens alone, including the ones that look likelier: `J1`/`K1` (`t="d"`, both the
convertible and the pre-epoch value), `L1` (`t="zzz"`, outside `ST_CellType`), the fourteen error
literals and the unknown fifteenth. Removing the shared-string part entirely does not help either,
so the `sst` is not the cause — a workbook that opens stays open when the same `sst` is added to it.

**Both cells stay.** They are §4.3's own two failure branches — "out of range → `Blank` +
**W1017**" and "parse failure → `Text(raw)` + **W1019**" — so a fixture for §4.3 that Excel can
open is a fixture that cannot exercise them. Rendlio reads files Excel rejects; that is the point
of a compatibility engine, and §4.3 states the outcome for exactly this markup. **No Excel parity
is claimed for this workbook**, and none is needed: every assertion here is against FS-01 §4.3's
text.

## Provenance

Hand-authored OPC package, generated by `ValueFixtures.BuildCellTypes` in
`tests/Rendlio.Ooxml.Tests/ValueFixtures.cs` and committed as bytes. Six parts:
`[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`,
`xl/worksheets/sheet1.xml`, `xl/sharedStrings.xml`. Zip entries use a fixed 1980-01-01 timestamp
so the bytes are reproducible. Every rule above is quoted from FS-01 §4.3's table; nothing is
inferred from Excel behaviour. Regenerate with
`RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration`.

## Assertions

`tests/Rendlio.Ooxml.Tests/CellTypesFixtureTests.cs` — model-level (the typed `CellValue` of
every cell above) and report-level (W1017, W1018, W1019, W1022, W2010 each exactly once, the
occurrence statuses, and exit 1 with no `unsupported` entry). The eventual corpus-level assertion
— the same values as IR text through FS-02 — is the fixture table's "IR text via FS-02" wording
and lands with that module.
