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
| 10 | `cat in.xlsx \| rendlio sheets convert - -o - --deterministic --title ladder` produces bytes identical to the file-based run given those same options — the whole file, DocInfo included | FS-10 §2, FS-07 §8 | **pending** — needs LAYOUT + EMIT |
| 11 | stdout carries exactly the document bytes: byte-count == PDF length, nothing before or after | FS-10 §1, FS-12 §10.5 | **pending** — needs LAYOUT + EMIT |
| 12 | a warning-heavy conversion to `-o -` still yields a clean document | FS-10 §1 | **pending** — needs LAYOUT + EMIT |
| 13 | a piped input the engine **accepts** is walked out of the staging file past FS-01 §1.1's sniff, to the same verdict and the same diagnosis as the file run | FS-10 §2, FS-12 §3.1 | **live** |
| 14 | row 13 on the built binary: the container walk, the part inflation and the workbook read all run, and stdout still carries **zero** bytes | FS-10 §1 | **live** |
| 15 | row 6 on the run that never unwinds: the staging file is gone after the process is **killed where it stands** | FS-12 §8 item 4, §10.3 | **live** (Windows) |

### Why rows 10, 11 and 12 are pending

All three compare **document bytes**, and this build's `convert` path writes no document: a workbook
it accepts is refused with FS-10 §2's "not available in this build" before any document exists. As of
the revision that wrote this, both stages exist and neither is composed: `Rendlio.Layout.LayoutEngine`
(FS-03 §6, RE-616) can produce a `DocumentIr` — FS-03 §12's layer 1 and the body clip per page — and
`src/Rendlio.Render.Pdf/PdfSharpEmitter.cs` (FS-07 §8, RE-689) implements FS-07 §1's `IPdfEmitter`
behind the `IrPlayback` driver that walks a `DocumentIr` into it, with FS-07 §8's rules asserted
against it directly by `spec/fixtures/PDF/deterministic-double-run`, while nothing under
`src/Rendlio.Cli` or `src/Rendlio.Engine` composes either. Asserting byte-identity today would mean
stubbing that composition, and the bytes compared would then be a property of the stub rather than of
FS-07 §8 — `PARSE/cli-exitcodes-ladder` and `PARSE/cli-deterministic` hold rows of their own back for
exactly that reason. `The_pending_rows_are_exactly_the_ones_this_build_cannot_write` holds this
table's claim against the binary: `ConvertPathProbe.ConvertWritesNoDocument` runs `convert` over an
accepted workbook and reads the refusal, and reds the day a document comes out, so a row stops being
pending only when someone edits both.

**Row 4 is the load-bearing half of row 10, and it is live.** FS-07 §8.2 derives a `--deterministic`
document ID from `SHA-256(input bytes ‖ canonicalizedOptionsJson)`. Row 2 pins the first operand
equal across the two runs and row 4 pins the second, so the two documents' `/ID` values already
cannot differ — which is exactly why FS-10 §7.1's class 1 excludes stream endpoints from that form
("a path in the form would make them differ by construction"). If row 4 ever reds, row 10 becomes
unpassable, and the defect is in the echo rather than in this fixture. What rows 10–12 still owe is
everything about the document that is *not* its ID.

**Row 12's other half is rows 9 and 14, and both are live.** The hazard row 12 names is a stray
`Console.Write` interleaving human text into a piped document. A behavioural test can only show
stdout was clean for the invocations it thought to try; the source sweep shows it for the whole
process image, which is the assembly set a `-o -` run loads. That sweep is the reason row 12 can
wait for an emitter without the risk waiting with it. Row 14 is the behavioural half taken as far as
it goes today — the same `-o -` invocation on an input that makes the run do all of its work — and
it catches what a source sweep cannot: a byte reaching stdout by a route that never spells
`Console.Out`.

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
condition, which is what rows 3 and 4 need: FS-12 §10.4 produces a report for a run that ends in
one, and a run this build *accepts* writes no document and therefore no report (FS-10 §4's
scripting contract).

It is named `input.xlsx` like every other fixture input: the filename is the input contract, not a
claim about the content (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5).

## What this build actually runs

`convert` does not render. It resolves the FS-12 §5 limits, stages a piped input, establishes the
input's FS-09 §2 identity, and runs the FS-12 §10 output protocol over an **input-acceptance** body
— the guarded container walk plus the workbook part. Both `-` directions are wired: the input side
end to end, and the output side as far as admitting `-o -` for a single-document format and keeping
stdout byte-silent, because there is no document to put on it.

The staging file is handed to the walk as an **open stream** rather than re-opened by path. That is
what lets exactly one handle exist on it for the life of the run, which is what lets
`FileOptions.DeleteOnClose` own the deletion — the only mechanism that also survives FS-12 §8 item
4's watchdog terminating a pipeline that will not unwind, which is the one path a `finally` cannot
cover.

## Assertions

`tests/Rendlio.Cli.Tests/CliStdinStdoutFixtureTests.cs` carries rows 1–8, 13, 14, 15 and the
pending-row probe. The rows that are about what the operating system saw — bytes on a stream, a
process exit code, a real pipe into a real `Console.OpenStandardInput`, a process torn down
mid-buffer — spawn the built binary; the rows that are about a report object run in process.

Row 9 is `tests/Rendlio.Cli.Tests/StreamDisciplineTests.cs`, which already owned the sweep for
`src/Rendlio.Cli` and was widened to every project under `src/` with this fixture: FS-10 §1's rule
is about the process, and every assembly a `-o -` run loads is in a position to corrupt the document
on stdout. The same suite's ASCII-and-not-silent theory gained the two `-o -` command lines.

## Excel verdict

`refuses-by-design`, carried from the bytes' existing row. The file is not a workbook and is not
meant to be one; desktop Excel cannot open it, which is the fixture working exactly as designed.
`spec/excel-verdicts.json` records it against this path with the SHA-256 and the Excel build of
`spec/fixtures/PARSE/cli-exitcodes-ladder/input.xlsx`, whose row carries the probe — the same shape
`PARSE/cli-diagnose` and `PNG/cli-pages` use for their own copies.
