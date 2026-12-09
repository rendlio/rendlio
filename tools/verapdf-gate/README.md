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

## The one thing in this script that differs between Windows and Linux

It is the **only** `pwsh` step in `.github/workflows/`, and that workflow runs on `ubuntu-latest` —
so this script is the one file in the tree whose Linux behaviour no local gate observes.
`tools/linux-gate/linux-gate.ps1` does not close the hole either: that leg builds and tests
`rendlio.sln` inside a container and never invokes a repo script. **Run this gate on Linux before
changing it**, the way `docs/DEVELOPMENT.md` §6 row 8 says.

The class already bit once, and it is worth stating because nothing about it is visible here. Both
`java` invocations pass a wildcard classpath, and PowerShell **glob-expands an argument to a native
command on Unix** when the argument is not quoted and files match it — never on Windows. So
`-cp (Join-Path $binaries '*')` was one argument here and two on the runner, `cli-1.30.2.jar` and
`gui-1.30.2.jar`, with the second landing in the main-class position; `java` died with
`ClassNotFoundException`, check 3 below saw a tool that would not state its version, and the gate
exited 2 on every CI run. Bound to a variable and passed as `-cp "$classpath"` it is one argument on
both, and `java` expands the `*` itself — which is what a wildcard classpath has always meant. The
check was not at fault: it is what turned a silent classpath break into a loud one.

## Where the documents come from

**Two suites write into this tree, and the gate takes the recursive union.**

`tests/Rendlio.Render.Pdf.Tests/Fs07PdfA2bChecklistTests.cs` emits **every**
`spec/fixtures/PDF/*/input.ir.json` under `PdfProfile.PdfA2b` into `artifacts/pdf-a2b/<tfm>/`, and
asserts the set of files it wrote — discovered rather than listed, so a new emitter fixture is
validated by the act of existing. That is what "every PdfA2b fixture" means for those: the profile
changes exactly one thing in a produced document (the `pdfaid` description in the XMP packet), so
every fixture is emittable under it and every one is validated.

`tests/Rendlio.Engine.Tests/WorkbookToPdfaFixtureTests.cs` writes one more, into
`artifacts/pdf-a2b/engine-<tfm>/`: the PDF/A-2b emission of `spec/fixtures/PDF/workbook-to-pdfa`,
which is a **workbook** converted through `ConversionEngine.Convert` rather than a hand-authored
display list (RE-991). It is here because the acceptance bar had never been measured on a document a
parse produced — every input above is an `input.ir.json` nobody read out of a file.

**A sibling directory, not a second file in `<tfm>/`, and the reason is a race.** The checklist test
clears `artifacts/pdf-a2b/<tfm>/` and then asserts its *exact* contents, and both of those calls are
top-directory-only. The two assemblies run concurrently under `dotnet test rendlio.sln`, so a
document written into the same directory would be deleted by that clear or would break that equality
depending on which won — a sibling makes both impossible by construction, and this gate's `-Recurse`
is what still puts the document in front of the validator. The engine test asserts its file through
that same recursive rule rather than by trusting the path, so a change that broke the arrangement
reddens a named test instead of silently shrinking this gate's input set.

**An empty input directory is a failure, not a pass.** A gate that validates nothing is a green row
with no evidence behind it — the same reasoning `Fs07DoubleRunGateTests` gives for asserting the
artefact directory's contents rather than assuming them.

## What this gate does not cover

**The corpus sample.** §7's sentence names "every PdfA2b fixture **and the corpus sample**". The
sample is defined — FS-13 OPEN-20 was ruled on 2026-12-04 (RE-1155) and `spec/corpus-sample.json`
lists the thirty-one public ids it resolved to — but the corpus itself is not in this repository
(`.github/workflows/corpus-nightly.yml`'s header says why), so this gate has no document rendered
from those files to validate. That is the whole of what is missing now, and it is a fetch rather
than a decision. `Fs07DoubleRunGateTests` still carries the guards: one holds the definition to
exactly that file, the other reddens when a workflow starts reading it. This gate runs the fixture
half, and `summary.json` says so in its own `corpusSample` field rather than leaving a reader of the
artefact to assume otherwise.

**§7 row 5.** `.notdef` never referenced is `F-PDF-embed-subset`'s next child, and no fixture in this
tree draws a missing glyph — so no document here reaches the rule and veraPDF cannot report on it.
`Fs07PdfA2bChecklistTests.No_fixture_reaches_row_5_yet_and_this_is_what_says_so` asserts that
absence, so the day `PDF/a2b-notdef-tofu` lands the checklist says so rather than staying quietly
nine rows long. **The bar is not weakened for it:** when that fixture arrives it is validated like
every other, and if row 5 is unimplemented the gate goes red — which is the point.

## The version is pinned — and here is exactly what enforces it

`-Version` names a specific veraPDF release rather than "latest". A validator that changed under a
green gate would change the verdict without a commit, and "the corpus passed last night" would stop
meaning anything. Moving it is an edit here, in a change that re-runs the gate.

**The pin is enforced in three places, and it needed to be, because naming a version is not pinning
one.** The first version of this section stated the property above over a script that did not have
it: `-Version` chose the cache directory and the `veraPdfVersion` field of `summary.json`, while the
download was `releases/verapdf-installer.zip` — upstream's *version-independent* "latest" installer.
A CI runner never has the cache, so every CI run installed whatever veraPDF currently published and
the evidence artefact asserted the pinned version regardless. What holds it now:

| # | Check | What it catches |
|---|---|---|
| 1 | The download URL is **built from** `-Version` (`releases/<major>.<minor>/verapdf-greenfield-<version>-installer.zip`) | a CI install of whatever is newest |
| 2 | The archive's **SHA-256** is checked against `-Sha256` before it is unpacked | the bytes at a pinned URL changing under it |
| 3 | The installed tool is asked its **own** version (`GreenfieldCliWrapper --version`) and refused when it disagrees | a cache directory named for one release holding another, and a `VERAPDF_HOME` pointing at a developer's own install |

Check 3 is the one that makes the claim *measured* rather than asserted, and it is what
`summary.json` reports: `veraPdfVersion` is the value read back out of the tool that ran, and
`veraPdfVersionPinned` is the value it was required to be. An artefact that stated the version it
was *asked* for would say nothing about the one that produced the verdict.

`-Version` and `-Sha256` travel together — moving one without the other is what check 2's failure
message says has happened. Reproduce the digest with `Get-FileHash -Algorithm SHA256` over the URL
check 1 builds. All three failures exit **2**, the environment code: they are statements about the
toolchain, not verdicts on the documents.

## What it found the first time it ran

RE-690 wired this gate and ran it, at that point, over the **six** `spec/fixtures/PDF/*` fixtures
that existed on its branch — `PDF/metadata-xml-escape` arrived afterwards, with a rebase, and the set
is **seven** today (fourteen documents, since each is emitted under both target frameworks). The
sentences below describe that first run and are left in its numbers deliberately. Five were clean;
`PDF/min-text` failed **one** rule — ISO 19005-2 **§6.2.11.4.2 test 2**, "if the FontDescriptor dictionary of an embedded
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
