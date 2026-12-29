# `oracle-runner` — the FS-13 §2.2 Excel oracle export runner

Drives desktop Excel over COM to produce the ground-truth PDFs every Rendlio Sheets fidelity score is
measured against ([FS-13 §2.2](../../docs/FS/FS-13-corpus-oracle-harness.md)). FS-13 is the contract;
this file is the build contract and the record of the choices it delegates.

```
dotnet run --project tests/Rendlio.Harness.OracleRunner -- plan       # any OS, no Excel
dotnet run --project tests/Rendlio.Harness.OracleRunner -- export     # the rig only
dotnet run --project tests/Rendlio.Harness.OracleRunner -- rig-state  # the rig, no Excel
dotnet run --project tests/Rendlio.Harness.OracleRunner -- battery-export --run <id>
dotnet run --project tests/Rendlio.Harness.OracleRunner -- --help
```

Assembly name is `oracle-runner`.

## 1. Four verbs with very different reach

The split `tools/fixture-verdicts` established between its `check` and `probe` verbs, and the one
[ADR-013](../../docs/adr/013-excel-com-interop.md) requires of any project carrying the COM path — only
`export` needs Excel:

| Verb | Needs | Effect |
|---|---|---|
| `plan` | nothing | Which corpus files lack an oracle under the pinned build, and where each would be written. Never starts Excel. |
| `export` | Windows, a licensed Excel, an interactive desktop session (§2.1) | Exports them, writes `<id>.pdf` and `<id>.oracle.json` into `oracle/<build>-<channelCode>/`. |
| `rig-state` | Windows | Prints this machine's name, font directory and the two hashes every `oracle.json` carries — the values `docs/ops/oracle-rig.md` §1 registers. No Excel, no repo, no pinned build. |
| `battery-export` | Windows, a licensed Excel, an interactive desktop session, **and the registered confidential machine** | Exports the `ParseOk` handles of one FS-13 §1.8 battery run into `<store>/battery/<runId>/oracle/`, and writes `export.json` beside them. Prints the queue anywhere. |

`plan` and `export` take `--build <b>` (the `<build>-<channelCode>` of §2.3, defaulting to the
config pin), `--corpus <dir>` and `--repo-root <dir>`. `rig-state` takes none and says so if given
one: it reads this machine, not a corpus, and accepting an option it then ignored would answer an
operator who thinks they scoped the reading. `battery-export` takes `--run <id>` and `--repo-root`,
and refuses `--build` and `--corpus` for the same reason: FS-13 §1.8's population is neither a corpus
nor a tier, and its run id is not a build. `--help` anywhere on the line prints the grammar and exits
0.

**`battery-export` is the second verb that drives Excel, and it is fenced twice.** It is the export
half of FS-13 §1.8, which opens a screened slice of a web-crawled population on the rig — a change
to §2.1's isolation bullet, amended there and dated. Two of §2.1's three conditions are enforced
here, before Excel is started: a handle is queued only if its ledger row says the file is macro-free
by container inspection and `ParseOk` under FS-12 §5's default limits. Both are *counted* and named
in the verdict rather than dropped, so the line an operator reads adds up to the ledger's length —
and a row withheld by the class is a ledger `harness battery --plan` did not write, which the verdict
says in those words. The third is §2.2's pinned
`AutomationSecurity = ForceDisable`, which every export on this runner already carries. The loop is
`ExportRun.Execute` unchanged (§4), so §2.2 rule 1's budget, retry and HRN001 are the same rules
over a different queue; what the verb adds is `export.json` and an **HRN021** per handle Excel
declined. A handle the run got no answer about — the one a stopped run stopped at, and every one
behind it — is neither: it is `not-attempted` in the document, it gets no HRN021, and the
document's `abandoned` member says why the run stopped — which is what `harness battery
--aggregate` refuses to publish counts over. Off the rig it prints the queue it would export and
exits `2` — `plan`'s dry print exists
because planning is a pure function of committed inputs, and exporting is not, so a dry run that
exited `0` would be indistinguishable from one that exported.

Exit codes are the harness's (FS-13 §4.2) and **not** the engine's of FS-10 §4: `0` pass, `1` gate
failure, `2` infrastructure error. An HRN001, a refused confidential entry (HRN008, §6) and an entry
with no one workbook (HRN005, §6b) are each a `1`. A missing corpus, an unloadable config, an
unpinned build and an Excel that will not start are all `2` — nothing was exported and nothing was
judged. For `battery-export`: a handle Excel declined is a `1` (HRN021 beside its HRN001), and a
machine that is not the registered confidential store, a run id with no ledger under it and a
non-Windows host are each a `2`. **A run the rig did not survive is a `2` on either verb**, and
that is the one code this side did not have before RE-1487: `refused > 0` is a `1` on a healthy
run with one declined file, so a run that died had no exit code of its own to be told apart by.

## 2. Where the line between this project and the harness runs

**This project is the Excel edge and nothing else.** Everything about what a baseline *is* — §2.3's
`<build>-<channelCode>` tree, the `oracle.json` record and its two hashes, the backlog, the HRN
table, the config pins, the corpus scanner — lives in `tests/Rendlio.Harness.Cli`, which is
format-agnostic and family-shared, and is read from there. The dependency runs one way and is stated
on both ends: that project's csproj records that it takes no compile-time dependency on this one,
ever. A second spelling of `<build>-<channelCode>` would be a rig writing into a directory the scorer
does not look in, with no error anywhere.

Inside this project the line runs again, at `IOracleRig`:

- **On this side** — the retry state machine (`ExportRun`), the pinned settings and their ordinals
  (`PinnedExportSettings`), the build cross-check (`ExcelBuildIdentity`), the plan
  (`ExportPlan`) — is ordinary code, tested against a fake on either operating system.
- **On the far side** — `ExcelOracleRig` — is late-bound COM against a licensed Excel. CI cannot run
  it and neither can a development worktree. `WindowsMachineState` sits beside it: also Windows-only,
  but no Excel, which is why `rig-state` can be a verb at all.

The line is drawn as far out as it will go, so that the only thing which has to wait for the rig is
"does Excel print this workbook", which no amount of structure could have answered anyway.

## 3. Why it builds on Linux, and why it is in `rendlio.sln`

ADR-013: Excel is reached by **late-bound IDispatch** — `Type.GetTypeFromProgID` plus
`Type.InvokeMember` — with no `Microsoft.Office.Interop.*` reference of any kind.
`spec/dependency-policy.json` bans that pattern outright, so adding one is `DEP006` in seconds,
before the build. Nothing in the compile needs Windows: the COM edge is one
`[SupportedOSPlatform("windows")]` class, and `plan` runs on a machine that has never had Office
installed. `dotnet build rendlio.sln` and `pwsh -File tools/linux-gate/linux-gate.ps1 engine` both
cover this project, and its suite has a row in `spec/test-assemblies.json`.

The project takes **no `PackageReference` of its own**. Its resolved graph is whatever
`Rendlio.Harness.Cli` carries and nothing else — `YamlDotNet` for the `meta.yaml` sidecars, and,
since RE-1047 lifted the FS-13 §3 pipeline into `tests/Rendlio.Harness.Pipeline`, the pdfium
rasteriser chain that library references. The second is transitive twice over and this project
binds nothing from it, but it is not invisible: `spec/dependency-policy.json` names this directory
in the `projects` list of all six chain ids, because a `projects-only` package resolving in a
project outside that list is a DEP008 failure whether or not any code here reaches it. What keeps
that harmless is the same property as everywhere else in the closure — `IsPackable=false`, so the
duties in `docs/adr/012-pdfium-rasteriser-licence-chain.md` stay duties of a redistribution that
never happens.

What late binding costs is recorded in ADR-013 and is why `PinnedExportSettings` exists: IDispatch
has no named arguments, so `Workbooks.Open`'s fifteen parameters and `ExportAsFixedFormat`'s nine are
passed by ordinal with `Type.Missing` in the gaps, and a miscounted slot is a silent wrong argument
rather than a red build. Holding the values and the ordinals as data lets `PinnedExportSettingsTests`
assert FS-13 §2.2's "these exact values, never varied" without a licensed Excel anywhere near it.

## 4. FS-13 §2.2 rule 1, clause by clause

> One workbook at a time per VM; 300 s timeout per file; on timeout kill `EXCEL.EXE`, retry once,
> then record HRN001 and continue.

| Clause | Where | Held by |
|---|---|---|
| one workbook at a time | `ExportRun.Execute` iterates the queue | `One_workbook_at_a_time_in_corpus_order` |
| 300 s per file | `PinnedExportSettings.Timeout` | `The_pinned_timeout_is_the_three_hundred_seconds_the_FS_states` |
| on timeout, kill and retry **once** | `ExportRun.ExportOne` | `A_timeout_restarts_excel_and_retries_exactly_once` |
| then HRN001 | second timeout, or a COM failure that is Excel answering | `A_second_timeout_records_HRN001_and_kills_the_host_again` |
| and **continue** | the loop does not stop | `A_failed_file_does_not_stop_the_run` |
| a dead instance is rebuilt and retried | `RigLoss` decides, `ExportRun.ExportOne` acts | `A_dead_rig_is_rebuilt_and_the_file_is_given_one_more_attempt` |
| a rig that cannot answer ends the run | `ExportRunResult.Abandoned` | `Two_deaths_on_one_file_end_the_run_and_charge_nothing_for_it` |

Two readings this section fixes, because the FS states them by implication rather than in terms:

- **A refusal is not retried, and a dead Excel is not a refusal.** The retry is attached to a
  *timeout*, and HRN001's own "When" column reads "throws **or times out twice**". A workbook
  Excel refuses to open refuses identically the second time; retrying would spend another 300 s
  per file across a corpus to learn nothing. But an arbitrary COM failure used to land in that
  same arm, and so did "the server is gone" — so the first death made every later file throw
  `RPC_S_SERVER_UNAVAILABLE` and be recorded as declined. §2.2's amendment of 2026-12-09
  (RE-1487) splits them on the HRESULT, in `RigLoss`: a death rebuilds the rig and costs the file
  one more attempt, and what the *second* attempt says is what is recorded. A death on the fresh
  instance — after a death or after a hang — or a rig that will not restart ends the run —
  `ExportRunResult.Abandoned`, exit `2`, and the handle it stopped at and every one behind it
  counted as nothing at all.
- **An export that wrote no file is a failure, not a baseline.** Excel can return without throwing
  and without having written anything. Recording it as an export would produce a sidecar whose
  `sha256OfPdf` is the hash of a file that is not there, and a backlog that reports the id as done
  forever. The destination is also cleared before each attempt, so a partial file from an export
  that died mid-write cannot be hashed as a whole one.

## 4a. What Excel is told about a workbook, and what stays beside one it declines (rules 4 to 6)

`ExportConditions.cs` reads the workbook before Excel does. A cell that calls `TODAY`, `NOW` or a random
number keeps its stored value, and Excel is kept from striking it through (`HeldCalculation.cs`); a sheet
that names no paper gets Letter instead of the default printer's.
A workbook Excel declines leaves `<id>.refused.txt` with Excel's reason and is not asked for again under
that build until the note is deleted. A time-out or a file that cannot be written leaves none. An export Excel gave no page count per sheet for is named on
stderr.

`export --minutes <n>` takes no further file after n minutes; the next run goes on. `export --build <b>`
with a build that is not pinned fills that build's own tree and says that nothing is scored against it yet
(§2.4 step 2).

## 5. The build cross-check (§2.2 rule 3)

> `excelBuild` is read from `excel.Build` cross-checked against registry
> `ProductReleaseIds`/`VersionToReport`.

The two readings are not the same shape. `Application.Version` + `Application.Build` give three
components — `tools/fixture-verdicts` joins them and documents the result as "e.g. `16.0.20326`" —
while Click-to-Run's `VersionToReport` carries four. So **agreement is a component-wise prefix**, and
the registry value is what a sidecar records, because it is the one §2.3 can key a tree on. Requiring
equality would refuse every real rig; ignoring the COM pair would leave the registry value
unchecked, which is the whole of what rule 3 asks for. The comparison is component-wise rather than
`StartsWith`, because as text `16.0.2` is a prefix of `16.0.20228.20190` and those are builds from
different servicing branches.

`ProductReleaseIds` is required to be present and is named in the disagreement message: it is what
says the configuration key being read belongs to an installed Office rather than to an uninstall's
leftovers.

**The channel is not derived from any of this.** FS-13 OPEN-2 has not chosen one, and §2.1 registers
it by hand in `docs/ops/oracle-rig.md`, whence §2.3 copies it into `spec/harness-config.yaml`.
Reading a channel out of a Click-to-Run key would be inventing a derivation the FS does not state,
for a value the FS says is registered.

A build that disagrees with the pin is **HRN003** and the run stops before a workbook is opened.

**And a pin nobody reviewed stops the runner too, for free.** This tool reads
`spec/harness-config.yaml` through `Rendlio.Harness.Cli`'s own reader, which since RE-646 resolves
`oracle.reviewRef` against `docs/ops/rebaseline-log.md` (FS-13 §2.4 step 5). So a build pinned
without its review entry — the half-done edit a re-baseline invites — refuses `plan` and `export`
with exit `2` naming the key, exactly as it refuses every `harness` verb. Nothing here had to be
written for that; it is what one reader for one configuration buys.

## 6. Confidential entries outside the registered store are refused, not exported

FS-13 §1.2 places the public `oracle/` tree in blob container `corpus-public`; §1.6 says any harness
invocation that would copy a `CNF-` file outside the confidential paths aborts with **HRN008**.
Composed, those settle what this runner must do with an entry that is not in FS-13 §1.6's registered
store: it is never queued, by `plan` or by `export`, and takes HRN008 against the entry. Queuing one
would be an instruction to write real Excel output derived from a permissioned user file into the
public container.

**Confidential is decided by the tier OR the id, and now also by which root the entry came from.**
§1.6's sentence and HRN008's template are both about the *file*, so the case that matters is a `CNF-`
id misfiled under `public/`: keyed on the directory alone — or matched in one case only — it is
queued, exported, and its PDF written into the public container. `harness
validate` reports the same entry as a rule-1 breach — but `oracle-export` documents that it does not
validate, and `docs/ops/oracle-rig.md` §7.2 runs `plan` then `export` on the rig with no `validate`
in front of either. A refusal that depends on a different verb having been run first is not a
refusal. The mirror case (a `PUB-` id under `confidential/`) stays refused too.

**Where an entry the registered store holds goes, since 2026-11-28 (RE-1274).** `OPEN-16` is decided:
a confidential file's oracle lives at `<store>/oracle/<build>-<channelCode>/`, keyed exactly like the
public tree, so a `CNF-` entry in the store is queued and exported into it. Nothing else moved. This
runner reads `spec/harness-config.yaml`'s `confidentialRunner` block, compares this machine's name to
it once while building the plan, and prints one line on stderr in confidential mode naming the store.
A `confidential/` directory inside a git checkout is **not** the store on any machine — a checkout is
removed, and §1.6's KILL clause needs one known location — so an entry there is still HRN008,
including on the registered machine. The refusal is still the only behaviour that cannot cause the
incident; it was never a claim that confidential files should go unscored, and since RE-1274 they are
not.

## 6a. The two machine hashes, and who computes them

Every sidecar carries `fontListHash` and `resolvedPaletteHash`, and `docs/ops/oracle-rig.md` §1
registers both for the machine so the two can be compared (§7.2 step 4). That comparison is only
worth making if both sides come from the same code, which is what `rig-state` is for: it and the
export path call one reader, `WindowsMachineState.Read`.

| | Form defined in | Read from |
|---|---|---|
| `fontListHash` | `tools/font-profiles/FontListHash.cs` — one line per FILE, `family` TAB `file` TAB `sha256` | the machine's font directory (`Environment.SpecialFolder.Fonts`) |
| `resolvedPaletteHash` | `tests/Rendlio.Harness.Cli/OracleHashes.cs` — `name=RRGGBB` for FS-01 §6.7.2's 14 pinned `sysClr` names | `HKCU\Control Panel\Colors` |

**The font-list form is not this project's and not the harness's** — `OracleHashes.FontList`
delegates to `tools/font-profiles` and does nothing else. That project owns FS-13 §2.5 and its own
helper says why: "One helper, so the rig runner and the profile machinery cannot compute it two
ways." The two were briefly written twice, over family names on one side and files on the other,
agreeing on no machine that holds more than one file per family; that is every machine, and the
disagreement would have read as the drift the hash exists to detect.

It reads the font **directory**, not `HKLM\…\Fonts`, whose value names are per-face display names
(`Calibri Bold Italic (TrueType)`) that no other reader reproduces. Only the machine-wide directory:
FS-13 §2.1 requires a dedicated run profile with nothing else installed in it, and naming one
directory keeps the reading identical to `font-profiles hash-list --dir`, which takes exactly one.

## 6b. An entry without exactly one workbook is refused too

FS-13 §1.2 gives an entry one workbook under one of two names — `workbook.xlsx`, or `workbook.xlsm`
when it is macro-enabled (§2.2 rule 2). **Neither present, or both present, is HRN005**, and §1.2
says why for the second: the sidecar records one `sha256` and one `sizeClass`, so with two candidate
files neither field says which bytes it describes, and "a run that picked one would score a file
nobody chose". §1.3 and OPEN-9 give an excluded entry a failing run.

So the entry is not queued, by `plan` or by `export`, and takes HRN005 against it. The state to keep
in view is **both** present, because there the obvious fallback — resolve to §1.2's `.xlsx`
spelling — finds a file that *exists*: Excel opens it, `ExportRun.Record` writes `<id>.pdf` and an
`<id>.oracle.json` carrying that file's hash, and the run says nothing. The neither-present state is
refused for a smaller reason: queued, it is an export against a path that is not there, so the plan's
count claims work that cannot happen and the failure arrives only after Excel has been started for
it.

`harness validate` reports both states as a rule-2 breach, and that is not an answer here for the
reason §6 already gives: `oracle-export` documents that it does not validate, and
`docs/ops/oracle-rig.md` §7.2 runs `plan` then `export` on the rig with no `validate` in front of
either.

## 7. Process hygiene

An Excel left holding a workbook handle blocks the next run and, in a git worktree, blocks the
worktree being removed. The three conditions `tools/fixture-verdicts` established are kept verbatim:
the session asks Excel which process it is (`Application.Hwnd` is the automation instance's own
top-level window and exists with `Visible = false`), that PID must not have been running before this
session created it, and at the kill site the process must still call itself `EXCEL` — Windows may
reissue a PID the moment `Quit()` succeeds. An Excel that will not name its own window is left alone:
leaking one hidden Excel is an annoyance, killing somebody's open spreadsheet is not.

**One STA apartment owns the Excel object for its whole life** — `ComApartment`. Excel's automation
objects are apartment-threaded, and creating one on an MTA thread to call it from somewhere else
works only through cross-apartment marshalling, whose correctness rests on a message pump no console
app runs deliberately. Excel under automation is exactly where that surfaces as intermittent
`RPC_E_*` failures rather than as a clean error, so every call — the create, the settings, the build
read, the export and the quit — is made from that one thread. The cost is one thread.

The per-file timeout is that apartment's bounded wait rather than a cancellation token, because a
hung COM call does not observe cancellation; that is what makes it a hang. When the wait expires the
apartment is *abandoned* rather than aborted — .NET has no thread abort, and one would not reach a
call blocked in another process — and killing the server is what actually releases it. The abandoned
apartment refuses further work, so a hung call can never interleave with the fresh one's, and its
thread is a background thread that dies with the process. That is why `IOracleRig.Restart` exists
rather than the caller simply disposing and reconstructing.

**A hung Excel is killed, never asked.** `Restart` goes straight to the process: the instance it is
replacing is by definition one that did not answer, so `Application.Quit` would be another call into
the same stuck server — and it would hang the caller too. Only `Dispose`, the ordinary end of a run,
quits gracefully first, and even that is on a 15-second budget.

## 8. Testing, and the one thing that cannot be tested

`tests/Rendlio.Harness.OracleRunner.Tests` drives `Program.Run` in-process with a fake rig — and, for
`rig-state`, a fake machine reader — so everything in §4, §5, §6 and §6a above is exercised on
Windows and on Linux alike. One test reads the committed repo and asserts what an operator meets
today. Until 2026-11-27 that was "pins no oracle build", because FS-13 §2.1's rig was not
registered. It is registered now and `spec/harness-config.yaml` pins `16.0.20326.20144-CC`, so
`plan` gets past the pin and stops at the corpus, which is fetched rather than committed (FS-13
§1.1). Reaching that message is the stronger assertion: it means the config loaded and the build
parsed into a `<build>-<channelCode>` this could name a tree with.

One test returns early on Windows, deliberately: the `factory is null && !OperatingSystem.IsWindows()`
refusal in `Export` fires only where that is false, so the Linux leg covers it. Running the real path
on Windows would start a licensed Excel as a side effect of asserting a Linux-only branch — measured
on the operator's box, that takes 5 s and leaves a COM server to be reaped, on every developer
machine that has Office.

**The first export was produced on 2026-11-27 (RE-1143).** Until then `ExcelOracleRig` was
code-complete and had never met a licensed Excel. The rig is the operator's own Windows machine
(§2.1), which CI does not have and no development worktree does either, so nothing in this
repository's automated lanes exercises the real path — that part is unchanged, and it is why the
fake rig above exists. What changed is that the path has now been walked by hand:
`docs/ops/oracle-rig.md` §7.3 records the commissioning smoke — one workbook, one page, Excel
started over COM and reaped — and §6.1 records the nine-probe re-run that followed it through
this runner.

## 9. Definition of done for a change here

Per `CONTRIBUTING.md`, with FS-13's two adaptations: the PR names its `H-*` id (FS-13 contributes no `F-*`
ids, so there is no `spec/features.yaml` entry), and "report coverage" means HRN-table coverage —
every diagnostic comes from `Rendlio.Harness.Cli.Hrn`, whose table is asserted against FS-13's own by
`tests/Rendlio.Harness.Cli.Tests/HrnTableTests.cs`. A change to the COM edge additionally goes
through `docs/ops/oracle-rig.md` §7: it is the only procedure that can find a fault in it.
