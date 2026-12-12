# NUM/ampm-case

**Exercises:** FS-02 §10.4's four designator spellings — `AM/PM`, `am/pm`, `A/P` and `a/p` — each
at an AM and a PM hour, so the spelling and the half of the day are the only two things that differ
between any two cells. This is the probe input FS-02 **OPEN-7**'s task names, and the **first** of
the two committed sites that pin the lowercase reading; the second is `NUM/date-tokens` `A30`.

**Registered under:** `F-NUM-date`.

## Intent

Eight cells at `A1`–`A8`, one per case in `expected-strings.json` and in the same order, over two
serials: `44927.25` (2023-01-01 06:00) and `44927.75` (18:00). The value is fixed and the code
varies, then the code is fixed and the value varies, so a printed page shows all four spellings at
both hours at once — which is what a probe of the lowercase spelling needs its controls for.

| cell | format code | serial | expected | what it is here for |
|---|---|---|---|---|
| `A1` | `h:mm AM/PM` | `44927.25` | `6:00 AM` | the uppercase spelling — the control the row's subject is read against |
| `A2` | `h:mm AM/PM` | `44927.75` | `6:00 PM` | the same spelling at the PM hour |
| `A3` | `h:mm am/pm` | `44927.25` | `6:00 AM` | **OPEN-7's subject**: the lowercase spelling at an AM hour — the one cell no committed workbook carried before this fixture (RE-128's record, §4.2) |
| `A4` | `h:mm am/pm` | `44927.75` | `6:00 PM` | the lowercase spelling at the PM hour, the reading `NUM/date-tokens` `A30` already pins |
| `A5` | `hh:mm A/P` | `44927.25` | `06:00 A` | the short designator, rendered in the case it is written |
| `A6` | `hh:mm A/P` | `44927.75` | `06:00 P` | the same at the PM hour |
| `A7` | `hh:mm a/p` | `44927.25` | `06:00 a` | the lowercase short designator, rendered in the case it is written |
| `A8` | `hh:mm a/p` | `44927.75` | `06:00 p` | the same at the PM hour |

**Why a fixture of its own, and not a cell added to `NUM/date-tokens`.** That workbook already
carries `A24`–`A30` — every spelling but the lowercase one at both hours, and `h:mm am/pm` at the PM
hour only. Adding its AM cell there would rewrite a gating fixture's bytes, invalidate its
`spec/excel-verdicts.json` SHA-256 and oblige a fresh load probe, for one cell (FS-13 §1.1: one tier
per artefact, and each artefact's bytes are its own). FS-02's OPEN-7 row also names *this* id as the
first pinned site and `A30` as the second, so the fixture the row asks for is the one that exists.
The codes are spelled exactly as `NUM/date-tokens` spells them — `h:mm` for the two long
designators, `hh:mm` for the two short ones — so the two fixtures pin one reading through one set
of codes rather than two.

## Ground truth

**FS-02 §10.4's own sentence, and nothing measured.** §10.4 says `AM/PM` in *any* letter case
renders the culture designators (`AM`/`PM` in en-US), and that `A/P` renders `A`/`P` and `a/p`
renders `a`/`p`, case as written. Every expected string above is that sentence applied to the
serial; no oracle reading is involved and none is claimed.

**OPEN-7 is open and this fixture must not be read as closing it.** Whether Excel lowercases the
designators for the lowercase spelling — or does something else with it — is exactly the row's
question. It was queued to the FS-13 §2 oracle rig and refused on 2026-11-06, because the rig had not
been commissioned then and the designators are the culture's, so the answer needs a machine whose
Office display language is *registered* rather than one that happens to have Excel. The rig was
commissioned on 2026-11-27 (RE-1143) and `docs/ops/oracle-rig.md` §1 records its display
languages, so the row waits on the run now rather than on the machine:
the unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9 §3.6. `A3` and `A4` are the
**provisional reading** the FS ships meanwhile, and they name the row so the probe's owner finds
every site it has to flip: if the rig finds otherwise, §10.4 moves, and both pinned sites move with
it — this fixture's `A3`/`A4` and `NUM/date-tokens` `A30`.

## How ground truth will be obtained

Through the rig, by the method OPEN-7's Discovery-task column states: open this workbook on the
FS-13 §2.1 machine under a registered Office display language (en-US at minimum — the designators
are the culture's, and FS-02's row says so), print it under the §2.2 pinned settings, read all four
spellings at both hours off the page, and pin the measured case rule in §10.4. **Not from this
box.** A dev-workstation reading is unpinned (FS-13 §2.3, HRN003) and single-locale, which for this
row is not weak evidence but no evidence — the RE-34 ruling and RE-128's record both say so. What
this box *can* settle about the file is that Excel loads it, and that is the verdict recorded below.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` (`AmpmCaseCells`), whose project
deliberately references no engine project: a fixture whose bytes followed the code under test could
not falsify it. Six OPC parts, one `numFmt` per distinct code (four), one `cellXfs` entry and one
cell per row, each carrying its own value written round-trip (`"R"`) in the invariant culture.
`ExpectedStringsFixtureTests` cross-checks the code and the value of every case against the
generator, and `Every_code_a_fully_asserted_fixture_carries_is_reached_by_a_case` checks the other
direction. ZIP entries are written in a fixed order with every entry timestamped 1980-01-01, so the
bytes are reproducible; `NumFixtureRegeneration` compares the committed bytes against what the
generator produces, and `spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

**No new fuzz seed is owed.** All four codes here are `NUM/date-tokens`'s and already have one —
`time-12-hour.fmt`'s family carries the designator spellings — because this fixture reuses codes the
corpus has seen and varies the serial under them.
`Every_format_code_in_the_NUM_fixtures_has_a_seed` discovers the fixtures rather than listing them,
so that reuse is checked rather than assumed.

## Excel verdict: opens

**Desktop Excel loads this workbook.** Measured, not assumed —
the unpublished oracle-probe record FS-02-num-fixture-load §12 records the run
(`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/NUM/ampm-case/input.xlsx`,
FS-13 §2.2 settings, one fresh instance) on 2026-11-12, at **Excel 16.0.20326** — the build
`spec/excel-verdicts.json` names; the `EXCEL.EXE` it ran was file version 16.0.20326.20112, an
unpinned Current Channel install, and the record states that build and claims nothing about any
other. Every code here is one `NUM/date-tokens` already opens with, so the file opening whole needed
nothing isolated.

That verdict is a **load** verdict and nothing more. Nothing in the run read a rendered cell, so it
is no evidence about what Excel *prints* for `am/pm` — which is exactly what OPEN-7 is about.

## Expectation at this milestone

All eight cases are **render tier**: each asserts the exact segment list, the value class (`Date`),
the colour override (none), the hash eligibility every Date rendering carries (§2, §17) and an empty
warning multiset — a resolved designator is a faithful rendering and emits no diagnostic at all
(§1). They run through `ExpectedStringsFixtureTests`, the shared driver for every
`spec/fixtures/NUM/*/expected-strings.json`, and through
`NumberFormatCultureInvarianceTests.Every_fixture_case_produces_the_same_result_under_a_hostile_ambient_culture`.

One more test reads this workbook's **bytes** rather than its cases: `Fs02QueuedOpenRowsTests`
joins every NUM workbook the ledger records as opening to its format codes through `cellXfs`, finds
the designator cells, and holds the RE-128 record's OPEN-7 follow-up class to what they carry. This
fixture is what moved that class from `variant` to `none`: all four spellings, both hours, in a
workbook Excel opens.
