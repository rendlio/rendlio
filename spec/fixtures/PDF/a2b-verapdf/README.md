# PDF/A-2b conformance — FS-07 §7 rows 1–10

**Exercises:** FS-07 §7's whole checklist, and §9's metadata table under it.
**Features:** `F-PDF-a2b`, `F-PDF-metadata`, `F-PDF-outputintent`.
**Owning FS section:** FS-07 §7 (the PDF/A-2b conformance checklist), §9 (metadata), §5 (colour),
§8.3 (the slot the OutputIntent and its ICC stream hold in the object traversal), §8.4 (the streams
are Flate'd by the in-tree encoder — except the metadata stream, which ISO 19005-2 §6.6.2.3 makes
unfiltered).

## The acceptance bar is met, and here is exactly what met it

FS-07's Fixtures table gives this row the whole of §7: *"`PDF/a2b-verapdf` | §7 rows 1–10 | veraPDF
reports 0 failed rules"*. **veraPDF now runs**, in CI and from a developer's shell, over the
`PdfProfile.PdfA2b` emission of every `spec/fixtures/PDF/*` fixture — this one included — **and over
one document a workbook produced**, `PDF/workbook-to-pdfa` (RE-991), which is the only input in the
set that a parse rather than a hand-authored display list is behind. The bar is zero failed rules.
`tools/verapdf-gate/README.md` is the gate; `build.yml`'s *"PDF/A-2b conformance"* step is where CI
runs it and uploads the report.

| §7 row | Requirement | State here |
|---|---|---|
| 1 | XMP metadata packet, `pdfaid:part=2` / `conformance=B` | **asserted** — written for `PdfA2b` and absent from `Pdf17`, plus veraPDF |
| 2 | DocInfo ↔ XMP consistency | **asserted** — both halves read off the produced file, per field, plus veraPDF |
| **3** | **Embedded ICC sRGB OutputIntent (`GTS_PDFA1`), single** | **asserted** — the two objects in isolation (below) *and* the catalog's `/OutputIntents` in the produced file |
| 4 | All fonts embedded and subset | **asserted** on `PDF/min-text`, in both profiles; this input has no fonts |
| 5 | `.notdef` never referenced | **asserted** — `PDF/a2b-notdef-tofu` reaches it (RE-691): no produced PdfA2b page references gid 0, and the `Pdf17` control arm shows all six, plus veraPDF |
| 6 | CIDSet present and correct | **asserted** on `PDF/min-text`, in both profiles — and this is the row the gate corrected (below) |
| 7 | No encryption | **asserted** — no `/Encrypt` in any produced trailer, and no code path in the emitter |
| 8 | No JS / launch actions / embedded files / annotations / AcroForms | **asserted** — absent from every produced document, absent from the emitter's source, and unrepresentable in the IR |
| 9 | Transparency restricted to Normal + `ca`/`CA` + image `SMask` | **asserted** on `PDF/alpha-extgstate`; the image half is **also asserted** since RE-1231, on `PDF/image-png-alpha` under this profile (`ImageFixtureTests`) |
| 10 | Content-stream operator hygiene | **asserted** — every produced page stream goes through §4's operator table, and the profile changes no operator |
| — | **veraPDF reports 0 failed rules** | **met** — 17 documents, 17 compliant, 0 failed rules, 144 passed rules each (veraPDF 1.30.2, profile PDF/A-2b), re-measured 2026-11-18 with `PDF/workbook-to-pdfa` in the set |

`tests/Rendlio.Render.Pdf.Tests/Fs07PdfA2bChecklistTests.cs` is the row-by-row class; every "asserted"
above is one of its tests, and each says which fixture reaches it.

**Where "17 documents" comes from, since it is not a count of fixtures.** The gate recurses
`artifacts/pdf-a2b/`, and `PdfEmission.ArtifactDirectory` is per target framework — so every
`spec/fixtures/PDF/*/input.ir.json` is validated once under `net8.0` and once under `net10.0`. There
are **8** such fixtures today (`a2b-notdef-tofu`, `a2b-verapdf`, `alpha-extgstate`, `clip-nesting`,
`dash-strokes`, `deterministic-double-run`, `metadata-xml-escape`, `min-text`; `size-budget` has no
`input.ir.json` and so emits no document), and 8 × 2 = 16. **The seventeenth is not one of these**:
RE-991 added `spec/fixtures/PDF/workbook-to-pdfa`, whose input is an `input.xlsx` rather than a
display list, and `Rendlio.Engine.Tests` writes its PDF/A-2b emission into a sibling directory the
gate recurses into (`tools/verapdf-gate/README.md` §"Where the documents come from" has the
arrangement and why it is a sibling). That one is single-framework, because its test project is.

Every part of that arithmetic moves on its own: a new emitter fixture adds two documents without
anyone editing this file, and a second workbook fixture would add one — which is why the row above is
a measurement to re-take rather than a constant to maintain. RE-691 is that happening once (it added
the eighth emitter fixture) and RE-991 twice over (it added the first document here that a *parse*
produced), and both times this paragraph was re-measured rather than reasoned.

### Row 5 was the one row the bar did not cover, and the tripwire is what closed it

`.notdef` never referenced (ISO 19005-2 §6.2.11.8, W7002) had no fixture: no document this tree could
produce drew a missing glyph, so veraPDF had nothing to report for that row and the green above did
not cover it. This section used to say so, and `No_fixture_reaches_row_5_yet_and_this_is_what_says_so`
asserted the *absence* — of the fixture, and of a gid-0 reference in any fixture's display list —
precisely so that the day the child landed, the checklist would say so rather than stay quietly nine
rows long.

**It did exactly that.** RE-691 added `spec/fixtures/PDF/a2b-notdef-tofu`, the absence test reddened
on the fixture it was watching for, and it was replaced by the rule:
`Row_5_notdef_is_never_referenced_by_any_produced_PdfA2b_document` sweeps **every** produced PdfA2b
page rather than the new fixture alone, so a second fixture that drew a tofu would be covered by
existing. The new fixture is validated like every other, and if row 5 regressed the gate goes red —
which is what wiring the validator before the last row landed was for.

Row 5 is also the one row for which the two profiles' operators differ, and that is the requirement
rather than a violation of row 10: a page that draws a missing glyph *shows* it under `Pdf17` and
draws its outline under `PdfA2b`. `Row_10_the_conformance_profile_changes_no_operator_except_row_5s_substitution`
carries that exception, keyed off the display list rather than off a fixture's name.

### What the gate found the first time it ran, and what moved because of it

RE-690 wired the gate over the **six** fixtures that existed on its branch at the time —
`PDF/metadata-xml-escape` arrived afterwards with a rebase, making the set seven — and the numbers in
this section are that first run's, deliberately left in them. Five of the six were clean.
`PDF/min-text` failed **one** rule — ISO 19005-2 §6.2.11.4.2
test 2: a `CIDSet` "shall identify all CIDs which are present in the font program, regardless of
whether a CID in the font is referenced or used by the PDF or not".

§7 row 6's implementation column had read *"generated from used-gid set"*, and it had a passing test.
With §4's `/CIDToGIDMap /Identity` a CID is a gid, and FS-06 §11.3's subset keeps the face's original
ids — a dropped glyph loses its outline, not its slot — so that fixture's Carlito subset **defines
2 783 glyphs and draws 20**, and a set built from the retained gids listed 20 of them. FS-06 §11.6's
handoff now carries the subset program's `maxp.numGlyphs`, `EmbedFont` takes it, and the set is
written from it. **The row had a test, the test passed, and the row was wrong** — which is the whole
argument for a checklist whose acceptance column is an instrument this repository did not write.

## Intent

One US-Letter page, two opaque `fillRect` ops. The page is deliberately plain: FS-07 §5's claim is
that a `DeviceRGB` operand *means something* because of the OutputIntent, so the input needs
colour on it and needs nothing else. A blank page would let every assertion below hold over a
document the output intent characterises nothing in.

`#4472c4ff` is the same blue `PDF/clip-nesting` uses, so the two fixtures' colour operands can be
read against each other; both fills are `alpha = ff`, which keeps this input inside what its
owner emits (a translucent fill would need `F-PDF-alpha`'s `gs`).

## The two objects, and why they are goldens rather than a PDF

FS-07 §2 divides the emitter so the object/xref/serialisation layer is the PDF library's. What *is*
ours is the content of the two objects §8.3 puts in the OutputIntent's slot, and each is one line of
ASCII:

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |
| `expected.outputintent.txt` | the golden `/OutputIntent` dictionary — the single element of the catalog's `/OutputIntents` array. |
| `expected.destoutputprofile.txt` | the golden `/DestOutputProfile` stream dictionary — its `/N`, `/Alternate`, filter and length. |
| `expected.pdf.sha256` | the SHA-256 of the **whole produced PDF** — one constant the Windows run and the Ubuntu run assert against identically. Read the section below before reading anything into it. |

The row that used to stand here — that "the document assembler is blocked on ADR-001 Addendum A
§A.7, so there is no `expected.pdf` to produce yet" — is **closed**. §A.7 was settled (RE-823) and
the PdfSharp document/xref layer landed with FS-07 §8's determinism child, so this fixture's input
now emits a whole document: `tests/Rendlio.Render.Pdf.Tests/Fs07DoubleRunGateTests.cs` discovers
every `spec/fixtures/PDF/*/input.ir.json` and emits it twice, byte-compares the two, checks the
digest above and walks the file with a reader written from ISO 32000-1. There is still no
`expected.pdf`: a committed binary would be reviewable by nobody and would need regenerating by
hand on every deliberate change. The emitted file is written to `artifacts/pdf-determinism/<tfm>/`
by every run of the suite for anyone who wants to open it.

### The digest is a change detector, and it is **not** PDF/A coverage

**Nothing about `expected.pdf.sha256` moves a single row of the table above.** It says the emitter
keeps producing the same bytes on both operating systems and both target frameworks; it says nothing
about whether those bytes conform to ISO 19005-2 — that is veraPDF's sentence and nothing here
substitutes for it. The two claims are independent in both directions: a document can reproduce
byte-for-byte and fail every rule in §7, and a conforming one can differ between platforms.

**It is also over the `Pdf17` emission, not the `PdfA2b` one.** FS-07 §8's acceptance is about *the*
produced document, and the produced document is what `--format pdf` writes; the PdfA2b emission of
the same input differs from it by one `rdf:Description` and lives in `artifacts/pdf-a2b/<tfm>/` for
the validator rather than under a digest of its own. `PdfSharpEmitterTests` is where that "one
description and nothing else" is asserted, so the digest below and the gate above are known to be
looking at almost the same bytes without either having to pin the other's.

The prediction this section used to carry has come true and is worth keeping as a record: it said
"the day someone lands `/OutputIntents` on the document, this constant moves, and a moved constant is
a commit somebody wrote rather than a drift nobody noticed." RE-690 landed them — and `/Producer`,
and the packet — and every one of the six digests that existed on its branch moved, in that commit,
deliberately. The seventh, `PDF/metadata-xml-escape`'s, arrived later with a rebase and was re-pinned
in its own commit for the same reason: it had been pinned against PdfSharp's packet, and the packet
is this front's now.
`spec/fixtures/PDF/deterministic-double-run/README.md` §"The cross-platform pin, and what it is not"
is the full statement of the pattern.

There is **no `input.xlsx`**: this is an *emitter* fixture, whose input is a display list rather
than a workbook (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5, REG004's `input.ir.json` slot).

**The ICC stream's payload is not a golden and could not usefully be one** — it is 611 bytes of
zlib. It is pinned by inflating it and comparing against the vendored profile itself, which is a
stronger check than a byte-golden of the compressed form: it holds whatever the FS-07 §8.4 encoder
does, and it fails if the stream stops being the bundled profile.

## The numbers, and why these ones

**`4 0 R`.** FS-07 §8.3 fixes the traversal — catalog, XMP metadata, then "OutputIntent + ICC
stream" — so with the packet at object 2 the pair lands at 3 and 4 and the ICC stream is the second
of them. It is the **caller's** number, not a claim this front makes: the emitter takes it as a
parameter, and `The_dictionary_references_the_object_number_it_is_given` is what keeps it one. A
change to §8.3's order moves this constant and this golden together and touches no code.

The produced document now agrees with that number, and by a different route: PdfSharp creates the
DocInfo dictionary in its constructor and the catalog on first access, so a document numbers 1
DocInfo, 2 catalog, then the pair at 3 and 4 — and the packet, which PdfSharp places at save time,
takes the *last* number rather than the second. Two derivations, one answer; §8.3's own remarks and
`Fs07TraversalOrder` carry why the clause constrains the relative order rather than the ordinals.

**`/N 3` and `/Alternate /DeviceRGB`.** Read from the bundled profile's own data colour space
(`RGB `), not written down beside it. The bundled profile is RGB, so these are also what a hardcoded
pair would produce — `tests/Rendlio.Render.Pdf.Tests/IccProfileHeaderTests.cs` is what tells the two
implementations apart, over the greyscale and CMYK headers this tree has no asset for.

**`/Length 611`.** The length of the *encoded* data, which is the profile's 736 bytes through
`PinnedFlate` at FS-07 §8.4's level 6. Deterministic across OS and both target frameworks by
construction — that is ADR-015's whole claim — so pinning it is a determinism assertion and not a
hostage to the platform.

## Provenance

**The two goldens were produced by this repository's own emitter and then read by eye against
FS-07 §7 row 3, ISO 32000-1 §14.11.5 (output intents) and §8.6.5.5 (ICC streams), key by key.**
That is the whole of their provenance — no external oracle, no reference implementation, no PDF
viewer was asked what it thought. It is stated plainly because a golden that *looks* authoritative
is worse than one whose standing is known: what these files pin is that the emitter keeps producing
what a human once checked against those clauses, and what they cannot pin is whether that reading
was right. **The thing that would catch a misreading is veraPDF, which is this fixture's own
acceptance bar — and it is wired up now (RE-690), so that reading has been checked by something
other than the eye that made it: 144 rules, 0 failed, over the produced document these two goldens
describe.** The goldens' standing is unchanged by that; what has changed is that a misreading would
now be caught somewhere.

The vendored profile is a different matter and is *not* read by eye: its bytes are tied to
upstream's history by a git blob SHA-1 and to this repository by a SHA-256, both in
`src/Rendlio.Render.Pdf/Assets/manifest.json` and both re-derivable from the command in ADR-016.

- `meta.sourceSha256` is the SHA-256 of the **empty** byte string (`e3b0c442…b855`) because this
  fixture has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `fonts` and `images` are empty — rows 4–6 belong to `F-PDF-embed-subset`, and a font here would
  only add glyph ids nobody shaped.

## Assertions

`tests/Rendlio.Render.Pdf.Tests/A2bVeraPdfFixtureTests.cs`:

- `Both_profiles_get_the_same_single_output_intent` — **the load-bearing one.** FS-07 §5 and §7 row
  3 each say the output intent is present in both profiles, and the natural misreading (gate it on
  `PdfA2b`, since §7 is the PDF/A-2b checklist) would leave every `Pdf17` document's colour meaning
  unstated. Every other assertion in the file passes under that misreading.
- `A_profile_FS_07_states_no_rule_for_is_refused` — a third `PdfProfile` member cannot inherit this
  decision by compiling.
- `The_golden_is_the_output_intent_dictionary` and
  `The_golden_is_the_dest_output_profile_stream_dictionary` — the two goldens, byte for byte, with
  `/Length` taken from the compressor rather than restated.
- `The_output_intent_subtype_is_GTS_PDFA1` — the subtype, off the golden as well as off the
  constant. ISO 19005-2 kept PDF/A-1's key, so this is the one spelling a validator looks for.
- `The_golden_carries_exactly_one_output_intent` — one `/Type`, one `/S`, one `/DestOutputProfile`.
  That a produced file's `/OutputIntents` array has exactly this one element is the veraPDF
  sibling's; this is as far as the claim goes without a document assembler.
- `The_stream_data_inflates_to_the_bundled_profile_byte_for_byte` — inflated with the *platform*
  decompressor, which shares no code with the encoder that wrote it, so a self-consistent but
  non-conforming stream fails here instead of agreeing with itself.
- `The_stream_dictionary_states_N_and_Alternate_from_the_profile` — the wiring reaches the header.
- `The_dictionary_references_the_object_number_it_is_given` — `4 0 R` is a parameter, and object 0
  is refused.
- `The_condition_identifier_needs_no_PDF_string_escaping` — the premise behind writing
  `(sRGB IEC61966-2.1)` with no escaper, so a value that ever needed one fails here rather than
  producing an unparseable file.
- `The_goldens_are_committed_with_LF_endings_and_no_BOM` — a CRLF golden matches on a Windows
  checkout and fails on Linux, in files the repo-wide format gate does not read.
- `The_input_is_a_valid_IR_document` and
  `The_input_is_one_US_Letter_page_of_opaque_DeviceRGB_fills` — the input is what this README says.

`tests/Rendlio.Render.Pdf.Tests/BundledIccProfileTests.cs` covers the vendored side: the manifest
against the bytes in both directions, the embedded copy against the file under `src/`, the header
facts against the manifest's own columns, the CC0 text, and that ADR-016 states the pin the manifest
was built from.

`tests/Rendlio.Render.Pdf.Tests/IccProfileHeaderTests.cs` covers the greyscale and CMYK headers that
tell a read `/N` from a hardcoded one.

`tests/Rendlio.Render.Pdf.Tests/Fs07DoubleRunGateTests.cs` covers this directory the way it covers
every `spec/fixtures/PDF/*` with an `input.ir.json` — two emissions byte-compared, the digest above,
one line of lower-case hex with LF, and the produced file walked by a reader written from ISO
32000-1. Those rows are FS-07 §8's, not §7's; none of them looks at an output intent.

The four kind-wide checks of `tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs` apply to
`input.ir.json` here as to every emitter fixture: valid IR, its own canonical form, LF and no BOM,
and pages that carry ops.

`tests/Rendlio.Render.Pdf.Tests/Fs07PdfA2bChecklistTests.cs` is §7's checklist row by row, over
documents the emitter produced rather than over the two dictionaries in isolation — the completion
the row-3 child said would come "with the veraPDF sibling". The table at the top of this file says
which row each test serves; the rows this fixture's own input reaches are 1, 2, 3, 7, 8 and 10, and
the class names the fixture that reaches each of the others.

`tools/verapdf-gate/verapdf-gate.ps1` is the acceptance bar itself. It validates the `PdfA2b`
emission of this fixture and of every other, at zero failed rules, and `build.yml` runs it on every
push and pull request. **That is the row FS-07's Fixtures table names, and it is the only thing here
that can meet it** — everything above is the emitter's side of a requirement whose judge is an
instrument this repository did not write.
