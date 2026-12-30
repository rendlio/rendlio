using System.Diagnostics.CodeAnalysis;
using System.Xml;
using Rendlio.Ooxml;

namespace Rendlio.Fuzz;

/// <summary>
/// The harness's target registry: the authoritative list this repo actually runs, mirroring the
/// FS-12 §14.1 table.
/// </summary>
/// <remarks>
/// Three names have to agree for a target to work at all — the entry here, the
/// <c>.github/workflows/fuzz-nightly.yml</c> matrix value, and the
/// <c>spec/fuzz-seeds/&lt;Name&gt;/</c> directory. <c>tests/Rendlio.Fuzz.Tests</c> asserts all
/// three, because the job runs once a week and would otherwise be the only thing that notices
/// drift.
/// </remarks>
internal static class FuzzTargets
{
    /// <summary>
    /// Every target this harness exposes — every <c>live</c> FS-12 §14.1 M1 row, which is
    /// the invariant <c>FuzzNightlyMatrixTests</c> asserts and the reason no count is written
    /// here. Most take part or container bytes and six take encoded image bytes;
    /// <c>fuzz-numfmt</c> is the one whose input is format code strings, and it went live with
    /// FS-02's compiler.
    /// <c>fuzz-xml-chart</c> was the table's one M1S row until FS-05 §1–§2 gave a chart part a
    /// parser: a fully parsed part is a parser, and parsers are fuzzed here. <c>fuzz-svg</c> was
    /// the table's one <c>pending</c> row and went live with FS-01 §2.1.1's translator, which is
    /// the first target whose input is a vector document rather than a container, a part or an
    /// encoded image.
    /// </summary>
    internal static IReadOnlyList<FuzzTarget> All { get; } =
    [
        new FuzzTarget(
            name: "OoxmlPackage",
            specName: "fuzz-zip",
            summary: "Guarded ZIP/OPC container walk (FS-12 §3) over raw container bytes.",
            exercise: ContainerWalk.Exercise,
            isDeclaredRefusal: IsContainerRefusal),

        new FuzzTarget(
            name: "PackageParts",
            specName: "fuzz-package-parts",
            summary: "Every reader of the MODEL stage over a container made of the parts the input lists.",
            exercise: WorkbookRead.Parts,
            isDeclaredRefusal: IsContainerRefusal),

        XmlPart("WorkbookXml", "fuzz-xml-workbook", SmallWorkbook.WorkbookPart),
        XmlPart("SheetXml", "fuzz-xml-sheet", SmallWorkbook.SheetPart),
        XmlPart("StylesXml", "fuzz-xml-styles", SmallWorkbook.StylesPart),
        XmlPart("SharedStrings", "fuzz-xml-sst", SmallWorkbook.SharedStringsPart),
        XmlPart("ThemeXml", "fuzz-xml-theme", SmallWorkbook.ThemePart),
        XmlPart("CalcChainXml", "fuzz-xml-calcchain", SmallWorkbook.CalcChainPart),
        XmlPart("DrawingXml", "fuzz-xml-drawing", SmallWorkbook.DrawingPart),

        new FuzzTarget(
            name: "TableXml",
            specName: "fuzz-xml-table",
            summary: "FS-01 §4.11's table reader over one xl/tables part's bytes.",
            exercise: TablePartParse.Table,
            isDeclaredRefusal: IsXmlPartRefusal),

        new FuzzTarget(
            name: "PivotTableXml",
            specName: "fuzz-xml-pivot-table",
            summary: "FS-01 §4.11's pivot table reader over one xl/pivotTables part's bytes.",
            exercise: TablePartParse.PivotTable,
            isDeclaredRefusal: IsXmlPartRefusal),

        new FuzzTarget(
            name: "ChartXml",
            specName: "fuzz-xml-chart",
            summary: "FS-05 §12's detection pass and §1-§2's model read over one ChartML part's bytes.",
            exercise: ChartPartParse.Exercise,

            // Both chart passes catch XmlException themselves and answer with FS-05's W4020, so one
            // escaping this target is a parse failure reaching a caller §12 promises will never see
            // one. What stays declared is the guards beneath — a DOCTYPE is W8009, a depth breach
            // W8010, and both are the specified refusal (FS-12 §1.4).
            isDeclaredRefusal: IsContainerRefusal),

        new FuzzTarget(
            name: "NumberFormatParser",
            specName: "fuzz-numfmt",
            summary: "FS-02 format-code compile and format over UTF-16 code units decoded from the input.",
            exercise: static (input, _) => NumberFormatParse.Exercise(input),

            // The one target whose declared set is EMPTY, and stated here rather than omitted
            // because FuzzTarget requires every target to name its own. FS-02 answers hostile input
            // by returning — §5 step 6's W2101 and the substituted General program, §4's 255-unit
            // limit under W2109 — so there is no refusal left for the FS to declare, and every
            // exception out of Compile or Format is a finding. The set held one entry while the
            // renderers were landing a section kind at a time (the engine's staged
            // NotImplementedException); the front's closing work item retired that throw and this
            // tolerance together.
            isDeclaredRefusal: static _ => false),

        new FuzzTarget(
            name: "PngDecode",
            specName: "fuzz-png-decode",
            summary: "First-party PNG 1.2 decode (FS-07 §6) over encoded image bytes.",
            exercise: static (input, _) => PngDecode.Exercise(input),

            // ONE type, and the narrowest declared set of any byte target here. FS-07 §6's decoder
            // restates every refusal — its own structural rules and the inflater's — as an
            // InvalidDataException naming the chunk, so there is no framework exception left to
            // tolerate beside it and no second type to widen the set with later without saying so.
            isDeclaredRefusal: static exception => exception is InvalidDataException),

        new FuzzTarget(
            name: "JpegDecode",
            specName: "fuzz-jpeg-decode",
            summary: "First-party JPEG decode (FS-07 §6 row 2, §11) over encoded image bytes.",
            exercise: static (input, _) => JpegDecode.Exercise(input),

            // PngDecode's set, and for a stronger version of its reason: FS-07 §6 row 2's decoder
            // restates every refusal — the markers it does not implement, every field out of
            // range, an over-subscribed Huffman table, the cap, entropy data that stops short — as
            // an InvalidDataException naming the marker, and it calls no framework decompressor at
            // all, so there is not even one framework exception to re-throw.
            isDeclaredRefusal: static exception => exception is InvalidDataException),

        new FuzzTarget(
            name: "ImageHeader",
            specName: "fuzz-image-header",
            summary: "PNG/JPEG codec-header read (FS-12 §11.2) over encoded image bytes.",
            exercise: static (input, _) => ImageHeaderRead.Exercise(input),

            // EMPTY, like fuzz-numfmt's and for a stronger reason: TryRead's contract is that it
            // never throws, because FS-12 §11.2 calls it on unvalidated bytes before any decode.
            // A throw there is the denial of service that clause exists to prevent, so every
            // exception out of this target is the finding.
            isDeclaredRefusal: static _ => false),

        // The three raster decoders FS-01 §2.1's transcode is built on. Their declared set is
        // PngDecode's and JpegDecode's — one type — for the same reason and by the same
        // construction: each restates every refusal, its own and the inflater's, as an
        // InvalidDataException naming the structure. RasterDecode's remarks carry why they are
        // targets at all.
        Raster("BmpDecode", "fuzz-bmp-decode", "Windows BMP/DIB", RasterDecode.Bmp),
        Raster("GifDecode", "fuzz-gif-decode", "GIF87a/GIF89a", RasterDecode.Gif),
        Raster("TiffDecode", "fuzz-tiff-decode", "baseline TIFF 6.0", RasterDecode.Tiff),

        new FuzzTarget(
            name: "SvgTranslate",
            specName: "fuzz-svg",
            summary: "FS-01 §2.1.1's SVG-subset → IR translator (ADR-020) over one SVG part's bytes.",
            exercise: SvgTranslate.Exercise,

            // The guards' alone: the
            // translator catches XmlException itself and answers with §2.1.1's not-carried path, so
            // one escaping means malformed markup reached a caller the subsection promises will
            // never see one. What stays declared is the guard's own refusals -- W8009, W8010 and
            // the 32 767-unit string cap a `path/@d` can reach.
            isDeclaredRefusal: IsContainerRefusal),
    ];

    /// <summary>Looks a target up by its exact command-line name.</summary>
    /// <param name="name">The name AFL was given.</param>
    /// <param name="target">The target, when known.</param>
    /// <returns>Whether the harness exposes it.</returns>
    internal static bool TryGet(string name, [NotNullWhen(true)] out FuzzTarget? target)
    {
        // Ordinal and case-sensitive: the workflow substitutes its matrix value verbatim, and a
        // near-miss must fail loudly rather than silently fuzz a different target.
        target = All.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
        return target is not null;
    }

    /// <summary>Builds one of the three raster-decode targets.</summary>
    /// <param name="name">The harness/AFL name.</param>
    /// <param name="specName">The FS-12 §14.1 row.</param>
    /// <param name="format">The format the decoder reads, for <c>--list</c>.</param>
    /// <param name="exercise">The decoder's body in <see cref="RasterDecode"/>.</param>
    /// <returns>The target.</returns>
    private static FuzzTarget Raster(string name, string specName, string format, Action<Stream> exercise) =>
        new(
            name,
            specName,
            "First-party " + format + " decode (FS-01 §2.1) over encoded image bytes.",
            (input, _) => exercise(input),
            static exception => exception is InvalidDataException);

    /// <summary>Builds one of the targets whose input is one part of a workbook.</summary>
    /// <param name="name">The harness/AFL name.</param>
    /// <param name="specName">The FS-12 §14.1 row.</param>
    /// <param name="partName">The part of <see cref="SmallWorkbook"/> the input takes the place of.</param>
    /// <returns>The target.</returns>
    private static FuzzTarget XmlPart(string name, string specName, string partName) =>
        new(
            name,
            specName,
            "The readers of a conversion over a small workbook whose " + partName + " is the input.",
            (part, limits) => WorkbookRead.OnePart(part, limits, partName),
            IsContainerRefusal);

    /// <summary>
    /// FS-12 §1.4 and §3: the walk refuses hostile containers as a quantitative breach (exit 4)
    /// or as structural hostility (exit 3), and never as a framework exception type. Nothing
    /// else is tolerated here — the walk parses no XML, and it observes no cancellation token
    /// but the one this harness leaves unset, so an <see cref="OperationCanceledException"/>
    /// escaping would itself be the finding.
    /// </summary>
    /// <param name="ex">The exception the walk raised.</param>
    /// <returns>Whether it is a refusal the FS declares.</returns>
    private static bool IsContainerRefusal(Exception ex) => ex is ContainerGuardException;

    /// <summary>
    /// As <see cref="IsContainerRefusal"/>, plus <see cref="XmlException"/>: malformed XML is
    /// FS-01 §1.4's W1004, reported rather than crashed on, and the guarded reader rethrows the
    /// framework's own instance to keep the parse location (FS-12 §4.1). For the two targets that drive a
    /// reader without <see cref="PartReader"/> around it, which is what turns that exception into the code.
    /// </summary>
    /// <param name="ex">The exception the reader raised.</param>
    /// <returns>Whether it is a refusal the FS declares.</returns>
    private static bool IsXmlPartRefusal(Exception ex) => ex is ContainerGuardException or XmlException;
}
