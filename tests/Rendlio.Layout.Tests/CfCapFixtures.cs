using System.Globalization;
using System.Text;
using Rendlio.Harness;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/CF/cap-*</c>: the three workbooks FS-04 §8's caps are
/// asserted against, and the parameters each of them is.
/// </summary>
/// <remarks>
/// <para><b>Generated, not committed — the SEC precedent.</b> <c>spec/fixtures/SEC/cells-cap</c>
/// makes the argument these three inherit: the hostility <em>is</em> the parameters. "65 537 rules"
/// and "16 384 × 300 cells" are two numbers a reader checks against §8's caps, and each
/// fixture's <c>gen.json</c> puts them in front of that reader rather than freezing them inside
/// a ZIP container nobody will open. Two of the three are also megabytes of repetition, which is
/// not what a fixture tree is for.</para>
/// <para><b>Each fixture trips exactly one cap.</b> A workbook over two caps would pass whichever
/// the implementation happened to check first, and no assertion could tell which — so
/// <see cref="CapRules"/> stays far inside the domain and evaluation caps, <see cref="CapStats"/>
/// declares one rule, and <see cref="CapEvaluations"/> keeps every rule's domain at 20 000 cells.
/// <c>CapFixtureTests</c> asserts that separation from the fixture's own parsed model rather than
/// taking it on trust here.</para>
/// <para><b>Nothing here reads the engine.</b> The numbers below are §8's, written out; the caps
/// they are measured against come from <c>ResourceLimitRegistry</c> at assertion time. A generator
/// that derived its parameters from the limits it is meant to breach could not falsify them.</para>
/// <para><b>No theme part, and no <c>dxfs</c>.</b> The first for the reason
/// <c>spec/fixtures/README.md</c> §3 gives; the second because none of these rules states a
/// <c>@dxfId</c> — a §8 fixture is about which rules run, not about what they paint, and a rule
/// with no differential format records no <c>F-CF-dxf</c> occurrence to read past.</para>
/// </remarks>
internal static class CfCapFixtures
{
    /// <summary>FS-04 §8 — the cfRules-per-sheet cap, one rule past it.</summary>
    internal const string CapRules = "CF/cap-rules";

    /// <summary>FS-04 §8 — one rule whose statistics domain is past the cell cap.</summary>
    internal const string CapStats = "CF/cap-stats-domain";

    /// <summary>FS-04 §8 — a rule set whose (rule × cell) product is past the evaluation cap.</summary>
    internal const string CapEvaluations = "CF/cap-evaluations";

    /// <summary>The one sheet each of the three declares.</summary>
    internal const string SheetName = "Caps";

    /// <summary>
    /// The <c>@type</c> every rule of all three fixtures declares; <see cref="RuleCountBlock"/>
    /// gives the reason it is this one.
    /// </summary>
    internal const string RuleType = "containsBlanks";

    /// <summary>
    /// <see cref="CapRules"/>'s rule count: FS-04 §8's 65 536 plus one, so exactly one rule is
    /// skipped and the report's <c>count</c> is a number with only one possible cause.
    /// </summary>
    internal const int RuleCount = 65_537;

    /// <summary>
    /// <see cref="CapRules"/>'s populated rows, all in column <c>A</c> — enough that the sheet has
    /// a used range for §4 to clip to, and no more: this fixture's subject is the rule count.
    /// </summary>
    internal const int RuleCountRows = 3;

    /// <summary>
    /// <see cref="CapStats"/>'s far corner, column <c>XFD</c> — the whole width of the grid.
    /// </summary>
    internal const int StatsColumns = 16_384;

    /// <summary>
    /// <see cref="CapStats"/>'s far corner row. 16 384 × 300 = 4 915 200 cells, 915 200 past §8's
    /// four-million cap and 45 084 800 short of FS-12 §5's fifty-million used-range cap — so the
    /// package reaches FS-04 at all, which a bigger rectangle would not.
    /// </summary>
    internal const int StatsRows = 300;

    /// <summary><see cref="CapEvaluations"/>'s rule count. Far inside §8's 65 536.</summary>
    internal const int EvaluationRules = 501;

    /// <summary><see cref="CapEvaluations"/>'s populated columns, <c>A</c> through <c>J</c>.</summary>
    internal const int EvaluationColumns = 10;

    /// <summary>
    /// <see cref="CapEvaluations"/>'s populated rows. 10 × 2 000 = 20 000 cells, and 501 rules over
    /// all of them is 10 020 000 (rule × cell) pairs — 20 000 past §8's ten-million cap. Every
    /// rule's own domain is those same 20 000 cells, which is 1/200th of the domain cap, so this
    /// workbook can only breach the third one.
    /// </summary>
    internal const int EvaluationRows = 2_000;

    /// <summary>Every fixture this generator writes.</summary>
    internal static IReadOnlyList<string> All => [CapRules, CapStats, CapEvaluations];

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

    /// <summary>A fixture's container bytes, built from the parameters above.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The <c>.xlsx</c> bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Workbook(string fixture) => ZipBuilder.Build(
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
        ZipEntrySpec.Text("_rels/.rels", PackageRels()),
        ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart()),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", WorksheetPart(fixture)),
        ZipEntrySpec.Text("xl/styles.xml", StylesPart()));

    /// <summary>The A1 column name of a one-based column index.</summary>
    /// <param name="column">The index, one-based.</param>
    /// <returns>Its bijective base-26 letters.</returns>
    /// <remarks>
    /// Written here rather than taken from <c>CellRef.ToA1</c> on purpose: this generator writes the
    /// bytes the engine is asserted against, and a fixture whose addresses came out of the code
    /// under test could not falsify that code's own addressing. The same rule
    /// <c>Rendlio.Harness.ZipBuilder</c> lives by.
    /// </remarks>
    internal static string ColumnName(int column)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(column, 1);

        var letters = new StringBuilder();
        for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
        {
            letters.Insert(0, (char)('A' + ((remaining - 1) % 26)));
        }

        return letters.ToString();
    }

    /// <summary>
    /// The <c>@sqref</c> a fixture's one <c>conditionalFormatting</c> block declares.
    /// </summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The A1 range, from <c>A1</c> to the far corner of the parameters above.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    /// <remarks>
    /// Written once and read by both the bytes and the assertion that holds each fixture's
    /// <c>gen.json</c> to this generator, so the range a reader finds in the fixture's declaration
    /// is the range the workbook carries rather than a second spelling of it.
    /// </remarks>
    internal static string SqrefOf(string fixture) => fixture switch
    {
        CapRules => Rectangle(1, RuleCountRows),
        CapStats => Rectangle(StatsColumns, StatsRows),
        CapEvaluations => Rectangle(EvaluationColumns, EvaluationRows),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown CF cap fixture."),
    };

    /// <summary>The A1 range from <c>A1</c> to a far corner.</summary>
    private static string Rectangle(int columns, int rows) => string.Create(
        CultureInfo.InvariantCulture,
        $"A1:{ColumnName(columns)}{rows}");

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

    private static string WorkbookPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{Relationships}"><sheets><sheet name="{SheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    /// <summary>
    /// The smallest <c>styleSheet</c> that is a complete one: one font, the two fills every writer
    /// emits, one border, and the <c>Normal</c> style. No <c>dxfs</c>, because no rule here claims
    /// one.
    /// </summary>
    private static string StylesPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

    private static string WorksheetPart(string fixture) => fixture switch
    {
        CapRules => Worksheet(RuleCountCells(), RuleCountBlock()),
        CapStats => Worksheet(StatsDomainCells(), StatsDomainBlock()),
        CapEvaluations => Worksheet(EvaluationCells(), EvaluationBlock()),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown CF cap fixture."),
    };

    /// <summary>
    /// The worksheet part, in CT_Worksheet's element order — <c>sheetViews</c>, <c>sheetData</c>,
    /// <c>conditionalFormatting</c>.
    /// </summary>
    /// <remarks>
    /// No <c>dimension</c>: the element is optional, FS-01 §3 ignores it and computes the used
    /// range from the cells, and writing one would put a number in the bytes that nothing here
    /// reads. That is exactly why <see cref="StatsDomainCells"/> puts a real cell in the far corner
    /// rather than declaring a big rectangle and leaving it empty — both fixture READMEs quote the
    /// XML this method emits, so the declaration and the bytes say the same thing.
    /// </remarks>
    private static string Worksheet(string sheetData, string conditionalFormatting)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append("<sheetData>");
        xml.Append(sheetData);
        xml.Append("</sheetData>");
        xml.Append(conditionalFormatting);
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// <see cref="RuleCountRows"/> numbers in column <c>A</c>, so the sheet has a used range for §4
    /// to clip to.
    /// </summary>
    private static string RuleCountCells()
    {
        var xml = new StringBuilder();
        for (int row = 1; row <= RuleCountRows; row++)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"""<row r="{row}"><c r="A{row}"><v>{row}</v></c></row>"""));
        }

        return xml.ToString();
    }

    /// <summary>
    /// <see cref="RuleCount"/> <c>containsBlanks</c> rules over <c>A1:A3</c>, priorities ascending.
    /// </summary>
    /// <remarks>
    /// <c>containsBlanks</c> because it is the cheapest rule FS-04 §5 has that this front evaluates
    /// — a predicate on the cached value, no operand, no statistics slot, no <c>@dxfId</c>. The
    /// three cells hold numbers, so none of the rules matches and the fixture's subject is the
    /// count and nothing else. Priorities are distinct and ascending, so §3 step 2's sort leaves
    /// document order intact and "the last rule is the skipped one" is a fact rather than a
    /// tie-break.
    /// </remarks>
    private static string RuleCountBlock()
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{SqrefOf(CapRules)}">""");
        for (int priority = 1; priority <= RuleCount; priority++)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="{RuleType}" priority="{priority}"><formula>LEN(TRIM(A1))=0</formula></cfRule>"""));
        }

        xml.Append("</conditionalFormatting>");
        return xml.ToString();
    }

    /// <summary>
    /// Two cells, <c>A1</c> and the far corner — the shape <c>SEC/cells-cap</c> uses, and for the
    /// same reason: FS-01 §3 ignores <c>dimension</c> and computes the used range from actual
    /// cells, so a big rectangle with nothing in it has a domain of nothing.
    /// </summary>
    private static string StatsDomainCells() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<row r="1"><c r="A1"><v>1</v></c></row><row r="{StatsRows}"><c r="{ColumnName(StatsColumns)}{StatsRows}"><v>2</v></c></row>""");

    /// <summary>One rule over the whole rectangle those two cells span.</summary>
    private static string StatsDomainBlock() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<conditionalFormatting sqref="{SqrefOf(CapStats)}"><cfRule type="{RuleType}" priority="1"><formula>LEN(TRIM(A1))=0</formula></cfRule></conditionalFormatting>""");

    /// <summary><see cref="EvaluationRows"/> rows of <see cref="EvaluationColumns"/> numbers.</summary>
    private static string EvaluationCells()
    {
        var xml = new StringBuilder();
        for (int row = 1; row <= EvaluationRows; row++)
        {
            xml.Append(string.Create(CultureInfo.InvariantCulture, $"""<row r="{row}">"""));
            for (int column = 1; column <= EvaluationColumns; column++)
            {
                xml.Append(string.Create(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{ColumnName(column)}{row}"><v>1</v></c>"""));
            }

            xml.Append("</row>");
        }

        return xml.ToString();
    }

    /// <summary><see cref="EvaluationRules"/> rules, every one of them over every populated cell.</summary>
    private static string EvaluationBlock()
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="{SqrefOf(CapEvaluations)}">""");
        for (int priority = 1; priority <= EvaluationRules; priority++)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="{RuleType}" priority="{priority}"><formula>LEN(TRIM(A1))=0</formula></cfRule>"""));
        }

        xml.Append("</conditionalFormatting>");
        return xml.ToString();
    }
}
