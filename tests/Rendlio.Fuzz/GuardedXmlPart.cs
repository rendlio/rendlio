using System.Xml;
using Rendlio.Ooxml;

namespace Rendlio.Fuzz;

/// <summary>
/// The body shared by the six part-bytes targets — FS-12 §14.1's <c>fuzz-xml-workbook</c>,
/// <c>fuzz-xml-sheet</c>, <c>fuzz-xml-styles</c>, <c>fuzz-xml-sst</c>, <c>fuzz-xml-calcchain</c>
/// and <c>fuzz-xml-drawing</c> rows. Each feeds one part's decompressed bytes into
/// <see cref="GuardedXml"/> and reads the document to the end.
/// </summary>
/// <remarks>
/// <para><strong>What these targets cover today.</strong> FS-01's part parsers do not exist yet,
/// so the six differ only in the part name they pass and in their seed corpora. What they drive
/// is the guarded reader itself — the DTD prohibition and its W8009/W1004 classification, the
/// depth cap (W8010), the string-length cap (W8102) and the governor checkpoints — which is the
/// security boundary FS-12 §4 puts in front of every one of those parsers. That boundary is
/// worth fuzzing on its own; the part name is not cosmetic either, since it is what every one of
/// those warnings names in its message.</para>
/// <para><c>fuzz-xml-drawing</c> is the one row whose parser <em>has</em> landed and whose target
/// has not moved onto it. <c>Rendlio.Ooxml.DrawingReader</c> reads a drawing part's anchors
/// (FS-03 §14) and, since RE-1162 phase 2, the DrawingML FS-19 §1 lists. What stands in the way is
/// <c>Rendlio.Report</c>: every route into that reader takes a <c>ReportBuilder</c>, because a
/// coordinate outside its lexical space is a W2010, so moving the target means composing a builder
/// per iteration and declaring what a report-writing read may throw. Until then this target fuzzes
/// the §4 guard over the bytes that parser is handed, on seeds shaped like the part it is handed —
/// <c>spec/fuzz-seeds/DrawingXml/</c> carries three, spanning anchors, shapes and text bodies.
/// Read the coverage that way and not as "the shape parser is fuzzed".</para>
/// <para>When a target moves onto its parser, its <c>exercise</c> becomes "guarded reader → that
/// parser" and the seeds already collected keep their value.</para>
/// </remarks>
internal static class GuardedXmlPart
{
    /// <summary>Reads one candidate part through the FS-12 §4 guard.</summary>
    /// <param name="part">The part bytes, seekable and rewound.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    /// <param name="partName">The OPC part name the warnings will quote.</param>
    internal static void Exercise(Stream part, ResourceLimits limits, string partName)
    {
        // Fresh per iteration — see the note in ContainerWalk.Exercise.
        using var governor = new ResourceGovernor(limits, CancellationToken.None);

        // CreateReader takes ownership of the stream (XmlReaderSettings.CloseInput), so the
        // reader's using is the only disposal here.
        using XmlReader reader = GuardedXml.CreateReader(part, governor, partName);

        while (reader.Read())
        {
            // Touch what a streaming SpreadsheetML parser touches. Value and the attribute
            // accessors are where the reader materialises text, so a parser that only counted
            // nodes would leave the string-length guard (W8102) and every decoder path below it
            // unexercised.
            _ = reader.Value;

            for (int index = 0; index < reader.AttributeCount; index++)
            {
                _ = reader.GetAttribute(index);
            }
        }
    }
}
