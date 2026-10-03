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
/// <para>That applies with particular force to <c>fuzz-xml-drawing</c>, whose FS-12 row names the
/// DrawingML <em>anchor parser</em> as its module under test. No anchor parser exists (FS-01 /
/// FS-05), so this target does not fuzz one: it fuzzes the §4 guard over the bytes such a parser
/// will be handed, on a seed shaped like the part it will be handed. Read the coverage that way
/// and not as "the anchor parser is fuzzed".</para>
/// <para>When a real parser lands for a part, its target's <c>exercise</c> becomes
/// "guarded reader → that parser" and the seeds already collected keep their value.</para>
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
