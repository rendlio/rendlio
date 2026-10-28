# FS-01 — Parsing, Workbook Model and Styles

**Module owner projects:** `Rendlio.Ooxml` (container + SpreadsheetML parsing), `Rendlio.Model` (immutable workbook model, style resolution).
**Consumed by:** `Rendlio.Layout` (FS-03 area), `Rendlio.NumberFormats` (FS-02), conditional-formatting module, charts module, `Rendlio.Report` (FS-09), `Rendlio.Cli`.

## Purpose

This module specifies how Rendlio opens an `.xlsx`/`.xlsm` file safely, which OPC parts it reads, how it streams SpreadsheetML into an immutable in-memory workbook model, and how cell styles (number formats, fonts, fills, borders, alignment, colours) are resolved to concrete sRGB values. Everything downstream — layout, number formatting, conditional formatting, rendering, and the compatibility report — consumes the model defined here and nothing else reads the input file.

## Scope

| Item | Milestone | Notes |
|---|---|---|
| Guarded ZIP/OPC reading with hostile-file limits | M1 | §1 |
| Hardened XML parsing (no DTD, no external resolution) | M1 | §1.4 |
| workbook.xml, worksheets, sharedStrings, styles, theme | M1 | §2, §3 |
| Immutable workbook model incl. typed cell values, cached formula values | M1 | §4 |
| 1900/1904 date systems incl. serial-60 rule | M1 | §4.4 |
| Defined names (`Print_Area`, `Print_Titles`) | M1 | §4.6 |
| Merged cells | M1 | §4.7 |
| Rich-text runs (shared + inline strings) | M1 | §5 |
| Full style resolution: xf chain, built-in numFmt ids, fonts, pattern fills, borders, indexed + theme colours, dxf | M1 | §6 |
| Pattern fills — exact 8×8 tiling (blend approximation at M1) | M4 | §6.5 |
| Gradient fills (midpoint approximation at M1) | M4 | §6.5 |
| Hyperlink model → PDF annotations | M4 | §4.8 |
| Chartsheets (one full page; layout owned by FS-03, feature `F-LAY-chartsheet`) | M1S | §4.9 |
| Phonetic (furigana) runs rendered | M5 | §5 |
| Strict-namespace OOXML workbooks | M5 | §2.3 |
| Macros/VBA execution, external-link refresh, connections, pivot refresh, `.xls` | OUT | detected and reported, never executed (§2.2) |
| `.xlsb` binary workbooks | OUT | refused with **W1006**, which names the `.xlsx` remedy (§1.1). Out of scope today rather than for ever: an XLSB input filter is a **demand-gated candidate** — built only on documented inbound demand, and never as a separate product |

Everything marked OUT or beyond the current milestone is still **detected at parse time and reported** in the compat report (shared contract).

---

## 1. Input acceptance and container guards

### 1.1 File sniffing

Read the first 8 bytes of the input before any other processing:

1. `50 4B 03 04` (`PK\x03\x04`) or `50 4B 05 06` (`PK\x05\x06`, empty-archive marker) at offset 0 → treat as ZIP/OPC (magic set per FS-12 §3.1), continue to §1.2. Leading garbage (self-extracting archives) is **not** tolerated: any other content at offset 0 fails.
2. `D0 CF 11 E0 A1 B1 1A E1` → OLE Compound File (CFB). Refine the message by scanning the first 4 MiB of the file for the UTF-16LE stream names `EncryptedPackage` (→ "password-protected workbook; Rendlio Sheets cannot open encrypted files — remove the password in Excel and retry") and `Workbook` or `Book` (→ "legacy binary .xls workbook; save as .xlsx and retry"). Emit **W1002** (error), result `invalid-input`, **exit 3**. The CFB directory is never parsed beyond this bounded name scan.
3. Anything else → **W1001** (error), `invalid-input`, exit 3.

Content types accepted for the main workbook part: `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml`, `…template.main+xml`, `application/vnd.ms-excel.sheet.macroEnabled.main+xml`, `application/vnd.ms-excel.template.macroEnabled.main+xml`. Templates (`.xltx`/`.xltm`) are parsed identically to workbooks. `application/vnd.ms-excel.sheet.binary.macroEnabled.main+xml` (`.xlsb`) → **W1006** (error), result `invalid-input`, **exit 3**, refused before the part is opened. The code is its own rather than a W1003 variant: W1003 reads "required part missing or unreadable", and a binary main part is neither — it is present, identified, and declined, so it gets a message that says which format this is and what to do instead. Every *other* unrecognised main-part content type, and an absent one, stay **W1003**. `.xlsb` is out of scope today rather than for ever: it is registered as a demand-gated input-filter candidate (`F-PARSE-xlsb-input-filter`) — an XLSB reader is built only on documented inbound demand, and never as a separate product.

### 1.2 Guarded ZIP reading

The container walk — magic checking, central-directory-driven enumeration, OPC part-name validation, duplicate detection, per-entry/total decompression counters, the compression-ratio guard, and the local/central header cross-check — **is specified in FS-12 §3; FS-01 consumes its validated part stream.** Notes binding the implementation to that contract:

1. Implementation: **a single central-directory-driven walk owned by `Rendlio.Ooxml`**, over a read-only `FileStream`, using `System.IO.Compression.DeflateStream` (Deflate) or a direct copy (Stored) to decompress the byte range each central-directory record points at. `ZipArchive` is *not* layered over the same bytes: two ZIP parsers reading one archive is the differential-attack surface FS-12 threat T3 names, and `ZipArchive` exposes neither the local-header fields FS-12 §3.1 step 6 cross-checks nor the consumed-input count step 5's ratio guard divides by. See the implementation note in FS-12 §3.1, which is normative for this.
2. OPC part identity: entry names are compared **case-insensitively (ordinal, ASCII)** per FS-12 §3.2. Duplicate part names and invalid entry names are FS-12's **W8006**/**W8005** (exit 3).
3. **Nested archives are never opened.** Rendlio never constructs a `ZipArchive` over an entry's content. Entries under `xl/embeddings/` or with an embedded-package content type are recorded for reporting (**W1021**) and their bytes are not decompressed at all.

Quantitative breaches during the walk map to FS-12 W8xxx codes: result `resource-limit`, exit 4; structural rejections (traversal names, duplicates, header mismatch, unsupported ZIP features): `invalid-input`, exit 3.

### 1.3 Limits and environment overrides

**All quantitative limits and their environment overrides live in the canonical registry, FS-12 §5** (`RENDLIO_MAX_ZIP_ENTRIES`, `RENDLIO_MAX_UNCOMPRESSED_TOTAL`, `RENDLIO_MAX_ENTRY_UNCOMPRESSED`, `RENDLIO_MAX_COMPRESSION_RATIO`, `RENDLIO_MAX_XML_DEPTH`, `RENDLIO_MAX_STRING_LENGTH`, `RENDLIO_MAX_STYLES`, `RENDLIO_MAX_SHEETS`, `RENDLIO_MAX_CELLS`, `RENDLIO_MAX_SHARED_STRINGS`, …). An unparseable override value is a usage error, **exit 3** (FS-12 §5 rule). Behaviours unique to FS-01:

| Rule | Value |
|---|---|
| Max attributes per element | 128 (fixed, no override) |
| Nested archive opening | forbidden (fixed; §1.2) |

### 1.4 XmlReader hardening

Every XML part is read through FS-12 §4's `GuardedXml.CreateReader(Stream, ResourceGovernor, string partName)` factory — the analyzer rule RENDLIO005 forbids unguarded `XmlReader` creation anywhere else. Its shared `XmlReaderSettings` (a fresh instance per call: `XmlReaderSettings` is mutable, and one shared instance would let a single parser's tweak reach every other parser's hardening):

```csharp
new XmlReaderSettings {
    DtdProcessing = DtdProcessing.Prohibit,   // any DOCTYPE → rejected, FS-12 W8009, exit 3
    XmlResolver = null,                        // no external resolution, ever
    MaxCharactersFromEntities = 0,             // belt-and-braces; DTD already prohibited
    MaxCharactersInDocument = 0,               // capped at the ZIP layer instead (bytes)
    CheckCharacters = true,
    IgnoreProcessingInstructions = true,
    CloseInput = true,
}
```

Additional guards enforced in the read loop (FS-12 §4): `reader.Depth > RENDLIO_MAX_XML_DEPTH` → FS-12 **W8010**, exit 4; text/attribute values longer than `RENDLIO_MAX_STRING_LENGTH` → FS-12 **W8102**, exit 4. Encodings honoured: UTF-8 (with or without BOM) and UTF-16; any other declared encoding → **W1004**, exit 3. An `XmlException` in a **required** part (workbook, any selected worksheet, styles, sharedStrings when referenced) → **W1004**, `invalid-input`, exit 3. In an **optional** part (theme, drawing, comments, table) → **W1005** (warn), the part is skipped, conversion continues.

---

## 2. OPC part graph

Parsing starts at `[Content_Types].xml` and `_rels/.rels`, follows the `officeDocument` relationship to `xl/workbook.xml`, then walks relationships by **relationship type** (never by hard-coded part names — part names below are the conventional locations only).

### 2.1 Parts read into the model

| Part (conventional name) | Relationship type (suffix after `…/officeDocument/2006/relationships/`) | Read mode |
|---|---|---|
| `xl/workbook.xml` | `officeDocument` (from package rels) | streamed |
| `xl/worksheets/sheetN.xml` | `worksheet` | streamed (§3) |
| `xl/sharedStrings.xml` | `sharedStrings` | streamed into string table |
| `xl/styles.xml` | `styles` | fully parsed |
| `xl/theme/theme1.xml` | `theme` | fully parsed |
| `xl/worksheets/_rels/…` hyperlink targets | `hyperlink` (TargetMode External) | metadata only |
| `xl/drawings/drawingN.xml` | `drawing` | parsed, handed to charts/images module (M1S) |
| `xl/charts/chartN.xml` | `chart` | parsed, handed to charts module (M1S) |
| `xl/media/*` | `image` | bytes exposed by id, decoded by images module (M1S) |
| `docProps/core.xml` | package `metadata/core-properties` | `dc:title`, `dc:creator` only, offered to the PDF emitter |

**Image codec normalisation (M1S).** The IR admits only `jpeg` and `png` payloads (FS-08 §3). At the model stage: JPEG and PNG bytes from `xl/media/*` pass through verbatim; any other raster format (BMP, GIF, TIFF) is decoded via SkiaSharp and re-encoded as PNG — **W4101** (info), feature `F-IMG-transcode`, status `rendered` (lossless re-encode). EMF/WMF vector metafiles are unsupported: nothing is drawn in their anchor rectangle, **W4102** (warn), feature `F-IMG-metafile`, status `unsupported` (exit 2). Anchor geometry for images is resolved per FS-03 §14 (drawing anchors).

### 2.2 Parts detected and reported only (never executed, never followed)

| Part | Relationship type | Warning | Compat status |
|---|---|---|---|
| `xl/vbaProject.bin` | `http://schemas.microsoft.com/office/2006/relationships/vbaProject` | W1010 | skipped |
| `xl/externalLinks/*` | `externalLink` | W1011 | skipped (cached cell values still render) |
| `xl/connections.xml` | `connections` | W1012 | skipped |
| `xl/pivotCache/*` | `pivotCacheDefinition` | W1012 | skipped (pivot **cells** render from cached values) |
| `customXml/*` | `customXml` | W1012 | skipped |
| `xl/comments*.xml`, `xl/threadedComments/*` | `comments`, `…/2017/10/relationships/threadedComment` | W1013 | skipped (printing is FS-03's `F-LAY-comments-print`, M6) |
| `xl/drawings/vmlDrawingN.vml` | `vmlDrawing` | W1013 | skipped (legacy note shapes) |
| `xl/tables/tableN.xml` | `table` | W1026 | unsupported (table-style banding not applied; OPEN-8) |
| `xl/embeddings/*`, OLE objects, ActiveX | `oleObject`, `control` | W1021 | unsupported |
| `xl/calcChain.xml` | `calcChain` | none | ignored silently (no fidelity impact) |

### 2.3 Namespaces and markup compatibility

Rendlio parses **transitional** ECMA-376 only at M1–M4. If the root element of `xl/workbook.xml` is in the strict namespace (`http://purl.oclc.org/ooxml/spreadsheetml/main`) → **W1008** (error), result `unsupported-content`, exit 2. Strict support is M5.

`mc:AlternateContent` rule: the understood-namespace set is `{spreadsheetml/2006/main, officeDocument/2006/relationships, markup-compatibility/2006, schemas.microsoft.com/office/spreadsheetml/2009/9/ac, schemas.microsoft.com/office/spreadsheetml/2014/revision}`. Process the first `mc:Choice` whose `@Requires` prefixes all map into that set; otherwise process `mc:Fallback`; if neither, skip the element and emit **W1029** (info). `mc:Ignorable` attributes are honoured by ignoring unknown attributes/elements in listed namespaces without warning.

---

## 3. Streaming strategy

- **Fully parsed (bounded, small):** `styles.xml`, `theme1.xml`, `workbook.xml` — loaded via `XmlReader` into records (no `XDocument`; nothing in Rendlio materialises a DOM).
- **Streamed:** `sharedStrings.xml` (one pass, each `si` → one immutable `RichText`, appended to an array; `@count`/`@uniqueCount` attributes ignored, actual count used) and each worksheet (one forward pass; rows and cells materialised as immutable records as they are read).
- Worksheets are parsed **in workbook sheet order**; parallel parsing across sheets is permitted but model assembly and warning emission follow sheet order (§7 determinism).
- Worksheet element handling, in document order: `sheetPr` (read `tabColor` ignored; `pageSetUpPr/@fitToPage` stored for print module) → `dimension` (ignored; used range computed from actual cells) → `sheetViews` (read `showPhonetic` flag only? no — read `sheetView/@rightToLeft` for RTL sheet flag, rest ignored) → `sheetFormatPr` → `cols` → `sheetData` (streamed) → `sheetProtection` (W1027 info) → `autoFilter` (ignored silently — filter arrows never print) → `mergeCells` → `conditionalFormatting*` (parsed into `CfRule` records, semantics owned by the CF module) → `dataValidations` (counted, W1015) → `hyperlinks` → `printOptions`/`pageMargins`/`pageSetup`/`headerFooter`/`rowBreaks`/`colBreaks` (parsed into `PrintSettings`, semantics owned by the layout/print module) → `drawing`/`legacyDrawing` (r:id recorded) → `tableParts` (W1026) → `extLst` (x14 conditional formatting detected and handed to CF module — parsed into `Sheet.ConditionalFormattingExtensions` **unmerged**, because FS-04 §1 owns the rule that an x14 twin's attributes override the classic ones and a merge performed here would consume the one distinction that rule needs: which values the x14 element actually stated).
- Rows: `row/@r` is optional — when absent the index is previous row + 1. Cells: `c/@r` optional — when absent the column is previous cell + 1 in the current row. Omitting `@r` is ordinary, in-contract input and is **never** warned about.
- Out-of-order `@r` values (a `row/@r` lower than a preceding row's, or a `c/@r` earlier than a preceding cell's within a row) are accepted and normalised by a stable sort, and emit **W1030** once per affected sheet. Tolerating is deliberate — Rendlio renders what it can — but it is not silent, because **Excel refuses to open such a workbook at all**: probed with rows emitted `3, 1, 2` and, separately, one row's cells emitted `C, A, B`, each differing from an otherwise identical ordered baseline in exactly that one respect, Excel 16.0.20228.20190 failed the open in both cases while accepting every implicit-`@r` shape. A file this malformed cannot have a corpus slot either — FS-13 §1.5 admits a file only once an oracle PDF exists for it, and that export requires Excel to open it — which is what settles **OPEN-9** in favour of warning rather than staying silent. Probe: `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §6; fixtures under `spec/fixtures/PARSE/sheetdata-unordered/`.
- Memory: cells store numbers inline (8 bytes) and share `RichText` references; a 1 M-cell numeric sheet must stay under 200 MB of managed heap (enforced by the harness, not by code).

---

## 4. Workbook model

### 4.1 Core records (C# sketch, `Rendlio.Model`)

```csharp
public enum DateSystem { Date1900, Date1904 }
public enum SheetKind { Worksheet, Chartsheet, DialogSheet, MacroSheet }
public enum SheetVisibility { Visible, Hidden, VeryHidden }

public sealed record WorkbookModel(
    DateSystem DateSystem,
    IReadOnlyList<Sheet> Sheets,
    IReadOnlyList<DefinedName> DefinedNames,
    StyleTable Styles,                 // §6 — colours already resolved to sRGB
    ResolvedTheme Theme,
    DocProperties? DocProps,           // title, creator
    WorkbookDetections Detections);    // vba, externalLinks, connections, pivots, customXml, strictNs

public sealed record Sheet(
    int Index,                         // 0-based workbook order
    int? SheetId,                      // sheet/@sheetId — identity, not position (§4.6)
    string Name,
    SheetKind Kind,
    SheetVisibility Visibility,
    bool RightToLeft,
    SheetFormat Format,                // defaultRowHeightPt, customHeight flag, baseColWidth, defaultColWidth (char units), zeroHeight flag
    IReadOnlyList<ColumnSpan> Columns, // min,max (1-based), widthChars?, hidden, customWidth, styleXf?, outlineLevel
    IReadOnlyList<Row> Rows,           // sparse, ascending Index1
    IReadOnlyList<CellRange> Merges,
    IReadOnlyList<Hyperlink> Hyperlinks,
    IReadOnlyList<CfBlock> ConditionalFormatting,   // consumed by CF module
    IReadOnlyList<CfRuleExtension> ConditionalFormattingExtensions,  // §3's extLst half, unmerged
    PrintSettings? Print,                            // §4.10 — raw carrier; semantics in FS-03
    SheetDetections Detections);       // comments, validations(count), tables, embedded, phonetic

public sealed record Row(
    int Index1, double? HeightPt, bool Hidden, bool CustomHeight,
    int StyleXf, bool CustomFormat, int OutlineLevel,
    IReadOnlyList<Cell> Cells);        // sparse, ascending column

public readonly record struct CellRef(int Row1, int Col1);   // 1-based; 1..1_048_576 / 1..16_384
public readonly record struct CellRange(CellRef From, CellRef To);

public sealed record Cell(CellRef Ref, CellValue Value, int XfIndex, CellFormula? Formula);

public abstract record CellValue {
    public sealed record Number(double Value) : CellValue;
    public sealed record Text(RichText Value) : CellValue;
    public sealed record Boolean(bool Value) : CellValue;
    public sealed record Error(CellError Value, string? Literal = null) : CellValue;  // Literal iff Unknown
    public sealed record Blank : CellValue;   // shared singleton
}

public enum CellError { Null, Div0, Value, Ref, Name, Num, NA,
    GettingData, Spill, Calc, Field, Connect, Blocked, Python, Unknown }

public enum FormulaKind { Normal, Shared, Array, DataTable }
public sealed record CellFormula(FormulaKind Kind, bool HasCachedValue, string? Text);
// Text is retained only when recalculation is requested (M4); M1 always stores null.
```

`Sheet.SheetId` is `sheet/@sheetId`, the element's own identity attribute — distinct from `Index`, which is the position in `sheets` and the identifier `@localSheetId` addresses. It is read with `XmlAttributes.ReadIndex`, so a missing or malformed one is **W2010** and `null`, and matches no chain entry. Its consumer is FS-11 §2.3, which keys both of its calc-chain consistency sets on `(sheetId, ref)` (**OPEN-31**).

`CellValue.Error.Literal` is the `v` text of a `t="e"` cell whose literal is outside §4.3's fourteen — the `Unknown` kind's own characters, which **FS-02 §13** renders. It is non-null **iff** `Value` is `CellError.Unknown`, and the invariant binds in both directions: the fourteen named kinds render the literal §13 spells *for the kind*, so text on one of them would be a second and unreadable source of truth for the same characters, while an `Unknown` without it leaves §13 nothing to print. The primary constructor checks the pair and throws `ArgumentException` on either violation. `Rendlio.NumberFormats` keeps its own check at the format boundary rather than trusting its caller — the modules share no type (FS-00 §4), and a `with` expression assigns the member directly. Settles **OPEN-30 (e)**.

### 4.2 Cell references

A1 parsing algorithm: column letters `L1..Ln` (A–Z, at most 3) → `col = Σ (value(Li) × 26^(n−i))` with `value(A)=1`; row digits → `row`. Valid ranges: `1 ≤ row ≤ 1 048 576`, `1 ≤ col ≤ 16 384` (XFD). A reference outside these limits → the cell is skipped with **W1016** (warn).

`$` markers are **accepted, and each one is a fact about the reference this grammar surfaces**: a `$` before the column letters makes the column absolute, one before the row digits makes the row absolute. **Every reference this module itself resolves discards them** — a cell address, a merged range, a hyperlink target and a conditional-formatting `@sqref` range each name a *fixed area*, and a fixed area does not move, so absoluteness cannot change what it addresses. They are retained only where a reference is **shifted** rather than resolved, which at M1 is one place: FS-04 §5.1 shifts a `cellIs` cell-reference operand by Δ per evaluated cell and holds `$`-absolute parts fixed, so FS-04 §2's `CfOperand` carries both markers and the CF parse front reads them off this grammar. This supersedes the earlier blanket "`$` markers are accepted and discarded (absoluteness is irrelevant to cached rendering)", which was true of every consumer §4.2 had when it was written and false of §5.1's — a reconciliation across two FS modules, filed under FS-00's conflict rule rather than decided in FS-04 alone.

### 4.3 Cell values by `c/@t`

| `@t` | Meaning | Rule |
|---|---|---|
| absent or `n` | number | `v` parsed as `double`, invariant culture, round-trip; parse failure → value becomes `Text(raw)` + **W1019** |
| `s` | shared string | `v` = 0-based index; out of range → `Blank` + **W1017** |
| `str` | formula cached string | plain single-run `Text` |
| `inlineStr` | inline rich text | `is` element, same structure as `si` (§5) |
| `b` | boolean | `v` ∈ {`0`,`1`} |
| `e` | error | `v` mapped: `#NULL!`→Null, `#DIV/0!`→Div0, `#VALUE!`→Value, `#REF!`→Ref, `#NAME?`→Name, `#NUM!`→Num, `#N/A`→NA, `#GETTING_DATA`→GettingData, `#SPILL!`→Spill, `#CALC!`→Calc, `#FIELD!`→Field, `#CONNECT!`→Connect, `#BLOCKED!`→Blocked, `#PYTHON!`→Python; anything else → `Unknown` **carrying that text** on `CellValue.Error.Literal` (§4.1), which FS-02 §13 renders, **W1018**, occurrence `approximated` — the characters print, but the file names an error kind this engine has no semantics for and no oracle measures (`NUM/bool-error` records that Excel refuses to load such a cell at all), so `rendered` would be a claim rather than a reading (**OPEN-30 (e)**) |
| `d` | ISO 8601 date | converted to a serial per §4.4 inverse mapping; date before the system epoch or carrying a UTC offset → kept as `Text` + **W1022** |

Cell attributes `@cm`/`@vm` (rich-value metadata) are ignored; the cached `v` renders. The `@ph` phonetic display flag is routed to §4.9's detect-only channel and is read there, not here: §4.9's "flag set on a rendered cell" **is** this attribute, so `@ph="1"` on a cell that reaches the grid means phonetics are *displayed* — **W1025** escalated to warn, status `unsupported`, exit 2 — while `col/@phonetic` stays info + `skipped`. One reader owns the attribute, so a malformed value warns once.

### 4.4 Date systems (normative serial mapping, consumed by FS-02 and the CF module)

The system is 1904 iff `xl/workbook.xml` `workbookPr/@date1904` = `1`/`true`. The model stores raw doubles; this function defines their calendar meaning:

```
SerialToDateParts(S: double, sys) -> (year, month, day, dayFraction) | InvalidDate
  if S < 0: return InvalidDate            // FS-02 renders '#'-fill for date formats;
                                          // negative elapsed-time formats are FS-02's duration path
  days = floor(S); frac = S - days
  if sys == Date1904:
      if days > 2_957_003: return InvalidDate          // 9999-12-31
      return gregorian(1904-01-01 + days) + frac
  else:                                                 // Date1900
      if days > 2_958_465: return InvalidDate          // 9999-12-31
      if days == 0:  return (1900, 1, 0, frac)         // "day zero", renders as day 0 of January 1900
      if days <= 59: return gregorian(1899-12-31 + days) + frac   // 1900-01-01 .. 1900-02-28
      if days == 60: return (1900, 2, 29, frac)        // the fictitious 1900 leap day, rendered as-is
      return gregorian(1899-12-30 + days) + frac       // 1900-03-01 onwards (real Gregorian)
```

Serial 60 therefore formats as 29 February 1900 — a date that never existed — and serials ≥ 61 align with the real Gregorian calendar. FS-01 delivers `(y, m, d, frac)`; FS-02 owns hour/minute/second derivation and all display rounding.

Inverse (for `t="d"`): 1900 system — date ≥ 1900-03-01 → `days = date − 1899-12-30`; 1900-01-01 ≤ date ≤ 1900-02-28 → `days = date − 1899-12-31`; serial 60 is never produced. 1904 system — date ≥ 1904-01-01 → `days = date − 1904-01-01`. `serial = days + secondsOfDay/86400`.

### 4.5 Formulas — cached values only (M1)

Rendlio never evaluates formulas at M1 (recalculation is M4, `Rendlio.Recalc`). Rules:

1. Every `c/f` is recorded as `CellFormula(kind, hasCachedValue, null)`. `@t="shared"` → Shared (the `@si` group and master `@ref` are not needed for cached rendering and are discarded); `@t="array"` → Array; `@t="dataTable"` → DataTable; otherwise Normal.
2. The cell's **own** `v` is the only value source — including every cell inside an array-formula `@ref` range (each carries its own `v` when the producer saved calculated results).
3. A formula cell with no `v` → value `Blank`, reported per FS-11 §2.2: feature `F-REC-missing-cache` status `skipped` per occurrence, and **W6001** emitted **once per affected sheet with the count** (FS-11 owns the W6xxx range). It increments `formulas.cachedMissing` in the compat report. `formulas.cellsTotal` counts all formula cells.
4. `workbook.xml` `calcPr/@calcMode="manual"` or `@fullCalcOnLoad="1"` changes nothing at M1 (cached values still render) but both flags are recorded for the report.

### 4.6 Defined names

Parsed from `workbook.xml` `definedNames/definedName` (`@name`, `@localSheetId`, text content). Built-ins used by this engine: `_xlnm.Print_Area` and `_xlnm.Print_Titles` (always sheet-scoped via `@localSheetId`); `_xlnm._FilterDatabase` is recorded and ignored. Accepted reference grammar (anything else → **W1023**, name ignored for print, reported):

```
refUnion  := ref (',' ref)*
ref       := sheet '!' area
sheet     := unquoted-name | "'" (char | "''")* "'"
area      := $A$1-style rect ($A$1:$B$5 | $A$1) | rowRange ($1:$3) | colRange ($A:$C)
```

`Print_Area` → list of rectangles (union = multiple print areas, each paginated separately by the layout module). `Print_Titles` → at most one row range and one column range, in either order. `$` markers are optional in the grammar (files in the wild contain both forms).

Model (`Rendlio.Model`): `DefinedName(Name, LocalSheetId, Text, Areas)` keeps **every** name, including one whose text failed the grammar — its `Areas` is then empty and its `Text` is retained, because that is what the W1023 message quotes and the only record of a name Rendlio does not otherwise use. `NameArea(Sheet, Kind, Range)` carries one `ref`: the sheet name with its quoting removed and `''` unescaped, a `NameAreaKind` (rectangle / row range / column range — the distinction the `Print_Titles` rule above is stated in terms of), and the area as a `CellRange` whose corners are ordered. A row range spans columns 1..16 384 and a column range rows 1..1 048 576, which is also the clamp FS-03 §4.1 asks a consumer to apply. `PrintNames.For(names, sheetIndex)` applies the two rules above for one sheet and additionally reports whether a sheet-scoped built-in was *present but unusable*, so FS-03 §4.1/§6.1 can tell "no print area" from "a print area Rendlio could not read" and raise its own W3006/W3012.

### 4.7 Merged cells

`mergeCells/mergeCell/@ref` → `CellRange` list. The top-left (anchor) cell supplies value and xf; other cells in the range render no content, and border edges are composed by the layout module. A merge overlapping a previously accepted merge is dropped with **W1020** (warn). Merges are clipped to sheet limits (clip silently).

The clip is the **one** deviation this module applies with no report entry, and the rule above asks for it in those words — everywhere else FS-00 §3 requires an entry, so a reader that shared §4.2's out-of-grid path with the cell reader (W1016) would be wrong here.

Five readings the rule does not state, each implemented and filed as **OPEN-34**: the **clip runs before the overlap test**, because the accepted set must not end up holding two ranges that share a cell — which the other order permits as soon as a clip pulls one range's edge back onto another; a `@ref` that names no rectangle (malformed, a row or column range, four column letters, absent) drops the element and records a `skipped` occurrence, FS-01 having no warning code for schema-invalid markup; `mergeCells/@count` is ignored and the elements are tallied, which is §3's answer for `sharedStrings`' own count attributes; the corners of a range written from its far corner (`B2:A1`) are ordered, the contract §4.6's areas already carry; and the clip **saturates rather than drops**, so a `@ref` whose corners are both past an edge (`A1048600:B1048700`) collapses onto that edge instead of being refused for naming no cell in the grid. A dropped overlap is an **`approximated`** occurrence rather than a `skipped` one — §7's status policy reserves `skipped` for "no visual impact", and the cells of a dropped merge still print, just not as one block.

Merged-range **count** is checked against `ResourceLimits.MaxMergedRanges` as the elements are counted (FS-12 §5, **W8104**, exit 4). The tally is of *declared* elements, so an overlapping one still counts, and the check runs before the range behind it is built. FS-12 §5 does not say whether that cap is per sheet or a workbook total — **OPEN-35**.

### 4.8 Hyperlinks (feature M4; parsed always)

`hyperlinks/hyperlink`: `@ref` (range), `@r:id` → external target URI from the sheet's rels (`TargetMode="External"`), `@location` (internal anchor), `@tooltip`. Model: `Hyperlink(CellRange Range, string? ExternalUri, string? Location, string? Tooltip)`. At M1 hyperlinks have no visual effect (link **styling** comes from the cell's xf like any other cell) and are reported as feature `F-PARSE-hyperlinks` status `skipped`; at M4 the PDF emitter creates link annotations.

### 4.9 Detect-only content rules

- **Data validation** (`dataValidations`): counted, **W1015** (warn), status `skipped`. Dropdown arrows and input messages never print, so fidelity is unaffected.
- **Comments/notes**: presence of a `comments`/`threadedComment` part → **W1013** (info), status `skipped`. Comment **printing** (`pageSetup/@cellComments` ≠ `none`) is owned by FS-03: feature `F-LAY-comments-print`, milestone M6, warning **W3016** (FS-03 §5.5). FS-01 only detects and reports the parts.
- **Chartsheets** (`SheetKind.Chartsheet`): rendered as **one full page at M1S** (layout owned by FS-03 §4.3, feature `F-LAY-chartsheet`). While charts are not yet enabled, a chartsheet included in the print selection reports `unsupported` with **W1024** (warn), exit 2.
- **Dialog/macro sheets**: never rendered (OUT); **W1024** variant, status `unsupported` only if explicitly selected, otherwise `skipped`.
- **Phonetic runs** (`rPh`/`phoneticPr` in strings, `c/@ph`, `col/@phonetic`): recorded. If any sheet actually displays phonetics (flag set on a rendered cell) → status `unsupported`, **W1025** escalated to warn (exit 2); otherwise info + `skipped`. Rendering is M5.
- **Embedded objects / ActiveX**: **W1021** (warn), `unsupported` (exit 2). At M1S, if the anchoring drawing provides a cached image, the images pipeline renders it and the status becomes `approximated`.
- **Workbook/sheet protection**: **W1027** (info), no rendering effect.
- **AutoFilter**: ignored silently — filter buttons are screen-only.

### 4.10 Print settings (raw carrier)

§3 routes six worksheet children — `printOptions`, `pageMargins`, `pageSetup`, `headerFooter`, `rowBreaks`, `colBreaks` — plus `sheetPr/pageSetUpPr/@fitToPage` into §4.1's `PrintSettings? Print`, "semantics owned by the layout/print module". This section states what that carrier holds. **FS-03 §5 owns every page-setup semantic**; nothing here resolves one, and neither front parses the other's half.

```csharp
public sealed record PrintSettings(
    bool? FitToPage,                       // sheetPr/pageSetUpPr/@fitToPage
    PageSetup? PageSetup,
    PrintOptions? PrintOptions,
    PageMargins? PageMargins,
    HeaderFooter? HeaderFooter,
    IReadOnlyList<PageBreak> RowBreaks,    // rowBreaks/brk, document order
    IReadOnlyList<PageBreak> ColumnBreaks);

public sealed record PageSetup(
    int? PaperSize, string? PaperWidth, string? PaperHeight,   // widths/heights raw, with their units
    string? Orientation, int? Scale, int? FitToWidth, int? FitToHeight,
    int? FirstPageNumber, bool? UseFirstPageNumber, string? PageOrder, string? Errors,
    bool? BlackAndWhite, bool? Draft, string? CellComments);
public sealed record PrintOptions(bool? HorizontalCentered, bool? VerticalCentered, bool? Gridlines, bool? Headings);
public sealed record PageMargins(double? Left, double? Right, double? Top, double? Bottom, double? Header, double? Footer);
public sealed record HeaderFooter(
    bool? DifferentFirst, bool? DifferentOddEven, bool? ScaleWithDoc, bool? AlignWithMargins,
    string? OddHeader, string? OddFooter, string? EvenHeader, string? EvenFooter,
    string? FirstHeader, string? FirstFooter);
public sealed record PageBreak(int? Id, int? Min, int? Max, bool? Manual);
```

Three properties hold of every member, and each is a decision:

1. **Verbatim.** No unit conversion, no clamping, no enum mapping. `@paperWidth`/`@paperHeight` keep their `ST_PositiveUniversalMeasure` suffixes because FS-03 §5.1 parses the units; `pageMargins` is **raw inches**, the one place in the model that is not points (FS-00 §6), because FS-03 §5.4 owns `× 72`; and the four enumerated attributes are **strings**, because FS-03 §5.2/§5.5/§6.4 state their value sets and a mapping here would have to invent an answer for a value outside one — which is FS-03's report to make, not this module's to silence.
2. **Nullable when absent.** FS-03's defaults are not the schema's zeros: `@scale` is 100 and `@fitToWidth`/`@fitToHeight` are 1 (§5.3), absent margins take the Normal preset (§5.4), and `@scaleWithDoc`/`@alignWithMargins` default to **true** (§11.4). A non-nullable member would hand FS-03 a fabricated `false` or `0` it could not tell from a stated one, and two of those defaults would come out inverted. A value outside its schema type is **W2010** and the member stays null (OPEN-19's reading).
3. **No semantics.** Nothing here decides whether a page is landscape, how wide it is, where a break falls or what a header says. `PrintSettings` is what FS-03 §5's "All from `xl/worksheets/sheetN.xml` `pageSetup`, `pageMargins`, `printOptions`, `sheetPr/pageSetUpPr`" reads; FS-03 §13's `ResolvedPageSetup` is what it produces.

`Print` is `null` exactly when the sheet stated **nothing** about printing — including `pageSetUpPr`. An element present but empty is a statement, so `<printOptions/>` yields a `PrintOptions` with every member null, and a `pageSetUpPr` without `@fitToPage` yields `false` (the element's presence is the fact §3 records). An absent `rowBreaks`/`colBreaks` and a present-but-empty one both give an empty list: FS-03 §6.2 acts on the breaks and never on the element's presence, so the distinction would be a fact with no reader.

**The mapping, attribute by attribute** — one row per thing FS-03 consumes, so an attribute cannot be dropped here without the omission being visible as a missing row:

| markup | member | consumed by |
|---|---|---|
| `sheetPr/pageSetUpPr/@fitToPage` | `FitToPage` | FS-03 §5.3 step 1 |
| `pageSetup/@paperSize` | `PageSetup.PaperSize` | FS-03 §5.1 |
| `pageSetup/@paperWidth`, `@paperHeight` | `PaperWidth`, `PaperHeight` (raw, with units) | FS-03 §5.1 |
| `pageSetup/@orientation` | `Orientation` (raw string) | FS-03 §5.2 |
| `pageSetup/@scale` | `Scale` | FS-03 §5.3 step 1 (clamp, W3002) |
| `pageSetup/@fitToWidth`, `@fitToHeight` | `FitToWidth`, `FitToHeight` | FS-03 §5.3 steps 2, 5, 6 |
| `pageSetup/@firstPageNumber`, `@useFirstPageNumber` | `FirstPageNumber`, `UseFirstPageNumber` | FS-03 §5.5 → §11.3 |
| `pageSetup/@pageOrder` | `PageOrder` (raw string) | FS-03 §5.5 → §6.4 |
| `pageSetup/@errors` | `Errors` (raw string) | FS-03 §5.5 |
| `pageSetup/@blackAndWhite`, `@draft` | `BlackAndWhite`, `Draft` | FS-03 §5.5 (W3018, M5) |
| `pageSetup/@cellComments` | `CellComments` (raw string) | FS-03 §5.5 (W3016, M6) |
| `printOptions/@horizontalCentered`, `@verticalCentered` | `HorizontalCentered`, `VerticalCentered` | FS-03 §6.5 |
| `printOptions/@gridLines` | `Gridlines` | FS-03 §7 |
| `printOptions/@headings` | `Headings` | FS-03 §7 (W3007, M4) |
| `pageMargins/@left`, `@right`, `@top`, `@bottom`, `@header`, `@footer` | `PageMargins.*` (raw inches) | FS-03 §5.4 |
| `headerFooter/@differentFirst`, `@differentOddEven` | `DifferentFirst`, `DifferentOddEven` | FS-03 §11.3 |
| `headerFooter/@scaleWithDoc`, `@alignWithMargins` | `ScaleWithDoc`, `AlignWithMargins` | FS-03 §11.4 |
| `oddHeader`, `oddFooter`, `evenHeader`, `evenFooter`, `firstHeader`, `firstFooter` | the six strings, **untokenised** | FS-03 §11.1 (tokenizer), §11.2 (field codes) |
| `rowBreaks/brk`, `colBreaks/brk` `@id`, `@min`, `@max`, `@man` | `RowBreaks`, `ColumnBreaks` | FS-03 §6.2 |

**Deliberately not carried**, each with the FS-03 row that drops it. All are "ignored silently" in FS-03's own words, so none is a report entry either — FS-00 §3's rule is about deviations from faithful rendering, and an attribute with no print semantics cannot be one.

| markup | why |
|---|---|
| `pageSetup/@r:id` → `printerSettings*.bin` | FS-03 §5: "ignored (device-specific binary; everything print-semantic is in the XML)" |
| `pageSetup/@horizontalDpi`, `@verticalDpi`, `@copies`, `@useprinterDefaults` (schema: `usePrinterDefaults`) | FS-03 §5.5: "no PDF semantics; PNG dpi comes from FS-10 options; ignored silently" |
| `printOptions/@gridLinesSet` | FS-03 §5.5: "`gridLinesSet` is legacy and ignored" |
| `sheetPr/pageSetUpPr/@autoPageBreaks` | §3 names one attribute on this element — "`pageSetUpPr/@fitToPage` stored for print module" — and FS-03 §5.3 reads only that one |
| `rowBreaks`/`colBreaks` `@count`, `@manualBreakCount`, `brk/@pt` | the two counts are tallied instead (§3's `sharedStrings` precedent); FS-03 §6.2 names `@id`, `@man` and the ignored `@min`/`@max` and nothing else, so nothing consumes `@pt` |
| `sheetPr/@tabColor`, `sheetPr/outlinePr` | §3: "read `tabColor` ignored" — screen-only, and no print module reads them |

The schema admits one `pageSetup`, `printOptions`, `pageMargins` and `headerFooter` per sheet. A file that writes one twice is schema-invalid and this module states no rule for it, so the **later element wins** (§4.1's cell-ordering reading, OPEN-23 (d)); `rowBreaks`/`colBreaks` are the exception and **accumulate**, because their content is a list, a second element contradicts nothing in the first, and replacing would drop breaks the file states.

---

## 5. Shared strings and rich text

Each `si` (shared strings) or `is` (inline) is either a single `t` child (one run, no properties) or a sequence of `r` runs. Model:

```csharp
public sealed record RichText(IReadOnlyList<RichRun> Runs);   // plain text = 1 run, null props
public sealed record RichRun(string Text, RunProperties? Props);
public sealed record RunProperties(  // every member nullable = "inherit from the cell font"
    string? FontName, double? SizePt, bool? Bold, bool? Italic,
    UnderlineKind? Underline,        // None|Single|Double|SingleAccounting|DoubleAccounting
    bool? Strike, VertAlignKind? VertAlign,   // Baseline|Superscript|Subscript
    Rgba? Color, FontScheme? Scheme);         // scheme resolved to theme typeface at build
```

Rules: `xml:space="preserve"` is honoured (whitespace kept exactly). OOXML character escapes are decoded in every `t`: `_xHHHH_` (exactly 4 uppercase or lowercase hex digits) → the UTF-16 code unit `U+HHHH`; the literal sequence is written `_x005F_xHHHH_`, so decoding replaces `_x005F_` with `_` **first-match, left-to-right in a single pass** (scan for `_x`, check 4 hex + `_`, emit char, continue after the trailing `_`; non-matching `_x` is literal). Legacy run properties `outline`, `shadow`, `condense`, `extend` are parsed, ignored for rendering, and reported once per workbook (**W2009**, info, status `approximated` on `F-PARSE-rich-text` occurrences that carry them). Unknown `u/@val` → Single + **W2010**.

`si` and `is` are the same content model (`CT_Rst`) and are read by **one** reader, scoped to the workbook because "once per workbook" is a property of the run rather than of a string. Its walk is depth-relative: a `si` may carry `rPh` phonetic runs, each holding a `t` of its own, and matching `t` by name at any depth would splice furigana into the middle of the cell's text. The `rPr` children are §6.4's font children with one spelling difference the schema fixes rather than this section: a run's font-name element is **`rFont`** (ECMA-376 Part 1 §18.4.7, `CT_RPrElt`), not the font record's `name`. `family` and `charset` have no member in the record above and are not read for a run — they are fallback hints the *font* record carries and physical font resolution is `Rendlio.Text`'s. The shared-string entry count is capped by FS-12 §5's `RENDLIO_MAX_SHARED_STRINGS` (**W8101**, exit 4), checked before an entry past the cap is materialised, and the pass keeps FS-12 §6 item 3's checkpoint cadence.

The readings this section does *not* state — a malformed `sz`, a `vertAlign`/`scheme` with no `@val` or an unknown one, a `scheme` with no theme face to take, a legacy property switched off, and an all-whitespace `t` outside a preserve scope — are **OPEN-24**, which records the reading implemented for each and the code it reports under.

---

## 6. Styles (`xl/styles.xml`)

### 6.1 Tables and caps

Parsed fully into `StyleTable`: `numFmts`, `fonts`, `fills`, `borders`, `cellStyleXfs`, `cellXfs`, `cellStyles`, `dxfs`, `colors/indexedColors` (palette override), `tableStyles` (recorded only). Style-record counts are capped per FS-12 §5 (`RENDLIO_MAX_STYLES`, default 65 490 — the format's own cap; FS-12 **W8103**, exit 4). Missing `styles.xml` → synthetic defaults (xf 0 = General/default font/no fill/no border); a part that is present but declares no `cellXfs` takes the same synthetic xf 0 (**OPEN-28**). The named style with `cellStyles/cellStyle/@builtinId="0"` (Normal) identifies the **workbook default font**, which the layout module uses for MDW (maximum-digit-width) column metrics; if absent, cellStyleXfs[0]'s font is the default. The *Normal* entry is matched on `@builtinId` alone, so one carrying no `@name` still serves this rule; a *Normal* whose `@xfId` addresses no `cellStyleXfs` record takes the absent branch and is recorded with **W2007**, and one whose `@xfId` is absent or unreadable takes it while stating no membership at all (**OPEN-28**).

### 6.2 xf resolution

Style index selection per cell (first match wins):

```
s(cell) = cell.@s                     if present
        | row.@s                      if row.@customFormat = 1
        | colSpan.@style              if a cols/col span covering the column defines @style
        | 0
```

Three silences in those four lines are recorded as **OPEN-28**: an explicit `c/@s="0"` counts as
*present* even though the schema's own default for the attribute is 0; where two `cols/col` spans
cover a column and both define `@style`, the earlier in document order wins, while a covering span
that defines none neither wins nor ends the search; and an `s` that addresses no `cellXfs` entry
resolves to the schema-default format, which the resolver signals to its caller because FS-01
assigns that case no warning code.

Effective format = **`cellXfs[s]` alone**. There is no merge over `cellStyleXfs[cellXfs[s].@xfId]`, and the six `apply*` flags do not take part in resolution. For each of the six groups — numFmt (`@numFmtId`), font (`@fontId`), fill (`@fillId`), border (`@borderId`), `alignment` (child element), `protection` (child element):

```
effective(group) = groupPresentOn(cellXf) ? cellXf.group : schemaDefault(group)
```

with the schema defaults being `@numFmtId` 0 (General), `@fontId` 0, `@fillId` 0 (`patternType` none), `@borderId` 0 (no sides), no `alignment` (horizontal general, vertical bottom, no wrap, indent 0), and no `protection` (locked, not hidden).

**Do not implement `groupPresentOn` as a presence test for the four id groups.** For `@numFmtId`, `@fontId`, `@fillId` and `@borderId` the default *is* id 0, so an absent attribute and an explicit `="0"` are the same document and both arms of the conditional yield the same value — the distinction is not expressible in the format and not observable in the output. Probed directly: `<xf xfId="0"/>` and `<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>` resolved identically against a loud *Normal* (`docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §3). For those four the rule collapses to "read the attribute, defaulting to 0", and a nullable id modelled to detect presence would be dead weight. Presence is only a real distinction for the `alignment` and `protection` **child elements**, where the element can be genuinely absent — and even there an element present but empty equals the default, so the useful test is per-attribute, not per-element.

`@xfId` is a **style-membership back-pointer**, not a resolution input: it records which named `cellStyles` entry the cell is based on, which is what Excel's UI uses to propagate an edit of that named style to the cells built on it. Rendlio parses it, keeps it on the xf record for reporting, and never resolves through it. An out-of-range `@xfId` is therefore recorded with **W2007** and has **no effect on the resolved format**. Likewise `apply*="0"` alongside a present id does **not** force inheritance — the present id still wins.

This is the observed behaviour of Excel 16.0.20228.20190. In a 6 × 6 matrix (six groups × own-value-present/absent × flag absent/`"0"`/`"1"`) against a custom named style loud in all six groups, the named style never contributed in any of the 36 cells and no `apply*` flag changed any outcome. A second workbook repeats it against a `builtinId="0"` *Normal* style declaring loud values, with the same result in all 7 cases — with one narrowing: Excel did not honour the `fontId` that workbook declares on `cellStyleXfs[0]`, so there the font group's default is indistinguishable from inheritance and its readings prove nothing. The font group is settled by the first workbook instead, whose named style *did* come back loud in the font group. Probe and full truth table: `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §3; probe workbooks `spec/fixtures/STY/xf-apply-flags/input.xlsx` and `input-loud-normal.xlsx` (**OPEN-1**, resolved).

Because absent ids collapse onto id 0 rather than onto the named style, `cellStyleXfs` has no bearing on cell rendering at all. It is still parsed — §6.1 reads the *Normal* entry for the workbook default font, and `cellStyles` names are needed to report style usage — but a producer's `cellStyleXfs` content can never change a cell's appearance. (§6.1's default-font rule is itself now in question: the same probe found Excel not honouring the `@fontId` declared on `cellStyleXfs[0]`. That is one incidental datapoint, not a resolution, and is tracked on **RE-43**; do not read this paragraph as confirming §6.1.)

The resolved xf is cached per `cellXfs` index (pure function). `dxf` records (differential formats, used by conditional formatting and table styles) parse into `DxfRecord` with **per-property** nullable overrides for font, numFmt, fill, border, alignment; the CF module overlays them property-by-property on the effective xf. Out-of-range dxf index → **W2006**.

What *per-property* means one level down — a differential font's five facets and a differential border's five sides, each of which a dxf claims or leaves alone — is not stated here, and neither is the `protection` child `CT_Dxf` admits beside the five properties above, nor whether §6.4's `scheme` substitution applies to a dxf's font, nor which code an out-of-range index takes where FS-04 §3 step 6 gives the same shape its own **W2504**. Each reading is recorded under **OPEN-33**. The `dxfs` table has no cap of its own: FS-12 §5's `RENDLIO_MAX_STYLES` is the ceiling on `cellXfs`, the same reading `fills` takes.

### 6.3 Number format ids

FS-01 does **id plumbing only**; the normative id → format-code mapping is **FS-02 §16**. Custom `numFmts/numFmt` entries map id → code and **override** the built-in table on collision (valid per ECMA-376; no warning); two entries declaring the same `@numFmtId`, and one declaring no `@formatCode`, are **OPEN-28**. Effective id resolution: custom table first, then the FS-02 §16 built-in table, else **W2001** + General. Format-code semantics, the reserved/CJK id fallbacks (23–36, 50–58), and the locale overlay for locale-affected ids (5–8, 14–22, 37–44 — OPEN-4) are all owned by FS-02.

**Where the three steps live, and the one warning this section emits but does not own.** The ladder is one function, `BuiltInFormatCodes.Resolve(customFormats, id)` in `Rendlio.NumberFormats`, returning the effective code and which step supplied it. It is hosted there rather than on `StyleTable` because its second step *is* §16's table and `Rendlio.Model` may not reference that reference-free leaf (FS-00 §4); hosting it beside the table keeps one copy of §16's 32 code strings in the repo and lets both consumers reach it — this section's style read, and the later layout stage that compiles the code. FS-01 owns the rule, FS-02 owns the table, and `Rendlio.Model.BuiltInNumberFormats` keeps only the id *set*, which is what decides W2001.

Two of the four outcomes are reportable, and each is reported once per distinct `numFmtId` per conversion, ascending, at the end of the style read — not once per referencing `xf`, which would repeat one sentence about one id:

- No table names the id → **W2001** + General, and `F-STY-numfmt-table` is `approximated`.
- §16 gives the id a **fallback** code rather than a pinned one — the reserved blocks 23–36 and 50–58, and 41–44, whose ECMA-376 rows FS-02 has not transcribed (FS-02 **OPEN-12**) → FS-02's **W2103** and an `approximated` occurrence of `F-NUM-builtin`. `F-STY-numfmt-table` stays `rendered`: the id *mapping* answered, and what it answered with is FS-02's approximation, not FS-01's.

W2103 is the one code this module emits and does not own. FS-00 §8 gives W2100–W2199 to FS-02, and FS-02 §5's carrier table assigns this emitter here explicitly — the code "fires at **id → code** resolution, which is upstream of `Compile`". So its row is registered by FS-02's table alone and does **not** appear in §7's table below: a second copy would make `WarningMessageTable.Combine` throw the moment the engine composed the two. `Rendlio.Ooxml` reaches FS-02's published row for the wording and the severity (`NumberFormatMessages`), which is FS-02 §1 consequence 2's "thin adapter in the referencing project". An id §16 *pins* a code for is reported by neither side here: nothing was substituted, and grading `F-NUM-builtin` `rendered` at this step would be FS-01 vouching for a rendering it never performs.

### 6.4 Fonts

`fonts/font` children parsed: `sz/@val` (pt), `name/@val`, `b`, `i`, `u/@val` (`single` default when element present, `double`, `singleAccounting`, `doubleAccounting`, `none`), `strike`, `vertAlign/@val` (`baseline`, `superscript`, `subscript`), `color`, `family/@val` (int, kept for fallback hints), `charset/@val` (kept), `scheme/@val` (`major`/`minor`). A `scheme` value replaces the typeface with the theme `fontScheme` major/minor **latin** typeface at model build (east-asian/complex-script theme faces are selected by the text module at shaping time, M5). Font **resolution to physical fonts** is owned by `Rendlio.Text` (W5xxx codes there); FS-01 stores the request verbatim plus resolved colour.

The record is a *request*, so a member the file does not state is stated as absent rather than as a value: no typeface, no size, no colour. In particular §6.1's "default font" names neither a face nor a size, and none is invented — what a request with no face resolves to physically is the text module's question. An unknown enum value, a `sz` that is not a positive finite number, a `scheme` whose theme declares no face for the slot, and a child written twice are all readings §6.4 does not give; each is recorded under **OPEN-32**.

### 6.5 Fills

`patternFill`: `@patternType` (default `none` when the attribute is absent), `fgColor`, `bgColor`. Defaults when omitted: `fgColor` = opaque black `FF000000`, `bgColor` = opaque white `FFFFFFFF`. For `solid`, the **fgColor** is the fill and bgColor is ignored.

Those two defaults and the `solid` rule compose into one case worth stating on its own, because it is a trap and because it is the case producers get wrong: a `solid` fill carrying **only** a `bgColor` renders **opaque black**. The omitted `fgColor` takes the black default and `bgColor` is *not* substituted for it:

| `patternType` | `fgColor` | `bgColor` | resolved foreground | resolved background | painted result |
|---|---|---|---|---|---|
| `solid` | present | present | `fgColor` | ignored | `fgColor` |
| `solid` | present | omitted | `fgColor` | ignored | `fgColor` |
| `solid` | **omitted** | **present** | `FF000000` | ignored | **black** |
| `solid` | omitted | omitted | `FF000000` | ignored | **black** |
| any non-`none` pattern | present | omitted | `fgColor` | `FFFFFFFF` | pattern over white |
| any non-`none` pattern | omitted | present | `FF000000` | `bgColor` | black over `bgColor` |
| any non-`none` pattern | omitted | omitted | `FF000000` | `FFFFFFFF` | black over white |
| `none` | either | either | — | — | no fill; both colours ignored |

Observed on Excel 16.0.20228.20190 over 8 patternTypes × 4 colour-omission variants, read as
pixels out of the exported PDF (Excel emits each non-solid pattern as an 8 × 8 `DeviceRGB`
tile, so the rendered fg/bg are directly measurable). Note that for `solid` without a
`fgColor`, Excel's *object model* reports white while Excel's *print* paints black — Rendlio
matches the print. Probe and full tables: `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md`
§5; probe workbook `spec/fixtures/STY/fill-color-defaults/input.xlsx` (**OPEN-7**, resolved).

All 19 `ST_PatternType` values (18 patterns + `none`):

| patternType | fg coverage c | M1 treatment | M4 treatment |
|---|---|---|---|
| `none` | 0 | no fill (gridlines show through) — rendered | same |
| `solid` | 1 | fg solid — rendered | same |
| `gray0625` | 0.0625 | blend — approximated (W2003) | exact 8×8 tile |
| `gray125` | 0.125 | blend — approximated | exact 8×8 tile |
| `lightGray` | 0.25 | blend — approximated | exact 8×8 tile |
| `mediumGray` | 0.5 | blend — approximated | exact 8×8 tile |
| `darkGray` | 0.75 | blend — approximated | exact 8×8 tile |
| `lightHorizontal` | 0.25 | blend — approximated | exact 8×8 tile |
| `lightVertical` | 0.25 | blend — approximated | exact 8×8 tile |
| `lightDown` | 0.25 | blend — approximated | exact 8×8 tile |
| `lightUp` | 0.25 | blend — approximated | exact 8×8 tile |
| `lightGrid` | 0.4375 | blend — approximated | exact 8×8 tile |
| `lightTrellis` | 0.4375 | blend — approximated | exact 8×8 tile |
| `darkHorizontal` | 0.5 | blend — approximated | exact 8×8 tile |
| `darkVertical` | 0.5 | blend — approximated | exact 8×8 tile |
| `darkDown` | 0.5 | blend — approximated | exact 8×8 tile |
| `darkUp` | 0.5 | blend — approximated | exact 8×8 tile |
| `darkGrid` | 0.75 | blend — approximated | exact 8×8 tile |
| `darkTrellis` | 0.75 | blend — approximated | exact 8×8 tile |

> **The `c` column above is not yet trustworthy.** Decoding the oracle's 8 × 8 tiles measured `c` directly for six patternTypes, and four disagree with this table: `gray125` measures 0.0625 (not 0.125), `lightGray` 0.125 (not 0.25), `mediumGray` 0.25 (not 0.5) and `darkGrid` 0.5 (not 0.75) — the gray-family values look shifted by one row. `lightHorizontal` (0.25) and `darkVertical` (0.5) matched. Only 6 of 19 were measured and the canonical bitmaps plus these constants are **OPEN-2**'s deliverable, so the table is left as-is rather than half-corrected; see `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §5. Do not ship the blend without closing OPEN-2.

M1 blend rule (per sRGB channel, rounded half away from zero): `out = fg×c + bg×(1−c)`, alpha forced FF. M4 exact tiling: each pattern is a fixed 8×8 px monochrome bitmap tiled at 96 dpi (one tile = 6 pt square): paint bg `FillRect`, then fg set-pixels as `FillRect` ops merged into row-run rectangles. The 19 canonical bitmaps are captured from Excel output in **OPEN-2** and stored as constants in `Rendlio.Model`.

`gradientFill` (**M4** rendering): `@type` (`linear` default | `path`), `@degree`, `@left/@right/@top/@bottom`, `stop*` (`@position` 0..1 + colour). M1: render solid using the sRGB linear interpolation of the two stops surrounding position 0.5, status `approximated`, **W2004**. M4: linear gradients render as 32 equal bands perpendicular to the gradient axis clipped to the cell rect (within FS-08 §3.2's ≤32-strip banding rule); path gradients as 32 concentric inset bands; band colours = per-channel sRGB interpolation between stops. Every member above is parsed at M1 even though only the stops are read, so the M4 banding front needs no second pass over `styles.xml`.

Eleven shapes this section admits but states no rule for — an unrecognised `@patternType` or `@type`, a `fill` with no child or with both, the five numeric attributes' defaults, a `stop` that names no point on the axis, a `gradientFill` with no usable stop, the ordering of the `stop` children, a `stop` with no colour, the gradient interpolation's rounding mode, and **what counts as an occurrence for W2003/W2004** — are **OPEN-29**, which records the reading implemented for each and the code it reports under. The last of those is the one to read before quoting a warning count: a `fills` slot no `xf` names paints nothing, so it is not an occurrence, which is why `STY/pattern-fills-all` gives all nineteen of its fills an `xf` of their own.

### 6.6 Borders

`borders/border`: sides `left`, `right`, `top`, `bottom`, `diagonal` (+ `@diagonalUp`, `@diagonalDown` on `border`), each with `@style` and `color`. All 14 `ST_BorderStyle` values are parsed: `none`, `hair`, `thin`, `medium`, `thick`, `double`, `dotted`, `dashed`, `dashDot`, `dashDotDot`, `mediumDashed`, `mediumDashDot`, `mediumDashDotDot`, `slantDashDot`. The model stores `(style, rgba)` per side verbatim; stroke widths in points, dash arrays, edge-conflict resolution between adjacent cells, and merge-range edge composition are owned by the layout module (its FS defines the width/dash table; measurement fixture is shared **OPEN-11**).

Five sides, so the sides `CT_Border` also declares — `vertical`, `horizontal`, `start`, `end` — are not read. `none` is `CT_BorderPr/@style`'s own schema default, so an absent side and a side stating no `@style` are the same reading; *verbatim* means a side of style `none` still carries the colour it declared, and the two diagonal flags say which diagonal would be drawn without themselves drawing one. An unknown style token and a side written twice are **OPEN-32**.

### 6.7 Colour resolution

Every `color` element (fonts, fills, borders, dxf, rich runs) resolves at model build to opaque sRGB (`Rgba`, alpha forced FF — the `@rgb` alpha nibble pair is ignored). Attribute precedence, first present wins:

1. `@auto="1"` → context default: text/border = `FF000000`; fill bg = `FFFFFFFF`.
2. `@rgb` → 8 hex digits ARGB; malformed → **W2002** + context default.
3. `@theme` (+ optional `@tint`) → §6.7.2.
4. `@indexed` → §6.7.1.
5. none of the above → context default.

The ladder covers the values the schema admits. The values it does **not** — a `@theme` index
outside §6.7.2's table, an `@indexed` value that is not an index at all, a `@tint` outside
[−1, 1], an `@auto` outside `xsd:boolean`, and a theme reference in a workbook with no theme —
are **OPEN-21**, which records the reading implemented for each and the code it reports under.

#### 6.7.1 Indexed colours (legacy palette)

`styles.xml` `colors/indexedColors/rgbColor` (when present) **replaces the palette from index 0 upward** in file order; missing tail entries keep the defaults below. An entry whose `@rgb` is not eight hex digits keeps its position and takes that index's default, reported with **W2002** (**OPEN-28**). Index out of 0–65 → **W2005** + context default. Default palette (index: RRGGBB):

| i | RGB | i | RGB | i | RGB | i | RGB |
|---|---|---|---|---|---|---|---|
| 0 | 000000 | 16 | 800000 | 32 | 000080 | 48 | 3366FF |
| 1 | FFFFFF | 17 | 008000 | 33 | FF00FF | 49 | 33CCCC |
| 2 | FF0000 | 18 | 000080 | 34 | FFFF00 | 50 | 99CC00 |
| 3 | 00FF00 | 19 | 808000 | 35 | 00FFFF | 51 | FFCC00 |
| 4 | 0000FF | 20 | 800080 | 36 | 800080 | 52 | FF9900 |
| 5 | FFFF00 | 21 | 008080 | 37 | 800000 | 53 | FF6600 |
| 6 | FF00FF | 22 | C0C0C0 | 38 | 008080 | 54 | 666699 |
| 7 | 00FFFF | 23 | 808080 | 39 | 0000FF | 55 | 969696 |
| 8 | 000000 | 24 | 9999FF | 40 | 00CCFF | 56 | 003366 |
| 9 | FFFFFF | 25 | 993366 | 41 | CCFFFF | 57 | 339966 |
| 10 | FF0000 | 26 | FFFFCC | 42 | CCFFCC | 58 | 003300 |
| 11 | 00FF00 | 27 | CCFFFF | 43 | FFFF99 | 59 | 333300 |
| 12 | 0000FF | 28 | 660066 | 44 | 99CCFF | 60 | 993300 |
| 13 | FFFF00 | 29 | FF8080 | 45 | FF99CC | 61 | 993366 |
| 14 | FF00FF | 30 | 0066CC | 46 | CC99FF | 62 | 333399 |
| 15 | 00FFFF | 31 | CCCCFF | 47 | FFCC99 | 63 | 333333 |

Index 64 = system foreground → `FF000000` (as fill bgColor: opaque white `FFFFFFFF`); index 65 = system background → `FFFFFFFF`.

At the FS-02 hand-off, FS-01 passes the resolved 56-entry legacy palette (indices 0–55, including any `indexedColors` override) to `Compile(formatCode, culture, date1904, palette)` so `[ColorN]` modifiers resolve without `Rendlio.NumberFormats` referencing the workbook model (FS-02 §1/§14).

#### 6.7.2 Theme colours

`a:clrScheme` slots in theme order: `dk1, lt1, dk2, lt2, accent1..accent6, hlink, folHlink`. Each slot is `a:srgbClr/@val` or `a:sysClr`.

For `a:sysClr`, **`@val` decides and `@lastClr` is ignored** — even when `@lastClr` is present and disagrees. `@val` resolves through this pinned table:

| `@val` | sRGB | `@val` | sRGB | `@val` | sRGB |
|---|---|---|---|---|---|
| `window` | `FFFFFF` | `grayText` | `6D6D6D` | `hotLight` | `0066CC` |
| `windowText` | `000000` | `infoBk` | `FFFFE1` | `captionText` | `000000` |
| `btnFace` | `F0F0F0` | `infoText` | `000000` | `menuHighlight` | `0078D4` |
| `btnShadow` | `A0A0A0` | `menuText` | `000000` | `appWorkspace` | `ABABAB` |
| `highlight` | `0078D4` | `3dDkShadow` | `696969` | | |

A `@val` outside this table → `000000` + **W2002**. A `@val` outside `ST_SystemColorVal` entirely → `000000` + **W2002** as well, and the workbook still renders; this is a **deliberate deviation** — Excel refuses to open such a file outright, and Rendlio choosing to render it is a reported deviation, never a silent one.

Observed on Excel 16.0.20228.20190: every one of the 14 names above resolved to the live Windows system colour for that name, identically for fill and font colours, with the four `a:srgbClr` tripwire slots matching exactly (so the theme demonstrably parsed); four `@lastClr` values that disagreed with their `@val` were all ignored; and an out-of-enum `@val` made Excel reject the workbook rather than repair the theme or fall back to `@lastClr`. Probe and full tables: `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §4; probe workbooks under `spec/fixtures/STY/theme-sysclr-no-lastclr/` (**OPEN-6**, resolved).

The table is **pinned constants, not a system-palette query.** Excel derives these from the host's Windows theme, so the same file renders differently on a dark-themed machine — Rendlio must not reproduce that, because deterministic output is normative (FS-00 §3 R4) and a renderer whose colours depended on the operator's desktop theme would not be reproducible. The pinned values are the Windows 11 light-theme palette, which is what the FS-13 oracle rig runs; the rig must pin its Windows theme or `sysClr` baselines will not reproduce either. A workbook whose theme uses `a:sysClr` for a slot that a cell actually references is therefore faithful to Excel-on-default-theme only, which is the documented contract.

The SpreadsheetML `@theme` index maps with the well-known dk/lt swap:

| @theme | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| slot | lt1 | dk1 | lt2 | dk2 | accent1 | accent2 | accent3 | accent4 | accent5 | accent6 | hlink | folHlink |

**Tint algorithm** (`@tint` t ∈ [−1, 1], 0 = unchanged), operating in HSL:

1. RGB→HSL with r,g,b ∈ [0,1]: `M = max(r,g,b)`, `m = min(r,g,b)`, `C = M − m`, `L = (M+m)/2`; `S = 0` if `C = 0` else `C / (1 − |2L − 1|)`; `H = 0` if `C = 0`, else `60·(((g−b)/C) mod 6)` if `M = r`, `60·((b−r)/C + 2)` if `M = g`, `60·((r−g)/C + 4)` if `M = b`.
2. Luminance transform: `t < 0` → `L' = L·(1 + t)`; `t > 0` → `L' = L·(1 − t) + t`; `t = 0` → `L' = L`.
3. HSL→RGB: `C' = (1 − |2L' − 1|)·S`; `X = C'·(1 − |((H/60) mod 2) − 1|)`; `m0 = L' − C'/2`; `(r',g',b')` by sextant of `H/60`: [0,1)→(C',X,0), [1,2)→(X,C',0), [2,3)→(0,C',X), [3,4)→(0,X,C'), [4,5)→(X,0,C'), [5,6)→(C',0,X); add `m0` to each.
4. Channel = `round(255·x)`, half away from zero.

DrawingML colour transforms used by charts/drawings (`a:tint`, `a:shade`, `a:lumMod`, `a:lumOff`, `a:satMod`, `a:alpha`) are implemented as a helper in `Rendlio.Model` for the charts module: linearise each channel `lin = (c/255)^2.2`, apply `tint`: `lin' = lin·t + (1 − t)` (t = val/100000), `shade`: `lin' = lin·s`, re-encode `c' = 255·lin'^(1/2.2)`; `lumMod/lumOff` operate on HSL L (`L' = L·mod + off`); exactness of the 2.2 exponent versus the piecewise sRGB curve is **OPEN-3**.

### 6.8 Alignment (model contract; semantics in layout)

`alignment` parses: `@horizontal` ∈ {general, left, center, right, fill, justify, centerContinuous, distributed}, `@vertical` ∈ {top, center, bottom, justify, distributed}, `@wrapText`, `@shrinkToFit`, `@indent` (int ≥ 0), `@readingOrder` ∈ {0 context, 1 LTR, 2 RTL}, `@textRotation` ∈ 0–180 (91–180 = negative angles: `angle = 90 − v`) or 255 (vertical stacked). Unknown enum values → attribute dropped + **W2002**-style warn (**W2010** reused for enums).

The `F-STY-alignment` occurrence is an `alignment` element a *cell* can reach. An `xf` with no `alignment` child states the schema default rather than an occurrence, and a `cellStyleXfs` entry's alignment renders nowhere at all (§6.2) — recording either would publish a count the output does not bear out.

---

## 7. Determinism and error mapping

- Parsing is a pure function of input bytes + options: no clocks, no randomness, no locale reads (invariant culture everywhere), no filesystem access beyond the input.
- Warnings and feature `locations` are emitted in a deterministic order, and **FS-09 §6 states what that order is**. This bullet does not repeat it, summarise it or paraphrase it: the compat report owns its own presentation, one rule binds every FS module, and a second copy of the key in this document — however faithful on the day it is written — is precisely the drift **OPEN-36** was filed for. Read FS-09 §6 for the key; the OPEN-36 row keeps the wording this bullet used to state.
- Exit mapping from this module: W1001/W1002/W1003/W1004/W1006 → `invalid-input`, exit 3. FS-12 W8xxx breaches map per FS-12 §5 (quantitative → `resource-limit`, exit 4; structural → `invalid-input`, exit 3). Any feature occurrence with status `unsupported` (strict namespace, chartsheet selected pre-M1S, embedded objects, tables, metafiles, phonetics displayed) → `unsupported-content`, exit 2. Otherwise warnings present → exit 1, clean → exit 0. Unhandled exceptions → exit 5 (`error`).
- Status policy: detections with **no visual impact** (macros, connections, pivot caches, customXml, validations, protection, calcChain, external-link refresh) → `skipped` and never escalate the exit code beyond 1; anything that **would change printed output** and is not rendered → `unsupported` (exit 2); anything rendered inexactly (pattern blends, gradient midpoint, legacy run properties) → `approximated` (exit 1).

---

## Feature registry entries

(`spec/features.yaml`; every id below has ≥ 1 fixture.)

| id | title | milestone |
|---|---|---|
| F-PARSE-container | Guarded ZIP/OPC container reading with limits | M1 |
| F-PARSE-encrypted-detect | OLE/CFB detection (encrypted or legacy .xls) → friendly invalid-input | M1 |
| F-PARSE-xlsb-refusal | `.xlsb` binary main part refused with W1006 and the `.xlsx` remedy | M1 |
| F-PARSE-xml-hardening | DTD-prohibited, resolver-free, depth/size-capped XML | M1 |
| F-PARSE-workbook | workbook.xml: sheet list, date system, calcPr, properties | M1 |
| F-PARSE-worksheet | Streamed worksheet parse: rows, cells, cols, sheetFormatPr | M1 |
| F-PARSE-shared-strings | Shared strings incl. rich runs and `_xHHHH_` escapes | M1 |
| F-PARSE-inline-strings | Inline strings (`is`) incl. rich runs | M1 |
| F-PARSE-cell-values | Typed cell values incl. all error literals and `t="d"` | M1 |
| F-PARSE-date-systems | 1900/1904 serial mapping incl. serial-60 and day-zero rules | M1 |
| F-PARSE-formula-cached | Cached formula values (normal/shared/array/dataTable) | M1 |
| F-PARSE-defined-names | Print_Area / Print_Titles / defined-name model | M1 |
| F-PARSE-merged-cells | Merged ranges incl. overlap handling | M1 |
| F-PARSE-mc-compat | mc:AlternateContent Choice/Fallback selection | M1 |
| F-PARSE-rich-text | Rich-run rendering properties on cells | M1 |
| F-PARSE-hyperlinks | Hyperlinks → PDF link annotations | M4 |
| F-PARSE-embedded-objects | Embedded OLE objects (cached image render) | M4 |
| F-PARSE-tables | Table (listObject) style formatting applied | M4 (pending OPEN-8) |
| F-PARSE-external-links-detect | External links detected; skipped/unsupported reporting (W1011) | M1 |
| F-PARSE-phonetic | Phonetic (furigana) guide text rendered | M5 |
| F-PARSE-strict-ooxml | Strict-namespace workbooks | M5 |
| F-IMG-transcode | Non-JPEG/PNG rasters (bmp/gif/tiff) transcoded to PNG at model stage | M1S |
| F-IMG-metafile | EMF/WMF vector metafiles (detected, never rendered) | OUT |
| F-PARSE-data-validation | Data-validation UI (never prints) | OUT |
| F-PARSE-macros | VBA/macro execution | OUT |
| F-PARSE-external-links-refresh | External-link refresh | OUT |
| F-PARSE-pivot-refresh | Pivot/connection/customXml refresh | OUT |
| F-PARSE-xlsb-input-filter | XLSB input filter — demand-gated candidate: built only on documented inbound demand, never a separate product | OUT |
| F-STY-xf-resolution | cellXfs/cellStyleXfs group resolution + row/col precedence | M1 |
| F-STY-numfmt-table | Built-in + custom numFmt id mapping | M1 |
| F-STY-fonts | Font records incl. theme major/minor scheme | M1 |
| F-STY-fills-pattern | Pattern fills — coverage blend | M1 |
| F-STY-fills-pattern-exact | Pattern fills — exact 8×8 tiling | M4 |
| F-STY-fills-gradient | Gradient fills (banded) | M4 |
| F-STY-borders | Border records: 14 styles + diagonals | M1 |
| F-STY-colors-indexed | Legacy palette + indexedColors override | M1 |
| F-STY-colors-theme | clrScheme slots, index swap, tint maths | M1 |
| F-STY-alignment | Alignment/rotation/wrap/shrink/indent/readingOrder model | M1 |
| F-STY-dxf | Differential formats for CF/table styles | M1 |

## Warning codes

FS-01 owns W1001–W1099 (parse/content), W2001–W2099 (styles), and the W41xx sub-range of the shared W4xxx drawings/images range (image codec normalisation; FS-00 §8). The W6xxx range is owned by FS-11; the W8xxx range (container/limit guards) is owned by FS-12. Severities: info | warn | error.

The table below is every code FS-01 **owns**, and `ParseWarnings.Messages` is checked row-for-row against it. One code this module *emits* is deliberately absent: FS-02's **W2103**, raised by §6.3's id → code resolution for the reserved and unpinned built-in ids. FS-00 §8 gives W2100–W2199 to FS-02, its module publishes the row, and registering it here as well would collide at composition — see §6.3.

| code | severity | message template | when |
|---|---|---|---|
| W1001 | error | Input is not a ZIP archive (missing PK signature). | §1.1 sniff fails |
| W1002 | error | Input is an OLE compound file: {detail}. | encrypted / legacy .xls / unknown CFB |
| W1003 | error | Required part missing or unreadable: {part}. | no workbook part, missing sheet target, main part of some other unrecognised content type |
| W1004 | error | Malformed XML in required part {part}: {detail}. | bad encoding, malformed markup (DOCTYPE rejection is FS-12 W8009) |
| W1005 | warn | Malformed XML in optional part {part}; part skipped. | theme/drawing/comments/table parse failure |
| W1006 | error | Binary .xlsb workbook: {part}; not supported — save as .xlsx and retry. | §1.1 — the main part declares the `.xlsb` binary content type |
| W1008 | error | Strict OOXML namespace not supported until M5. | §2.3 |
| W1009 | warn | Unknown part ignored: {part}. | unrecognised relationship type |
| W1010 | warn | VBA project present; macros are never executed. | vbaProject.bin |
| W1011 | warn | External links present; not refreshed; cached values rendered. | externalLink parts |
| W1012 | warn | {kind} present; ignored. | connections / pivotCache / customXml |
| W1013 | info | Comments/notes present; not printed (cellComments=none). | comment parts found (printing: FS-03 W3016) |
| W1015 | warn | {count} data-validation rules skipped. | dataValidations |
| W1016 | warn | Cell reference {ref} outside sheet limits; cell skipped. | §4.2 |
| W1017 | warn | Shared-string index {i} out of range; blank used. | §4.3 |
| W1018 | warn | Unknown error literal '{v}' rendered as text. | §4.3 |
| W1019 | warn | Unparseable numeric value '{v}' rendered as text. | §4.3 |
| W1020 | warn | Overlapping merged range {ref} dropped. | §4.7 |
| W1021 | warn | Embedded object '{name}' not rendered. | embeddings/OLE/ActiveX |
| W1022 | warn | ISO date '{v}' outside date-system range; rendered as text. | t="d" inverse fails |
| W1023 | warn | Defined name '{name}' is not a literal reference union; ignored for print. | §4.6 grammar fails |
| W1024 | warn | Sheet '{name}' ({kind}) not rendered. | chartsheet selected before charts enabled (pre-M1S), dialog/macro sheet |
| W1025 | info/warn | Phonetic guide text present{, displayed but not rendered}. | warn + unsupported when displayed |
| W1026 | warn | Table formatting on '{name}' not applied. | tableParts |
| W1027 | info | Workbook/sheet protection present; no rendering effect. | protection elements |
| W1029 | info | AlternateContent element skipped (no understood Choice, no Fallback). | §2.3 |
| W1030 | warn | Out-of-order rows/cells in sheet '{name}'; order normalised. | §3 — Excel refuses such files; once per affected sheet, never for omitted `@r` |
| W2001 | warn | Unknown numFmtId {id}; General used. | §6.3 |
| W2002 | warn | Invalid colour on {element}; default substituted. | malformed @rgb, unknown sysClr |
| W2003 | info | Pattern fill '{patternType}' approximated as coverage blend. | M1 non-solid patterns |
| W2004 | info | Gradient fill approximated as midpoint solid. | M1 gradients |
| W2005 | warn | Indexed colour {i} out of palette; default used. | §6.7.1 |
| W2006 | warn | dxf index {i} out of range; differential format ignored. | §6.2 |
| W2007 | warn | xfId {i} out of range; named-style membership unresolved (no effect on formatting). | §6.2 — `@xfId` is a back-pointer, so an out-of-range value cannot change the resolved format |
| W2009 | info | Legacy run properties (outline/shadow/condense/extend) ignored. | §5 |
| W2010 | warn | Unknown enum value '{v}' on {attr}; default used. | underline, alignment enums |
| W4101 | info | Image '{name}' transcoded ({codec} → png). | §2.1 codec normalisation |
| W4102 | warn | Vector metafile '{name}' ({codec}) not rendered. | §2.1 EMF/WMF |

## Fixtures

All under `spec/fixtures/<AREA>/<name>/` with `input.xlsx` (or deliberately malformed bytes), `expected.ir.json` and/or assertion file, and `README.md`.

| fixture id | exercises | key assertions |
|---|---|---|
| PARSE/not-a-zip | §1.1 sniffing | exit 3, W1001, result invalid-input |
| PARSE/encrypted-cfb | EncryptedPackage stream detection | exit 3, W1002 message names password protection |
| PARSE/legacy-xls-cfb | Workbook stream detection | exit 3, W1002 message names legacy .xls |
| PARSE/xlsb-refusal | §1.1's binary main-part refusal: an OPC package whose `[Content_Types].xml` declares the `.xlsb` main content type | exit 3, result invalid-input, **W1006** — not W1003 — naming the part and the "save as .xlsx" remedy; the refusal fires on the declared content type, so the binary part is never opened |
| PARSE/zip-bomb-ratio | 1 KB → 4 GB entry | exit 4, FS-12 W8004, aborts before 512 MiB decompressed |
| PARSE/zip-entry-flood | 10 001 entries | exit 4, FS-12 W8002 |
| PARSE/zip-traversal-name | `..\evil` entry name | exit 3, FS-12 W8005 |
| PARSE/dtd-doctype | DOCTYPE in sheet1.xml | exit 3, FS-12 W8009, no entity resolution attempted |
| PARSE/workbook-sheets | §4.1 sheet list: all four `SheetKind`s, all three `@state` values plus an absent one, `date1904`, both `calcPr` flags — and, with a print selection handed in, §4.9's three unrendered kinds | workbook order with 0-based `Index`; kinds from the sheet parts' content types; `DateSystem.Date1904`; `ManualCalculation` + `FullCalcOnLoad` recorded; exactly three W1009 (OPEN-17), exit 1. **§4.9:** W1024 three times whatever the selection, `unsupported` + exit 2 for a selected kind and `skipped` + exit 1 for an unselected one, matched on `Sheet.Index`; a run supplying **no** selection reports no W1024 at all, because the reporter takes a *resolved* selection and FS-03 §4.3 owns it |
| PARSE/date-1900-serial60 | serials 59, 60, 61, 0 | date parts (1900,2,28) / (1900,2,29) / (1900,3,1) / (1900,1,0) in IR text via FS-02 |
| PARSE/date-1904 | same serials, date1904=1 | +1462-day offset; serial 0 → 1904-01-01 |
| PARSE/cell-types-all | every `@t` incl. all 14 error literals, t="d" | typed model values; unknown literal → `Unknown` carrying its own text on `CellValue.Error.Literal`, W1018, `approximated` |
| PARSE/formula-cached | shared + array + dataTable formulas, one missing `v` | values from per-cell `v`; blank + W6001 once for the sheet (FS-11 §2.2); report cachedMissing=1 |
| PARSE/defined-names-print | multi-area Print_Area, rows+cols Print_Titles, quoted sheet names | parsed unions match; OFFSET-based name → W1023 |
| PARSE/merged-overlap | §4.7's two rules against each other: a plain overlap, two clips to sheet limits, an overlap that exists only *after* a clip, and a single-cell `@ref` | four merges accepted with both clips applied **silently**; the two overlaps dropped with **W1020** quoting their own `@ref`; `F-PARSE-merged-cells` `approximated` × 2 and `rendered` × 4; exit 1 |
| PARSE/rich-text-escapes | §5 whole: runs + all nine `rPr` members, `_xHHHH_` upper and lower hex, the `_x005F_xHHHH_` literal interplay, four near-misses, `xml:space`, legacy run properties on and off, an unknown `u/@val`, an `rPh` tripwire, and an `is` on the inline path | decoded strings byte-exact at model level (no IR yet — §4.3's value reader is a later front); `scheme` replaces the typeface from the theme; exactly one W2009 with one `approximated` occurrence; one W2010 naming `rPr/u/@val`; `@count`/`@uniqueCount` ignored |
| PARSE/detect-only-parts | xlsm with vba, externalLink, connections, pivot, customXml, comments + threadedComments + vmlDrawing, calcChain, and the §4.9/§4.8 content rules (validations, sheetProtection, autoFilter, `col/@phonetic`, hyperlinks) | W1010/11/12/13/15 with the cardinality each template implies (a placeholder-free code once, W1012's `{kind}` once per kind); W1025 info, W1027 info, W1016 for the one unplaceable `hyperlink/@ref`; calcChain and autoFilter silent; every status `skipped` with count ≥ 1 and **exit 1**. The `unsupported` rows of the same tables (tables, embedded objects, `c/@ph`, a selected chartsheet) are deliberately absent — one would take the fixture off its exit-1 claim — and are pinned by `DetectOnlyPartsTests`, `DetectOnlyContentTests` and `UnrenderedSheetsTests` |
| PARSE/mc-alternatecontent | Choice requiring unknown ns + Fallback | Fallback content parsed; W1029 when no Fallback |
| PARSE/strict-namespace | strict workbook.xml | exit 2, W1008 |
| PARSE/sheetdata-unordered | §3 out-of-order rows / out-of-order cells / all-implicit `@r` | unordered inputs normalised by stable sort + **W1030** once per sheet, exit 1; the implicit-`@r` control emits **no** W1030 (OPEN-9) |
| PARSE/cf-blocks-parse | §3's `conditionalFormatting*` and `extLst` rows: four blocks spanning FS-04 §1's classic shapes — six `cellIs` operand forms, a three-stop `colorScale` across all three rungs of §6.7's colour ladder, a `dataBar` stating none of its defaults, an `iconSet` stating all of them, one minimal rule per `ST_CfType`, and two `formula` cfvos — plus the sheet's x14 twin carrier | FS-04 §2's records field by field incl. every §1 default; document order preserved (no priority sort); colours resolved sRGB with alpha `FF`; the x14 carrier **unmerged**, GUID and `xm:sqref` intact, and classic 10/90/1 uncontaminated by x14's 0/100; a faithful parse reports nothing (exit 0) |
| PARSE/worksheet-stream | §3's whole document-order list in one part — `sheetPr` (`tabColor`, `pageSetUpPr/@fitToPage`), `dimension`, `sheetViews`, `sheetFormatPr`, `cols`, `sheetData`, the sibling-owned elements, `drawing`/`legacyDrawing` — plus §4.2's A1 rules | `sheetFormatPr` and both `cols` spans round-trip; RTL from `sheetView` only; rows `1, implicit, 4, 3, 9` resolve to `[1,2,3,4,9]` with **one** W1030 for the sheet and none for the implicit row; `XFE9` skipped with **W1016** while `D9` beside it renders; both `r:id`s recorded with **no** warning (OPEN-22); used range **36** from the cells, not 147 456 from `dimension`; `mergeCells`/`pageMargins`/`pageSetup` parsed by their own children (§4.7, §4.10) and reached only because the pass read the whole document-order tail; exit 1 |
| PARSE/print-settings | §4.10's carrier in its three states: one sheet stating every carried attribute of all six print elements (plus the six FS-03 ignores silently), one stating the elements and almost none of their attributes, one stating no print markup at all | every attribute round-trips verbatim, units and all; every omitted attribute is **null** so FS-03 can apply its own default; `<pageSetUpPr/>` without the attribute is `false` while a sheet with no print markup carries no `PrintSettings`; **no warning and no occurrence** for the ignored six; exit 0 |
| STY/xf-apply-flags | 6 groups × own-value present/absent × apply* absent / 0 / 1, plus a loud `builtinId="0"` *Normal* and an out-of-range `@xfId` | present → the cellXf's own value regardless of the flag; absent → the **schema default**, never the named style; W2007 on out-of-range `@xfId` with no formatting change (OPEN-1) |
| STY/fill-color-defaults | 8 patternTypes × both / fgOnly / bgOnly / neither | omitted `fgColor` → `FF000000`, omitted `bgColor` → `FFFFFFFF`; `solid` with only `bgColor` renders **black**; `none` paints nothing (OPEN-7) |
| STY/theme-sysclr-no-lastclr | `a:sysClr` slots without `@lastClr`, with a disagreeing `@lastClr`, and with an out-of-enum `@val` | resolves via §6.7.2's pinned table; `@lastClr` ignored; out-of-enum `@val` → default + W2002 and still renders (deviation: Excel rejects the file); byte-identical across two runs (OPEN-6) |
| STY/rowcol-precedence | cell @s vs row customFormat vs col @style, plus the three cases the ladder's wording turns on: an explicit `s="0"`, a covering `col` span that states no `@style`, and a `customFormat` row with no `@s` of its own | §6.2 `s(cell)` order over nine cells; no W1030 (the order is the file's own); the selected index resolves to the same `CellFormat` instance every time (OPEN-28) |
| STY/numfmt-builtin-ids | cells with ids 0–49 + custom override of id 5 | the effective **code** each id resolves to, against FS-02 §16: ids 23–26 → `General` + W2103; 27–36 → `m/d/yyyy` East-Asian fallback + W2103; 41–44 → `General` + W2103 with **no code string asserted** (FS-02 OPEN-12); 37–40 → §16's printed codes, 37 and 38 carrying the literal space before `;` and 39 and 40 not; 47 = `mmss.0`; custom override wins; no W2001. Eighteen W2103 warnings, one `approximated` occurrence of `F-NUM-builtin`, exit 1. What those codes render each cell **as** is FS-02's `NUM/builtins` |
| STY/indexed-palette | all 66 indices + indexedColors override | resolved sRGB matches §6.7.1 tables |
| STY/theme-tints | accent1–6 at tint ±0.25, ±0.5; dk/lt swap | exact sRGB per §6.7.2 algorithm; theme 0 → lt1 |
| STY/pattern-fills-all | all 19 patternTypes | blend colours per coverage table; W2003 count = 17 |
| STY/gradient-m1 | linear + path gradients | midpoint solid; W2004; status approximated |
| STY/fonts-theme-scheme | §6.4 whole: major/minor scheme fonts against a theme whose east-asian and complex-script faces are tripwires, plus every child the section parses — all five `u` values and `u` present without `@val`, the three toggles on/off, the three `vertAlign` values, `family`/`charset`, and four rungs of §6.7's colour ladder | the `scheme` **replaces** the typeface with the theme's **latin** face, over a competing `name` on the same font; no record holds the `a:ea`/`a:cs` face; exactly five W2010 (`scheme`, `b`, `u`, `vertAlign`, `sz`), no other code, exit 1; 28 `rendered` `F-STY-fonts` occurrences and no `approximated` one |
| STY/borders-all-styles | §6.6 whole: all 14 `ST_BorderStyle` values on all five sides, the diagonal flags, and the sides `CT_Border` declares that §6.6 does not name | every token maps and every side keeps its own `(style, rgba)` — one colour per (style, side), so a swapped or shared side is caught; `vertical`/`horizontal` are not read; a `none` side still carries its colour; exactly two W2010 (`border/@diagonalUp`, `border/left/@style`), exit 1. Print widths and dash arrays are **not** claimed — OPEN-11 |
| STY/alignment-model | §6.8 whole: all eight `@horizontal` and five `@vertical` values, both flags, `@indent`, all three `@readingOrder` values, and `@textRotation` 0/45/90/91/135/180/255 | every enum round-trips; 91–180 map to negative angles (135 → −45°) and 255 is stacked with no angle; an `xf` with no `alignment` child takes §6.2's schema default; seven W2010 — the two enums, `wrapText="TRUE"`, `indent="-1"`, `readingOrder="3"`, `textRotation` 181 and 254 — each dropping only its own attribute, exit 1 |
| STY/dxf-records | §6.2's dxf tail: the five properties plus `protection`, the font facets and border edges FS-04 §6 claims one at a time, §6.7's ladder from inside a dxf, and a second workbook holding the three shapes `CT_Dxf`/`CT_NumFmt` forbid | per-property overlay records parsed — a property the dxf does not state is `null`, `<b val="0"/>` is a claim and an absent `b` is not; a dxf's `numFmt`/`font`/`fill`/`border` never reach the tables that share their names; W2010 and W2002 once each, the W2002 naming `dxfs/dxf[n]/...`; no W2003 for a dxf's non-solid pattern (FS-04 §6 owns what it paints) |
| IMG/raster-transcode | §2.1's raster half: one media part per format the codec normalises — a 2 × 2 BMP (bottom-up 24-bit), GIF89a (2-colour palette) and TIFF (8-bit greyscale strip) — each anchored by a `oneCellAnchor` picture through `xl/drawings/drawing1.xml` | the sheet reaches its drawing and the drawing all three media parts, every one `Recorded` and resolved through the drawing's own `r:embed` id, not by name; each part's declared content type matches its extension; each committed part still starts with its format signature; a faithful read reports **nothing** (exit 0). **No W4101 and no `F-IMG-transcode` occurrence** — the codec is M1S and unwritten, and the silence is pinned so landing it reds the fixture on purpose |
| IMG/vector-metafile | §2.1's vector half: a complete-but-empty EMF (`EMR_HEADER` + `EMR_EOF`, `nHandles` 1 — GDI+ refuses 0) and placeable WMF (Aldus key + `METAHEADER` + `META_EOF`, checksum computed), each anchored the same way | as above over two parts, plus `ENHMETA_SIGNATURE` at offset 40. **No W4102 and no `F-IMG-metafile` occurrence** — so the package exits 0 today where §2.1 owes W4102 × 2, `unsupported`, and exit 2 |

## Traceability

Formal URS ids are cross-referenced in `spec/traceability.csv`; textual anchors from the signed URS engine scope:

| URS commitment (M1 unless noted) | FS-01 coverage |
|---|---|
| Cell styles: fonts, fills, borders, alignment, rotation | §6.2, §6.4–§6.8 |
| Merged cells | §4.7 |
| Rich-text runs | §5 |
| Number/date format engine — id plumbing and date systems (engine itself = FS-02) | §4.4, §6.3 |
| Conditional formatting from cached values — dxf + CfRule parsing (semantics in CF module) | §3, §6.2 |
| Hidden rows/cols — model flags (layout consumes) | §4.1 Row/ColumnSpan |
| Theme colours | §6.7.2 |
| Cached-value rendering only | §4.5 |
| Hostile-file limits | §1.1–§1.4 |
| Deterministic output mode | §7 |
| M4: hyperlinks, images/embedded, optional recalculation (adapter fed by CellFormula) | §4.8, §4.9, §4.5 |
| M5: CJK/RTL groundwork (readingOrder, rightToLeft, phonetic detection) | §3, §4.9, §6.8 |
| OUT: macros, .xls, .xlsb, external refresh | §1.1, §2.2 |

## Open decisions

| # | question | discovery task |
|---|---|---|
| OPEN-1 | ~~Exact xf apply-flag semantics (attribute present + apply absent/0/1 × 6 groups).~~ **Resolved** (Excel 16.0.20228.20190): the cellXf alone decides; absent attributes fall back to the schema default, **not** to `cellStyleXfs[@xfId]`; `@xfId` is a style-membership back-pointer and the six `apply*` flags have no rendering effect. This **reversed** the previously-documented rule (`apply*="0"` was said to force inheritance — it does not). §6.2 rewritten; W2007's message corrected. | Done — 36-cell matrix + loud-*Normal* variant, two independent read-out paths. Evidence `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §3; probes `spec/fixtures/STY/xf-apply-flags/`. Re-run on the pinned rig when FS-13 §2 exists to confirm build-stability. |
| OPEN-2 | Canonical 8×8 bitmaps for the 17 non-trivial patternTypes. **Now also blocking M1:** the OPEN-7 probe measured `c` for six of them and four disagree with §6.5's table (`gray125` 0.0625 not 0.125, `lightGray` 0.125 not 0.25, `mediumGray` 0.25 not 0.5, `darkGrid` 0.5 not 0.75), so the M1 blend column is not shippable as written. | No rasterisation needed — Excel emits each pattern as an 8×8 `DeviceRGB` image XObject in the PDF, so the tiles decode exactly; the method and 6 measured tiles are in `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §5. Extend to all 19, commit as constants + golden fixture, and correct §6.5's `c` column in the same PR. |
| OPEN-3 | DrawingML tint/shade gamma: fixed 2.2 vs piecewise sRGB curve. | Render themed chart fills in Excel, sample PDF colours, compare both formulas, pick the one within ΔE < 1. |
| OPEN-4 | Built-in numFmt ids 23–36 and locale variants of 5–8/14/22/37–44 (joint with FS-02). | Save fixtures under en-US, de-DE, ja-JP Excel; harvest effective codes from rendered output; encode FS-02 locale overlay table. |
| OPEN-5 | ~~Duplicate ZIP entry: first or last occurrence?~~ Resolved: duplicate part names are rejected outright by FS-12 §3.1 (W8006, exit 3) — no Excel-behaviour discovery needed. | — |
| OPEN-6 | ~~`a:sysClr` without `@lastClr`: confirm windowText/window fallbacks.~~ **Resolved** (Excel 16.0.20228.20190): `@val` decides and `@lastClr` is **ignored** even when present and disagreeing — the previously-documented precedence was inverted. `windowText`→`000000` and `window`→`FFFFFF` were confirmed, but "other names → `000000`" was wrong: all 14 probed names resolve to the host Windows system colour. §6.7.2 now pins them as constants (determinism, FS-00 §3 R4) and states the deviation for out-of-enum `@val`, which Excel rejects the file over. | Done. Evidence `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §4; probes `spec/fixtures/STY/theme-sysclr-no-lastclr/`. **Residual:** pinned values are the Windows 11 light-theme palette; the FS-13 rig must pin its Windows theme or `sysClr` baselines will not reproduce (filed against FS-13). |
| OPEN-7 | ~~Default fg/bg colours when omitted, per patternType (notably solid with only bgColor present).~~ **Resolved, confirming §6.5 as written** (Excel 16.0.20228.20190): omitted `fgColor` = opaque black `FF000000`, omitted `bgColor` = opaque white `FFFFFFFF`, uniform across all 8 probed patternTypes. `solid` with only a `bgColor` prints **black** — `bgColor` is never substituted. §6.5 gains the explicit case table; no rule changed. | Done — measured as pixels from the oracle PDF's 8×8 tiles, 8 patternTypes × 4 omission variants. Evidence `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §5; probe `spec/fixtures/STY/fill-color-defaults/input.xlsx`. Note Excel's object model reports white for solid-without-fg while its print paints black; the print governs. |
| OPEN-8 | Table (listObject) style banding: confirm M4 commitment or move to M5/OUT. | Measure listObject frequency in the acquisition corpus; product decision recorded in features.yaml; until then status stays unsupported. |
| OPEN-9 | ~~Out-of-order rows/cells: tolerate silently (current rule) or warn.~~ **Decided: tolerate and warn — new W1030.** Excel 16.0.20228.20190 **refuses to open** a workbook with out-of-order `row/@r` or out-of-order `c/@r` (each isolated against an identical ordered baseline), while accepting every implicit-`@r` shape. Such a file can never hold a corpus slot either — FS-13 §1.5 admits a file only after an oracle PDF is exported, which needs Excel to open it — so OPEN-9's own "if zero occurrences, add a warn code" branch is the one reached. §3 rewritten; W1030 added; omitted `@r` explicitly never warns. | **Frequency scan run 2026-10-07 and it confirms the decision: 0 out-of-order rows and 0 out-of-order cells in 6 735 596 `row` and 76 377 365 `c` elements**, over 7 434 workbooks / 25 551 sheets from two populations — the Apache POI `test-data/spreadsheet` subset in full and a 100 000-file slice of the FUSE web crawl (Barik et al., 2015). Omitted `@r` is by contrast real and must stay silent: 236 rows across 3 files and 14 719 cells across 6. Counters and method in `docs/internal/zoo-sweep/`, produced by `tools/zoo-sweep`; run record an internal design note. Earlier evidence `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §6; fixtures `spec/fixtures/PARSE/sheetdata-unordered/`. **Still owed:** those are parser-stress populations, not the FS-13 acquisition corpus — they say what producers write, not what an intake path admits, so re-run once that corpus exists; revisit if intake is ever relaxed to admit files Excel refuses. |
| OPEN-10 | Negative serials / 1904 negative elapsed-time display (joint with FS-02). | Build 1904 workbook with negative durations; observe `[h]:mm` and date-format output; encode in FS-02 with FS-01 delivering raw doubles. |
| OPEN-11 | Border print widths and dash arrays for the 14 styles (owned by layout FS; fixture shared). | Print all 14 styles from Excel to PDF; measure stroke widths/dash patterns in PDF ops; encode table in the layout FS. |
| OPEN-12 | How should a **part-level or workbook-level** feature occurrence be located? FS-09 §2's location model is `(sheet, ref, objectId)` and requires one of them, but §2.3's strict-namespace refusal happens before any sheet name is known. §2.3's W1008 occurrence currently puts the OPC part name in `objectId`, whose FS-09 doc-comment says "drawing/chart part-relative id" — the only field that can carry a non-cell identifier. Every §2.2 detection (W1010–W1013, W1021, W1026) will hit the same question. Not an Excel-behaviour question. | Settle with the FS-09 owner before G1: either widen `objectId`'s documented meaning to "part or object identifier", or add a `part` field to the location schema (touches `schemas/compat-report.v1.schema.json`, `ReportLocation`, and the FS-09 §2 example). Until then the `objectId` spelling stands and is asserted by `OpcPartGraphTests.A_strict_workbook_is_W1008_unsupported_at_exit_2`. |
| OPEN-13 | Are relationship `Target` attributes matched **percent-decoded** against OPC part names? A `Target` is a URI reference, so a space is written `%20`; a ZIP entry name is not a URI and usually carries the literal character. §2 does not say which spelling wins, and no FS-01 fixture exercises a part name needing escaping. Current behaviour: the resolved target is matched literally, so a producer that percent-encodes a target Rendlio would otherwise find reports the part as absent — which is the FS's own missing-part path (recorded, or W1003 for a sheet), not a new behaviour. | Scan the acquisition corpus for relationship targets containing `%`; if any real producer escapes them, add the decoded-form fallback plus a `PARSE/percent-encoded-target` fixture and state the rule in §2. If none does, record the literal match as normative. |
| OPEN-14 | **W1009 fires on ordinary Excel output.** §2.1/§2.2 list no row for the OPC/Office housekeeping relationship types, so `extended-properties` (`docProps/app.xml`, present in the package rels of essentially every file Excel writes) is "unrecognised" and takes W1009 (warn) — as do `printerSettings`, `metadata/thumbnail`, `sheetMetadata`, `volatileDependencies`, `xmlMaps`, `queryTable`, `slicerCache`, `revisionHeaders`. A faithful conversion of an empty workbook therefore exits 1 with `Unknown part ignored: docProps/app.xml.` as its headline. The literal rule is implemented as written; §2.2's `calcChain` row ("none / ignored silently") shows the FS already contemplates a recognised-but-silent class these types would fit. | Measure the relationship types present in the acquisition corpus. Then either add the housekeeping types to §2.2 with warning "none" (the `calcChain` precedent) and give them a `PartRole` recorded silently, or state in §2.1 that W1009 on these parts is intended. Pinned meanwhile by `OpcPartGraphTests.An_ordinary_Excel_package_warns_W1009_for_its_housekeeping_parts`, which will need updating either way. |
| OPEN-15 | **§2.3 gives W1029 a severity but no compat status.** Skipping an `mc:AlternateContent` with no understood Choice and no Fallback discards content, which FS-00 §3 requires to be a `ReportBuilder` entry — so an occurrence is recorded, and its status has to be chosen. `skipped` is used: §2.3 makes W1029 *info*, FS-09 §2 reserves info for "no fidelity impact", and FS-01 §7 pairs no-visual-impact detections with `skipped` and "never escalate the exit code beyond 1". The alternative reading is `unsupported` (exit 2), on the grounds that dropped markup may well have printed. | Decide with the FS-09 owner, or from corpus evidence about what producers actually put in an unmatchable `mc:Choice`. If `unsupported` wins, `PARSE/mc-alternatecontent` flips from exit 1 to exit 2 and `AlternateContentTests` + `ParseFixtureTests` change with it. |
| OPEN-16 | **An `mc:Choice` carrying no `@Requires`.** ECMA-376 Part 3 makes the attribute mandatory, so this is schema-invalid markup on which §2.3's condition ("whose `@Requires` prefixes all map into that set") is vacuously true — which would make such a Choice win. The conservative reading is implemented instead: no `@Requires` does not win, and the `mc:Fallback` the format provides carries the content. Documented in `AlternateContent.RequiresAreUnderstood` and pinned by `AlternateContentTests.A_choice_without_requires_does_not_win`. | Scan the corpus for `mc:Choice` without `@Requires`. If no producer emits it, record the conservative reading as normative in §2.3; if any does, compare against the rendered output and encode whichever branch matches. |
| OPEN-17 | **How does a `sheet` entry become a `SheetKind`?** §4.1 declares all four kinds and §4.9 gives each its rendering rule, but §2.1's part table lists only the `worksheet` relationship type — so nothing states how a chartsheet, dialog sheet or Excel 4.0 macro sheet is recognised. Implemented: **the target part's declared content type**, with an unrecognised or absent type reading as `Worksheet` (the safe direction — a package declaring only its extension defaults still converts). Second consequence, left as the FS literally reads: because §2.1/§2.2 list no row for the `chartsheet`, `dialogsheet` or `xlMacrosheet` relationship types, a package holding one also takes **W1009** for it — the same shape as OPEN-14. | Confirm the four content types against the acquisition corpus (and the `xlMacrosheet` extension against a real `.xlsm` carrying a macro sheet), then add the three relationship types to §2.1/§2.2 with a `SheetKind` column and state the content-type rule in §4.1. Pinned meanwhile by `WorkbookFixtureTests.The_three_non_worksheet_relationship_types_are_W1009` and the `Kinds` theory in `WorkbookReaderTests`; fixture `spec/fixtures/PARSE/workbook-sheets/`. |
| OPEN-18 | **Three silences in §4.6's grammar.** (a) `unquoted-name` is undefined. Implemented: every character except the three the grammar itself spends (`!` ends the sheet part, `,` separates refs, `'` introduces the quoted form) — so a 3-D reference `Sheet1:Sheet3!$A$1` parses as a sheet name no sheet has, and whitespace around a separator lands inside the name. (b) §4.2 writes column letters as "A–Z"; implemented **uppercase only**, so `Sheet1!$a$1` is W1023 rather than silently read. (c) Whether *every* defined name is grammar-checked or only the print built-ins: "anything else → W1023" is implemented literally, so an ordinary `TaxRate = 0.19` warns "ignored for print" about a name that was never for print. | (a)+(b): scan the acquisition corpus for `definedName` texts with an unquoted sheet name, a lowercase column letter, or a 3-D reference, and encode whichever reading matches the rendered output. (c) is not an Excel question but a wording one — settle with the FS-01 owner whether W1023 is scoped to the print built-ins, the `calcChain` precedent of §2.2 being the alternative. Pinned by `DefinedNameGrammarTests` and `WorkbookFixtureTests`; fixture `spec/fixtures/PARSE/defined-names-print/`. |
| OPEN-19 | **No W1xxx code for an attribute value outside its declared set.** §6's W2010 ("Unknown enum value '{v}' on {attr}; default used.") is the module's only such code and its "when" column names style enums, but the same situation arises in `workbook.xml`: `sheet/@state` outside `ST_SheetState`, `workbookPr/@date1904` outside `xsd:boolean`'s case-sensitive lexical space, `definedName/@localSheetId` not an unsigned integer. Implemented: **W2010 with the attribute's schema default**. Silence was the alternative and is not available — `date1904="True"` read as `false` without a word would shift every date in the workbook by 1 462 days, and a hidden sheet read as visible would print a sheet the file does not show (FS-00 §10). | Decide with the FS-01 owner: either widen W2010's "when" column to "any attribute value outside its declared set" and drop the §6 scoping, or add a W1xxx row for the parse range and move these three call sites onto it. Not an Excel-behaviour question. Pinned by `WorkbookReaderTests.A_state_outside_the_enumeration_is_visible_and_W2010`, `A_date1904_outside_the_boolean_lexical_space_is_W2010_and_1900` and `A_localSheetId_outside_the_lexical_space_is_W2010_and_workbook_scoped`. |
| OPEN-20 | **A schema-invalid `sheets/sheet` or `definedNames/definedName` element — one with no `@name`, which the schema makes required.** §4.1 gives `Sheet.Name` no absent case and FS-01 states no rule for the markup, so a reading had to be chosen. Implemented: the element declares no sheet and is **dropped**, but its position in the `sheets` element is kept standing — `Sheet.Index` is the position in `workbook.xml`, which is what §4.6's `@localSheetId` addresses, so renumbering from the surviving entries would move every later sheet up one and silently re-bind the sheet-scoped `Print_Area`/`Print_Titles` after it. `WorkbookModel.Sheets` is therefore ascending but not necessarily consecutive on this path, and a consumer matches on `Sheet.Index` rather than on a list position. The drop is **not** silent: the element's `r:id` may address a renderable worksheet part, so §7's status policy makes it an `unsupported` occurrence of `F-PARSE-workbook` (exit 2) located by `sheets/sheet[n]`; FS-01 offers no warning code for schema-invalid markup, so the occurrence is the whole entry. A nameless `definedName` is dropped with no occurrence — nothing addresses a name that has none (§4.6's built-ins are matched by spelling), nothing indexes defined names, and no rendering changes. | Not an Excel-behaviour question in the first instance — the FS simply has no row for it. Settle the reading with the FS-01 owner and state it in §4.1: either the position-preserving drop implemented here, or a fault (`W1004`, exit 3) on the grounds that a `sheets` element the schema rejects makes the part unreadable, which FS-00 §10 argues against ("the engine renders what it can"). If the corpus ever yields a real file with such an element, check what its own `@localSheetId` values counted. Pinned by `WorkbookReaderTests.A_nameless_sheet_element_is_dropped_and_reported`, `A_dropped_sheet_leaves_its_position_standing` and `A_print_name_after_a_dropped_sheet_still_binds_to_the_sheet_it_names`. |
| OPEN-21 | **The colour-attribute values §6.7's ladder has no row for.** Seven, all reached by markup a producer can write and none of them stated: (a) `@theme` outside §6.7.2's 0–11 table, or not an unsigned integer at all; (b) `@indexed` that is not an unsigned integer — §6.7.1 covers an *integer* outside 0–65 (W2005) but not a value that is no index; (c) `@tint` outside §6.7.2's declared [−1, 1], or outside `xsd:double`; (d) `@auto` outside `xsd:boolean`'s case-sensitive lexical space; (e) a theme-referencing colour in a workbook whose theme part is absent or whose theme declares nothing usable for the slot — §6.7 rule 5 gives the *colour* but §6.7 assigns no *code*; (f) an `a:clrScheme` slot whose colour is a form §6.7.2 does not name (`a:scrgbClr`, `a:hslClr`, `a:prstClr`, `a:schemeClr`), a slot whose `a:srgbClr/@val` is not six hex digits, or a DrawingML child transform nested inside a slot's colour; (g) an `indexedColors` list longer than the 64-entry palette. Implemented: (a), (b), (e) and a malformed `a:srgbClr/@val` take **W2002** and §6.7's context default — the colour named nothing, which is exactly W2002's sentence; (c) and (d) take **W2010** and the attribute's schema default (tint 0, auto false), OPEN-19's established reading, because the *colour* still resolves and only the modifier did not; (f) leaves the slot unset with no warning of its own, so the colour that references it reports its own W2002; (g) drops the entries past index 63, because 64/65 are system colours rather than palette entries. None of this is an Excel-behaviour guess — each is a code choice inside a documented fallback. | Not an Excel-behaviour question in the first instance: settle the codes with the FS-01 owner and state them in §6.7. If a corpus ever exists, scan it for each of the seven shapes — (f) and (g) are the two a real producer might plausibly emit, and if either turns out common, give it a rule in §6.7.2/§6.7.1 rather than a fallback. Pinned by `ColorResolverTests`, `ColorReaderTests.Every_deviation_reaches_the_code_FS_01_assigns_it`, `ThemeReaderTests` and `IndexedPaletteTests.An_override_longer_than_the_table_drops_its_extra_entries`; fixtures `spec/fixtures/STY/theme-tints/` and `spec/fixtures/STY/indexed-palette/`. |
| OPEN-22 | **§3 and §4.1 conflict: §3 requires the sheet→drawing association to be recorded and §4.1 has nowhere to hold it.** §3's document-order list ends "`drawing`/`legacyDrawing` (r:id recorded)", but the §4.1 `Sheet` sketch declares no member for either and `SheetDetections` carries only comments / validations / tables / embedded / phonetic. **Half resolved:** `sheetPr/pageSetUpPr/@fitToPage` was the same gap — §3 "stores it for the print module", whose `PrintSettings?` member §4.1 declared and no front had landed — and it is now `PrintSettings.FitToPage`, stated in §4.10, which is the first branch of the fix below. The drawing half stands. Implemented: both `r:id`s and the `GraphPart` each resolves to are carried on the worksheet reader's **internal** per-sheet result (`WorksheetContent`) and on no public type. A public `Sheet` member would fix the shape before its consumers — FS-03 §14 (drawing anchors) and FS-05 (charts, M1S) — have said what they need, and a public member is forever; an FS-internal conflict is filed, not resolved by invention. Nothing is lost meanwhile: the facts are recorded, just not published. | Not an Excel-behaviour question — the FS contradicts itself. Settle the remaining (drawing) placement with the FS-03 and FS-05 owners before M1S: either give §4.1's `Sheet` a `DrawingRefs` record alongside `Detections` and state it there — as `PrintSettings?` absorbing `@fitToPage` already did — or state in §3 that the association is **not** modelled and the drawing/chart readers re-derive it from the part graph, in which case §3's "r:id recorded" should say where. Pinned meanwhile by `WorksheetStreamFixtureTests.The_drawing_and_legacy_drawing_relationships_are_recorded` and `Recording_the_legacy_drawing_raises_exactly_one_W1013`; the closed half by `The_fit_to_page_flag_reaches_the_print_carrier` and `PrintSettingsFixtureTests`; fixtures `spec/fixtures/PARSE/worksheet-stream/`, `spec/fixtures/PARSE/print-settings/`. |
| OPEN-23 | **Six silences in §3's row/cell and element-placement markup.** Each needed a reading, and each reading is reported rather than silent. (a) §4.2 makes a reference "outside these limits" a W1016 skip, but says nothing about a `c/@r` that is not a well-formed A1 token at all (`1A`, `AAAA1`). Implemented: the same W1016 skip — it names no cell either, and W1016 is the module's only code for a cell that could not be placed, though its wording says "outside sheet limits". (b) §4.2's ranges are stated for a *cell reference*, not for `row/@r`. Implemented: a `row/@r` outside `1..1 048 576` skips the whole row with one W1016 quoting the row's own value, because no cell in it can be addressed. (c) A `c/@r` whose row component disagrees with the containing `row` element. Implemented: the `row` element decides — it is what `Row.Index1` is and what §3's nesting addresses — and only the column is taken from `@r`; the alternative would move data into a row the file never opened. (d) Two `row` elements with the same `@r`, and two `c` elements in the same column. §3's out-of-order rule is "*lower* than a preceding row's", so equal is not that case and raises no W1030. Implemented: the two rows **merge** (the oracle probe recorded Excel accepting such a file and merging the elements' cells) with the first element's height/style standing, and for duplicate cells the later element wins — §4.1 makes a row's cells ascending, so one of the two has to go. Which row's properties win, and which duplicate cell, are not measured — so **every superseded declaration that actually loses something is a report entry**: an `approximated` occurrence of `F-PARSE-worksheet` located at the cell that lost a value, a format or a formula (`A1`), or at the whole-row range whose height/style/outline declarations were not applied (`5:5`), and a sheet that had one does not then claim `rendered`. The merge *itself* is not reported: two `<row r="1">` elements carrying nothing but cells in different columns — the probe's own canonical shape — render every value where its `@r` names, so §7's "rendered inexactly" does not apply and the run stays at exit 0. A cell superseded while blank, unformatted and formula-less is a placeholder and likewise reports nothing. What is refused is a *silent* loss, not a structural normalisation that loses nothing. (e) A `cols/col` whose `@min`/`@max` are absent, malformed, inverted, or outside `1..16 384`. Implemented: the span is dropped and recorded as a `skipped` occurrence — clamping would silently widen or narrow a width the file states. (f) **An element §3 names, written where §3 does not place it** — a `sheetData` inside `sheetPr`, a `col` inside `sheetViews`, a `pageSetUpPr` inside `cols`. §3's list is a list of the `worksheet` element's own children and SpreadsheetML puts each name at exactly one place, so the reading implemented is the schema's: each of §3's names is claimed only as a child of `worksheet`, and the three grandchildren §3 reads (`pageSetUpPr`, `sheetView`, `col`) only inside the one element each belongs to. Anything else is **consumed whole and ignored**, which is §2.3's own answer for markup this module does not read ("ignoring unknown attributes/elements … without warning"). Deliberately *not* reported: the alternative would have to fire on a producer's own extension elements too, which §2.3 says to pass over silently, and no line can be drawn between the two without a rule the FS does not state. What the reading refuses is the opposite failure — taking such markup at face value, which would let a file put rows, column spans, format defaults, the print flag and a drawing relationship into a sheet it never placed them in, and would hand it a second door into the used-range extent that §3's "`dimension` ignored" exists to shut. **§2.3 content counts as “elsewhere” too:** an element in a namespace this module does not read is consumed whole, because §2.3's "ignoring unknown attributes/elements in listed namespaces without warning" is not satisfied by stepping over an element and then reading its children — a `col` or a `sheetView` written one level inside an `mc:Ignorable` wrapper is placed no more legitimately than one written inside `sheetViews`, and `cols` followed by a producer-extension element is an ordinary file layout rather than a hostile one. | (a)+(b)+(c)+(e) are wording questions for the FS-01 owner, not Excel-behaviour ones: either widen W1016's "when" column to "a cell or row reference that names no addressable cell" and its message with it, or add a W1xxx row for unreadable row/column geometry. (f) is settled by the schema rather than by Excel, so what a corpus scan would add is only whether any real producer misplaces one of §3's names — if one does, the question becomes whether ignoring it should be reported after all. (d)'s row half is probe-backed (the unpublished oracle-probe record FS-01-open-1-6-7-9 §6, "two `<row r="1">` elements → opens; the two elements' cells merge"); its unmeasured halves — whose row properties survive a merge, and which of two same-column cells wins — need one probe each on the pinned rig, and neither can hold a corpus slot unless Excel opens the file. Pinned meanwhile by `WorksheetReaderTests.A_reference_that_names_no_cell_is_skipped_with_W1016`, `A_row_outside_the_grid_is_skipped_with_W1016`, `Two_row_elements_with_the_same_index_merge_without_W1030`, `Two_cells_in_one_column_keep_the_later_one`, `A_merge_that_leaves_cells_unordered_is_still_normalised`, `A_col_span_outside_the_grid_is_dropped_and_reported` and `A_col_without_min_and_max_is_dropped`. |
| OPEN-24 | **The §5 readings §5 does not state.** Six, all reached by markup a producer can write and none of them given a rule: (a) `rPr/sz/@val` that is not a positive finite `xsd:double`; (b) `rPr/vertAlign` and `rPr/scheme` carrying **no** `@val` at all, where the schema makes the attribute required and gives it no default; (c) an unknown `rPr/vertAlign/@val` or `rPr/scheme/@val` — §5 states the rule for `u` only, and §6.8 states "attribute dropped + W2010" for the *alignment* enums; (d) a `scheme` value in a workbook whose theme is absent or declares no latin face for the slot, where §6.4 says the scheme "replaces the typeface" and there is nothing to replace it with; (e) a legacy run property (`outline`/`shadow`/`condense`/`extend`) whose `@val` switches it **off**, which §5's "occurrences that carry them" does not resolve; (f) an all-whitespace `t` **outside** an `xml:space="preserve"` scope, where §5 states only the preserve case. Implemented: (a) and (c) take **W2010** and drop the attribute, so the run inherits — dropping rather than defaulting because neither `baseline` nor a font size is the *absence* of the property, and either would override a value inherited from the cell font, which is more than the file said; (b) is silent, because an element that states nothing approximates nothing and the run inheriting is exactly what the file asked for; (d) leaves the run's own `rFont` standing and still records the `FontScheme`, so reporting and the text module's fallback both know a theme face was asked for; (e) neither reports W2009 nor demotes the occurrence to `approximated`, because a property the file switched off is not one Rendlio is ignoring and saying otherwise would put a false sentence in the compat report (FS-09); (f) keeps the reader's own distinction — `XmlReader` reports such a node as `Whitespace` inside no preserve scope and as `SignificantWhitespace` inside one, and only the second is kept, which makes "`xml:space` is honoured" a property of the reader rather than a check at each call site. Text that is not entirely whitespace is unaffected either way. None of this is an Excel-behaviour guess — each is a code choice inside a documented fallback, and (b)–(f) change no rendering that the file unambiguously specified. | Not an Excel-behaviour question in the first instance: settle (b), (c) and (e) with the FS-01 owner and state them in §5, and fold (c) into OPEN-19's general reading if that row is widened. (a), (d) and (f) do want a probe if a corpus ever exists: export a workbook whose run carries `sz="0"`, one whose `scheme` names a face its theme omits, and one whose `t` holds only spaces without `xml:space`, and compare the rendered widths — (f) is the one a real producer might plausibly emit. Pinned by `RichTextReaderTests` (one test per lettered case) and `XStringEscapesTests`; fixture `spec/fixtures/PARSE/rich-text-escapes/`. |
| OPEN-25 | **Two detect-only outcomes state a status but name no feature id.** (a) §2.2's comments row (`comments`, `threadedComment`, `vmlDrawing`) carries the compat status `skipped`, and FS-01's registry table holds no comments feature — §4.9 names exactly one, FS-03's `F-LAY-comments-print` ("printed cell comments", M6). Implemented: the detection is recorded under that id with status `skipped`, so one construct stays on one id rather than acquiring a second for the same thing; the two readings are told apart by status, `skipped` here (nothing is printed, and Excel's own `cellComments=none` default prints nothing either) against `unsupported` in FS-03 when `pageSetup/@cellComments` asks for printing a milestone cannot do. (b) §4.9's protection bullet gives W1027 a severity but no status, and no protection feature is registered either. Implemented: **the info warning is the whole record — no occurrence.** §7's list of detections that take `skipped` is a status *policy* and not a list of things that owe an occurrence, which §2.2 settles by putting `calcChain` in that same §7 list while giving it no warning and no status at all. Protection changes nothing about what prints, so there is no deviation for an occurrence to describe. Discovery task: none needed for (b) — it is a documentation gap, not an Excel-behaviour question; (a) wants a product decision recorded in `spec/features.yaml` on whether FS-01's comment *detection* deserves an id of its own, taken together with OPEN-8's table decision. Pinned meanwhile by `DetectOnlyPartsTests.Each_row_of_the_part_table_warns_and_records_its_status` and `DetectOnlyContentTests.Sheet_protection_is_an_info_warning_and_no_occurrence`. |
| OPEN-26 | **The three vocabularies §2.2 and §4.9 quote but never define.** (a) W1021's and W1026's `{name}`. The embedded object's own name and the table's `@displayName` both live *inside* a part §2.2 forbids following, so neither is available; implemented as the **OPC part name** — or, for a linked OLE object, the external target URI verbatim — which is the same reading OPEN-12 records for putting a part name in FS-09's `objectId`. (b) W1012's `{kind}`: implemented as `Data connections`, `Pivot cache`, `Custom XML`, one warning per kind present, because a second emission of a template with a hole would otherwise be a different sentence left unsaid. (c) W1024's `{kind}`, and the feature id for a dialog or macro sheet. §4.9 names `F-LAY-chartsheet` for chartsheets and names nothing for the other two; implemented as `F-PARSE-workbook`, the feature that produced the sheet list and already the id `WorkbookReader` uses for a `sheet` entry that yields nothing renderable (OPEN-20). Consequence worth stating: that pairs two rules on `(F-PARSE-workbook, unsupported)` and FS-09 §6 keeps only the first `detail` recorded — the locations still tell them apart, and a workbook that hits both is a schema-invalid one. The `{kind}` words are §4.1's own, lower-cased to sit in the sentence: `chartsheet`, `dialog sheet`, `macro sheet`. Discovery task: no Excel behaviour to probe — these are report-wording decisions to confirm with the first playground consumers at M3, alongside FS-09 OPEN-3. Pinned by `DetectOnlyPartsTests.The_embedded_object_warning_names_the_part`, `DetectOnlyPartsTests.A_detect_only_part_whose_payload_cannot_be_decompressed_is_still_only_detected`, `DetectOnlyFixtureTests.The_three_W1012_warnings_name_the_three_kinds` and `UnrenderedSheetsTests`. |
| OPEN-27 | **Three cases the §4.8/§4.9 text does not reach.** (a) **A `hyperlink/@ref` that names no rectangle.** §4.8 says only "`@ref` (range)", and two shapes miss it. A `@ref` that is *present* but is not an `ST_Ref` — a row range (`1:3`), a column range (`A:C`), a reference past the grid (`XFE1`), or markup that is no reference at all — leaves the hyperlink **dropped from the model with W1016**, the module's only code for a reference it cannot place and the same reading OPEN-23 (a) gives a malformed `c/@r`; it is quoted and located exactly as `WorksheetReader.ReadCell` raises that code, so a consumer cannot tell the two refusals apart by how the entry reads. Clamping was the alternative and would link cells the file never named. A `hyperlink` element carrying **no `@ref` at all** (or an empty one) is a different fact and takes a different reading: the schema requires the attribute, so this is schema-invalid markup that names no range, and W1016 cannot state it — its template quotes a reference and there is none, so emitting it produced the empty hole `Cell reference  outside sheet limits`. FS-01 offers no code for schema-invalid markup, so the `F-PARSE-hyperlinks` `skipped` occurrence, located on the sheet, is the whole report entry — the same reading OPEN-20 takes for a `sheets/sheet` element with no `@name`. In **both** shapes that occurrence stands, because the hyperlink *is* in the file and M1 renders nothing for it either way. (b) **A chartsheet outside the print selection**: §4.9 states only the selected case ("a chartsheet included in the print selection reports `unsupported`"). Implemented the same way as §4.9's stated dialog/macro rule — W1024 (its own "when" column names a dialog/macro sheet unconditionally, and "Sheet 'X' (kind) not rendered." is true of an unselected one too) with status `skipped`, so the exit code is not escalated by a sheet nobody asked for. (c) **A `hyperlink` whose destination cannot be resolved.** §4.8 says "`@r:id` → external target URI from the sheet's rels (`TargetMode="External"`)" and stops there; three shapes fall outside it — an `@r:id` the sheet's `.rels` does not declare, an `@r:id` that resolves to a relationship whose target is *inside* the package (no `TargetMode="External"`), and an element carrying neither `@r:id` nor `@location`, which the schema permits. Implemented uniformly: **`ExternalUri` is null and the hyperlink stands**, covering its range with whatever `@location` and `@tooltip` it has. Inventing a URI for a dangling or internal relationship would put a link in the model the file never wrote, and dropping the whole element would lose the range it does state. The consequence is worth naming: such a hyperlink is indistinguishable in the model from an internal link with no `@location`, so at M4 the PDF emitter will produce no annotation for it and the report will say only what it says for every other hyperlink — `F-PARSE-hyperlinks` `skipped`. No FS-01 code exists for a broken relationship reference and none is invented here. Discovery task: (a) needs one probe of what Excel does with a row-range `hyperlink/@ref` on the pinned rig; (b) is a product decision to confirm when FS-03 §4.3 lands the selection resolver; (c) needs a probe of whether Excel drops such a hyperlink, keeps it inert, or refuses the file, taken together with the M4 annotation front — if Excel refuses the file, this becomes a W1003-shaped refusal rather than a silent null. Pinned meanwhile by `DetectOnlyContentTests.A_hyperlink_ref_that_names_no_rectangle_is_dropped_and_warned`, `A_hyperlink_with_no_ref_at_all_is_the_occurrence_and_nothing_else`, `A_hyperlink_r_id_that_is_not_external_yields_no_uri`, `A_hyperlink_r_id_the_sheet_never_declared_yields_no_uri`, `A_hyperlink_naming_no_destination_at_all_still_covers_its_range` and `UnrenderedSheetsTests.Each_kind_reports_by_whether_it_was_selected`. |
| OPEN-28 | **Eight silences in §6.1–§6.3's style markup**, each of which needed a reading. (a) **A style index that addresses no `cellXfs` entry.** §6.2 gives `s(cell)` and then "effective format = `cellXfs[s]`", but states no rule and offers no warning code for an `s` past the table — W2006 and W2007 are scoped to the dxf and named-style tables. Implemented: `StyleTable.TryResolve` returns the schema-default format and **says so**, so the consumer that resolved the cell owns the report entry; no call site exists yet (FS-03 paint is the first), so nothing is reported today and nothing is silently substituted either. (b) **`c/@s="0"` written out, against a `customFormat` row.** §6.2's ladder is "cell.@s **if present**", but the schema's own default for `c/@s` is 0 — so the two carry the same value and only presence separates them, exactly the distinction §6.2 argues is *not* expressible for the four `xf` id groups. Implemented literally: `Cell.XfIndex` is nullable, an absent `@s` falls through to the row and an explicit `s="0"` does not. Whether Excel can tell them apart is **unmeasured**. (c) **A `colors/indexedColors/rgbColor/@rgb` that is not eight hex digits.** §6.7.1 states the override's positional rule but no malformed case; OPEN-21 covers the colour *ladder*, not a palette entry. Implemented: **W2002** — §6.7 rule 2's code for an `@rgb` that names nothing — and the entry keeps its *position* while taking §6.7.1's default for that index, because dropping it would shift every later entry onto the wrong index. (d) **A `cellStyles/cellStyle/@xfId` that addresses no `cellStyleXfs` record, or states none readable.** §6.2 names W2007 for the `cellXfs` `@xfId` only. Implemented, in two arms. An *out-of-range* value takes the same **W2007** — it is the same unresolved reference and the message's main clause fits — and, when the entry is the `builtinId="0"` *Normal*, §6.1's own "if absent" branch supplies the default font. Note the message's parenthetical ("no effect on formatting") is §6.2's scope: at this call site there is no effect on any *cell's* format, but the workbook default font FS-03 §2 measures MDW in does change. An **absent or malformed** value is the other arm: `NamedCellStyle.StyleXfId` is nullable and reads as "states no membership", taking §6.1's absent branch with no W2007 (a malformed value still takes W2010, OPEN-19). Reading it as the schema default 0 instead — the shape the four `xf` id attributes take — would let an unreadable value silently address `cellStyleXfs[0]` and pick its font; the same attribute name on an `xf` already reads as "states none", so the two now agree. (e) **Two `numFmts/numFmt` elements with the same `@numFmtId`.** §6.3 states no rule. Implemented: the later wins, the reading OPEN-23 (d) already took for two elements declaring the same thing. A `numFmt` with no `@formatCode` declares no code and is dropped, so its id then resolves through the built-in table or takes W2001. (f) **A `styles.xml` that declares no `cellXfs` at all** (absent or empty). §6.1 gives synthetic defaults to a *missing part*, not to a present one that states no cell format. Implemented: the same synthetic `xf` 0 — the alternative would make every cell in the workbook resolve through (a)'s arm and be reported as addressing nothing. (g) **Overlapping `cols/col` spans that both define `@style`.** §6.2 says "a `cols/col` span covering the column", singular. Implemented: the earliest in document order wins, and a covering span that defines no `@style` neither wins nor ends the search — §6.2's condition is that a covering span *defines* one. (h) **A `cellStyles/cellStyle` with no `@name`.** §6.1 reads `cellStyles` for the `builtinId="0"` entry and for reporting style usage. Implemented: the entry is **kept**, with `NamedCellStyle.Name` nullable. §6.1's rule keys on `@builtinId` and on nothing else, so a nameless entry does serve it — dropping `<cellStyle xfId="3" builtinId="0"/>` would send the rule down its "if absent" branch, take `cellStyleXfs[0]`'s font instead of record 3's, and change the MDW column metrics FS-03 §2 measures with no warning and no occurrence. That is the `sheet` side of the line OPEN-20 drew between a schema-invalid element that changes rendering and one that cannot. Whether `CT_CellStyle/@name` is in fact required is **not settled here**, and the reading deliberately does not depend on it: keeping the entry is correct either way, where dropping it is correct only if the attribute is required *and* a producer never omits it. | (b) is the only Excel-behaviour question, and it is a sharp one: one probe on the pinned rig — a `customFormat` row whose `@s` is loud, one cell writing `s="0"` and one writing nothing — settles it, and if Excel collapses the two then §6.2's "if present" should say so and `Cell.XfIndex` can go back to a plain `int`. (a) and (d) are wording questions for the FS-01 owner: either widen W2007's "when" column to "an xfId or style index that addresses no record" and soften its parenthetical, or add a W20xx row for a style index that names nothing — (a) needs one before FS-03 can report it at all. (c), (e), (f), (g) and (h) are code or tie-break choices inside documented fallbacks and want a sentence each in §6.1/§6.3/§6.7.1 rather than a probe; a corpus scan would only say whether any real producer emits them, and for (h) the ECMA-376 answer for `CT_CellStyle/@name` should be written into §6.1 whichever way it falls. Pinned meanwhile by `StyleTableTests` (a, b, d, g, h), `StyleTableReaderTests` (c, d, e, f, h) and `XfResolutionFixtureTests.The_style_index_of_a_cell_follows_section_6_2s_order`; fixtures `spec/fixtures/STY/rowcol-precedence/` and `spec/fixtures/STY/numfmt-builtin-ids/`. |
| OPEN-29 | **Eleven silences in §6.5's fill markup**, each of which needed a reading, and none of which is an Excel-behaviour guess — each is a code choice inside a documented fallback. (a) **A `@patternType` outside ST_PatternType's nineteen spellings.** Implemented: **W2010** and `none`, the value §6.5 gives an *absent* attribute — the section states no other default and a name the type does not contain names no pattern to infer one from, so this is OPEN-19's established reading applied to §6.5's own default. No `F-STY-fills-pattern` occurrence beyond that: nothing was approximated, because the file named no pattern to approximate. (b) **A `fill` with no child at all, and a `fill` carrying both a `patternFill` and a `gradientFill`.** The first reads as `patternType="none"` with no warning — an element present but empty equalling the default is the reading §6.2 already takes for `alignment` and `protection`. The second is markup `CT_Fill`'s choice forbids: the **first in document order** wins and the second is consumed whole, this project's convention for a slot the format admits exactly once (§6.1's *Normal*, §6.7.1's `indexedColors`). (c) **`gradientFill`'s `@degree`, `@left`, `@right`, `@top` and `@bottom` when absent or outside `xsd:double`.** §6.5 lists them and states no defaults. Implemented: **0** for all five — an absent inset is no inset and an absent `@degree` leaves the axis horizontal — with **W2010** for an unreadable value (OPEN-19). Nothing renders differently at M1 either way: the midpoint solid reads no geometry. (d) **A `@type` outside `linear`/`path`.** **W2010** and §6.5's stated `linear` default. (e) **A `stop` whose `@position` is absent, unreadable, or outside §6.5's `0..1`.** Implemented: the stop is **dropped**, in two arms, because the position is what places it and putting it at 0 or 0.5 would move a colour the file placed somewhere else. Present-but-unreadable *and* out-of-range both take **W2010** quoting the value — the module's only code for a value outside an attribute's declared set, and one rule for two shapes that fail the same way. An **absent** `@position` takes no warning of its own: W2010's template quotes the value and there is none, so emitting it would produce the empty hole OPEN-27 (a) refused for W1016, and the gradient's own `approximated` occurrence plus its W2004 are the whole report entry. (f) **A `gradientFill` with no usable stop, or with exactly one.** §6.5's "the two stops surrounding position 0.5" names neither. Implemented: no stops → the element **names no colour** and paints nothing (`Fill.M1Solid` is null), and one stop → that stop's colour wherever it sits. The occurrence still stands as `approximated` with a W2004 in both cases, because the file asked for a gradient and M1 renders none either way. (g) **The ordering of the `stop` children, two stops at one position, and every stop on one side of 0.5.** §6.5 declares no order, so reading the children positionally would make the midpoint depend on how a producer wrote them. Implemented: stops are taken in ascending `@position` with ties in document order (a stable sort); the upper stop is the **first at or above** 0.5 and the lower the **last strictly below** it, which makes a stop sitting exactly on 0.5 the answer outright and makes a zero denominator unreachable; and when every stop is on one side, the nearest end stop is the whole colour — the degenerate case of "the two stops surrounding 0.5" when only one of the two exists. The model still stores the stops in **document** order; the ordering is the midpoint rule's, not the parse's. (h) **A `stop` with no `color` child.** §6.7 rule 1's *text* default, opaque black — a stop's colour is a foreground rather than a fill background, the same reading §6.5 gives an omitted `fgColor` and the one FS-04 §1's CF colours already take. (i) **A second `fgColor`, `bgColor` or `stop/color` in an element whose schema declares one.** First wins; a second states nothing §6.5 defines. (j) **The rounding mode of the gradient interpolation.** §6.5 states "rounded half away from zero" for the *pattern* blend and only "sRGB linear interpolation" for the gradient, so the gradient's mode had to be chosen — and it is byte-visible, since a channel landing on an odd `x.5` differs from banker's rounding by one. Implemented: **the same half-away-from-zero**, on the grounds that two rounding modes for the same arithmetic in the same section would be the stranger answer. Falsifiable rather than assumed: `FillsTests.The_interpolation_rounds_half_away_from_zero_where_the_modes_disagree` pins three odd-`x.5` channels the two modes give different bytes for. (k) **What counts as an *occurrence* for W2003 and W2004 — the `fills` table slot, or the slot a declared format can select.** §6.5 says "every non-`none`/non-`solid` pattern occurrence" and never says what an occurrence is, and the difference is not academic: **Excel writes a bare, unreferenced `<patternFill patternType="gray125"/>` at `fillId` 1 into every workbook it authors** — 15 of the 16 workbooks under `spec/fixtures` carry exactly that — and §6.5 approximates `gray125`. Reporting per slot therefore puts an `approximated` occurrence, a W2003 and `ReportStatus.Warnings` (**exit 1**) on every faithful conversion of a real workbook. Implemented: **a fill reports only when some `cellXfs` or `cellStyleXfs` entry names its slot.** FS-00 §3 asks that every *deviation from faithful rendering* be recorded, and a slot nothing can select renders nothing, so there is no deviation to record; a part declaring no `cellXfs` still counts §6.1's synthetic `xf` 0's fill 0. Two things this reading deliberately does **not** do. It does not narrow further to `cellXfs` alone, even though §6.2's "`cellStyleXfs` has no bearing on cell rendering at all" argues it should — over-reporting a slot the file did name is the safer half to be wrong about, and no fixture distinguishes the two (`FillReaderTests.A_cellStyleXfs_reference_is_enough_to_make_a_fill_selectable` is what makes the choice visible). And it does not reach the remaining over-report — a fill some `xf` names that no *cell* resolves to — because that needs the worksheet and is therefore the paint site's to decide, which is the shape OPEN-28 (a) already takes for a style index that addresses nothing. Colour resolution is unaffected either way: §6.7's opening sentence is unconditional, so an unselectable fill's `color` elements still resolve and still raise their own W2002/W2010 — what is suppressed is only the claim about how the fill is *painted*, which is the claim that would be false. One consequence worth stating: a `solid` fill's `bgColor` is still resolved through §6.7 and still kept on the record even though §6.5 ignores it when painting, because §6.7's opening sentence is unconditional ("every `color` element … resolves at model build to opaque sRGB") — so a malformed or themed `bgColor` is reported wherever it is written, and the model records what the file said rather than what §6.5 then paints. | Not Excel-behaviour questions in the first instance — §6.5 simply has no row for any of them, so what is wanted is a sentence each in §6.5 confirming or replacing the readings above, agreed with the FS-01 owner. Three do want a probe if a corpus or oracle slot ever frees up, and all three are shapes a real producer might plausibly emit: (e)'s out-of-range position (does Excel clamp, drop, or refuse the file?), (f)'s stop-less `gradientFill`, and (g)'s duplicate positions. (a), (b), (c), (d), (h) and (i) are settled by the schema and by this module's own conventions, and a corpus scan would only say whether any producer writes them. **(j) and (k) are the two that most want the owner's pen rather than a probe.** (j) is a one-line addition to §6.5's gradient sentence — say whether the interpolation rounds the way the blend does. (k) decides what a published warning count means and therefore what exit code a faithful conversion gets, so it belongs in §6.5's own text and not only here; state either the selectable-slot rule implemented above or per-slot reporting, and if per-slot, say what is to be done about the `gray125` every Excel workbook carries. The fixture row for `STY/pattern-fills-all` ("W2003 count = 17") holds under both readings, which is why the section could go this long without the question being asked. Pinned meanwhile by `FillReaderTests` (one test per lettered case), `FillsTests` (the arithmetic halves of (f) and (g)) and `FillFixtureTests`; fixtures `spec/fixtures/STY/pattern-fills-all/` and `spec/fixtures/STY/gradient-m1/`, whose READMEs tabulate every expected byte. |
| OPEN-30 | **The §4.3 readings §4.3 does not state.** Six, all reached by markup a producer can write and none of them given a rule. **`c/@ph` is not among them** — §4.3 routes that attribute to §4.9's detect-only channel and the classification is settled (flag on a rendered cell ⇒ displayed ⇒ W1025 at warn + `unsupported`, exit 2), so this row carries no phonetic question. (a) `t="b"` with a `v` outside the `{0,1}` the table declares — `true`, `2`, the empty string. Implemented: **W2010 and `false`**, the same answer OPEN-19 records for an attribute value outside its declared set, extended to this element's text; `false` is the value `0` names. (b) `t="d"` with a `v` that is not an ISO 8601 date-time **at all** (`01/01/2026`, `today`). §4.3 names two failure branches for this row — before the epoch, and carrying a UTC offset — and gives both `Text(raw)` + W1022; implemented: the third joins them, because it is the same loss and the table offers no other code. W1022's wording ("outside date-system range") is then a slight stretch for a value that is not a date. (c) `t="s"` with a `v` that is not a non-negative integer (`abc`, `-1`, `1.5`). Implemented: the same `Blank` + **W1017** as an index past the end of the table — it addresses nothing either, and the message quotes the raw text. (d) `@t` outside `ST_CellType`. The table has seven rows and no otherwise-clause; implemented: **W2010** naming `c/@t`, then the table's own failure shape — the cell's `v` renders as literal text, or `Blank` when it has none. (e) ~~**An unknown error literal's text has nowhere to live.**~~ **Settled** (2026-10-08, FS-01 and FS-02 owners — a model question, not an Excel-behaviour one): **§4.1's `CellValue.Error` takes the literal.** The row asked which of three: the model gains the text, §4.3 drops "rendered as the literal text" for `Unknown`, or an unknown literal becomes `Text`. The second and third are now unavailable — **FS-02 §13** ("kind `Unknown` renders the source text preserved by FS-01"), `ExcelError.Unknown`'s engine contract, and `NUM/bool-error` `A19`/`A20` all pin preservation as shipped normative text, and reading an unknown literal as `Text` would additionally lose the cell's Error alignment class (§13: "Class Error (centred)") and its `t="e"` provenance. So `Error` declares `string? Literal`, non-null **iff** the kind is `Unknown`, and the reader threads the `v` text into it: §4.3's "rendered as the literal text" and §13's "the source text preserved by FS-01" now describe **one composition a caller can build**, which before this was impossible — a faithful integrator had nothing to hand `CellValue.ForError(ExcelError.Unknown, text)` and got an exception blaming it for dropping a datum FS-01 never published. The occurrence **stays `approximated`** rather than becoming `rendered`, and §4.3's row now says so: the characters print, but `NUM/bool-error`'s probe records Excel 16.0.20326 *refusing to load* a `t="e"` cell whose literal is outside the fourteen, so nothing measures what it would display and claiming faithfulness would be the guess FS-00 §3 forbids. No change to the engine side — `CellValue.Text` was already §13's carrier and `ErrorText`'s throw for a null one is already the right contract. (f) An `is` element on a cell whose `@t` is **not** `inlineStr`. §4.3 binds `is` to that one row; implemented: the element is consumed and not read, so its text neither renders nor adds an `F-PARSE-inline-strings` occurrence for a string nothing displays. | (a)–(d), (f): scan the acquisition corpus for each shape and encode whichever reading matches the rendered output; each is one fixture cell in `spec/fixtures/PARSE/cell-types-all` already, so a settled rule changes an assertion rather than the fixture. (e) **Done** — §4.1's sketch and its member paragraph declare `Literal` and state the invariant, §4.3's row states the carrier **and** the status, and `TypedCellValueReader.ErrorLiteral` fills it. Pinned by `ModelRecordTests` (the record's shape, and the invariant refused in both directions), `CellTypesFixtureTests.An_error_literal_outside_the_fourteen_is_Unknown_and_W1018` and `WorksheetReaderTests` (the literal on the parsed model, including the empty one), and `Fs01Fs02ErrorLiteralCompositionTests`, which parses `spec/fixtures/NUM/bool-error/input.xlsx` and formats `A19`/`A20` to `#WHAT!` through the real `NumberFormatEngine` — the parse→format composition no in-repo gate could run before, because `ExpectedStringsFixtureTests` builds its engine value from the fixture's own `expected-strings.json` rather than from the model. |
| OPEN-31 | ~~**§4.1's `Sheet` sketch has no `sheetId`, and FS-11 §2.3 needs one.**~~ **Resolved** (FS-01 owner decision — not an Excel-behaviour question): **§4.1's sketch takes the member.** §2.3's calc-chain consistency check keys both of its sets on `(sheetId, ref)`, and the only workbook-level identifier §4.1 modelled was `Index` — the 0-based position in `sheets`, which is what `@localSheetId` addresses and is **not** `sheet/@sheetId`. The row's other branch — restate §2.3 in terms of something §4.1 already carries — is unavailable: `Index` is its only candidate, and a sheet keeps its `@sheetId` across a reorder or a deletion where its position does not, so rekeying §2.3 on position would silently re-bind chain entries in any workbook whose sheet ids are not consecutive. `Sheet` therefore declares `int? SheetId` after `Index`, read through `XmlAttributes.ReadIndex` (so a missing or malformed one is W2010 and `null`, and matches no chain entry). Additive to the model and to the parse; the alternative — a side channel like OPEN-22's `WorksheetContent` — was rejected because `@sheetId` is an identity attribute of the `sheet` element itself, alongside the three §4.1 already models. | Done — §4.1's sketch declares the member and §4.1's member line states it, in the same three clauses `Sheet.SheetId`'s doc comment carries. FS-11 **OPEN-7** is the other half and still **stands**: which workbook identifier `calcChain/c/@i` actually names — this decision does not touch FS-11's table. Pinned by `StalenessFixtureTests.The_chain_is_matched_against_the_sheet_id_the_workbook_declares`, `spec/fixtures/REC/stale-calcchain`, and — for the sketch itself — `PrintSettingsFsTableTests.Every_record_the_FS_declares_has_the_shape_the_model_ships`. |
| OPEN-32 | **Seven silences in §6.4's and §6.6's record markup**, each of which needed a reading. (a) **An enum value outside its declared set.** §6.4 states the rule for `u` alone ("unknown → `single`") and §6.8 states "attribute dropped + W2010" for the *alignment* enums; `font/vertAlign/@val`, `font/scheme/@val` and every `border/<side>/@style` have none of their own. Implemented: **W2010** and the attribute's schema default — `baseline`, no scheme, and `none` respectively — which is OPEN-19's established reading. Note the divergence from §5's *run* properties, deliberate: a run that drops `vertAlign` inherits the cell font's, so dropping is more faithful there, while a font record inherits from nothing and `baseline` **is** the absence of a vertical alignment. (b) **A `font/sz/@val` that is not a positive finite `xsd:double`.** Implemented: W2010 and the record states no size, OPEN-24 (a)'s reading for the same attribute on an `rPr`. (c) **A `scheme` in a workbook whose theme is absent or declares no latin face for the slot**, where §6.4 says the scheme "replaces the typeface" and there is nothing to replace it with. Implemented: the record's own `name` stands and the `FontScheme` is still recorded, silently — OPEN-24 (d) again, so the run and record paths agree. (d) **A child of a `font`, or a side of a `border`, written twice.** The schema declares each at most once, so a repeat is malformed markup that needs a rule. Implemented: **first wins**, the reading `RichTextReader` already takes for the same properties on an `rPr`. (e) **What "default font" is** in §6.1's synthetic defaults, which names neither a typeface nor a size. Implemented: neither is invented — `FontRecord.Default` states no face and no size, and physical resolution is `Rendlio.Text`'s under W5xxx (§6.4). Picking Calibri 11 would be guessing at Excel's built-in workbook font. (f) **A `fontId` or `borderId` that addresses no record.** §6.2 leaves the same silence for a style index past `cellXfs` (OPEN-28 (a)) and there is no W20xx code for either. Implemented the same way: `StyleTable.TryResolveFont`/`TryResolveBorder` return the schema default **and say so**, so the consumer that resolved the cell owns the report entry; no call site exists yet (FS-03 paint is the first). (g) **A `color` element a record does not write at all.** §6.7 rule 5 answers "this *element* named no colour"; an absent element named nothing. Implemented: the model keeps the difference — `FontRecord.Color` and `BorderEdge.Color` are nullable — and §6.7 rule 1's `FF000000` text/border default is the consumer's to apply. None of this is an Excel-behaviour guess; each is a code choice inside a documented fallback. | (a) and (d) are wording questions for the FS-01 owner: state the fallback for the three enums in §6.4/§6.6 and the repeat rule once for §5/§6.4/§6.6 together, and fold (a) into OPEN-19's general reading if that row is widened. (e) and (f) want a sentence each in §6.1 and §6.2 rather than a probe. (b), (c) and (g) do want a probe if a corpus ever exists: export a workbook whose font carries `sz="0"`, one whose `scheme` names a face its theme omits, and one whose font writes no `color`, and compare the rendered text — (c) is the one a real producer might plausibly emit. Pinned meanwhile by `StyleRecordFixtureTests`, `StyleTableReaderTests` and `StyleRecordTests`; fixtures `spec/fixtures/STY/fonts-theme-scheme/` and `spec/fixtures/STY/borders-all-styles/`. |
| OPEN-33 | **Six silences in §6.2's dxf tail**, each of which needed a reading, and none of them an Excel-behaviour guess. (a) **What "per-property" means one level down.** §6.2 names five properties; FS-04 §6 claims `font.bold`, `font.italic`, `font.strike`, `font.underline`, `font.color` and the four border edges **one at a time**, which §6.4's `FontRecord` and §6.6's `BorderRecord` cannot express — their toggles and sides carry the schema defaults a record inheriting from nothing takes. Implemented: `DxfFont` and `DxfBorder`, whose every member is nullable, so `<font><b/></font>` claims bold and says nothing about italic; reusing `FontRecord` would have made every unstated member an override that *clears* the cell's own value. The members outside FS-04's facet list — name, size, family, charset, vertAlign, scheme, the diagonal and its flags — are carried all the same, because FS-04 §6 ignores them "with W2510" and a warning about content the model discards cannot be raised. (b) **`protection`.** §6.2's list has five entries and `CT_Dxf` admits a sixth; FS-04 §6 names protection among the content it ignores with W2510. Implemented: carried, as `CellProtection?`. `alignment` and `protection` are carried whole rather than per attribute — §6.2 lists alignment as one property and FS-04 ignores both wholesale, so per-attribute nullability there would model a distinction no consumer can spend. (c) **§6.4's `scheme` substitution on a dxf's font.** §6.4 replaces the typeface with the theme face "at model build", stated for the `fonts` table. Implemented: **not** applied to a dxf — substituting would put a `font.name` claim on a record that states none, and name is not a facet FS-04 accepts. (d) **W2006 vs W2504.** §6.2 gives an out-of-range dxf index W2006; FS-04 §3 step 6 gives a `cfRule/@dxfId` that addresses nothing its own **W2504**, and every dxf index in a workbook is one of those. Implemented: the *range check* is `StyleTable.TryResolveDifferentialFormat`, which reports nothing and substitutes `DxfRecord.None` (which claims no facet, so composing it is what "differential format ignored" means); the code is the caller's. No call site exists yet — a `cfRule/@dxfId` is read by the worksheet pass, which has no style table — so nothing is reported today. (e) **A dxf's fill and §6.5's W2003/W2004.** Implemented: a dxf fill resolves its colours (§6.7 is unconditional) and reports **nothing** about how M1 paints it, the same `selectable: false` arm OPEN-29 (k) gives a slot no `xf` names — no `xf` can name a dxf, and FS-04 §6 decides a dxf gradient differently anyway (its W2511, first stop, not §6.5's midpoint). (f) **Three shapes the schema forbids**: a dxf `numFmt` with no `@numFmtId`, one with no `@formatCode` (both required on `CT_NumFmt`), and a `dxf` writing `font` twice (`CT_Dxf` declares it once). Implemented verbatim — the half that is there is kept and the other is null; the first child wins — so none of the three warns. Desktop Excel **refuses** each of the three and opens every other shape the fixture writes, each isolated by a one-record probe. | (c) is the only one a probe could still sharpen, and only once FS-04 §6 is implemented: a workbook whose CF rule points at a dxf font stating `scheme` and no `name`, rendered by Excel, would say whether the theme face reaches the cell — until then no output depends on the answer, because name is not a facet. (d) is a reconciliation for the FS-01 and FS-04 owners together (FS-00 §4: file it rather than pick one), and it wants settling **before** the CF-mapping front lands, since that front is the first call site. (a), (b), (e) and (f) are readings inside documented fallbacks and want a sentence each in §6.2 rather than a probe. Pinned meanwhile by `StyleRecordFixtureTests` and `DifferentialFormatTests`; fixture `spec/fixtures/STY/dxf-records/` (both workbooks). |
| OPEN-34 | **Five silences in §4.7's merged-cell rules.** (a) A `@ref` that names no rectangle — malformed (`oops`, `A1:B2:C3`), a row or column range (`1:3`, `A:C`, which §4.6's grammar admits for a defined name but `ST_Ref` does not), four column letters, row 0, or the attribute absent altogether. Implemented: the element is **dropped** and recorded as a `skipped` occurrence of `F-PARSE-merged-cells` with a detail, the reading §3 already uses for a `col` span outside the grid (OPEN-23 (e)) — FS-01 offers no warning code for schema-invalid markup, so the occurrence is the whole entry, and it is not silent because a merged block that does not render is a visible difference. Four column letters are **not** clipped into `XFD`: §4.7 clips a range to the grid, it does not repair a reference. (b) **Which of §4.7's two rules runs first.** The section lists the overlap drop before the clip; implemented the other way round, because clipping after the overlap test lets the accepted set end up holding two ranges that share a cell — exactly the state the rule exists to prevent — as soon as a clip pulls one range's right or bottom edge back onto another. (c) `mergeCells/@count`. Implemented: **ignored, elements tallied**, which is what §3 states for `sharedStrings`' `@count`/`@uniqueCount` and §4.7 does not restate. (d) A repeated `mergeCells` element (schema-invalid). Implemented: the ranges **accumulate** into one accepted set, so the overlap rule keeps working across the boundary. (e) **A `@ref` naming a rectangle wholly outside the grid on one axis** — `A1048600:B1048700`. Implemented: the clip **saturates**, which is what "clipped to sheet limits" says literally, so the range collapses onto the last row as `A1048576:B1048576` — a range no part of the file names. It then takes part in the overlap race like any other, so a merge the file really states on row 1 048 576 is dropped when it arrives second. Nothing is lost silently — the drop is W1020 plus an `approximated` occurrence — but the surviving range depends on document order, so the reading is a decision rather than an accident. | (a)+(c)+(d) are wording questions for the FS-01 owner rather than Excel-behaviour ones: either state each reading in §4.7, or — for (a) — add a W1xxx row for a reference that names no range and move both this call site and §3's `col` one onto it. (b) is settled by the rule's own purpose rather than by Excel, but §4.7 should say so, because the two orders are distinguishable from the outside and a later reader could reasonably implement either. A corpus scan would add only whether any real producer writes an out-of-grid or unparseable `@ref`; overlapping ranges are forbidden by ECMA-376, so no file carrying one can hold a corpus slot (FS-13 §1.5 needs Excel to open it). (e) is the one a corpus scan would most plausibly settle, since a producer writing a merge past the grid is writing a merge past the grid whichever axis it is on; the alternative — dropping a range with no cell inside the grid, the reading (a) already gives a `@ref` that names no rectangle at all — is equally available and loses nothing the file states. Pinned meanwhile by `MergedCellsReaderTests` (including `A_ref_wholly_outside_the_grid_saturates_onto_the_edge_rather_than_dropping` and `A_saturated_ref_can_displace_a_legitimate_merge_on_the_last_row`, which assert both document orders) and `MergedOverlapFixtureTests`; fixture `spec/fixtures/PARSE/merged-overlap/`. |
| OPEN-35 | **FS-12 §5 does not say whether the merged-range cap is per sheet or a workbook total.** Its row reads "Merged ranges | `RENDLIO_MAX_MERGED_RANGES` | 100,000 | W8104, exit 4" and §7's code table puts the call site at "Sheet parse". The neighbouring row spells its own scope out — "Used-range cells **(workbook total)**" — and W8105, the one cap that is explicitly per sheet, names the sheet in its message ("Sheet '{sheet}' has more than {max} images") while W8104 does not. Implemented: **per sheet**, matching the stage column and the per-part phrasing W8104 shares with W8101 (`sharedStrings`) and W8103 (`styles.xml`), and needing no signature change to `WorksheetReader.Read`. The consequence is stated rather than hidden: a workbook of a thousand sheets can declare a thousand times the cap, which the memory cap only catches when one is set (§5 leaves `RENDLIO_MAX_MEMORY` unset by default). FS-12's own `SEC/merge-explosion` fixture trips either reading — 150 000 ranges in one sheet. | Not an Excel-behaviour question. Settle with the FS-12 owner: either add "(per sheet)" to §5's row and leave the call site as it is, or make it a workbook total, in which case the count needs a per-conversion budget object threaded through the worksheet reader the way `UsedRangeBudget` already is — a public signature change, which is why it was not invented here. Pinned meanwhile by `MergedCellsReaderTests.A_merge_past_the_cap_is_W8104_at_exit_4`, `A_sheet_exactly_at_the_cap_is_accepted` and `The_cap_counts_declared_elements_and_not_accepted_ranges` — and, for the scope question itself, by `The_cap_is_spent_per_sheet_rather_than_across_the_workbook` and `One_sheet_past_the_cap_ends_the_conversion_whatever_the_sheets_before_it_declared`, which are the two that go red if the reading is changed to a workbook total; fixture `spec/fixtures/SEC/merge-explosion/`. |
| OPEN-36 | ~~**§7 and FS-09 §6 state different orders for the same output.**~~ **Resolved** (2026-10-07, FS-01 and FS-09 owners; not an Excel-behaviour question — two normative documents disagreed): **FS-09 §6's key wins, and §7 now points at it.** §7 read "sorted by (sheet index, part name, row, column, code); workbook-level warnings first"; FS-09 §6 reads (severity descending, code, location) with a feature entry's `locations` ordinal by (sheet, ref, objectId). These are different orders, not two wordings of one: §7 led with position, FS-09 leads with severity. Three reasons decided it. **(1) Ownership.** FS-00 §3 puts the compat report at pipeline stage 8 and names FS-09 for it, and FS-00 §14 makes the compat-report envelope core a *family-shared* contract owned by FS-09 §2 — so its presentation, including the order it presents findings in, is FS-09's to state; §7's sentence was a restatement that drifted, and it conceded as much by labelling itself "(shared contract)". **(2) Two of §7's five components do not exist.** FS-09 §2's published location is `(sheet, ref, objectId)` — a sheet *name*, not an index, and no part name anywhere — so adopting §7's key is a change to `schemas/compat-report.v1.schema.json` with a migration story of its own, not a wording fix. **(3) What the order is for.** FS-10 §6 prints a one-screen stderr summary and FS-16 renders the same JSON; severity-first puts the error the operator must act on at the top, where position-first buries it behind every `info` an earlier sheet raised. No code changed: `ReportBuilder.OrderWarnings` and `FeatureAccumulator.ToEntry` already implemented FS-09 §6, which is why this was filed as a document conflict rather than as a defect. | Done — §7's bullet is a pointer, FS-09 §6 states the one order in full and declares it engine-wide, and **FS-09 OPEN-3** was re-scoped in the same change: its ordering half closes here (ordinal by `ref`, so `PARSE/report-locations-truncate` emits `A1, A10…A19, A2, A20, A3…A9`, ratified rather than incidental) and only its retention half — *which* 20 locations survive when stages record concurrently — stays open. Pinned by `Fs01OrderingContractTests`, whose assertions are the two modules agreeing: the `PARSE/detect-only-parts` sequence, a three-sheet case that only severity-first explains, the three-component location model that makes the withdrawn key unbuildable, and a gate that refuses ordering-key vocabulary anywhere in §7. That last one is why §7 was left holding *no* key rather than a faithful summary: a summary would have been a second copy with nothing tying it to the first, so a later edit to FS-09 §6 could strand it — reopening OPEN-36 with the suite still green. With §7 holding nothing to contradict, FS-09 §6 stays free to change and the invariant is structural rather than textual. Raised in round-1 review as a Medium against the first attempt, which did summarise. |
