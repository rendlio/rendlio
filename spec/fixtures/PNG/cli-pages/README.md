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
desktop Excel opens *and* whose sheets each carry their own `pageSetup` — which is what will make
it a genuinely multi-page document the day a layout stage exists:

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
| 5 | `--sheets Default` | accepted; the run gets as far as this build takes it |
| 6 | `--sheets ExplicitDimensions,Default` | accepted — a two-name filter, in the workbook's own order and against it |
| 7 | `--pages 4,1-2,2` | accepted, and the FS-10 §7.1 echo reads `1-2,4`: the selection is a set, re-rendered ascending and de-duplicated |
| 8 | `--pages 0` / `--pages 5-3` / `--pages ""` | exit 3, each naming the token that is wrong |
| 9 | `--format png -o -` | exit 3 — §2 admits `-` for single-document formats and `png` writes one file per page (FS-10 OPEN-9) |
| 10 | `--format PDF` | exit 3 — §2 spells the three tokens in lower case and defines no other spelling |
| 11 | `--png-pattern "p{page}.png"` and `--title "Q3"` | accepted, and both reach the FS-10 §7.1 echo |

**Row 3's message must not list the workbook's sheets.** FS-12 §5 caps a workbook in the thousands
of them, so the remedy is the rule (exact, case-sensitive) plus, when there is exactly one, the
name that differs only in case. That is row 4, and it is the refusal a user is likeliest to read as
a bug.

## Pending — the four rows that need a page count

This build's `convert` **command** supplies no page count: a workbook it accepts is refused with
FS-10 §2's "not available in this build" before any stage that could count pages runs. What has
changed since this section was written is where the count exists: `src/Rendlio.Layout` paginates
(FS-03 §6's `LayoutEngine`, RE-616), and `src/Rendlio.Engine`'s `WorkbookConversion` now composes it
end to end for both `--format pdf` (RE-989) and `--format png` (RE-990) — so every rule below is
answered *somewhere*, and none of them is answered from a command line, which is what these rows are
about. They stay pending until the change that cuts `convert` over to that pipeline lands; each is a
statement about a page count rather than about a command line:

- **pending** — `--pages 1-2,4` renders exactly those pages.
- **pending** — `--png-pattern "p{page}.png"` names the written files exactly, and `{stem}` /
  `{pages}` expand as FS-07 §10.4 says.
- **pending** — a `--png-pattern` without `{page}` on a multi-page document is exit 3.
  `ConvertOptionsReader.ForPageCount` is the rule, written and unit-tested against the page count it
  takes; nothing calls it yet because nothing can supply one.
- **pending** — a `--pages` selection naming a page the document has not got. FS-10 **OPEN-10**: §2
  states no rule, so none is implemented, and the case is unreachable rather than answered wrongly.

**Both emitter projects are deliberately outside that claim, and both now hold code.** FS-07 §1's
`IPdfEmitter` seam and its IR playback driver landed in `src/Rendlio.Render.Pdf`, and FS-07 §10/§11's
rasteriser — the surface, the dpi geometry and the non-text op mapping — landed in
`src/Rendlio.Render.Png` (RE-673). Neither makes a row above assertable: read them one at a time and
every one needs a **page count**, which is the layout stage's, and the one that also needs a written
file gets it from `PartialOutputScope`, because FS-07 §10 and FS-12 §10 make `src/Rendlio.Engine` the
single write site and the rasteriser hands back a surface rather than opening one. So neither project
is part of what this section claims, and naming either here would only be a way for the claim to go
stale without any of the rows changing — which is what happened when the rasteriser landed against a
version of this paragraph that did name one.

FS-07 §10.4's naming rule (RE-674) landed in `src/Rendlio.Render.Png` too, and is the third row
above stated a second time — `PngNamePattern` expands `{stem}` / `{page}` / `{pages}` against a page
count it is handed and returns strings. It now has a caller: `src/Rendlio.Engine` expands it over a
converted workbook's pages and writes them (RE-990,
[`spec/fixtures/PNG/workbook-to-png`](../workbook-to-png/)). The row above is unmoved anyway, and the
distinction is the whole of what these rows are for: what that pins is the *rule*, and what this
fixture's row asks for is the **command line** — `ConvertOptionsReader.ForPageCount`, which is still
called by nothing, because `convert` refuses before any stage that could hand it a count runs.

`CliPagesFixtureTests.The_pending_rows_are_exactly_the_ones_this_build_cannot_paginate` holds that
claim against the binary, the way `PARSE/cli-exitcodes-ladder`'s README does for its own three rows:
`ConvertPathProbe.ConvertWritesNoDocument` runs `convert` over an accepted workbook and reads the
refusal, and the day a document comes out the test reds and this section has to be brought with it.
A layout stage landing without being composed into `convert` does not move it — that is what
happened with RE-616, and it is why the claim rests on the refusal rather than on the source tree.

## Coordination

FS-07's own `PNG/dpi-scaling` fixture pins the refusal of `--dpi 601` as well, from the emitter's
side and against a hand-authored display list. The two do not duplicate bytes: that one owns the
geometry formula of §10.1 and is an *emitter* fixture (`input.ir.json`, no workbook); this one owns
the command line that never reaches an emitter. Rows 1 and 2 here are about the message and the exit
code, not about pixels — the rasteriser's side of the same rule is a typed verdict with no exit code
in it, because FS-10 §4 owns that mapping and the CLI is where it is applied.
