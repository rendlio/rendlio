using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Composes a package whose <c>xl/styles.xml</c> body is the caller's, so a
/// <see cref="StyleTableReader"/> test can state the one construct it is about and inherit a
/// package that is otherwise ordinary.
/// </summary>
internal static class StylePackage
{
    internal const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string MarkupCompatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>
    /// The ordinary package with the <em>style part's</em> content supplied by the caller.
    /// </summary>
    /// <param name="styleSheetBody">
    /// The children of the <c>styleSheet</c> element. The root element and its namespaces —
    /// including <c>mc:Ignorable</c> over <see cref="TestPackage.ForeignNamespace"/>, so a body can
    /// write <c>&lt;foo:ext&gt;</c> without re-declaring anything — are supplied.
    /// </param>
    /// <returns>The container bytes.</returns>
    internal static byte[] With(string styleSheetBody) => TestPackage.Of(
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/styles.xml", StylesContentType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", TestPackage.Workbook()),
        (
            "xl/_rels/workbook.xml.rels",
            TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "styles", "styles.xml"))),
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
        ("xl/styles.xml", StyleSheet(styleSheetBody)));

    /// <summary>The same package with no style part at all — FS-01 §6.1's synthetic-defaults path.</summary>
    /// <returns>The container bytes.</returns>
    internal static byte[] WithoutStyles() => TestPackage.Of(
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", TestPackage.Workbook()),
        ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()));

    /// <summary>A <c>cellXfs</c> table of <paramref name="count"/> identical minimal records.</summary>
    /// <param name="count">How many <c>xf</c> elements to write.</param>
    /// <returns>The element.</returns>
    internal static string CellFormats(int count)
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{count}">""");
        for (int index = 0; index < count; index++)
        {
            xml.Append("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");
        }

        xml.Append("</cellXfs>");
        return xml.ToString();
    }

    /// <summary>A <c>cellXfs</c> table holding exactly the <c>xf</c> elements given.</summary>
    /// <param name="formats">The <c>xf</c> elements, already serialised.</param>
    /// <returns>The element.</returns>
    internal static string CellFormats(params string[] formats) =>
        FormattableString.Invariant($"""<cellXfs count="{formats.Length}">{string.Concat(formats)}</cellXfs>""");

    private static string StyleSheet(string body) => FormattableString.Invariant(
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}" xmlns:mc="{MarkupCompatibility}" xmlns:foo="{TestPackage.ForeignNamespace}" mc:Ignorable="foo">{body}</styleSheet>""");
}
