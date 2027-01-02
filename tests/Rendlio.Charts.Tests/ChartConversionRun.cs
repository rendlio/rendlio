using System.Security.Cryptography;
using Rendlio.Engine;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// One whole <c>rendlio sheets convert</c> over a <c>CHT/</c> render fixture: the canonical IR it
/// wrote, the report beside it, and the ops a chart put on the page.
/// </summary>
/// <param name="Canonical">The canonical IR bytes — the golden's contents (FS-08 §6).</param>
/// <param name="Document">The parsed IR.</param>
/// <param name="Report">The FS-09 report.</param>
/// <param name="Pdf">The PDF the same run wrote, byte for byte.</param>
internal sealed record ChartConversion(
    byte[] Canonical,
    DocumentIr Document,
    CompatibilityReport Report,
    byte[] Pdf)
{
    /// <summary>Every op on every page, in paint order.</summary>
    internal IReadOnlyList<IrOp> Ops => [.. Document.Pages.SelectMany(static page => page.Ops)];

    /// <summary>Every op on one page, in paint order.</summary>
    /// <param name="index">The page index, 0-based.</param>
    /// <returns>The ops.</returns>
    internal IReadOnlyList<IrOp> Page(int index) => Document.Pages[index].Ops;

    /// <summary>Every <c>fillRect</c> whose colour is <paramref name="rgba"/>, in paint order.</summary>
    /// <param name="rgba">The packed sRGBA to match.</param>
    /// <returns>The rectangles.</returns>
    internal IReadOnlyList<IrRect> FillsOf(uint rgba) =>
    [
        .. Ops.OfType<IrFillRectOp>()
            .Where(op => op.Rgba == rgba)
            .Select(static op => op.Rect),
    ];

    /// <summary>Every <c>text</c> op's string, in paint order.</summary>
    internal IReadOnlyList<string> Texts => [.. Ops.OfType<IrTextOp>().Select(static op => op.Unicode)];

    /// <summary>The warnings carrying one code.</summary>
    /// <param name="code">The FS-05 code.</param>
    /// <returns>The warnings, in the order they were raised.</returns>
    internal IReadOnlyList<ReportWarning> All(string code) =>
    [
        .. Report.Warnings.Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal)),
    ];

    /// <summary>The one <c>features[]</c> entry for an id, or a failure naming it.</summary>
    /// <param name="id">The feature id.</param>
    /// <returns>The entry.</returns>
    internal FeatureEntry Feature(string id) =>
        Report.Features.Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem($"no single {id} entry");

    /// <summary>Whether the report carries any entry for an id.</summary>
    /// <param name="id">The feature id.</param>
    /// <returns><see langword="true"/> when at least one entry names it.</returns>
    internal bool Reports(string id) =>
        Report.Features.Any(entry => string.Equals(entry.Id, id, StringComparison.Ordinal));
}

/// <summary>
/// The full-pipeline route FS-05 §3–§10's fixtures are asserted over: PARSE → MODEL → LAYOUT with
/// <c>Rendlio.Engine</c>'s chart painter composed, then FS-08's canonical IR.
/// </summary>
/// <remarks>
/// <para>
/// <b>A whole conversion, deliberately.</b> Driving <see cref="ChartRenderer.Plan"/> directly would
/// assert the geometry and nothing about the composition — and the composition is where a chart that
/// draws nothing usually fails: a painter not set on <c>LayoutInputs</c>, a frame whose anchor
/// resolves to no rectangle, a chart part no <c>DrawingFrame</c> names. Every assertion in
/// <c>ChartRenderFixtureTests</c> therefore reads ops off a document the engine produced.
/// </para>
/// <para>
/// <b>Deterministic.</b> The chart assertions read chart ops rather than page contents.
/// </para>
/// </remarks>
internal static class ChartConversionRun
{
    /// <summary>The name a fixture's golden IR is committed under.</summary>
    internal const string GoldenName = "expected.ir.json";

    private static readonly DateOnly ReferenceDate = new(2026, 3, 14);

    private static readonly DateTimeOffset Instant = new(2026, 3, 14, 15, 9, 26, TimeSpan.Zero);

    private static readonly byte[] EntropyBytes =
    [
        0xA0, 0xA1, 0xA2, 0xA3, 0xB0, 0xB1, 0xB2, 0xB3,
        0xC0, 0xC1, 0xC2, 0xC3, 0xD0, 0xD1, 0xD2, 0xD3,
    ];

    /// <summary>Converts one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The fixture id, e.g. <c>CHT/column-clustered-basic</c>.</param>
    /// <returns>The canonical IR, the parsed document and the report.</returns>
    internal static ChartConversion Convert(string fixture) =>
        ConvertFile(RepoPaths.FixtureFile(fixture, "input.xlsx"));

    /// <summary>
    /// One conversion of a fixture's <c>input.xlsx</c>, shared by every read-only assertion that asks
    /// for it in this test run.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The conversion — the same instance on every call for one fixture.</returns>
    /// <remarks>
    /// For <c>ChartSharedAssertionTests</c>' seven rows that read a run and do not compare two: S1–S7
    /// over every render fixture would otherwise convert each workbook seven times for one answer. S8, the
    /// golden and every determinism row still call <see cref="Convert"/>, because a cached run is the
    /// one thing that cannot show two runs differing.
    /// </remarks>
    internal static ChartConversion Cached(string fixture) =>
        Conversions.GetOrAdd(fixture, static id => new Lazy<ChartConversion>(() => Convert(id))).Value;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<ChartConversion>> Conversions =
        new(StringComparer.Ordinal);

    /// <summary>Converts one workbook by path.</summary>
    /// <param name="path">The workbook.</param>
    /// <returns>The canonical IR, the parsed document and the report.</returns>
    internal static ChartConversion ConvertFile(string path)
    {
        string scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cht-" + Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(scratch);

        try
        {
            string document = Path.Combine(scratch, "out.pdf");
            string ir = Path.Combine(scratch, "out.ir.json");

            ConversionOutcome outcome = ConversionEngine.Convert(
                Request(path),
                WorkbookConversion.ForFile(
                    path,
                    ConversionDestination.ToFile(document, ir)),
                static _ => { });

            byte[] canonical = File.ReadAllBytes(ir);
            return new ChartConversion(
                canonical,
                Parse(canonical),
                outcome.Report,
                File.ReadAllBytes(document));
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>The path a fixture's golden IR is committed at.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The absolute path.</returns>
    internal static string GoldenPath(string fixture) => RepoPaths.FixtureFile(fixture, GoldenName);

    /// <summary>
    /// Nothing is calculated: a formula without a result in one of these workbooks is there as a cell that no program has filled,
    /// and it must stay one where the formula library is built too.
    /// </summary>
    private static ConversionRequest Request(string path) => new()
    {
        Input = new InputInfo(
            System.Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(),
            new FileInfo(path).Length,
            Path.GetFileName(path)),
        Options = new ConvertOptions
        {
            Format = OutputFormat.Pdf,
            Pages = ConvertOptions.AllPages,
            PngPattern = ConvertOptions.DefaultPngPattern,
            Dpi = ConvertOptions.DefaultDpi,
            Deterministic = true,
            ReferenceDate = ReferenceDate,
            Recalculate = RecalcMode.Off,
        },
        Now = Instant,
        Entropy = EntropyBytes,
    };

    private static DocumentIr Parse(byte[] canonical) => IrJson.ReadUtf8(canonical);
}
