using System.Globalization;
using System.Text;
using Rendlio.Harness;

namespace Rendlio.Cli.Tests;

/// <summary>
/// One sheet of a generated sheet-export fixture: what it is called, whether the workbook hides it,
/// and what it holds.
/// </summary>
/// <param name="Name">The <c>@name</c>, and — for a visible sheet — the text its one data cell carries.</param>
/// <param name="State">
/// The <c>@state</c> as the schema spells it (<c>hidden</c>, <c>veryHidden</c>), or
/// <see langword="null"/> to omit the attribute, which is <c>visible</c>.
/// </param>
/// <param name="Rows">
/// How many rows of data the sheet carries. Zero is a sheet that prints nothing at all — FS-03
/// §4.2's "no significant cells" — which is a case the export modes have to answer.
/// </param>
/// <param name="PrintArea">
/// The sheet's <c>_xlnm.Print_Area</c> reference text, or <see langword="null"/> for a sheet that
/// declares none and is trimmed to its used range instead (FS-03 §4.2).
/// </param>
internal sealed record ExportSheet(string Name, string? State, int Rows, string? PrintArea = null);

/// <summary>
/// The generator behind the three sheet-export fixture workbooks — <c>LAY/hidden-sheet-selection</c>,
/// <c>LAY/cli-active-sheet</c> and <c>LAY/cli-range-override</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hand-authored OPC packages, not produced by Excel</b>, which is the standing every generated
/// fixture in this repo has: the bytes are committed, this is what produced them, and
/// <c>SheetExportFixtureRegenerationTests</c> compares the two on every run so a change to either
/// side reddens a named test rather than letting the committed bytes drift. Their
/// <c>spec/excel-verdicts.json</c> rows are observed verdicts from
/// <c>tools/fixture-verdicts -- probe</c> against desktop Excel on the committed bytes.
/// </para>
/// <para>
/// <b>Two packages it builds are deliberately not fixtures</b> —
/// <see cref="BuildWithActiveTab"/>'s stale view index and
/// <see cref="BuildWithDroppedSheetElement"/>'s schema-invalid sheet list, both of them workbooks
/// the <c>--active-sheet</c> rows are about rather than workbooks this repo would stand behind. Each
/// gives its reason in its own remarks; everything else here is committed bytes.
/// </para>
/// <para>
/// <b>Why three workbooks and not one.</b> Each fixture's subject is a different thing the workbook
/// itself has to state — a hidden sheet, a non-zero <c>@activeTab</c>, a stored
/// <c>_xlnm.Print_Area</c> — and a single workbook carrying all three would make every assertion
/// depend on constructs it is not about. What they share is this generator, so the package shape is
/// one shape.
/// </para>
/// <para>
/// <b>The package is minimal and in CT sequence.</b> Desktop Excel checks the element order the
/// forward reader in <c>Rendlio.Ooxml</c> does not — <c>CT_Workbook</c> puts <c>bookViews</c> before
/// <c>sheets</c> and <c>definedNames</c> after them, and <c>CT_Worksheet</c> wants
/// <c>dimension</c>, <c>sheetViews</c>, <c>sheetData</c> in that order with at least one
/// <c>sheetView</c> — and a package that gets it wrong is one Excel repairs rather than opens, which
/// would cost the fixture its verdict (<c>spec/fixtures/README.md</c> §3).
/// </para>
/// </remarks>
internal static class SheetExportFixtures
{
    /// <summary>FS-10 §2's <c>--sheets</c> against a workbook that hides two of its four sheets.</summary>
    internal const string HiddenSheetSelection = "LAY/hidden-sheet-selection";

    /// <summary>FS-10 §2's <c>--active-sheet</c> against a workbook whose <c>@activeTab</c> is not 0.</summary>
    internal const string ActiveSheet = "LAY/cli-active-sheet";

    /// <summary>FS-10 §2's <c>--range</c> against a sheet that declares its own print area.</summary>
    internal const string RangeOverride = "LAY/cli-range-override";

    /// <summary>Every fixture this generator builds, in the order it is listed here.</summary>
    internal static IReadOnlyList<string> All => [HiddenSheetSelection, ActiveSheet, RangeOverride];

    /// <summary>
    /// <see cref="HiddenSheetSelection"/>'s sheets: two visible, one hidden, one very hidden, and
    /// the hidden pair placed <em>between</em> the visible ones.
    /// </summary>
    /// <remarks>
    /// The interleaving is what makes the fixture able to separate FS-10 <b>OPEN-18</b>'s two
    /// halves. A hidden sheet at index 1 means the default selection's pages and the pages of
    /// <c>--sheets "Second,Visible"</c> are the same two in the same order only if the selection
    /// does not order — so (b) is asserted against a workbook where the two readings differ. Every
    /// sheet carries data, which is the other thing this fixture needs and
    /// <c>PARSE/workbook-sheets</c> (six stub sheets) has not got: a hidden sheet that prints
    /// nothing cannot show that naming it made it print.
    /// </remarks>
    internal static IReadOnlyList<ExportSheet> HiddenSheets { get; } =
    [
        new("Visible", State: null, Rows: 2),
        new("Hidden", "hidden", Rows: 2),
        new("VeryHidden", "veryHidden", Rows: 2),
        new("Second", State: null, Rows: 2),
    ];

    /// <summary>
    /// <see cref="ActiveSheet"/>'s sheets: three visible worksheets, with <c>@activeTab</c> naming
    /// the middle one.
    /// </summary>
    /// <remarks>
    /// The middle one deliberately: <c>@activeTab="0"</c> is the schema's own default and would make
    /// the flag indistinguishable from "print the first sheet", and the last would make it
    /// indistinguishable from "print the last". Index 1 is the only position a wrong implementation
    /// cannot reach by accident.
    /// </remarks>
    internal static IReadOnlyList<ExportSheet> ActiveSheets { get; } =
    [
        new("First", State: null, Rows: 2),
        new("Middle", State: null, Rows: 2),
        new("Last", State: null, Rows: 2),
    ];

    /// <summary>
    /// <see cref="RangeOverride"/>'s sheets: one carrying a narrow <c>_xlnm.Print_Area</c> over a
    /// grid that is wider and taller than it, and one carrying none.
    /// </summary>
    /// <remarks>
    /// The stored area is <c>$A$1:$B$2</c> and the data runs to <c>D6</c>, so the three readings a
    /// <c>--range</c> implementation could take print different documents: the override alone (what
    /// FS-10 §2 says), the stored area alone (the flag ignored), and the union of the two (the flag
    /// misread as additive). The second sheet is what an override for a sheet <em>outside</em> the
    /// selection is asserted against.
    /// </remarks>
    internal static IReadOnlyList<ExportSheet> RangeSheets { get; } =
    [
        new("Data", State: null, Rows: 6, PrintArea: "Data!$A$1:$B$2"),
        new("Other", State: null, Rows: 2),
    ];

    /// <summary>How many columns of data every generated sheet carries.</summary>
    /// <remarks>
    /// Four, so <see cref="RangeSheets"/>' stored <c>$A$1:$B$2</c> is narrower than the grid in both
    /// directions. The other two fixtures do not care and share the number rather than having one of
    /// their own.
    /// </remarks>
    internal const int Columns = 4;

    /// <summary>The <c>@activeTab</c> <see cref="ActiveSheet"/>'s workbook states.</summary>
    internal const int ActiveTab = 1;

    /// <summary>The sheets of one fixture.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>Its sheet list, in workbook order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No fixture by that name.</exception>
    internal static IReadOnlyList<ExportSheet> Sheets(string fixture) => fixture switch
    {
        HiddenSheetSelection => HiddenSheets,
        ActiveSheet => ActiveSheets,
        RangeOverride => RangeSheets,
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown export fixture."),
    };

    /// <summary>The committed bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The package.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No fixture by that name.</exception>
    internal static byte[] Build(string fixture)
    {
        IReadOnlyList<ExportSheet> sheets = Sheets(fixture);
        int? activeTab = string.Equals(fixture, ActiveSheet, StringComparison.Ordinal)
            ? ActiveTab
            : null;

        return Package(sheets, activeTab, droppedSheetElement: false);
    }

    /// <summary>
    /// <see cref="ActiveSheets"/> under a stated <c>@activeTab</c> — the committed fixture's three
    /// sheets with a view index this generator's caller chooses.
    /// </summary>
    /// <param name="activeTab">What <c>bookViews/workbookView/@activeTab</c> states.</param>
    /// <returns>The package.</returns>
    /// <remarks>
    /// For the rows about an index the workbook cannot satisfy. Built in the test and not committed,
    /// because a fixture carrying a stale <c>@activeTab</c> would be a package making a claim about a
    /// <em>broken</em> file, where the row is about what the flag does with one.
    /// </remarks>
    internal static byte[] BuildWithActiveTab(int activeTab) =>
        Package(ActiveSheets, activeTab, droppedSheetElement: false);

    /// <summary>
    /// <see cref="ActiveSheets"/> behind one nameless <c>sheet</c> element, under a stated
    /// <c>@activeTab</c> — the FS-01 <b>OPEN-20</b> gap, as a workbook.
    /// </summary>
    /// <param name="activeTab">What <c>bookViews/workbookView/@activeTab</c> states.</param>
    /// <returns>The package.</returns>
    /// <remarks>
    /// <para>
    /// <b>What the gap is.</b> <c>WorkbookReader</c> drops a <c>sheets/sheet</c> with no <c>@name</c>
    /// — the schema requires one — and deliberately leaves its position standing so that the sheets
    /// after it stay addressable by <c>@localSheetId</c> (FS-01 <b>OPEN-20</b>). Putting one at the
    /// front therefore gives the three real sheets <c>Sheet.Index</c> 1, 2 and 3 while
    /// <c>WorkbookModel.Sheets.Count</c> is 3: the one workbook shape where "the position
    /// <c>@activeTab</c> names" and "a position in the model's sheet list" are different numbers, and
    /// the shape a <c>--active-sheet</c> guard written as a bounds check gets wrong in both
    /// directions.
    /// </para>
    /// <para>
    /// <b>Built here and never committed, unlike every other package this class produces.</b> It is
    /// schema-invalid on purpose, and <c>spec/fixtures/README.md</c> §4 makes an <em>observed</em>
    /// desktop-Excel verdict part of every committed workbook — a package Excel repairs rather than
    /// opens has no verdict to record, so these bytes belong to the test that needs them rather than
    /// to <c>spec/fixtures/</c>. <c>tests/Rendlio.Ooxml.Tests/WorkbookReaderTests.cs</c> reads the
    /// same construct the same way, one seam down.
    /// </para>
    /// </remarks>
    internal static byte[] BuildWithDroppedSheetElement(int activeTab) =>
        Package(ActiveSheets, activeTab, droppedSheetElement: true);

    /// <summary>
    /// A workbook over a sheet list the caller states — the packages whose subject is a sheet's
    /// <em>name</em> rather than its content.
    /// </summary>
    /// <param name="sheets">The sheets the workbook declares, in workbook order.</param>
    /// <returns>The package.</returns>
    /// <remarks>
    /// Built in the test and not committed, for <see cref="BuildWithActiveTab"/>'s reason and one
    /// more: FS-10 §2's <c>--split-sheets</c> name rule is stated over nine characters and the
    /// control range, and Excel's own sheet-name rule admits only four of the nine
    /// (<c>" &lt; &gt; |</c>) — so a package exercising the whole rule is one Excel would not have
    /// written, and <c>spec/fixtures/README.md</c> §4 wants an observed verdict from every workbook
    /// that is committed. The rows about the four Excel <em>does</em> admit are the same shape and
    /// share this entry point rather than splitting the clause across two kinds of fixture.
    /// </remarks>
    internal static byte[] BuildWithSheets(IReadOnlyList<ExportSheet> sheets) =>
        Package(sheets, activeTab: null, droppedSheetElement: false);

    /// <summary>The package for a sheet list, with or without OPEN-20's dropped element.</summary>
    /// <param name="sheets">The sheets the workbook declares by name.</param>
    /// <param name="activeTab">The <c>@activeTab</c> to state, or <see langword="null"/> to omit <c>bookViews</c>.</param>
    /// <param name="droppedSheetElement">Whether a nameless <c>sheet</c> element precedes them.</param>
    /// <returns>The package.</returns>
    private static byte[] Package(
        IReadOnlyList<ExportSheet> sheets,
        int? activeTab,
        bool droppedSheetElement)
    {
        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(sheets)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheets, activeTab, droppedSheetElement)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels(sheets)),
            ZipEntrySpec.Text("xl/styles.xml", StylesPart()),
        };

        for (int index = 0; index < sheets.Count; index++)
        {
            entries.Add(ZipEntrySpec.Text(WorksheetPartName(index), WorksheetPart(sheets[index])));
        }

        return ZipBuilder.BuildStored(entries);
    }

    /// <summary>The package-relative name of the nth sheet's part.</summary>
    /// <param name="index">The sheet's position in the workbook.</param>
    /// <returns>The part name.</returns>
    private static string WorksheetPartName(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{index + 1}.xml");

    private static string ContentTypes(IReadOnlyList<ExportSheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append(Declaration);
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/workbook.xml" ContentType="{WorkbookType}"/>""");

        for (int index = 0; index < sheets.Count; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/{WorksheetPartName(index)}" ContentType="{WorksheetType}"/>""");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/styles.xml" ContentType="{StylesType}"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""{Declaration}<Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string WorkbookRels(IReadOnlyList<ExportSheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append(Declaration);
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationships}">""");

        for (int index = 0; index < sheets.Count; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{index + 1}" Type="{Relationships}/worksheet" Target="worksheets/sheet{index + 1}.xml"/>""");
        }

        // After the sheets, so the ids the sheet list cites are 1..N and the styles part takes the
        // next one — the numbering a desktop Excel writes and the one the sheet list assumes.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets.Count + 1}" Type="{Relationships}/styles" Target="styles.xml"/>""");

        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string WorkbookPart(
        IReadOnlyList<ExportSheet> sheets,
        int? activeTab,
        bool droppedSheetElement)
    {
        var xml = new StringBuilder();
        xml.Append(Declaration);
        xml.Append(CultureInfo.InvariantCulture, $"""<workbook xmlns="{Main}" xmlns:r="{Relationships}">""");

        // CT_Workbook's sequence puts bookViews before sheets. The attribute is written only for the
        // fixture whose subject it is, so the other two state the schema's own default by omitting
        // it — which is also what makes them a control for the flag.
        if (activeTab is { } tab)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<bookViews><workbookView activeTab="{tab}"/></bookViews>""");
        }

        xml.Append("<sheets>");

        // OPEN-20's dropped element, for the one caller that asks for it: no @name, so the reader
        // drops it, reports it, and leaves position 0 standing. Everything below shifts by one
        // position and by nothing else — the parts, the relationship ids and the @sheetIds are the
        // committed fixture's, because what this variant changes is which POSITION each sheet holds.
        int offset = droppedSheetElement ? 1 : 0;
        if (droppedSheetElement)
        {
            xml.Append("<sheet/>");
        }

        for (int index = 0; index < sheets.Count; index++)
        {
            ExportSheet sheet = sheets[index];
            string state = sheet.State is null
                ? string.Empty
                : string.Create(CultureInfo.InvariantCulture, $""" state="{sheet.State}" """).TrimEnd();

            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{Escape(sheet.Name)}" sheetId="{index + 1}"{state} r:id="rId{index + 1}"/>""");
        }

        xml.Append("</sheets>");

        // CT_Workbook's sequence puts definedNames after sheets; a name written before them is a
        // package Excel repairs rather than opens.
        if (sheets.Any(static sheet => sheet.PrintArea is not null))
        {
            xml.Append("<definedNames>");
            for (int index = 0; index < sheets.Count; index++)
            {
                if (sheets[index].PrintArea is not { } area)
                {
                    continue;
                }

                // @localSheetId is the sheet's POSITION in the sheet list, which is the index of
                // this loop — plus the dropped element's place when there is one — and never a
                // lookup by value: two sheets could carry identical specs, and a name bound to the
                // wrong one prints the wrong rectangle (FS-01 §4.6).
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<definedName name="_xlnm.Print_Area" localSheetId="{index + offset}">{Escape(area)}</definedName>""");
            }

            xml.Append("</definedNames>");
        }

        xml.Append("</workbook>");
        return xml.ToString();
    }

    private static string WorksheetPart(ExportSheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append(Declaration);
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");

        // CT_Worksheet's sequence, and CT_SheetViews' requirement of at least one sheetView — an
        // empty element is one of the two accidents that made PARSE/defined-names-print a package
        // Excel refused (spec/fixtures/README.md §3).
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<dimension ref="A1:{ColumnName(Columns)}{Math.Max(sheet.Rows, 1).ToString(CultureInfo.InvariantCulture)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append("<sheetData>");

        for (int row = 1; row <= sheet.Rows; row++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}">""");
            for (int column = 1; column <= Columns; column++)
            {
                // Inline strings rather than a shared-string table: one fewer part, and the text is
                // then readable in the committed bytes, which is what a fixture README can point at.
                // The text names its own cell, so a page rendered from the wrong sheet or the wrong
                // rectangle is legible as such rather than as a page of identical filler.
                string address = string.Create(CultureInfo.InvariantCulture, $"{ColumnName(column)}{row}");
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{address}" t="inlineStr"><is><t>{Escape(sheet.Name)} {address}</t></is></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData></worksheet>");
        return xml.ToString();
    }

    /// <summary>The A1 column letters for a 1-based column index, for the four these fixtures use.</summary>
    private static string ColumnName(int column) => ((char)('A' + column - 1)).ToString();

    /// <summary>
    /// The smallest style part FS-01 §6 reads: one font, one fill pair, one border, one format.
    /// </summary>
    /// <remarks>
    /// <c>fills</c> declares two because the schema's own convention reserves index 0 for
    /// <c>none</c> and index 1 for <c>gray125</c>, and a workbook with one fill is one Excel
    /// repairs. Nothing here is under test: these fixtures are about which sheets and which
    /// rectangles print, not about how a cell looks.
    /// </remarks>
    private static string StylesPart() =>
        $"""{Declaration}<styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

    /// <summary>XML text, for a sheet name that may carry any of it.</summary>
    /// <param name="text">The name as the model will hold it.</param>
    /// <returns>The escaped text.</returns>
    /// <remarks>
    /// <b>The tab is a character reference and not a literal</b>, which is not decoration: XML 1.0
    /// §3.3.3 normalises a literal <c>#x9</c> in an <em>attribute</em> value to a space, so a sheet
    /// name written with a real tab would reach the reader as one carrying a space and FS-10 §2's
    /// "each character below U+0020" clause would be asserted against a character that is not below
    /// U+0020. A character reference is replaced by the character itself and normalised no further,
    /// so it survives. The other control characters have no escape at all in XML 1.0 and are
    /// therefore not reachable from a well-formed package.
    /// </remarks>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("\t", "&#9;", StringComparison.Ordinal);

    private const string Declaration = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string StylesType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";
}
