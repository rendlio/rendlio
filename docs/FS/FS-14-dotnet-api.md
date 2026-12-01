# FS-14 — .NET API (`Rendlio.Sheets` NuGet package)

> **§2 and §3 are SUPERSEDED by A2.20 (2026-10-17), pending a dedicated redesign work item.** The facade class `Rendlio` in the bare `Rendlio` namespace, and the packaging of loose engine assemblies, both contradict two decisions taken after this module was written: the bare `Rendlio` namespace stays empty forever (FS-00 §2), and every public type in the product package must live under `Rendlio.Sheets.*` with the product in the entry type's simple name (`SheetsConverter`). The redesign — internalized spine, `Rendlio.Sheets.*` public surface, `SheetsConverter` entry type, and a pack-time CI public-namespace check — is its own work item; **this module is not redesigned here.** Read §2/§3 as the historical design, and the paragraph above as the constraint any redesign must satisfy. Package ids, product strings and the licence filename throughout this module are current; the type and namespace shape is not.

Purpose: This module specifies the public .NET API of the `Rendlio.Sheets` NuGet library shipped at M4. It defines the complete public surface, options records mirroring the CLI flags, the exception policy, threading and lifetime contracts, and the packaging/versioning rules so that a contributor can implement the library and its CI gates without further design input.

The library wraps the same engine pipeline the CLI uses (Rendlio.Ooxml → Rendlio.Model → Rendlio.Layout → Rendlio.Ir → Rendlio.Render.Pdf / Rendlio.Render.Png, with Rendlio.Report). FS-14 adds no rendering behaviour; it only exposes it.

## Scope

| Milestone | In scope | Out of scope |
|---|---|---|
| M2 | `Rendlio.Sheets.Tool` dotnet global tool package (thin wrapper over Rendlio.Cli; no library API) | Any public library surface |
| M4 | `Rendlio.Sheets` package v1 public API: `Rendlio.Convert`, `RendlioWorkbook`, options records, `RenderResult`, `CompatReport` object model, exceptions; TFMs net8.0/net10.0; NativeAOT + trimming compatibility; PublicAPI analyzer baseline | Async method surface; DI integration packages; per-page streaming PDF emission; workbook mutation APIs |
| M5 | Sidecar HTTP service consumes this API unchanged; performance targets apply through it | New public surface (additive only if required by sidecar) |
| OUT | — | Formula editing, workbook authoring, UI components, plugin/extension points into the render pipeline |

## 1. Design principles

1. **Idiomatic .NET, zero framework lock-in.** No dependency-injection container, no `IServiceCollection` extensions, no logging abstraction dependency. Plain constructors and static factories. Consumers wire it however they like.
2. **Synchronous core.** Conversion is CPU-bound; there is no I/O worth `async` inside the engine. All public methods are synchronous and accept a trailing optional `CancellationToken`. No `*Async` methods in v1. Callers who want a task wrap calls in `Task.Run`. This is stated in the package README verbatim.
3. **Stateless, thread-safe entry points.** `Rendlio.Convert` and the static `Load` factories are thread-safe and share no mutable static state. A `RendlioWorkbook` handle is safe for concurrent renders (see §5).
4. **Options are records with `init` properties only.** Never positional records (adding a positional parameter is a binary break). Every options record has a parameterless constructor and only `init` accessors, so adding a property later is a non-breaking minor change.
5. **Unsupported content never throws.** Fidelity gaps are reported via the compat report and `RenderResult.Status`, exactly as the CLI reports them via exit codes 1/2. Exceptions are reserved for invalid input, resource limits, cancellation, and engine defects (§6).
6. **CLI parity.** Every option field maps 1:1 to a CLI flag (tables in §4) and produces byte-identical output to the equivalent CLI invocation, including `--deterministic` output and the compat report JSON.

## 2. Assembly and namespace layout

- Package `Rendlio` contains one facade assembly `Rendlio.dll` (namespace `Rendlio`) plus the engine assemblies (Rendlio.Ooxml, Rendlio.Model, Rendlio.NumberFormats, Rendlio.Layout, Rendlio.Ir, Rendlio.Text, Rendlio.Charts, Rendlio.Render.Pdf, Rendlio.Render.Png, Rendlio.Report, Rendlio.Recalc). Engine assemblies expose no public types; everything public lives in `Rendlio.dll`.
- Runtime dependencies: SkiaSharp, HarfBuzzSharp, PdfSharp 6.2 (all MIT, per the dependency licence policy). No other runtime dependencies.
- Native asset RIDs shipped transitively at M4: `win-x64`, `linux-x64`, `linux-musl-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`. `win-arm64` is OPEN-4.
- The convenience static class is named `Rendlio` inside namespace `Rendlio`, so consumer code reads `Rendlio.Convert(...)` after `using Rendlio;`. Analyzer CA1724 (type name matches namespace) is suppressed once, at the type, with a justification comment; this is a deliberate UX decision, not an accident.

## 3. Public surface (C# sketch)

```csharp
namespace Rendlio;

/// <summary>One-call conversion convenience. Thread-safe and stateless.</summary>
public static class Rendlio
{
    // Output format comes from options.Format (OutputFormat, default Pdf) —
    // NEVER inferred from the outputPath extension (CLI parity: FS-10 §2,
    // "extension does not infer format; --format does").
    // Format = Png writes pages as {dir}/{name}-{page}.png, 1-based.
    public static RenderResult Convert(
        string inputPath, string outputPath,
        ConvertOptions? options = null,
        CancellationToken cancellationToken = default);
}

public sealed class RendlioWorkbook : IDisposable
{
    public static RendlioWorkbook Load(string path, LoadOptions? options = null,
        CancellationToken cancellationToken = default);
    public static RendlioWorkbook Load(Stream stream, LoadOptions? options = null,
        CancellationToken cancellationToken = default);

    public RenderResult RenderPdf(Stream output, PdfRenderOptions? options = null,
        CancellationToken cancellationToken = default);

    // pageStreamFactory is called with 1-based page numbers, strictly ascending,
    // once per page. Engine writes one complete PNG per stream, flushes, never disposes.
    public RenderResult RenderPng(Func<int, Stream> pageStreamFactory,
        PngRenderOptions? options = null, CancellationToken cancellationToken = default);

    // Parse + layout + feature detection, no raster/PDF emission.
    public CompatReport Diagnose(DiagnoseOptions? options = null,
        CancellationToken cancellationToken = default);

    public IReadOnlyList<SheetInfo> Sheets { get; }
    public void Dispose();
}

public sealed record SheetInfo
{
    public required string Name { get; init; }
    public required int Index { get; init; }      // 0-based workbook order
    public required bool Hidden { get; init; }    // hidden or veryHidden
}

public enum OutputFormat { Pdf = 0, PdfA = 1, Png = 2 }  // = CLI --format pdf|pdfa|png (FS-10)

public enum RecalcMode { Off = 0, StrictV1 = 1 }  // StrictV1 = CLI --recalculate strict-v1; M4, all-or-nothing per URS

public enum RendlioStatus { Success, Warnings, UnsupportedContent, InvalidInput, ResourceLimit, Error }

public sealed record RenderResult
{
    public required CompatReport Report { get; init; }
    public required int PageCount { get; init; }
    public RendlioStatus Status => Report.Result.Status;
    public int ExitCodeEquivalent => Report.Result.ExitCode; // 0..5 per shared contract
}
```

`CompatReport` is a strongly-typed, immutable object model that mirrors the FS-09 schema field-for-field (`Result`, `Pages`, `Sheets`, `Features`, `Fonts`, `Formulas`, `Warnings`, `Timings`, `Input`, `Engine`, `Options`). It exposes `string ToJson()` and `void WriteJson(Stream)` which serialize via the source-generated `RendlioJsonContext` (System.Text.Json source generation; AOT-safe, reflection-free) and produce JSON that validates against `https://rendlio.com/schemas/compat-report/v1.json` with the same canonical property order as the CLI's `--report` output.

## 4. Options records — field by field

All records: non-positional, parameterless constructor, `init`-only properties. Invalid option values throw `ArgumentOutOfRangeException`/`ArgumentException` synchronously at the call site, before any parsing starts.

### 4.1 LoadOptions

| Field | Type | Default | CLI flag | Meaning |
|---|---|---|---|---|
| `Culture` | `string?` | `null` (= `en-US`) | `--culture <bcp47>` | Culture for locale-dependent number/date format tokens (FS-02). Must be a valid BCP-47 tag; invalid → `ArgumentException`. |
| `FontsDir` | `string?` | `null` | `--fonts-dir <path>` | Extra font directory, searched before system fonts (FS-06 resolution order). |
| `UseSystemFonts` | `bool` | **`false`** (= FS-10 default: off for determinism, FS-06) | `--use-system-fonts` | When true, adds OS fonts to resolution; when false (default), only bundled fonts + `FontsDir` are used. |
| `Recalculate` | `RecalcMode` | `Off` | `--recalculate off\|strict-v1` | `Off` = cached-value rendering; CF expressions evaluated through the external engine when available (FS-11 §2.7 — no cell value is recalculated, and a rule the engine cannot evaluate is refused per rule, never the conversion). `StrictV1` (M4) = all-or-nothing recalculation via Rendlio.Recalc (FS-11 `strict-v1`). |
| `ReferenceDate` | `DateOnly?` | `null` | `--reference-date <yyyy-mm-dd>` | When set: the value volatile date functions take — TODAY() = this date, NOW() = this date at 00:00:00 — **in every evaluating mode**: `StrictV1` recalculation (FS-11 §3.5) and the CF/defined-name expressions `Off` mode evaluates (FS-11 §2.7 (d)), expressed as the workbook's date serial under its own date system. Also anchors timePeriod CF (FS-04 §5.7) and the header/footer field codes `&D`/`&T` (`&T` renders 00:00:00). When null: the date is resolved without it, by the rest of FS-04 §5.7's precedence — 2000-01-01 under `Deterministic`, else the conversion-time UTC date — and the evaluating modes bind to whichever of the three branches applies (FS-11 §2.7 (d)). Setting this property and `Deterministic` together leaves `&D` on its own pin, which is FS-04 Open 22 and is not settled by this row. **This row is normative for what a set date means to the clock, and FS-11 agrees with it.** FS-11 §3.4 used to exclude `NOW`/`TODAY` from strict-v1 by design, which contradicted this sentence; the conflict was closed in both modules in one change (FS-00 §15 rule 3) and this reading was the one kept — see FS-11 §3.4's amendment paragraph for the argument. |
| `Timeout` | `TimeSpan?` | `null` (no timeout) | `--timeout <seconds>` | Wall-clock budget per operation (`Load`, each `Render*`, `Diagnose`). Exceeded → `ResourceLimitException(Reason=Timeout)`. |
| `MaxMemoryMb` | `int?` | `null` (no cap) | `--max-memory <mb>` | Engine-tracked allocation cap (managed + native, per FS-01 accounting). Exceeded → `ResourceLimitException(Reason=Memory)`. |

`Timeout` and `MaxMemoryMb` apply to every operation performed on the resulting handle; they are engine guardrails, not per-call knobs.

### 4.2 PdfRenderOptions

| Field | Type | Default | CLI flag | Meaning |
|---|---|---|---|---|
| `PdfA` | `bool` | `false` | `--format pdfa` (there is no `--pdfa` flag — FS-10) | Emit PDF/A-2b instead of PDF 1.7 (FS-07 rules; fonts always embedded, sRGB output intent). |
| `Deterministic` | `bool` | `false` | `--deterministic` | Fixed CreationDate/ModDate 2000-01-01T00:00:00Z; document ID = SHA-256(input bytes + canonicalized options), per shared contract. |

### 4.3 PngRenderOptions

| Field | Type | Default | CLI flag | Meaning |
|---|---|---|---|---|
| `Dpi` | `int` | `150` (= FS-10) | `--dpi <n>` | Raster resolution. Valid range 96–600 inclusive (= FS-10); outside → `ArgumentOutOfRangeException`. PNG output is deterministic by construction (no timestamps embedded), so there is no `Deterministic` flag here. |

### 4.4 DiagnoseOptions

Empty record at M4 (`public sealed record DiagnoseOptions;`). Exists so fields can be added without a signature break.

### 4.5 ConvertOptions

Flat union used by the one-call convenience; every field has the same type, default, and semantics as above: `Culture`, `FontsDir`, `UseSystemFonts`, `Recalculate`, `ReferenceDate`, `Timeout`, `MaxMemoryMb`, `Deterministic`, `Dpi` — plus `Format` (`OutputFormat`, default `Pdf`, = CLI `--format pdf|pdfa|png`), which replaces `PdfRenderOptions.PdfA` here and is the ONLY thing that selects the output format (`Convert` never infers from the `outputPath` extension — FS-10 parity). `Deterministic` is ignored when `Format == Png`; `Dpi` is ignored unless `Format == Png` (documented in XML docs, no warning emitted).

## 5. Behavioural contracts

1. **Load(Stream)**: requires `CanRead == true`; seekability is not required — the engine buffers the stream fully into a private array before OPC parsing (hostile-file limits from FS-01 apply during buffering). The caller retains ownership and may dispose the stream as soon as `Load` returns.
2. **Load(string path)**: file opened with `FileShare.Read`, read fully, closed before return.
3. **RenderPdf output stream**: must be writable; engine composes the PDF in memory and writes it in one sequential pass; it never seeks, never closes, never disposes the caller's stream.
4. **Layout caching**: the first `RenderPdf`/`RenderPng`/`Diagnose` call on a handle computes layout + IR once under a private lock (double-checked); subsequent calls reuse it. Options that affect layout (`Culture`, fonts, `Recalculate`, `ReferenceDate`) are fixed at `Load` time — that is why they live on `LoadOptions`, not on render options.
5. **Thread safety**: all public members of `RendlioWorkbook` may be called concurrently from multiple threads. `Dispose` is not safe concurrently with in-flight calls; calls after `Dispose` throw `ObjectDisposedException`.
6. **Cancellation**: the engine polls the token at least once per 100 ms of CPU work (parse, layout, render checkpoints). Cancellation throws `OperationCanceledException`; the handle remains usable; any partially written output stream content is unspecified but the engine never writes after throwing.
7. **Timeout vs cancellation**: timeout expiry throws `ResourceLimitException(Reason=Timeout)` (mirrors CLI exit 4), never `OperationCanceledException` — so callers can distinguish their own cancellation from engine limits.
8. **Determinism**: two calls with byte-identical input and value-identical options produce byte-identical PDF (when `Deterministic = true`), byte-identical PNGs, and value-identical reports except `timings`.

## 6. Exceptions policy

```csharp
public class RendlioException : Exception          // base; also wraps engine defects (exit 5 analogue)
public sealed class InvalidInputException : RendlioException   // CLI exit 3: not a ZIP/OOXML, corrupt part, schema violation
public sealed class ResourceLimitException : RendlioException  // CLI exit 4
{
    public ResourceLimitReason Reason { get; }
}
public enum ResourceLimitReason { Timeout, Memory, UncompressedSize, PartCount, PageCount, ImagePixels }
```

Rules:

1. Unsupported content (features with status `unsupported`/`approximated`/`skipped`) NEVER throws. It surfaces as `RenderResult.Status` = `Warnings` or `UnsupportedContent` plus report entries.
2. A licence is never read or required; no operation throws for the lack of one.
3. Any exception escaping the engine that is not one of the above (and not `OperationCanceledException`/argument exceptions) is a defect; the facade catches unknown exceptions at the API boundary and rethrows them wrapped in `RendlioException` with the original as `InnerException` and message "internal error — please report" plus the input SHA-256.

## 7. Versioning and breaking-change policy

1. SemVer 2.0.0. Breaking public-API changes only in a new major version; additive changes in minors; behaviour-only fixes in patches.
2. `Microsoft.CodeAnalysis.PublicApiAnalyzers` enforced in CI: `PublicAPI.Shipped.txt` (baseline, committed at each release) and `PublicAPI.Unshipped.txt` in the `Rendlio` facade project. Any surface diff not reflected in these files fails the build.
3. Options records: adding an `init` property = minor; removing/renaming/retyping = major. Records are never converted to positional form.
4. Enums (`RecalcMode`, `RendlioStatus`, `ResourceLimitReason`): adding members = minor; XML docs instruct consumers not to exhaustively switch.
5. Deprecation: mark `[Obsolete]` in at least one minor release before removal in the next major, when feasible.

## 8. TFMs, NativeAOT, trimming

1. `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>` on every packed assembly.
2. `<IsAotCompatible>true</IsAotCompatible>`, `<IsTrimmable>true</IsTrimmable>`, `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>`, `<EnableAotAnalyzer>true</EnableAotAnalyzer>` on all engine + facade projects. CI gate: zero IL2xxx/IL3xxx warnings.
3. No reflection-based serialization anywhere: compat report and IR JSON use System.Text.Json source generation (`RendlioJsonContext`, `IrJsonContext`).
4. No `Activator.CreateInstance`, no `Type.GetType` on user-influenced strings, no runtime code generation. Members that would need dynamic code are forbidden by the AOT analyzer gate.
5. CI publishes a NativeAOT smoke app (`rendlio sheets convert` equivalent via the library) for linux-x64 and win-x64 on every release candidate and runs the M1 fixture corpus through it.

## 9. XML docs and package metadata

1. `<GenerateDocumentationFile>true</GenerateDocumentationFile>`; CS1591 (missing XML comment on public member) elevated to error. Docs site generated by DocFX from the XML into rendlio.com/docs/api on each release.
2. Package metadata: `PackageId=Rendlio.Sheets`; `Product=Rendlio Sheets`; `Authors=Dimitrie Vatra`; `Company=Dimitrie Vatra`; `PackageReadmeFile=README.md` (includes the sync-core statement, 10-line quick start, licence summary); `PackageIcon=icon.png` (128×128); `RepositoryUrl` set; SourceLink enabled; `SymbolPackageFormat=snupkg`; `Deterministic=true` build with `SOURCE_DATE_EPOCH` (same value feeds `[RendlioReleaseDate]`, the release-date stamp in `Directory.Build.props`).
3. Licence: the Purpose Source License 1.0 (`LicenseRef-PurposeSource-1.0`). Its identifier is not on the SPDX License List, so NuGet cannot take it as an expression: the package declares the licence by file, `PackageLicenseFile=LICENSE.txt`, with `PackageRequireLicenseAcceptance=false`, and the full text (`LICENSE.txt`) is packed at the package root.
4. `Rendlio.Sheets.Tool` (M2 dotnet global tool) reuses the same metadata block with `PackAsTool=true`, `ToolCommandName=rendlio`. The tool command stays the bare binary name; the product segment lives in the command grammar (`rendlio sheets <verb>`, FS-10 §1), not in the executable name.

## 10. Feature registry entries

The .NET API introduces no new workbook-content features; the rows below register API-surface capabilities in `spec/features.yaml` under the area of the subsystem they expose (registry note field marks them `scope: api`).

| id | title | milestone |
|---|---|---|
| F-PDF-api-render | `RendlioWorkbook.RenderPdf` public API | M4 |
| F-PNG-api-render | `RendlioWorkbook.RenderPng` page-stream API | M4 |
| F-PARSE-api-load | `RendlioWorkbook.Load` (path + stream) and `Diagnose` | M4 |
| F-REC-api-recalc-option | `RecalcMode.StrictV1` option passthrough to Rendlio.Recalc | M4 |
| F-SEC-api-limits-options | `Timeout`/`MaxMemoryMb` options mapping to FS-01 limits | M4 |

## 11. Warning codes

FS-14 defines no new warning codes. The API surfaces every code emitted by the engine modules unchanged inside `CompatReport.Warnings`.

| code | severity | message template | when |
|---|---|---|---|
| — | — | (none defined by this module) | — |

## 12. Fixtures

API-level tests live in `Rendlio.Tests` (facade test project) and reuse the engine fixture corpus; the fixtures below are added specifically for API contracts.

| fixture id | what it exercises | key assertions |
|---|---|---|
| `PDF/api-cli-parity` | Same workbook via `Rendlio.Convert` and via CLI with identical flags incl. `--deterministic` | PDF bytes identical; report JSON identical except `timings` |
| `PDF/api-options-matrix` | Every `ConvertOptions` field round-trips into report `options` echo | report `options` matches canonicalized inputs; invalid `Dpi=0` throws `ArgumentOutOfRangeException` |
| `PNG/api-multipage-factory` | 3-page workbook via `RenderPng` | factory called with 1,2,3 ascending; streams flushed not disposed; `PageCount==3` |
| `PARSE/api-nonseekable-stream` | `Load` from a wrapped non-seekable stream | load succeeds; disposing source stream after `Load` does not affect later renders |
| `PARSE/api-unsupported-no-throw` | Workbook containing an OUT feature (VBA project) | no exception; `Status==UnsupportedContent`; feature listed with status `unsupported` |
| `SEC/api-timeout-hostile` | FS-01 hostile slow file with `Timeout=1s` | `ResourceLimitException(Reason=Timeout)`; handle reusable afterwards |
| `PDF/api-concurrent-renders` | 8 parallel `RenderPdf` on one handle | all outputs byte-identical; no torn state (deterministic mode) |

## 13. Traceability

- **PKG-03** — .NET library on NuGet (`Rendlio`): idiomatic API over the same core, source-linked docs, rich package README: whole document, esp. §2, §3, §9.
- **ENG-13** — the CLI exit codes 0–5 surface unchanged as `RenderResult.ExitCodeEquivalent` / `RendlioStatus` (§3) and the exceptions policy mirrors codes 3/4/5 (§6).
- **ENG-33** — deterministic output mode: `Deterministic` option produces byte-identical PDF for identical input + options, CLI-parity tested (§4.2, §5.8, fixture `PDF/api-cli-parity`).
- **ENG-34** — no network calls, no telemetry, no phone-home: the library adds no I/O beyond the caller's streams (§1 design principle 1).

## 14. Open decisions

| # | Decision | Discovery task |
|---|---|---|
| ~~OPEN-1~~ | ~~Final LICENSE.txt text for NuGet packing~~ | **Resolved:** the project is licensed under the Purpose Source License 1.0, declared by file (`PackageLicenseFile=LICENSE.txt`); LICENSE.txt is the unmodified published text. |
| OPEN-2 | Whether v1 adds a `PageRange` option to `PdfRenderOptions`/`PngRenderOptions` | Survey 5 design-partner use cases at M3 gate; if ≥2 need it, spec field `PageRange` (string, CLI `--pages`) and add before API freeze |
| OPEN-3 | ~~Default `Dpi` 150 vs 96~~ **Resolved 2026-10-01: 150 — FS-10 is the parity anchor (CLI `--dpi` default 150, range 96–600)** | — |
| OPEN-4 | `win-arm64` native asset support at M4 | Build SkiaSharp/HarfBuzzSharp win-arm64 test rig; run fixture corpus; include RID if green, else defer to M5 |
| OPEN-5 | ~~Output format: extension inference vs explicit enum~~ **Resolved 2026-10-01: explicit `ConvertOptions.Format` (`OutputFormat`, default `Pdf`); no extension inference ever (FS-10 §2 CLI parity)** | — |
