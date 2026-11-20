# PDF/workbook-to-pdfa

**Exercises:** FS-10 §2's `--format pdfa` end to end — a workbook's bytes to a **PDF/A-2b** document
through `Rendlio.Engine`'s `WorkbookConversion`, with no CLI involved. Within that: FS-07 §7 rows 1–5
(the conformance checklist's reachable half), §9 (one `PdfDocMeta` behind DocInfo and the XMP packet),
§8.1–§8.3 (the pinned dates, the `/ID` pair, the object order) and FS-09 §2 (`pages`, `sheets[]`).

**Registered under:** `F-PDF-a2b`. It is that feature's third fixture and its **first from a
workbook** — `PDF/a2b-verapdf` and `PDF/a2b-notdef-tofu` state a hand-authored display list and
assert what the emitter writes, and neither has an `input.xlsx` to show that a *workbook* reaches the
profile at all.

**Expected outcome:** one PDF/A-2b file of **33 464 bytes**, one page, `result.status = "warnings"`
with no warning at all — the status is the one `approximated` entry's, below — and `pages.count = 1`.

## Why this fixture exists

`WorkbookConversion` refused `--format pdfa` by name for as long as `PdfSharpEmitter.BeginDoc`
threw on the profile. That refusal was correct while it lasted: mapping the flag through before the
emitter could serve it would have surfaced a user's `--format pdfa` as an unhandled exception and
exit 5 "internal error", which FS-00 §10 forbids for a request an emitter simply cannot meet. RE-690
and RE-691 landed the profile, and RE-991 — the change that adds this directory — deleted the
refusal and mapped `OutputFormat.PdfA` onto `PdfProfile.PdfA2b`.

So what this fixture pins is the seam that change created, and it is the only fixture that can:
FS-07 §7's checklist had been measured entirely over IR nobody parsed from a file.

## Intent

**The input is the same workbook `PDF/workbook-to-pdf` converts**, and that is the design rather
than a convenience. The two fixtures differ in exactly one option, so every difference between their
outputs is the profile's and nothing else's — which is what makes the byte-count comparison below a
measurement of what PDF/A-2b costs this document rather than a pair of unrelated numbers.

### The input is a copy, on purpose

`input.xlsx` is a **byte-for-byte copy** of
[`spec/fixtures/TXT/metrics-default-row-height/input.xlsx`](../../TXT/metrics-default-row-height/input.xlsx)
— same sha256, `595d49fd23c83d2aa6f9b2a106119e8f17302fc5a3b432698981c238d7135658`, 3 607 bytes. Its
row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) carries that file's verdict,
evidence and Excel build because it **is** that file.

Copied rather than authored for the reason `PDF/workbook-to-pdf`, `PNG/cli-pages` and
`PARSE/cli-stdin-stdout` were: XLV021 wants an *observed* verdict and only a probe run against local
Excel can write one ([`spec/fixtures/README.md`](../../README.md) §4), and this fixture's subject is
what the engine does with a workbook rather than what is in it.
`WorkbookToPdfaFixtureTests.The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is`
compares the two files, so regenerating either one reds a named test rather than letting that hash
go stale.

## Ground truth

**Measured on this tree, from the produced file.** Every number below is asserted by
`WorkbookToPdfaFixtureTests.Every_number_the_README_publishes_as_ground_truth_is_the_one_this_run_produces`
or by the named test in the right-hand column; none is a transcription that nothing checks.

| fact | value | where it comes from |
|---|---|---|
| PDF header | `%PDF-1.7` | **not a mistake** — see below |
| file size | 33 464 bytes | well under FS-07 §12's 52 428 800, so no W7001 |
| the same workbook as PDF 1.7 | 33 275 bytes | `PDF/workbook-to-pdf`'s own pinned size |
| **what the profile costs this document** | **+189 bytes** | one `rdf:Description` in the XMP packet, and nothing on the page |
| XMP packet | 1 287 characters | FS-07 §9's packet, spliced in by `PdfBytes.ReplaceMetadataPacket` |
| `pdfaid:part` / `pdfaid:conformance` | `2` / `B` | FS-07 §7 row 1, ISO 19005-2 §6.6.4 |
| `/OutputIntents` | one element, `GTS_PDFA1`, `sRGB IEC61966-2.1` | FS-07 §7 row 3 |
| pages | 1 | one worksheet, one print area, US Letter at 612 × 792 pt |
| ops on the page | 17 | identical to the PDF 1.7 arm — the profile changes no op on this document |
| fonts | 1 — Carlito, embedded, `TAG+Carlito` | FS-07 §7 row 4 |
| warnings | `W9001` (`warn`) | FS-15 §12, once per conversion |
| feature entries | one — `F-LAY-spill` `approximated`, count 3, at `Metrics!A1`, `A2`, `A3` | the layout stage's and not the profile's; `PDF/workbook-to-pdf` explains it, FS-03 **OPEN-46** owns it |
| `sheets[]` | `[{ "name": "Metrics", "index": 0, "printed": true }]` | FS-09 §2 |
| DocInfo `/Title` | `input` | FS-07 §9 rule 2 — the input file name's stem |

### The header is PDF 1.7's, and that is the specification's own answer

ISO 19005-2 defines PDF/A-2 as a profile **of** PDF 1.7: it constrains what a file may contain, not
what version it declares. So a conforming document and an ordinary one open with the same eight
bytes, and the conformance claim lives in the XMP packet — which is exactly why row 1 exists and why
row 1's second half (a PDF 1.7 document must *not* carry `pdfaid`) is the half worth asserting. A
test expecting a different header here would be asserting a rule ISO 19005-2 has not got, and the
constant carries that sentence in its own doc comment.

### +189 bytes, and why the number is this small

The `pdfaid` description is the whole of what `PdfProfile.PdfA2b` adds to *this* document, because
this workbook's text substitutes no glyph (below). Everything else FS-07 §7 asks for — the embedded
sRGB OutputIntent, the embedded and subset font, the CIDSet, the absence of encryption and of every
row-8 construct — is written in **both** profiles already, which is FS-07 §5's and §7 rows 3–4's own
"both profiles" wording. A fixture whose PDF/A-2b arm were dramatically larger would mean one of
those rows was being satisfied only when asked for, and that is the failure this number would catch.

### The deterministic digest

```
sha256(out.pdf) = d4169c75a772e133bd5382f5d6c0d7192b8c736bc140d0737d5c0b864ae9a0b9
```

**One constant, asserted by the Windows run and by the Ubuntu run** — `PDF/workbook-to-pdf`'s
pattern under the other profile, and FS-07 §8's acceptance ("emitted on linux-x64 and win-x64 …
and cross-compared") reduced to one workbook. It holds for the reasons that fixture's README gives —
FS-08 §6's canonical serializer, FS-06 §11.5's content-derived subset tags, FS-07 §8.3's fixed object
order and ADR-015's in-tree Flate — plus one this arm adds: the packet is spliced into the saved
bytes and every xref offset it moved is corrected by arithmetic, so a document whose splice were not
deterministic would differ here and nowhere else.

**It also moves with the engine version**, and in one more place than the PDF 1.7 arm's does: FS-07
§9 puts `Rendlio Sheets <semver>` in `Producer`, and FS-07 §7 row 2 puts the same string in the
packet. The digest above was measured at **1.0.0** and the test asserts that version *first*, so a
release bump reds with the cause named.

## FS-07 §7, row by row, as this fixture reaches it

| row | how this fixture stands |
|---|---|
| 1 — `pdfaid` identification | **asserted** on the produced file, both halves: written here, absent from the `--format pdf` arm of the same workbook |
| 2 — DocInfo ↔ XMP consistency | **asserted** after decoding, per field, plus a `--title` run for the rule-1 arm |
| 3 — embedded sRGB OutputIntent | **asserted** — one element, `GTS_PDFA1`, and the stream inflates to the vendored profile read off disk |
| 4 — fonts embedded and subset | **asserted** — this workbook's own Carlito subset, `/FontFile2` present, `TAG+Family` |
| 5 — `.notdef` never referenced | **control arm only** — see below |
| 6 — CIDSet | not asserted here; `PDF/min-text` is that row's fixture, in both profiles |
| 7–10 — encryption, actions, transparency, operator hygiene | swept over **every** produced PdfA2b document by `Fs07PdfA2bChecklistTests`, this one included once it reaches the artefact directory |
| — veraPDF, zero failed rules | **met on this document**: 144 rules passed, 0 failed (veraPDF 1.30.2, profile PDF/A-2b, measured 2026-11-18) |

### Row 5 is not reached by this workbook, and the README says so rather than asserting around it

This workbook's three cells are Latin text rendered in Carlito, which covers every one of their code
points. Nothing is missing, no glyph is substituted, **no W7002 is raised**, and the produced page
references no gid 0 — so row 5's substitution is not exercised here at all. Stating that is the
honest thing: a row a fixture never reaches reads exactly like a row that works.

`Row_5_this_workbooks_text_reaches_no_missing_glyph_so_nothing_is_substituted` asserts the absence,
which makes this document a **control arm** rather than a gap. The other arm is
`Row_5_a_workbook_whose_text_no_face_can_draw_raises_W7002_under_pdfa_and_not_under_pdf`, driven over
[`spec/fixtures/LAY/wrap-dictionary-script`](../../LAY/wrap-dictionary-script/) — the one committed
workbook whose text no bundled face covers (FS-06 §2 bundles Carlito and Caladea; neither has a Thai
`cmap` entry), so every code point reaches the page as gid 0. Under `--format pdfa` that run raises
W7002 and grows the document from 32 570 to 79 519 bytes for the placeholder outlines; under
`--format pdf` it raises nothing and shows the glyphs. The pair is what makes W7002 reaching a report
a measured fact.

**That pair is also what proved a gap in the wiring, and the same change closed it.** RE-691 gave the
emitter its two tallies and gave `PdfNotdefPlaceholders.Record` the job of turning them into W7002
and W7004 — and left the call to "whoever drove the playback". Nobody did: the counts are non-zero
only under `PdfA2b`, and until RE-991 no pipeline could reach that profile, so the recorder had no
production call site and a substituted glyph would have reached a user's document with nothing in the
report saying so. `WorkbookConversion` calls it now, beside `PdfSizeBudget.Record` and for the same
reason.

## The veraPDF bar, measured on a workbook for the first time

FS-07 §7 closes with *"CI gate: veraPDF (approved, CI only) runs on every PdfA2b fixture and on the
corpus sample; **zero** failed rules is the acceptance bar."* Until this fixture, every document that
bar had ever been measured on came from a hand-authored `input.ir.json`.

`WorkbookToPdfaFixtureTests.The_document_the_veraPDF_gate_validates_is_written_for_this_workbook`
writes this fixture's PDF/A-2b emission into **`artifacts/pdf-a2b/engine-<tfm>/`**, and
`tools/verapdf-gate` recurses `artifacts/pdf-a2b/` — so it is in the gate's input set by the act of
existing, exactly as an emitter fixture is.

**A directory of its own, and that is the arrangement rather than a detail.**
`Fs07PdfA2bChecklistTests` clears `artifacts/pdf-a2b/<tfm>/` and then asserts its *exact* contents;
both of those calls are top-directory-only. The two assemblies run concurrently under
`dotnet test rendlio.sln`, so a document written into the same directory could be deleted by that
clear or break that equality depending on which won the race, and a sibling directory makes both
impossible by construction. The test asserts its file through the **gate's own** recursive discovery
rule rather than by trusting the path, so the day that stops holding a named test says so.

Measured 2026-11-18, veraPDF 1.30.2: **17 documents, 17 compliant, 0 failed rules, 144 passed rules
each** — the 16 the emitter fixtures produce (8 fixtures × 2 target frameworks) plus this one.

## Assertions

`tests/Rendlio.Engine.Tests/WorkbookToPdfaFixtureTests.cs`:

1. The input is the byte-for-byte copy its ledger row says it is.
2. One PDF/A-2b file, through `ConversionEngine.Convert`, with no CLI involved.
3. Two deterministic runs are byte-identical; the digest is the one constant above; the version it
   was measured at is checked first.
4. Row 1: the packet carries `pdfaid:part 2` / `conformance B`, and the `--format pdf` arm of the
   same workbook carries no `pdfaid` at all.
5. Row 2: DocInfo and the packet agree on Producer, Creator, both dates and Title, after decoding —
   the dates compared as *instants* through `System.DateTimeOffset`, which shares no code with
   either writer. A `--title` run reaches both halves and is XML-escaped in one of them.
6. Row 3: one `/OutputIntents` element, `GTS_PDFA1`, whose `/DestOutputProfile` inflates to the
   vendored ICC file read off disk — the independent route to those bytes, not the embedded resource
   the emitter read.
7. Row 4: every font the document declares is embedded (`/FontFile2` with a stream), subset
   (`TAG+Family`), and named identically in all three of its objects.
8. Row 5, both arms: this workbook substitutes nothing, and `LAY/wrap-dictionary-script` under
   `--format pdfa` raises W7002 at `info` where its `--format pdf` run raises none.
9. The profile is an emitter decision: both arms emit one canonical display list, byte for byte.
10. The `--format pdf` arm of *this* workbook is the document `PDF/workbook-to-pdf` pins — the
    assertion that says this change moved which profile `pdfa` selects and moved nothing else.
11. The run's warning list is empty, and its feature list is exactly the one
    `F-LAY-spill` `approximated` entry the `--format pdf` arm records at the same three cells, with
    no substitution and no missing font: selecting PDF/A-2b costs this workbook nothing of its own
    on the FS-09 §4 ladder. The entry is FS-03 **OPEN-46**'s — the three cells are clipped at the
    print range's own edge — and it is what puts both arms at exit 1.
12. The document the veraPDF gate validates is written, and found by the gate's own discovery rule.
13. Every number in the "Ground truth" table above is the one this run produces.

`WorkbookConversionTests` keeps the other half of the FS-10 §2 `--format` row: `png` is still refused
by name, and `UnsupportedOutputFormatException` is still what a format reaching no front raises.

## Provenance

Nothing generates this directory. `input.xlsx` is copied from `TXT/metrics-default-row-height`, whose
own README §Provenance states how those bytes were authored (`TextFixtures.Build` in
`tests/Rendlio.Ooxml.Tests/TextFixtures.cs`, six parts, hand-authored OPC, **not** produced by
Excel).

There is **no `expected.ir.json`**: the targeted assertions above are this fixture's expectation (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5, REG005). There is no
`input.ir.json` either, which is what keeps this directory out of `PdfEmission.DiscoverFixtures`'
emitter set: this is a *workbook* fixture that happens to live under `spec/fixtures/PDF/`, as
`PDF/workbook-to-pdf` is.

**No `expected.pdf` and no `expected.pdf.sha256`.** The digest belongs beside the engine version it
was measured at, and splitting the two across a file and a source constant is how one of them goes
stale — `PDF/workbook-to-pdf`'s README states the same choice for the same reason.
