using System.Collections.Frozen;

namespace Rendlio.Ooxml;

/// <summary>
/// The XML namespaces FS-01 names. Held as constants because two sets of them are load-bearing
/// decisions rather than decoration: <see cref="Common"/> says which name of the strict format is
/// the same name in the common one (§2.3), and <see cref="Understood"/> decides which
/// <c>mc:AlternateContent</c> branch is taken.
/// </summary>
public static class OoxmlNamespaces
{
    /// <summary>
    /// Transitional SpreadsheetML, the form nearly every workbook is saved in and the one every
    /// reader here is written against. A strict part reaches them under the same names
    /// (<see cref="Common"/>).
    /// </summary>
    public const string SpreadsheetMl = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Strict SpreadsheetML, what Excel writes for "Strict Open XML Spreadsheet" (§2.3).</summary>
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

    /// <summary>What a cell format says beyond the format itself: a check box in its cells.</summary>
    public const string FeaturePropertyBag =
        "http://schemas.microsoft.com/office/spreadsheetml/2022/featurepropertybag";

    /// <summary>
    /// The <c>x14</c> extension namespace — where FS-04 §1's <c>x14:conditionalFormattings</c>
    /// lives, inside the <c>extLst/ext</c> whose <c>@uri</c> the section names.
    /// </summary>
    /// <remarks>
    /// Understood: an <c>oleObject</c> and a <c>control</c> state what they show inside a Choice that
    /// requires it, and their Fallback leaves that out (§4.13).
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
    /// The <c>dsp:</c> namespace of <c>xl/diagrams/drawingN.xml</c>, a SmartArt diagram's finished
    /// drawing, and the <c>@uri</c> of the extension by which the diagram's data names that part
    /// (FS-19 §9.4).
    /// </summary>
    public const string DiagramShapes = "http://schemas.microsoft.com/office/drawing/2008/diagram";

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

    /// <summary>
    /// The <c>a14</c> extension of DrawingML. Understood, because Excel takes every Choice that requires it:
    /// the stand-ins of embedded objects and controls (§4.13), and formulas in a text.
    /// </summary>
    public const string DrawingMl2010 = "http://schemas.microsoft.com/office/drawing/2010/main";

    /// <summary>Office Math, the markup of a formula in a text (FS-19 §7.3).</summary>
    public const string OfficeMath = "http://schemas.openxmlformats.org/officeDocument/2006/math";

    /// <summary>
    /// VML, the markup of a sheet's legacy drawing (§4.13): notes, header pictures, controls and embedded
    /// objects. Excel names it in the <c>mc:Choice</c> branches of a strict workbook (§2.3).
    /// </summary>
    public const string Vml = "urn:schemas-microsoft-com:vml";

    /// <summary>What Office adds to VML: <c>o:spid</c>, <c>o:relid</c>.</summary>
    public const string VmlOffice = "urn:schemas-microsoft-com:office:office";

    /// <summary>What Excel adds to VML: <c>x:ClientData</c>.</summary>
    public const string VmlExcel = "urn:schemas-microsoft-com:office:excel";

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
        SpreadsheetMlX14,
        DrawingMl2010,
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>What every namespace of the strict format begins with (ISO/IEC 29500-1).</summary>
    private const string StrictPrefix = "http://purl.oclc.org/ooxml/";

    /// <summary>
    /// The namespaces that carry another name in the strict format, by that name: the ones a reader
    /// here asks about.
    /// </summary>
    private static readonly FrozenDictionary<string, string> CommonNames = new Dictionary<string, string>
    {
        [SpreadsheetMlStrict] = SpreadsheetMl,
        [StrictPrefix + "officeDocument/relationships"] = OfficeDocumentRelationships,
        [StrictPrefix + "drawingml/main"] = DrawingMl,
        [StrictPrefix + "drawingml/spreadsheetDrawing"] = SpreadsheetDrawing,
        [StrictPrefix + "drawingml/chart"] = Chart,
        [StrictPrefix + "drawingml/diagram"] = DiagramDrawing,
        [StrictPrefix + "officeDocument/math"] = OfficeMath,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> StrictNames =
        CommonNames.ToFrozenDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    /// <summary>
    /// The name of a namespace in the common form of the format: the strict name's counterpart, and
    /// every other name as it stands.
    /// </summary>
    /// <remarks>
    /// Excel reads the two forms element by element and not file by file: a common sheet in a
    /// strict workbook opens as well as the reverse (FS-01 §2.3), so nothing asks which form a
    /// package is in before it asks for a name.
    /// </remarks>
    /// <param name="name">The namespace as the file writes it.</param>
    /// <returns>The common name.</returns>
    internal static string Common(string name) =>
        name.StartsWith(StrictPrefix, StringComparison.Ordinal) ? CommonNames.GetValueOrDefault(name, name) : name;

    /// <summary>The strict name of a common namespace, or <see langword="null"/> when it has only one.</summary>
    /// <param name="name">The common name.</param>
    /// <returns>The strict name.</returns>
    internal static string? Strict(string name) => StrictNames.GetValueOrDefault(name);
}
