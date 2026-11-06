# SEC/memory-cap

**Exercises:** FS-12 §7 — the cooperative memory soft cap, measured at every checkpoint and
configured by `--max-memory` (FS-10 §2) or `RENDLIO_MAX_MEMORY` (FS-12 §5).

**Registered under:** `F-SEC-memory-cap` (FS-12 — "cooperative memory soft cap").

**Expected outcome:** **W8110** at `error` severity, `result.status = "resource-limit"`,
**exit 4**, no output and no `.rendlio-partial` leftover (FS-12 §10).

## Intent

FS-12's Fixtures table describes this row in five words — "conversion with `--max-memory` set
low". Like `SEC/cancel`, and unlike every bomb in this directory, **the input carries no
hostility**: it is an ordinary dense sheet, and what refuses it is the *option*. A workbook that
also had something wrong with it would give a stopped run two possible explanations, which is
exactly what a fixture must not do.

So the two halves of the fixture are:

| Half | Value | Why |
|---|---|---|
| The input | 10,000 × 10 inline-string cells | Ten times the 1,000-row checkpoint cadence of FS-12 §6 item 2, so the cap is measured *during* the parse and not only at a stage boundary |
| The option | `--max-memory 1` (= `RENDLIO_MAX_MEMORY=1048576`) | Below the working set of any process that can host the engine, so the refusal is a fact about the rule rather than about the machine |

### Why the cap is one megabyte and not a realistic number

FS-12 §7 item 1 samples `Environment.WorkingSet`, which for a .NET process is tens of megabytes
before Rendlio has read a byte. A cap chosen to sit just above a *converted* workbook's real
appetite would therefore be a number about the runner — CI agent, developer laptop, container with
a cgroup limit — and the fixture would pass or fail on which one ran it. One megabyte is under all
of them, so the assertion is the one the row is actually for: **a configured cap is enforced, the
run stops, and it stops the way §10 says it must.**

The cost of that choice is deliberate and worth stating: this fixture says nothing about how much
memory a conversion *needs*. It cannot, because the measurement rule itself is **FS-12 OPEN-1**
(working set vs GC heap plus tracked native bytes). Sizing a fixture against today's rule would
quietly pre-empt that decision; this one is written so that closing OPEN-1 changes what is
sampled and not what this fixture asserts.

## Generated, not committed

FS-12 §Fixtures marks the row "(generated)", and the shape agrees with the marking twice over:

1. **The parameters are the fixture.** Two numbers for the grid and one for the cap, which is what
   a reviewer checks. Committed bytes would bury them in a ZIP container and freeze them there.
2. **It would not fit.** The sibling `SEC/cancel` is the same generator shape at 200 × 5 and costs
   52.8 bytes per cell uncompressed; 100,000 cells is ~5.3 MB of worksheet, and the generated
   package is packed **stored** (`spec/fixtures/README.md` §"A generated fixture is packed
   **stored**, never deflated"), so ~5.3 MB is also what it would cost on disk — deflate is not
   there to hide it any more, and would not have made it small enough anyway. Either number is
   past the 200 KB line `SecFixtureTests` draws for committing a fixture to git.
   `MemoryCapFixtureTests` computes that from the sibling's real bytes rather than restating it.

## Provenance

`gen.json` declares the input for `tests/Rendlio.Harness/HostileFileFactory.cs`'s `dense-rows`
shape (`BuildDenseRows`, over `tests/Rendlio.Harness/ZipBuilder.cs`, fixed 1980-01-01 entry
timestamps; cell text derived from the row and column index, so the same parameters produce the
same package on any machine).

**The generator is not wired for this row yet**, exactly as for `SEC/timeout-1m-rows`:
`HostileFileFactory.Build` returns a whole file as a `byte[]` and nothing consumes a produced
workbook until FS-10's convert path exists — a generator with no consumer is a generator with no
test. The parameters above are what it will be called with.

## Assertions

`tests/Rendlio.Ooxml.Tests/MemoryCapFixtureTests.cs` — the fixture's shape and its declaration:

- `The_fixture_is_a_generated_one_and_declares_its_parameters` — `README.md` + `gen.json`, no
  `input.xlsx`, and the grid above.
- `The_declared_cap_is_the_same_number_in_both_spellings` — `maxMemoryMegabytes` × 1 MiB equals
  `maxMemoryBytes`, through `ResourceLimits.BytesPerMegabyte`, and `--max-memory 1` resolves to
  exactly that many bytes. The flag counts megabytes and the variable counts bytes; one typo in
  either would leave the fixture describing a cap nothing enforces.
- `The_declared_cap_is_below_the_working_set_of_the_process_reading_it` — the claim the paragraph
  above makes, asserted against this machine's own `Environment.WorkingSet`.
- `The_fixture_declares_the_abort_contract_FS_12_gives_it` — W8110 from `SecurityWarnings`,
  `resource-limit`, exit 4, none of them restated as literals.
- `The_grid_reaches_the_row_checkpoint_cadence` — more rows than
  `ResourceGovernor.RowCheckpointInterval`, so "measured during the parse" is not vacuous.
- `The_fixture_could_not_have_been_committed` — the size argument, priced against `SEC/cancel`.

`tests/Rendlio.Engine.Tests/MemoryCapTests.cs` — the abort itself, with a real governor sampling
a real working set and the FS-12 §10 protocol underneath it:

- `The_cap_trips_at_a_stage_checkpoint_and_the_run_reports_W8110` — W8110 at `error`,
  `result.status = "resource-limit"`, exit 4, no output, and the report on disk naming the
  configured cap.
- `A_document_already_flushed_is_still_deleted_when_the_cap_trips` — §10.3 where it bites: the
  document was complete on disk when the per-page checkpoint refused it.
- `The_cap_the_report_names_is_whichever_one_the_flag_set` — §10.4's warning carries the
  *configured* value, at two caps that are not this fixture's, so the number cannot be the
  conversion factor or the 0.9 × threshold reading correctly by coincidence at 1 MB.
- `A_native_buffer_the_cap_cannot_absorb_ends_the_run_the_same_way` — §7 item 4's pre-check.
- `A_cap_the_run_stays_under_lets_the_conversion_finish` and `An_unset_cap_is_not_a_cap_of_zero` —
  so none of the above is passing because a cap refuses everything.
- `The_cap_the_fixture_declares_is_the_cap_this_file_trips` — binds those runs to this `gen.json`.

`tests/Rendlio.Ooxml.Tests/MaxMemoryFlagTests.cs` owns the resolution half (`--max-memory` >
`RENDLIO_MAX_MEMORY` > no cap, the unit conversion, the usage errors including the
representable-cap ceiling reached through the flag's own text route, and the §16 consequence that
a flag *raises* a cap a sandboxed host set), and
`tests/Rendlio.Ooxml.Tests/ResourceGovernorTests.cs` the sampling, the 0.9 × threshold and the
rate-limited forced collection.

`tests/Rendlio.Engine.Tests/OutputDeterminismTests.cs` carries the URS-DET-01 half — the same
conversion with and without a cap, and with the cap's forced collection actually running, is
byte-identical.

## Expectation once the pipeline lands

The fixture becomes end-to-end: `HostileFileFactory` gains the `dense-rows` case for these
parameters, FS-10's convert path is run over the produced workbook with `--max-memory 1`, and the
assertions above are joined by the full abort contract — W8110, exit 4,
`result.status = "resource-limit"`, and nothing in the output directory including no
`.rendlio-partial`. What is asserted today is the same contract with the conversion body standing
in for a conversion; what is missing is the pipeline between them, not the contract.
