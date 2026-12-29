using System.Xml;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Fuzz;

/// <summary>
/// FS-12 §14.1's <c>fuzz-xml-table</c> and <c>fuzz-xml-pivot-table</c> rows: the two readers of FS-01
/// §4.11, each over the bytes of one part.
/// </summary>
/// <remarks>
/// The readers themselves and not only the guard in front of them: the part goes through the guarded
/// reader and the Markup Compatibility filter, as in a conversion, and each run writes into a report of its
/// own. A part that is not well-formed leaves as an <see cref="XmlException"/>, which a conversion turns
/// into W1005 one level up, in <see cref="PartReader"/>.
/// </remarks>
internal static class TablePartParse
{
    private const string TablePart = "xl/tables/table1.xml";
    private const string PivotTablePart = "xl/pivotTables/pivotTable1.xml";

    /// <summary>Reads one candidate table part.</summary>
    /// <param name="part">The part bytes, seekable and rewound.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    internal static void Table(Stream part, ResourceLimits limits) =>
        Read(part, limits, TablePart, TableReader.Parse);

    /// <summary>Reads one candidate pivot table part.</summary>
    /// <param name="part">The part bytes, seekable and rewound.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    internal static void PivotTable(Stream part, ResourceLimits limits) =>
        Read(part, limits, PivotTablePart, PivotTableReader.Parse);

    private static void Read(
        Stream part,
        ResourceLimits limits,
        string partName,
        Func<XmlReader, ReportBuilder, string, object?> parse)
    {
        // Fresh per iteration — see the note in ContainerWalk.Exercise.
        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        var report = new ReportBuilder(ParseWarnings.Messages);

        // The guarded reader takes the part with it (XmlReaderSettings.CloseInput); disposing a reader twice,
        // here and through the filter around it, is harmless.
        using XmlReader guarded = GuardedXml.CreateReader(part, governor, partName);
        using XmlReader reader = AlternateContent.CreateReader(guarded, report, partName);

        _ = parse(reader, report, partName);
    }
}
