# fixture-verdicts — the Excel-verdict ledger for committed workbooks

Every workbook committed under `spec/` has a row in [`spec/excel-verdicts.json`](../../spec/excel-verdicts.json)
saying what desktop Excel does with it, pinned to the bytes by SHA-256. This tool is the two halves
of that: a **gate** that checks the ledger against the tree, and a **probe driver** that refreshes it
from a local Excel.

Why the ledger exists, and why Excel-openability is a declaration rather than a requirement:
[`spec/fixtures/README.md`](../../spec/fixtures/README.md). Read that first — this file is the
tool's contract, not the rationale.

## 1. Project shape

- `tools/fixture-verdicts/fixture-verdicts.csproj` — console app, `net10.0`, nullable enabled,
  warnings-as-errors (inherits the repo `Directory.Build.props`). Root namespace
  `Rendlio.Tools.FixtureVerdicts`, assembly name `fixture-verdicts`.
- **Zero `PackageReference`s**, deliberately, the same way `tools/licence-gate` has none: the gate
  polices committed bytes and must run before anything else is restored. `System.Text.Json`,
  `System.Security.Cryptography` and COM late binding all ship in the framework, so this project adds
  nothing to the dependency graph `tools/licence-gate` polices.
- A member of `rendlio.sln`, so `dotnet build` covers it and it cannot rot silently.
- `tools/fixture-verdicts.Tests` is the acceptance suite **and the way CI reaches the gate** — see §6.

## 2. Verbs

```
dotnet run --project tools/fixture-verdicts -- check [--repo-root path]
dotnet run --project tools/fixture-verdicts -- probe [--repo-root path] [--include-unsafe] [--path spec/…]
```

`check` is the default verb, so a bare invocation checks.

### `check` — the gate

Pure file checks. No Excel, no network, no clock, any OS. Five rules:

1. Every workbook committed under `spec/` has exactly **one** ledger row (`XLV030`). Office's
   `~$…` owner file — dropped beside a workbook for as long as somebody has it open — is not a
   committed workbook and is skipped, so opening a fixture in Excel cannot red the gate.
2. Every ledger row names a file that is **there** (`XLV031`).
3. Every row's recorded `sha256` equals the hash of the bytes on disk (`XLV032`).
4. No row may ship carrying the probe's own output: not the `TODO` evidence placeholder
   (`XLV023`), and not a `refuses-undeclared` verdict with no `remediation` naming the work item
   that owns the fix (`XLV017`). Both are shippability rules rather than well-formedness ones,
   which is why they are here and not in the loader; see the `probe` bullet below.
5. Every row is internally coherent — verdict in the enum, hash canonical, evidence pointing at a
   real path, an observed verdict naming the Excel that observed it, `remediation` only on a row
   that does *not* behave as declared (`XLV010`–`XLV022`).

Rule 3 is the one that matters: it is what makes the ledger a check rather than a comment. Regenerate
a fixture and its recorded verdict stops describing it, so the gate stops the commit until somebody
re-probes it.

### `probe` — the driver

Opens each workbook in local desktop Excel over COM and refreshes the rows. **Windows + a licensed
Excel only, dev/operator-run, never CI.** Settings are FS-13 §2.2 verbatim:
`AutomationSecurity = msoAutomationSecurityForceDisable` (macros never run), `DisplayAlerts = false`,
`AskToUpdateLinks = false`, and `Workbooks.Open(UpdateLinks: 0, ReadOnly: true,
IgnoreReadOnlyRecommended: true, Notify: false, AddToMru: false, CorruptLoad: xlNormalLoad)`. With
alerts off, the repair prompt a human would see becomes a failed `Open` — the two are the same
observation.

What it refreshes, and what it refuses to decide:

- **`sha256` for every row**, always. Hashing is a file read, so an `unsafeToProbe` fixture whose
  bytes were regenerated can be re-pinned without ever handing it to Office.
- **`verdict` and `excelBuild` for the rows it opened.** Excel can say whether a file loads; it cannot
  say whether a refusal was *intended*, because that lives in the fixture's README. So the probe
  writes the observation and preserves the declaration:

  | recorded | Excel says | written |
  |---|---|---|
  | anything | opens | `opens` |
  | `refuses-by-design` | refuses | `refuses-by-design` |
  | `opens` / `refuses-undeclared` / absent | refuses | `refuses-undeclared` |

  **The driver can never promote a refusal to `refuses-by-design`.** That takes a human editing the
  ledger, because only a README declares intent. Any verdict it moves is logged as `XLV100` on stderr.
- **New workbooks** get a row with the observed verdict and a `TODO` evidence placeholder, which the
  gate rejects (`XLV023`) until a human replaces it. A new workbook Excel *refuses* also lands as
  `refuses-undeclared` with no `remediation`, which the gate rejects too (`XLV017`). **Neither
  rejection is the loader's**, and that is the whole reason they sit in the gate: the probe verb has
  to be able to read back what it just wrote, or the run that FOUND the bad fixture could not be
  repeated until somebody hand-edited the file it had written. A run that leaves either shape behind
  still reports it and still exits 1.
- **Rows whose workbook is gone** are dropped and reported.

`--include-unsafe` also probes rows flagged `unsafeToProbe`. Read `spec/fixtures/README.md` §2 before
using it: today that flag is on exactly one file, `SEC/billion-laughs`, whose entity expansion is ~3 GB.
There is no watchdog on an individual `Open`; if Excel hangs, kill it and re-run without the flag.

`--path spec/…` probes one workbook and leaves every other row alone. It overrides `unsafeToProbe`
for that one row — naming a file explicitly *is* the opt-in. Rows the filter passed over are counted
in the summary and **not** called "skipped (unsafe)": they were not declined as a hazard, and saying
so of every row but the one you asked about would be a false statement about a hazard. A committed
workbook with no row at all is left out of the rewrite rather than invented, so the next `check`
reports it (`XLV030`).

**Only `unsafeToProbe` rows are skipped, not every known refusal.** Re-probing refusals costs a few
seconds and is what caught four `SEC/` fixtures whose assumed verdict was "Excel refuses this" while
Excel in fact loads them. A ledger that only re-checks the rows it already agrees with is not a check.

### Excel process hygiene

The session asks Excel which process it is, rather than inferring it: `Application.Hwnd` is the
automation instance's own top-level window, and `GetWindowThreadProcessId` maps that to exactly one
PID. **That PID, and no other, is ever reaped.** A "which `EXCEL.EXE` processes are new?" snapshot
diff would answer a different question — an Excel the developer opens *during* the run is new too,
and a full sweep of the tree is a long window in which to open a spreadsheet. The pre-run PIDs are
still snapshotted and kept as a second condition, so a COM attach to an Excel that was already
running reaps nothing. A third condition is checked at the kill site: the process must still call
itself `EXCEL`, because a PID names a process only while that process lives and Windows may reissue
it the instant `Quit()` succeeds. If Excel will not name its own window, nothing is reaped at all.
`Quit()` always runs first; only a process that has not exited within 15 s is killed. The asymmetry
is deliberate: leaking one hidden Excel is an annoyance, killing somebody's open spreadsheet is not.

## 3. Exit codes

Unrelated to the engine's FS-10 §4 exit codes.

| code | meaning |
|---|---|
| 0 | Clean. |
| 1 | `check`: the ledger and the tree disagree. `probe`: it finished, and a human now has to do something (a verdict moved, a row was added, a row was dropped). |
| 2 | An input could not be read, or `probe` could not reach Excel (`XLV040` not Windows, `XLV041` no Excel). |
| 3 | Usage error. |
| 4 | A bug in this tool. |

## 4. Idempotence

A `probe` run over an unchanged tree on the same Excel build leaves **no diff** — it prints
`spec/excel-verdicts.json unchanged` and does not touch the file. The ledger is written by one
renderer that sorts rows by path, omits null fields, and normalises to LF with a final newline, so
the committed bytes are the bytes the tool would write. `DeterminismTests` pins that against the
committed file, which is what stops a hand-edit drifting into a shape the next probe run would
rewrite wholesale.

## 5. Findings

Every stderr line starts with its code. Paths are always repo-relative with forward slashes, so
output never leaks a machine or user name.

| code | when |
|---|---|
| `XLV001` | An input could not be read. |
| `XLV002` | The ledger is not valid JSON. |
| `XLV003` | It declares an unsupported `schemaVersion`. |
| `XLV010` | A row with no `path`. |
| `XLV011` | A `path` that is not repo-relative, forward-slashed, under `spec/`, and a workbook. |
| `XLV012` | The same path twice. |
| `XLV013` | Rows out of ordinal path order. |
| `XLV014` | A `verdict` outside the enum. |
| `XLV015` | A `sha256` that is not 64 lower-case hex digits. |
| `XLV016` | No usable `evidence` pointer (absent, too short, or naming no path). |
| `XLV017` | `refuses-undeclared` with no `remediation`. Raised by the gate, not the loader, for the same reason as `XLV023`: this is exactly the row the probe writes when it discovers a workbook Excel refuses. |
| `XLV018` | `remediation` on a row that behaves as declared. |
| `XLV019` | A malformed `excelBuild`. |
| `XLV021` | An observed verdict with no `excelBuild`. |
| `XLV022` | An unknown field — collected rather than ignored, so a typo cannot read as an absent field. |
| `XLV023` | `evidence` is still the probe's `TODO` placeholder. Raised by the gate, not the loader, so the probe verb can read back its own output. |
| `XLV030` | A committed workbook with no row. |
| `XLV031` | A row whose workbook is not committed. |
| `XLV032` | Recorded `sha256` does not match the bytes. |
| `XLV040` | `probe` on a non-Windows host. |
| `XLV041` | `probe` could not start Excel. |
| `XLV100` | `probe` only: a recorded verdict and the observed one diverged. Not a failure of the tool — a thing for a human to look at. |

The message strings are the contract; `tools/fixture-verdicts.Tests` asserts them, so rewording one is
a breaking change rather than a tidy-up.

## 6. How CI reaches this

Through `dotnet test rendlio.sln`. `tools/fixture-verdicts.Tests/RealRepositoryTests` invokes `check`
against this repository in-process and fails for exactly the reasons a command-line run would.

No `.github/workflows/` step is added, for two reasons: that tree is maintainer-owned, and a gate that
lives in the test suite cannot be dropped when a workflow file is rewritten. If a dedicated step is
wanted later — the shape `tools/licence-gate` and `tools/gen-features` use — it is
`dotnet run --project tools/fixture-verdicts -c Release -- check`, and it needs no Excel.

## 7. Acceptance suite

`tools/fixture-verdicts.Tests`, driving the tool in-process (`Program.Run`) so assertions see the
exact stdout/stderr the contract pins down.

| file | covers |
|---|---|
| `GateFailureTests` | Each gate rule broken one way from a clean tree — including both halves of `XLV017`, the unowned undeclared refusal and the owned one that passes — plus that the stale-hash and missing-row messages name the command to run. |
| `LedgerTests` | Every row-level rejection, one theory case per malformed shape, plus a known-answer SHA-256 so a digest swap cannot pass by agreeing with itself. |
| `ProbeResolutionTests` | The observation-to-verdict mapping — all four transitions, no Excel needed. |
| `ProbeRunTests` | The census walk itself, through `ProbeRun.Refresh` with a stub opener: selection under `--path` and `unsafeToProbe`, discovered/dropped rows, the summary's opened/refused split, that a second run over *either* shape the probe writes still reaches Excel, and that a workbook which stopped opening lands on a verdict the gate will not pass. |
| `DeterminismTests` | Rendering is pure, sorted, LF-terminated, null-omitting, unescaped-prose-preserving, and equal to the committed file. |
| `CommittedWorkbookCompressionTests` | That every entry of every committed workbook is **stored**, so the bytes a row pins are a function of the fixture's content and not of the .NET runtime that packed it — and that the three groups of exception (Excel-authored, no generator, compressed-stream-is-the-subject) are each still there and still deflated. Reads the compression method out of the central directory by hand, because `ZipArchiveEntry` does not publish it. |
| `RealRepositoryTests` | The gate against this repo; the census is not vacuous; the ledger agrees with all nine verdicts recorded in `docs/internal/oracle-probes/FS-01-open-1-6-7-9.md` §2 and with the one in `cf-blocks-parse-refusal.md` §5; the two fuzz seeds still share their source fixtures' bytes. **Not** asserted: that any `refuses-undeclared` row exists. That verdict is a defect whose target count is zero (`spec/fixtures/README.md` §3), so a tree that stops reaching it is the goal state — the loader branch is covered against synthetic ledgers by `LedgerTests`, `ProbeResolutionTests` and `GateFailureTests` instead. |
| `UsageTests` | The command line, including that `--include-unsafe` and `--path` are *refused* on `check` rather than ignored. |

Nothing here touches Excel. The COM call is the only thing `ProbeRunTests` substitutes — everything
around it, including the write of the ledger, is the production path.

## 8. Rules this tool is deliberately outside

`probe` does two things the engine may not, which is why this lives in `tools/` and why the code says
so at each site — the same carve-out `tools/fs12-probe` documents:

- It creates an out-of-process COM server, and reaps it through `System.Diagnostics.Process`. Both are
  banned in `src/` by RENDLIO001.
- It opens workbooks in Office, which is the definition of a non-hermetic dependency.

What still holds here exactly as in `src/`: **no network, no clock, no randomness.** `check` is a pure
function of the committed bytes. `probe` writes only what it observed, and the one wall-clock read is
the bounded wait for a quitting Excel, which affects nothing it writes.

## 9. Related, and deliberately not merged

- **`tools/licence-gate`** — the pattern this tool follows: a committed policy file, a `check` verb, a
  `RealRepositoryTests` that runs it against this repo.
- **`tools/gen-features`** — checks fixture *directory shape* (`REG003`–`REG006`, `REG013`). Workbook
  validity is orthogonal, so it stays here rather than growing a REG code.
- **FS-13 / `Rendlio.Harness.OracleRunner` (RE-12)** — scores **corpus** files against Excel and
  produces baseline PDFs. Corpus intake already guarantees those files open (FS-13 §1.5 step 5). This
  tool is fixture-side only, and the two should share the COM session when the OracleRunner lands.
- **RE-44** — re-verification of the nine `FS-01-open-1-6-7-9.md` probe inputs against a pinned build.
  Extend this driver rather than writing a third one; the driver being lost the first time
  ([that record's §7](../../docs/internal/oracle-probes/FS-01-open-1-6-7-9.md)) is why it is committed
  here the turn it was built.
