using System.Xml;
using Rendlio.Charts;
using Rendlio.Ooxml;

namespace Rendlio.Fuzz;

/// <summary>
/// FS-12 §14.1's <c>fuzz-xml-chart</c> row: the chart parser, over one ChartML part's bytes.
/// </summary>
/// <remarks>
/// <para><b>Both readers, and nothing around them</b>: FS-05 §12's detection pass and FS-05 §1–§2's
/// model read, in the order the engine runs them, over the same input and behind the guard of
/// FS-12 §4. <see cref="WorkbookRead"/> reaches them too, through a whole workbook and at a
/// tenth of the speed.</para>
/// <para><b>Two readers, two readers' worth of input.</b> They are given a reader each — an
/// <see cref="XmlReader"/> is forward-only, so one pass cannot feed both — which is what the
/// engine does as well, and what makes the double decompression stated in
/// <see cref="ChartReader"/>'s remarks visible here rather than hidden behind a shared
/// traversal.</para>
/// <para><b>The declared-refusal set is the guards' alone.</b> Both chart passes catch an
/// <see cref="XmlException"/> themselves and answer with FS-05's W4020, so an <see cref="XmlException"/> escaping this target means a parse failure reached a
/// caller that FS-05 §12 promises will never see one — a finding, not a refusal.</para>
/// </remarks>
internal static class ChartPartParse
{
    /// <summary>The part name the guard quotes in its warnings, and FS-05's conventional one.</summary>
    internal const string PartName = "xl/charts/chart1.xml";

    /// <summary>Reads one candidate chart part through both of FS-05's passes.</summary>
    /// <param name="part">The part bytes, seekable and rewound.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    internal static void Exercise(Stream part, ResourceLimits limits)
    {
        // Buffered once and replayed, because the guarded reader takes ownership of the stream it
        // is handed (XmlReaderSettings.CloseInput, FS-12 §4) and the two passes need one each.
        byte[] bytes = Read(part);

        Detect(bytes, limits);
        Model(bytes, limits);
    }

    private static void Detect(byte[] bytes, ResourceLimits limits)
    {
        // Fresh per pass — see the note in ContainerWalk.Exercise.
        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        using var stream = new MemoryStream(bytes, writable: false);
        using XmlReader reader = GuardedXml.CreateReader(stream, governor, PartName);

        ChartDetection detection = ChartParts.Detect(reader, governor);

        // Touched so the pass's own output cannot be optimised away, and because the property is
        // where W4021's {types} is composed — a formatting path a hostile part reaches.
        _ = detection.TypeList;
    }

    private static void Model(byte[] bytes, ResourceLimits limits)
    {
        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        using var stream = new MemoryStream(bytes, writable: false);
        using XmlReader reader = GuardedXml.CreateReader(stream, governor, PartName);

        // No theme: a package with none is the ordinary case for a hostile single part, and an
        // a:schemeClr then resolves to nothing rather than to a slot — which is the arm with the
        // null dereference in it, so it is the one worth fuzzing.
        _ = ChartReader.Parse(reader, PartName, theme: null, governor);
    }

    private static byte[] Read(Stream part)
    {
        using var buffer = new MemoryStream();
        part.CopyTo(buffer);
        return buffer.ToArray();
    }
}
