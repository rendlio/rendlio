# verapdf-gate

FS-07 §7's acceptance instrument, wired.

§7's PDF/A-2b conformance checklist gives eight of its ten rows one acceptance column — **veraPDF**
— and closes with:

> CI gate: veraPDF (approved, CI only) runs on every PdfA2b fixture and on the corpus sample;
> **zero** failed rules is the acceptance bar.

`verapdf-gate.ps1` is that gate. It validates every PDF/A-2b document the test suite emitted, writes
veraPDF's own machine-readable report and a failed-rule summary as artefacts, and exits non-zero on
a single failed rule.

## Running it

```bash
dotnet test tests/Rendlio.Render.Pdf.Tests            # writes artifacts/pdf-a2b/<tfm>/*.pdf
pwsh -File tools/verapdf-gate/verapdf-gate.ps1
```

The first run downloads and installs veraPDF into `artifacts/verapdf-tool/<version>` (git-ignored);
later runs reuse it. Point `VERAPDF_HOME` at an existing installation to skip that entirely — which
is what a machine with veraPDF already on it should do.

| Exit | Meaning |
|---|---|
| 0 | Every document validated, zero failed rules. |
| 1 | A failed rule, a document veraPDF could not parse, or **no documents at all**. |
| 2 | The tool could not be installed or run — an environment failure, not a verdict. |

Artefacts, both under `artifacts/verapdf/`:

| File | What it is |
|---|---|
| `report.xml` | veraPDF's `mrr` report, verbatim — one `<job>` per document, every failed rule with its clause, its test number and the object it fired on. |
| `summary.json` | The verdict as data: document count, compliant count, `failedRules`, and the failed rules per document. |

## Why a script and not a package

veraPDF is GPL and Java. Three separate rules land on it and they all say the same thing:

- `spec/dependency-policy.json` records `veraPDF` as **never a dependency**, with the licence gate
  asserting it on every build (FS-12 §15.6).
- FS-00 §5 admits Java **in CI only**.
- RENDLIO001 forbids `Process.Start` anywhere under `src/Rendlio.*`, so no engine assembly could
  invoke it even if it wanted to.

So the validator runs from here and from `build.yml`, over documents that already exist on disk. The
engine never learns it exists.

## Where the documents come from

`tests/Rendlio.Render.Pdf.Tests/Fs07PdfA2bChecklistTests.cs` emits **every**
`spec/fixtures/PDF/*/input.ir.json` under `PdfProfile.PdfA2b` into `artifacts/pdf-a2b/<tfm>/`, and
asserts the set of files it wrote — discovered rather than listed, so a new fixture is validated by
the act of existing. That is what "every PdfA2b fixture" means here: the profile changes exactly one
thing in a produced document (the `pdfaid` description in the XMP packet), so every fixture is
emittable under it and every one is validated.

**An empty input directory is a failure, not a pass.** A gate that validates nothing is a green row
with no evidence behind it — the same reasoning `Fs07DoubleRunGateTests` gives for asserting the
artefact directory's contents rather than assuming them.

## What this gate does not cover

**The corpus sample.** §7's sentence names "every PdfA2b fixture **and the corpus sample**". The
corpus is not in this repository (`.github/workflows/corpus-nightly.yml`'s header says why) and the
sample is FS-13's front to define — FS-13 OPEN-20 holds that gap, and `Fs07DoubleRunGateTests`
carries the guards that watch for a definition landing. This gate runs the fixture half, and
`summary.json` says so in its own `corpusSample` field rather than leaving a reader of the artefact
to assume otherwise.

**§7 row 5.** `.notdef` never referenced is `F-PDF-embed-subset`'s next child, and no fixture in this
tree draws a missing glyph — so no document here reaches the rule and veraPDF cannot report on it.
`Fs07PdfA2bChecklistTests.No_fixture_reaches_row_5_yet_and_this_is_what_says_so` asserts that
absence, so the day `PDF/a2b-notdef-tofu` lands the checklist says so rather than staying quietly
nine rows long. **The bar is not weakened for it:** when that fixture arrives it is validated like
every other, and if row 5 is unimplemented the gate goes red — which is the point.

## The version is pinned

`-Version` defaults to a specific veraPDF release rather than to "latest". A validator that changed
under a green gate would change the verdict without a commit, and "the corpus passed last night"
would stop meaning anything. Moving it is an edit here, in a change that re-runs the gate.

## What it found the first time it ran

RE-690 wired this gate and ran it over the six fixtures. Five were clean; `PDF/min-text` failed
**one** rule — ISO 19005-2 **§6.2.11.4.2 test 2**, "if the FontDescriptor dictionary of an embedded
CID font contains a CIDSet stream, then it shall identify all CIDs which are present in the font
program, regardless of whether a CID in the font is referenced or used by the PDF or not".

FS-07 §7 row 6's implementation column read *"generated from used-gid set"*, and with
`/CIDToGIDMap /Identity` a CID is a gid: FS-06 §11.3's subset keeps the face's original ids and drops
a glyph by emptying its `glyf` record rather than removing the slot, so the Carlito subset that
fixture embeds **defines 2 783 glyphs and draws 20**. A CIDSet over the retained set listed 20 of
them. FS-06 §11.6's handoff now carries the subset program's `maxp.numGlyphs` and the set is written
from it.

That is the whole argument for a gate whose acceptance column is an outside instrument: the row had
a test, the test passed, and the row was wrong.
