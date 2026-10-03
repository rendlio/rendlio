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
/// three, because the nightly job is armed by a repo variable and would otherwise be the only
/// thing that notices drift.
/// </remarks>
internal static class FuzzTargets
{
    /// <summary>
    /// Every target this harness exposes — all seven FS-12 §14.1 M1 rows whose input is bytes.
    /// The eighth M1 row, <c>fuzz-numfmt</c>, is not here: its input is format code strings, so it
    /// has no guard to stand in for the parser it needs, and <c>Rendlio.NumberFormats</c> is still
    /// an empty project (FS-02). It stays in the FS table and in the nightly matrix as
    /// <c>NumberFormatParser</c>, marked pending in both, and the nightly job skips it loudly
    /// rather than failing. The M1S <c>fuzz-xml-chart</c> row is out of the programme entirely.
    /// </summary>
    internal static IReadOnlyList<FuzzTarget> All { get; } =
    [
        new FuzzTarget(
            name: "OoxmlPackage",
            specName: "fuzz-zip",
            summary: "Guarded ZIP/OPC container walk (FS-12 §3) over raw container bytes.",
            exercise: ContainerWalk.Exercise,
            isDeclaredRefusal: IsContainerRefusal),

        XmlPart("WorkbookXml", "fuzz-xml-workbook", "xl/workbook.xml"),
        XmlPart("SheetXml", "fuzz-xml-sheet", "xl/worksheets/sheet1.xml"),
        XmlPart("StylesXml", "fuzz-xml-styles", "xl/styles.xml"),
        XmlPart("SharedStrings", "fuzz-xml-sst", "xl/sharedStrings.xml"),
        XmlPart("CalcChainXml", "fuzz-xml-calcchain", "xl/calcChain.xml"),
        XmlPart("DrawingXml", "fuzz-xml-drawing", "xl/drawings/drawing1.xml"),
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

    /// <summary>Builds one of the six part-bytes targets.</summary>
    /// <param name="name">The harness/AFL name.</param>
    /// <param name="specName">The FS-12 §14.1 row.</param>
    /// <param name="partName">The OPC part name the guard quotes in its warnings.</param>
    /// <returns>The target.</returns>
    private static FuzzTarget XmlPart(string name, string specName, string partName) =>
        new(
            name,
            specName,
            "Hardened XML reader (FS-12 §4) over the bytes of " + partName + ".",
            (part, limits) => GuardedXmlPart.Exercise(part, limits, partName),
            IsXmlPartRefusal);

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
    /// framework's own instance to keep the parse location (FS-12 §4.1).
    /// </summary>
    /// <param name="ex">The exception the reader raised.</param>
    /// <returns>Whether it is a refusal the FS declares.</returns>
    private static bool IsXmlPartRefusal(Exception ex) => ex is ContainerGuardException or XmlException;
}
