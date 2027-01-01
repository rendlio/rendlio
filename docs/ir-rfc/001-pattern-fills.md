# IR-RFC-001 — pattern fills: composition into the frozen nine, or a `patternRect` op

**RFC id:** IR-RFC-001
**Date filed:** 2026-10-07
**Proposer:** the P1 Sheets lane, under `RE-490` (no individual name is recorded — this lane's work
is reviewed as a whole, and the durable attribution is the commit)
**Requesting project:** P1 Rendlio Sheets (see ops `docs/PROJECTS.md` §3)
**Target IR version:** 1.0 → **1.0 (unchanged)**
**Status:** **REJECTED** — the proposal to add a `patternRect` op does not proceed. Kept per
IR-CHANGE-CONTROL hard rule 10: the same op will be proposed again, and the answer should cost one
link rather than one debate.

**Governing authority:** ops `docs/IR-CHANGE-CONTROL.md` v2 (ADOPTED 2026-10-07, binding) §2 hard
rules, §4 deliberation protocol, §5 template, §6 blast-radius protocol, §6.4 (this RFC is the
pre-registered OPEN-1 candidate), §9 findings 2, 3 and 7. Engine contract:
`docs/FS/FS-08-layout-ir.md` (the IR) and `docs/FS/FS-01-parsing-model-styles.md` §6.5 (the fills
this is about).

**Since then (2026-12-31, RE-1952).** There is still no `patternRect` op. But the plan this document
settled on, a rectangle for each run of dots, was not built. The pitch it calls established, 6 pt, is
not Excel's: a tile of a cell is 0.96 pt wide, and by §2.8's own table a page of `gray125` then costs
279 MiB. So IR 1.2 has an additive field, `tile`, on the two fill ops: eight rows of eight dots, their
second colour, their size and their place on the page (FS-08 §3.1). A document without one keeps its
bytes and its version. What follows is as it was written.

---

## 0. What this document does

FS-08's **OPEN-1** asks one question — *do pattern fills band into `fillPath`/`fillRect` tiles, or
do they need a dedicated `patternRect` op?* — and asks for it to be answered before M1 code-freeze.
This document answers it, through the §4 protocol, and closes the FS-08 row.

Three things in it have effect beyond the question asked:

| § | What | Why it matters outside OPEN-1 |
|---|---|---|
| §2 | The written composition attempt, with **measured** op counts and canonical byte sizes | The next lane that wants a pattern-like op inherits the measurements instead of re-taking them |
| §4.1 | **Resolution of IR-CHANGE-CONTROL §9 finding 3** — which version arithmetic governs a new *op* | Binding on every future op proposal, not just this one. It is the prerequisite the charter says must be settled first |
| §2.9 / §11 | Four FS-01 silences that block `patternRect` from even being *specifiable* today | They are producer-side (charter §3.2) and belong to FS-01 OPEN-2, but they are why no op could be justified now on any version arithmetic |

It changes no code. No file under `src/`, no serializer behaviour, no fixture, no validator rule,
no `irVersion`. The only edits in its change window are this file and the FS-08 OPEN-1 row it
closes.

---

## 1. Problem statement

FS-01 §6.5 admits nineteen `ST_PatternType` values. Two of them — `none` and `solid` — are
rendered faithfully. The other **seventeen** are rendered at M1 as a single flat colour: the
coverage blend `out = fg×c + bg×(1−c)`, reported as an `approximated` occurrence of
`F-STY-fills-pattern` with a `W2003` warning and exit 1. The hatch itself — the thing that makes
`darkTrellis` look different from `darkGrid` at the same coverage — is not drawn.

FS-01 §6.5 already states the intended M4 fix, and states it as composition:

> M4 exact tiling: each pattern is a fixed 8×8 px monochrome bitmap tiled at 96 dpi (one tile = 6
> pt square): paint bg `FillRect`, then fg set-pixels as `FillRect` ops merged into row-run
> rectangles.

That is registered as `F-STY-fills-pattern-exact`, milestone M4. FS-08 OPEN-1 asks whether that
plan survives contact with the IR, or whether the op count it implies is bad enough to justify a
new op.

**The document that triggers it is committed:** `spec/fixtures/STY/pattern-fills-all/input.xlsx` —
one sheet, nineteen `fills/fill` records (one per `ST_PatternType`), each with its own `cellXfs`
entry and its own cell in `A1:A19`, which is what makes its `W2003` count exactly 17 under either
reading of FS-01 OPEN-29 (k). The everyday case is smaller and more universal: Excel writes a bare
`<patternFill patternType="gray125"/>` at `fillId` 1 into every workbook it authors, so a pattern
fill is in nearly every real file. Counted rather than quoted — FS-01 OPEN-29 (k) recorded "15 of
the 16 workbooks under `spec/fixtures`", which the tree has long since outgrown:

```bash
find spec/fixtures -name '*.xlsx' -o -name '*.xlsm' | wc -l    # -> 85
# of those, the ones whose xl/styles.xml declares a gray125 patternFill:
for f in $(find spec/fixtures -name '*.xlsx' -o -name '*.xlsm'); do \
  unzip -p "$f" xl/styles.xml 2>/dev/null | grep -q 'patternType="gray125"' && echo "$f"; \
done | wc -l                                                    # -> 45
```

45 of 85. The ratio is below FS-01's because many fixtures are hand-authored OPC packages rather
than Excel-written files, and a hand-authored part only declares the fills its own case needs.

**One fact frames everything below, and it is a fact about the source tree rather than about the
plan (charter §9 finding 7).** Nothing paints a pattern into the IR today, because nothing paints
anything into the IR today:

```
$ for p in Rendlio.Layout Rendlio.Charts Rendlio.Render.Pdf Rendlio.Render.Png; do \
    echo -n "$p: "; ls src/$p/*.cs 2>/dev/null | wc -l; done
Rendlio.Layout: 0
Rendlio.Charts: 0
Rendlio.Render.Pdf: 0
Rendlio.Render.Png: 0
```

The M1 blend stops at `Fill.M1Solid` in `src/Rendlio.Model/Fills.cs`; there is no paint site
downstream of it. `Rendlio.Engine` and `Rendlio.Text` carry a `ProjectReference` to `Rendlio.Ir`
and use no type from it yet. So OPEN-1 is a **prospective** question, which is exactly why FS-08
wants it answered before code-freeze — the answer is cheap now and expensive once a producer and
two emitters have been written against it.

---

## 2. Composition attempt (hard rule 2 — written before any yes/no)

Hard rule 2 requires every rung-(a) answer to be ruled out **by name**. The charter names five;
two more presented themselves and are included.

### 2.1 Producer-side pre-flattening — *not applicable, and named so*

FS-08 §3.2's pre-flattening rule is about **arcs**: producers turn curves into cubics because the
path language is `M`/`L`/`C`/`Z`. A pattern tile has no curves. The rule does not apply, and
saying it "fails" would be an evasion — it is simply about a different problem. Its *analogue*
(resolve the construct producer-side into primitives the IR already has) is the whole of §2.3–§2.5.

### 2.2 Glyph-by-glyph pre-positioning — *not applicable, and named so*

FS-08 §3.2's answer to rotated text. A pattern fill is not a text run; there is no pen, no
advance, no font. Named for completeness; it has no bearing.

### 2.3 Banding into `fillRect` strips — **works.** Measured.

This is FS-01 §6.5's own stated M4 rule, and it is the same shape §3.2 already uses for gradients
(≤32 strips). One `fillRect` for the background, then the foreground set-pixels merged into
row-run rectangles.

Note precisely what FS-01's words license: *"merged into row-run rectangles"* is a **horizontal**
merge. Merging vertically-adjacent rows whose run sets are identical is a further producer-side
optimisation the section does not state. Both are measured below, because the difference is large
for the banded patterns and zero for the isotropic ones.

### 2.4 Banding into `fillPath` subpaths — **works, and collapses the op count to 2 per region.**

FS-08 §3.1's `fillPath` takes `path, rgba, fillRule`, and the path language allows more than one
`M`. So every foreground rectangle in a region can be one closed subpath of a **single**
`fillPath` op: `M`, `L`, `L`, `L`, `Z`. With `fillRule: nonzero` and disjoint rectangles the
result is the same coverage as §2.3's cascade.

FS-08 §7's path checks are satisfied by construction — non-empty, starts with `M`, every segment
is `M`/`L`/`C`/`Z` with 2/2/6/0 arguments. **Verified rather than reasoned:** a 640-subpath
`fillPath` passes `IrValidator`, survives `IrJson.Read` through the strict reader, and
re-serializes byte-identically.

```
round-trip: validator=True, reread validator=True, subpaths=640, bytes identical=True, len=402882
```

### 2.5 Decomposition into existing ops — two further levers, both free

- **`save` / `clipRect` / … / `restore`** bounds a pattern to a region for 3 extra ops, which lets
  one tile lattice serve a whole rectangle without per-cell clipping arithmetic.
- **Region coalescing.** Adjacent cells sharing one fill can be painted as one region rather than
  one region per cell, so runs merge across cell edges. This is the single largest lever in the
  whole measurement — and it is pure producer-side work, explicitly outside change control
  (charter §3.2).

### 2.6 Refuse-and-report with a warning code — **already shipping, and it is the M1 contract**

`W2003` + `approximated` + exit 1 is not a hypothetical fallback; it is what M1 does today, and
FS-01 §6.5 owns it. The question OPEN-1 asks is only about M4's exact tiling. Recorded here so
the ladder is complete: if M4's tiling were ever unaffordable, the documented, already-implemented
answer is to keep reporting the approximation — no IR change in that direction either.

### 2.7 The `image` op — representable, and **rejected on determinism, not on taste**

An 8×8 tile is a legal `IrImage` (`codec: "png"`), so a pattern could be one `image` op per tile,
or one pre-rasterised image per region. Both are expressible today, so rule 7 would close a
`patternRect` proposal on this route alone. It is nonetheless the wrong answer, for reasons that
are in the contract rather than in anyone's preference:

1. **It hands the emitter a decision.** `image` draws an image *scaled into* a rect. Scaling an
   8×8 bitmap onto a 6 pt square requires a resampling rule, and FS-08 specifies none. FS-08 §2
   design rule 1 is explicit: *"If an emitter needs to make a decision, the IR is under-specified"*
   — and §1 requires the PDF and PNG consumers to be **pixel-identical**. Two emitters choosing
   two filters is precisely the failure the IR exists to prevent.
2. **A pre-rasterised region pins a resolution** into a display list that is otherwise
   resolution-independent, which is a real fidelity loss at PDF zoom.
3. Every distinct `(pattern, fg, bg)` triple becomes its own `IrImage` with its own SHA-256, so
   the resource table grows with the palette rather than with the pattern set.

The vector routes (§2.3/§2.4) have none of these properties: they are exact at every zoom and
leave the emitter nothing to decide.

### 2.8 What it costs — the measurement OPEN-1 asked for

OPEN-1's discovery task is *"measure op-count blowup"*. Rig, geometry and reproduction are in
Appendix A; every number below came out of `Rendlio.Ir`'s own writer and validator, not from an
estimate.

Geometry: one default cell = **48 × 15 pt** (FS-03 §2.3's worked example `8*7+5 = 61 → 64 px → 48
pt`; FS-03 §3's `defaultRowHeight` 15 for Calibri 11).

Tiles: four are the oracle-probe measurements that recorded pixel **positions**
(the unpublished oracle-probe record FS-01-open-1-6-7-9 §5). The fifth is **synthetic** — a 1-px
checkerboard, the worst case any 8×8 monochrome tile can present to a run-merger. It is not a
claim about any pattern Excel draws; it is there to bound the problem from above.

Two tile pitches are measured, because the two documents disagree and the disagreement is
load-bearing — see §2.9.

**Per cell, at FS-01 §6.5's 6 pt pitch** (0.75 pt pixel, 64 × 20 px grid):

| tile | fg rects, row-run only | fg rects, + vertical merge | §2.3 ops | §2.3 bytes | §2.4 ops | §2.4 path segs | §2.4 bytes |
|---|---|---|---|---|---|---|---|
| `gray125` | 80 | 80 | 81 | 16,450 | 2 | 400 | 50,766 |
| `lightHorizontal` | 6 | 3 | 4 | 1,109 | 2 | 15 | 2,516 |
| `darkVertical` | 160 | 8 | 9 | 2,068 | 2 | 40 | 5,574 |
| `darkGrid` | 160 | 40 | 41 | 8,204 | 2 | 200 | 25,162 |
| *(synthetic)* 1-px checkerboard | 640 | 640 | 641 | 129,858 | 2 | 3,200 | 402,882 |

**Per cell, at the 0.96 pt pitch the probe recorded** (0.12 pt pixel, 400 × 125 px grid):

| tile | fg rects, row-run only | fg rects, + vertical merge | §2.3 ops | §2.3 bytes | §2.4 ops | §2.4 path segs | §2.4 bytes |
|---|---|---|---|---|---|---|---|
| `gray125` | 3,150 | 3,150 | 3,151 | 641,682 | 2 | 15,750 | 1,998,294 |
| `lightHorizontal` | 32 | 16 | 17 | 3,693 | 2 | 80 | 10,620 |
| `darkVertical` | 6,250 | 50 | 51 | 10,451 | 2 | 250 | 31,872 |
| `darkGrid` | 6,250 | 1,600 | 1,601 | 326,142 | 2 | 8,000 | 1,015,266 |
| *(synthetic)* 1-px checkerboard | 25,000 | 25,000 | 25,001 | 5,089,476 | 2 | 125,000 | 15,856,994 |

**Per page**, worst case by construction: Letter at FS-03's default margins (printable 511.2 × 684
pt) is 10 × 45 = **450 default cells, every one pattern-filled** — not a realistic workbook, but a
legal one. "Per-cell" composes each cell separately; "coalesced" treats the whole printable area
as one region (§2.5).

| pitch | tile | per-cell rects | per-cell: rects | ops | bytes | coalesced: rects | ops | bytes |
|---|---|---|---|---|---|---|---|---|
| 6 pt | `gray125` | 80 | 36,000 | 36,450 | 7,346,253 (7.01 MiB) | 38,988 | 38,989 | 7,860,886 (7.50 MiB) |
| 6 pt | `lightHorizontal` | 3 | 1,350 | 1,800 | 355,263 | **114** | 115 | **23,197** |
| 6 pt | `darkVertical` | 8 | 3,600 | 4,050 | 792,828 | **86** | 87 | **17,283** |
| 6 pt | `darkGrid` | 40 | 18,000 | 18,450 | 3,591,408 (3.43 MiB) | 19,494 | 19,495 | 3,794,507 (3.62 MiB) |
| 6 pt | *(synth.)* checkerboard | 640 | 288,000 | 288,450 | 59,014,763 (56.28 MiB) | 310,992 | 310,993 | 63,635,478 (60.69 MiB) |
| 0.96 pt | `gray125` | 3,150 | 1,417,500 | 1,417,950 | 292,129,753 (278.60 MiB) | 1,517,625 | 1,517,626 | ~309,153,220 (294.83 MiB) † |
| 0.96 pt | `lightHorizontal` | 16 | 7,200 | 7,650 | 1,536,363 (1.47 MiB) | **713** | 714 | **144,952** |
| 0.96 pt | `darkVertical` | 50 | 22,500 | 22,950 | 4,618,203 (4.40 MiB) | **533** | 534 | **107,396** |
| 0.96 pt | `darkGrid` | 1,600 | 720,000 | 720,450 | 148,397,023 (141.52 MiB) | 758,813 | 758,814 | 156,362,961 (149.12 MiB) |
| 0.96 pt | *(synth.)* checkerboard | 25,000 | 11,250,000 | 11,250,450 | ~2,290,264,200 (2,184 MiB) † | 12,141,000 | 12,141,001 | ~2,471,653,124 (2,357 MiB) † |

† above 1,500,000 rectangles the rig extrapolates linearly from the measured per-cell bytes-per-rect
instead of serialising. Those three cells are the only estimates in this document, and they are the
ones far past any threshold that would matter.

Four things fall out of the numbers, and none of them was obvious before taking them:

1. **`fillPath` makes op count a non-question.** Two ops per region, at any pattern density. So
   OPEN-1's framing — *op-count blowup* — measures the wrong quantity: the op count is bounded by
   the number of *regions*, and the producer chooses that.
2. **`fillPath` is nonetheless the more expensive encoding on the wire — by about 3×.** 640
   rectangles cost 129,858 bytes as `fillRect` ops and 402,882 bytes as one `fillPath`, because
   FS-08 §6.1 rule 1 puts every array element on its own line, so a rectangle costs ~203 bytes as a
   `rect` object and ~630 bytes as five path segments. The two levers therefore pull in opposite
   directions, and a producer picks per situation. **A `patternRect` op would reduce this number
   and nothing else** — it is a compression win, not an expressiveness one.
3. **Coalescing is worth 10–42× on the banded tiles and slightly negative on the isotropic ones.**
   `darkVertical` at the finer pitch goes from 22,500 rectangles to 533; `lightHorizontal` from
   7,200 to 713. `gray125` goes *up* (36,000 → 38,988), because the printable area is a little
   larger than 450 cells' worth and nothing merges across a cell edge anyway. Whether coalescing is
   legal at all depends on the tile phase origin — which FS-01 does not state (§2.9).
4. **The frightening numbers all come from inputs that are not established.** 2,184 MiB needs the
   synthetic checkerboard *and* the finer pitch. The worst **measured** tile at FS-01's own stated
   pitch is `gray125`: 81 ops and 16.5 kB per cell, 36,450 ops and 7.0 MiB for a page in which
   every single cell is pattern-filled.

### 2.9 Four things FS-01 has not said — and why they decide this RFC

Working the measurement surfaced four silences. All four are **producer-side** and therefore
outside change control by charter §3.2. All four are FS-01's, not FS-08's. And all four have to be
closed before a `patternRect` op could be *written down*, let alone accepted:

1. **The tile pitch.** FS-01 §6.5 says 8 px at 96 dpi, i.e. a 6 pt tile. The oracle probe records
   *"an 8 × 8 `DeviceRGB` image XObject tiled at 0.96 pt"*. That is a 6.25× linear, 39× areal
   disagreement, and it moves the page cost from 7 MiB to 279 MiB for the same pattern. Nothing in
   either document reconciles them.
2. **The tile phase origin.** FS-01 §6.5 says the bitmap is "tiled" and never says from where —
   cell top-left, page origin, or sheet origin. It decides whether two adjacent same-fill cells
   are phase-continuous, and therefore whether §2.5's coalescing is a free win or a pixel change.
3. **The nineteen bitmaps.** Six are measured; **four of those six contradict §6.5's coverage
   column** (`gray125` 0.0625 not 0.125, `lightGray` 0.125 not 0.25, `mediumGray` 0.25 not 0.5,
   `darkGrid` 0.5 not 0.75). FS-01 OPEN-2 owns this and §6.5 already marks it as blocking the M1
   blend.
4. **Whether the row-run merge is horizontal only.** §6.5's wording says horizontal; the vertical
   merge is worth 20× on `darkVertical` and nothing on `gray125`, so it is not a detail.

> **Measured since, on 2026-12-29 (RE-1916, FS-01 §6.5 and OPEN-2).** Item 1: 0.96 pt, and the 6 pt is
> what a *shape's* hatch has. Item 2: the top left corner of the page. Item 3: all seventeen are counted,
> and FS-01's table is corrected. Item 4 is still open. The text below is as it was decided.

**This is the structural argument, and it is independent of every measurement above.** A
`patternRect` op's payload would have to name *which* pattern — a nineteen-token value set, as
frozen as `IrFillRule` once it lands (charter §3.1). Item 3 says that token set's meaning is
measured for six and wrong for four. Item 1 says the geometry it would carry is off by 39× in
area, in one direction or the other. **An op cannot be specified out of an under-specified
producer rule**, so the `patternRect` branch of OPEN-1 is not merely unattractive today — it is
unwritable, on any version arithmetic. Composition, by contrast, needs nothing settled that M4's
producer does not already need to settle for itself.

### 2.10 Verdict on composition

Composition **succeeds**, and it succeeds in the strong sense the rules ask about: the exact 8×8
tile is representable in the frozen nine ops, at every zoom, with nothing left for an emitter to
decide, verified through the real writer, reader and validator. Hard rule 7 is therefore dispositive:

> **Semantic uniqueness.** No new op or field may express what the existing nine already express at
> acceptable cost. If the same bytes-on-page can be produced today, the proposal is closed by rule,
> with the workaround written down.

The same bytes-on-page can be produced today. The residual cost is document *size* on the
pathological end of a synthetic input, and §2.8's four observations show that size is governed by
producer choices (regions, merge strategy, encoding) and by two unresolved FS-01 constants — not by
a missing op. Hard rule 2's own words set the bar: the proposer must have "written down why each
concrete alternative fails", and *"It would be inelegant"* is not a failure. This RFC reads that
against the alternatives the rule names, and takes the failures actually available to a proposer
here to be three — none of which is met: no fidelity loss and no unrepresentable geometry (§2.4 —
exact, at every zoom, verified through the real writer, reader and validator), and an output size
that turns pathological only for a tile no measurement has observed at a pitch no document has
confirmed (§2.8 observation 4, §2.9 item 1). That three-part test is this RFC's gloss on hard rule
2, not a quotation from it.

---

## 3. Composition workshop record (protocol step 2)

**Date/thread:** 2026-10-07, `RE-490`, this document.

**Participants (≥1 per active lane) — and the honest statement about who was in the room.** Step 2
requires the proposer plus at least one member of *each other active engine lane*. Filled from the
source of record rather than from intent:

| Lane | Staffed? | Evidence | In the room |
|---|---|---|---|
| P1 Sheets (also the emitter maintainers today) | yes | the only lane with code in `src/` | yes — proposer |
| P3 Words | **no** | ops `docs/PROJECTS.md` §5 reads `**Assigned team: ____**`; `docs/FS-WORDS/` holds `FSW-00-scope.md` + `README.md` and none of the 12 chapters | no lane exists to attend |
| P4 ODS | **no** | ops `docs/PROJECTS.md` §6 reads `**Assigned team: ____**`; `docs/FS-ODS/` holds `FSO-00-scope.md` + `README.md` | no lane exists to attend |
| P6 Slides | **no** | ops `docs/PROJECTS.md` §8: *"Status: **DORMANT.**"* | no lane exists to attend |

So the workshop was P1's alone, and that is a limitation of this RFC rather than a compliance
claim. It is survivable **only because of the outcome**: a workaround was found, the answer binds
nobody to a new construct, and hard rule 10 keeps the document available for any lane that later
disagrees. Had the outcome been rung (c), the absent lanes would have been a blocker — hard rule 9
is unambiguous that *silence is never approval*, and charter §7 adds that a formed team is
inadmissible as gate evidence (A2.9). Recorded so that the next RFC does not read this one as a
precedent for deciding an *acceptance* single-lane.

Two facts about the absent lanes are worth putting on the record anyway, because they bear directly
on the parity question and were checked rather than assumed:

- Neither `docs/FS-WORDS/` nor `docs/FS-ODS/` contains a single occurrence of `w:shd`,
  `patternType`, `hatch`, `pct`, `shading` or `fill-image`. Whatever those engines will need from
  pattern-like fills is genuinely unwritten, so no lane is being asked to accept a construct it has
  already specified around.
- ops `docs/PROJECTS.md` §6 lists *"chart mapping onto the existing IR"* as an FS-ODS chapter, i.e.
  the ODS plan of record is already composition-against-the-frozen-nine. Nothing here disturbs it.

**Outcome:** **workaround found** → the RFC closes at step 2 as a ladder rung (b). Steps 3–5 (shape
the addition, per-lane sign-off on an addition, execute as a change window) do not run, per §4's own
sequencing — step 3 begins *"Only after step 2 fails"*.

---

## 4. Exact proposed IR delta

**None.** No op token, no record, no field, no enum token, no validator rule, no reader strictness
change, no `irVersion` change. FS-08 §3.1's table is unchanged in every cell, and
`src/Rendlio.Ir/` is untouched by this change window.

### 4.1 Resolution of IR-CHANGE-CONTROL §9 finding 3 (prerequisite; binding beyond this RFC)

The charter records the conflict and assigns it here:

> **FS-08 OPEN-1 names the wrong version arithmetic.** It contemplates "a dedicated `patternRect`
> op in IR **1.1**", but a new *op* is not an additive *field* — under rule 4 it is a table change,
> i.e. a major bump and a rung-(d) event. The first RFC must resolve which reading governs; it
> cannot be both.

**Both readings, stated fairly first.**

*The minor reading.* Charter rung (c) defines additive by **effect**: *"no existing legal document
changes its canonical bytes, no existing producer must change."* A brand-new op satisfies both — no
document that is legal today gains or loses a byte, and no producer that never emits it must change
a line. On that test alone, a new op is additive, and FS-08 OPEN-1's "IR 1.1" is right.

*The major reading.* FS-08 §2 rule 4 defines it by **kind**: *"additive fields bump minor; anything
else bumps major"* — and, in the same rule, names the op table among the things whose change is
*"a plan-level event, never a refactor"*. A new op is not a field, so it bumps major, and OPEN-1's
"IR 1.1" is wrong.

**Resolution: the kind-based reading governs. A new op is a major bump — rung (d), steering group,
never a team decision at any level of consensus.** Four grounds, in descending weight:

1. **Rung (c) defers to FS-08, so it cannot overrule it.** Rung (c)'s own text ends *"minor
   `irVersion` bump **per FS-08 §2 rule 4**"*. It incorporates the FS's arithmetic by reference
   rather than replacing it, which makes rung (c) self-limiting: it reaches exactly those deltas
   FS-08 §2 rule 4 already calls minor, i.e. additive *fields*. Reading rung (c) as extending to
   ops makes its closing clause cite the rule that contradicts it.
2. **The charter is governance over the contract, not the contract.** Its own footer says so — *"the
   contract itself is engine-repo `docs/FS/FS-08-layout-ir.md` and `src/Rendlio.Ir/`"* — and §1.1
   calls FS-08 the frozen surface. A governance document may decide *who* may change the contract
   and *how*; re-defining what the contract's own version numbers mean is an amendment to FS-08,
   which the charter nowhere claims to have made.
3. **The charter's own cost argument is stated in op terms, not field terms.** §1.2: *"A new op is
   not a feature; it is a fork of the family's only shared language… requires an RFC demonstrating
   byte-canonical parity impact across **all** implementations, present and planned."* Parity across
   *planned* implementations is not demonstrable while three of the four lanes have no code and two
   have no team (§3). That is a structural bar on the op path today, and it sits exactly where rung
   (d)'s steering-group escalation is meant to catch it.
4. **The asymmetry of being wrong.** Mis-routing a new op to rung (d) costs one steering-group
   decision on something the charter already calls a plan-level event. Mis-routing it to rung (c)
   lets a single lane fork the family's only shared language. Where two readings are defensible,
   the ladder's own health check — *"(a) and (b) should be the steady state"* — points at the
   stricter one.

**Consequences, so this resolution is usable rather than decorative:**

- **FS-08 OPEN-1's "in IR 1.1" phrase is wrong and does not survive.** The OPEN-1 row is closed by
  this RFC in the same change window, which retires the phrase with it.
- **Any future new-op RFC files at rung (d)** and escalates to the steering group. It does not
  matter how additive its effect on existing documents is.
- **An additive *field* remains rung (c)** and remains the routine yes — unchanged.
- This resolution is a governance reading with effect past this RFC, so it is the one part of this
  document flagged for the operator's confirmation (charter §7: the operator is the process's
  backstop). It does **not** gate this RFC's own closure, because this RFC changes no version at
  all and therefore needs no arithmetic.

### 4.2 The delta a future `patternRect` would have to specify (not proposed)

Written down only so the next proposer inherits it, per hard rule 10. This is **not** a proposal
and nothing here is offered for sign-off.

Such an RFC would owe: a tenth `op` token and a tenth sealed record in the deliberately closed
`IrOp` hierarchy (`private protected` constructor — every exhaustive switch in every consumer is a
call site); a **nineteen-token value set** for the pattern, as frozen thereafter as `IrFillRule`;
foreground and background `rgba`; the target `rect`; the tile pitch **and** the tile phase origin,
in points, as normative numbers rather than as a reference to a dpi; a rasterisation rule precise
enough that the PDF and PNG emitters land on identical pixels (FS-08 §1); the key order and
write-only-when-non-default status of every new field (§6.1 rule 2); and a validator rule plus
error code per constraint. Plus §4.1's rung-(d) escalation, and the full §6.1 blast-radius table
with sixteen tasked rows. §2.9 items 1 and 3 are hard prerequisites: two of those payload fields
cannot be written down until FS-01 OPEN-2 closes.

---

## 5. Effect on canonical JSON bytes

1. **Do the bytes of any document legal today change?** **No.** There is no delta. Every document
   that serialises to a given byte string today serialises to the same byte string after this RFC,
   because this RFC changes no code.
2. **Key order / declaration position of new fields:** n/a — no new fields.
3. **Optional fields, defaults, write-only-when-non-default:** n/a — no new fields.
4. **Interaction with the number rules:** none introduced. One consequence of §6.1 rule 6 is worth
   recording for the producer that eventually writes the tiles, because it is a floor on the
   geometry rather than on this RFC: coordinates are rounded half-to-even at **1e-4 pt**, so a tile
   pixel must stay well above that or adjacent runs collapse onto one coordinate. Both candidate
   pitches are comfortably clear — 0.75 pt per pixel at the 6 pt pitch, 0.12 pt at the 0.96 pt
   pitch, i.e. 1,200× and 750× the quantum. Both are also exact multiples of 1e-4 after rounding,
   so the tile lattice is representable without drift.

A second consequence, recorded because it is the load-bearing *measured* fact of §2.8 and it is a
property of the canonical form rather than of any producer: because §6.1 rule 1 puts every object
member and every array element on its own line, a rectangle costs roughly **203 bytes** as a
`fillRect` and roughly **630 bytes** as five `fillPath` segments. Any future proposal that argues
from document size must argue against the cheaper of the two encodings, not the more elegant one.

---

## 6. Effect on golden fixtures and corpus baselines — with counts

| Artifact class | Path | Count today | Invalidated | Needing regeneration |
|---|---|---|---|---|
| IR goldens (`expected.ir.json`) | `spec/fixtures/IR/` | 2 | **0** | 0 |
| Non-canonical IR inputs | `spec/fixtures/IR/` | 1 (`roundtrip-minimal/input.noncanonical.ir.json`) | **0** | 0 |
| Other fixtures embedding IR | `spec/fixtures/*/` | 0 | **0** | 0 |
| Corpus baselines / scoreboards | — | 0 (none exist; `spec/` holds no baseline tree, and the corpus is git-ignored per FS-13) | **0** | 0 |

Commands used, not just the numbers:

```bash
find spec/fixtures -name 'expected.ir.json' | wc -l     # -> 2
find spec -name '*.ir.json' | sort                       # -> the 3 files above, and only those
find spec/fixtures -mindepth 2 -maxdepth 2 -type d | wc -l   # -> 83 fixture dirs in total
ls spec/                                                 # -> no baseline or scoreboard tree
```

"Invalidated" is 0 in every row, which is what an RFC that changes nothing must show. For the
record, the two goldens are `IR/roundtrip-minimal` and `IR/zorder-standard`;
`IR/glyph-run-rtl` appears in FS-08's fixture table but does not exist yet (charter §9 finding 6),
and it is M4.

---

## 7. Effect on every engine — the parity table

Filled from the source tree, per charter §9 finding 7 (*"Fill any RFC's parity table from the
source tree, not from A2.20"*). "Can it produce this construct?" means: can it emit the composed
tiling described in §2.3–§2.5?

| Engine | Status (evidence) | Can it produce this construct? | Must it change? | Impact |
|---|---|---|---|---|
| P1 Rendlio Sheets | the only lane with code; `src/Rendlio.Ir/` is complete (9 ops, writer, reader, validator), `src/Rendlio.Layout/`, `src/Rendlio.Charts/`, `src/Rendlio.Render.Pdf/`, `src/Rendlio.Render.Png/` contain **0** `.cs` files | Yes — verified: the composed form validates, round-trips and re-serialises byte-identically (§2.4). No producer emits it yet because no producer emits anything yet | **No.** M4's `F-STY-fills-pattern-exact` work is producer-side and needs no IR change | none from this RFC; M4 inherits §2.8's measurements and §2.9's four prerequisites |
| P3 Rendlio Words | spec-now, **no assigned team**; `docs/FS-WORDS/` = `FSW-00-scope.md` + `README.md`; zero occurrences of `w:shd` / `shading` / `pct` in the tree | Yes, trivially — the frozen nine are all it has, and composition is what its plan of record assumes | No | none. Nothing is added that it would have to implement to stay at parity — which is the whole point of a rung-(b) answer |
| P4 Rendlio ODS | spec-now, **no assigned team**, blocked on a counsel precondition; `docs/FS-ODS/` = `FSO-00-scope.md` + `README.md`; zero occurrences of `hatch` / `fill-image` | Yes — and ops `docs/PROJECTS.md` §6 already plans *"chart mapping onto the existing IR"* | No | none |
| P6 Rendlio Slides | **DORMANT** (ops `docs/PROJECTS.md` §8); spec-blocked on P3's DrawingML chapters | Yes, trivially | No | none |

FS-08 §2 rule 4 requires parity across all implementations "present and planned". A rung-(b)
outcome satisfies it by construction: every present and planned engine keeps exactly the op set it
had, so byte-canonical parity is preserved trivially rather than argued. This is the asymmetry that
makes composition the cheap answer and an op the expensive one — and §3 shows that for the op path
the parity demonstration is not merely expensive but currently impossible.

---

## 8. Backward-compatibility analysis

No compatibility surface moves. An old reader and a new reader are the same reader; a document
written before this RFC and one written after are byte-identical for the same input.

**The `irVersion` gate, recorded because the charter asks every RFC to state it (§9 finding 2).**
`IrValidator` compares the version by ordinal equality:

```csharp
// src/Rendlio.Ir/IrValidator.cs:34
if (!string.Equals(document.IrVersion, IrJson.IrVersion, StringComparison.Ordinal))
```

with `IrJson.IrVersion = "1.0"` (`src/Rendlio.Ir/IrJson.cs:23`) and
`IrValidationErrorCode.UnsupportedIrVersion` as the finding. FS-08 §6.1 rule 5 puts version
checking on the validator rather than the reader, so a `"1.1"` document **parses** and is then
**rejected**. Three consequences:

1. **This RFC does not trigger it**, because it changes no version. Blast-radius row 5 is therefore
   genuinely not needed here, rather than deferred.
2. **The debt stands and is still owed by whoever files the first RFC that does bump the version** —
   including a rung-(c) additive field. Until that accept-set is widened deliberately, FS-08 §2
   rule 4's "additive fields bump minor" is not reachable in code. Recorded rather than fixed here:
   fixing it in a document-only change window would be exactly the bundling hard rule 3 forbids,
   and it would widen an accept-set with no version to accept.
3. It is a second, independent reason §4.1's resolution costs nothing today: neither branch of the
   version argument is currently *executable*, so resolving it early is free and resolving it late
   would not have been.

---

## 9. Blast-radius table (charter §6.1)

The table's premise is an accepted addition — §6 opens *"An accepted addition is a family-wide
event."* This RFC adds nothing, so every row is answered "not needed", and §6.1's rule applies:
*"'not needed' is an answer that must be argued, not a blank."* Two rows are not vacuous and carry
`RE-490` as their task id, because this change window does discharge them.

| # | Consequence | Where | Task id | Lane | Reviewer | Status |
|---|---|---|---|---|---|---|
| 1 | FS-08 spec text: op table §3.1 + semantics + §2 version table updated | engine `docs/FS/FS-08` | `RE-490` | P1 | `RE-490`'s review gate (§6.2: not the author) | **DONE** — the op table and version table are untouched, because there is no delta. The one FS-08 edit is the OPEN-1 row's closure, which is the open-decision resolution mechanism, not an IR change. §4.1 additionally retires OPEN-1's "IR 1.1" phrase |
| 2 | `IrOp.cs` model: new sealed record; closed-hierarchy note updated | `src/Rendlio.Ir/` | — | — | — | **not needed** — no record is added. The closed hierarchy is load-bearing *for* this outcome (§2.7, §4.2) and stays exactly as it is |
| 3 | Canonical writer taught (key order, defaults-omitted, rounding for every new field) | `IrCanonicalJsonWriter` | — | — | — | **not needed** — no new field. The writer was *exercised* to produce §2.8 and behaved to contract; nothing about it changes |
| 4 | Reader taught; strictness for the new token/fields defined | `IrJsonParser` | — | — | — | **not needed** — no new token. The reader was exercised on a 640-subpath `fillPath` and round-tripped it byte-identically (§2.4) |
| 5 | Validator: new rules + error codes; **version accept-set updated** (finding 2) | `IrValidator.cs` | — | — | — | **not needed here, and the debt is stated rather than silently carried** — see §8. No version changes, so there is nothing for an accept-set to accept; fixing it in this window would bundle an unrelated code change into a documentation change (hard rule 3) |
| 6 | `irVersion` bump recorded; accept-set decision for every tool (CLI, harness, tests) | FS-08 §2 + code | — | — | — | **not needed** — `irVersion` stays `1.0`. §4.1 records what the arithmetic *would* be for a future op so the next proposer does not re-litigate it |
| 7 | PDF emitter implements the op; PDF/A implications checked; Signed Renditions unaffected | `Rendlio.Render.Pdf` | — | — | — | **not needed** — no op to implement. `src/Rendlio.Render.Pdf/` holds 0 `.cs` files (§7); when it is written it implements the nine it would have implemented anyway. §2.7 records the PDF-side reason the `image` route was rejected |
| 8 | PNG emitter implements the op; rasterization/anti-aliasing rule specified for determinism | `Rendlio.Render.Png` | — | — | — | **not needed** — same, 0 `.cs` files. Composition needs no new rasterisation rule: axis-aligned rectangles are what `fillRect` already is. This is a substantive part of why composition wins, not a formality |
| 9 | New golden fixtures covering the construct (incl. edge values); all existing goldens re-run byte-identical | `spec/fixtures/IR/` | — | — | — | **not needed** — no construct to cover, and no golden can drift from a change that touches no code. The 2 goldens are unmodified (§6). The M4 producer front will owe its own fixtures under `F-STY-fills-pattern-exact`, on FS-01's ledger, not on the IR's |
| 10 | Corpus baselines re-run; zero drift confirmed | harness | — | — | — | **not needed** — no baseline tree exists (§6), and nothing that could drift changed |
| 11 | Feature registry / compat-report: feature ids + W-codes if the construct can be partial | `spec/features.yaml`, FS-09 | — | — | — | **not needed** — `F-STY-fills-pattern` (M1, blend, `W2003`) and `F-STY-fills-pattern-exact` (M4, exact tiling) both already exist and already describe the two states. This RFC neither adds a feature nor changes a milestone |
| 12 | Analyzers still pass on all new code paths (determinism + banned APIs) | `Rendlio.Analyzers` | — | — | — | **not needed** — no new code path. `dotnet build rendlio.sln` is clean on this branch, warnings-as-errors, which is the whole check for a documentation change |
| 13 | Cross-platform verification: Windows and Linux CI legs render the new construct identically | CI | — | — | — | **not needed** — nothing renders differently, because nothing renders at all yet (§1) and no code changed. The diff is two markdown files, which touches no API on the platform-sensitivity checklist |
| 14 | FAMILY-CONTRACTS row added in the same change window | ops `FAMILY-CONTRACTS.md` | — | — | — | **not needed** — §6.3's register rule attaches to an *accepted* addition, and there is no contract change to register. The charter's own §7 follow-up 1 (the Layout IR row's "never published / family-shared" wording) is untouched by this RFC and remains open on the ops side |
| 15 | Registered future consumers notified: SVG emitter (View), Verify/diff, WASM-port conformance suite | ops handover docs | — | — | — | **not needed** — there is nothing to notify them of. A rung-(b) outcome is precisely the outcome that generates no downstream obligation. Had it been rung (c), this row would have been the expensive one |
| 16 | Docs surfaces that describe the IR (`--emit-ir` docs, public schema notes) updated | engine + site docs | `RE-490` | P1 | `RE-490`'s review gate (§6.2: not the author) | **DONE** — this file is that update, and it is the only one: FS-08 §8's `--emit-ir` text describes a surface that has not changed, and no public schema note describes the IR (FS-08 §2 rule 4: *"never published as an external spec"*) |

Per §6.2 the reviewer on rows 1 and 16 is not the row's author: both are carried by the review
gate on `RE-490`, which is a different pass than the one that wrote them.

---

## 10. Rollback plan

There is nothing to roll back: no shipped construct, no emitted document, no regenerated fixture,
no version. Reverting this change window means reverting two markdown files, after which FS-08
OPEN-1 is open again and this document is gone from `docs/ir-rfc/`.

**Nothing becomes unrecoverable, and that asymmetry is itself an argument.** The rollback plan a
`patternRect` acceptance would have needed is the opposite: once a document carrying a tenth op has
been emitted to a user, every reader that must keep reading it is pinned to the wider op set
forever, and charter §1.2's *"re-baselining is not a fix, it is the loss of the baseline"* becomes
the situation rather than the warning. Charter §1.4's "cheapest week" claim is measurable here — 2
goldens and 0 baselines today (§6) — and it only ever gets more expensive.

**What *should* be reopened, and when.** Not a rollback but a trigger list, so the next lane knows
what would change the answer:

1. FS-01 OPEN-2 closes and the confirmed pitch is the finer one **and** several of the nineteen
   confirmed bitmaps are close to isotropic — the combination that produced §2.8's 141–279 MiB
   rows from measured rather than synthetic inputs. *(So since 2026-12-29: the pitch is the finer
   one, and `darkGray` is the one-dot checkerboard. The question is open again for whoever draws the dots.)*
2. A real corpus workbook, not a constructed one, is measured past a limit that matters. Note FS-12
   registers no cap on IR ops or IR document size, so "matters" has to be argued against something
   real — memory during emit, or the `RENDLIO_MAX_MEMORY` soft cap.
3. A second engine lane is actually staffed and finds a pattern-like construct that is *not*
   axis-aligned-rectangle-decomposable. That would be a fidelity or geometry failure of the kind
   hard rule 2 asks for, which nothing in the spreadsheet case is.

Any of those reopens OPEN-1 with this document as the starting point, at rung (d) per §4.1.

---

## 11. Decision

**Answer: (b) NO with a documented workaround.**

**Rationale (the durable artifact).** The exact 8×8 pattern tile is fully expressible in the frozen
nine ops, verified through `Rendlio.Ir`'s own writer, strict reader and validator rather than
argued: a 640-subpath `fillPath` validates, round-trips and re-serialises byte-identically. Hard
rule 7 therefore closes the proposal by rule — the same bytes-on-page can be produced today. The
measurement OPEN-1 asked for turns out to measure the wrong quantity: `fillPath` bounds the op count
at **2 per region** at any pattern density, so the residual cost is document size, and size is
governed by producer choices (region coalescing is worth 10–42× on banded tiles) and by two
unresolved FS-01 constants (tile pitch, tile phase origin) rather than by a missing op. The
frightening page sizes require a synthetic 1-px checkerboard at a pitch no document has confirmed;
the worst **measured** tile at FS-01's own stated pitch costs 81 ops and 16.5 kB per cell.
Independently of every number: a `patternRect` op would have to carry a nineteen-token pattern set
whose bitmaps are measured for six and contradicted for four, and a tile geometry two documents
disagree about by 39× in area — an op cannot be specified out of an under-specified producer rule,
so this branch is unwritable today rather than merely unattractive.

**Workaround (the (b) deliverable — what the M4 producer front implements).** No IR change. Paint
an exact pattern fill as, per region:

1. one `fillRect` for the resolved background, then
2. the foreground set-pixels merged into row-run rectangles, emitted **either** as a `fillRect`
   cascade (cheapest on the wire, ~203 bytes/rect) **or** as one `fillPath` with one closed subpath
   per rectangle and `fillRule: nonzero` (2 ops, ~630 bytes/rect) — the producer chooses per
   region, and §2.8's tables are the input to that choice;
3. optionally bounded by `save` / `clipRect` / `restore`, and
4. coalesced across adjacent same-fill cells before the run-merger runs — the largest single lever,
   and legal only once FS-01 states the tile phase origin (§2.9 item 2).

Prerequisites, all of them FS-01's and none of them the IR's: the nineteen canonical bitmaps and
the corrected coverage column (FS-01 OPEN-2), the tile pitch reconciliation between FS-01 §6.5's 6
pt and the probe's 0.96 pt, the tile phase origin, and whether the row-run merge is horizontal only.

**FAMILY-CONTRACTS row:** none — required only for rungs (c)/(d) (charter §6.3).

**Version arithmetic (charter §9 finding 3):** resolved in §4.1 — **a new op is a major bump, rung
(d), steering group only.** FS-08 OPEN-1's "in IR 1.1" is wrong and is retired with the row. This
RFC itself bumps nothing.

**Per-lane sign-off (protocol step 4 — every ACTIVE lane signs for itself; silence is not
approval):**

| Lane | Name | Signature/commit | Date | Position (agree / block+reason) |
|---|---|---|---|---|
| P1 Sheets (also emitter maintainers today) | the P1 lane, under `RE-490` | this commit | 2026-10-07 | **agree** — proposer; the composition is verified in §2.4 and measured in §2.8 |
| P3 Words (if staffed) | — | — | — | **not staffed** — no lane exists to sign. Explicitly **not** counted as approval (hard rule 9) |
| P4 ODS (if staffed) | — | — | — | **not staffed** — same |
| P6 Slides (if staffed) | — | — | — | **dormant** — same |

**On the standing of this sign-off block.** A rung-(b) closure binds no lane to a new construct and
adds no obligation to any backlog, so an unstaffed lane's absence costs nothing it could later be
held to — which is why this RFC closes rather than escalating as the process problem hard rule 9
describes. The one item with reach beyond OPEN-1 is §4.1's finding-3 resolution; it is flagged for
the operator's confirmation as a governance reading, and any lane may reopen either it or OPEN-1
with one link to this file (hard rule 10).

---

## Appendix A — the measurement rig

Every number in §2.8 came out of `Rendlio.Ir`'s own `IrJson.WriteUtf8` and `IrValidator.Validate`,
built from this branch. The rig is deliberately **not** committed as a project: this change window
is a documentation change and the RFC is its only artifact. So it is reproduced here in full
instead — the probe record's own lesson (the unpublished oracle-probe record FS-01-open-1-6-7-9 §7) is
that measurement tooling left outside git does not survive, and a code block in the document that
cites it does survive.

To re-run: create a directory **outside** the repo, copy the repo's `global.json` into it (so the
pinned SDK resolves), build the solution once so `Rendlio.Ir.dll` exists, then drop in the two
files below and `dotnet run -c Release`.

`measure.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Rendlio.Ir">
      <HintPath>..\path\to\repo\src\Rendlio.Ir\bin\Debug\net10.0\Rendlio.Ir.dll</HintPath>
    </Reference>
  </ItemGroup>
</Project>
```

`Program.cs`:

```csharp
using System.Globalization;
using Rendlio.Ir;

const string Sha = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
const uint Fg = 0x000000FFu;   // FS-01 §6.5's omitted-fgColor default
const uint Bg = 0xFFFFFFFFu;   // FS-01 §6.5's omitted-bgColor default
const double CellW = 48.0;     // FS-03 §2.3: 8*7+5 = 61 -> 64 px -> 48 pt
const double CellH = 15.0;     // FS-03 §3: defaultRowHeight 15 for Calibri 11
const int SerializeCap = 1_500_000;

// Four tiles are the oracle probe's recorded pixel POSITIONS; the fifth is synthetic --
// the worst case any 8x8 monochrome tile can present to a run-merger, not an Excel claim.
var g125 = new HashSet<(int, int)> { (0, 0), (2, 4), (4, 0), (6, 4) };
var tiles = new (string Name, Func<int, int, bool> On)[]
{
    ("gray125", (r, c) => g125.Contains((r, c))),
    ("lightHorizontal", (r, _) => r <= 1),
    ("darkVertical", (_, c) => c <= 3),
    ("darkGrid", (r, c) => ((r / 4) + (c / 4)) % 2 == 0),
    ("(synthetic) 1px checkerboard", (r, c) => (r + c) % 2 == 0),
};

// FS-01 §6.5: "fg set-pixels as FillRect ops merged into row-run rectangles" -- a HORIZONTAL
// merge. Vertical merging of identical adjacent rows is an extra the section does not state.
static List<(double X, double Y, double W, double H)> Runs(
    Func<int, int, bool> on, double w, double h, double pitch, bool vertical)
{
    double px = pitch / 8.0;
    int cols = (int)Math.Ceiling(w / px), rows = (int)Math.Ceiling(h / px);
    var perRow = new List<List<(int S, int E)>>();
    for (int r = 0; r < rows; r++)
    {
        var runs = new List<(int S, int E)>();
        int start = -1;
        for (int c = 0; c < cols; c++)
        {
            bool set = on(r % 8, c % 8);
            if (set && start < 0) { start = c; }
            else if (!set && start >= 0) { runs.Add((start, c)); start = -1; }
        }

        if (start >= 0) { runs.Add((start, cols)); }
        perRow.Add(runs);
    }

    var rects = new List<(double, double, double, double)>();
    for (int r = 0; r < rows;)
    {
        int span = 1;
        if (vertical)
        {
            while (r + span < rows && perRow[r].SequenceEqual(perRow[r + span])) { span++; }
        }

        foreach ((int s, int e) in perRow[r]) { rects.Add((s * px, r * px, (e - s) * px, span * px)); }
        r += span;
    }

    return rects;
}

// §2.3 -- background fillRect, then one fillRect per foreground run.
static List<IrOp> Cascade(List<(double X, double Y, double W, double H)> rs, IrRect bg)
    => [new IrFillRectOp(bg, Bg),
        .. rs.Select(r => (IrOp)new IrFillRectOp(new IrRect(r.X, r.Y, r.W, r.H), Fg))];

// §2.4 -- background fillRect, then ONE fillPath with one closed subpath per run.
static List<IrOp> OnePath(List<(double X, double Y, double W, double H)> rs, IrRect bg)
{
    var p = new List<IrPathSeg>();
    foreach ((double x, double y, double rw, double rh) in rs)
    {
        p.Add(new IrPathSeg('M', [x, y]));
        p.Add(new IrPathSeg('L', [x + rw, y]));
        p.Add(new IrPathSeg('L', [x + rw, y + rh]));
        p.Add(new IrPathSeg('L', [x, y + rh]));
        p.Add(new IrPathSeg('Z', []));
    }

    return [new IrFillRectOp(bg, Bg), new IrFillPathOp(p, Fg, IrFillRule.Nonzero)];
}

static (int Bytes, bool Valid) Measure(List<IrOp> ops)
{
    var doc = new DocumentIr(IrJson.IrVersion, new IrMeta("0.0.0", Sha, true, null),
        [], [], [new IrPage(612, 792, ops)]);
    return (IrJson.WriteUtf8(doc).Length, IrValidator.Validate(doc).IsValid);
}

var cell = new IrRect(0, 0, CellW, CellH);

// The legality claim of §2.4, verified rather than reasoned.
{
    var rs = Runs(tiles[^1].On, CellW, CellH, 6.0, true);
    var doc = new DocumentIr(IrJson.IrVersion, new IrMeta("0.0.0", Sha, true, null),
        [], [], [new IrPage(612, 792, OnePath(rs, cell))]);
    byte[] first = IrJson.WriteUtf8(doc);
    DocumentIr reread = IrJson.Read(IrJson.Write(doc));
    Console.WriteLine($"round-trip: validator={IrValidator.Validate(doc).IsValid}, "
        + $"reread validator={IrValidator.Validate(reread).IsValid}, subpaths={rs.Count}, "
        + $"bytes identical={first.AsSpan().SequenceEqual(IrJson.WriteUtf8(reread))}, len={first.Length}");
}

// Per cell (§2.8's first two tables).
Console.WriteLine();
foreach (double pitch in new[] { 6.0, 0.96 })
{
    foreach ((string name, Func<int, int, bool> on) in tiles)
    {
        var flat = Runs(on, CellW, CellH, pitch, false);
        var merged = Runs(on, CellW, CellH, pitch, true);
        var b = Measure(Cascade(merged, cell));
        var c = Measure(OnePath(merged, cell));
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "{0,5} {1,-30} rects {2,7:N0} / {3,7:N0}   cascade {4,6:N0} ops {5,10:N0} B   "
            + "path 2 ops {6,7:N0} segs {7,10:N0} B   valid {8}",
            pitch, name, flat.Count, merged.Count, merged.Count + 1, b.Bytes,
            merged.Count * 5, c.Bytes, b.Valid && c.Valid));
    }
}

// Per page (§2.8's third table): 450 default cells, every one pattern-filled, against the
// same printable area treated as ONE coalesced region. Above SerializeCap rectangles the
// rig extrapolates from the measured per-cell bytes-per-rect instead of serialising.
const double PrintW = 612.0 - (2 * 50.4), PrintH = 792.0 - (2 * 54.0);
int pcols = (int)(PrintW / CellW), prows = (int)(PrintH / CellH), cells = pcols * prows;
Console.WriteLine($"\nprintable {PrintW} x {PrintH} pt -> {pcols} x {prows} = {cells} cells\n");

foreach (double pitch in new[] { 6.0, 0.96 })
{
    foreach ((string name, Func<int, int, bool> on) in tiles)
    {
        var perCell = Runs(on, CellW, CellH, pitch, true);
        var coalesced = Runs(on, PrintW, PrintH, pitch, true);
        long pageRects = (long)perCell.Count * cells;
        double perRect = (double)Measure(Cascade(perCell, cell)).Bytes / perCell.Count;

        long pageBytes;
        bool pageExact = pageRects <= SerializeCap;
        if (pageExact)
        {
            var ops = new List<IrOp>();
            for (int i = 0; i < cells; i++)
            {
                double ox = (i % pcols) * CellW, oy = (i / pcols) * CellH;
                ops.AddRange(Cascade(
                    perCell.Select(r => (r.X + ox, r.Y + oy, r.W, r.H)).ToList(),
                    new IrRect(ox, oy, CellW, CellH)));
            }

            pageBytes = Measure(ops).Bytes;
        }
        else
        {
            pageBytes = (long)(perRect * pageRects);
        }

        bool coalExact = coalesced.Count <= SerializeCap;
        long coalBytes = coalExact
            ? Measure(Cascade(coalesced, new IrRect(0, 0, PrintW, PrintH))).Bytes
            : (long)(perRect * coalesced.Count);

        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "{0,5} {1,-30} per-cell {2,11:N0} rects {3,11:N0} ops {4}{5,13:N0} B ({6,8:F2} MiB)   "
            + "coalesced {7,11:N0} rects {8,11:N0} ops {9}{10,13:N0} B ({11,8:F2} MiB)",
            pitch, name, pageRects, pageRects + cells, pageExact ? " " : "~",
            pageBytes, pageBytes / 1048576.0, coalesced.Count, coalesced.Count + 1,
            coalExact ? " " : "~", coalBytes, coalBytes / 1048576.0));
    }
}
```

Every figure in §2.8 is one line of this program's output: the round-trip line, then the two
per-cell tables, then the page table. The three figures marked † are the ones the
`SerializeCap` branch extrapolates rather than serialises.

---

*IR-RFC-001 · filed and closed 2026-10-07 under ops `docs/IR-CHANGE-CONTROL.md` v2 §4 · answer (b),
no IR change · kept per hard rule 10 · the contract it declines to change is
`docs/FS/FS-08-layout-ir.md` and `src/Rendlio.Ir/`.*
