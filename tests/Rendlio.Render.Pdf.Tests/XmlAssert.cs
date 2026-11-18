using System.Xml;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The second witness for FS-07 §7 rows 1 and 2: a real XML parser over the packet
/// <c>PdfXmp</c> assembled from a <see cref="System.Text.StringBuilder"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a parser and not a pattern.</b> The packet's escaping is three <c>Replace</c>-shaped
/// cases in one method, and a test that checked the escaping by searching for <c>&amp;amp;</c>
/// would be checking the escaper against itself. <see cref="XmlReader"/> shares no code with the
/// writer, so a packet that is not well-formed fails here rather than agreeing with the thing that
/// produced it — which is ADR-001 Addendum A §A.6 instruction 8's rule ("do not settle a question
/// about what was written by asking the writer to read it") applied to XML instead of to PDF.
/// </para>
/// <para>
/// <b>This is a test's reader over a string a test produced, so FS-12 §4's <c>GuardedXml</c> is not
/// what it needs.</b> That factory hardens the reading of untrusted workbook parts inside engine
/// code, and RENDLIO005 enforces it there; nothing in <c>src/Rendlio.Render.Pdf</c> touches an XML
/// API at all. The settings below are still closed against a DTD, because a test helper that would
/// resolve an external entity is a test helper that can reach the network.
/// </para>
/// </remarks>
internal static class XmlAssert
{
    /// <summary>
    /// Asserts that one XMP packet parses as well-formed XML.
    /// </summary>
    /// <param name="packet">The packet, including its <c>xpacket</c> processing instructions.</param>
    /// <exception cref="Xunit.Sdk.XunitException">It does not.</exception>
    internal static void IsWellFormed(string packet)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,

            // The packet is an external parsed entity in ISO 16684-1 §7.3.2's terms: it opens with a
            // processing instruction rather than with a declaration or a root element, and it ends
            // with one. Fragment parsing is what reads that shape; Document would reject the
            // trailing `<?xpacket end?>` as content after the root element, which is not a defect
            // in the packet.
            ConformanceLevel = ConformanceLevel.Fragment,
        };

        try
        {
            using var reader = XmlReader.Create(new StringReader(packet), settings);
            while (reader.Read())
            {
                // Reading to the end is the assertion: XmlReader validates well-formedness as it
                // goes, and stopping early would leave the tail unchecked.
            }
        }
        catch (XmlException thrown)
        {
            Assert.Fail(
                $"the XMP packet is not well-formed XML at line {thrown.LineNumber}, position "
                + $"{thrown.LinePosition}: {thrown.Message}\n\n{packet}");
        }
    }
}
