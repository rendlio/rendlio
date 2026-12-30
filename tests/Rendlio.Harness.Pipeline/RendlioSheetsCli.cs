using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// The pins one candidate render is given — every one of them a value the run may not choose for
/// itself (FS-13 §1.2's <c>spec/harness-config.yaml</c> and §1.3's sidecar).
/// </summary>
/// <param name="Culture">
/// The BCP-47 tag from the entry's <c>meta.yaml</c> <c>locale</c>, which FS-13 §1.3 says "drives
/// <c>--culture</c> on the candidate render".
/// </param>
/// <param name="ReferenceDate">
/// The <c>referenceDate</c> pin from <c>spec/harness-config.yaml</c>. Always passed, never defaulted:
/// FS-10 §2 defaults <c>--reference-date</c> to today UTC, which would make a corpus score a
/// function of the day it ran — time-period conditional formatting (FS-04 §5.7) moves overnight,
/// and so would the raster cache key and every dated baseline with it.
/// </param>
/// <param name="FontProfileName">
/// The FS-13 §2.5 profile the run scores under: <c>ms-fonts</c> or <c>ofl-only</c>. The
/// machine-independent identity of the font set, which is why it and not
/// <paramref name="FontsDirectory"/> is what reaches the cache key.
/// </param>
/// <param name="FontsDirectory">
/// The materialised profile directory — the value that becomes <c>--fonts-dir</c>. A local absolute
/// path: <c>fonts/</c> is git-ignored and the directory is fetched against the committed lock
/// (ADR-014).
/// </param>
internal sealed record CandidateRenderOptions(
    string Culture,
    DateOnly ReferenceDate,
    string FontProfileName,
    string FontsDirectory)
{
    /// <summary>
    /// FS-10 §2's <c>--format</c> for this render. <see cref="CandidateFormat.Pdf"/> unless the
    /// caller says otherwise, which every scoring path is.
    /// </summary>
    /// <remarks>
    /// <para><strong>An init-only property with a default rather than a positional parameter</strong>
    /// — the shape <see cref="AdapterResult.Report"/> already uses, and for the same reason: every
    /// existing construction site is a scoring render and would have to restate <c>pdf</c> to say
    /// nothing new. What reads it is <see cref="RendlioSheetsCli.Arguments"/> and
    /// <see cref="RendlioSheetsCli.CacheIdentity"/>, so a format is a pin like the other four rather
    /// than a flag one call site spells for itself.</para>
    /// <para><strong>It is in the cache identity, and that is load-bearing.</strong> Two formats over
    /// one workbook under one set of pins are two different documents; sharing a raster-cache entry
    /// between them would hand step 2 the wrong bytes. The identity's <c>format=</c> field used to be
    /// the literal <c>pdf</c>, so a <see cref="CandidateFormat.Pdf"/> render's key is unchanged by
    /// this member existing.</para>
    /// </remarks>
    internal CandidateFormat Format { get; init; } = CandidateFormat.Pdf;

    /// <summary>
    /// Whether <c>--deterministic</c> is passed. Not where Excel's PDF names the day it was made on:
    /// the option prints 1 January 2000 in every header that holds a date, whatever
    /// <see cref="ReferenceDate"/> says (FS-03 §11.2), and Excel printed the day of the export. What it
    /// fixes besides is the document's own dates and id, which no measurement reads.
    /// </summary>
    internal bool Deterministic { get; init; } = true;
}

/// <summary>
/// The <c>--format</c> values a candidate render may be taken in — FS-10 §2's own spellings, which
/// are what reach the command line.
/// </summary>
/// <remarks>
/// <c>png</c> is FS-10 §2's third value and is deliberately absent: every consumer in this harness
/// reads a PDF, and a member nothing can produce a reading from would be a command line this tree
/// cannot carry out.
/// </remarks>
internal enum CandidateFormat
{
    /// <summary>FS-07 §1's <c>PdfProfile.Pdf17</c> — FS-13 §3 step 1's render, and the default.</summary>
    Pdf,

    /// <summary>
    /// FS-07 §1's <c>PdfProfile.PdfA2b</c>, which FS-10 §2 spells <c>pdfa</c> — the profile §7's
    /// veraPDF row sets its zero-failed-rules bar over.
    /// </summary>
    Pdfa,
}

/// <summary>
/// FS-13 §3 step 1 against the surface under test: the Rendlio Sheets CLI, invoked as a process.
/// </summary>
/// <remarks>
/// <para><strong>The argument vector is the whole of the pin, and it is assembled once.</strong>
/// Every option below is a decision: the profile decides <c>--fonts-dir</c>, the config decides
/// <c>--reference-date</c>, the sidecar decides <c>--culture</c>, and <c>--deterministic</c> is what
/// makes candidate bytes a pure function of <c>(input, options, engine version)</c> — the property
/// the raster cache's soundness rests on. Spelled in a workflow instead, a dropped flag is a scoring
/// run that silently measured something else.</para>
/// <para><strong><c>--use-system-fonts</c> is deliberately absent.</strong> FS-13 §2.5's two
/// profiles differ by their font sets and by nothing else, and FS-06 §1 step 2 turns the OS set off
/// by default precisely so machine state cannot leak into output. Adding it would make the
/// scoreboard a property of the runner. <see cref="Arguments"/> is asserted not to contain it rather
/// than the absence being left to a reader.</para>
/// <para><strong>Why the same vector exists twice in this tree.</strong>
/// <c>tests/Rendlio.Harness.Cli/CandidateRender.cs</c> has it too, for the <c>harness score</c>
/// verb. This project deliberately references no other project in the repo — that is what keeps its
/// byte factories independent of the code that reads them (see the csproj) and it is the condition
/// ADR-012 attaches to admitting pdfium — so the vector cannot be shared without giving up one of
/// those. The two cannot drift silently: <c>RendlioSheetsCliTests</c> reads the other copy's source
/// and holds the option sets equal, and both are separately checked against FS-10 §2's own option
/// table. They become one when the pipeline is lifted into a library that verb can call.</para>
/// <para><strong><c>Process.Start</c> lives here and not in <c>harness</c>.</strong> That project
/// holds itself to no <c>Process.Start</c> so that two runs over one corpus write identical bytes
/// and the whole of it builds on Linux CI (its README, §1). This one is an xUnit assembly under
/// <c>tests/</c> with no such claim, and the process it starts is this repo's own deterministic
/// binary. When the lift above happens, the seam that crosses that line is
/// <see cref="ICandidateAdapter"/> — which is the reason it exists as an interface and not as a
/// method.</para>
/// </remarks>
internal static class RendlioSheetsCli
{
    /// <summary>FS-10 §1's product segment and §2's verb.</summary>
    internal static readonly string[] Verb = ["sheets", "convert"];

    /// <summary>The option FS-13 §2.5 makes the profile's whole mechanism.</summary>
    internal const string FontsDirOption = "--fonts-dir";

    /// <summary>The option that must never appear on a profile run (FS-06 §1 step 2).</summary>
    internal const string SystemFontsOption = "--use-system-fonts";

    /// <summary>
    /// How long one candidate render may take before it is a hang rather than a slow box.
    /// </summary>
    /// <remarks>
    /// Above FS-10 §2's own <c>--timeout</c> default of 300 s, because a run that hits the engine's
    /// governor is an FS-10 §4 exit 4 — a fidelity result, <c>C-RENDER-FAIL</c> — and one that hits
    /// this ceiling is the apparatus wedged. The two have to be distinguishable, so this one is the
    /// looser of the two and is never the thing that fires first.
    /// </remarks>
    internal const int PatienceMilliseconds = 420_000;

    /// <summary>
    /// The full argument vector for one candidate render (FS-10 §2; flag names normative there).
    /// </summary>
    /// <param name="options">The run's pins.</param>
    /// <param name="inputPath">The workbook.</param>
    /// <param name="outputPath">Where the candidate PDF goes.</param>
    /// <param name="reportPath">Where the FS-09 compat report goes.</param>
    /// <returns>The arguments, without the program name.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<string> Arguments(
        CandidateRenderOptions options,
        string inputPath,
        string outputPath,
        string reportPath)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(inputPath);
        ArgumentNullException.ThrowIfNull(outputPath);
        ArgumentNullException.ThrowIfNull(reportPath);

        return
        [
            .. Verb,
            inputPath,
            "--output",
            outputPath,
            "--format",
            Spell(options.Format),
            "--culture",
            options.Culture,
            FontsDirOption,
            options.FontsDirectory,
            "--reference-date",
            options.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            .. options.Deterministic ? ["--deterministic"] : Array.Empty<string>(),
            "--report",
            reportPath,
        ];
    }

    /// <summary>
    /// The options identity the raster cache keys on: the argument vector with everything that is a
    /// path or a destination taken out.
    /// </summary>
    /// <param name="options">The run's pins.</param>
    /// <returns>A single line, stable across machines and across runs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <remarks>
    /// <para>Composed from the same record <see cref="Arguments"/> is, so an option added to one is
    /// an option the other is missing — which <c>RendlioSheetsCliTests</c> reddens on, by comparing
    /// the two option sets.</para>
    /// <para><strong>What is excluded is FS-10 §7.1's own exclusion, for its own reason.</strong>
    /// That section leaves the input, the output and the report path out of
    /// <c>canonicalizedOptionsJson</c> because a piped run and a file-based run of the same bytes
    /// and options must canonicalize identically. The cache needs exactly that property one step
    /// further: the same workbook rendered under the same pins on two runners, into two different
    /// scratch directories, is one render and must be one key.</para>
    /// <para><strong><c>--fonts-dir</c> enters as the profile name.</strong> FS-10 §7.1 puts
    /// <c>fontsDirs</c> in the canonical form as the resolved paths, which is right for a report
    /// about one run on one machine and wrong for a key two machines share. The profile name is the
    /// machine-independent identity of that directory: <c>tools/font-profiles</c> verifies the
    /// materialised directory against a committed, hash-locked manifest before a run may score
    /// (FS-13 §2.5), so two directories that verify under one profile name hold the same faces
    /// byte for byte.</para>
    /// </remarks>
    internal static string CacheIdentity(CandidateRenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return string.Join(
            ' ',
            "format=" + Spell(options.Format),
            "deterministic=" + (options.Deterministic ? "true" : "false"),
            "culture=" + options.Culture,
            "reference-date=" + options.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "font-profile=" + options.FontProfileName,
            "system-fonts=false");
    }

    /// <summary>FS-10 §2's own spelling of a format, which is what the command line carries.</summary>
    /// <param name="format">The render's format.</param>
    /// <returns>The <c>--format</c> value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A member neither arm names.</exception>
    /// <remarks>
    /// Switched rather than lower-cased off the member name: the two vocabularies agree today by
    /// coincidence of spelling, and a third member whose CLI value is not its identifier would be
    /// translated silently into a command line FS-10 §2 does not define. The throwing default is
    /// what turns that into a build-time decision.
    /// </remarks>
    internal static string Spell(CandidateFormat format) => format switch
    {
        CandidateFormat.Pdf => "pdf",
        CandidateFormat.Pdfa => "pdfa",
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    /// <summary>
    /// The built <c>rendlio</c> binary this repo produced for the configuration the caller was
    /// built in.
    /// </summary>
    /// <returns>The absolute path of the app host, or of the assembly when no app host was built.</returns>
    /// <exception cref="InvalidOperationException">The CLI has not been built.</exception>
    /// <remarks>
    /// <para>Derived from this assembly's own location, so a Debug run on a developer's box and a
    /// Release run in the Linux container each find their own build. Same walk as
    /// <c>tests/Rendlio.Cli.Tests/CliBinary.OutputDirectory</c>, and copied for the same reason
    /// <see cref="HarnessRepoPaths"/> copies its root walk: this project references no other.</para>
    /// <para><strong>No <c>ProjectReference</c> to <c>src/Rendlio.Cli</c>, deliberately.</strong> A
    /// build-order edge would guarantee the binary is there, and it would also make this assembly a
    /// referrer of the engine — the one thing its csproj rules out, because a byte factory that
    /// followed the code under test could not falsify it. So the binary is located rather than
    /// referenced, and its absence is a named failure pointing at <c>dotnet build rendlio.sln</c>
    /// instead of a skip nobody reads.</para>
    /// </remarks>
    internal static string Binary()
    {
        string appHost = Path.Combine(OutputDirectory(), AppHostFileName);

        return File.Exists(appHost) ? appHost : AssemblyPath();
    }

    /// <summary>
    /// Why a published table is not taken with this build. A checkout is without the formula library, on GitHub and
    /// everywhere else, and a rule with a formula paints its cells only with it.
    /// </summary>
    internal const string TablesAreWithoutTheLibrary =
        "This build of the program has the formula library in it, and the published tables are taken without it: every"
        + " other run would find those pages worse. Move artifacts/native away and build again.";

    /// <summary>Whether the program under test is built with the formula library of <c>native/</c>.</summary>
    /// <returns>True when a library lies beside it.</returns>
    /// <exception cref="InvalidOperationException">The CLI has not been built.</exception>
    internal static bool HasFormulaLibrary() => HasFormulaLibrary(OutputDirectory());

    /// <summary>The same of a folder, wherever in it the library lies.</summary>
    /// <param name="directory">The folder of a built program.</param>
    /// <returns>True when a library lies in it.</returns>
    internal static bool HasFormulaLibrary(string directory) =>
        Directory.EnumerateFiles(directory, "*rendlio_recalc_shim.*", SearchOption.AllDirectories).Any();

    /// <summary>The managed assembly file name, which is the same on every platform.</summary>
    internal const string AssemblyFileName = "Rendlio.Cli.dll";

    /// <summary>The app host file name, which is not.</summary>
    internal static string AppHostFileName =>
        OperatingSystem.IsWindows() ? "Rendlio.Cli.exe" : "Rendlio.Cli";

    /// <summary>
    /// The built <c>Rendlio.Cli.dll</c> for the same configuration.
    /// </summary>
    /// <returns>The absolute path.</returns>
    /// <exception cref="InvalidOperationException">The CLI has not been built.</exception>
    /// <remarks>
    /// Composed rather than derived from <see cref="Binary"/> by changing its extension. That is the
    /// shape this front got wrong first and the Linux leg caught: the app host is
    /// <c>Rendlio.Cli.exe</c> on Windows and bare <c>Rendlio.Cli</c> on Linux, and
    /// <c>Path.ChangeExtension</c> reads <c>.Cli</c> as the extension of the second — so the version
    /// came off a <c>Rendlio.dll</c> that does not exist, on the one platform CI runs
    /// (<c>docs/DEVELOPMENT.md</c> §6 checklist row 2). The assembly name is a constant on both
    /// platforms; the app host name is not, and neither is derivable from the other.
    /// </remarks>
    internal static string AssemblyPath() => Path.Combine(OutputDirectory(), AssemblyFileName);

    /// <summary>
    /// The CLI's output directory for the configuration and framework the caller was built in.
    /// </summary>
    /// <returns>The absolute directory.</returns>
    /// <exception cref="InvalidOperationException">The CLI has not been built for it.</exception>
    private static string OutputDirectory()
    {
        string[] segments = Path
            .GetRelativePath(HarnessRepoPaths.Root, AppContext.BaseDirectory)
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

        int bin = Array.FindLastIndex(
            segments,
            static segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase));
        if (bin < 0 || bin + 1 >= segments.Length)
        {
            throw new InvalidOperationException($"'{AppContext.BaseDirectory}' is not a bin/ path.");
        }

        string built = Path.Combine(HarnessRepoPaths.Root, "src", "Rendlio.Cli", "bin", segments[bin + 1]);
        if (!Directory.Exists(built))
        {
            throw new InvalidOperationException(
                $"'{built}' does not exist, so this configuration's CLI was never built. This "
                    + "project deliberately does not reference src/Rendlio.Cli (see "
                    + "RendlioSheetsCli.Binary), so run `dotnet build rendlio.sln` before a test "
                    + "that drives the real binary.");
        }

        string framework = bin + 2 < segments.Length ? segments[bin + 2] : string.Empty;
        string[] frameworks = [.. Directory.EnumerateDirectories(built)];

        return frameworks.FirstOrDefault(candidate => string.Equals(
                Path.GetFileName(candidate),
                framework,
                StringComparison.OrdinalIgnoreCase))
            ?? (frameworks.Length == 1
                ? frameworks[0]
                : throw new InvalidOperationException(
                    $"'{built}' holds {frameworks.Length} framework directories and none is "
                        + $"'{framework}', so which build to run is ambiguous."));
    }
}

/// <summary>
/// FS-13 §3 step 1's adapter for the engine under test: <c>rendlio sheets convert</c>, run as a
/// process.
/// </summary>
/// <remarks>
/// <para>The process is the point. FS-13 §3 step 1 calls the CLI "the surface under test", and an
/// in-process call would measure a library while the scoreboard claimed to measure the product —
/// the exit code, the report file and the document on disk are all things only the process
/// produces.</para>
/// <para><strong>Every inherited <c>RENDLIO_*</c> variable is removed from the child.</strong>
/// FS-10 §7's precedence is flag &gt; env &gt; default, so a developer with
/// <c>RENDLIO_FONTS_DIR</c> exported would score a different render from CI's — and
/// <c>RENDLIO_FONTS_DIR</c> in particular joins <c>fontsDirs</c>, which is the profile FS-13 §2.5
/// makes the whole mechanism. <c>tests/Rendlio.Cli.Tests/CliBinary</c> scrubs the same family for
/// the same reason.</para>
/// </remarks>
/// <param name="options">The run's pins.</param>
/// <param name="binaryPath">
/// The binary to run, or null for <see cref="RendlioSheetsCli.Binary"/>. Named so a test can point
/// at something else; a run never does.
/// </param>
internal sealed class RendlioSheetsCliAdapter(CandidateRenderOptions options, string? binaryPath = null)
    : ICandidateAdapter
{
    /// <summary>The engine name FS-13 §3.1's <c>EngineInfo</c> carries when no report says otherwise.</summary>
    internal const string ProductName = "Rendlio Sheets";

    /// <summary>The environment namespace FS-00 §2 gives the engine, and the whole of what a run must not inherit.</summary>
    internal const string EngineVariablePrefix = "RENDLIO_";

    /// <inheritdoc/>
    public string Name => ProductName;

    /// <inheritdoc/>
    /// <remarks>
    /// The version stamped into the binary this adapter will run, read from the file rather than
    /// from a pin in a lock file: this engine is the one under test, so there is nothing to pin it
    /// against — FS-13 §6 rule 3's <c>HRN009</c> drift check is about competitors, whose versions
    /// <c>tools/competitors.lock.json</c> fixes. What a run records is
    /// <see cref="AdapterResult.EngineVersion"/>, from the report; this is what the harness can say
    /// before starting anything.
    /// </remarks>
    public string Version => FileVersion();

    /// <inheritdoc/>
    public string CacheIdentity => RendlioSheetsCli.CacheIdentity(options);

    /// <summary>The pins this adapter renders under.</summary>
    internal CandidateRenderOptions Options => options;

    /// <summary>The binary one render invokes.</summary>
    internal string BinaryPath => binaryPath ?? RendlioSheetsCli.Binary();

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException">Either path is null.</exception>
    /// <exception cref="InvalidOperationException">The binary could not be started, or did not exit.</exception>
    public async Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(xlsxPath);
        ArgumentNullException.ThrowIfNull(pdfOutPath);

        // FS-13 §1.2's name, in the render's own directory: the report is one of the run
        // directory's three artefacts, not a sidecar of the PDF, so the output path says which
        // directory and nothing about the name. See ICandidateAdapter.ReportFileName for why it is
        // fixed rather than derived from the PDF's stem.
        string reportPath = Path.Combine(
            Path.GetDirectoryName(pdfOutPath) ?? string.Empty,
            ICandidateAdapter.ReportFileName);

        IReadOnlyList<string> arguments = RendlioSheetsCli.Arguments(options, xlsxPath, pdfOutPath, reportPath);

        (int exitCode, string diagnostics) = await RunAsync(arguments, ct).ConfigureAwait(false);

        return Read(reportPath, exitCode, diagnostics);
    }

    /// <summary>
    /// Composes what a run reported from the compat report it wrote, falling back to what the
    /// harness knows when it wrote none.
    /// </summary>
    /// <param name="reportPath">Where <c>--report</c> pointed.</param>
    /// <param name="exitCode">The process exit code.</param>
    /// <param name="diagnostics">Everything on stderr.</param>
    /// <returns>The result.</returns>
    /// <remarks>
    /// The report is the engine's own record of the run — FS-09 §2's envelope carries
    /// <c>engine.name</c>, <c>engine.version</c> and the FS-10 §7.1 <c>options</c> object — so it is
    /// preferred over anything this side could assemble. A run that wrote none, or wrote one that
    /// will not parse, still has an exit code and a stderr, and those are what step 1 records:
    /// FS-10 §2's <c>--sheets</c> row is explicit that a command line refused before the input is
    /// opened writes no report, and a crash writes none either.
    /// </remarks>
    private AdapterResult Read(string reportPath, int exitCode, string diagnostics)
    {
        string name = ProductName;
        string version = Version;
        string? canonicalOptions = null;
        CompatReportFacts? facts = null;

        if (File.Exists(reportPath))
        {
            string text = File.ReadAllText(reportPath);

            try
            {
                using var report = JsonDocument.Parse(text);

                if (report.RootElement.TryGetProperty("engine", out JsonElement engine))
                {
                    name = engine.TryGetProperty("name", out JsonElement reported)
                        ? reported.GetString() ?? name
                        : name;
                    version = engine.TryGetProperty("version", out JsonElement reportedVersion)
                        ? reportedVersion.GetString() ?? version
                        : version;
                }

                if (report.RootElement.TryGetProperty("options", out JsonElement engineOptions))
                {
                    canonicalOptions = engineOptions.GetRawText();
                }
            }
            catch (JsonException)
            {
                // A report that will not parse is HRN010's territory once the score emitter lands
                // (FS-13 §3.1, "post-emit self-check"), and it is not this step's to code: step 1
                // records what the run reported, and an unparseable report reported nothing. The
                // exit code and stderr below are still the run's facts.
                canonicalOptions = null;
            }

            // One reader for the three lists a measurement consumes, and it answers null on the
            // same document this method's catch answers nothing on — so "no report" and "a report
            // that declared nothing" stay two states all the way to RUBRIC §8.
            facts = CompatReportFacts.Read(text);
        }

        return new AdapterResult(exitCode, name, version, canonicalOptions, diagnostics)
        {
            Report = facts,
        };
    }

    /// <summary>Runs the binary once and drains both its streams.</summary>
    /// <param name="arguments">The argument vector.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The exit code and everything on stderr.</returns>
    private async Task<(int ExitCode, string Diagnostics)> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken ct)
    {
        string binary = BinaryPath;
        var startInfo = new ProcessStartInfo(binary)
        {
            WorkingDirectory = HarnessRepoPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,

            // Always, including for a run that pipes nothing. Inheriting standard input hands the
            // child whatever the test host's happens to be, and `sheets convert -` reads it to end
            // of file (FS-10 §2) — an open console handle nobody writes and nobody closes is a hang
            // on a developer's terminal and nothing at all in CI, which is the platform-sensitivity
            // class `docs/DEVELOPMENT.md` §6 is about. tests/Rendlio.Cli.Tests/CliBinary carries
            // the measurement.
            RedirectStandardInput = true,
            UseShellExecute = false,
        };

        if (binary.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            // No app host was built for this configuration, so the muxer runs the assembly. Handing
            // the path to an app host instead would make it the command line's first argument.
            startInfo.FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host
                ? host
                : "dotnet";
            startInfo.ArgumentList.Add(binary);
        }

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

        foreach (string name in startInfo.Environment.Keys
            .Where(static key => key.StartsWith(EngineVariablePrefix, StringComparison.OrdinalIgnoreCase))
            .ToArray())
        {
            startInfo.Environment.Remove(name);
        }

        // BEFORE the launch, and this is the whole of the fix for a row that reddened CI two runs
        // in three. `Process.Start` observes no token, so an already-cancelled call used to start an
        // engine anyway and rely on the kill below to catch it — and between the launch and the kill
        // there is a window the parent loses under load: a unit fixture renders in about a second,
        // and `dotnet test rendlio.sln` runs thirty assemblies at once, so the continuation can be
        // delayed past that. The child then finished, wrote candidate.pdf into a directory the
        // caller was unwinding, and the row that watched for exactly that failed on Ubuntu while
        // passing on Windows and passing again with this assembly alone.
        //
        // Guarding the launch is also the better semantics, not merely the testable one: work the
        // caller has already cancelled should not be started. It is what makes "a cancelled render
        // leaves no document" true on every platform under any load, because there is no child.
        // The kill below stays, and stays necessary — it is the *mid-render* case, where a child
        // does exist by the time the token trips.
        ct.ThrowIfCancellationRequested();

        using Process started = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{startInfo.FileName}'.");

        var diagnostics = new StringBuilder();

        // Both pipes go to a reader BEFORE the wait, and standard input is closed at once. Draining
        // them in turn around an unbounded wait is the redirect-deadlock shape, and a child that
        // wedges then wedges the test host — which is a TRN003/004/005 whole-solution re-run
        // carrying no verdict at all (CONTRIBUTING.md).
        Task<string> errors = started.StandardError.ReadToEndAsync(ct);
        Task<string> output = started.StandardOutput.ReadToEndAsync(ct);
        started.StandardInput.Close();

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(RendlioSheetsCli.PatienceMilliseconds);

        try
        {
            await started.WaitForExitAsync(patience.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Read before the kill. `Process.Id` throws once the handle has gone, and the patience
            // message below is the one place a wedged corpus run says which process it lost.
            int pid = Pid(started);

            // BOTH causes kill the child, and the caller's own cancellation is the one that used to
            // not. `using Process` disposes the wrapper and leaves the operating-system process
            // running, so an unkilled child outlives the call: it renders to completion, writes
            // candidate.pdf and report.json into a directory the caller is unwinding, and
            // holds a handle on it. Over a corpus that is one orphan `rendlio` per in-flight file
            // and a next run whose clean-up of runs/<version>/<profile>/<id>/ fails on a locked
            // file. The filter that used to sit on this catch made the kill conditional on the one
            // case where nobody had asked to stop.
            Terminate(started);

            // The two drains were handed the caller's token, so on its cancellation they are
            // already cancelled and on patience expiry they end when the killed child's pipes
            // close. Either way they are awaited rather than abandoned: a faulted Task nobody
            // observes surfaces later as a TaskScheduler.UnobservedTaskException on the finalizer
            // thread, attributed to whatever test happened to be running.
            await Observe(errors).ConfigureAwait(false);
            await Observe(output).ConfigureAwait(false);

            if (ct.IsCancellationRequested)
            {
                // The caller asked. Cancellation is not a failure of the render, and dressing it as
                // one would make a C-RENDER-FAIL out of an operator pressing Ctrl-C.
                throw;
            }

            throw new InvalidOperationException(
                $"'{startInfo.FileName}' (pid {pid.ToString(CultureInfo.InvariantCulture)}) "
                    + "did not exit within "
                    + RendlioSheetsCli.PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)
                    + " ms and was killed. Every candidate render is bounded by the engine's own "
                    + "FS-12 governor well inside that, so the ceiling is a diagnosis rather than "
                    + "a measurement.");
        }

        diagnostics.Append(await errors.ConfigureAwait(false));
        _ = await output.ConfigureAwait(false);

        return (started.ExitCode, diagnostics.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>Kills a child and its whole tree, tolerating one that has already gone.</summary>
    /// <param name="started">The child.</param>
    /// <remarks>
    /// <para><c>entireProcessTree</c> because the app host may be the muxer with the assembly as its
    /// argument (the no-app-host configuration above), and killing the muxer alone would leave the
    /// engine running under it.</para>
    /// <para>The two exceptions swallowed are both "there is nothing left to kill": a process that
    /// exited between the check and the call, and — on Windows — a handle that has already been
    /// released. Neither is a failure of the cancellation, and rethrowing either would replace the
    /// caller's <see cref="OperationCanceledException"/> with noise about the corpse.</para>
    /// <para><strong>Internal so the kill itself can be pinned.</strong> The pre-cancelled path no
    /// longer reaches it — the launch is guarded, which is the point — and the mid-render path
    /// cannot assert a kill without racing the render. So
    /// <c>RendlioSheetsCliTests.Terminating_a_live_child_kills_it_and_an_exited_one_is_a_no_op</c>
    /// calls this against a child it starts itself and holds open, which is deterministic on both
    /// platforms and under any load.</para>
    /// </remarks>
    internal static void Terminate(Process started)
    {
        try
        {
            if (!started.HasExited)
            {
                started.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }

    /// <summary>The child's process id, or 0 once its handle has gone.</summary>
    /// <param name="started">The child.</param>
    /// <returns>The id, or 0 when it can no longer be read.</returns>
    private static int Pid(Process started)
    {
        try
        {
            return started.Id;
        }
        catch (InvalidOperationException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Awaits a stream drain that is being torn down, so its outcome is observed and discarded.
    /// </summary>
    /// <param name="drain">The read task.</param>
    /// <returns>A task that completes when the drain has.</returns>
    /// <remarks>
    /// Only the two exceptions a torn-down redirect produces are swallowed — the read's own
    /// cancellation, and the pipe going with the child. Anything else is a real fault and is left to
    /// propagate: this path already has an exception to report and a second one hidden here would be
    /// a cancellation that quietly ate a bug.
    /// </remarks>
    private static async Task Observe(Task<string> drain)
    {
        try
        {
            _ = await drain.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
        }
    }

    /// <summary>The version stamped into the binary this adapter runs.</summary>
    /// <returns>The informational version, or the file version when there is none.</returns>
    /// <remarks>
    /// Read off the managed assembly rather than off the app host, because only the assembly's file
    /// name is the same on both platforms — <see cref="RendlioSheetsCli.AssemblyPath"/> records the
    /// divergence that made the point. An adapter pointed at some other binary reads that file's own
    /// version, which is what a caller who redirected it would mean.
    /// </remarks>
    private string FileVersion()
    {
        var info = FileVersionInfo.GetVersionInfo(
            binaryPath is null ? RendlioSheetsCli.AssemblyPath() : binaryPath);

        return info.ProductVersion ?? info.FileVersion ?? "unknown";
    }
}
