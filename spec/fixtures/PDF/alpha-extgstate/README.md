# PDF/alpha-extgstate

**Exercises:** FS-07 §5's alpha rule — one shared `ExtGState {ca: a/255, CA: a/255}` per distinct
alpha below 255, named `/GS1`…`/GSn` **in ascending alpha order**, applied with `gs` before the
paint op — and the `[gs]` bracket FS-07 §4 puts on its `FillRect`, `FillPath` and `StrokePath` rows
and, through "same paint state", on `Line`.
**Feature:** `F-PDF-alpha`.
**Owning FS section:** FS-07 §5 (colour and transparency), §4 (the `[gs]` prefix), §8.3 (ExtGStates
hold a fixed slot in the object traversal order).

## Intent

One page, eight paint ops: five `fillRect`s arranged so that **first-use order and ascending order
disagree on every name**, then one `fillPath`, one `strokePath` and one `line`, each translucent and
each reusing one of the fills' alphas. The first property is the whole point of the fixture: "name
them as they are first met" is the obvious implementation of §5, it is wrong, and a fixture whose
alphas happened to arrive sorted would agree with it on every byte. The second is §4's: the same
`[gs]` on every paint row, from the same table.

| # | op | alpha | what it separates |
|---|---|---|---|
| 1 | `fillRect` 0 0 216 144, white `#ffffffff` | `ff` | the **opaque** fill. §4 writes a `gs` only when alpha < 255 and §5 mints no state for 255, so this op's sequence is `rg` + `re f` with nothing in front of it. It is painted **first** — see "Why the white is first" below. |
| 2 | `fillRect` 18 24 96 96, blue `#4472c480` | `80` | the **middle** alpha, painted first among the translucent ones. An emitter naming states in first-use order gives this one `/GS1`; §5 gives it `/GS2`. |
| 3 | `fillRect` 60 24 96 96, red `#c0000020` | `20` | the **lowest** alpha, painted second. §5 gives it `/GS1`, so the golden's first `gs` line is `/GS2 gs` and its second is `/GS1 gs` — descending, in a file whose resource table ascends. |
| 4 | `fillRect` 102 24 96 96, green `#00b050c0` | `c0` | the **highest** alpha, painted third. Completes a paint order (`80`, `20`, `c0`) that is neither ascending nor descending, so a sort in either direction is distinguishable from no sort. |
| 5 | `fillRect` 18 108 180 24, black `#00000080` | `80` | a **repeat** of op 2's alpha. §5 says *one shared* state, so this must reference `/GS2` rather than mint a fourth — and it must write its own `gs` line, because §5 applies the state "before the paint op" and coalescing two of them would make the bytes a function of op adjacency. |
| 6 | `fillPath` M 30 138 L 108 6 L 186 138 Z, orange `#ed7d3180`, nonzero | `80` | the **`FillPath` row's `[gs]`**: `/GS2 gs`, then `rg`, then the path, then `f`. The same state ops 2 and 5 name — shared across rows, not per row. |
| 7 | `strokePath` M 12 132 C 60 0 156 0 204 132, purple `#7030a0c0`, 6 pt, round cap and join, solid | `c0` | the **`StrokePath` row's `[gs]`**: `/GS3 gs` in front of `RG`, `w`, `[] 0 d` and `1 J 1 j 10 M`. §5's one object carries `CA` as well as `ca`, so a stroke needs no state of its own and names op 4's. |
| 8 | `line` 6 72 → 210 72, black `#00000020`, 8 pt, solid | `20` | the **`Line` row's `[gs]`**: `/GS1 gs`, then `StrokePath`'s "same paint state" at `0 J 0 j`. Names op 3's state, the lowest, so the three new `gs` lines run `/GS2`, `/GS3`, `/GS1` — once more neither ascending nor descending. |

Ops 2–4 **overlap**: bar 1 spans x 18–114, bar 2 spans 60–156, bar 3 spans 102–198, so there is a
two-deep strip either side and a three-deep strip at 102–114. Op 5 crosses all three at y 108–120
and extends to 132, below their feet at 120. Ops 6–8 cross the bars too: the triangle spans x 30–186
and y 6–138, the arch starts and ends below the bars with its control points above them, and the
band runs through all three at y 72. That is what makes the page worth *looking* at — three disjoint
bars would each composite against white only, a translucent op on white alone shows nothing about
compositing, and a page painted with three identical alphas would look almost the same.

## The three rows that are not rectangles

FS-07 §4 puts `[gs]` on `FillRect`, `FillPath` and `StrokePath`, and its `Line` row draws
`StrokePath`'s "same paint state". The three non-rectangle rows landed opaque first, under
`F-PDF-17` (`spec/fixtures/PDF/dash-strokes`), with a placeholder refusal whose message named
`F-PDF-alpha` as what would lift it; ops 6–8 are that refusal lifted. Two decisions about them:

- **They reuse the fills' three alphas** rather than adding a fourth, so `expected.extgstates.txt`
  is unchanged and the count claim stays "exactly three". What they add is the `gs` on three more
  rows and the fact that **every state is named by two different rows** — `80` by a `fillRect` and
  the `fillPath`, `c0` by a `fillRect` and the `strokePath`, `20` by a `fillRect` and the `line`.
  §5's "one shared ExtGState per distinct alpha" is a statement about the document, not about a
  row, and this is the page that says so in bytes. The cost is that this fixture cannot tell a
  collector that reads path and stroke ops from one that ignores them; that claim is
  `PdfExtGStateTableTests`', over synthetic documents whose alphas no `fillRect` carries.
- **A stroke's alpha rides the same object as a fill's.** §5's dictionary carries both `ca` and
  `CA` from one value, so a translucent stroke names the state a fill of that alpha names and no
  stroking-only state exists. Op 7 is the byte-level statement of that.

The `TextRun` row carries `[gs]` too and is not emitted yet; its `gs` belongs to whichever of the
alpha and text-run children lands second.

## Why the white is first

FS-07 **OPEN-13**. §4 prefixes a paint row with a `gs` only when alpha < 255, and §5 mints an
`ExtGState` only for alphas below 255 — so an opaque op has no object to name and inherits the
`ca`/`CA` the last `gs` established. Two adjacent paint ops, the first translucent and the second
opaque, would therefore paint the second one translucent, from a display list FS-08 admits. FS-07
states no rule for restoring full opacity, so the emitter infers none and refuses that sequence
(`PdfContentWriter.EstablishAlpha`, on every paint row).

This fixture is therefore **not** a test of that refusal, and its op order is a property rather than
an accident: the opaque fill leads, every op after it — fill, path, stroke and line — is
translucent, and `The_opaque_fill_is_painted_first_which_is_what_keeps_the_page_inside_OPEN_12`
says so. The refusal's own assertions are unit-level, in `PdfContentWriterTests`, because a fixture
cannot carry a display list its owner declines to play.

## The numbers, and why these ones

**Coordinates.** All integers, deliberately. `PDF/clip-nesting` already carries the fractional
coordinate that pins FS-07 §3's "written verbatim" (`96.0625`, `12.25`); repeating it here would add
a second fixture with the same subject and make a red ambiguous. What this file's numbers have to
be is *readable* — a reader checks the golden's `re`, `m`, `l` and `c` operands straight off the op
table above.

**Alphas.** `20`, `80` and `c0` — 32, 128 and 192 — because §5's `a / 255` at four decimals must
round in both directions and the three of them do:

| alpha | `a / 255` | `ca`/`CA` operand | what it shows |
|---|---|---|---|
| `20` (32) | 0.1254901… | `0.1255` | rounds **up** at the fourth place |
| `80` (128) | 0.5019607… | `0.5020` | rounds up, and shows the trailing zero four fixed places produce |
| `c0` (192) | 0.7529411… | `0.7529` | rounds **down** |

`c0` also appears as a **colour** component — it is the red channel of op 3's `#c00000`, written
`0.7529` in the same golden — so the two operands can be read side by side and any drift between
the colour rule and the alpha rule shows up as two spellings of one number.
`spec/fixtures/PDF/clip-nesting` covers the ends of the colour rule (`0.0000`, `1.0000`); the
fixture here covers the alpha rule, and `PdfOperandsTests` sweeps all 256 components.

**Colours.** The three bars reuse `clip-nesting`'s blue, red and green (`#4472c4`, `#c00000`,
`#00b050`), and ops 6 and 7 reuse `dash-strokes`' orange and purple (`#ed7d31`, `#7030a0`), so
every `rg`/`RG` line here is directly comparable with a golden that already pins the same triple,
and a channel-order slip shows against it.

**Stroke state.** Op 7 takes round caps and joins and op 8 takes `line`'s two constants, both solid
(`[] 0 d`), so the stroke half of §4's table is present without duplicating `dash-strokes`' subject
— the dash arrays and the six cap/join values are that fixture's, and this one adds only the `gs`
in front of them.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |
| `expected.content.txt` | the golden **content stream**: the operator text of the one page, exactly as emitted, including the seven `gs` lines. |
| `expected.extgstates.txt` | the golden **`ExtGState` table**: one line per state, `/GSn` then the dictionary. |
| `expected.pdf.sha256` | the **cross-platform pin** of the whole produced PDF — the SHA-256 the Windows run and the Ubuntu run assert against identically, on both target frameworks (FS-07 §8's acceptance, `Fs07DoubleRunGateTests`). |

There is **no `input.xlsx`**: this is an *emitter* fixture, the kind whose input is a display list
rather than a workbook, because FS-07 §1 states the emitter's contract over a `DocumentIr`. The
registry kind and its REG004 slot are `docs/FEATURE-REGISTRY-TOOLING.md` §6.5; the worked example is
`spec/fixtures/PNG/dpi-scaling/`.

**`expected.extgstates.txt` is a second golden, and its layout is this fixture's own.** A content
stream can only *reference* an `ExtGState`; the object that carries `ca`/`CA` into a PDF is written
by the document layer — `PdfSharpEmitter.BeginDoc`, since RE-689 landed FS-07 §5's document half —
as one indirect dictionary per state in §8.3's ExtGState slot, with the page's
`/Resources /ExtGState` naming them. In the produced file the three objects are numbered 3, 4 and 5
(after the DocInfo dictionary and the catalog, before the page tree and the page), each reads
`<< /ca X /CA X >>` with PdfSharp's line breaks between the entries, and the page carries
`/ExtGState << /GS1 3 0 R /GS2 4 0 R /GS3 5 0 R >>`. `Fs07ObjectOrderTests` reads those objects back
**token for token** against `PdfExtGState.DictionaryText` — the two operands are written into the
file as PDF literals carrying the table's own text, so `0.5020` in this listing is `0.5020` in the
object, not a second formatter's `0.502`. This file therefore pins the same claim — count, order,
names, operands — in one reviewable text file. Both halves of every line are strings the emitter
itself produces (`PdfExtGState.Name` and `.DictionaryText`); the space between them and the line
break are the only things this file chooses, and neither reaches a PDF. `SpecFixtures.ExtGStateListing`
is where that layout lives.

**What the page object carries besides the resources, measured rather than assumed.** PdfSharp
writes `/Group << /CS/DeviceRGB /S/Transparency >>` on the page dictionary of every page of every
document this emitter produces — the opaque fixtures' pages carry the same entry, and it is inside
every committed digest of this fixture set. That is a page-group attributes dictionary (ISO 32000-1
§11.4.7), not a transparency-group XObject, and this fixture adds nothing to it; the `ExtGState`
dictionaries themselves carry no `/BM`, `/SMask` or group, and the assertions below say so. Whether
the page group is what ISO 19005-2 wants beside a translucent op is a question for the veraPDF run
`PDF/a2b-verapdf`'s owner takes, and it is recorded here so that reader finds the entry already
named rather than discovering it.

Note what the dictionaries do **not** carry: no `/BM`, no `/Type`, no `/SMask`, no transparency
group. §5 names two entries and says blend mode is always Normal; `/Normal` is the value ISO 32000-1
Table 58 gives an absent `BM`, and Table 58 makes `/Type` optional — so writing either would be a
byte no clause of FS-07 asks for, and §7 row 9 (transparency restricted to Normal blend + `ca`/`CA`
+ image `SMask`) is satisfied by the absence rather than by a declaration. §7 row 8's acceptance for
the OUT features is that the emitter *has no code paths* for them, and this is the same discipline.

There is **no `expected.pdf`**, for `PDF/deterministic-double-run`'s reason: a committed 2 814-byte
binary would be reviewable by nobody, the digest is the same pin in a form a person can read, and
the file it pins is written to `artifacts/pdf-determinism/<tfm>/PDF-alpha-extgstate.pdf` on every
run of the suite for anyone who wants to open it. FS-07 §2 divides the work so that the content
stream is generated here as raw operator text while the object/xref/serialisation layer is the PDF
library's; the two content goldens pin the half that is ours, and the digest pins the whole.

## Provenance

**Both goldens were written by hand from FS-07 §4 and §5, and then reproduced by this repository's
own emitter.** That is the whole of their provenance — no external oracle, no reference
implementation, no PDF viewer was asked what it thought, and nothing here was measured from Excel,
because the fixture is about operator emission and not about fidelity to a workbook. Stated plainly
because a golden that *looks* authoritative is worse than one whose standing is known: what these
files pin is that the emitter keeps producing what a human once checked against the spec text, and
what they cannot pin is whether that reading was right.

The rendered page **was** looked at, which is the one check a golden cannot make — first, when the
goldens were written, as a minimal PDF assembled around them by hand; then, when the document half
landed, as the **produced document itself**, `artifacts/pdf-determinism/net10.0/PDF-alpha-extgstate.pdf`,
opened and rasterised by MuPDF 1.29 (through PyMuPDF 1.28) at 4× with no warning: the three bars
composite two- and three-deep over each other and over the white background; the black bar at their
feet reads as grey over white and darkens each bar where it crosses it; the orange triangle tints
everything under it at half strength and is pale where it stands on white alone; the purple arch is
nearly solid and takes a different cast over each bar it crosses; and the black band is a faint grey
stripe on white that is still faintly there across all three bars. Nine sampled points, each the
compositing arithmetic of the ops that cover it over white, rounded to the nearest level: white
ground `(255, 255, 255)`; blue alone `(160, 183, 224)` against `(161, 184, 225)`; blue under red
`(163, 160, 196)` against `(165, 161, 197)`; the three-deep strip under the orange triangle
`(138, 148, 78)` against `(139, 149, 79)`; the black bar over white `(126, 126, 126)` against
`(127, 127, 127)` and over blue `(79, 90, 111)` against `(80, 92, 112)`; the band over white
`(223, 223, 223)` exactly; the arch over white `(147, 99, 183)` exactly; green alone
`(63, 195, 123)` against `(63, 196, 123)`. Every sample sits within two levels of the arithmetic
and never above it, which is the ExtGStates being honoured by a renderer this repository did not
write, through the page's own `/Resources`. That is a statement about the pixels, not about the
bytes; the digest is the statement about the bytes.

The two things that would catch a misreading of the spec text are named siblings, not this row:
`PDF/a2b-verapdf` puts a produced document in front of veraPDF (§7 row 9 is the transparency rule it
would fail), and `PNG/pdf-raster-agreement` compares a rasterised page against the PNG back-end,
which composites alpha independently — `Fs07OpMappingTests.A_partly_transparent_fill_composites_over_what_is_already_there`
is that back-end's own assertion today.

- `meta.sourceSha256` is the SHA-256 of the **empty** byte string
  (`e3b0c442…b855`) because this fixture has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `fonts` and `images` are empty: a translucent text run belongs to the row that lands `TextRun`,
  and an image's transparency is an `SMask` (§6, M1S) rather than a constant alpha.
- The page is 216 × 144 pt (3 in × 2 in), the same size as `PDF/clip-nesting` and `PNG/dpi-scaling`'s
  first page, so the three can be compared side by side.
- Every op is one of the four paint rows the emitter implements — `fillRect`, `fillPath`,
  `strokePath`, `line` — and nothing else: no `save`/`restore`/`clipRect` (that stack is
  `clip-nesting`'s subject), no text, no image. The collection pass reads all five colour-bearing
  op types regardless; that claim is asserted over synthetic documents in
  `PdfExtGStateTableTests`, not here.

## Assertions

`tests/Rendlio.Render.Pdf.Tests/AlphaExtGStateFixtureTests.cs` — the two goldens, and the reasons
above:

- `Playing_the_input_reproduces_the_golden_content_stream` — the load-bearing one. Plays
  `input.ir.json` through `IrPlayback` into `PdfContentWriter` and compares with
  `expected.content.txt`.
- `The_bytes_the_seam_returns_are_the_goldens_bytes` — the same claim over bytes, from
  `IrPlayback.Play`'s return value, where a BOM or a non-ASCII byte would enter.
- `Collecting_the_input_reproduces_the_golden_ExtGState_table` — the resource half, against
  `expected.extgstates.txt`.
- `Playing_the_input_twice_produces_byte_identical_streams` — FS-07 §8's own acceptance clause. It
  matters more here than for an opaque fixture: the names come out of a `HashSet`, whose iteration
  order is not §5's, so a dropped sort could still produce one self-consistent run.
- `Playing_the_input_under_a_hostile_number_culture_reproduces_the_golden` — `0,5020` is not a parse
  error, it is two operands where the dictionary declares one.
- `A_golden_is_committed_with_LF_endings_and_no_BOM` — over both files. A CRLF golden matches on a
  Windows checkout and fails on Linux, in files the repo-wide format gate does not read.
- `The_table_holds_one_state_per_distinct_alpha_and_no_more` — eight ops, four alphas, one of them
  opaque and three of them repeated, so three states is the answer only if the collection is
  distinct **and** excludes 255.
- `GS1_is_the_lowest_alpha_and_the_names_ascend_with_it` — §5's ordering, three ways.
- `The_names_are_not_the_ones_first_use_order_would_have_given` — the firing control. Without it
  "ascending" and "first-use" would be the same claim over this page.
- `Every_dictionary_carries_ca_and_CA_at_four_decimals_and_nothing_else` — anchored, so a third
  entry cannot slip in, plus the three operand strings above.
- `The_opaque_fill_carries_no_gs_and_every_translucent_op_carries_its_own` — seven `gs` lines for
  seven translucent ops, on a path and a stroke as on a fill, and none for the white background.
- `Each_state_is_shared_by_a_fill_and_by_one_of_the_three_other_rows` — the golden's `gs` lines
  paired with the input's translucent ops in paint order: every name is written by two different
  rows.
- `The_stream_names_no_blend_mode_no_soft_mask_and_no_transparency_group` — §7 row 9's acceptance.
- `The_input_paints_every_row_that_carries_section_4s_gs_prefix_and_is_emitted`, and
  `The_input_is_the_geometry_and_the_colours_its_readme_describes` — the op table above.
- `The_three_bars_overlap_so_the_alphas_composite_rather_than_sit_side_by_side` and
  `The_path_the_stroke_and_the_line_all_cross_the_bars` — what a well-meaning edit would flatten.
- `The_opaque_fill_is_painted_first_which_is_what_keeps_the_page_inside_OPEN_12` — the order the
  section above explains.
- `The_input_is_a_valid_IR_document` — `IrValidator` reports nothing, checked in this assembly so
  the fixture does not depend on another one's discovery still finding it.

The four kind-wide checks of `tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs` apply to
`input.ir.json` here as to every emitter fixture: valid IR, its own canonical form, LF and no BOM,
and pages that carry ops. `ContentStreamSyntaxTests` reads `expected.content.txt` as one of its
three goldens, so every line of it lexes, every operator is handed the operand count ISO 32000-1
fixes for it — `gs` one name — and every number is in §7.3.3's one form.

**The produced document** — FS-07 §5's other half, landed by RE-689 on `PdfSharpEmitter`, and
asserted over this fixture because it is the one in the tree whose document fills §8.3's ExtGState
slot:

- `Fs07DoubleRunGateTests` — by discovery, the moment `input.ir.json` existed: two emissions
  byte-identical; `Emission_matches_the_committed_cross_platform_digest` against
  `expected.pdf.sha256`; `The_emission_is_a_PDF_a_reader_can_walk`; and
  `The_page_stream_inflates_to_the_fixtures_own_golden`, which inflates the page's stream object
  out of the produced file with `System.IO.Compression.ZLibStream` and compares it with
  `expected.content.txt` — so the seven `gs` lines are read back out of a whole document, not only
  out of the writer.
- `Fs07InvarianceTests.Every_fixture_emitted_under_a_comma_decimal_culture_matches_its_committed_digest`
  — the same digest under a comma-decimal host culture.
- `Fs07ObjectOrderTests.The_ExtGState_objects_take_section_8_3s_slot_between_the_catalog_and_the_first_page`
  — the three objects after the catalog and before the page, consecutive, named `/GS1`…`/GS3` in the
  table's order from the page's `/Resources /ExtGState`, every reference resolving;
  `Each_ExtGState_object_is_the_tables_dictionary_token_for_token` — each object is
  `expected.extgstates.txt`'s dictionary, token for token, with the three rounding cases as the
  operands; `Every_page_names_every_state_and_each_state_is_one_object_shared_by_the_pages` — over a
  synthetic three-page document, one object per state and every page naming all of them.
- `PdfSharpEmitterTests.A_translucent_op_of_the_constructed_document_writes_its_gs_and_the_page_names_the_state`
  and `A_translucent_op_the_documents_table_lacks_is_refused_rather_than_painted_opaque` — the
  emitter is constructed over the document it plays; a translucent op of another document is refused
  by name rather than painted opaque.

The two produced-PDF assertions of FS-07's Fixtures table — that a viewer opens the file and the
translucent ops composite where the IR says — are met: the first by `The_emission_is_a_PDF_a_reader_can_walk`
and by MuPDF opening the artefact without a warning, the second by the sampled render under
"Provenance" above, which is a person's check and is repeated from the artefact on any run.
