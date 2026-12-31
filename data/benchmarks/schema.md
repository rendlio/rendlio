# The benchmark aggregate — schema

`schemaVersion` 1. Normative source: FS-13 §5.2 and its amendment of 2026-11-22 (RE-655); the
thresholds every number below is computed against are `docs/RUBRIC.md`'s. This file is the field
list, in the order the document writes them.

## Top level

| field | type | meaning |
|---|---|---|
| `schemaVersion` | int | `1`. |
| `generatedAtUtc` | string | When the export ran, `yyyy-MM-ddTHH:mm:ssZ`. The **only** field that is not a function of the run tree. A second export of a day that finds nothing new leaves it as it was. |
| `engine` | `{version}` | The engine under test, at the one version the run tree holds. A tree holding two is refused (FS-13 `OPEN-32`). |
| `oracle` | `{excelBuild, channel}` | The Excel build and channel every aggregated score was measured against — FS-13 §2.3's pin, and §2.4 step 5's requirement that the scoreboard record it. |
| `rubricVersion` | string | The version `docs/RUBRIC.md` states, which is the version every aggregated score was computed under. |
| `run` | `{date, previous}` | Lineage — see below. |
| `profiles` | `{"ms-fonts": ProfileAgg, "ofl-only": ProfileAgg}` | Both keys always present, in this order (URS ENG-22: the scoreboard shows both side by side). A profile with no run says so with `files: 0`, not by being absent. |
| `competitors` | `[CompetitorAgg]` | FS-13 §6's benchmark runs, ordinal by name. Empty until `OPEN-6`'s legal review clears a competitor and an adapter for it exists. |

### `run`

| field | type | meaning |
|---|---|---|
| `date` | string | `yyyy-MM-dd`, UTC — the dated file's own stem. |
| `previous` | string or null | The stem of the newest dated aggregate that was already in this directory when the run started, or null for the first. A stem and not a path, so a reader resolves it the same way whatever the checkout looks like. |
| `state` | string or null | What was measured: see [the state](#the-state). |

## `ProfileAgg`

| field | type | meaning |
|---|---|---|
| `files` | int | Files this profile scored. |
| `bands` | `{A, B, C, D}` | RUBRIC §6's four bands, counted. |
| `acceptablePct` | number or null | RUBRIC §5's acceptance over `files`, to one decimal. Null over no file. |
| `g1` | `{denominator, acceptable, pct}` | RUBRIC §7 — see below. |
| `honestFlagging` | `{files, pass, pct}` | RUBRIC §8 — see below. |
| `perArea` | `{<AREA>: {files, acceptablePct}}` | One entry per FS-00 §7 feature area, in that section's order: PARSE, STY, NUM, LAY, CF, CHT, IMG, TXT, PDF, PNG, REC, LIC, SEC. A file counts in an area when at least one of its `meta.yaml` tags is an `F-<AREA>-…` id, so a file with tags in three areas is counted three times — these are not a partition of `files`. |
| `perFile` | `[FileRow]` | FS-13 §5.3's per-file rows, **public tier only**, ordinal by id. |

### `g1` — RUBRIC §7

| field | type | meaning |
|---|---|---|
| `denominator` | int | §7.1: scored files every one of whose `meta.yaml` tags carries milestone `M1` in `spec/features.yaml`. §7.3's exclusion is this rule's consequence — a file with an M1S, M2, M4, M5, M6 or OUT tag has a tag that is not M1. A file with **no** tags is in the denominator, because a universal over an empty set holds and §7.3 excludes only files that *carry* a later tag. |
| `acceptable` | int | How many of them render acceptably (RUBRIC §5: 0 CRITICAL, ≤ 2 MAJOR). |
| `pct` | number or null | §7.2's percentage, to one decimal, reported separately per profile. Null when `denominator` is 0. |

`denominator` is fixed at milestone M1 whatever release is under test: RUBRIC §7 opens "For the M1
engine-alpha gate (G1)", so G1 is the M1 gate and this is its metric. The `release` pin in
`spec/harness-config.yaml` decides RUBRIC §8's boundary, which is a different question.

### `honestFlagging` — RUBRIC §8

| field | type | meaning |
|---|---|---|
| `files` | int | §8's own population: evaluated files with a non-empty *O(f)* — the tags whose milestone is beyond the release under test, or OUT. |
| `pass` | int | How many of them met §8. |
| `pct` | number or null | The percentage §8 requires to be **100**, to one decimal. Null over an empty population: "100 %" there would assert that every file passed a test no file took. |

`pct` is not the run's verdict on its own. §8's definition of "*f* passes" puts no *O(f)* restriction
on the `ofl-only` substitution clause, so a file outside this population can still fail §8 — and does
so as `HRN012` and a failing scoring run. Read the per-file `honestFlagging` alongside it.

### `FileRow`

| field | type | meaning |
|---|---|---|
| `id` | string | The FS-13 §1.3 corpus id. Always a `PUB-` one. |
| `band` | string | RUBRIC §6's band letter: `A`, `B`, `C` or `D`. |
| `acceptable` | bool | RUBRIC §5. |
| `criticals` | int | CRITICAL findings. |
| `majors` | int | MAJOR findings. |
| `minors` | int | MINOR findings. |
| `g1` | bool | Whether the file is in `g1.denominator`. |
| `honestFlagging` | string or null | `pass` when the file was counted and met §8; `fail` when it did not, counted or not; `not-tested` when it had obligations and the run produced no compat report; null when §8 had nothing to say about it. |

## `CompetitorAgg`

| field | type | meaning |
|---|---|---|
| `name` | string | The competitor, as `tools/competitors.lock.json` names it. |
| `version` | string | Its **pinned** version (FS-13 §6 rule 3). A drift from the build that answered is `HRN009` in the run's log, never in this document. |
| `results` | `ProfileAgg` | Its measurements, in the same shape a font profile's are — one declaration of a set of measurements, rather than a flattened second copy. |

## Rounding, ordering, encoding

- **Percentages** are rounded once, here, to **one decimal**, away from zero. RUBRIC §10 publishes
  its own that way (89/97 = 91.8 %), and a number rounded again by a consumer would be a second
  number.
- **A percentage over an empty population is `null`**, never 0 and never 100 — the rule stated for
  `honestFlagging.pct` in FS-13 §5.2, applied to `acceptablePct` and `g1.pct` too.
- **Key order** is the order of the tables above. `profiles` and `perArea` are objects with a fixed,
  declared key order rather than whatever a hash bucket produced.
- **Encoding** is UTF-8 with no BOM, LF endings, two-space indentation, one trailing newline.

## `page-1.json`

FS-13 §3.2's table of the newest published run. It is written by `harness score --table`, not by
`export-benchmarks`, and holds one run only: the history is in this repository's log.

| field | type | meaning |
|---|---|---|
| `schemaVersion` | int | `1`. |
| `engine` | string | The engine's version. |
| `excel` | string | Excel's build and channel, `<build>-<channelCode>`. |
| `fontProfile` | string | FS-13 §2.5's font profile. |
| `state` | string or null | What was measured: see [the state](#the-state). |
| `summary` | Summary | The public files in numbers. |
| `private` | Summary or null | The confidential files in numbers, null when there were none. |
| `reasons` | `[{kind, files}]` | How many compared files differ first for each kind of reason, most frequent first. |
| `files` | `[Row]` | One row per public file, by id. |

**Summary:** `files` asked about; `compared`; `likeness`, the mean over the compared ones, null over none;
`samePages`, as many pages as Excel; `everyWord`, every word and number there and no other; `acceptable` by
RUBRIC §5; `nothingToPrint`; `notInExcel`; `notMeasured`.

**Row:**

| field | type | meaning |
|---|---|---|
| `id` | string | The corpus id. |
| `outcome` | string | `compared`, `nothing to print` (on either side), `not in Excel` (Excel does not open or export it), `not measured`. |
| `likeness` | number or null | 0 to 100, one decimal. |
| `excelPages`, `pages` | int or null | Pages Excel prints, pages the engine prints. |
| `wordsMissing`, `wordsExtra` | int or null | Over the whole document. A word of page 1 that Excel shows whole and we do not is missing. Null when one side has no text to read. |
| `band` | string or null | RUBRIC §6's band. |
| `reasonKind` | string or null | `no document`, `nothing in Excel`, `paper`, `start`, `columns`, `rows`, `page break`, `word`, `extra word`, `pages`, `drawing`. Null when nothing was found to name. |
| `reason` | string or null | The first difference in one sentence, or why there is no comparison. |

## `real-files.json`

The table of `real-files.md`, for programs. `tools/real-workbooks/run.ps1 -Publish` writes both. A field that has
nothing to say is left out.

| field | type | meaning |
|---|---|---|
| `day` | string | When it was measured, `yyyy-MM-dd`, UTC. |
| `engine` | string | The engine's version. |
| `excel` | string | Excel's version and build. |
| `state` | string | What was measured: see [the state](#the-state). |
| `together` | Group | The first number: `ours` and `corpus` in one. |
| `groups` | `{ours, corpus, hard, templates, gallery, private: Group}` | Each group by itself. `hard` is the second number and part of no other. The last three are only counted and stand in no other field. |
| `workbooks` | `[Workbook]` | One row per workbook of the first number, our own first. |
| `hardWorkbooks` | `[Workbook]` | One row per hard workbook. Left out where none was measured, and in tables that are older than the group. |

**Group:** `workbooks` that were compared; `likeness`, the mean over them; `alike`, those with every page alike;
`samePages`, those with as many pages as Excel on every sheet; `allWords`, those with every word and number there and
no other; `pages`, and how many of these are `pagesAlike`, `pagesClose`, `pagesDifferent`, `pagesMissing` and
`pagesExtra`.

**Workbook:**

| field | type | meaning |
|---|---|---|
| `id`, `title` | string | Its name, and what its record calls it. |
| `likeness` | number | 0 to 100, one decimal: the mean over all of its pages. Left out when Excel does not print it. |
| `excelPages`, `ourPages` | int | Pages Excel prints, pages the engine prints. |
| `wordsMissing`, `wordsExtra` | int | Over the whole document, turned text left out on both sides. |
| `first` | string | The first difference: what a person named who looked, else what the program found. |
| `area` | string | The part of the engine it belongs to. Left out when nobody has looked. |
| `refused` | string | Why Excel does not print it. |
| `pages` | `{<sheet>: string}` | The likeness of the sheet's pages in their order; `-` is a page only one side prints. The key is `all sheets` where the pages could not be told apart by sheet. |

## The state

The tables are written from `main`, and `state` is the number git gives the content `main` had when the measuring began.
A commit has another number in every repository that holds this folder; its content has one everywhere. This finds the
commit in a clone of this repository, and names more than one where a commit changed nothing:

```bash
git log --format="%T %h %cs %s" main | grep "^<state>"
```

What makes the numbers was that commit's: the engine, its packages, the fonts it brings along, the programs that measure
and our own workbooks. `tools/real-workbooks/from-main.ps1` lists it, and nothing is published where any of it differs.
The field is null, or left out, where there was no `main` to compare with, and in tables that are older than the field.
