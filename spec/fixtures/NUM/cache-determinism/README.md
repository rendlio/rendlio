# NUM/cache-determinism

**Exercises:** FS-02 §5's compiled-format memo at and past its 10 000-entry capacity — output stable
across runs and across threads, cache bounded, memory bounded by the capacity rather than by the
number of codes.

**Registered under:** `F-PDF-deterministic` (FS-07 — "deterministic output mode"). FS-02's
Traceability table maps the URS clause *"deterministic output mode"* to "§1 culture snapshot; no
clock/randomness; NUM/cache-determinism", so this fixture is that clause's NUM-side evidence and the
registry row follows the document rather than inventing a second home for it.

## Intent

**10 001 distinct format codes — one more than the memo holds.** The count is the point: at exactly
the capacity nothing is ever evicted and the eviction path never runs, so a fixture built at 10 000
would assert the cap and prove nothing about crossing it.

The codes are `"c0"`, `"c1"`, … `"c10000"` — each a quoted literal, and therefore a literal-only
section under §5 step 3. That is deliberate too: a literal-only section renders today, so the fixture
asserts a **rendered string** (`c0`, `c1`, …) rather than only a compiled shape, and "the output is
stable" is a statement about output rather than about internals. Each code is well within §4's
255-unit limit and produces no diagnostics, so any warning at all is a failure.

`input.xlsx` carries one `numFmt`, one `cellXfs` entry and one cell per code, at `A1`–`A10001`, all
holding the same value (`1234.5`). 10 001 style records is comfortably inside FS-12 §5's 65 490 style
cap, so the workbook is a legal input to the whole pipeline and not only to the format engine.

## Ground truth

**FS-02 §5, which is normative**, plus the codes' own text. No oracle reading is involved: the
rendered string of a quoted literal is the literal, and the properties under test — stability,
boundedness, and that eviction changes neither the program nor its diagnostics — are statements
FS-02 §5 makes about the engine.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, whose project deliberately
references no engine project: a fixture whose bytes followed the code under test could not falsify
it. ZIP entries are written in a fixed order with every entry timestamped 1980-01-01, so the bytes
are reproducible; `NumFixtureRegeneration` compares the committed bytes against what the generator
produces, and `spec/excel-verdicts.json` pins them by SHA-256. The file is ~155 KB.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

## Excel verdict: refuses, by design

**Desktop Excel does not open this workbook, because 10 001 custom number formats is about fifty
times as many as Excel accepts.** Measured, not assumed:
`docs/internal/oracle-probes/FS-02-num-fixture-load.md` §5 walks the count — 200 **opens**, 250, 300,
1 000 and 10 001 all refuse — after establishing in §3 that the same package shape carrying one
ordinary `0.00` opens. The boundary sits where Excel's own published per-workbook limit on number
formats does.

That is the fixture being exactly what FS-02 §5 describes when it introduces the capacity: *"hostile
files can carry thousands of distinct custom formats"*. A file carrying thousands of them is, by
Excel's own limit, not an Excel-loadable file — so a variant Excel would accept could hold at most
~200 codes, a fiftieth of the capacity, and would never reach the eviction path this fixture exists
to exercise. `spec/excel-verdicts.json` records the row as `refuses-by-design` on that evidence.

This does **not** cost the fixture its second tier: the byte-identical-PDF assertion below compares
two *Rendlio* runs over these bytes, and Rendlio reads them without complaint. Excel's verdict is
only about whether Excel is available as an oracle here, and for this fixture it never was — the
properties under test are statements FS-02 §5 makes about the engine.

## The two tiers, and which one is live

FS-02's Fixtures table asks this fixture for two things, and they belong to different layers:

1. **Compile/format tier — live.** `CacheDeterminismFixtureTests` compiles and formats all 10 001
   codes twice and then again across threads, and asserts: the strings are identical run to run and
   thread to thread; the cache never exceeds `NumberFormatLimits.CompiledFormatCacheCapacity` and
   does not collapse to nothing; a recompile of a code the eviction pass reached produces the same
   program and the same diagnostics as a cold compile — which is what makes the capacity
   output-neutral, and is the premise of FS-12 §5's ruling that it takes no `RENDLIO_MAX_*` override.
   Three codes (`A1`, `A5001`, `A10001`) additionally run through
   `ExpectedStringsFixtureTests` as ordinary render-tier cases, so the fixture's own JSON states what
   the strings are rather than leaving it to a loop.

2. **Byte-identical-PDF tier — buildable now, and owned elsewhere.** FS-02's table also asks for a
   byte-identical PDF across two runs with `--deterministic`. That is a harness-level assertion over
   the whole pipeline, and it needed the render path to consume the format engine first — a
   cross-front dependency (FS-03 wires the engine; FS-07 emits the PDF; FS-10 owns the flag). All
   three have landed and `rendlio sheets convert --deterministic` writes a document (RE-992), so
   what is left is the assertion rather than the pipeline. It is still **not** claimed here: this
   fixture's subject is the format engine's own cache, and the tier belongs to the work item below.

   **Owner: work item `e9443c327989448d8789d44d40ac8bfa`** — *"[FS-02 §18 / criterion 6]
   NUM/cache-determinism: byte-identical PDF across two --deterministic runs"*, filed by the FS-02
   front's closing work item and gated on RE-6 (`7d54887fef644ee4ad7c3e5abc3d8d1b`, FS-03 layout),
   RE-9 (`863f4c37b0e94421be2a0113deea30bc`, FS-07 PDF emit) and RE-10
   (`5e700d006f9b46fd9cb83e28719f4ccb`, FS-10 CLI). None of the three had merged when it was filed:
   `src/Rendlio.Layout/` and `src/Rendlio.Render.Pdf/` were empty scaffolds and no `--deterministic`
   flag existed in `src/Rendlio.Cli/`. It is filed **non-transitive** so the FS-02 family is not
   gated on a pipeline it does not own.

   So this README is no longer only the record that the tier is known and deliberately absent: it
   names the work item that will make parent RE-5's acceptance criterion 6 true, and the criterion
   has a state in the week-8 evidence pack rather than a silence.
