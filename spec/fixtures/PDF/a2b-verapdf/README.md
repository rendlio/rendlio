# PDF/a2b-verapdf

**Exercises:** FS-07 §7 row 3 — the embedded ICC sRGB OutputIntent, subtype `GTS_PDFA1`, one of
it, in **both** conformance profiles (FS-07 §5).
**Feature:** `F-PDF-outputintent`.
**Owning FS section:** FS-07 §7 (the PDF/A-2b conformance checklist), §5 (colour), §8.3 (the slot
the OutputIntent and its ICC stream hold in the object traversal), §8.4 (the stream is Flate'd by
the in-tree encoder).

## This directory is incomplete on purpose, and here is exactly how

FS-07's own Fixtures table gives this row the whole of §7: *"`PDF/a2b-verapdf` | §7 rows 1–10 |
veraPDF reports 0 failed rules"*. **Row 3 is the only row asserted here today, and veraPDF is not
run by anything in this repository.** Nothing in this directory is evidence that a produced
document passes PDF/A-2b validation; the strongest claim it makes is that the two objects such a
document will carry for row 3 are the ones §7 row 3 describes. **That includes
`expected.pdf.sha256`**, which arrived with FS-07 §8's determinism gate and is a cross-platform
change detector over a document that carries neither of them yet — see "The digest is a change
detector" below before reading it as coverage of any row.

| §7 row | Requirement | State here |
|---|---|---|
| 1 | XMP metadata packet, `pdfaid:part=2` / `conformance=B` | **pending** — `F-PDF-metadata` |
| 2 | DocInfo ↔ XMP consistency | **pending** — `F-PDF-metadata` |
| **3** | **Embedded ICC sRGB OutputIntent (`GTS_PDFA1`), single** | **asserted here** (see Assertions) |
| 4 | All fonts embedded and subset | **pending** — `F-PDF-embed-subset`; this input has no fonts |
| 5 | `.notdef` never referenced | **pending** — `F-PDF-embed-subset`; no text on the page |
| 6 | CIDSet present and correct | **pending** — `F-PDF-embed-subset` |
| 7 | No encryption | **pending** — asserted by veraPDF; `F-PDF-encryption` is OUT, so the emitter has no code path |
| 8 | No JS / launch actions / embedded files / annotations / AcroForms | **pending** — asserted by veraPDF; `F-PDF-annotations` is OUT |
| 9 | Transparency restricted to Normal + `ca`/`CA` + image `SMask` | **pending** — `F-PDF-alpha`; this input is fully opaque |
| 10 | Content-stream operator hygiene | **pending** — veraPDF; the operator table itself is `PDF/clip-nesting` |
| — | **veraPDF reports 0 failed rules** | **pending** — `F-PDF-a2b`. This is the row's acceptance bar and nothing here substitutes for it. |

Two things row 3 leaves for the veraPDF sibling rather than settling here, both stated so neither
reads as done:

- **`/Info` and `/RegistryName` are not written.** ISO 32000-1 table 365 makes only
  `/OutputConditionIdentifier` required of an output-intent dictionary, and FS-07 §7 row 3 names no
  other entry, so nothing here invents one. Whether a validator wants `/Info` when the condition is
  not a registered characterization is a question veraPDF answers, not this fixture.
- **The bundled profile's `desc` tag reads `sRGB`, while `/OutputConditionIdentifier` reads
  `sRGB IEC61966-2.1`** — the FS row's own words. `docs/adr/016-bundled-srgb-icc-profile.md`
  records why the profile is the one it is and what to do if a rule ever compares the two.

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
keeps producing the same bytes on both operating systems and both target frameworks; it says
nothing about whether those bytes conform to ISO 19005-2. Read against that table specifically:
today's emission carries **no `/OutputIntents` array at all** and **no `pdfaid` XMP properties at
all** — the two objects this fixture pins are constructed and asserted in isolation, and the
document layer does not yet place them (`Fs07ObjectSlot.OutputIntent` is an empty slot, and
`src/Rendlio.Render.Pdf/Fs07TraversalOrder.cs` is where that is recorded). So rows 1–10 are exactly
as pending as they were before the digest existed, and the row that matters — *veraPDF reports 0
failed rules* — is still owned by `F-PDF-a2b` and still has nothing in this repository running it.

What the digest is worth is this: the day someone lands `/OutputIntents` on the document, this
constant moves, and a moved constant is a commit somebody wrote rather than a drift nobody noticed.
`spec/fixtures/PDF/deterministic-double-run/README.md` §"The cross-platform pin, and what it is not"
is the full statement of the pattern; this fixture is inside FS-07 §8's acceptance by the act of
carrying an `input.ir.json`, which is the discovery working as designed and not a claim about §7.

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
acceptance bar and is not yet wired up.**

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
