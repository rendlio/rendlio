# `tests/Rendlio.Fuzz` — the FS-12 §14 fuzz harness

A console app that feeds attacker-controlled bytes into every reader of a workbook: the ZIP/OPC walk
of FS-12 §3, the readers of its parts behind the hardened XML reader of §4, the image decoders and
FS-02's format-code compiler. It reports anything they let out that the FS does not declare.
SharpFuzz bridges it to AFL++; see `docs/adr/005-sharpfuzz-fuzzing.md` for why that dependency and
what its licence is.

## Command surface

Fixed by `.github/workflows/fuzz-nightly.yml`, which assumed it before this project existed:

| Invocation | What it does |
|---|---|
| `dotnet Rendlio.Fuzz.dll <Target>` | Starts the AFL fork server for `<Target>`; each input arrives on stdin. Run outside `afl-fuzz` it executes exactly once, so a piped file is a valid smoke test. |
| `dotnet Rendlio.Fuzz.dll <Target> <file>` | Runs one input once, outside AFL, and prints what the engine did with it. This is the reproduction command the nightly triage step uses. |
| `dotnet Rendlio.Fuzz.dll --list` | The targets, with the FS-12 §14.1 row each implements. |

Exit codes are the harness's own, not FS-00 §8's: `0` when the input was handled — it completed,
or a guard refused it exactly as specified — and `2` for a usage error. A finding gets no exit
code of its own: the exception escapes unhandled, which is both what AFL reads as `FAULT_CRASH`
and what puts the managed stack trace in the triage log.

## Targets

| Target | FS-12 §14.1 | Drives |
|---|---|---|
| `OoxmlPackage` | `fuzz-zip` | `GuardedPackage.Open` over raw container bytes, then every part inflated and read to completion |
| `PackageParts` | `fuzz-package-parts` | Every reader of the MODEL stage over a container made of the parts the input lists: content types, relationships, core properties, and parts that name each other |
| `WorkbookXml` | `fuzz-xml-workbook` | The same readers over a small workbook whose `xl/workbook.xml` is the input |
| `SheetXml` | `fuzz-xml-sheet` | …whose `xl/worksheets/sheet1.xml` is |
| `StylesXml` | `fuzz-xml-styles` | …whose `xl/styles.xml` is |
| `SharedStrings` | `fuzz-xml-sst` | …whose `xl/sharedStrings.xml` is |
| `ThemeXml` | `fuzz-xml-theme` | …whose `xl/theme/theme1.xml` is |
| `CalcChainXml` | `fuzz-xml-calcchain` | …whose `xl/calcChain.xml` is |
| `DrawingXml` | `fuzz-xml-drawing` | …whose `xl/drawings/drawing1.xml` is |
| `TableXml` | `fuzz-xml-table` | `TableReader.Parse` over `xl/tables/table1.xml` bytes, behind the same guard and the Markup Compatibility filter |
| `PivotTableXml` | `fuzz-xml-pivot-table` | `PivotTableReader.Parse` over `xl/pivotTables/pivotTable1.xml` bytes, likewise |
| `ChartXml` | `fuzz-xml-chart` | `ChartParts.Detect` and `ChartReader.Parse` over `xl/charts/chart1.xml` bytes, both behind the same guard |
| `NumberFormatParser` | `fuzz-numfmt` | `NumberFormatEngine.Compile` and `.Format` over a format code decoded from the input as UTF-16 code units |

No M1 row is `pending`, and no row is `M1S` either — `fuzz-xml-chart` was the one, and it went
`live` with FS-05 §1–§2's model read. The nightly job
still resolves each matrix entry against `--list` and skips a target it cannot find, because that is
what makes it safe to name a row in the matrix before it exists — see the matrix invariant in
`.github/workflows/fuzz-nightly.yml`.

**`NumberFormatParser` is the odd one, in three ways.** Its input is a format code rather than part
bytes, so the byte → string step is code in this harness (`NumberFormatParse.Decode`) and not
something a framework does: it reinterprets byte pairs as UTF-16 code units, little-endian, because
a .NET `string` is a code-unit sequence and a lone surrogate in a format code is input to be
classified rather than a crash. `Encoding.Unicode` would rewrite exactly those inputs to U+FFFD and
put the whole class permanently out of the fuzzer's reach. Second, there is no guard in front of it:
FS-02 answers hostile input by returning — §5 step 6 records a W2101 and substitutes the compiled
`General` program, §4's 255-unit limit is the same shape under W2109 — so a seed's hostility shows up
in `CompiledFormat.Diagnostics`, not in an exception, and `NumberFormatParserTargetTests` is where
each seed is pinned to the code it reaches. Third, and following from that, it is the one target
whose declared-refusal set is **empty**: the set held a single entry while the FS-02 front was
landing one section kind at a time — the engine's staged `NotImplementedException`, matched on its
message so the bare type stayed a finding — and the front's closing work item retired that throw and
the tolerance together. One iteration still drives all five of FS-01 §4.3's value kinds against the
same compiled program, so format-side coverage is not bought one value kind per input.

**The input of a part target is one part, and what is read is a workbook.** `SmallWorkbook` holds one
part for every role, small enough to be written and read a few thousand times a second, and the input
takes the place of one of them. So a style is read with a theme, a cell with a string and a style, and a
chain with a formula, by the same calls a conversion makes (`WorkbookRead`). **`PackageParts` takes the
choice of the parts as well.** Its input is a text, each part after a line `@@ name`:

```
@@ [Content_Types].xml
<Types …/>
@@ xl/workbook.xml
<workbook …/>
```

A container would do no good as an input there: a byte more or less in a ZIP is a damaged ZIP, and the
fuzzer would stay in the walk that `OoxmlPackage` drives.

**A new part with a reader of its own** gets a target, or a place in `SmallWorkbook` when a target already
reads the part that names it, in the change that brings the reader.

## The contract each target holds

Not *"does not throw"* — the guards refuse hostile input **by** throwing, and that refusal is the
specified behaviour (FS-12 §1.4). The contract is *"throws nothing the FS does not declare"*:

| Target | Declared |
|---|---|
| `OoxmlPackage`, `PackageParts`, the seven part targets, `ChartXml`, `SvgTranslate` | `ContainerGuardException` — i.e. `ResourceLimitException` (exit 4) or `InvalidContainerException` (exit 3) |
| `TableXml` and `PivotTableXml` | the same, plus `XmlException` — FS-01 §1.4's W1005, which the guarded reader rethrows unwrapped to keep the parse location, and which `PartReader` turns into the code everywhere else |
| `NumberFormatParser` | **nothing.** FS-02 answers hostile input by returning, so there is no refusal left for the FS to declare and every exception out of `Compile` or `Format` is a finding. The set held FS-02's staged-path `NotImplementedException` until the front landed its last renderer; `Compile` already threw for no input at all |
| `PngDecode`, `BmpDecode`, `GifDecode`, `TiffDecode` | `InvalidDataException`, and nothing else. Each decoder restates every refusal — its own structural rules, the pixel cap and the inflater's — as that one type with the chunk, header, block or tag named, so there is no framework exception left to tolerate beside it |
| `ImageHeader` | **nothing.** `TryRead`'s contract is that it never throws, because FS-12 §11.2 calls it on unvalidated bytes before any decode |

Anything else escapes and is a finding. Note what is deliberately **not** on those lists:
`OperationCanceledException`. The harness passes `CancellationToken.None`, and the §8 deadline
surfaces as `ResourceLimitException(LimitKind.Timeout)`, so a cancellation escaping would mean
something cancelled that had no token to cancel on.

Widening a declared set narrows what the fuzzer can find. Treat it as a review decision.

## The one rule for anyone editing `Program.cs`

**No engine code runs outside `Fuzzer.Run`.**

`sharpfuzz` rewrites the assemblies under test so that every basic block writes a coverage byte
through `SharpFuzz.Common.Trace.SharedMem` — a raw pointer that is null until `Fuzzer.Run` aims it
at AFL's shared map, or, when AFL is absent, at a buffer it allocates itself. Calling into
`Rendlio.Ooxml` before that, even just to read `ResourceLimits.Defaults`, dereferences null.

This was measured, not inferred. An earlier draft resolved the limits registry next to the
argument parsing, which reads better and is wrong: the instrumented build died with

```
Unhandled exception. System.NullReferenceException: Object reference not set to an instance of an object.
   at Rendlio.Ooxml.ResourceLimits.FromProcessEnvironment()
   at Rendlio.Fuzz.Program.Run(String[] args, TextWriter stdout, TextWriter stderr)
```

before reading a byte of input — on **every** invocation, including the triage step's, whose whole
job is to explain some *other* crash.

What makes this easy to get wrong is that nothing you normally run can see it. An uninstrumented
build does not care, and that covers every local `dotnet run` and the whole of
`tests/Rendlio.Fuzz.Tests`. The guard is the `Reproduction smoke test` step in the nightly
workflow, which replays each target's seeds against the instrumented publish in seconds, before
committing to a two-hour fuzz run. Reproduce it locally with the AFL section below (the
`sharpfuzz` calls alone are enough — you do not need `afl-fuzz` installed to hit the bug).

The consequences you will see in the code: the reproduction path also goes through `Fuzzer.Run`,
ignoring the stdin stream it is handed in favour of the file, and the limits are resolved inside
the callback rather than beside the argument parsing.

## Limits

The harness resolves the FS-12 §5 registry with `ResourceLimits.FromProcessEnvironment()` — so it
fuzzes the shipped defaults, and an operator can tighten them with the documented `RENDLIO_MAX_*`
variables without a code change. It is resolved **once per process** (memoised on the first
iteration; the rule above forbids doing it any earlier), so every iteration measures the same
registry and no input's verdict can depend on when in the run it was tried.

A `RENDLIO_MAX_*` that will not parse is a usage error, not a finding: exit 2 with the one-line
message, both when replaying and when running outside AFL.

The defaults are not tuned for throughput. A host that wants more executions per second at the
cost of the large-input paths can shrink them from the outside, e.g.:

```bash
RENDLIO_MAX_FILE_SIZE=8388608 RENDLIO_MAX_ENTRY_UNCOMPRESSED=16777216 \
  afl-fuzz -i spec/fuzz-seeds/OoxmlPackage -o findings ...
```

## Running it

### Reproduce one input — any platform, no AFL

```bash
dotnet publish tests/Rendlio.Fuzz -c Release -o fuzz-bin
dotnet fuzz-bin/Rendlio.Fuzz.dll OoxmlPackage spec/fuzz-seeds/OoxmlPackage/traversal-part-names.xlsx
# OoxmlPackage: refused as declared — InvalidContainerException: W8005: Invalid OPC part name …
```

### Fuzz — Linux, AFL++

Matches what `fuzz-nightly.yml` does, and is the only supported way to fuzz: SharpFuzz's fork
server is POSIX.

```bash
sudo apt-get install -y afl++
sudo sh -c 'echo core > /proc/sys/kernel/core_pattern'
dotnet tool install --global SharpFuzz.CommandLine --version 2.3.0

dotnet publish tests/Rendlio.Fuzz -c Release -o fuzz-bin
for asm in fuzz-bin/Rendlio.*.dll; do
  [ "$asm" = fuzz-bin/Rendlio.Fuzz.dll ] || sharpfuzz "$asm"
done

AFL_SKIP_BIN_CHECK=1 AFL_SKIP_CPUFREQ=1 \
  afl-fuzz -i spec/fuzz-seeds/SheetXml -o findings -m none -t 10000 -- \
  dotnet fuzz-bin/Rendlio.Fuzz.dll SheetXml
```

`sharpfuzz` rewrites the IL of the assemblies **under test** so AFL sees coverage; never
instrument `Rendlio.Fuzz.dll` itself. Skipping the `sharpfuzz` step entirely still runs, but AFL
is then blind and degenerates into random mutation.

`AFL_SKIP_BIN_CHECK=1` is required because the binary AFL launches is `dotnet`, not an
AFL-instrumented native executable.

### Explicit non-target — and the image paths that are not it

**Skia's** image codecs are not fuzzed here (FS-12 §14.3) — they are covered by CVE monitoring
(§15.4) plus §11.2's pre-decode caps. The clause is about whose code it is. **Six** image paths
are this repository's own and all six have targets: `PngDecode` drives `Rendlio.Ir.PngDecoder`,
FS-07 §6's first-party PNG 1.2 decode; `JpegDecode` drives `Rendlio.Ir.JpegDecoder`, §6 row 2's
and §11's; `ImageHeader` drives `Rendlio.Ir.ImageHeader`, the header read FS-12 §11.2's bounds
check calls before anything is decoded; and `BmpDecode`, `GifDecode` and `TiffDecode` drive
FS-01 §2.1's transcode decoders, which are first-party because Skia has no TIFF codec at all,
because the model stage carries no SkiaSharp reference, and because a re-encode through a native
zlib would not be byte-stable across OS and TFM (§2.1 carries the argument).

So: do not add a target that reaches a **SkiaSharp** decode. That rule used to have one live
example — JPEG pixels, Skia's in the PNG back-end and nowhere else — and RE-1249 spent it:
§6 row 2 needed a four-component frame's pixels for the PDF, `Rendlio.Render.Pdf` may not
reference SkiaSharp (FS-07 §1), and §11's PDF-to-PNG agreement wants one decode read twice, so
the decode became first-party and the target followed it. The rule stands with no example left
to name: none of the six reaches Skia code at all, `Rendlio.Ir` has no SkiaSharp reference and,
under FS-07 §1, may not gain one.

## When a crash is found

FS-12 §14.5: filed within 24 hours with its repro input, security impact assessed within 48, fixed
before the next release. Minimise with `afl-tmin`, commit the minimised bytes under
`spec/fuzz-corpus/<Target>/`, and read that directory's README — the replay test there turns the
crash into a permanent regression.

An **open** crash — one that still reproduces — cannot be recorded by committing its bytes, because
that same replay test runs on every PR and would go red. Record it in `spec/fuzz-crashes.json`
instead; that ledger is what the weekly `security-status.json` artifact counts and ages against the
two SLA clocks. The full procedure, including who files and what a filing contains, is
the unpublished fuzzing-ops note.

## Tests

`tests/Rendlio.Fuzz.Tests` runs on every PR, because `fuzz-nightly.yml` runs once a week and
between two runs nothing else would notice this harness rotting. It asserts the
registry ↔ matrix ↔ seed-directory agreement, replays every committed seed and every committed
crash, pins the W-code each hostile seed was chosen to reach, and sweeps fixed truncations and
byte flips of every seed through its target looking for an undeclared escape.

`NumberFormatParser` needs its own suite for the reasons above — its refusals are return values, so
the W-code pinning reads `CompiledFormat.Diagnostics` instead of a `Replay` line, and its decoder is
code here rather than in a framework. `NumberFormatParserTargetTests` covers both, plus a bounded
smoke run of 4 000 deterministic mutations from a fixed state, and the invariant that the corpus
reaches every compile-time diagnostic FS-02 can currently emit.
