# SEC/total-bomb

**Exercises:** FS-12 §3.1 step 5 — the run-wide uncompressed byte counter
(`RENDLIO_MAX_UNCOMPRESSED_TOTAL`, default 2 GiB). Threat **T2** (decompression bomb).

**Registered under:** `F-SEC-zip-guard` (FS-12 — "guarded ZIP/OPC container walk").

**Expected outcome:** **W8003**, `result.status = "resource-limit"`, **exit 4**, no output —
through a walk that reads every part. See "Reachability" below: at M1 this is the one SEC
fixture the assembled pipeline's part graph cannot reach, and FS-12 **OPEN-15** owns that.

**Generated, not committed.** This directory holds `README.md` + `gen.json`; the input is
produced at test run by `Rendlio.Harness.HostileFileFactory` (FS-12 §Fixtures,
docs/FEATURE-REGISTRY-TOOLING.md §6.5). At a legal compression ratio 2 GiB takes 21 MiB of
deflate to carry, and the file holding it is 22,121,056 bytes — a hundred times the 200 KB a
fixture directory commits.

## Intent

A well-formed OPC package carrying seventeen binary parts of 128 MiB each — 2,281,701,376
uncompressed bytes across a 21 MiB file.

The whole fixture is in the arithmetic, and two numbers have to hold at once for it to be
about W8003 and nothing else:

| | |
|---|---|
| 128 MiB per entry | a quarter of the 512 MiB per-entry cap, so no entry can trip W8013 |
| 17 × 128 MiB = 2,281,701,376 | 128 MiB past the 2 GiB total cap |

Lose the first and the file is SEC/entry-bomb. Lose the second and it is a large but perfectly
acceptable workbook. What is left is the one thing no per-entry check can catch: a run whose
parts are individually reasonable and collectively ruinous. The counter that stops it is
scoped to the run, not to the entry, which is why one governor flows through the whole walk
(FS-12 §6).

**Where it actually trips, and why seventeen.** Sixteen entries are the cap exactly
(16 × 128 MiB = 2,147,483,648), so the run crosses it partway through the *sixteenth* — the
package's five ordinary parts contribute 1,726 uncompressed bytes ahead of the bombs, which is
precisely the point of a counter scoped to the run rather than to the entry. The seventeenth is
never opened. It is there so the fixture has a whole 128 MiB of margin: a fixture that crossed
the cap by 1,726 bytes would be one edit to `[Content_Types].xml` away from not crossing it at
all, and would then pass every test in the suite as a benign workbook.

**The ratio is 103:1, a tenth of the 1000:1 cap** — same reason as SEC/entry-bomb, same
hand-written deflate stream (`tests/Rendlio.Harness/DeflateBomb.cs`). A bomb that spends its
bits carelessly is refused by the ratio guard before any byte counter is consulted.

**Why binary parts.** The walk aborts inside the sixteenth entry, so the fifteen before it are
decompressed in full and handed on to whatever reads them. A part named `.xml` would reach the
guarded reader as 128 MiB of filler and be refused as malformed XML — the right file rejected
for the wrong reason. So the bomb parts are `xl/media/bombNN.bin`, and the package's
`[Content_Types].xml` declares a `bin` default: seventeen undeclared parts would make the
package malformed for a reason that has nothing to do with T2.

## Reachability (FS-12 OPEN-15)

The seventeen bomb parts are declared in `[Content_Types].xml` but no relationship reaches them,
so under FS-12 §3.1's "on demand" rule none of step 5's counters ever runs over them: the assembled
pipeline converts this file as a one-cell workbook. It ends at exit 1 and not at 0, because step 8
holds every part against its checksum and the sixteenth and seventeenth state a size they do not
have (W8015 for each). Unlike its three sibling bombs — SEC/ratio-bomb, SEC/billion-laughs and
SEC/entry-bomb, each of which RE-194 fixed by declaring its shared-string part — that cannot be
fixed by wiring here, and the reason is arithmetic rather than oversight:

- The run-wide cap needs **more than 2 GB moved through one run**. At M1 the part graph inflates
  the workbook, its worksheets, the shared strings, the styles, the theme and — since FS-03 §14
  landed — the drawings. Media parts are `PartReadMode.Recorded` — present in the graph by id,
  bytes untouched (FS-01 §2.1) — so no relationship makes these seventeen `.bin` parts count
  against anything.
- Restructuring them as seventeen 128 MiB **worksheets** does not work either. The walk parses
  each part it finishes reading, so the first 128 MiB of deflate filler would be refused as
  malformed XML long before the run-wide counter mattered: the right refusal for the wrong
  reason, which is the trap `TotalBombPartName`'s own remark describes.

So this fixture's W8003 is asserted through the read-every-part rig, and
`The_fixture_is_refused_the_same_way_through_the_part_graph` pins that the part graph refuses
nothing in it (**exit 0**; that composition stops before step 8) — the divergence is deliberate and
checked rather than quietly true. The guard itself is not in question: `GuardedPackageTests` covers the same counter
at a lowered cap. What is missing is a *package-level* fixture the graph can reach, and
FS-12 OPEN-15 records the two candidates: wait for M1S, when media parts are decoded and this
fixture becomes reachable unchanged, or build four ~512 MiB parts of valid streamable
SpreadsheetML and measure whether a unit-test suite can carry them.

## Provenance

Hand-authored OPC package, generated by `tests/Rendlio.Harness/HostileFileFactory.cs`
(`BuildTotalBomb`) over `tests/Rendlio.Harness/ZipBuilder.cs` and
`tests/Rendlio.Harness/DeflateBomb.cs`, with fixed 1980-01-01 entry timestamps. One payload
serves all seventeen entries — they are identical by construction.

**What each entry declares, and why they differ.** The first fifteen declare the truth: 128 MiB,
the size they really produce. Only the sixteenth and seventeenth declare 64 KiB, for the reason
SEC/entry-bomb's README gives at length — both size fields in a ZIP are attacker-controlled, and
the counters measure what is produced rather than what is claimed.

The split is what keeps this fixture about W8003, and it is a two-sided constraint. FS-12 §3.1
step 5 requires an entry's produced count to equal its declared size when the stream ends, so an
entry that lied *and completed* is refused as W8014 — which is what seventeen lies used to mean
here: the first entry ended, failed that comparison, and the run-wide counter never ran. Truthful
declarations below the crossing let each of those entries end cleanly. But seventeen *truthful*
declarations would sum past the 2 GiB cap, and then a check reading declarations rather than
produced bytes could refuse the file without inflating a byte — which is precisely what this
fixture exists to rule out. The sixteenth keeps its lie because the counter trips inside its read
loop, ahead of its own end-of-stream check; the seventeenth is never opened. Declared total:
1,920 MiB, comfortably under the cap, and pinned by test.

Produced into the test output directory on first use — `HostileInputs` in
`tests/Rendlio.Ooxml.Tests`. It is never written into this directory.

**Cost.** This is the most expensive fixture in the suite: proving a 2 GiB cap at its real
default means inflating 2 GiB, and the abort contract walks the file four times per target
framework. Nothing about it is materialised beyond one 128 MiB part at a time.

## Assertions

`tests/Rendlio.Ooxml.Tests/SecFixtureTests.cs`:

- `The_fixture_is_refused_with_its_code_and_exit_code` — W8003, exit 4, `resource-limit`.
- `The_report_names_the_cause_at_error_severity` — one warning, severity `error`, wording from
  the FS-12 message table.
- `The_fixture_produces_no_output_of_any_kind`, `The_fixture_leaves_nothing_beside_its_own_input`.
- `The_total_bomb_fixture_really_passes_the_run_wide_cap_and_nothing_else` — both numbers in
  the table above, plus one entry inflated to a counting sink and measured, plus the entry
  count. A generated fixture has no committed bytes for a reviewer to check, so its README's
  numbers are asserted rather than trusted.
- `The_total_bomb_walk_stops_where_the_counter_trips_and_reads_no_further` — fifteen bomb parts
  read in full, the sixteenth aborted inside, the seventeenth never opened. W8003's message
  names no part, so this is the only evidence of where the counter fired, and it is what keeps
  the paragraph above from being a claim nobody checks.
- `Every_generated_fixture_holds_gen_json_where_a_workbook_would_be`, the two `gen.json` pins
  and `The_bomb_fixtures_are_the_generated_kind_because_they_are_too_large_to_commit` — this
  directory keeps no `input.xlsx`, every key in `gen.json` is checked against the generator or
  the produced file, and the file really is past what a fixture directory commits.

`GuardedPackageTests.Parts_totalling_past_the_total_cap_are_W8003_and_exit_four` covers the same
counter at a lowered cap with six tiny parts. This fixture is the same claim at the real
default, where the number of entries it takes to get there is itself part of the story.

## Open decisions this fixture feeds

FS-12 **OPEN-15** — what the run-wide cap should be exercised against, given that this fixture's
parts are unreachable through the M1 part graph. See "Reachability" above.

## Expectation once the pipeline lands

W8003 through a walk that reads every part, as today. Through the assembled pipeline the
expectation is **exit 1** with two W8015 until OPEN-15 is closed; the graph-shaped assertion stops
before step 8 and pins exit 0. Whichever way OPEN-15 goes, the FS-12 §10 assertion applies once the fixture refuses: no
output file and no `.rendlio-partial` remains.
