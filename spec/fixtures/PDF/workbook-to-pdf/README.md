# PDF/workbook-to-pdf

**Exercises:** FS-00 §3's pipeline end to end for `--format pdf` — PARSE → MODEL → the FS-06 text
stage → LAYOUT → FS-06 §11's subsetting → FS-07 §1's emitter → FS-12 §10's write scope — as
`Rendlio.Engine`'s `WorkbookConversion` composes it. Within that: FS-07 §8.1 (the pinned dates),
§8.2 (the `/ID` pair), §8.6 (what a non-deterministic run differs in), §9 (Title, Producer, Creator),
FS-09 §2 (`pages`, `sheets[]`, `timings`) and FS-10 §2 (`--pages`, `--emit-ir`, `--title`).

**Registered under:** `F-PDF-17`, `F-PDF-deterministic` and `F-PDF-embed-subset` — the three FS-07
rows a whole conversion is the first thing to exercise together. The PDF rows already have fixtures
that drive the emitter from a hand-authored display list (`PDF/min-text`, `PDF/clip-nesting`,
`PDF/deterministic-double-run`); what none of them can show is that a **workbook** reaches them, and
that is this one's subject.

**Expected outcome:** one PDF 1.7 file of **33 275 bytes**, one page, `result.status = "warnings"`
with no warning at all — the status is the one `approximated` entry's, below — and `pages.count = 1`.

## Intent

The smallest workbook that still makes every stage do something.

| what the package states | why the pipeline needs it |
|---|---|
| a Normal cell style naming **Carlito 11 pt** directly | FS-03 §2.1's Normal face is resolved through FS-06 §1 before the stage runs; naming the bundled family means the run resolves it with **no substitution**, so the report carries no warning at all |
| three inline-string cells | FS-03 §8's cell pass has text to shape, so HarfBuzz runs, glyphs reach `TextShaper.Usage`, and FS-06 §11 has a union to subset from. An empty grid would produce a document with no font at all and the subset half of this fixture would assert nothing |
| one visible worksheet | `sheets[]` has one row and `pages.count` is 1, so both numbers are readable by hand |
| no `sheetFormatPr`, no `@ht`, no `cols` | the row heights and column widths are **derived** rather than stated, so the page geometry below is FS-03 §3.1's arithmetic over the face's own tables and not a transcription of the file |

### The input is a copy, on purpose

`input.xlsx` is a **byte-for-byte copy** of
[`spec/fixtures/TXT/metrics-default-row-height/input.xlsx`](../../TXT/metrics-default-row-height/input.xlsx)
— same sha256, `595d49fd23c83d2aa6f9b2a106119e8f17302fc5a3b432698981c238d7135658`, 3 607 bytes. Its
row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) carries that file's verdict,
evidence and Excel build because it **is** that file.

Copied rather than authored for the reason `PNG/cli-pages` and `PARSE/cli-stdin-stdout` were:
XLV021 wants an *observed* verdict and only a probe run against local Excel can write one
([`spec/fixtures/README.md`](../../README.md) §4), and this fixture's subject is what the engine does
with a workbook rather than what is in it. `WorkbookToPdfFixtureTests.The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is`
compares the two files, so regenerating either one reds a named test rather than letting that hash go
stale.

## Ground truth

**Measured on this tree, from the produced file** — the numbers below are what the run does, not a
prediction of it. Every one of them is asserted by a named test; none is a transcription that
nothing checks.

The test is
`WorkbookToPdfFixtureTests.Every_number_the_README_publishes_as_ground_truth_is_the_one_this_run_produces`
for the rows that are otherwise only prose — the file size, the page size, the op count, the font's
family and weight, the text-op and distinct-gid counts, and the emitted IR's size below — and the
named test in the right-hand column for the rest. **The digest does not stand in for them.** It pins
the file, so it moves when any of these moves; it also moves for a hundred other reasons and names
none of them, which is the difference between a digest and an assertion, and is why editing `17` to
`18` here has to red something that says `17`.

| fact | value | where it comes from |
|---|---|---|
| PDF header | `%PDF-1.7` | FS-07 §7's `Pdf17` profile |
| file size | 33 275 bytes | well under FS-07 §12's 52 428 800, so no W7001 |
| pages | 1 | one worksheet, one print area, US Letter at 612 × 792 pt |
| ops on the page | 17 | FS-03 §12's layers: `fillRect` (1), the body clip frame, three clipped `text` runs (§8 — the clip is §8.10's, at the print range's own edge; see below), and the FS-15 §9 `fillPath` last |
| fonts | 1 — Carlito, weight 400, upright | FS-08 §3's `fonts[]`, in first-use order |
| text ops | 3, over 25 distinct gids | one per cell |
| warnings | `W9001` (`warn`) | FS-15 §12, once per conversion |
| feature entries | one — `F-LAY-spill` `approximated`, count 3, at `Metrics!A1`, `A2`, `A3` | FS-09 §3 filters `rendered` in convert mode; this one is FS-03 **OPEN-46**'s and is the reason the three runs are clipped |
| font substitutions | none | Carlito is named directly and is bundled |
| `sheets[]` | `[{ "name": "Metrics", "index": 0, "printed": true }]` | FS-09 §2 |
| `meta.title` | `null` | FS-08 §3: `--title` verbatim, and no `--title` was passed |
| DocInfo `/Title` | `input` | FS-07 §9 rule 2 — the input file name's stem |

### The exit-1 arithmetic

`W9001` is not the only thing between this run and exit 0, and saying which the other thing is is a
claim about the whole report rather than about the warning list. `fonts.substitutions[]` is empty,
`fonts.missing[]` is empty, and no entry is `unsupported` — so nothing here reaches exit 2. But
`features[]` is not empty: the workbook's three cells are texts wider than column A, column A is the
last column FS-03 §4.2's trimming kept (nothing in B onwards is significant), so §8.8's walk has no
neighbour inside the print range to ask and §8.10 clips each cell at A's own right edge. The page's
content stream still carries each run whole — that is what the ops row's "three clipped `text` runs"
says, a wrapper around a run and not a shortened one: the three `TJ` arrays hold 26, 39 and 26
glyphs inside a 51 pt clip. So what the page loses is the ink past column A and nothing else. A text
*extractor* may report the shortened string instead, because it applies the clip — `q … re W n` is
what that is for — so this claim is checked against `Contents` rather than against an extraction.
Whether Excel widens the automatic print range for overflow text is unmeasured — FS-03
**OPEN-46** — so the clip is one `F-LAY-spill` **`approximated`** occurrence (count 3) naming that
row, and FS-09 §4 puts `approximated` on the same rung as a warning.

So the ladder sees no warning and one `approximated`, and gives `result.status = "warnings"`,
exit **1**, on the entry alone: this fixture is the shape of a conversion whose only deviation is one recorded,
located, explained clip — which is what a compatibility report is for.
`WorkbookToPdfFixtureTests` asserts every half of it, the three cell references included. **The pinned bytes do not move for any of this** — a report
entry is not ink, and `out.pdf` is the same 13 216 bytes it was before the entry existed.

### The deterministic digest

```
sha256(out.pdf) = 2e8637417e0c31ac7b2762a1beecb757e029333544dc4eeb2703b12288a7f1c7
```

**One constant, asserted by the Windows run and by the Ubuntu run** —
`TXT/subset-determinism`'s and `Fs07FlateDeterminismTests`' pattern, and FS-07 §8's acceptance
("the corpus sample is emitted on linux-x64 and win-x64 … and cross-compared") reduced to one
workbook. It holds because every stage between the bytes and the file is pinned: FS-08 §6's
canonical serializer, FS-06 §11.5's content-derived subset tags, FS-07 §8.3's fixed object order,
and ADR-015's in-tree Flate — the platform compressor differs between win-x64 and linux-x64 by 310
bytes on a page stream, which is exactly why the encoder is first-party.

**It also moves with the engine version, and that is not a leak in the pin.** FS-07 §9 makes
`Producer` = `Rendlio Sheets <semver>`, so the version is a string in every document this pipeline
writes; the digest above was measured at **1.0.0**, and the test asserts that version *first* so a
release bump reds with the cause named rather than with a hex mismatch to diagnose. Nothing else
this build carries reaches the file: the release date, the commit and `meta.engineVersion` are in the
report and the IR, not in the PDF.

### The `/ID` pair

Both entries are the first 16 bytes of `SHA-256(inputBytes ‖ canonicalizedOptionsJson)` (FS-07 §8.2),
and the test **derives** them from those two halves rather than transcribing a hex constant: the
options half goes through `CanonicalOptions`, which is FS-10 §7.1's only implementation and the same
one the engine used. So what is pinned is that the engine hashed the input's *bytes* and those
options — not that one constant in a test still matches another in the source.

A non-deterministic run of the same workbook writes the 16 bytes the **host** supplied and the
instant the **host** read (FS-07 §8.6). Neither is produced inside `src/Rendlio.*`: FS-00 §9 bans the
clock and every random source there, and `EngineDeterminismSourceTests` sweeps the project's sources
for both by name. They arrive on `ConversionRequest.Now` and `ConversionRequest.Entropy`, and a
non-deterministic run that finds either missing is refused rather than quietly stamped with the year
2000.

## What the fixture refuses

Three refusals ride on this workbook, each with its FS-10 Open-decisions row and its documented
fallback. None of them invents a warning code — FS-00 §15 rule 2 makes that an FS change — and none
of them leaves a file behind. The first was two formats until RE-991 and is one now.

| asked for | outcome | row |
|---|---|---|
| `--format png` | refused by name, before the input is opened | not a silence: FS-07 §10's rasteriser is a sibling child of the same parent, and emitting a PDF under that name would be the approximation FS-00 §3 R2 exists to prevent |
| `--pages 9` on this one-page document | refused, naming the page and the count, no document | **FS-10 OPEN-10** — the row's own example, at the row's own scale |
| a workbook whose every selected sheet ends FS-03 §4.2's way | refused, "no sheet has printable content"; the report still carries its W3021s | **FS-10 OPEN-19** |

**`--format pdfa` used to be in that first row and no longer is.** It was refused here for as long as
`PdfSharpEmitter.BeginDoc(PdfA2b)` threw — deliberately, so that a user's `pdfa` could not arrive as
an unhandled exception and exit 5 — and RE-690 and RE-691 landed the profile the refusal was waiting
for. RE-991 mapped the flag onto it: `pdfa` now selects `PdfProfile.PdfA2b` through the same
pipeline, and [`spec/fixtures/PDF/workbook-to-pdfa`](../workbook-to-pdfa/) is the fixture for it —
the same workbook, the other profile, with the two documents' sizes published against each other.

`--pages 1-1000` — the "how a script says everything" shape OPEN-10 names as the cost of refusing —
is refused too, and it reports page **2**: the smallest page the document has not got, which is the
number a user has to change something about.

The zero-page arm is driven over
[`spec/fixtures/PARSE/workbook-sheets`](../../PARSE/workbook-sheets/), which is three empty
worksheets and a chartsheet — exactly the input FS-10 OPEN-19 is about, and the one
`PARSE/cli-exitcodes-ladder` now drives through the command to say that the composition exists.

## `--emit-ir`

The canonical IR is written **through the same FS-12 §10 scope as the document**, so a run that is
refused after LAYOUT leaves neither file: the diagnostic is promoted all-or-nothing with the thing it
describes. `IrValidator` runs before the serializer, as `OutputProtocol.WriteIrFile` does and for its
reason — FS-08 §7 returns every finding with a JSON path where the serializer stops at the first.

The emitted bytes are canonical exactly when re-serializing what they parse to reproduces them, which
is what `Emit_ir_writes_a_validator_clean_canonical_document_beside_the_pdf` asserts. Their size is
pinned with the other ground-truth numbers above.

## Assertions

`tests/Rendlio.Engine.Tests/WorkbookToPdfFixtureTests.cs` — the document and the report:

1. The input is the byte-for-byte copy its ledger row says it is.
2. One PDF 1.7 file, through `ConversionEngine.Convert`, with no CLI involved.
3. Two deterministic runs are byte-identical; the digest is the one constant above; the version it
   was measured at is checked first.
4. Both `/ID` entries are FS-07 §8.2's digest, derived from the two halves.
5. A non-deterministic run writes the host's entropy and the host's instant; a deterministic one
   pins both dates to `D:20000101000000Z`.
6. DocInfo carries §9's `Producer` and `Creator` and the file-name stem as `/Title`; a `--title`
   is carried verbatim; a run with no file name and no `--title` **omits** the field (§9 rule 3,
   FS-07 OPEN-4).
7. Every font the document declares is embedded, with a six-letter FS-06 §11.5 `TAG+Family` name.
8. Every gid a text op draws is in the embedded subset — read off the CIDFont's `/W` array, which
   `PdfEmbeddedFont` writes from the retained set and from nothing else.
9. `pages.count` is the document's page count; `sheets[]` is the workbook's sheets in workbook order;
   the three stage timings are the governor's and sum to no more than the total.
10. The run's warning list is empty, with the four other halves of the exit-0 arithmetic.
11. `--emit-ir` writes a validator-clean canonical document that describes the document written.
12. Every number in the "Ground truth" table above is the one this run produces — the row that keeps
    that section's own claim honest.

Two of those carry a precondition rather than standing alone: the digest and the two byte counts are
checked only after `RendlioBuild.Version` matches the version they were measured at, because FS-07
§9 puts the semantic version in `Producer` and FS-08 §3 puts it in `meta.engineVersion`. A release
bump therefore reds with that cause named instead of leaving a hex or a byte count to be diagnosed.

`tests/Rendlio.Engine.Tests/WorkbookConversionTests.cs` — what the pipeline refuses and what it
demands of the host: the three refusals above, the smallest-missing-page rule, the two host-supplied
values, an entropy of the wrong length, FS-10 §7.1's two "a null here is a defect" rows, the
stream destination's FS-12 §10.5 buffering, `PageSelection.TryResolve` against a real page count, and
the one cost FS-10 OPEN-10's cell records — that a narrowed run's `sheets[].printed` and its
`pages.count` describe different documents, driven over `spec/fixtures/PNG/cli-pages`, whose four
sheets of one page each are the smallest committed workbook a selection can narrow *across* sheets.

`PageSelection`'s parse half stays pinned by `tests/Rendlio.Cli.Tests/PageSelectionTests.cs`, beside
the argument reader that is its other consumer; the type itself moved to `Rendlio.Engine` in this
change, because the engine cannot reference the CLI and two copies of a selection are two FS-07 §8.2
document ids.

## Provenance

Nothing generates this directory. `input.xlsx` is copied from `TXT/metrics-default-row-height`, whose
own README §Provenance states how those bytes were authored
(`TextFixtures.Build` in `tests/Rendlio.Ooxml.Tests/TextFixtures.cs`, six parts, hand-authored OPC,
**not** produced by Excel). There is no `expected.ir.json`: the targeted assertions above are this
fixture's expectation
(`docs/FEATURE-REGISTRY-TOOLING.md` §6.5, REG005).

**No `expected.pdf`, and no `expected.pdf.sha256` file either.** `PDF/deterministic-double-run` keeps
its digest in a committed file because its input is a committed display list and the pair is the
fixture; here the digest belongs beside the version it was measured at, and splitting the two across
a file and a source constant is how one of them goes stale.
