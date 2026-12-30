using System.Collections.Frozen;

namespace Rendlio.Ooxml;

/// <summary>
/// The XML namespaces FS-01 names. Held as constants because two of them are load-bearing
/// decisions rather than decoration: <see cref="SpreadsheetMlStrict"/> ends the conversion
/// (§2.3, W1008) and <see cref="Understood"/> decides which <c>mc:AlternateContent</c> branch
/// is taken.
/// </summary>
public static class OoxmlNamespaces
{
    /// <summary>Transitional SpreadsheetML — the only workbook dialect Rendlio parses at M1–M4.</summary>
    public const string SpreadsheetMl = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Strict SpreadsheetML. A workbook root in this namespace is W1008, exit 2 (§2.3).</summary>
    public const string SpreadsheetMlStrict = "http://purl.oclc.org/ooxml/spreadsheetml/main";

    /// <summary>The relationship namespace used by <c>r:id</c> attributes inside parts.</summary>
    public const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Markup Compatibility: <c>mc:AlternateContent</c>, <c>mc:Ignorable</c> (ECMA-376 Part 3).</summary>
    public const string MarkupCompatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>The <c>x14ac</c> extension namespace, understood per §2.3.</summary>
    public const string SpreadsheetMlAc = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/ac";

    /// <summary>The <c>xr</c> revision namespace, understood per §2.3.</summary>
    public const string SpreadsheetMlRevision = "http://schemas.microsoft.com/office/spreadsheetml/2014/revision";

    /// <summary>
    /// The <c>x14</c> extension namespace — where FS-04 §1's <c>x14:conditionalFormattings</c>
    /// lives, inside the <c>extLst/ext</c> whose <c>@uri</c> the section names.
    /// </summary>
    /// <remarks>
    /// Deliberately <em>not</em> in <see cref="Understood"/>, for the reason
    /// <see cref="DrawingMl"/> gives: that set is §2.3's closed list of namespaces that qualify an
    /// <c>mc:Choice</c>, and a namespace Rendlio reads inside an <c>ext</c> still does not
    /// qualify one.
    /// </remarks>
    public const string SpreadsheetMlX14 = "http://schemas.microsoft.com/office/spreadsheetml/2009/9/main";

    /// <summary>
    /// The <c>xm</c> namespace of Excel's reference monikers — where FS-04 §1's <c>xm:sqref</c>
    /// (the other half of the x14 twin key) and <c>xm:f</c> live.
    /// </summary>
    public const string ExcelMonikers = "http://schemas.microsoft.com/office/excel/2006/main";

    /// <summary>
    /// DrawingML main — the <c>a:</c> namespace of <c>xl/theme/theme1.xml</c>'s
    /// <c>a:clrScheme</c> and <c>a:fontScheme</c> (FS-01 §6.7.2), and of the drawing and chart
    /// parts a later milestone reads.
    /// </summary>
    /// <remarks>
    /// Deliberately <em>not</em> in <see cref="Understood"/>. That set is §2.3's closed list and
    /// decides which <c>mc:Choice</c> branch is taken; a namespace Rendlio parses elsewhere still
    /// does not qualify a Choice, which is exactly what the set's doc-comment says.
    /// </remarks>
    public const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>
    /// SpreadsheetDrawingML — the <c>xdr:</c> namespace of <c>xl/drawings/drawingN.xml</c>, whose
    /// three anchor elements FS-03 §14 states the rectangle maths over (ECMA-376 Part 1 §20.5).
    /// </summary>
    /// <remarks>
    /// Not in <see cref="Understood"/>, for the reason <see cref="DrawingMl"/> gives: that set is
    /// §2.3's closed list of namespaces that qualify an <c>mc:Choice</c>, and a namespace Rendlio
    /// parses is not thereby one of them.
    /// </remarks>
    public const string SpreadsheetDrawing =
        "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    /// <summary>
    /// ChartML — the <c>@uri</c> an <c>a:graphicData</c> carries when the frame around it holds a
    /// chart (FS-05). Spelled here so <see cref="DrawingReader"/> can tell a chart frame from a
    /// SmartArt one without referencing <c>Rendlio.Charts</c>, which references this project.
    /// </summary>
    public const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    /// <summary>The <c>@uri</c> an <c>a:graphicData</c> carries when the frame holds SmartArt.</summary>
    public const string DiagramDrawing = "http://schemas.openxmlformats.org/drawingml/2006/diagram";

    /// <summary>
    /// Office 2016's SVG drawing namespace — the <c>asvg:</c> of the <c>asvg:svgBlip</c> an
    /// Office-written SVG picture carries inside its <c>a:blip</c>'s extension list, beside the PNG
    /// fallback the blip itself embeds (FS-01 §2.1.1's file shape).
    /// </summary>
    /// <remarks>
    /// Not in <see cref="Understood"/>, for the reason <see cref="DrawingMl"/> gives: that set is
    /// §2.3's closed list of namespaces that qualify an <c>mc:Choice</c>, and a namespace Rendlio
    /// reads inside an <c>a:ext</c> still does not qualify one.
    /// </remarks>
    public const string DrawingMlSvg = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";

    /// <summary>The OPC package relationships namespace, used by <c>_rels/*.rels</c> parts.</summary>
    public const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>The OPC content-types namespace, used by <c>[Content_Types].xml</c>.</summary>
    public const string ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>Dublin Core, where <c>docProps/core.xml</c> keeps title and creator.</summary>
    public const string DublinCore = "http://purl.org/dc/elements/1.1/";

    /// <summary>
    /// The understood-namespace set of FS-01 §2.3, exactly as listed there. An
    /// <c>mc:Choice</c> is taken when every prefix in its <c>@Requires</c> resolves into this
    /// set; the set is closed, so a namespace Rendlio happens to tolerate elsewhere still does
    /// not qualify a Choice.
    /// </summary>
    public static FrozenSet<string> Understood { get; } = new[]
    {
        SpreadsheetMl,
        OfficeDocumentRelationships,
        MarkupCompatibility,
        SpreadsheetMlAc,
        SpreadsheetMlRevision,
    }.ToFrozenSet(StringComparer.Ordinal);
}
