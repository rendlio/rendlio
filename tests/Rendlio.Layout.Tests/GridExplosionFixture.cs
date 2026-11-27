using System.Globalization;
using System.Text;
using Rendlio.Harness;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/SEC/grid-explosion</c>: FS-12 §2 T18's workbook — one
/// cell, <c>sheetFormatPr/@zeroHeight="1"</c>, and a sheet-scoped <c>_xlnm.Print_Area</c> that is a
/// union of 2 500 full-height areas, <c>Sheet1!$A:$A</c> repeated.
/// </summary>
/// <remarks>
/// <para><b>Generated, not committed — the <c>SEC/page-explosion</c> argument, one step on.</b> The
/// package is under 40 KB and would fit in the tree; it is generated because the hostility is two
/// parameters — one attribute and one reference repeated — and a <c>gen.json</c> puts both in
/// front of a reader where a ZIP container would bury a 32 KB defined name nobody can read. A
/// committed workbook would also owe <c>spec/excel-verdicts.json</c> a row probed against a real
/// Excel, which a fixture whose subject is an allocation count has no use for.</para>
/// <para><b>Nothing here reads the engine.</b> The member count is the most 13-character members
/// FS-12 §5's 32 767-character string cap admits, rounded down to a round number; the member's
/// extent is ECMA-376's last row; and the cap the workbook is measured against comes from
/// <c>ResourceLimitRegistry</c> at assertion time, so the generator cannot be tuned to the limit
/// it is meant to breach. Written over <c>Rendlio.Harness.ZipBuilder</c> and packed stored, like
/// every generated fixture in the tree (<c>spec/fixtures/README.md</c>).</para>
/// <para><b>The sheet really does use the whole column, and since RE-1146 that is load-bearing.</b>
/// FS-03 §4.1 meets a whole-column print area with FS-01 §3's used range before it paginates
/// — the rows a <c>$A:$A</c> reference never stated are the format's and not the workbook's — so a
/// one-cell sheet would clip every member of this union to <c>A1:A1</c> and the vector would
/// evaporate. Two numbers, at <b>A1 and A1048576</b>, put the extent back where the threat needs it:
/// each member resolves to the whole column because the sheet spans the whole column, which is the
/// only shape in which T18 is a real file rather than an artefact of an unclipped grammar.</para>
/// <para><b>Everything else about the package is ordinary, deliberately.</b>
/// <c>defaultRowHeight="15"</c>, so the two rows the file states are 15 pt each and a member's page
/// count is derived from the file rather than from a font metric; no
/// <c>cols</c> and no <c>pageSetup</c>. A workbook hostile in a second way would be refused for
/// the other reason, and the assertion would be about the wrong guard. In particular the union
/// stays under <c>RENDLIO_MAX_PAGES</c> — 2 500 members are 2 500 pages — because that is the
/// point: the page cap is the guard this workbook walks past.</para>
/// </remarks>
internal static class GridExplosionFixture
{
    /// <summary>The fixture id, as the registry lists it.</summary>
    internal const string Id = "SEC/grid-explosion";

    /// <summary>The one sheet the workbook declares.</summary>
    internal const string SheetName = "Sheet1";

    /// <summary>One member of the union, absolute and unqualified: a whole column of the sheet.</summary>
    internal const string Area = "$A:$A";

    /// <summary>One member as the workbook part spells it — sheet-qualified.</summary>
    internal const string AreaText = SheetName + "!" + Area;

    /// <summary>
    /// How many times the member is repeated. 2 500 members of 13 characters and 2 499 separators
    /// are 32 499 characters, under <c>RENDLIO_MAX_STRING_LENGTH</c>'s 32 767 — the one cap the
    /// name's text is subject to, and so the one thing that bounds a union's member count.
    /// </summary>
    internal const int AreaCount = 2_500;

    /// <summary>Rows one member spans: 1 through 1 048 576, the sheet's whole height.</summary>
    internal const int AreaRows = 1_048_576;

    /// <summary>Columns one member spans: A alone.</summary>
    internal const int AreaColumns = 1;

    /// <summary>
    /// The row the sheet's second cell sits on — <see cref="AreaRows"/>, the last of the grid, so
    /// FS-01 §3's used range is the whole of column A and FS-03 §4.1's clip takes nothing off a
    /// member.
    /// </summary>
    /// <remarks>
    /// Deliberately the same number the member spans rather than a second literal: the clip §4.1
    /// applies is <c>min(member, used range)</c>, so an extent one row short would quietly shorten
    /// every member and this fixture would measure a smaller workbook than the one T18 describes.
    /// </remarks>
    internal const int LastUsedRow = AreaRows;

    /// <summary>The <c>sheetFormatPr/@defaultRowHeight</c> the worksheet states, in points.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>
    /// The <c>definedName</c>'s text: the member, repeated and comma-joined — FS-01 §4.6's
    /// reference union, which FS-03 §4.1 paginates one member at a time.
    /// </summary>
    internal static string PrintAreaText { get; } = string.Join(',', Enumerable.Repeat(AreaText, AreaCount));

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
    /// The workbook part: one sheet, and the sheet-scoped <c>_xlnm.Print_Area</c> whose 32 KB of
    /// text is half the hostility (FS-01 §4.6 reads it; FS-03 §4.1 paginates each member untrimmed).
    /// </summary>
    private static string WorkbookPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{Relationships}"><sheets><sheet name="{SheetName}" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm.Print_Area" localSheetId="0">{PrintAreaText}</definedName></definedNames></workbook>""";

    /// <summary>
    /// The worksheet part, in CT_Worksheet's element order — <c>sheetViews</c>, <c>sheetFormatPr</c>,
    /// <c>sheetData</c> — with a number at each end of column A and no <c>dimension</c> (FS-01 §3
    /// ignores it, and computes the used range from the cells instead — which is what makes those two
    /// cells the whole column). The <c>zeroHeight="1"</c> is the other half of the hostility: FS-03
    /// §3.1 makes every row the file does not state a zero-height row, so a member's 1 048 576 rows
    /// are 30 pt of stated rows and one band, and one page.
    /// </summary>
    private static string WorksheetPart() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{Main}"><sheetViews><sheetView workbookViewId="0"/></sheetViews><sheetFormatPr defaultRowHeight="{DefaultRowHeightPt}" zeroHeight="1"/><sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="{LastUsedRow}"><c r="A{LastUsedRow}"><v>2</v></c></row></sheetData></worksheet>""");

    /// <summary>
    /// The smallest <c>styleSheet</c> that is a complete one: one font, the two fills every writer
    /// emits, one border, and the <c>Normal</c> style — the shape <c>PageExplosionFixture</c> uses.
    /// </summary>
    private static string StylesPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";
}
