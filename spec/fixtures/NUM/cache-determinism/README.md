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
the unpublished oracle-probe record FS-02-num-fixture-load §5 walks the count — 200 **opens**, 250, 300,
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

## The two tiers, and where each one lives

FS-02's Fixtures table asks this fixture for two things, and they belong to different layers. Both
are live; they are asserted in different projects, because the layers they belong to are.

1. **Compile/format tier — live.** `CacheDeterminismFixtureTests` compiles and formats all 10 001
   codes twice and then again across threads, and asserts: the strings are identical run to run and
   thread to thread; the cache never exceeds `NumberFormatLimits.CompiledFormatCacheCapacity` and
   does not collapse to nothing; a recompile of a code the eviction pass reached produces the same
   program and the same diagnostics as a cold compile — which is what makes the capacity
   output-neutral, and is the premise of FS-12 §5's ruling that it takes no `RENDLIO_MAX_*` override.
   Three codes (`A1`, `A5001`, `A10001`) additionally run through
   `ExpectedStringsFixtureTests` as ordinary render-tier cases, so the fixture's own JSON states what
   the strings are rather than leaving it to a loop.

2. **Byte-identical-PDF tier — live, over the whole pipeline.** FS-02's table also asks for a
   byte-identical PDF across two runs with `--deterministic`. That is an assertion about the
   pipeline rather than about the format engine, and it needed the render path to consume the engine
   first — a cross-front dependency (FS-03 wires the engine; FS-07 emits the PDF; FS-10 owns the
   flag). All three have landed and `rendlio sheets convert --deterministic` writes a document
   (RE-992), and **RE-370** is the assertion over them.

   **Where it lives: `tests/Rendlio.Cli.Tests/CacheDeterminismSweepFixtureTests.cs`.** It converts
   this workbook twice, byte-compares the two documents, holds both runs inside a stated FS-12 §7
   memory cap, and checks that the two FS-09 reports agree on everything but their `timings` —
   FS-14 §5 item 8's wording for the same rule one layer up. Three things about the arrangement are
   deliberate:

   - **Two processes, not two calls in one.** .NET randomises the string hash seed per process, so
     any enumeration of a `Dictionary` keyed by a format code, a font name or a style key that
     reached the document would agree with itself across two in-process runs and differ across two
     invocations — and a workbook carrying 10 001 distinct string keys is exactly where that would
     surface. So the runs are spawned. The in-process form of the same claim over a one-page
     workbook already exists as `ConvertDeterminismLimitsTests`' row 3 for
     `spec/fixtures/PARSE/cli-deterministic`; this is the hostile-scale, cross-process one, and the
     pair is what makes the claim whole.
   - **No cross-platform digest is pinned**, unlike `PDF/workbook-to-pdf`'s single-page document.
     A digest over the hundreds of pages this workbook paginates into moves whenever row heights or
     page assembly move, both of which are FS-03's to move and both of which still have arms in
     flight. What the criterion asks for is that two runs agree, so that is what is asserted.
   - **The memory half is a cap, not a byte threshold.** FS-12 §7 item 1 samples
     `Environment.WorkingSet`, which is a property of the process — usable in a spawned run, whose
     working set is that run's, and meaningless inside a test host that runs every other class in
     the assembly beside it. The cap was chosen by sweeping this workbook on both gated platforms:
     win-x64 Debug refuses at 96 MB and completes at 128, linux-x64 Release refuses at 128 and
     completes at 160. It is set between three and four times the higher peak, so the margin is a
     factor rather than a race. It catches a layout-or-render path that retains something page-sized
     per code; the thin case — 10 001 compiled programs, single-digit megabytes — is the memo bound,
     and tier 1 pins that on entries rather than on bytes.

   It sits under `tests/Rendlio.Cli.Tests` rather than beside tier 1 for two reasons:
   `tests/Rendlio.NumberFormats.Tests` references the format engine and nothing downstream of it,
   so reaching the pipeline from there would invert the module graph; and `--deterministic` is
   FS-10's flag, so the claim worth making is the one a command line makes.

So this README is no longer the record that a tier is known and deliberately absent. Both tiers name
their suite, and parent RE-5's acceptance criterion 6 is true on both sides of the pipeline seam
rather than on one.
