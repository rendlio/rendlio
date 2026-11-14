# PDF/clip-nesting

**Exercises:** FS-07 §3's page prefix `1 0 0 -1 0 H cm`, and the first four rows of FS-07 §4's
operator table — `Save` → `q`, `Restore` → `Q`, `ClipRect` → `x y w h re W n`, `FillRect` →
`r g b rg` + `x y w h re f`.
**Feature:** `F-PDF-17`.
**Owning FS section:** FS-07 §3 (coordinate mapping), §4 (op → PDF operator mapping), §5 (colour).

## Intent

One page, eleven ops, arranged so that **every fill is at a different clip depth** and each one is
placed where a dropped or mis-popped clip changes what a reader sees. A single `save`/`clipRect`/
`restore` around a single fill would produce the right operator sequence and prove almost nothing:
it agrees with an emitter that emitted `q` and `Q` in the wrong order, one that intersected nothing,
and one that let the clip leak past its `Q`.

| # | op | what it separates |
|---|---|---|
| 1 | `fillRect` 0 0 216 144, white | a fill **before** any `save`. The prefix applies to it with no `q` in front, so the first line of the golden is the `cm` and the second is already paint. |
| 2 | `save` | opens depth 1 |
| 3 | `clipRect` 36 24 144 96 | the outer clip |
| 4 | `fillRect` 0 0 216 144, blue | geometry is the **whole page**, so the only thing keeping it inside the outer rectangle is the clip. An emitter that wrote `W n` without `re`, or dropped the row entirely, paints the page blue. |
| 5 | `save` | opens depth 2 |
| 6 | `clipRect` 72 48 72 48 | strictly inside the outer clip, so the visible result is the *intersection* — which is the word §4's Notes column uses |
| 7 | `fillRect` 0 0 216 144, red | whole page again, now under both clips |
| 8 | `restore` | pops depth 2 only |
| 9 | `fillRect` 36 96.0625 144 12.25, green | entirely **inside** the outer clip and entirely **below** the inner one (`y` starts at 96.0625, the inner clip ends at 96). So it is drawn only if the `Q` at #8 popped exactly one level: a `Q` that popped both would still draw it, but so would a missing `Q` — which is what #11 separates. |
| 10 | `restore` | pops depth 1, back to no clip |
| 11 | `fillRect` 0 132 216 12, black | entirely **outside** the outer clip (`y` 132–144; the outer clip ends at 120). Drawn only if the second `Q` landed. A clip that leaked past its `Restore` erases this bar completely. |

Ops 9 and 11 are the pair that makes the nesting checkable: #9 needs the inner `Q` and not the
outer, #11 needs the outer. An emitter with one `Q` too few or too many fails one of them.

## The numbers, and why these ones

**Coordinates.** `96.0625` and `12.25` are there because the rest are integers, and an operand
formatter that dropped the fractional part, or that wrote it in the host culture's spelling, agrees
with every other coordinate on the page. `96.0625` is exactly four decimal places — the quantum
FS-08 §6.1 rule 6 already holds a point value to — so the golden shows a coordinate written verbatim
at the finest resolution the IR carries. Nothing here is rounded on the way to the operand; that is
what FS-07 §3's "written verbatim" means, and it is why the numbers in `expected.content.txt` can be
read straight off `input.ir.json`.

**Colours.** FS-07 §5 emits `component / 255` at four decimal places, so the five fills were chosen
to cover what that rule can do:

| fill | channel bytes | operands | what it shows |
|---|---|---|---|
| white | 255, 255, 255 | `1.0000 1.0000 1.0000` | the exact upper end, written with its four places rather than as `1` |
| blue | 68, 114, 196 | `0.2667 0.4471 0.7686` | 0.26666… rounds **up**, 0.44705… rounds up, 0.76862… rounds down |
| red | 192, 0, 0 | `0.7529 0.0000 0.0000` | 0.75294… rounds down, beside two exact zeros |
| green | 0, 176, 80 | `0.0000 0.6902 0.3137` | an exact zero in the **red** channel, 0.69019… rounds up, 0.31372… rounds down |
| black | 0, 0, 0 | `0.0000 0.0000 0.0000` | the exact lower end |

Every fill is **opaque** (`alpha = ff`) on purpose. FS-07 §4 prefixes a fill with a `gs` when alpha
< 255 and §5 defines the shared `ExtGState` objects it names; both belong to `F-PDF-alpha`, whose
fixture is `spec/fixtures/PDF/alpha-extgstate`. A translucent fill here would add a `gs` line to
every sequence in the golden above and move this fixture onto that row's subject — the clip nesting
is what this one separates, and one fixture per property is what makes a red diagnosable. The
opacity also keeps the page inside FS-07 OPEN-13: these five fills sit at four clip depths with no
save/restore between the paint ops, which is exactly the shape whose opaque-after-translucent case
FS-07 states no rule for.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |
| `expected.content.txt` | the golden **content stream**: the operator text of the one page, exactly as emitted. |
| `expected.pdf.sha256` | the SHA-256 of the whole produced PDF, added with the document layer (FS-07 §8) — one constant the Windows run and the Ubuntu run assert against identically. `spec/fixtures/PDF/deterministic-double-run/README.md` explains what that pin is and is not. |

There is **no `input.xlsx`**: this is an *emitter* fixture, the kind whose input is a display list
rather than a workbook, because FS-07 §1 states the emitter's contract over a `DocumentIr`. The
registry kind and its REG004 slot are `docs/FEATURE-REGISTRY-TOOLING.md` §6.5; the worked example is
`spec/fixtures/PNG/dpi-scaling/`.

There is **no `expected.pdf`**: a committed binary would be reviewable by nobody and would need
regenerating by hand on every deliberate change. `expected.pdf.sha256` is the same pin in a form a
reviewer can read, and the file it pins is written to `artifacts/pdf-determinism/` by every run of
the suite for anyone who wants to open it.

The row that used to stand here — that the produced document's assertions "wait on the PdfSharp
adapter, blocked on ADR-001 Addendum A §A.7" — is **closed**. §A.7 was settled (RE-823), the
document/xref layer landed with FS-07 §8's determinism child, and this fixture's produced PDF is now
emitted twice, byte-compared, digest-pinned across operating systems and walked by a reader written
from ISO 32000-1. FS-07 §2's division of labour is unchanged and is still what makes the golden
above the half that is ours.

## Provenance

**The golden was produced by this repository's own emitter and then read by eye against FS-07 §4's
table, line by line.** That is the whole of its provenance — there is no external oracle behind it,
no reference implementation was consulted, and no PDF viewer was asked what it thought. It is
stated plainly because a golden that *looks* authoritative is worse than one whose standing is
known: what this file pins is that the emitter keeps producing what a human once checked against the
spec table, and what it cannot pin is whether that reading of the table was right.

The two things that would catch a misreading are named siblings, not this row: `PDF/a2b-verapdf`
puts a produced document in front of veraPDF, and `PNG/pdf-raster-agreement` compares a rasterised
page against the PNG back-end, which computes its geometry independently.

Nothing here was measured from Excel, and nothing here needs to be — the fixture is about operator
emission, not about fidelity to a workbook.

- `meta.sourceSha256` is the SHA-256 of the **empty** byte string
  (`e3b0c442…b855`) because this fixture has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `fonts` and `images` are empty: text and images belong to `PDF/min-text` and the `PDF/image-*`
  rows, and a font here would only add glyph ids nobody shaped.
- The page is 216 × 144 pt (3 in × 2 in), the same size as `PNG/dpi-scaling`'s first page, so the
  two fixtures can be compared side by side when `PNG/pdf-raster-agreement` lands.

## Assertions

`tests/Rendlio.Render.Pdf.Tests/ClipNestingFixtureTests.cs` — the golden, and the reasons above:

- `Playing_the_input_reproduces_the_golden_content_stream` — the load-bearing one. Plays
  `input.ir.json` through `PdfContentWriter` and compares the result with `expected.content.txt`
  byte for byte.
- `The_golden_is_committed_with_LF_endings_and_no_BOM` — a CRLF golden would match on a Windows
  checkout and fail on Linux, in a file the repo-wide format gate does not read.
- `The_golden_opens_with_the_FS_07_flip_prefix_for_the_inputs_own_page_height` — the first line is
  `1 0 0 -1 0 144 cm`, with `H` read from the input rather than restated.
- `The_golden_carries_the_clip_sequence_FS_07_4_states` — one `x y w h re W n` per `clipRect` in
  the input, and no more.
- `The_golden_balances_q_and_Q_and_never_goes_negative` — depth never drops below zero and ends at
  zero.
- `The_golden_nests_two_clip_levels` — deepest depth is exactly 2, with two `q` and two `Q`, so the
  fixture cannot be flattened into a single-level one while keeping its name.
- `The_input_still_places_a_fill_at_each_clip_depth` — op 9 is inside the outer clip and disjoint
  from the inner one, op 11 is disjoint from the outer: the pair the Intent table above turns on.
- `The_input_paints_only_opaque_fills` — every `fillRect` has `alpha = ff`, so the fixture stays
  inside what its owner emits and does not silently start needing `F-PDF-alpha`.
- `The_input_is_the_geometry_its_readme_describes` — the page size, the eleven ops in order, and
  the coordinates and colours the tables above state.
- `The_input_is_a_valid_IR_document` — `IrValidator` reports nothing, checked in this assembly so
  the fixture does not depend on another one's discovery still finding it.

The four kind-wide checks of `tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs` apply to
`input.ir.json` here as to every emitter fixture: valid IR, its own canonical form, LF and no BOM,
and pages that carry ops.

`tests/Rendlio.Render.Pdf.Tests/Fs07DoubleRunGateTests.cs` adds the produced-document half, which
this fixture inherits by **being discovered** rather than by being listed: two emissions are
byte-identical, the emission matches `expected.pdf.sha256`, and the file is a PDF a reader written
from ISO 32000-1 can walk.

**Seen.** What a test cannot say is whether the page *looks* right, so it was looked at: the emitted
`artifacts/pdf-determinism/<tfm>/PDF-clip-nesting.pdf` was opened in a PDF viewer and read against
the Intent table above. All five fills land where the table says — the blue band clipped to the
outer rectangle, the red **intersection** of both clips inside it, the green bar spanning the outer
clip's width just below the inner clip, and the black bar spanning the **whole page** width, which
is only drawn if the second `Q` landed and is the pair of ops the fixture exists for. The bar is at
the page bottom rather than the top, which is FS-07 §3's flip working. The image is in this change's
design notes; the artefact is regenerated by every run of the suite, so anyone can repeat it.
