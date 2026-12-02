# ADR-020 — FS-01 §2.1.1's SVG translator is written in this repository, not taken from a package

**Status:** accepted (no code yet — the translator and its pipeline wiring are two dependent children of RE-1226)
**Context:** FS-01 §2.1.1 "SVG pictures" (the construct table this decision serves), FS-08 §3.1 (the
frozen IR path grammar — M/L/C/Z) and §3.2 (no transforms, no gradients, no transparency groups),
FS-08 §2 rule 4 / FS-00 §14 (the IR is frozen at 1.0), FS-00 §5 (TFMs; licence policy; vendored
assets), FS-12 §4 (hardened XML through `GuardedXml`) and §14 (fuzzing), `docs/DEVELOPMENT.md` §5
(dependency and vendoring record) and §6 (platform-sensitivity gate), ADR-015 (the precedent for
writing a component first-party rather than taking it), ADR-007 (`tools/licence-gate`)
**Evidence:** [`docs/internal/oracle-probes/FS-01-svg-pictures.md`](../internal/oracle-probes/FS-01-svg-pictures.md)

## Decision

**The SVG→IR translator behind FS-01 §2.1.1 is first-party code in `src/Rendlio.Layout`.** It reads
the `asvg:svgBlip` part through `GuardedXml` and emits `fillPath` / `strokePath` / `clipRect` /
`fillRect` ops into the existing IR. It implements the **subset FS-01 §2.1.1's construct table names**
and nothing beyond it.

**No dependency is added and none is vendored.** There is no new `PackageReference`, no
`spec/dependency-policy.json` row, no `vendoredAssets` component, no SBOM entry: there is no
third-party component, so `tools/licence-gate` has nothing new to see. That is a *consequence* of the
decision, not a way around the policy — §B rejects each candidate on its own terms, and the licence
objection in §B.1 would not have been survivable in any case.

**The code is written from the W3C SVG 1.1 Second Edition and SVG 2 recommendations and from CSS
Selectors Level 3.** No code from Aspose, GemBox, Syncfusion, IronPDF or any other non-permissive
project is read, ported or paraphrased, and neither is `Svg.Custom`'s or svg-net's — §B.1's whole
point is that the MS-PL source stays unopened.

**One rule in the table is not in any specification and its source is named where it is
implemented.** `MsftOfcThm_*` class names are an Office theme hook, measured in the probe record §5.4
and resolved through FS-01 §6.7.2's existing theme machinery. It is not SVG; it is DrawingML wearing
a CSS class selector, and it is why FS-01 rather than a library owns this front.

---

## A. The measurement this rests on

The probe record is the measurement and is not restated here. Four of its readings decided this ADR,
and they are the four a reader should check before believing §B or §C:

1. **Office writes a path grammar identical to the IR's.** Over 35 Microsoft templates, `path/@d`
   uses `C` (1 052), `L` (617), `M` (457) and `Z` (457) — **no arcs, no quadratics, no shorthands,
   no relative commands**. FS-08 §3.1's `IrPathSeg` is `M`, `L`, `C`, `Z`. The two grammars are the
   same grammar. Record §3.3.
2. **Office duplicates every resolved CSS declaration onto the element as a presentation
   attribute.** Both in the files Excel writes here and in Microsoft's own templates
   (`class="MsftOfcThm_Accent1_Fill_v2" … fill="#1309A8" fill-opacity="1"`). A translator that never
   implements a cascade still reads every colour the file declares. Record §5.3.
3. **Excel's own exporter keeps SVG as vectors for fourteen of sixteen constructs** — thirteen with
   no raster on the page at all, and a fourteenth whose paths are drawn beside a raster of the one
   sub-tree it could not express. Where it cannot, it re-renders that sub-tree at export time rather
   than drawing the package's PNG fallback. Record §5 and §5.1.
4. **The constructs no permissive-licensed managed library would save us implementing are the
   constructs that do not appear in the population**: no gradients, no `clipPath`, no `filter`, no
   `mask`, no `use`/`symbol`, no `image`, no `pattern`, and `stroke: none` in all 66 of its
   appearances. Record §3.2 and §3.3.

Reading 1 and reading 4 together are the estimate. What a library would buy is the SVG *renderer*;
what FS-01 §2.1.1 needs is a **translator into a nine-op display list that has no transforms, no
gradients and no transparency groups**, over a grammar the population reduces to four commands.

---

## B. Why this rather than the alternatives

The survey was conducted from nuspec metadata, declared licences and package documentation. No
competitor product was installed, opened, or had its EULA accepted; no MS-PL source file was read.

### B.1 `Svg.Skia` / `Svg.Model` / `Svg.Custom` / `ShimSkiaSharp` — rejected on licence

| package | version | declared licence | dependencies |
|---|---|---|---|
| `Svg.Skia` | 5.2.3 | **MIT** | `Svg.Custom`, `Svg.Model`, `Svg.SceneGraph`, `Svg.Animation`, `SkiaSharp`, `HarfBuzzSharp` (+ three native-asset packages) |
| `Svg.Model` | 5.2.3 | **MIT** | `ShimSkiaSharp`, **`Svg.Custom`** |
| `ShimSkiaSharp` | 5.2.3 | MIT | none |
| **`Svg.Custom`** | 5.2.3 | **MS-PL** | `ExCSS`, `System.Memory` |

`Svg.Custom` is where the SVG document model actually lives, and it is **MS-PL** — a fork of
svg-net's `Svg` (itself MS-PL, §B.2). MS-PL is not on FS-00 §5's allow-list and is not in
`spec/dependency-policy.json`'s `allowedLicences`, so `tools/licence-gate` refuses it on the pin and
again on the restored nuspec. The MIT badge on `Svg.Skia` and `Svg.Model` is the licence of the
wrapper, not of the closure they drag in; `CentralPackageTransitivePinningEnabled` is on precisely so
that distinction is visible at the pin.

**Widening the allow-list is possible and is not recommended.** It would need its own argued ADR, on
the model of ADR-016 (CC0-1.0) and ADR-017 (Unicode-3.0), and the argument would have to survive
MS-PL §3(D): *"If you distribute any portion of the software in source code form, you may do so only
under this license."* That is a share-alike-shaped condition on source redistribution. This
repository is the product's source, this is where a vendored component would live, and
`spec/dependency-policy.json` bans `CC-BY-SA-*` for a reason of the same family. We would be asking
for an exception whose shape the policy already refuses, for a component §A says we do not need.

**And the licence is not the only objection.** `Svg.Skia`'s output is a Skia scene graph. Even taken,
it would still have to be walked and translated into IR ops, which is most of the work in §C; and it
brings `HarfBuzzSharp` native assets for three platforms into a package we ship for the sake of a
`<text>` element FS-01 §2.1.1 grades `approximated` anyway.

### B.2 svg-net `Svg` — rejected on licence, and on the platform

`Svg` 3.4.8, declared **MS-PL**, project `https://github.com/svg-net/SVG`. Same §B.1 licence
objection at the root rather than through a fork. Independently disqualifying: its `net8.0`/`net9.0`
dependencies are `ExCSS` and **`System.Drawing.Common`**, which from .NET 6 is Windows-only and
throws `PlatformNotSupportedException` elsewhere. `docs/DEVELOPMENT.md` §6's platform-sensitivity
gate exists for smaller hazards than a rendering dependency that cannot run on the Linux leg at all.

### B.3 `SkiaSharp.Extended.Svg` — rejected on the API, and it is gone

MIT, and the one candidate with no licence problem. Rejected on two counts. It is **deprecated**:
`mono/SkiaSharp.Extended` publishes an SVG migration guide pointing at `Svg.Skia`, the package id no
longer resolves on nuget.org, and its last shipped build calls `SKMatrix.MakeTranslation`, removed
from SkiaSharp 3.x — the version this repository pins (`SkiaSharp` 3.119.0). And its API is
`SKSvg.Load(...)` → an `SKPicture`, a recorded command list that managed code **cannot enumerate**.
There is no route from an `SKPicture` to a list of path segments without replaying it into a custom
`SKCanvas` subclass, which SkiaSharp does not offer. A component that can only be *played back into a
surface* is a rasteriser, and a rasteriser is exactly what FS-08's IR must not be handed.

### B.4 `SharpVectors` — permissive, and Windows-only

`SharpVectors.Reloaded` 1.8.6, declared **BSD-3-Clause** — on the allow-list, and the only candidate
that is. It is also WPF: its .NET 6/8/9/10 target frameworks are the Windows-specific ones, and its
model is built on `System.Windows.Media`. `src/Rendlio.*` multi-targets `net8.0;net10.0` with no
Windows flavour (FS-00 §5) and ships linux-x64 and linux-arm64 (ADR-012's chain, the M2 Docker
image). Taking it would make SVG pictures a Windows-only feature of a cross-platform renderer, which
is not a fidelity trade-off anybody asked for. Its own package page also marks the id for retirement
at 2.0.

### B.5 Rasterise the SVG ourselves and emit an `image` op

Technically available — `SkiaSharp` is already a shipping dependency — and rejected. It discards
every reading in §A: the IR would carry a bitmap where Excel carries paths, resolution would become
a conversion-option question at every zoom level, and FS-00 §3 R4's determinism would then rest on
Skia's rasteriser agreeing with itself across platforms and versions, which is the exact failure
mode ADR-015 §A.1 measured for a different component. It is also strictly worse than the fallback
FS-01 §2.1.1 does adopt, which costs no rasteriser at all: the package already contains a PNG of the
same icon, made by Office.

### B.6 Report `unsupported` and draw nothing

The status quo, and the thing this front exists to end. FS-00 §7 and `docs/RUBRIC.md` §7 put "would
change printed output and is not rendered" at `unsupported`; the probe says the printed output is
**vector paths a translator can produce**, over a grammar the IR already speaks. Leaving an icon
blank when the file hands us its outline is a fidelity gap we can close, and every one of the 35
templates in the census carries one.

---

## C. What is actually being written

Sized against the census, not against the SVG specification. The construct table in FS-01 §2.1.1 is
normative; this is the shape of the code that satisfies it.

| part | what it does | scale |
|---|---|---|
| Reader | `GuardedXml.CreateReader` over the SVG part; element dispatch | small |
| Path data | the `M`/`L`/`C`/`Z` grammar, plus the relative, `H`/`V`, `Q`/`T`/`S` and `A` forms the specification has and the population does not — arcs by SVG 1.1 F.6.5 **and FS-01 §2.1.1's split rule**, which is where the cubics F.6.5 does not supply come from, quadratics exactly | the largest single piece |
| Shapes | `rect` (with `rx`/`ry`), `circle`, `ellipse`, `line`, `polyline`, `polygon` → path segments | small, mechanical |
| Transforms | `matrix`/`translate`/`scale`/`rotate`/`skewX`/`skewY`, composed and **flattened into coordinates** — the IR has none and Excel emits none | small |
| Viewport | `viewBox` + `width`/`height` + `preserveAspectRatio` → the outer CTM, and the viewport clip | small |
| Paint | `#rgb`, `#rrggbb`, `rgb()`, the 147 named colours, `none`, `currentColor`; the opacity attributes folded into alpha | a table and some arithmetic |
| Style | presentation attributes, the `style` attribute, and `<style>` with class / element / id selectors and comma lists, in SVG 1.1 §6.4 cascade order | small — §A reading 2 makes it a *correctness* feature rather than a *coverage* one |
| Theme hook | `MsftOfcThm_<Slot>(_<transform>_<n>)*_(Fill\|Stroke)(_v2)?` → FS-01 §6.7.2, resolving `lumMod`/`lumOff` and taking §2.1.1's fall-through for every other transform name | a name parser over machinery that exists |
| Report | every not-carried construct → a `ReportBuilder` entry at the moment of decision (FS-09), `detail` naming the construct | per the construct table |

**Zero dependencies, no network, no clock, no randomness** — RENDLIO001/002 apply as they do to
every file under `src/Rendlio.*`, and RENDLIO005 makes `GuardedXml` the only way in. The translator
is a pure function from part bytes and a resolved theme to a list of IR ops, which is what makes it
fuzzable (FS-12 §14, row `fuzz-svg` / `SvgTranslate`, `pending` until the translator child lands) and
what makes its golden IR reproducible.

---

## D. What this does *not* settle

**Where the translator is called from.** FS-01 §2.1.1 states the rule and FS-03 §14 owns the anchor
rectangle the picture lands in. Wiring is the second child's, and it is where the fallback branch —
draw the package's PNG blip through the existing `image` op — is actually implemented.

**The `approximated` rows are not deferred work.** Gradients, `filter`, `mask`, non-rectangular
`clipPath`, `text` and the dash phase are graded in FS-01 §2.1.1's table with a stated fallback, and
that grade is the specification, not a placeholder. A later WI may narrow one — routing `<text>`
through `Rendlio.Text` is the obvious candidate — and each such narrowing is its own FS change.

**Nothing here proposes an IR change.** FS-08 §2 rule 4 and FS-00 §14 freeze IR 1.0; every deviation
in FS-01 §2.1.1's table exists *because* the IR is frozen, and the honest record of that is the
`approximated` grade plus the warning, not an RFC.

**The allow-list is unchanged.** No package is added and `spec/dependency-policy.json` is not
edited. Should a future front want `Svg.Skia` after all, §B.1 is the argument it has to defeat and
MS-PL §3(D) is the clause it has to address — in its own ADR, not by citing this one.
