# PARSE/cli-stdin-stdout

**Exercises:** FS-10 §2's `-` on both sides of a conversion — `<input>` as standard input, buffered
to a guarded temp file under the FS-12 limits, and `-o -` as standard output. With them, FS-10 §1's
stream discipline seen from the outside (stdout carries document bytes and nothing else), and FS-09
§2's one deliberate omission: `input.fileName` is absent for a piped run and for nothing else.

**Registered under:** `F-PARSE-cli-stdin-stdout` (FS-10 — "stdin/stdout streaming via the -
argument").

**Area, not `CLI/`:** FS-10's Fixtures table names this fixture `CLI/stdin-stdout`, but FS-00 §7
fixes thirteen registry areas and `gen-features validate` rejects any other directory under
`spec/fixtures/` (REG013). `CLI` is not one of them, so the mapping FS-10's Fixtures table records
applies — `CLI/<name>` → `<AREA>/cli-<name>`, under the area of the feature that registers it. The
precedent is FS-09 OPEN-4's, whose own `REPORT/` rows became `PARSE/report-*`.

## The rows

| # | asserts | FS | state |
|---|---|---|---|
| 1 | `-` reads standard input: the bytes are staged, walked, and reach a verdict | FS-10 §2 | **live** |
| 2 | the staged bytes hash to the same `input.sha256` as the same bytes read from a path | FS-09 §2 | **live** |
| 3 | the piped run's report omits `input.fileName`; the file run's carries it | FS-09 §2 | **live** |
| 4 | the two runs' FS-10 §7.1 canonical options echo is **byte-identical** | FS-10 §7.1 class 1 | **live** |
| 5 | a piped run over `RENDLIO_MAX_FILE_SIZE` is exit 4 with `W8001`, and the staging file is gone | FS-12 §5, §10.3 | **live** |
| 6 | the staging file is gone after **every** run, breach or not | FS-10 §2, FS-12 §10.3 | **live** |
| 7 | a failing piped run puts **zero** bytes on standard output | FS-10 §1 | **live** |
| 8 | `-o -` is admitted for `pdf`/`pdfa` and refused for `png`, exit 3 | FS-10 §2, OPEN-9 | **live** |
| 9 | no source in any `src/Rendlio.*` project can reach standard output | FS-10 §1 | **live** |
| 10 | `cat in.xlsx \| rendlio sheets convert - -o - --deterministic --title ladder` produces bytes identical to the file-based run given those same options — the whole file, DocInfo included | FS-10 §2, FS-07 §8 | **live** |
| 11 | stdout carries exactly the document bytes: byte-count == PDF length, nothing before or after | FS-10 §1, FS-12 §10.5 | **live** |
| 12 | a warning-heavy conversion to `-o -` still yields a clean document | FS-10 §1 | **live** |
| 13 | a piped input the engine **accepts** is walked out of the staging file past FS-01 §1.1's sniff, to the same verdict and the same diagnosis as the file run | FS-10 §2, FS-12 §3.1 | **live** |
| 14 | row 13 on the built binary: the container walk, the part inflation and the workbook read all run, and stdout still carries **zero** bytes | FS-10 §1 | **live** |
| 15 | row 6 on the run that never unwinds: the staging file is gone after the process is **killed where it stands** | FS-12 §8 item 4, §10.3 | **live** (Windows) |

### Rows 10, 11 and 12 compare document bytes, and the workbooks they use

All three want a document, and until RE-992 this build's `convert` wrote none. It writes one now:
`ConvertCommand` hands `ConversionEngine` the pipeline `Rendlio.Engine`'s `WorkbookConversion`
composes, and FS-10 §2's `-o -` is FS-12 §10.5's `WriteBuffered` — the bytes are buffered whole and
emitted from the commit onto the stream `CliHost.StandardOutput` opens, so a run that fails puts
nothing there at all.

**They run over other fixtures' workbooks, because this one's `input.xlsx` is deliberately not a
workbook.** Rows 10 and 11 borrow
[`spec/fixtures/PDF/workbook-to-pdf/input.xlsx`](../../PDF/workbook-to-pdf/), whose whole subject is
that a workbook reaches the emitter; row 12 borrows
[`spec/fixtures/PNG/workbook-to-png/input.xlsx`](../../PNG/workbook-to-png/), because what that row
needs is the run with the most to say — a metric font substitution (`W5002`), a paper code FS-03
§5.1 does not tabulate (`W3001`), and four pages rather than one. Borrowed
rather than copied for the reason rows 13 and 14 borrow theirs: these rows are about the bytes on
either side of a conversion and read no cell, so they need *a* workbook that renders rather than a
particular one, and a second copy would owe `spec/excel-verdicts.json` a second row for a verdict
already recorded.

**Row 4 is the load-bearing half of row 10, and it is live.** FS-07 §8.2 derives a `--deterministic`
document ID from `SHA-256(input bytes ‖ canonicalizedOptionsJson)`. Row 2 pins the first operand
equal across the two runs and row 4 pins the second, so the two documents' `/ID` values cannot
differ — which is exactly why FS-10 §7.1's class 1 excludes stream endpoints from that form ("a path
in the form would make them differ by construction"). If row 4 ever reds, row 10 becomes unpassable
and the defect is in the echo rather than in this fixture. What row 10 adds is everything about the
document that is *not* its ID.

**Row 12's other half is rows 9 and 14, and both are live.** The hazard row 12 names is a stray
`Console.Write` interleaving human text into a piped document. A behavioural test can only show
stdout was clean for the invocations it thought to try; the source sweep shows it for the whole
process image, which is the assembly set a `-o -` run loads. Row 9 is that sweep, and RE-992
narrowed it rather than widening it: the three *text* routes to standard output stay banned in every
source under `src/`, and `Console.OpenStandardOutput` is allowed in exactly one file
(`CliHost.cs`) and asserted to appear exactly once — because a rule that forbade the document's own
stream would forbid `-o -` itself. Row 14 is the behavioural half over an input that makes the run
do all of its work and then refuse, and it catches what a source sweep cannot: a byte reaching
stdout by a route that never spells `Console`.

### Row 15 is the row that names the deletion mechanism

Row 6 asserts the staging file is gone after a run, on the ordinary path and on the breach path.
Both of those paths *end*, so both would also pass a build that deleted the file with a
`File.Delete` in a `finally` — and that build is not what ships. `StdinStaging.Capture` uses
`FileOptions.DeleteOnClose` and gives its reason in the source: on Windows the flag lives on the
handle, so the kernel removes the file even when the process is terminated where it stands, "which
is exactly what FS-12 §8 item 4's watchdog does to a pipeline that will not unwind, and the one
path a `finally` cannot cover." Until row 15 that sentence was the only thing asserting the choice.

Row 15 spawns the binary, writes half the fixture without closing the pipe so the child is inside
the buffering loop holding the handle, kills it, and asserts the staging directory is empty. It
points the child's `TMP`/`TEMP` at a directory of the test's own, so the claim is about an empty
directory rather than about one predicted name — the same bargain the in-process rows make.

**The row carries `on_Windows` in its name and returns early elsewhere,** which is this repo's
convention for the rows its two platforms disagree about (`docs/DEVELOPMENT.md` §6 row 4;
`DiagnoseCommandTests` has the other one). The scoping is the code's own rather than a convenience:
on Unix there is no such flag to set and .NET unlinks in `Dispose`, so a killed process there does
leave the file behind. Asserting row 15 cross-platform would pin a promise this build does not
make. What FS-12 §10.3 requires of *every* platform is row 6, and row 6 is live on both.

### Rows 13 and 14 use another fixture's bytes, on purpose

These bytes are not a container (see **Intent** below), so every other piped row here ends at
FS-01 §1.1's sniff and the staging file is read only in its first four bytes. That leaves the
operation FS-10 §2 stages to a *file* for — seeking, which a pipe cannot serve — asserted by nothing:
`ZipCentralDirectory.Read` seeks to the end-of-central-directory and `GuardedPackage.OpenPart` seeks
to each local header. Rows 13 and 14 pipe `spec/fixtures/PARSE/workbook-sheets/input.xlsx` instead,
which walks. Borrowed and not copied: both rows are about what the CLI does with bytes on their way
in and read no cell, so they need *a* container rather than a particular one, and a second copy would
owe `spec/excel-verdicts.json` a second row for bytes whose verdict is already recorded.
`StreamDisciplineTests` already names that same fixture "an input the engine accepts".

### FS-10 OPEN-8, resolved by RE-762 and carried by row 10

FS-10 OPEN-8 asks how `--title` composes with row 10, and its discovery task named "the front that
implements `CLI/stdin-stdout`" — this one — as the one that would settle it. It was settled before
this fixture landed: **RE-762 resolved it in FS-10's Open-decisions table**, on the same candidate
row 10 needs, and struck the row there rather than deleting it. What is left here is conformance,
not a ruling.

The collision it closed: FS-07 §9 defaults the PDF Title to the input file name's stem, a piped run
has no file name, so the two runs of row 10 would differ in DocInfo whatever FS-10 §7.1 echoes. Of
the three candidates the row listed, the resolution takes the first — **row 10's "same options"
includes an explicit `--title`** — because it is the only one inside FS-10's own authority: the
second moves FS-07 §9's default and the third narrows FS-07 §8's claim, and both belong to FS-07's
owner. FS-10's Fixtures row now says so, and row 10's command lines carry `--title` on both sides,
which makes that row's claim exactly true without moving anything else.

**What the resolution deliberately left open is FS-07 OPEN-4** — what a piped run that asks for no
Title should get. Row 10 gives both runs a Title precisely so that this fixture does not have to
answer it.

### FS-10 OPEN-17, opened here

Neither FS-10 §2 nor FS-12 §10 states a name for the staging file. FS-12 §10.1's fixed
`.rendlio-partial` suffix is the **output** protocol's — that file is a document waiting to be
promoted onto a final path, and a run that found one beside an output would delete it as a leftover
— so it cannot be reused for an input that is promoted onto nothing. The documented fallback this
build ships, and the two questions it leaves, are FS-10 **OPEN-17**:

- the name is `rendlio-stdin-<pid>.rendlio-input` in the OS temp directory. Fixed and not random
  (FS-00 §9 forbids randomness in `src/Rendlio.*`, and a name nobody can predict is a name nobody
  can clean up after a crash — FS-12 §10.1's own reason). The process id is what keeps two
  `rendlio` processes piped in parallel by one build script from interleaving their inputs into one
  file, and per-process is the right granularity rather than merely a safe one: a process has
  exactly one standard input, so two concurrent piped conversions inside one process are reading
  the same stream and are already incoherent.
- for the one run that breaches the ceiling, `input.sizeBytes` and `input.sha256` describe the
  **staged** bytes — the ceiling plus one — and not the whole of what the writer was holding.
  Reading the rest to report an honest total is what the guard exists to avoid, and the refusal is
  the report's real content. OPEN-17 carries whether the report should say so in words.

## Intent

The input is a **byte-for-byte copy of `spec/fixtures/PARSE/cli-exitcodes-ladder/input.xlsx`** —
same 75 bytes, same SHA-256 — and it is a copy rather than a new file on purpose. Every live row
above is about what the CLI does with bytes *on their way in*, and none of them reads a cell: rows
2, 3 and 4 compare a piped run against a file run of the same bytes, rows 1, 5, 6 and 7 need only a
run that reaches a verdict, row 9 reads no bytes at all, and rows 13 and 14 need a container these
bytes are deliberately not — they borrow one rather than copying it, for the reason their own
section gives. Copying keeps the fixture's Excel verdict a fact already
established against these exact bytes (`spec/excel-verdicts.json`) instead of a second probe run,
which is the treatment `PNG/cli-pages` and `PARSE/cli-diagnose` already have.

The bytes are ASCII prose whose first eight characters are `Rendlio `, which is neither ZIP
signature (`50 4B 03 04`, `50 4B 05 06`) nor compound-file magic (`D0 CF 11 E0`), so FS-01 §1.1's
sniff classifies the file as unknown on its first read and the run ends with **W1001** — a terminal
condition, and one FS-12 §10.4 gives a report. That is what rows 3 and 4 need, and it is also what
keeps them cheap: a run refused at the sniff reaches a report without laying out a page, so the two
rows compare the *identity* and the *options echo* of a piped run against a file run and nothing
else varies between them. Rows 10–12 need the opposite and borrow a workbook that renders.

It is named `input.xlsx` like every other fixture input: the filename is the input contract, not a
claim about the content (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5).

## What this build actually runs

`convert` renders. It resolves FS-10 §2's three destinations, then the FS-12 §5 limits, stages a
piped input, establishes the input's FS-09 §2 identity, and hands `ConversionEngine` the FS-00 §3
pipeline `Rendlio.Engine`'s `WorkbookConversion` composes. Both `-` directions are wired end to end:
the input side through the staging file below, and the output side through FS-12 §10.5's
`WriteBuffered` — the document is buffered whole and emitted from the commit, because a stream that
has already received bytes cannot be rolled back, and stdout carries those bytes and nothing else.

The staging file is handed to the walk as an **open stream** rather than re-opened by path. That is
what lets exactly one handle exist on it for the life of the run, which is what lets
`FileOptions.DeleteOnClose` own the deletion — the only mechanism that also survives FS-12 §8 item
4's watchdog terminating a pipeline that will not unwind, which is the one path a `finally` cannot
cover.

## Assertions

`tests/Rendlio.Cli.Tests/CliStdinStdoutFixtureTests.cs` carries rows 1–8 and 10–15. The rows that
are about what the operating system saw — bytes on a stream, a process exit code, a real pipe into a
real `Console.OpenStandardInput`, a process torn down mid-buffer — spawn the built binary; the rows
that are about a report object run in process. Rows 10, 11 and 12 spawn, and have to: they compare
document bytes, and an in-process host handing itself a `MemoryStream` would pass with the wiring
cut.

Row 9 is `tests/Rendlio.Cli.Tests/StreamDisciplineTests.cs`, which already owned the sweep for
`src/Rendlio.Cli` and was widened to every project under `src/` with this fixture: FS-10 §1's rule
is about the process, and every assembly a `-o -` run loads is in a position to corrupt the document
on stdout. The same suite's ASCII-and-not-silent theory gained the two `-o -` command lines. It also
carries the one-opener rule described above, which is the half of §1 that says the document *does*
go there.

## Excel verdict

`refuses-by-design`, carried from the bytes' existing row. The file is not a workbook and is not
meant to be one; desktop Excel cannot open it, which is the fixture working exactly as designed.
`spec/excel-verdicts.json` records it against this path with the SHA-256 and the Excel build of
`spec/fixtures/PARSE/cli-exitcodes-ladder/input.xlsx`, whose row carries the probe — the same shape
`PARSE/cli-diagnose` and `PNG/cli-pages` use for their own copies.
