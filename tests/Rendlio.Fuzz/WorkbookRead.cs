using System.IO.Compression;
using System.Text;
using Rendlio.Charts;
using Rendlio.Ooxml;
using Rendlio.Recalc;
using Rendlio.Report;

namespace Rendlio.Fuzz;

/// <summary>
/// The body of FS-12 §14.1's part targets and of <c>fuzz-package-parts</c>: parts of a workbook, put into a
/// container and read the way a conversion reads them.
/// </summary>
/// <remarks>
/// <para><b>Whole, and not reader by reader.</b> A reader takes what others made: a cell its string, a style
/// its theme, a chain its formulas. So one iteration opens the container, walks the relationships, and lets
/// every reader of the MODEL stage have its part, in the order <c>Rendlio.Engine</c> runs them. What is not here
/// is what is no parser: the pixels of a picture, which have targets of their own, and the layout.</para>
/// <para><b>The declared refusals are the guards' alone.</b> <see cref="PartReader"/> turns markup that is not
/// well-formed into W1004 or W1005, so an <see cref="System.Xml.XmlException"/> that reaches this target would
/// reach a conversion as well, and end it as an internal error.</para>
/// </remarks>
internal static class WorkbookRead
{
    /// <summary>What stands before the name of a part in the input of <c>fuzz-package-parts</c>.</summary>
    internal const string PartMark = "\n@@ ";

    // Longer than any name §3.2 admits, and shorter than what a ZIP header can hold.
    private const int LongestName = 2_000;

    private static readonly WarningMessageTable Messages = ParseWarnings.Messages
        .Combine(SecurityWarnings.Messages)
        .Combine(NumberFormatMessages.Messages)
        .Combine(ChartWarnings.Messages)
        .Combine(RecalcWarnings.Messages);

    /// <summary>Reads a small workbook in which one part is the input.</summary>
    /// <param name="part">The part bytes, seekable and rewound.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    /// <param name="partName">The part of <see cref="SmallWorkbook"/> the input takes the place of.</param>
    internal static void OnePart(Stream part, ResourceLimits limits, string partName)
    {
        byte[] bytes = Bytes(part);
        Read(
            SmallWorkbook.Parts.Select(one =>
                (one.Name, string.Equals(one.Name, partName, StringComparison.Ordinal) ? bytes : one.Content)),
            limits);
    }

    /// <summary>Reads a container made of the parts the input lists, whatever their names and contents.</summary>
    /// <param name="input">
    /// The parts, each after a line <c>@@ name</c>. A text and not a container, because a byte more or less in a
    /// ZIP is a damaged ZIP: from one a fuzzer would seldom get past the walk that <c>fuzz-zip</c> drives.
    /// </param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    internal static void Parts(Stream input, ResourceLimits limits) => Read(Split(Bytes(input)), limits);

    private static IEnumerable<(string Name, byte[] Content)> Split(byte[] input)
    {
        ReadOnlyMemory<byte> rest = new byte[] { (byte)'\n' }.Concat(input).ToArray();
        byte[] mark = Encoding.ASCII.GetBytes(PartMark);

        int at = rest.Span.IndexOf(mark);
        while (at >= 0)
        {
            rest = rest[(at + mark.Length)..];
            int next = rest.Span.IndexOf(mark);
            ReadOnlyMemory<byte> part = next < 0 ? rest : rest[..next];
            int lineEnd = part.Span.IndexOf((byte)'\n');
            if (lineEnd is > 0 and <= LongestName)
            {
                // Latin-1, so that every byte is a character and no name is out of reach.
                yield return (Encoding.Latin1.GetString(part.Span[..lineEnd]), part[(lineEnd + 1)..].ToArray());
            }

            at = next;
        }
    }

    private static void Read(IEnumerable<(string Name, byte[] Content)> parts, ResourceLimits limits)
    {
        using var container = new MemoryStream();
        using (var zip = new ZipArchive(container, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in parts)
            {
                using Stream entry = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                entry.Write(content);
            }
        }

        container.Position = 0;

        // Fresh per iteration — see the note in ContainerWalk.Exercise.
        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        using var package = GuardedPackage.Open(container, governor);
        var report = new ReportBuilder(Messages);

        // Rendlio.Engine's WorkbookLoading, without its pictures.
        var graph = OpcPartGraph.Build(package, governor, report);
        DetectOnlyParts.Report(graph, report);
        MediaParts.Report(graph, report);
        ChartDetectionLedger detections = ChartParts.DetectParts(package, graph, governor, report);
        WorkbookIntake intake = WorkbookIntakeReader.Read(package, graph, governor, report);
        DrawingFrames.Report(intake.Workbook, report);
        _ = ChartReader.Read(package, graph, governor, report, intake.Theme);
        _ = CachedValues.ReportOffMode(intake.Workbook, report);
        _ = WorkbookReader.WithPrintAreas(intake.Workbook, new NamedCells(intake.Workbook), report);
        Staleness.Detect(package, graph, governor, report, intake.Workbook);
        detections.Report(report, intake.Workbook.Sheets, intake.Workbook.Sheets.Select(static sheet => sheet.Index).ToHashSet());
    }

    private static byte[] Bytes(Stream input)
    {
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }
}
