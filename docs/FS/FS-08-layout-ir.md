# FS-08 — Layout IR (Display List)

**Status:** normative contract. The IR is the boundary between layout (FS-03/05/06) and emitters (FS-07), the golden-file format for unit testing, and the language-neutral artifact that survives any future core rewrite (URS ENG-60).
**Traceability:** URS ENG-33 (determinism), ENG-60 (language-neutral IR frozen at M1), COR-* (harness golden files).

## 1. Purpose

`DocumentIr` is a flat, serializable display list: everything the emitters need and nothing about spreadsheets. Two consumers must produce pixel-identical interpretations: the PDF emitter and the PNG rasterizer. A third consumer is the test harness, which diffs canonical IR JSON.

## 2. Design rules

1. **Flat and dumb.** No cell references, no styles, no fonts-by-name — only resolved geometry, resolved colors, resolved glyphs. If an emitter needs to make a decision, the IR is under-specified; fix the IR.
2. **Deterministic.** Op order, ID assignment, and serialization are canonical (§6). Same input+options ⇒ byte-identical canonical JSON.
3. **Complete for text extraction.** Every `TextRun` carries both shaped glyphs *and* the original Unicode string so the PDF emitter can build `ToUnicode` CMaps and the harness can text-diff.
4. **Versioned.** `irVersion` is semver; additive fields bump minor; anything else bumps major and requires harness migration. Frozen at M1 (`1.0`). **`1.1` adds `links` to a page (§3.3) and nothing else, `1.2` a `tile` to `fillRect` and `fillPath` (§3.1) and nothing else.** A document states the lowest version that has everything in it: `1.2` exactly when a fill of it carries a tile, else `1.1` when a page of it carries a link, else `1.0`, so neither addition changes a byte of a document without it. The freeze is in force from the `Rendlio.Ir` PR onward: the §3 type set, the §3.1 op table and the §6 canonical form now have golden fixtures under `spec/fixtures/IR/`, so touching any of them invalidates every `expected.ir.json` in the repo — a plan-level event, never a refactor. Any operation beyond the frozen nine requires an RFC demonstrating byte-canonical parity impact across **all** implementations, present and planned — a second implementation of this IR must always be able to emit identical bytes. This IR is a permanently internal contract: it is never published as an external spec, and `--emit-ir` output carries no compatibility promise beyond the engine version that produced it.

## 3. Types

C# records (in `Rendlio.Ir`); JSON field names camelCase, exactly as shown.

```csharp
public sealed record DocumentIr(
    string IrVersion,              // "1.2" if a fill carries a tile, else "1.1" if a page carries links, else "1.0"
    IrMeta Meta,
    IReadOnlyList<IrFont> Fonts,
    IReadOnlyList<IrImage> Images,
    IReadOnlyList<IrPage> Pages);

public sealed record IrMeta(
    string EngineVersion,          // "0.3.1"
    string SourceSha256,           // input workbook hash (lowercase hex)
    bool Deterministic,
    string? Title);                // FS-07 metadata; null = filename stem

public sealed record IrFont(
    int Id,                        // dense, 0-based, order of first use
    string Family,                 // resolved family actually used, e.g. "Carlito"
    int Weight,                    // 400 | 700 (only values Excel produces)
    bool Italic,
    string SourceSha256);          // hash of the font file bytes (subset input); FS-06 §1 for a font out of a .ttc

public sealed record IrImage(
    int Id,                        // dense, 0-based, order of first use
    string Codec,                  // "jpeg" | "png"  (everything else transcoded to png by FS-01)
    string Sha256,
    byte[] Bytes);                 // serialized as base64 in JSON; harness may externalize

public sealed record IrPage(
    double WidthPt,
    double HeightPt,
    IReadOnlyList<IrOp> Ops,       // paint order = array order
    IReadOnlyList<IrLink>? Links); // §3.3; null for a page without any
```

### 3.1 Ops

Discriminated by `op` field in JSON. Full set for IR 1.0 — emitters MUST reject unknown ops (fail fast, exit 5).

| `op` | Fields | Semantics |
|---|---|---|
| `save` | — | Push graphics state (clip only — IR has no transforms) |
| `restore` | — | Pop graphics state. Must balance `save`; validator enforces |
| `clipRect` | `rect` | Intersect current clip with rect. Only inside save/restore |
| `fillRect` | `rect, rgba, tile?` | Axis-aligned fill (cell fills, page background, data bars) |
| `line` | `x1,y1,x2,y2, rgba, widthPt, dash?` | Stroked segment (borders, gridlines). `dash` = array of on/off lengths in pt |
| `fillPath` | `path, rgba, fillRule, tile?` | `fillRule ∈ {nonzero, evenodd}` (charts, CF icons, bands of a gradient) |
| `strokePath` | `path, rgba, widthPt, dash?, cap?, join?` | `cap ∈ {butt, round, square}` default `butt`; `join ∈ {miter, round, bevel}` default `miter` |
| `text` | `fontId, sizePt, rgba, xPt, yBaselinePt, dir, unicode, glyphs[]` | One shaped run, single font+size+color. `dir ∈ {ltr, rtl}` |
| `image` | `imageId, rect` | Draw image scaled into rect (aspect handled upstream) |

Supporting shapes:

```csharp
public readonly record struct IrRect(double X, double Y, double W, double H); // top-left + size, pt
public sealed record IrGlyph(ushort Gid, double AdvPt, double DxPt, double DyPt);
// path: SVG-subset segment list — only M (move), L (line), C (cubic), Z (close).
// Arcs are pre-flattened to cubics by producers (charts: pie slices etc.).
public sealed record IrPathSeg(char Cmd, double[] Args);
// 8 × 8 dots in two colours, repeated over a fill.
public sealed record IrTile(ulong Dots, uint Rgba, double SizePt, double X, double Y);
```

**`tile`** is a picture of 8 × 8 dots that a fill repeats over all it covers: the pattern of a cell (FS-01 §6.5) or of an element of a chart (FS-05 §7). `dots` holds eight rows of eight, the top row in the highest byte and the leftmost dot in its highest bit, as sixteen lowercase hexadecimal digits in JSON; a dot that is set has the fill's `rgba`, any other the tile's own. `sizePt` is the side of the picture, more than nought, and `x`, `y` a place on the page where one of its corners lies. The picture lies on the page and not on the fill, so two fills beside each other show one pattern. Its two colours count with their alphas, each for its own dots.

`text` semantics: pen starts at `(xPt, yBaselinePt)`; each glyph draws at `pen + (dxPt, dyPt)` and then pen advances by `advPt` along +x (for `rtl`, runs are already in visual order — emitters never reorder). `unicode` is the logical-order string of exactly this run.

C# shape of the op table (`Rendlio.Ir`): a **closed** hierarchy — `abstract record IrOp` with a `private protected` constructor, so only these nine sealed records exist and consumers can switch over them exhaustively. One record per row, named after the `op` token: `IrSaveOp`, `IrRestoreOp`, `IrClipRectOp`, `IrFillRectOp`, `IrLineOp`, `IrFillPathOp`, `IrStrokePathOp`, `IrTextOp`, `IrImageOp`. Each exposes `Op` (its JSON discriminator; the tokens are also constants on `IrOpNames`). `rgba` is a `uint` in memory (§4); the constrained value sets are enums — `IrFillRule`, `IrLineCap`, `IrLineJoin`, `IrTextDirection`. `dash` is `IReadOnlyList<double>?`, `null` meaning solid. Record equality is **not** a document comparison — every collection member compares by reference — so structural comparison always goes through canonical JSON (§6).

### 3.2 What the IR does NOT have (by design)

No transforms/rotation matrices (rotated cell text is pre-positioned glyph-by-glyph via `dxPt/dyPt`, or a rotated run is emitted as per-glyph placement — see FS-03 §rotation; charts pre-flatten). No transparency groups, no blend modes (flat alpha in `rgba` only). No gradients — gradient fills are producer-side banded into `fillRect`/`fillPath` strips: a shape's into at most 64 (FS-19 §4), a cell's and a chart element's into at most 128 (FS-01 §6.5, FS-05 §7). No layers/tags (PDF/UA is out of scope per URS).

### 3.3 Links

```csharp
public sealed record IrLink(IrRect Rect, string? Uri, IrDestination? Target);  // exactly one of the two
public sealed record IrDestination(int Page, double XPt, double YPt);          // page: 0-based index into pages[]
```

An area of the page that can be clicked, and where it leads: a web or mail address, or a place in the same document. It paints nothing, so it is a list beside the ops and not an op, and it has no place in §5's order. Of two areas that overlap, the later one is on top.

`uri` begins with `http:`, `https:` or `mailto:` (FS-12 T16), holds visible ASCII characters only (`!` to `~`) and at most 32,767 of them, which is what a PDF/A file may hold in one string. `IrLinkUri` is the one place that says so.

A document that keeps only some of its pages goes through `IrLinks.WithPages`, which gives each jump the new number of its page and takes away those whose page is gone.

## 4. Color

`rgba` is `"#RRGGBBAA"` (lowercase hex) in JSON, `uint` in memory. All color resolution (theme slot → tint/shade → sRGB) happened in the MODEL stage. Alpha is used by: chart elements, and nothing else at M1.

## 5. Z-order contract (who emits what, in order)

Per page, producers append in this fixed order (FS-03 owns the assembly):

1. page background (white `fillRect` — explicit, never assumed), and on it the page's header: texts, their rules, pictures
2. printed gridlines (if `printOptions/@gridLines`)
3. cell fills, the cell's own or the one a conditional-formatting rule gives it, neighbours of one colour as one
   rectangle (in the order of their first cells)
4. data bars and sparklines
5. borders (deduplicated shared edges, FS-03), between the gridline where repeated titles end and the outline of a sheet
   that prints its gridlines
6. cell content: CF icons, then text runs
7. drawings: every frame of a drawing part in document order — pictures, charts, shapes, connectors and
   groups alike, and a group's members in document order inside it — each inside its own
   `save`/`clipRect`/`restore` (FS-03 §14 and §12 item 7; FS-19 §9.2 for the shape half)
8. the notes printed as displayed, or the lines of a page of notes (FS-03 §16), and over them the page's footer: texts, their
   rules, pictures
9. reserved; nothing is drawn at this layer

## 6. Canonical serialization

- JSON, UTF-8, no BOM, `\n` line endings, 2-space indent, object keys in the exact order defined by the records above, arrays in emission order.
- Doubles: shortest round-trip digits, with `-0` normalized to `0`, and values rounded to **1e-4 pt** before serialization (kills FP jitter across platforms; 1e-4 pt ≈ 3.5 nm — far below visibility). The midpoint rule and the notation are **§6.1 rule 6** — .NET's `R` output is not itself the contract.
- `IrImage.Bytes` as base64; the harness may replace with `"$file:images/0.png"` externalization for readable diffs (both forms valid on read).
- The canonical serializer lives in `Rendlio.Ir` and is the ONLY serializer used by tests, the CLI `--emit-ir` flag, and the harness.

### 6.1 Exactly one form per document

The rules above leave a few choices open, and a golden-file format cannot afford choices: two producers of the same document must emit the same bytes, in .NET today and in any future port (ENG-60). The remaining rules, therefore, normatively:

1. **Every object member and every array element sits on its own line**, including arrays of numbers (`args`, `dash`). Empty containers are written inline: `[]`, `{}`. The file ends with exactly **one** trailing `\n`.
2. **Optional op fields are written only when they differ from their documented default** — `dash` when it is not absent/`null`, `cap` when it is not `butt`, `join` when it is not `miter` — and a page's `links` only when it has some, a link's `uri` and `target` only the one that is there. Everything else declared in §3 / §3.1 is always written, including `"title": null`.
3. **String escaping is the JSON minimum** (RFC 8785 §3.2.2.2): `"` and `\` escaped, C0 controls as `\b \f \n \r \t` or lowercase `\u00xx`; every other character, including all non-ASCII, is written verbatim as UTF-8, so text stays readable in diffs. **One case goes beyond that RFC, which refuses it:** half a surrogate pair without its other half. A workbook can hold one (`_xD800_` in a cell) and UTF-8 has no bytes for it, so it is written as its lowercase escape, `\ud800`, and the reader gives back the text the run carries. A complete pair is a character like any other and is written verbatim.
4. **`rgba` is written lowercase**; the reader accepts either case. Hex hashes are content, not formatting — the serializer never re-cases them, and a non-lowercase digest is a §7 validation error.
5. **Reading is strict** where the contract is closed and lenient only where §6 states two forms exist: member order is free, a leading BOM is tolerated, and an absent optional member takes its documented default (`title` → `null`, `dash` → solid, `cap` → `butt`, `join` → `miter`, `tile` → none, `links` → none). Unknown members, duplicate members, unknown `op` tokens, unknown enum tokens, comments and trailing commas are hard failures. Version checking is the validator's job, not the reader's, so a foreign `irVersion` parses and is then reported by §7.
6. **Numbers are pinned as an algorithm, not an intent.** §6's "shortest round-trip, `-0` → `0`, rounded to 1e-4" does not say what happens at a midpoint or how a large magnitude is spelled, and neither is reproducible from prose. Both are fixed here:

   - **Rounding.** For `|x| < 1e16` the written value is `roundHalfToEven(x × 10⁴) ÷ 10⁴`, every step evaluated in IEEE-754 **binary64**. For `|x| ≥ 1e16` the value is written unchanged — every binary64 value that large is already an integer, hence already an exact multiple of 1e-4, so this is the correctly-rounded result and not a special case. (.NET: `Math.Round(x, 4, MidpointRounding.ToEven)`. Rust: `(x * 1e4).round_ties_even() / 1e4`. Go: `math.RoundToEven(x*1e4) / 1e4`. A port must **not** use a default `round()`: Rust's and Go's are half-away-from-zero and disagree.)
   - **The operand is the binary64 value, never the decimal literal a producer typed**, so a decimal-looking midpoint usually is not one. `1.00005` scales to `10000.500000000002` and rounds **up** to `1.0001`; `2.00005` scales to exactly `20000.5`, a true tie, and half-to-even sends it **down** to `2`. Ties are resolved to even in both directions and are observable: `0.00025` → `0.0002`, `0.00035` → `0.0004`, `0.00005` → `0`.
   - **Notation.** The shortest round-trip digits are written **positionally**; the canonical form never contains an exponent. `1e17` is `100000000000000000`, not `1E+17` — .NET's `R` switches to exponential above `1e16` and the serializer re-renders those digits positionally, which is what Rust's and Go's default float printers already emit. Integral values are written bare (`200`, never `200.0`), and rounding to 1e-4 makes a negative exponent unreachable because anything below 5e-5 in magnitude has already become `0`.
   - **`-0` normalizes to `0` after rounding**, so a sub-1e-4 negative value writes as `0`, never `-0`.

## 7. Validation

`IrValidator` (used in debug builds, tests, and `--emit-ir`) returns every finding it can see, each with a JSON path into the canonical form (`pages[0].ops[3].rect.w`), so one run tells a producer everything that is wrong. The checks:

| Check | Finding |
|---|---|
| `irVersion` is `1.2` if a fill carries a tile, else `1.1` if a page carries links, else `1.0` (§2 rule 4) | `UnsupportedIrVersion` |
| `meta.sourceSha256`, `fonts[*].sourceSha256`, `images[*].sha256` are 64 lowercase hex characters | `InvalidSha256` |
| font/image `id` equals its index — dense, 0-based, order of first use (§3) | `NonDenseResourceId` |
| font `weight` ∈ {400, 700} (§3) | `InvalidFontWeight` |
| image `codec` ∈ {`jpeg`, `png`} (§3) | `UnsupportedImageCodec` |
| every `fontId` / `imageId` resolves | `UnknownFontId`, `UnknownImageId` |
| page sides within 1 pt … 14400 pt (PDF limit) | `PageSizeOutOfRange` |
| all geometry finite, non-NaN | `NonFiniteValue` |
| no geometry value further from zero than 3.403 × 10³⁸ pt, the largest real number a PDF reader can hold (ISO 32000-1 Annex C) and the largest the raster canvas can | `MagnitudeOutOfRange` |
| rect `w`/`h`, `widthPt`, `sizePt` and dash lengths are non-negative (FS-00 §6: they are lengths) | `NegativeLength` |
| `save`/`restore` balance within the page | `UnbalancedSave`, `UnbalancedRestore` |
| `clipRect` only at save depth ≥ 1 | `ClipOutsideSave` |
| `unicode` non-empty when glyphs non-empty | `MissingUnicode` |
| a path is non-empty, starts with `M`, and every segment is `M`/`L`/`C`/`Z` with 2/2/6/0 arguments (§3.1) | `EmptyPath`, `PathMustStartWithMoveTo`, `InvalidPathCommand`, `InvalidPathArgumentCount` |
| a present `dash` is non-empty — a solid stroke omits it | `EmptyDash` |
| `fillRule`/`cap`/`join`/`dir` are defined enum values | `UndefinedEnumValue` |
| a link has either a `uri` or a `target` (§3.3) | `LinkWithoutOneTarget` |
| a link's `uri` is one §3.3 allows | `InvalidLinkUri` |
| a link's `target.page` is a page of the document | `UnknownLinkPage` |

Two clauses of this contract need no runtime check because the §3 types satisfy them structurally: **glyph counts == advances** (each `IrGlyph` carries its own `advPt`) and **ops after `restore` at depth 0 never rely on clip** (implied by the balance and clip-depth checks). Validation findings are *not* warning codes — an invalid IR document is an engine bug (exit 5), never something the user can act on.

## 8. CLI/debug surface

`rendlio sheets convert --emit-ir out.ir.json` writes canonical IR alongside outputs (FS-10). This is a supported diagnostic/testing surface, documented but marked "schema may change with irVersion".

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-PDF-ir-emit | canonical IR emission (`--emit-ir`) | M1 |

## Warning codes

None — IR problems are engine bugs (exit 5), never warnings.

## Fixtures

| fixture | exercises | key assertions |
|---|---|---|
| IR/roundtrip-minimal | 1-page, one fill + one text run | canonical JSON byte-identical across two runs; validator passes; the fixture's `input.noncanonical.ir.json` canonicalizes to the golden |
| IR/zorder-standard | fills+borders+text+image (plus the clipped image, the CF icon path and a dashed chart stroke — all nine ops of §3.1) | op order matches §5 |
| IR/glyph-run-rtl | one RTL run (M4) | visual-order glyphs, `dir:"rtl"`, unicode logical order |

IR fixture directories hold IR, not workbooks: their input is `expected.ir.json` (plus optional non-canonical variants), and they carry **no `input.xlsx`** — the golden-file oracle deliberately lands before any producer that could generate one (see OPEN-3).

## Traceability

URS ENG-33, ENG-60, ENG-10 (report interplay), COR-40 (scoreboard consumes harness diffs of IR-rendered pages).

## Open decisions

| # | Question | Discovery task |
|---|---|---|
| ~~OPEN-1~~ **RESOLVED** (IR-RFC-001) | Whether pattern fills (FS-01 §patterns) band into `fillPath` tiles or a dedicated `patternRect` op in IR 1.1 | **No op of its own.** Since `1.2` a fill repeats a picture (`tile`, §3.1), because Excel's dots are 0.12 pt wide and a page of them is hundreds of megabytes as rectangles, by this very measurement. What was decided about the op stands: **They band. No IR change** — `docs/ir-rfc/001-pattern-fills.md`, answer (b) under the IR change-control protocol (ops `docs/IR-CHANGE-CONTROL.md` v2 §4), filed and closed 2026-10-07. The exact 8×8 tile is fully expressible in the frozen nine: a background `fillRect` plus the foreground set-pixels merged into row-run rectangles, emitted either as a `fillRect` cascade or as **one** `fillPath` carrying one closed subpath per rectangle. Verified rather than argued — a 640-subpath `fillPath` passes `IrValidator`, survives the strict reader and re-serializes byte-identically — so IR-CHANGE-CONTROL hard rule 7's semantic-uniqueness bar closes the op proposal by rule. The discovery task's measurement was taken and it measures the wrong quantity: `fillPath` bounds the op count at **2 per region** at any pattern density, so the residual cost is document *size* (~203 B per rectangle as `fillRect`, ~630 B as five path segments), and size is governed by producer choices — coalescing adjacent same-fill cells is worth 10–42× on the banded patterns — rather than by a missing op. Two corrections this closure carries: the question's **"in IR 1.1" is wrong** (a new op is a table change, hence a major bump and a steering-group matter, which is what §2 rule 4's own "additive fields bump minor; anything else bumps major" already says — resolving ops-vs-fields was IR-CHANGE-CONTROL §9 finding 3, settled in the RFC §4.1, and it needs no edit to §2 rule 4); and the remaining prerequisites for `F-STY-fills-pattern-exact` are **FS-01's, not the IR's** — the nineteen canonical bitmaps and the corrected coverage column (FS-01 OPEN-2), the tile pitch (§6.5's 6 pt vs the 0.96 pt the oracle probe recorded — a 39× areal disagreement), the tile phase origin, and whether the row-run merge is horizontal only. (All but the last have been measured since, on 2026-12-29, and stand in FS-01 §6.5.) `STY/pattern-fills-all` exists and is unchanged by this |
| OPEN-2 | Externalized-image form (`$file:`) inside shipped `--emit-ir` output or harness-only | Decide with harness implementation (FS-13). Read support exists (`IrJsonReadOptions.ExternalImageResolver`, so `Rendlio.Ir` stays I/O-free); writing the form is not implemented |
| ~~OPEN-3~~ **RESOLVED** (Report+gen-features PR) | Fixture shape for IR fixtures: FS-00 §11 requires `input.xlsx` + `README.md` in every `spec/fixtures/<AREA>/<name>/`, but an IR fixture's input *is* IR — there is no workbook, and at M1 no producer could generate one for a hand-authored display list. | **Resolved in the registry tooling, not in FS-00 §11.** `spec/fixtures/IR/` is a recognised fixture directory holding a distinct fixture *kind*: REG004 requires `README.md` + `expected.ir.json` there, where a workbook fixture needs `README.md` + `input.xlsx`. This is narrower than the `HARNESS/` precedent, which is exempt from *all* fixture checks — IR fixtures keep REG003, REG005, REG006 and REG013, so a listed-but-missing or orphaned IR fixture is still an error, and one missing its golden is REG004. `IR` is a fixture directory only: it is **not** a feature-id area, no feature is `F-IR-*`, and the compat-report schema's id pattern is unchanged. See `docs/FEATURE-REGISTRY-TOOLING.md` §6.5 and §13. FS-00 §11 may still want the explicit "input is area-defined" sentence — that is editorial now, not a blocker. |
| OPEN-4 | Golden IR embeds `meta.engineVersion`, so a version bump would invalidate every `expected.ir.json` in the repo. Does the harness normalize `meta` before diffing, or does `--deterministic` pin `engineVersion` in emitted IR? | Decide with the harness (FS-13) before the first release that bumps the engine version. Until then IR fixtures pin `engineVersion: "0.0.0"` in their goldens, which is why golden churn has not bitten yet |
