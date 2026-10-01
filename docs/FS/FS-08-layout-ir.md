# FS-08 — Layout IR (Display List)

**Status:** normative contract. The IR is the boundary between layout (FS-03/05/06) and emitters (FS-07), the golden-file format for unit testing, and the language-neutral artifact that survives any future core rewrite (URS ENG-60).
**Traceability:** URS ENG-33 (determinism), ENG-60 (language-neutral IR frozen at M1), COR-* (harness golden files).

## 1. Purpose

`DocumentIr` is a flat, serializable display list: everything the emitters need and nothing about spreadsheets. Two consumers must produce pixel-identical interpretations: the PDF emitter and the PNG rasterizer. A third consumer is the test harness, which diffs canonical IR JSON.

## 2. Design rules

1. **Flat and dumb.** No cell references, no styles, no fonts-by-name — only resolved geometry, resolved colors, resolved glyphs. If an emitter needs to make a decision, the IR is under-specified; fix the IR.
2. **Deterministic.** Op order, ID assignment, and serialization are canonical (§6). Same input+options ⇒ byte-identical canonical JSON.
3. **Complete for text extraction.** Every `TextRun` carries both shaped glyphs *and* the original Unicode string so the PDF emitter can build `ToUnicode` CMaps and the harness can text-diff.
4. **Versioned.** `irVersion` is semver; additive fields bump minor; anything else bumps major and requires harness migration. Frozen at M1 (`1.0`).

## 3. Types

C# records (in `Rendlio.Ir`); JSON field names camelCase, exactly as shown.

```csharp
public sealed record DocumentIr(
    string IrVersion,              // "1.0"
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
    string SourceSha256);          // hash of the font file bytes (subset input)

public sealed record IrImage(
    int Id,                        // dense, 0-based, order of first use
    string Codec,                  // "jpeg" | "png"  (everything else transcoded to png by FS-01)
    string Sha256,
    byte[] Bytes);                 // serialized as base64 in JSON; harness may externalize

public sealed record IrPage(
    double WidthPt,
    double HeightPt,
    IReadOnlyList<IrOp> Ops);      // paint order = array order
```

### 3.1 Ops

Discriminated by `op` field in JSON. Full set for IR 1.0 — emitters MUST reject unknown ops (fail fast, exit 5).

| `op` | Fields | Semantics |
|---|---|---|
| `save` | — | Push graphics state (clip only — IR has no transforms) |
| `restore` | — | Pop graphics state. Must balance `save`; validator enforces |
| `clipRect` | `rect` | Intersect current clip with rect. Only inside save/restore |
| `fillRect` | `rect, rgba` | Axis-aligned fill (cell fills, page background, data bars) |
| `line` | `x1,y1,x2,y2, rgba, widthPt, dash?` | Stroked segment (borders, gridlines). `dash` = array of on/off lengths in pt |
| `fillPath` | `path, rgba, fillRule` | `fillRule ∈ {nonzero, evenodd}` (charts, CF icons, pattern fills) |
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
```

`text` semantics: pen starts at `(xPt, yBaselinePt)`; each glyph draws at `pen + (dxPt, dyPt)` and then pen advances by `advPt` along +x (for `rtl`, runs are already in visual order — emitters never reorder). `unicode` is the logical-order string of exactly this run.

### 3.2 What the IR does NOT have (by design)

No transforms/rotation matrices (rotated cell text is pre-positioned glyph-by-glyph via `dxPt/dyPt`, or a rotated run is emitted as per-glyph placement — see FS-03 §rotation; charts pre-flatten). No transparency groups, no blend modes (flat alpha in `rgba` only). No gradients in 1.0 — gradient fills are producer-side banded into ≤32 `fillRect`/`fillPath` strips (FS-01 gradients are M4; the banding rule lives there). No layers/tags (PDF/UA is out of scope per URS).

## 4. Color

`rgba` is `"#RRGGBBAA"` (lowercase hex) in JSON, `uint` in memory. All color resolution (theme slot → tint/shade → sRGB) happened in the MODEL stage. Alpha is used by: chart elements, and nothing else at M1.

## 5. Z-order contract (who emits what, in order)

Per page, producers append in this fixed order (FS-03 owns the assembly):

1. page background (white `fillRect` — explicit, never assumed)
2. printed gridlines (if `printOptions/@gridLines`)
3. cell fills (row-major)
4. CF fills / data bars / color scales (over cell fills)
5. borders (deduplicated shared edges, FS-03)
6. cell content text runs + CF icons
7. images, then charts (sheet drawing order)
8. headers/footers text
9. reserved; nothing is drawn at this layer

## 6. Canonical serialization

- JSON, UTF-8, no BOM, `\n` line endings, 2-space indent, object keys in the exact order defined by the records above, arrays in emission order.
- Doubles: shortest round-trip representation (`R`), with `-0` normalized to `0`, and values rounded to **1e-4 pt** before serialization (kills FP jitter across platforms; 1e-4 pt ≈ 3.5 nm — far below visibility).
- `IrImage.Bytes` as base64; the harness may replace with `"$file:images/0.png"` externalization for readable diffs (both forms valid on read).
- The canonical serializer lives in `Rendlio.Ir` and is the ONLY serializer used by tests, the CLI `--emit-ir` flag, and the harness.

## 7. Validation

`IrValidator` (used in debug builds, tests, and `--emit-ir`):
save/restore balanced; clip only within save depth ≥1; all `fontId`/`imageId` resolve; all geometry finite, non-NaN; page sizes within 1×1 pt … 14400×14400 pt (PDF limit); glyph counts == advances; `unicode` non-empty when glyphs non-empty; ops after `restore` at depth 0 never rely on clip.

## 8. CLI/debug surface

`rendlio convert --emit-ir out.ir.json` writes canonical IR alongside outputs (FS-10). This is a supported diagnostic/testing surface, documented but marked "schema may change with irVersion".

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-PDF-ir-emit | canonical IR emission (`--emit-ir`) | M1 |

## Warning codes

None — IR problems are engine bugs (exit 5), never warnings.

## Fixtures

| fixture | exercises | key assertions |
|---|---|---|
| IR/roundtrip-minimal | 1-page, one fill + one text run | canonical JSON byte-identical across two runs; validator passes |
| IR/zorder-standard | fills+borders+text+image | op order matches §5 |
| IR/glyph-run-rtl | one RTL run (M4) | visual-order glyphs, `dir:"rtl"`, unicode logical order |

## Traceability

URS ENG-33, ENG-60, ENG-10 (report interplay), COR-40 (scoreboard consumes harness diffs of IR-rendered pages).

## Open decisions

| # | Question | Discovery task |
|---|---|---|
| OPEN-1 | Whether pattern fills (FS-01 §patterns) band into `fillPath` tiles or a dedicated `patternRect` op in IR 1.1 | Build fixture STY/pattern-fills-all (FS-01's fixture); measure op-count blowup; decide before M1 code-freeze |
| OPEN-2 | Externalized-image form (`$file:`) inside shipped `--emit-ir` output or harness-only | Decide with harness implementation (FS-13) |
