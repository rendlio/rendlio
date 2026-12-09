using System.Security.Cryptography;
using Rendlio.Licensing;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// One run of <see cref="WorkbookConversion"/> through <see cref="ConversionEngine.Convert"/>, with
/// the directory it wrote into.
/// </summary>
/// <remarks>
/// <para>
/// Through the engine rather than by calling the pipeline directly, for
/// <see cref="WorkbookInspectionTests"/>'s reason: half of what makes a conversion a conversion is
/// the protocol around it — the governor, the FS-12 §10 scope, the report emitted exactly once —
/// and a test that skipped it would assert the stages and call it the command.
/// </para>
/// <para>
/// <b>The run happens in the constructor</b>, so the temp directory is owned by the instance the
/// test disposes: a factory returning a directory it had already created is the shape CA2000
/// exists to flag, and the analyzer is right that it leaks whenever a step between the two throws.
/// </para>
/// </remarks>
internal sealed class ConversionRunResult : IDisposable
{
    /// <summary>Converts one committed workbook into a fresh directory.</summary>
    /// <param name="options">The run's options; <see cref="ConversionRun.Options"/>'s defaults when omitted.</param>
    /// <param name="emitIr">Whether to ask for FS-10 §2's <c>--emit-ir</c> beside the document.</param>
    /// <param name="path">The input; the fixture's own when omitted.</param>
    /// <param name="fileName">
    /// The FS-09 §2 <c>input.fileName</c>: the file's own name when left at <c>""</c>, or
    /// <see langword="null"/> to stand in for FS-10 §2's <c>-</c>, which reports no name.
    /// </param>
    /// <param name="engineFactory">
    /// FS-11 §2.7's engine source; <see cref="RecalcEngineSources.None"/> when omitted — see that
    /// type for why this suite never lets the shipped probe decide.
    /// </param>
    /// <param name="license">The FS-15 §5 outcome; <see cref="ConversionRun.Unlicensed"/> when omitted.</param>
    internal ConversionRunResult(
        ConvertOptions? options = null,
        bool emitIr = false,
        string? path = null,
        string? fileName = "",
        LicenseOutcome? license = null,
        Func<IRecalcEngine?>? engineFactory = null)
    {
        Output = new OutputDirectory();
        string input = path ?? ConversionRun.InputPath;
        Request = ConversionRun.Request(input, options ?? ConversionRun.Options(), fileName);

        Outcome = ConversionEngine.Convert(
            Request,
            WorkbookConversion.ForFile(
                input,
                ConversionDestination.ToFile(
                    Output.PathTo(ConversionRun.DocumentName),
                    emitIr ? Output.PathTo(ConversionRun.IrName) : null),
                license ?? ConversionRun.Unlicensed,
                engineFactory ?? RecalcEngineSources.None),
            static _ => { });
    }

    /// <summary>The protocol's own result: the sealed report, the promoted outputs, any failure.</summary>
    internal ConversionOutcome Outcome { get; }

    /// <summary>The directory the run wrote into.</summary>
    internal OutputDirectory Output { get; }

    /// <summary>The request the run was made with, for a test that has to re-derive an option.</summary>
    internal ConversionRequest Request { get; }

    /// <summary>The document's bytes, read back off disk.</summary>
    internal byte[] Pdf => File.ReadAllBytes(Output.PathTo(ConversionRun.DocumentName));

    /// <summary>The sealed report.</summary>
    internal CompatibilityReport Report => Outcome.Report;

    public void Dispose() => Output.Dispose();
}

/// <summary>
/// The values a conversion is stated under here — every one of them ambient in a real host, and
/// therefore every one of them written down.
/// </summary>
/// <remarks>
/// FS-00 §3 R4 makes a conversion a pure function of what it was handed, so the reference date, the
/// the instant and the entropy are all on the request; a test that let one of them
/// default would be asserting against a run this suite cannot reproduce.
/// </remarks>
internal static class ConversionRun
{
    /// <summary>The fixture this suite converts.</summary>
    internal const string Fixture = "PDF/workbook-to-pdf";

    /// <summary>The name the document is written under. Nothing in FS-10 fixes it; the host chooses.</summary>
    internal const string DocumentName = "out.pdf";

    /// <summary>The name <c>--emit-ir</c> writes under when a test asks for one.</summary>
    internal const string IrName = "out.ir.json";

    /// <summary>
    /// The reference date every run here states — FS-10 §7.1 resolves the option in the host, and
    /// calls a null in a completed conversion's report a defect.
    /// </summary>
    internal static DateOnly ReferenceDate { get; } = new(2026, 3, 14);

    /// <summary>
    /// The instant a non-deterministic run is given. Fixed rather than sampled, so a
    /// non-deterministic run of this suite is still reproducible in everything but its document id.
    /// </summary>
    internal static DateTimeOffset Now { get; } = new(2026, 3, 14, 15, 9, 26, TimeSpan.Zero);

    /// <summary>The sixteen bytes a non-deterministic run's document id is made of.</summary>
    /// <remarks>
    /// A constant, because what this suite asserts about it is that the engine writes the bytes it
    /// was handed — FS-07 §8.6 makes the randomness the host's, and a test that generated its own
    /// would be asserting that the platform's random source works.
    /// </remarks>
    internal static ReadOnlyMemory<byte> Entropy { get; } =
        new byte[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xB0, 0xB1, 0xB2, 0xB3, 0xC0, 0xC1, 0xC2, 0xC3, 0xD0, 0xD1, 0xD2, 0xD3 };

    /// <summary>The fixture's committed input.</summary>
    internal static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    /// <summary>
    /// FS-15 §5's outcome for a run that finds no licence anywhere: <c>Evaluation</c>, watermarked,
    /// one W9001.
    /// </summary>
    /// <remarks>
    /// Probed with all four discovery inputs null rather than from the process, which is
    /// <c>CliHost</c>'s own default and for its reason: a probe that read the environment would make
    /// this suite's exit code depend on whether the operator running it happens to have a licence
    /// file (FS-15 §12).
    /// </remarks>
    internal static LicenseOutcome Unlicensed { get; } = LicenseResolver.Resolve(
        new LicenseProbe(
            ExplicitPath: null,
            EnvironmentValue: null,
            WorkingDirectory: null,
            HomeDirectory: null));

    /// <summary>The options a run is made under, with every FS-10 §2 row the host owns resolved.</summary>
    /// <param name="deterministic">FS-10's <c>--deterministic</c>.</param>
    /// <param name="pages">FS-10's <c>--pages</c>.</param>
    /// <param name="format">FS-10's <c>--format</c>.</param>
    /// <param name="title">FS-10's <c>--title</c>, or <see langword="null"/> for a run that passed none.</param>
    /// <param name="sheets">FS-10's <c>--sheets</c>, or <see langword="null"/> for every sheet with print content.</param>
    /// <param name="dpi">FS-10's <c>--dpi</c>; its §2 default when omitted.</param>
    /// <param name="pngPattern">FS-10's <c>--png-pattern</c>; its §2 default when omitted.</param>
    /// <returns>The options.</returns>
    internal static ConvertOptions Options(
        bool deterministic = true,
        string? pages = null,
        OutputFormat format = OutputFormat.Pdf,
        string? title = null,
        IReadOnlyList<string>? sheets = null,
        int dpi = ConvertOptions.DefaultDpi,
        string? pngPattern = null) => new()
        {
            Format = format,
            Pages = pages ?? ConvertOptions.AllPages,
            Title = title,
            Sheets = sheets,
            Dpi = dpi,
            PngPattern = pngPattern ?? ConvertOptions.DefaultPngPattern,
            Deterministic = deterministic,
            ReferenceDate = ReferenceDate,
            LicenseMode = LicenseModes.For(Unlicensed),
        };

    /// <summary>The request for one run over a committed workbook.</summary>
    /// <param name="path">The input's path.</param>
    /// <param name="options">The run's options.</param>
    /// <param name="fileName">
    /// The FS-09 §2 <c>input.fileName</c>: the file's own name when left at <c>""</c>, or
    /// <see langword="null"/> for a run that reports none.
    /// </param>
    /// <returns>The request.</returns>
    internal static ConversionRequest Request(string path, ConvertOptions options, string? fileName = "") => new()
    {
        Input = new InputInfo(
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(),
            new FileInfo(path).Length,
            fileName is "" ? Path.GetFileName(path) : fileName),
        Options = options,
        Now = Now,
        Entropy = Entropy,
    };

    /// <summary>Converts a committed workbook into a fresh directory.</summary>
    /// <param name="options">The run's options; <see cref="Options"/>'s defaults when omitted.</param>
    /// <param name="emitIr">Whether to ask for FS-10 §2's <c>--emit-ir</c> beside the document.</param>
    /// <param name="path">The input; the fixture's own when omitted.</param>
    /// <param name="fileName">The FS-09 §2 input file name; the file's own when omitted.</param>
    /// <param name="engineFactory">
    /// FS-11 §2.7's engine source; <see cref="RecalcEngineSources.None"/> when omitted.
    /// </param>
    /// <param name="license">The FS-15 §5 outcome; <see cref="Unlicensed"/> when omitted.</param>
    /// <returns>The run. The caller disposes it.</returns>
    internal static ConversionRunResult Run(
        ConvertOptions? options = null,
        bool emitIr = false,
        string? path = null,
        string? fileName = "",
        LicenseOutcome? license = null,
        Func<IRecalcEngine?>? engineFactory = null) =>
        new(options, emitIr, path, fileName, license, engineFactory);
}
