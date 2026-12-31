using System.Globalization;
using System.Text;
using Rendlio.Harness;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/SEC/page-explosion</c>: FS-12 §2 T17's workbook — one
/// cell, and an explicit print area over the whole addressable sheet but its last row and column.
/// </summary>
/// <remarks>
/// <para><b>Generated, not committed — the <c>SEC/cells-cap</c> argument.</b> The package is a few
/// kilobytes and would fit in the tree; it is generated because the hostility <em>is</em> the one
/// parameter — <c>$A$1:$XFC$1048575</c> — and a <c>gen.json</c> puts that string in front of a
/// reader where a ZIP container would bury it. FS-12 §Fixtures marks the row "(generated)", and a
/// committed workbook would also owe <c>spec/excel-verdicts.json</c> a row probed against a real
/// Excel, which a fixture whose subject is a page count has no use for.</para>
/// <para><b>Nothing here reads the engine.</b> The addresses and the extent are ECMA-376's — the
/// sheet's last column is XFD and its last row 1 048 576, and one short of each, because all rows of a sheet
/// are whole columns and end with their content (FS-03 §4.1) — and the cap the workbook is measured
/// against comes from <c>ResourceLimitRegistry</c> at assertion time, so the generator cannot be
/// tuned to the limit it is meant to breach. Written over <c>Rendlio.Harness.ZipBuilder</c> and
/// packed stored, like every generated fixture in the tree (<c>spec/fixtures/README.md</c>).</para>
/// <para><b>Everything else about the package is ordinary, deliberately.</b> One worksheet with one
/// number at A1, so FS-12 §5's fifty-million-cell cap is nowhere near in the file; a <c>sheetFormatPr</c> stating <c>defaultRowHeight="15"</c>, so the row height the
/// page count is derived from is the file's rather than a font metric's; no <c>cols</c> and no
/// <c>pageSetup</c>, so the column width and the paper are FS-03 §2.3's and §5.1's defaults. A
/// workbook hostile in a second way would be refused for the other reason, and the assertion would
/// be about the wrong guard.</para>
/// </remarks>
internal static class PageExplosionFixture
{
    /// <summary>The fixture id, as the registry lists it.</summary>
    internal const string Id = "SEC/page-explosion";

    /// <summary>The one sheet the workbook declares.</summary>
    internal const string SheetName = "Sheet1";

    /// <summary>The print area, absolute and unqualified: the addressable grid but its last row and column.</summary>
    internal const string PrintArea = "$A$1:$XFC$1048575";

    /// <summary>The <c>definedName</c>'s text as the workbook part spells it — sheet-qualified.</summary>
    internal const string PrintAreaText = SheetName + "!" + PrintArea;

    /// <summary>Columns the area spans: A through XFC.</summary>
    internal const int PrintAreaColumns = 16_383;

    /// <summary>Rows the area spans: 1 through 1 048 575.</summary>
    internal const int PrintAreaRows = 1_048_575;

    /// <summary>The <c>sheetFormatPr/@defaultRowHeight</c> the worksheet states, in points.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string PackageRelationships =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string StylesType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    /// <summary>The fixture's container bytes, built from the parameters above.</summary>
    /// <returns>The <c>.xlsx</c> bytes, packed stored.</returns>
    internal static byte[] Workbook() => ZipBuilder.BuildStored(
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
        ZipEntrySpec.Text("_rels/.rels", PackageRels()),
        ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart()),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", WorksheetPart()),
        ZipEntrySpec.Text("xl/styles.xml", StylesPart()));

    private static string ContentTypes()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        foreach ((string part, string type) in ((string, string)[])
            [("/xl/workbook.xml", WorkbookType),
             ("/xl/worksheets/sheet1.xml", WorksheetType),
             ("/xl/styles.xml", StylesType)])
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="{part}" ContentType="{type}"/>""");
        }

        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string WorkbookRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{Relationships}/styles" Target="styles.xml"/></Relationships>""";

    /// <summary>
    /// The workbook part: one sheet, and the sheet-scoped <c>_xlnm.Print_Area</c> whose value is the
    /// hostility (FS-01 §4.6 reads it; FS-03 §4.1 prints it untrimmed).
    /// </summary>
    private static string WorkbookPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{Relationships}"><sheets><sheet name="{SheetName}" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm.Print_Area" localSheetId="0">{PrintAreaText}</definedName></definedNames></workbook>""";

    /// <summary>
    /// The worksheet part, in CT_Worksheet's element order — <c>sheetViews</c>, <c>sheetFormatPr</c>,
    /// <c>sheetData</c> — with one number at A1 and no <c>dimension</c> (FS-01 §3 ignores it).
    /// </summary>
    private static string WorksheetPart() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{Main}"><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="{DefaultRowHeightPt}"/><sheetData><row r="1"><c r="A1"><v>1</v></c></row></sheetData></worksheet>""");

    /// <summary>
    /// The smallest <c>styleSheet</c> that is a complete one: one font, the two fills every writer
    /// emits, one border, and the <c>Normal</c> style — the shape <c>CfCapFixtures</c> uses.
    /// </summary>
    private static string StylesPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";
}
