# PNG/cli-pages

**Exercises:** FS-10 §2's format-and-selection options — `--format`, `--pages`, `--sheets`,
`--dpi`, `--png-pattern`, `--title` — and the FS-07 §10.1/§10.4 rules the CLI owns for two of
them: an out-of-range `--dpi` is exit 3 and is never clamped, and a `--png-pattern` without
`{page}` is exit 3 for a multi-page document.

**Registered under:** `F-PNG-cli-pages` (FS-10 — "page selection & PNG patterns"). FS-10's own
Fixtures table calls it `CLI/pages`; the directory is `PNG/cli-pages` because `CLI` is not one of
FS-00 §7's thirteen areas and `gen-features validate` rejects a fourteenth (REG013), so a CLI
fixture lives under the area of the feature that registers it. FS-10's other three CLI fixtures sit
under `PARSE/cli-*` for exactly the same reason — the features registering them are `PARSE` ones.

**Assertions:** `tests/Rendlio.Cli.Tests/CliPagesFixtureTests.cs`.

## The input is a copy, on purpose

`input.xlsx` is a **byte-for-byte copy of `spec/fixtures/LAY/paper-orientation/input.xlsx`** and
shares its `spec/excel-verdicts.json` verdict, hash and `excelBuild`. It is not a new workbook, and
that is deliberate: `spec/excel-verdicts.json` requires an *observed* Excel verdict for anything
that is not declared refused-by-design (`XLV021`), and only a `probe` run against local desktop
Excel over COM can write one. Authoring fresh bytes here would have meant either an unprobed row or
a declaration nobody measured — see `spec/fixtures/README.md` §4. `spec/fuzz-seeds/` carries two
workbooks on the same footing.

`CliPagesFixtureTests.The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is` compares the
two files, so regenerating either one reds a named test rather than letting the shared ledger hash
go stale.

**What the choice bought.** The rows below need a workbook with several sheets whose names differ
in more than case, and `LAY/paper-orientation` is the only multi-sheet fixture in the tree that
desktop Excel opens *and* whose sheets each carry their own `pageSetup` — which is what makes it a
genuinely multi-page document, four pages of four different sizes, and therefore what rows 12–15
below are able to assert at all:

| sheet | page setup it carries |
|---|---|
| `A4Landscape` | `paperSize="9" orientation="landscape"` |
| `UnknownCode` | `paperSize="99"`, no explicit dimensions |
| `ExplicitDimensions` | `paperSize="99" paperWidth="210mm" paperHeight="297mm"` |
| `Default` | `<sheetData/>` only |

Its own subject is FS-03 §5; nothing here asserts anything about paper sizes. What this fixture
uses is the sheet **list**.

## Rows

| # | command line | expected |
|---|---|---|
| 1 | `--dpi 601` | exit 3; the message names 601, the 96–600 range, and says the value is refused rather than clamped |
| 2 | `--dpi 95` | exit 3, the same way — the range is closed at both ends |
| 3 | `--sheets Nope` | exit 3; the message names `Nope` and says matching is exact and case-sensitive |
| 4 | `--sheets default` | exit 3, and the message names `Default` — the one sheet that differs from it only in case (FS-10 §2 "exact, case-sensitive"; globbing is FS-10 OPEN-1 and is not implemented) |
| 5 | `--sheets Default` | accepted, and the run converts |
| 6 | `--sheets ExplicitDimensions,Default` | accepted and converted — a two-name filter, in the workbook's own order and against it |
| 7 | `--pages 4,1-2,2` | accepted and converted, and the FS-10 §7.1 echo reads `1-2,4`: the selection is a set, re-rendered ascending and de-duplicated |
| 8 | `--pages 0` / `--pages 5-3` / `--pages ""` | exit 3, each naming the token that is wrong |
| 9 | `--format png -o -` | exit 3 — §2 admits `-` for single-document formats and `png` writes one file per page (FS-10 OPEN-9) |
| 10 | `--format PDF` | exit 3 — §2 spells the three tokens in lower case and defines no other spelling |
| 11 | `--png-pattern "p{page}.png"` and `--title "Q3"` | accepted, both reach the FS-10 §7.1 echo, and the pattern names the four files the run writes |
| 12 | `--pages 1-2,4 --format png` | exactly `input-1.png`, `input-2.png`, `input-4.png` — the selection applied after pagination, the names carrying the *document's* page numbers (FS-07 OPEN-20) |
| 13 | `--png-pattern` `{stem}` / `{page}` / `{pages}` | each expands as FS-07 §10.4 says, over the run's own document |
| 14 | `--png-pattern "page.png"` on this four-page document | exit 3, the message naming `{page}`, and the directory left exactly as it was found |
| 15 | `--pages 5` / `--pages 1-2,9` | exit 3 naming the missing page and the document's four — FS-10 **OPEN-10**'s documented fallback — and nothing written |
| 16 | `--sheets Default,Nope` | exit 3 naming `Nope`, and the destination directory left empty — a selection carrying one real name **paginates**, so this is the only row here where the unknown-name rule decides the outcome rather than the wording |

**Row 3's message must not list the workbook's sheets.** FS-12 §5 caps a workbook in the thousands
of them, so the remedy is the rule (exact, case-sensitive) plus, when there is exactly one, the
name that differs only in case. That is row 4, and it is the refusal a user is likeliest to read as
a bug.

**Row 16 is where rows 3 and 4 are decided, and it is last because it was added after them.** Rows
3 and 4 name *only* unknown sheets, so their selections paginate to nothing and FS-10 **OPEN-19**'s
zero-page refusal is waiting behind them: measured with the unknown-name check removed, row 3 is
**still exit 3** and says "no sheet has printable content" — the rule's absence shows up in the
message and nowhere else. `Default,Nope` is the case that separates them, because one real name is
enough to produce a page: the same removal is measured there as **exit 1 with a document written**,
a run FS-10 §2 refuses, silently narrowed to the names that happened to match. That is what makes
`--sheets`' unknown-name rule a refusal — `Rendlio.Engine`'s `UnknownSheetException`, raised at the
first moment there is a workbook for a name to be unknown to — rather than a filter. Appended
rather than inserted beside row 4: the fifteen rows above are cited by number from
`CliPagesFixtureTests`, and renumbering them to keep the grouping would rewrite comments that are
correct.

## The four rows that needed a page count, and what answers them

Rows 12–15 were pending until RE-992, because a page count is something only a run knows and this
build's `convert` supplied none: it refused an accepted workbook before any stage that could count
pages. It supplies one now. `ConvertCommand` hands `ConversionEngine` the pipeline
`Rendlio.Engine`'s `WorkbookConversion` composes — `src/Rendlio.Layout` paginates (FS-03 §6's
`LayoutEngine`, RE-616), and the raster arm rasterises and names one file per printed page (RE-990)
— so each of the four is now a statement about a **command line** over a document, which is what
these rows are for.

The workbook makes them worth having: its four sheets each carry their own `pageSetup`, so it
paginates to four pages of different sizes. `--pages 1-2,4` therefore writes three files and skips
one, and the names it writes are `input-1`, `input-2`, `input-4` rather than `input-1..3` — FS-07
**OPEN-20**'s fallback in force, where `{page}` is the document's page number and the report's
`pages.count` is the other number, how many files were written. Row 12 asserts both.

**Where each rule actually lives, and why two of them are stated twice.** FS-07 §10.4's naming rule
is `src/Rendlio.Render.Png`'s `PngNamePattern` (RE-674) and its caller is `src/Rendlio.Engine`,
which expands it over a converted workbook's pages and writes them (RE-990,
[`spec/fixtures/PNG/workbook-to-png`](../workbook-to-png/)). The refusal of a pattern lacking
`{page}` is the engine's too, raised before the first page is rasterised so the directory is left
untouched — which is what row 14 asserts and a rule tested against a bare page count cannot show.
`ConvertOptionsReader.ForPageCount` is this front's own spelling of the same predicate and is
asserted against the counts directly, because one workbook cannot be one-page and four-page at once.
The `--pages` overrun is FS-10 **OPEN-10**'s and is `PageSelectionOutOfRangeException`'s.

`CliPagesFixtureTests` carries every row above.

## Coordination

FS-07's own `PNG/dpi-scaling` fixture pins the refusal of `--dpi 601` as well, from the emitter's
side and against a hand-authored display list. The two do not duplicate bytes: that one owns the
geometry formula of §10.1 and is an *emitter* fixture (`input.ir.json`, no workbook); this one owns
the command line that never reaches an emitter. Rows 1 and 2 here are about the message and the exit
code, not about pixels — the rasteriser's side of the same rule is a typed verdict with no exit code
in it, because FS-10 §4 owns that mapping and the CLI is where it is applied.
