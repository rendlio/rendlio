# FS-07 — PDF and PNG output

## Purpose

Defines how the frozen display-list IR (FS-08) becomes final artefacts: PDF 1.7, PDF/A-2b and PNG. Specifies the `IPdfEmitter` contract that isolates the engine from any PDF library, records ADR-001 (PdfSharp 6.2 at M1 with explicit swap criteria), and pins the determinism, conformance and metadata rules. Implemented in `Rendlio.Render.Pdf` and `Rendlio.Render.Png`.

**Ownership.** This front owns exactly one thing: IR → bytes. That is the `IPdfEmitter` implementation behind §1 and the PNG rasteriser of §10–§11, and nothing else. The options record, the pipeline entry point and the FS-12 §10 write protocol live in `src/Rendlio.Engine` and are **FS-10's**. Three consequences run through the sections below, and each is stated again where it bites: this module names no CLI flag (§7, §9), computes no options digest (§8.2), and opens no `FileStream` (§10, §12). Where a claim here and another module's normative text disagree, the reconciliation is filed rather than settled locally — FS-00's preamble governs — and the "Filed to other fronts" table under Open decisions lists the ones outstanding.

## Scope

| Area | M1 | M1S | M4 | M5 | OUT |
|---|---|---|---|---|---|
| PDF 1.7 output via IPdfEmitter (PdfSharp 6.2) | In | | | | |
| PDF/A-2b profile, veraPDF-clean | In | | | | |
| PNG per-page rasterisation (SkiaSharp) | In | | | | |
| Deterministic output mode | In | | | | |
| Image XObjects (raster images in IR) | | In (stretch) | GA | | |
| Possible in-house PDF emitter (ADR-001 swap) | | | Decision gate | | |
| Cross-platform byte-identity CI matrix | In (linux/win) | | +osx-arm64 | | |
| PDF encryption | | | | | Out until legal export review |
| Annotations, AcroForms, JS, embedded files, tagged PDF (PDF/A-2**a**) | | | | | Out |

## 1. IPdfEmitter contract

The layout/render pipeline never touches a PDF API directly; it plays the IR into this interface exactly once, in order.

```csharp
public enum PdfProfile { Pdf17, PdfA2b }

public sealed record PdfDocMeta(
    string? Title, string Producer, string Creator,
    DateTimeOffset CreationDate, DateTimeOffset ModDate,
    byte[] DocumentId /*16 bytes*/);

public interface IPdfEmitter : IDisposable
{
    void BeginDoc(PdfDocMeta meta, PdfProfile profile, bool deterministic);
    // One call per IR fonts[] entry, before any page. Bytes are the FS-06 §11 subset.
    void EmbedFont(int fontId, ReadOnlyMemory<byte> subsetBytes, string subsetTag,
                   IReadOnlyList<ushort> usedGids, IReadOnlyDictionary<ushort, string> gidToUnicode,
                   IReadOnlyDictionary<ushort, ushort> gidToAdvance, ushort unitsPerEm);
    void RegisterImage(IrImage payload);
    void BeginPage(double widthPt, double heightPt);
    void Save();
    void Restore();
    void ClipRect(IrRect rect);
    void FillRect(IrRect rect, uint rgba);
    void FillPath(IReadOnlyList<IrPathSeg> path, uint rgba, IrFillRule fillRule);
    void StrokePath(IReadOnlyList<IrPathSeg> path, uint rgba, double widthPt,
                    IReadOnlyList<double>? dash, IrLineCap cap, IrLineJoin join);
    void Line(double x1, double y1, double x2, double y2, uint rgba, double widthPt,
              IReadOnlyList<double>? dash);
    void TextRun(IrTextOp run);
    void Image(int imageId, IrRect rect);
    void EndPage();
    byte[] EndDoc();
}
```

Playback rules: `EmbedFont` for every `DocumentIr.fonts[]` entry in array order, then `RegisterImage` for `images[]` in array order, then pages in order; within a page, one emitter call per IR op in array order (paint order = array order, per FS-08). Op semantics are defined entirely by FS-08; the emitter performs no clipping, culling, or reordering. `Rendlio.Render.Pdf.IrPlayback.Play` is that sequence as code, and it is the only thing in the engine that drives the seam.

**The geometry, colour and text types are FS-08's, not FS-07's.** This clause used to name `RectPt`, `PathPt`, `Rgba`, `FillRule`, `TextRunIr` and `ImagePayload`, which were never declared anywhere. They are bound to the frozen IR declarations rather than restated:

| Name this clause used | Declaration it binds to |
|---|---|
| `RectPt` | `IrRect` — FS-08 §3.1 supporting shapes |
| `PathPt` | `IReadOnlyList<IrPathSeg>` — the M/L/C/Z subset of FS-08 §3.1 |
| `Rgba` | `uint` 0xRRGGBBAA — FS-08 §4 |
| `FillRule` | `IrFillRule` — FS-08 §3.1 |
| `TextRunIr` | `IrTextOp` — FS-08 §3.1 |
| `ImagePayload` | `IrImage` — FS-08 §3 |

The alternative — FS-07-local shapes with a documented conversion — is rejected. A conversion is a place where two representations of one geometry can disagree, and FS-08 §2 rule 1 already says that a decision an emitter has to make means the IR is under-specified. §10 rasterises PNG from the same `DocumentIr`, so a second shape would need a second conversion and §11's PDF↔PNG pixel agreement would then rest on two translations staying identical. Binding to FS-08 also keeps the property ADR-001 (§2) exists to buy: because `Rendlio.Ir` is a leaf library (FS-00 §4), a second implementation of this interface is writable against nothing above stage 6 (FS-00 §3 R1). `Rendlio.Render.Pdf` therefore references exactly `Rendlio.Ir` and `Rendlio.Report`, and **never** `Rendlio.Text` — the font subsets `EmbedFont` takes arrive as a parameter payload wired by `Rendlio.Engine`, because `Rendlio.Text` references `Rendlio.Ooxml` and `Rendlio.Model` and naming it here would put stages 1 and 2 in every emitter's closure.

**That reference rule is what makes `EmbedFont`'s last two parameters parameters.** `gidToAdvance` and `unitsPerEm` are the face's own advance per retained gid and the em it is measured in; §4's `TJ` rule and its `/W` array are written from them, and both numbers are already inside `subsetBytes` — FS-06 §11.2 retains `head`, `hhea` and `hmtx`. Reading them there is the only alternative, and it is a second sfnt reader in a tree that has one, so FS-06 §11.6 hands them over instead, for the reason it already hands over `subsetTag`: this front consumes them and derives neither. An `InternalsVisibleTo` grant would not have been the cheaper route — the clause above forbids the reference that a grant only makes useful. Closed as OPEN-6 (RE-765).

Four consequences of that binding, each a change to what this clause said before:

1. **Resource ids are `int`, not `string`.** FS-08 §3 makes font and image ids dense, 0-based indices, and this clause already typed the font id that way; the image id now matches.
2. **`RegisterImage` takes one `IrImage`.** The `ImagePayload` this clause described carried no id, which is why the id was a separate argument; `IrImage` carries its own. Pixel dimensions and the presence of an alpha channel are inside the encoded bytes, and §6 makes reading them the emitter's job.
3. **`dash` is nullable.** FS-08 §3.1 spells a solid stroke as an *absent* dash and FS-08 §7 makes a present-but-empty one a validation error, so the two states must stay distinguishable at the seam.
4. **`StrokePath` carries `cap` and `join`.** FS-08 §3.1 puts both on the op and `IR/zorder-standard` uses `round`/`bevel`; this clause omitted them. What an emitter *writes* for them was §4's question, and OPEN-5 answered it: both back-ends draw the value the op carries, so §4's stroke row writes it as the `J`/`j` operands and §11 takes the matching `SKStrokeCap`/`SKStrokeJoin`. Carrying the values here is what left that answer reachable — a seam that had dropped them could only have been narrowed and reported, whatever the decision said.

## 2. ADR-001 (recorded inline): M1 emitter = PdfSharp 6.2

**Decision.** The M1 `IPdfEmitter` implementation is built on PdfSharp 6.2 (MIT, approved). Rationale: mature object model, MIT licence, pure .NET, lets M1 focus on fidelity rather than PDF plumbing. Rendlio Sheets drives low-level control itself (content streams are generated by the engine as raw operator text; PdfSharp supplies object/xref/serialisation infrastructure).

**Swap criteria — any single one triggers building an in-house emitter at M4:**

| # | Criterion | Measurement |
|---|---|---|
| 1 | PDF/A-2b: veraPDF failures rooted in PdfSharp internals not fixable in the emitter layer within 2 person-weeks | CI veraPDF corpus gate |
| 2 | Determinism: any byte-level nondeterminism (object ordering, stream encoding, xref) not controllable from our layer | double-run byte-diff on full corpus |
| 3 | Subsetting: inability to honour the FS-06 §11 subset/tag contract byte-exactly | TXT/subset-determinism fixtures |
| 4 | File size: corpus-median output >1.5× a reference hand-rolled emitter prototype | corpus size report |
| 5 | Performance: emission >20% of total render time on the 500-page benchmark | timings in compat report |

Review checkpoint: end of M2; outcome recorded as an ADR-001 addendum.

**Criteria 2 and 3 are measured, and the reading is in `docs/adr/001-pdf-emitter-pdfsharp.md`
Addendum A** (RE-667, OPEN-1): criterion 3 passes clean, criterion 2 passes with one named
workaround in the emitter layer — PdfSharp's self-generated XMP packet carries two random UUIDs
that the public API cannot displace, and `EndDoc()` overwrites them after `Save` in a rewrite that
moves no byte. **An emitter child reads §A.6 before it writes a line**: its nine instructions are
the conditions those two verdicts hold under, and the first of them — never enter PdfSharp's font
machinery — is the one criterion 3's pass depends on entirely. Criteria 1, 4 and 5 keep their own
instruments and are untouched by that addendum. **§A.7 is still the one to read first**: PdfSharp's own
nuspec makes six Lane B packages and a PKCS#7 implementation mandatory, and **that containment
decision has been taken** (RE-823, 2026-11-06) — the three pins moved out of the `apps/`-labelled
groups, the six policy rows and two new ones name the engine, and adding the reference now reds
nothing. What §A.7's closing note tells a child is which six project directories the graph reaches
and what a seventh would cost.

## 3. Coordinate mapping

IR: origin top-left, +y down, points. PDF: origin bottom-left, +y up. Every page content stream begins with the transform `1 0 0 -1 0 H cm` (H = page height in pt). After that prefix, all IR coordinates are written verbatim, with two compensations:

- **TextRun**: text matrix `Tm = [1 0 0 -1 x y]` so glyphs are not mirrored under the flipped CTM.
- **Image**: placement matrix `cm = [w 0 0 -h x (y + h)]` for dest rect {x, y, w, h} so the image renders upright.

## 4. Op → PDF operator mapping

| IR op | PDF operator sequence | Notes |
|---|---|---|
| Save | `q` | |
| Restore | `Q` | |
| ClipRect | `x y w h re W n` | intersects current clip; always inside a Save/Restore pair per FS-08 |
| FillRect | `[gs] r g b rg  x y w h re f` | `gs` only when alpha < 255 (§5) |
| FillPath | `[gs] rg` + `m/l/c/h` path construction + `f` (nonzero) or `f*` (evenodd) | cubic Béziers only; FS-08 paths carry no arcs |
| StrokePath | `[gs] R G B RG  w w  [d…] 0 d  <cap> J <join> j 10 M` + path + `S` | `<cap>` and `<join>` are the op's own values, written as the operands below; miter limit 10 and dash phase 0 are fixed — FS-08 §3.1 puts neither on the op. All six values are drawn, nothing is approximated — see below (OPEN-5, resolved) |
| Line | same paint state, at `0 J 0 j` — FS-08 §3.1 gives `line` no `cap` and no `join`, so it draws §3.1's `strokePath` defaults — + `x1 y1 m x2 y2 l S` | |
| TextRun | `BT  /F<id> size Tf  [gs] rg  1 0 0 -1 x y Tm  <gids…> Tj … ET` | see below |
| Image | `q  w 0 0 -h x y+h cm  /Im<id> Do  Q` | §6 |

**Stroke caps and joins are the op's own, and none of the six is approximated.** FS-08 §3.1 admits three caps and three joins, `Rendlio.Ir` ships all six, and both back-ends draw the one the op asked for. The two operands are written from `IrStrokePathOp.Cap` and `IrStrokePathOp.Join` by the mapping below — ISO 32000-1 §8.4.3.3 and §8.4.3.4 enumerate the `J` and `j` operands in the order the IR enums declare their values, so the mapping is total in both directions and neither back-end has a value it cannot express:

| IR value | PDF operand (§4) | Skia (§11) |
|---|---|---|
| `cap: "butt"` | `0 J` | `SKStrokeCap.Butt` |
| `cap: "round"` | `1 J` | `SKStrokeCap.Round` |
| `cap: "square"` | `2 J` | `SKStrokeCap.Square` |
| `join: "miter"` | `0 j` | `SKStrokeJoin.Miter` |
| `join: "round"` | `1 j` | `SKStrokeJoin.Round` |
| `join: "bevel"` | `2 j` | `SKStrokeJoin.Bevel` |

**There is consequently no report entry for a stroke's cap or join, and that is the point of the decision rather than an omission from it.** FS-00 §10 and FS-09's "nothing is ever silently approximated" would have made an entry non-optional had the values been narrowed — an earlier draft of this section specified one, `approximated`, raised at the moment of decision and owed identically by §11 — and OPEN-5 removed the deviation instead of annotating it. An emitter that drew butt for a `round` cap would now be wrong twice: it would render unfaithfully *and* report nothing, because no feature row and no `W7xxx` code exist for it. The reasoning is recorded in OPEN-5, and the two things that draft left unallocated — the feature row and the warning code — are deliberately still unallocated, because nothing raises an entry.

**A solid stroke writes `[] 0 d`, and not nothing.** FS-08 §3.1 spells a solid stroke as an absent `dash`, and the `[d…] 0 d` group above is what that absence reaches the stream as: the empty array, which is ISO 32000-1 §8.4.3.6's own spelling of an unbroken line. Omitting the operator is the alternative and it is wrong, because the dash pattern is a graphics-state parameter and nothing resets it — a `strokePath` or `line` with no `dash` would then be drawn with whatever pattern the last stroke on the page set. Measured rather than reasoned: rendered in Chrome, an earlier draft of `spec/fixtures/PDF/dash-strokes` came out with its solid `line` dashed in the pattern of the `line` above it. That is one display list and two renderings, which FS-00 §3 R4 forbids, and it is the same argument the Line row below makes for the cap and the join. §11 needs no counterpart clause and has none: its stroke paint assigns the dash effect on every op, so `null` already means solid there, and this is what keeps the two back-ends' pages the same page.

**The `line` op takes the two constants, and §3.1 is where they come from.** FS-08 §3.1 gives `line` no `cap` and no `join`, so the Line row's "same paint state" would otherwise leave a `line` painted with whatever the preceding `strokePath` set — one display list, two renderings, which FS-00 §3 R4 forbids. It draws §3.1's `strokePath` defaults, butt and miter, which is what `Rendlio.Ir`'s `EmitterStrokeState.LineOpCap`/`.LineOpJoin` hold for both back-ends; the miter limit and the dash phase are in the same place and apply to both ops, because §3.1 puts neither on either op for a producer to vary.

**TextRun glyph emission.** Fonts are embedded as Type0/CIDFontType2 with `Identity-H` encoding, so the hex string bytes are the 16-bit gids directly. Glyph absolute positions come from the shared function `GlyphPlacement.Resolve(TextRun) → (xAbs, yAbs)[]` — `xAbs_k = x + Σ_{i<k} adv_i + dx_k`, `yAbs_k = y + dy_k` — used identically by the PDF and PNG paths so vector and raster agree exactly.

**Where `GlyphPlacement` lives: `Rendlio.Ir`.** "Shared" is not a property a type can have by being written twice — `PNG/pdf-raster-agreement` fails the moment the two paths compute their own — and `Rendlio.Render.Pdf` and `Rendlio.Render.Png` are siblings at stage 7 that must not reference each other (FS-00 §4). The home therefore has to be below both, and the two candidates are `Rendlio.Ir` and `Rendlio.Text`. `Rendlio.Text` is already needed for fonts, but it references `Rendlio.Ooxml` and `Rendlio.Model`, so siting it there puts stages 1 and 2 into both emitters' closures and breaks FS-00 §3 R1. `Rendlio.Ir` is a leaf, and the arithmetic is pure `IrTextOp`/`IrGlyph` — a run's own advances and offsets, nothing else. Note for review: `Rendlio.Ir` is a family-shared contract (FS-00 §14), but a non-serialized static helper is outside the FS-08 §2 rule 4 freeze, which covers the §3 type set, the §3.1 op table and the §6 canonical form; if that reading is wrong the answer is an IR change-control RFC, not a refactor. `Resolve` itself ships with the PNG text child that first needs it — only its home is settled here.

Runs where all `dy = 0` are emitted as one `TJ` array whose numeric adjustments encode `(nominalAdvance − adv_k) × 1000 / size`; any glyph with `dy ≠ 0` starts a fresh `Tm` at its absolute position. `W` arrays in the CIDFont record actual advances so extraction geometry is truthful.

`nominalAdvance` is the **font's** own advance for the gid — the width a viewer applies by itself from the CIDFont's `/W` — because that is the only quantity a `TJ` adjustment corrects; read as `adv_k` it makes every adjustment identically zero and the rule vacuous. **FS-06 §11.6 hands that number over**, which is what closed OPEN-6: `EmbedFont`'s `gidToAdvance` is the face's advance per retained gid in font design units, total over `usedGids`, and `unitsPerEm` is the em it is measured in. Both `/W` and the `TJ` rule are written from that pair, and in this order:

1. **`/W`.** The entry for a retained gid is `advance × 1000 / unitsPerEm`, because a CIDFontType2's glyph space is 1/1000 of text space — so a face whose `unitsPerEm` is already 1000 contributes the integers its own `hmtx` holds, unchanged. The map is total, so **every** drawn glyph has a `/W` entry and `/DW` is never the source for one.
2. **`nominalAdvance`.** For a run at `size`, it is `w_gid × size / 1000` where `w_gid` is **the number written into `/W`**, not the exact quotient it came from. A viewer advances by what `/W` says, so the two have to be one number; an emitter that corrected against a value it did not write would leave the pen off by the difference — the same sign for a given gid every time, so it accumulates along the run rather than cancelling.

**The *spelling* of `w_gid` is the emitter's and is deliberately not fixed here** — a decimal quotient is not always finite (`unitsPerEm` need not be a power of two on a CFF face), so some rounding happens, and this section states no digit count, no midpoint rule and no culture for it beyond §8's general obligation that one document's bytes reproduce. What is fixed is the sentence above: whatever is written is what item 2 reads. That is the whole of the requirement, and it is a requirement about one number rather than about how many digits it has — fixing a digit count instead would leave the two readings of a midpoint open and still not say the thing that matters.

The advance is the source face's `hmtx` value and equally the subset's: FS-06 §11.2 copies `hmtx` verbatim and §11.3 keeps original glyph ids, and §11.6 reads the handoff out of the subset for exactly that reason — so `/W` and the embedded font program state one number rather than two, which is what PDF requires of a CIDFont and the font file it describes. "`W` arrays record actual advances" above is that, and not the run's `adv_k`: one gid is drawn at many sizes and with different kerning in one document, while `/W` is per font.

**ToUnicode.** Every Type0 font gets a ToUnicode CMap built from FS-06's `gidToUnicode` map (`bfchar` entries; multi-char cluster strings supported), guaranteeing text extraction. Verified in CI by extracting fixture pages with PdfPig (harness-only dependency) and comparing to source strings.

## 5. Colour and transparency

All IR colours are already sRGB RGBA (FS-08). Emission: `DeviceRGB` operands (component = value/255, 4 decimal places, invariant culture) made device-independent by a single sRGB OutputIntent (§7 row 3) present in **both** profiles. Alpha: for each distinct alpha value < 255 used in the document, one shared `ExtGState {ca: a/255, CA: a/255}` object, named `/GS1…/GSn` in ascending alpha order (deterministic); applied via `gs` before the paint op. Blend mode is always Normal; no transparency groups, no soft masks except image alpha SMasks (§6). All of this is PDF/A-2-legal (transparency is permitted in PDF/A-2, unlike A-1).

**What this clause does not settle: the opaque op that follows a translucent one.** No `ExtGState` exists for alpha 255 and §4 writes a `gs` "only when alpha < 255", so an opaque paint op names no object and inherits the `ca`/`CA` the last `gs` established — and FS-08 §5 puts ops in array order without wrapping any of them, so two adjacent fills of different alpha are a display list the IR admits. **OPEN-12** owns the question and states the fallback in force; an emitter child implements this clause verbatim and refuses that sequence rather than inventing a rule for it. Blend mode and the two absent features above are settled and are not part of it: an emitter has no `/BM`, no transparency-group and no soft-mask code path at all, which is §7 row 8's discipline applied to §7 row 9.

## 6. Images (M1S stretch, GA at M4)

**At M1 this table is unreachable and the `image` op is not.** `image` is one of FS-08 §3.1's frozen ops — `spec/fixtures/IR/zorder-standard` already carries one — so an M1 emitter meets it before any row below exists. It is not drawn, and it is not silently skipped: the occurrence is recorded through `ReportBuilder` at the moment of decision as `unsupported` for `F-PDF-images` with `count ≥ 1`, which is exit 2 per FS-10 §4. Both back-ends do the same thing, and `RegisterImage` (§1) is still called for every `images[]` entry so the count is truthful. OPEN-7 carries this until F-PDF-images lands at M1S.

| Source payload | XObject encoding | Rule |
|---|---|---|
| JPEG, grayscale or RGB | `DCTDecode` passthrough | bytes copied verbatim — no recompression |
| JPEG, CMYK | decoded, converted to RGB, `FlateDecode` | W7003 (info); avoids Adobe APP14 inversion ambiguity (OPEN-3) |
| PNG without alpha | decoded to raw pixels, `FlateDecode` | 16-bit reduced to 8-bit with W7003 |
| PNG with alpha | as above + `SMask` (8-bit gray, FlateDecode) | permitted in PDF/A-2 |
| Other codecs in IR | rejected upstream — FS-08 only admits codecs above | |

## 7. PDF/A-2b conformance checklist

Profile selected by FS-10 §2's `--format`: `pdf` (the default) → `PdfProfile.Pdf17`, `pdfa` → `PdfProfile.PdfA2b`; `png` selects the §10 rasteriser instead and reaches no `PdfProfile` at all. FS-10 §2's option table is the canonical surface and **this front names no flag of its own**. `--pdf-profile pdf-1.7|pdf-a-2b`, which an earlier draft of this line named, has never existed on any FS-10 surface and is retired here rather than reconciled — a third spelling of a flag is not a thing to invent. The `PdfProfile` enum of §1 is what reaches the emitter.

| # | Requirement | Implementation | Acceptance |
|---|---|---|---|
| 1 | XMP metadata packet with `pdfaid:part=2`, `pdfaid:conformance=B` | always written for PdfA2b | veraPDF |
| 2 | DocInfo ↔ XMP consistency (Title, Producer, Creator, dates) | both generated from one `PdfDocMeta` | veraPDF + unit test |
| 3 | Embedded ICC sRGB OutputIntent (`GTS_PDFA1` subtype) | bundled sRGB IEC61966-2.1 profile, single OutputIntent | veraPDF |
| 4 | All fonts embedded and subset | always, both profiles (FS-06 §11) | veraPDF |
| 5 | `.notdef` glyph never referenced (ISO 19005-2 §6.2.11.8) | missing glyphs follow FS-06's gid-0 (`.notdef`) rule (FS-06 §6 step 7) in both PDF and PNG so outputs stay pixel-identical; in PdfA2b the emitter draws the last-resort font's gid-0 **outline** as path ops (identical geometry — no `Tj` reference to gid 0); W7002 | veraPDF + fixture |
| 6 | CIDSet present and correct for subset CIDFonts | generated from used-gid set | veraPDF |
| 7 | No encryption | never at M1 (OUT until legal export review) | veraPDF |
| 8 | No JS, launch actions, embedded files, annotations, AcroForms | emitter has no code paths for them | veraPDF |
| 9 | Transparency restricted to Normal blend + ca/CA + image SMask | §5, §6 | veraPDF |
| 10 | Content stream operator hygiene (no undefined operators, valid ordering) | operators generated from the §4 table only | veraPDF |

CI gate: veraPDF (approved, CI only) runs on every PdfA2b fixture and on the corpus sample; **zero** failed rules is the acceptance bar.

## 8. Determinism

With `--deterministic`:

1. `CreationDate = ModDate = 2000-01-01T00:00:00Z` in DocInfo (`D:20000101000000Z`) and XMP.
2. `DocumentId` = first 16 bytes of `SHA-256(inputBytes ∥ canonicalizedOptionsJson)`; both entries of the PDF `/ID` array are identical; XMP `xmpMM:DocumentID` is a UUID formed from the same 16 bytes with RFC 4122 version/variant bits forced, and **`xmpMM:InstanceID` is that same UUID** — the packet carries two ids and this clause now says what both of them are, because an emitter that derived only one would have to invent the other and a random one there is a run that does not reproduce. They are equal rather than separately derived because in deterministic mode a document has exactly one instance: the same input and the same options produce the same bytes, so there is no second rendition for an instance id to distinguish. That is a choice and not a deduction, and it is reversible in one place — if a consumer is ever found that needs the two to differ, the second gains a domain separator over the same 16 bytes and stays content-derived, which changes this clause and no emitter's structure. In non-deterministic mode both follow the random `DocumentId` of item 6 and are equal for the same reason. **This front neither computes that digest nor needs its definition.** `PdfDocMeta` (§1) is *handed* `byte[] DocumentId /*16 bytes*/`, so the emitter writes the bytes it is given and derives the XMP UUID from them; the formula above is a constraint on its caller. The canonicalization belongs to FS-10, which builds the options record, and **FS-10 §7.1 — "Canonical options form — `canonicalizedOptionsJson`" — defines it**: the fixed key set, ordinal-ascending key order, the value spelling per key, the three exclusion classes (stream endpoints, diagnostic destinations, presentation), and the byte form. It names this section by number as one of its two consumers, the other being the FS-09 §2 `options` object — deliberately the **same value**, so a document ID and the report that describes it cannot disagree about the run. `src/Rendlio.Engine/CanonicalOptions.cs` is its only implementation. Nothing about it is owed to this front, and nothing about it is this front's to restate: a second spelling of that operand is a second document ID. The split is stated rather than left implicit because it is what keeps every determinism child of this module independent of FS-10 §7.1 — a change there moves the ID a caller computes, under FS-10 §9, and still touches no line of this module.
3. Object numbers assigned in a fixed traversal order: catalog, XMP metadata, OutputIntent + ICC stream, ExtGStates (§5 order), fonts in `fonts[]` order (font descriptor, font file, CIDSet, ToUnicode adjacent), images in `images[]` order, then per page: page object, content stream. xref written in object-number order; no free-list reuse; single xref section, no incremental updates.
4. All streams compressed with a managed Flate implementation pinned in-tree (level 6, default strategy) — identical bytes across OS/architecture. **That implementation exists and is first-party: `src/Rendlio.Render.Pdf`'s `IFlate`, whose one implementation is `PinnedFlate`, an RFC 1951 encoder inside an RFC 1950 zlib wrapper written here.** The three phrases of the clause are now each doing work, and the record for all of them is `docs/adr/015-in-tree-flate.md`. **"Pinned in-tree" excludes the platform compressor, and that is measured rather than assumed.** `System.IO.Compression.DeflateStream` is a native zlib-ng the runtime carries, so its output is a property of the runtime: on **net8.0 — the lower of the two frameworks FS-00 §5 makes every library ship — it differs between win-x64 and linux-x64**, by 310 bytes on a page content stream and 2 on an ICC profile, which is this clause's second half failing outright and ADR-001 §2 criterion 2's "byte-level nondeterminism not controllable from our layer" exactly. It also moves with the runtime version on both platforms, and `ZLibCompressionOptions` — the only way to ask for an explicit level and strategy at all — is net9.0+, so "level 6" is not even expressible on the lower TFM. ADR-015 §A carries the four-cell table, the corpus and the runtime versions; §B carries the three alternatives and why each was refused, including the byte-pinned-assertion route this clause would otherwise have taken. **"Level 6, default strategy" is an effort setting, not a byte-compatibility claim against zlib** — nothing here promises to reproduce another implementation's output, and `FlateSettings` is the one place the level and its four parameters are written down, with this clause cited on them. What holds the guarantee is `tests/Rendlio.Render.Pdf.Tests/Fs07FlateDeterminismTests.cs`, whose pinned lengths and digests the Windows run and the Ubuntu run assert against **the same constants** — the pattern and its reasoning are `spec/fixtures/TXT/subset-determinism`'s. **That suite runs on both frameworks FS-00 §5 makes this library ship**, `net8.0` and `net10.0`, because the divergence that decided the clause is on the lower one: a pin that ran only on net10.0 would be silent on precisely the framework that made it necessary, and a TFM-conditional path through the encoder would redden nothing. **Having the seam is not the same as using it**: ADR-001 Addendum A §A.6 instruction 7 measured that PdfSharp will take a stream already deflated (`/Filter /FlateDecode` ours, `Options.NoCompression = true`), and an emitter that instead lets PdfSharp compress does not satisfy this item however good the in-tree encoder is. That is a constraint on every emitter child of this module, not a note about this one.
5. Subset tags are content-derived (FS-06 §11.5); no randomness anywhere.
6. Non-deterministic mode differs **only** in: real UTC timestamps and a crypto-random DocumentId.

Acceptance: every fixture is emitted twice in CI and byte-compared; the corpus sample is emitted on linux-x64 and win-x64 (osx-arm64 added M4) and cross-compared.

## 9. Metadata

| Field | Value |
|---|---|
| Title | Three rules, in order. `IrMeta.Title` verbatim when non-null, whatever put it there. `null` with a file input means that file's name stem, extension stripped (FS-08 §3). `null` with stdin input omits the field, there being no stem to take (OPEN-4). The stdin rule is the **null** case only: a Title that reached the IR is emitted for a piped run exactly as for a file one, which is what FS-10 §2's row for the option says from its own side |
| Producer | `Rendlio Sheets <semver>` (e.g. `Rendlio Sheets 1.0.0`) |
| Creator | `Rendlio Sheets` |
| Subject, Keywords, Author | never emitted |

**The IR carries the Title; no flag reaches the emitter.** `IrMeta.Title` is already `string?` with "null means use the filename stem" in FS-08 §3, so the value arrives through the IR and whoever fills it is upstream of this front. `--title <text>`, which an earlier draft of the Title row named, **is now an FS-10 §2 row** (RE-666) — and it landed the way RE-762 predicted it would: as a CLI surface that feeds `IrMeta.Title`, leaving this row unchanged. Nothing about the emitter moves; the flag's text becomes `IrMeta.Title` and its absence stays `null`, which is what this row already means by the filename stem. FS-10 §7.1's own row for the option records why the echo carries the flag's text rather than the resolved stem, and FS-10 OPEN-8 — which asked how a stdin run and a file run of the same bytes could both be byte-identical and carry this row's stem — **is resolved**: they cannot, so FS-10's `CLI/stdin-stdout` fixture gives both runs a Title explicitly and this row's default is left exactly where it is. Nothing above moved for it. What stays open on this front is OPEN-4, the fallback itself — what a piped run that asked for no Title should get — and the resolution is written so as not to answer that. The shipped seam says the same thing in the same words: `PdfDocMeta.Title` in `src/Rendlio.Render.Pdf/IPdfEmitter.cs` is `null` only for the third rule above. Producer and Creator are `Rendlio Sheets` per FS-00 §2, never the bare brand.

## 10. PNG output

Rasterised from the **same** `DocumentIr` via SkiaSharp — never from the PDF.

1. **Geometry.** `pxW = ceil(widthPt × dpi / 72)`, `pxH = ceil(heightPt × dpi / 72)`. `--dpi` integer, default 150, valid range 96–600 (canonical surface: FS-10 §2); out-of-range → invalid input, exit 3 (no silent clamping).
2. **Surface.** 8-bit RGBA, sRGB `SKColorSpace`; page pre-filled opaque white (`#FFFFFFFF`) — PDF pages have no intrinsic background, PNG must; no transparency option at M1. Canvas prefix: `canvas.Scale(dpi / 72f)`; IR coordinates then play back verbatim (IR is y-down like Skia — no flip needed).
3. **Encoding.** `SKPngEncoderOptions`: zlib level 6, all standard filters enabled; no `tEXt`/`tIME`/timestamp chunks. Byte-stability is guaranteed by the pinned SkiaSharp version and verified by the CI double-run and cross-OS comparisons of §8. Colour signalling — `sRGB` chunk or embedded `iCCP` profile — is **not** pinned here and is OPEN-2's; an encoder that passes no option for it ships one by omission, and the omission is stated where it is made rather than left to be discovered in the bytes.
4. **Naming.** One file per printed page. `--png-pattern` accepts tokens `{stem}` (input filename stem), `{page}` (1-based page number), `{pages}` (total page count); default pattern `{stem}-{page}.png` (canonical surface: FS-10 §2). A pattern lacking `{page}` with a multi-page document → invalid input, exit 3.

**The two settings above are written down, and today that changes no byte.** `SKPngEncoderOptions.Default` is *already* `(AllFilters, 6)` on the pinned SkiaSharp, so an emitter that passed no options at all would produce the same file and would be indistinguishable from a compliant one by inspection of its output. It would also follow SkiaSharp's default wherever a future version moved it — silently, inside a package bump, with every golden re-blessed to match. That is the failure this item exists to prevent, so the two values live in one place as named constants (`src/Rendlio.Render.Png/PngEncoding.cs`) and the assertion is on the constants rather than on the bytes; `spec/fixtures/PNG/deterministic-encode` then measures that each of them is load-bearing, by narrowing it and watching the file change. **A default that happens to match is not a setting that is pinned.**

**Byte-stability is this item's claim and not this item's evidence.** The sentence above defers to §8, and `spec/fixtures/PNG/deterministic-encode` is where that deferral is collected: two encodes of one page compared byte for byte, and a SHA-256 per page pinned as one constant that the win-x64 run and the linux-x64 run each assert against — never against each other, for the reason `spec/fixtures/TXT/subset-determinism`'s README gives. The absence of `tEXt` and `tIME` is established by walking the encoded chunk list, never by searching the file for a four-letter string that occurs inside compressed `IDAT` data by chance. A digest that moves on one platform only is a finding against the claim in this item, not a tolerance to add.

**Who writes the files — not this front.** `EndDoc()` returns `byte[]`, and the rasteriser likewise yields encoded bytes per page. FS-12 §10 makes `PartialOutputScope`/`OutputProtocol` in `src/Rendlio.Engine` the **single write site**, with the `.rendlio-partial` temp-then-rename protocol, the `CommitAll` that makes multi-page PNG output all-or-nothing, and the cleanup in the top-level `finally`. **No emitter opens a `FileStream`.** An emitter that wrote its own pages would defeat that protocol exactly: a set promoted page by page is the partial output FS-12 §10 exists to forbid. Item 4 above says what each page is called; it does not say who creates it.

## 11. Op → Skia mapping

| IR op | SkiaSharp call | Notes |
|---|---|---|
| Save | `canvas.Save()` | |
| Restore | `canvas.Restore()` | |
| ClipRect | `canvas.ClipRect(rect, SKClipOperation.Intersect, antialias: true)` | |
| FillRect | `canvas.DrawRect(rect, fillPaint)` | paint: `IsAntialias=true`, color = rgba |
| FillPath | `SKPath` (`FillType = Winding` or `EvenOdd`) → `canvas.DrawPath` | |
| StrokePath | stroke paint: `StrokeWidth=widthPt`, `SKStrokeCap` from the op's `cap`, `SKStrokeJoin` from the op's `join`, `StrokeMiter=10`, `SKPathEffect.CreateDash(dash, 0)` → `DrawPath` | constants must equal §4's PDF stroke state, and so must the cap/join mapping — value for value with §4's `J`/`j` table (OPEN-5, resolved). Nothing here is approximated, so this back-end owes no report entry |
| Line | `canvas.DrawLine` with the same stroke paint rules, at `SKStrokeCap.Butt` and `SKStrokeJoin.Miter` — the op carries neither, and §4's Line row writes the same two |
| TextRun | `SKFont` over the face for the run's `fontId` at `sizePt`, with `Hinting=None`, `Subpixel=true`, `Edging=Antialias`; positions from the shared `GlyphPlacement.Resolve` (§4); `SKTextBlobBuilder.AllocRunPos` with raw gids → `canvas.DrawTextBlob` | hinting off keeps glyph geometry identical to the PDF outlines; the face lookup is defined below the table |
| Image | `canvas.DrawImage(img, destRect, new SKSamplingOptions(SKCubicResampler.Mitchell))` | decoded once, cached per imageId; unreachable at M1 — §6 |

**The `fontId` → face lookup.** `FontResolver.GetFace(int irFontId)` in `Rendlio.Text` is the accessor: it returns the `ResolvedFont` whose `FontBytes` the `SKTypeface` is built from (FS-06 §11). An earlier draft of the table above called it `typefaceFromFontId` and defined it nowhere; that name is retired.

**The rasteriser does not take a project reference to reach it.** `Rendlio.Text` references `Rendlio.Model` and `Rendlio.Ooxml` — `src/Rendlio.Text/Rendlio.Text.csproj` states why for each — so a reference from `Rendlio.Render.Png` would hand the rasteriser a transitive path to the spreadsheet model, and FS-00 §3 R1 is that emitters know nothing about spreadsheets. The lookup is therefore taken as an **injected delegate or interface**, declared by this front over the font id and the bytes alone, and the Engine wires the resolver into it. The PDF emitter needs no equivalent: §1's `EmbedFont` already hands it the subset bytes, for the same reason. The shipped seam is `IFontFaceSource` in `src/Rendlio.Render.Png/IFontFaceSource.cs`, and `RasterisePage` takes it as an argument: the overload without one refuses a `text` op rather than drawing it in some other face.

**Two cells of the TextRun row name Skia's own spelling, and SkiaSharp renamed both.** `AllocRunPos` and `DrawTextBlob` are the C++ entry points; the pinned SkiaSharp 3.119 (ADR-012, `Directory.Packages.props`) reaches the same two as `SKTextBlobBuilder.AllocatePositionedRun` and `SKCanvas.DrawText(SKTextBlob, …)`. The row is left in Skia's vocabulary because that is what makes it a requirement rather than a binding — the requirement is a positioned run of raw gids and a blob draw, and a managed wrapper that renames a method has changed nothing about either. Recorded here so a reader who greps the package for `AllocRunPos` and finds nothing knows which of the two moved.

## 12. Size budget

After `EndDoc`, if the PDF byte length exceeds 50 MB (52,428,800 bytes) emit W7001 (warn, once) with the actual size; the file is still written (exit code unaffected — warnings map to exit 1 per the shared contract only via the normal warning rules). The measurement is over the `byte[]` `EndDoc` returned, and "still written" is FS-12 §10's `PartialOutputScope` promoting it — this front hands over bytes and writes no file (§10). The budget is a report entry, never a refusal to emit.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-PDF-17 | PDF 1.7 baseline output | M1 |
| F-PDF-a2b | PDF/A-2b profile, veraPDF-clean | M1 |
| F-PDF-tounicode | ToUnicode CMaps for text extraction | M1 |
| F-PDF-outputintent | Embedded ICC sRGB OutputIntent | M1 |
| F-PDF-embed-subset | Font embedding with deterministic subsets | M1 |
| F-PDF-alpha | Alpha via shared ExtGStates, Normal blend only | M1 |
| F-PDF-images | Image XObjects (DCT passthrough / Flate) | M1S |
| F-PDF-deterministic | Deterministic output mode | M1 |
| F-PDF-metadata | DocInfo + XMP metadata rules | M1 |
| F-PDF-size-budget | 50 MB output warning | M1 |
| F-PDF-encryption | PDF encryption | OUT |
| F-PDF-annotations | Annotations/forms/JS/embedded files | OUT |
| F-PNG-raster | Per-page PNG from shared IR | M1 |
| F-PNG-dpi | --dpi 96–600 (default 150) | M1 |
| F-PNG-naming | {stem}-{page}.png default + --png-pattern tokens | M1 |

## Warning codes

| Code | Severity | Message template | When |
|---|---|---|---|
| W7001 | warn | Output PDF is {sizeMB} MB (budget 50 MB); consider --dpi/image-heavy input review. | PDF bytes > 50 MB |
| W7002 | info | {count} missing glyph(s) drawn as placeholder boxes to satisfy PDF/A-2b (.notdef forbidden). | PdfA2b + missing glyphs |
| W7003 | info | Image '{id}' transcoded ({from} → {to}). | CMYK JPEG, 16-bit PNG, or other §6 transcode |

## Fixtures

| Fixture id | Exercises | Key assertions |
|---|---|---|
| PDF/min-text | §4 TextRun path, ToUnicode | PdfPig-extracted text equals source string exactly |
| PDF/deterministic-double-run | §8 | two invocations → byte-identical PDF; /ID matches SHA-256 rule |
| PDF/a2b-verapdf | §7 rows 1–10 | veraPDF reports 0 failed rules |
| PDF/a2b-notdef-tofu | §7 row 5 | no gid-0 `Tj` reference; W7002 emitted; drawn outline pixel-identical to the PNG's gid-0 render (FS-06 §6 step 7) |
| PDF/alpha-extgstate | §5; §4's `[gs]` prefix on FillRect, FillPath, StrokePath and Line | one ExtGState per distinct alpha, ascending names; every translucent paint row carries its own `gs` and an opaque one carries none |
| PDF/clip-nesting | Save/ClipRect/Restore | q/W n/Q sequence matches golden content stream |
| PDF/dash-strokes | §4 stroke state, and the `FillPath` row | dash array in content stream matches table; a solid stroke emits `[] 0 d` and a solid one after a dashed one is solid; all three `cap` and all three `join` values present, each written as §4's `J`/`j` operand for the value the op carries; a `line` op emits `0 J 0 j`; `evenodd` emits `f*` over a self-intersecting subpath, so it is distinguishable from `f` in the raster and not only in the text |
| PDF/image-jpeg-passthrough | §6 row 1 | DCT stream bytes identical to source JPEG |
| PDF/image-png-alpha | §6 row 4 | SMask present, veraPDF clean under PdfA2b |
| PDF/size-budget | §12 | 51 MB synthetic output → W7001 |
| PNG/dpi-scaling | §10.1 | 96 vs 300 dpi pixel dimensions per formula; dpi=601 → exit 3 |
| PNG/text-placement | shared `GlyphPlacement`; §11 TextRun | per-glyph absolute positions match §4's formula including a non-zero `dy`; raster is byte-stable |
| PNG/deterministic-encode | §10.3 | double-run byte-identical; no tIME/tEXt chunks |
| PNG/pattern-naming | §10.4 | {stem}-{page} names; missing {page} multi-page → exit 3 |
| PNG/pdf-raster-agreement | shared GlyphPlacement; §4/§11 cap+join agreement | PNG at 600 dpi vs rasterised PDF page: pixel diff below harness threshold, over a display list carrying all three `cap` and all three `join` values — the pair of tables above agrees only if the two back-ends draw each of the six the same way |

**These are *emitter* fixtures, and their input is not a workbook.** §1 states the PDF emitter's
contract over a `DocumentIr` and §10 rasterises PNG from the same one, never from the PDF, so every
row above except `PDF/size-budget` carries a hand-authored display list as `input.ir.json`,
canonical per FS-08 §6 — the fixture kind, its REG004 slot and the decision behind both are
`docs/FEATURE-REGISTRY-TOOLING.md` §6.5 and §13. `PDF/size-budget` is the exception: a 51 MB
synthetic output is a *generated* fixture and carries `gen.json` (FS-12 §Fixtures). The worked
example is `spec/fixtures/PNG/dpi-scaling/`.

## Traceability

| URS requirement | Covered by |
|---|---|
| URS-OUT-01 (PDF 1.7 print-faithful output) | §1, §3–§6 |
| URS-OUT-02 (PDF/A-2b conformance) | §7 |
| URS-OUT-03 (PNG output) | §10–§11 |
| URS-OUT-04 (deterministic output mode) | §8, §10.3 |
| URS-OUT-05 (text extraction fidelity) | §4 ToUnicode |
| URS-RPT-01 (honest reporting of approximations) | Warning codes, §6, §7 row 5 |
| URS-SEC-02 (no phone-home; self-contained emission) | §7 row 3 bundled ICC, §8.4 pinned Flate |

Exact URS clause numbers are bound in the FS-00 traceability matrix; IDs above use FS-00's naming scheme.

## Open decisions

Every row carries an **owner** and a **state**. The owner is the front — and, where one is filed, the tracked item — that answers it; a row left un-owned is the defect, not a row left open. A row in **documented-fallback** state has a rule this module already follows, so no child is blocked on it; the fallback is marked as one and is never the answer.

**The state vocabulary is four words, and a row's state cell names one of them.** `Open` — nobody has the answer yet. `Provisional` — a value is in force and the row says what evidence may close it. `Dormant` — the rule stands and no M1 code path reaches it. `Resolved` — the question has an answer, encoded here and in whatever record the Discovery column names; the row stays, struck through nowhere, because a deleted row takes its evidence with it. The list is held to this legend by an executable assertion rather than by habit, so adding a fifth word is an edit here first.

| # | Decision | Owner | State | Discovery task |
|---|---|---|---|---|
| OPEN-1 | Can PdfSharp 6.2 host our no-renumber subset + content-hash tag contract byte-exactly? | This front — the ADR-001 spike answered it; the two verdicts now belong to the emitter children that inherit Addendum A §A.6's instructions | **Resolved for criteria 2 and 3**, which is what this row asked, so the §2 review checkpoint has its input. **Criterion 3 (subsetting): pass, clean.** The `FontFile2` stream is byte-identical to `FontSubset.SubsetBytes` at the `/Length1` we declare and `/BaseFont` is `TAG+Family` verbatim, on win-x64 and linux-x64 — because §2's arrangement (raw operator text, PdfSharp for object/xref/serialisation only) never enters PdfSharp's font machinery, so it neither re-subsets nor re-orders tables nor objects to empty `glyf` records at their original ids. **Criterion 2 (determinism): pass with a named workaround in the emitter layer.** Object ordering (§8.3), stream encoding (§8.4) and the xref — the three the criterion names — are all ours to drive, and dictionary keys come out in insertion order. The one thing that is not is PdfSharp's self-generated XMP packet, whose two `xmpMM` ids are freshly random per save and which the public API cannot displace; a `uuid:` literal is a fixed 41 characters, so `EndDoc()` overwrites them after the save without moving a byte or invalidating an xref offset. With that fixup one document is byte-identical across two emissions, two processes, three cultures and both platforms. | **Done.** Instrument: a console probe over `spec/fixtures/TXT/subset-determinism`'s real subset, run on win-x64 and, through `tools/linux-gate`, on linux-x64. The table, the verdicts, the nine instructions the emitter children inherit and the reason the probe is not committed are Addendum A of `docs/adr/001-pdf-emitter-pdfsharp.md`. **Read §A.7 before writing a `PackageReference`**: nothing in the tree referenced PdfSharp before this spike, and adding it anywhere — `src/`, `tests/` or `tools/` — reds the dependency gate seven ways over transitive packages its nuspec makes mandatory. That is a containment decision, not a licence one, and it blocked the emitter children until it was settled. **Settled 2026-11-06**: re-measured at 38 errors on the grown graph rather than the seven above, resolved as §A.7's option 1 — the pins moved out of the two `apps/`-labelled groups, the six `Microsoft.Extensions.*` rows plus new rows for `System.Security.Cryptography.Pkcs` and `System.Diagnostics.DiagnosticSource` now name the engine, and §A.7's closing note is the record. The reference itself is still the emitter child's to add. **Two things it deliberately did not settle**, both criterion 1's and neither blocking a child of this module: PdfSharp rewrites `/Producer` to its own name against §9's row, and the packet the catalog points at carries no `pdfaid` against §7 row 1. Both are reachable by the same length-preserving post-save technique — Addendum A's arm 7 measures the `/Producer` half working — but the XMP half needs a size bound nobody has measured, and if it cannot be relied on the M1 response is scope-shaped: a documented PdfA2b limitation plus a warning, never a silent workaround. |
| OPEN-2 | PNG colour signalling: `sRGB` chunk vs embedded `iCCP` profile | This front — the PNG-encoding child, which has landed and left the row open | **Provisional, and the variant in force is now named rather than merely unspecified.** §10.3 pins the encoder options and deliberately pins neither variant, so an encoder ships one by omission — and the encoder has shipped: SkiaSharp 3.119.0 writes a 1-byte `sRGB` chunk with rendering intent 0, alongside an `sBIT` chunk and no `iCCP`, for the sRGB `SKColorSpace` surface §10.2 specifies. That is the documented fallback, recorded as one in `spec/fixtures/PNG/deterministic-encode/README.md` and asserted by name and payload so it can never move silently. **It must not be closed by observing whichever the encoder happens to emit** — only the discovery evidence in the next column closes it, and the assertion is a change detector on a fallback rather than the answer to this row. | Encode both; verify rendering in Chrome, Firefox, Windows Photos, macOS Preview; pick the variant with consistent colour and smaller size; pin in §10.3. |
| OPEN-3 | CMYK JPEG handling: transcode (current rule) vs DCT passthrough with /Decode inversion | This front — the images child | **Dormant** while images are out of M1. §6 row 2's transcode rule stands and no M1 code path reaches it (OPEN-7); the row wakes with F-PDF-images at M1S. | Survey corpus for CMYK JPEG frequency; test Adobe APP14 variants in Acrobat/Chrome; keep transcode if frequency <1% or passthrough proves ambiguous. |
| OPEN-4 | Title fallback for stdin input (currently omitted) | This front — the metadata child. The flag half was FS-10's, filed as RE-762, and is **closed** | **Open — and only the half this front owns still is.** The two halves separated cleanly and one has landed: whether a `--title` flag exists at all was FS-10's, the answer is yes (FS-10 §2 publishes the row), and so a piped run *can* be given a Title. That closes FS-10 OPEN-8 on FS-10's side and it closes nothing here, exactly as this row said neither answer would force the other. What is still open is the fallback: what a stdin run that asked for no Title should get. §9's third rule omits the field meanwhile. | Confirm downstream tooling (indexers, DMS) behaviour with absent Title; if problematic, define constant fallback and update §9's third rule. Note what the flag's arrival did **not** change here — a user who wants a Title on a piped run now has a way to ask for one, so the case this row is about narrowed to the user who did not ask, which is the case a constant fallback would serve and the reason to keep asking. |
| OPEN-5 | Line caps and joins. FS-08 §3.1 admits `cap ∈ {butt, round, square}` and `join ∈ {miter, round, bevel}`, and `Rendlio.Ir` ships all six (`IrLineCap`/`IrLineJoin`, round-tripped by the canonical writer whenever non-default) — yet §4 and §11 fixed butt, miter and miter limit 10 for **both** back-ends. Do the emitters honour all six, or is the narrowing stated and reported? | This front — both emitter children together, since §11's constants are required to equal §4's; filed as RE-764, which answered it | **Resolved: the emitters honour all six.** §4's stroke row writes the op's `cap` and `join` as its `J` and `j` operands and §11's raster paint takes the matching `SKStrokeCap`/`SKStrokeJoin`; the miter limit and the dash phase stay fixed, because FS-08 §3.1 puts neither on either op. **The `approximated` entry this row used to hold open is gone with the narrowing that owed it**, and so is the obligation to allocate its feature row and `W7xxx` code — `spec/features.yaml` still has no stroke-cap row and §4's warning-code table still stops at W7003, deliberately, because nothing raises an entry. FS-00 §10 is satisfied by removing the deviation rather than by reporting it. `line` is unchanged and takes §3.1's `strokePath` defaults, butt and miter, which `EmitterStrokeState.LineOpCap`/`.LineOpJoin` hold for both back-ends. | Not an Excel question; settled by choosing, and these are the three facts it was chosen on. **(1) Neither back-end has a value it cannot draw.** `IrLineCap` declares butt, round, square and `IrLineJoin` miter, round, bevel, in exactly the order ISO 32000-1 §8.4.3.3 and §8.4.3.4 enumerate the `J` and `j` operands and exactly the order `SKStrokeCap`/`SKStrokeJoin` declare theirs — so the mapping in §4 is total, and honouring it costs each back-end a call site rather than a table. **(2) The seam cost this row used to price had already been paid:** §1's `void StrokePath(IReadOnlyList<IrPathSeg> path, uint rgba, double widthPt, IReadOnlyList<double>? dash, IrLineCap cap, IrLineJoin join)` carries both, because FS-08 §3.1 puts them on the op and §1 binds to FS-08's declarations rather than restating them (§1 consequence 4), so no implementation of the frozen interface moved with this answer. **(3) Narrowing was the more expensive branch, not the cheaper one.** It would have cost a permanent feature row, a permanent warning code, and an `approximated` entry raised per op in both back-ends — which also needs a `ReportLocation`, and FS-08 §2 rule 1 keeps the sheet, ref and objectId a `ReportLocation` needs off the IR, the same gap that keeps OPEN-7's image entry unraisable. It would have bought a rendering engine that permanently declines to draw a field its own frozen contract admits, validates and round-trips, and that a second implementation of §1 — writable against nothing above stage 6 — can already read. What is owed instead is pixels: `PDF/dash-strokes` and `PNG/pdf-raster-agreement` carry all six values and must still agree, which those two rows now say. `line` needed nothing on either branch. **FS-08's op table is frozen and was not the thing that moved.** |
| OPEN-6 | **The question as filed, and the tree as it stood when it was asked** — §1's declaration and FS-06 §11.6 have both moved since, and the State cell beside this one is what is true now. §4's `TJ` rule and the CIDFont `/W` array both need the font's own advance per gid, and no handoff carries it. FS-06 §11.6 hands over exactly four members — subset bytes, tag, used gids, `gid → unicode` — and §1's `EmbedFont` takes exactly those. **So where does the advance come from?** | FS-06 — it owns what §11.6 hands over, the same argument §11.6 already makes for the subset tag; filed as RE-765 | **Resolved (RE-765): candidate (a).** FS-06 §11.6 now hands over a fifth member — a `gid → advance` map in font design units, total over the retained gid set, with the face's `unitsPerEm` beside it — and §1's `EmbedFont` takes both. §4 states what each is used for and in which order: `/W` is `advance × 1000 / unitsPerEm`, and `nominalAdvance` is derived from the `/W` value actually written, so the adjustment corrects against the width the viewer will apply. The fallback this row held — every glyph positioned from `GlyphPlacement.Resolve` — is no longer the rule; it remains exact, so an emitter child may still ship it first, but the `TJ` compaction and the `/W` values are no longer waiting on anything. | Not an Excel question; it was settled by choosing, and the reasoning is recorded in FS-06 §11.6 rather than here — it is that front's clause. Of the three candidates, (b) `InternalsVisibleTo` was never available: §1 puts `Rendlio.Render.Pdf` on `Rendlio.Ir` and `Rendlio.Report` alone and never on `Rendlio.Text`, and a visibility grant does not create the reference it presupposes. (c) — the emitter parsing `hmtx`/`head` itself — is a second sfnt reader in a tree that has one, two implementations of one format free to disagree about a face both fronts have to agree on. (a) leaves exactly one reader, and it is the argument §11.6 already makes for the subset tag. **Exactly one sfnt reader exists in the tree**, `Rendlio.Text`'s, and nothing here adds a second. |
| OPEN-7 | What does an M1 emitter do when it meets an `image` op? Images are M1S, yet `image` is one of FS-08 §3.1's frozen ops and `spec/fixtures/IR/zorder-standard` already carries one. | This front — the M1 emitter children now, the M1S images child at closure | **Open, documented fallback in force** (§6): the op is not drawn, and the occurrence is recorded through `ReportBuilder` at the moment of decision as `unsupported` for `F-PDF-images` with `count ≥ 1`, which is exit 2 per FS-10 §4. Neither an invented behaviour nor a silent skip. | Closed by F-PDF-images landing at M1S, when §6's table becomes reachable and the fallback is replaced by the real path. Until then the only thing left to decide is the W7xxx code for the report entry, which lands with the emitter that raises it. |
| OPEN-8 | The written form of a geometry operand in a content stream. §5 fixes colour components at four decimal places; §3 says IR coordinates are "written verbatim" after the flip prefix and fixes no digit count. So the digits a coordinate reaches the stream with are unstated — while §8 requires the bytes to be identical across runs, cultures and platforms, and ISO 32000-1 §7.3.3 admits neither an exponent nor a culture-dependent separator. | This front — the emitter children jointly; first written down by the child that landed §3's prefix and §4's first four rows | **Provisional**, and the value in force is derived rather than chosen: FS-08 §6.1 rule 6's number contract — round half-to-even at 1e-4 on the binary64 value, normalise `-0` to `0`, shortest round-trip digits written positionally — implemented once as `PdfOperands.Coordinate` and pinned by `spec/fixtures/PDF/clip-nesting`. The derivation is the reason it is not a guess: 1e-4 is already the quantum a point value carries in a canonical IR document, so the operand and the `input.ir.json` a reader compares it against agree digit for digit, and the emission introduces no deviation of its own. What is open is whether §3 should **state** the form rather than leave it derived, and whether any later row of §4 wants finer resolution than the IR itself carries. | Not an Excel question; settled by writing the form into §3 once the path, stroke and text rows have confirmed it serves them too. If one of them needs sub-1e-4 resolution the question moves to FS-08 rather than staying here — the IR would then be rounding away something a content stream could carry, which is IR change control (FS-08 §2 rule 4) and not an emitter's to decide. |
| OPEN-9 | §10.4 lists the three tokens `--png-pattern` accepts and says nothing about a fourth. Is `{sheet}` — or `{Page}`, or an unclosed `{` — literal text in the file name, or invalid input? | This front — the PNG naming child, which ships the fallback | **Open, documented fallback in force:** a `{` must open one of the three tokens; anything else is invalid input, exit 3, quoting the run it refused. The conservative branch, and the same one FS-10 OPEN-9 took for a combination it could not compose: a refusal widens into acceptance later without breaking a promise, while a literal reading that narrowed later would break every name already in use — and a silently literal `{Page}` is a typo the user first meets as a file named after it. A `}` outside a token closes nothing and stays ordinary text. | Not an Excel question; it is settled by choosing, and the only thing the refusal costs is a literal brace in a file name. Ask an early user whether any naming scheme wants one; if none does, this is the answer and the row is `Resolved` as it stands, and if one does the answer is an escape spelling, which widens. Implemented in `src/Rendlio.Render.Png/PngNamePattern.cs` and pinned by `tests/Rendlio.Render.Png.Tests/PngNamePatternTests.cs`. |
| OPEN-10 | §10.4 makes `{page}` "the 1-based page number" and fixes no width, so page 9 of 100 is `9` and sorts after `10` in every file browser. Zero-padded to the width of `{pages}`, or not? | This front — the PNG naming child | **Open, documented fallback in force:** the literal reading — the decimal digits of the number, invariant, and nothing else. It is what the words say; the sort order is the cost, and it is why the row is open rather than closed by the reading. | Not an Excel question. Two ways out if the sort order proves to matter: pad `{page}` to the width of the document's page count, which changes names and has to be taken before M1 ships or not at all; or add a second, padded token and leave `{page}` alone, which widens and can be taken at any time. Ask the early users who script over the output which they would rather have. |
| OPEN-11 | An expansion is a name, not a path. §10.4 says nothing about a pattern carrying `/` or `\`, being rooted, escaping the output directory with `..`, or being empty. Where is a name checked for being usable as one? | This front for the pattern; FS-12 §10 for the write site, which is where the answer binds | **Open, documented fallback in force:** the expansion is textual and platform-independent — every character outside a token is copied verbatim, so a separator survives into the name and nothing here interprets it. Deliberately not decided here: `\` separates on one platform and is an ordinary name character on the other, so a refusal written into this front would make the engine's answer depend on its host, which FS-00 §3 R4 forbids. **Collision is not part of what is open.** §10.4's own refusal settles it: `{page}` is injective over the pages and every other segment is constant, and a pattern without `{page}` never reaches a multi-page expansion — so no two pages of one document can be handed the same name, case-folded or not. | Settled where a name becomes a path. §10 already routes every byte through FS-12 §10's single write site, which already compares output paths case-insensitively and already refuses one carrying the `.rendlio-partial` suffix; whether it also refuses a name that escapes the output directory, and whether it creates the directories a name implies, is one question and belongs in that protocol beside them. |
| OPEN-12 | The written form of `{sizeMB}` in W7001. §12 fixes the threshold in bytes and the warning table prints the budget beside the size as the integer `50 MB`, but neither states how many decimal places the size takes nor which way it rounds — and the sentence is a claim that the budget was *exceeded*, so a form that can render a breach as `50.0 MB (budget 50 MB)` denies itself. | This front — the size-budget child, which is where the operand is first written | **Provisional**, and the value in force is derived rather than chosen: **one decimal place, rounded up, invariant culture**, implemented once as `PdfSizeBudget.Megabytes`. One place is the fewest that separates a breach from the integer budget printed next to it. Up is the only direction that cannot render a breach as within budget — at one place, rounding to nearest reads `50.0` for every document up to 52,481,228 bytes — and it costs an overstatement below 0.1 MB, which the two properties pinned in `tests/Rendlio.Render.Pdf.Tests/PdfSizeBudgetTests.cs` bound from both sides: the figure never falls below the measured size and never exceeds it by a tenth. Invariant culture for the reason §8 already gives every other operand. | Not an Excel question; settled by writing the form into §12 once a second W7xxx wants a size in its wording, so the two agree by construction rather than by each deriving it. Until then the derivation above is the answer and the row is what stops it being re-derived differently — the same shape as OPEN-8, and for the same reason. |
| OPEN-13 | An **opaque** paint op that follows a translucent one in the same graphics-state scope. §4 writes a `gs` "only when alpha < 255" and §5 mints an `ExtGState` only for alphas below 255, so an opaque op has no object to name and inherits whatever `ca`/`CA` the last `gs` established. Two adjacent `fillRect`s — the first translucent, the second opaque — therefore paint the second one translucent, from a display list FS-08 §3.1 admits and `IrValidator` accepts. §5 does not say what re-establishes full opacity, and no `q`/`Q` is implied: FS-08 §5 puts ops in array order and wraps none of them. | This front — the emitter children jointly; raised by the child that landed §5's alpha, and answerable only for all four `[gs]` rows of §4 at once, since whatever the answer is it is written the same way for a fill, a stroke and a text run | **Open, documented fallback in force:** the emitter writes §4 and §5 verbatim — no `gs` for alpha 255, one shared state per distinct alpha below it — and **refuses** the sequence rather than inferring a rule for it (`PdfContentWriter.EstablishAlpha`; the message names this row). A refusal is diagnosable and a page that is quietly half-transparent is not, and FS-00 §10 forbids the silent approximation that painting it opaque would be. The guard is per graphics-state scope, not per page, because a `q`/`Q` pair around the translucent op restores the alpha properly and is accepted. Nothing in the tree reaches the refusal: of FS-08 §4's producers of alpha, chart elements are unimplemented. Only a hand-authored display list can paint a translucent op at all today. `spec/fixtures/PDF/alpha-extgstate` paints its opaque fill first for this reason, and says so. | Not an Excel question; settled by choosing, and the three candidates are already visible. **(a)** Mint a state for alpha 255 as well and write a `gs` before every paint op — one rule, no state to track, and it contradicts §5's "< 255" and §4's "only when alpha < 255", so it is an edit to both clauses rather than an implementation of them. **(b)** Emit `q`/`Q` around each translucent paint op — needs no new object and no clause change, but adds two operators §4's rows do not show and makes the operator count of a page a function of its alphas. **(c)** State in §4 that a producer must wrap a translucent op itself, which moves the obligation onto FS-08 §5's z-order contract and makes today's refusal the permanent rule. Whichever is chosen, §11's raster path has the same question and must take the same answer — its paint object carries its own alpha per op, so (a) is free there and (b) is not, which is a reason to decide the two together rather than in whichever back-end lands first. |

### Filed to other fronts

Three questions were filed out of this reconciliation, and none of them blocks a child of this module: each has a rule in force meanwhile, recorded where it applies. Two are for another front to answer; RE-764 is this module's own and is tabled here because the reconciliation is what raised it. **All three are now answered** — RE-762's, RE-764's and RE-765's rows below record the answer rather than the question, because a table describing a gap that has been closed is the drift this reconciliation exists to prevent.

| Item | Owner front | The claim it reconciles | Where this module records it |
|---|---|---|---|
| RE-762 | FS-10 | §9's Title row named `--title <text>`; FS-10 §2's `convert` table had no such option. **Answered: RE-666 added the row to FS-10 §2**, exactly as this item said it would land — an FS-10 surface feeding `IrMeta.Title`, with §9 unchanged. The item then closed the collision the new row exposed, FS-10 OPEN-8, on FS-10's side, and reconciled the surfaces that state the Title rule: §9's row here, FS-10 §2/§7.1, `PdfDocMeta`'s remarks in `src/Rendlio.Render.Pdf/IPdfEmitter.cs`, and — the seam the request arrives on — `ConvertOptions.Title`'s remarks in `src/Rendlio.Engine/ConvertOptions.cs`. **The list carries no count on purpose:** it was written as three and this same item then edited a fourth, and `CanonicalOptions.TitleKey` in `src/Rendlio.Engine/CanonicalOptions.cs` — which states the echo half of the same rule and needed no edit — is why a fixed four would go stale as readily. What a reader needs from this cell is which surfaces move together, not how many there are | §9's row, which now spells the rule as three ordered cases; §9's paragraph, which states the row landed and OPEN-8 resolved — and OPEN-4, whose flag half closes with it and whose stdin fallback is still this front's |
| RE-764 | FS-07 (this module) | §4 and §11 fixed butt caps and miter joins; FS-08 §3.1 admits three of each. **Answered: both back-ends honour all six** — §4 writes the op's `cap`/`join` as its `J`/`j` operands, §11 takes the matching `SKStrokeCap`/`SKStrokeJoin`, and the `approximated` entry the narrowing owed is gone with it | OPEN-5, resolved |
| RE-765 | FS-06 | §4's `nominalAdvance` had no source in FS-06 §11.6's four-member handoff. **Answered: §11.6 now hands over a fifth member** — `gid → advance` in design units with the face's `unitsPerEm` — and §1's `EmbedFont` takes both; §4 states the `/W` scaling and derives `nominalAdvance` from the value written | OPEN-6, now Resolved — and §1's declaration and §4's rule, which moved with it |

A fourth — RE-763, `canonicalizedOptionsJson` — was filed and is **cancelled**: it looked undefined and is not. FS-10 §7.1 defines it and `src/Rendlio.Engine/CanonicalOptions.cs` implements it, both landed before this reconciliation began. Left standing it would have had a second definition of that operand written, which is two document IDs — the exact failure this reconciliation exists to prevent. §8.2 cites §7.1 instead. Recorded here rather than dropped silently, because "no gap after all" is an outcome a reconciliation must be able to reach, and because the id is quoted elsewhere.
</content>
