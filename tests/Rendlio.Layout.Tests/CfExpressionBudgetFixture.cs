using System.Globalization;
using System.Text;
using Rendlio.Harness;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/CF/expression-budget</c>: FS-04 §8's third cap seen from
/// the side that spends it, and the three numbers the fixture is.
/// </summary>
/// <remarks>
/// <para><b>Not one of <see cref="CfCapFixtures"/>' three, and deliberately so.</b> Those breach a
/// <em>published</em> cap — that is what makes each of them a hostile file — and this one breaches
/// nothing at the published caps: 5 × 20 is a hundred pairs against a ten-million budget. What it
/// is about is the <em>metering</em>, which is only observable when the cap is brought down to the
/// fixture rather than the fixture up to the cap. Folding it into that generator's <c>All</c> would
/// put it inside <c>CapFixtureTests.Each_fixture_is_over_one_cap_and_under_the_other_two</c>, where
/// it is false by construction.</para>
/// <para><b>Generated, and the <c>gen.json</c> is the fixture.</b> Not for size — this package is a
/// few kilobytes — but because everything the fixture claims is arithmetic over three numbers and a
/// cap, and none of the four is legible inside a ZIP container. It also could not be an
/// Excel-authored workbook: <see cref="RefusedRulePriority"/>'s whole job is to be a rule this
/// front refuses at collection, and desktop Excel repairs or declines a <c>cfvo</c> stating
/// <c>@val="150"</c> for a <c>percentile</c> rather than writing one. A generated fixture has no
/// committed bytes and so no <c>spec/excel-verdicts.json</c> row, which is the convention the three
/// <c>CF/cap-*</c> fixtures and the <c>SEC/</c> scale fixtures already follow.</para>
/// <para><b>Nothing here reads the engine or the registry.</b> The numbers below are written out;
/// the cap they are measured against comes from <c>ResourceLimits</c> at assertion time, lowered
/// there and not here. A generator that took its parameters from the limit it is meant to cross
/// could not falsify it — the same rule <see cref="CfCapFixtures"/> states.</para>
/// <para><b>No theme part and no <c>dxfs</c>.</b> The first for the reason
/// <c>spec/fixtures/README.md</c> §3 gives; the second because no rule here states a <c>@dxfId</c>.
/// This fixture is about which rules <em>run</em>, not about what they paint, and a rule with no
/// differential format records no <c>F-CF-dxf</c> occurrence to read past.</para>
/// </remarks>
internal static class CfExpressionBudgetFixture
{
    /// <summary>FS-04 §8's third cap, spent by rules an engine would evaluate.</summary>
    internal const string Fixture = "CF/expression-budget";

    /// <summary>The one sheet it declares.</summary>
    internal const string SheetName = "Budget";

    /// <summary>
    /// The <c>expression</c> rules, each over every populated cell. Five rather than one because
    /// the quantity §8 meters is a <em>product</em>: a single rule's spend is indistinguishable
    /// from a per-cell meter, and five make <see cref="Pairs"/> a number only the product explains.
    /// </summary>
    internal const int ExpressionRules = 5;

    /// <summary>
    /// The populated rows, all in column <c>A</c>. Twenty, so <see cref="Pairs"/> is a hundred —
    /// small enough that a reader can check the arithmetic and every count below by hand, which is
    /// the whole benefit of metering against a lowered cap rather than a published one.
    /// </summary>
    internal const int PopulatedRows = 20;

    /// <summary>
    /// The (rule × cell) pairs an engine would evaluate for this sheet: five rules over twenty
    /// cells. <b>Not</b> six over twenty — <see cref="RefusedRulePriority"/> is refused before the
    /// walk and spends nothing, and that difference is what the fixture exists to show.
    /// </summary>
    internal static int Pairs => ExpressionRules * PopulatedRows;

    /// <summary>
    /// The cap a test resolves to cross it: past twelve whole cells and short of the thirteenth.
    /// 60 = 12 × 5, so the breach lands on the first <c>expression</c> rule of row 13 and the pair
    /// that trips it is the 61st — a number with exactly one arithmetic explanation.
    /// </summary>
    /// <remarks>
    /// A <em>test-lowered</em> cap rather than a fixture sized to the published one, because the
    /// published one is ten million: a workbook breaching it with <c>expression</c> rules is
    /// <c>CF/cap-evaluations</c>' half-megabyte of repetition again, and the claim here is about
    /// which rules spend, not about how many. FS-12 §5's precedence is applied by the host, so the
    /// record arrives already resolved — which is what lets this be a number rather than a process
    /// environment.
    /// </remarks>
    internal const long LoweredCap = 60;

    /// <summary>
    /// The cells evaluated before the breach: <see cref="LoweredCap"/> ÷ <see cref="ExpressionRules"/>.
    /// </summary>
    internal static int CellsBeforeBreach => (int)(LoweredCap / ExpressionRules);

    /// <summary>
    /// The <c>@priority</c> of the rule this front refuses at collection — the highest, so every
    /// cell meets it first and a regression that let it spend would cost one unit per cell rather
    /// than hiding behind the rules above it.
    /// </summary>
    /// <remarks>
    /// <para><b>A <c>colorScale</c> whose first <c>cfvo</c> is a <c>percentile</c> at 150.</b>
    /// FS-04 §4 states <c>percentile(V, p)</c> as an index into the sorted values and states no
    /// range for <c>p</c>; outside 0–100 the index addresses no element, so the rule is refused
    /// with W2505 and counted <c>unsupported</c> against <c>F-CF-color-scale</c> (FS-04 Open 24).
    /// </para>
    /// <para><b>Why this rule and not an <c>expression</c> one.</b> FS-04's Fixtures row asks this
    /// fixture to show "a rule refused at preflight spending nothing at all", and FS-11 §3.3's
    /// preflight does not exist in this build — every <c>expression</c> rule here is refused by
    /// <c>CfMatcher</c> returning <see langword="false"/>, which happens <em>after</em> the meter
    /// and costs a unit. A cfvo refusal is the one refusal today's code already routes through the
    /// flag the evaluation loop tests <em>before</em> metering, so it is the mechanism that claim
    /// is about, available now. The layout child of RE-1153 puts the <c>expression</c> rules
    /// through the same flag; see the fixture's README.</para>
    /// </remarks>
    internal const int RefusedRulePriority = 1;

    /// <summary>The <c>@val</c> that refusal turns on — outside <c>percentile</c>'s 0–100.</summary>
    internal const int RefusedPercentile = 150;

    /// <summary>The <c>@sqref</c> every rule declares: the whole populated column.</summary>
    internal static string Sqref => string.Create(
        CultureInfo.InvariantCulture,
        $"A1:A{PopulatedRows}");

    /// <summary>
    /// The <c>expression</c> rules' conditions, in priority order — each one a comparison against
    /// the cell's own row, which states nothing on FS-11 §3.3's preflight list and nothing near
    /// §3.2's three structural limits.
    /// </summary>
    /// <remarks>
    /// <b>Evaluable on purpose.</b> This fixture's subject is what an evaluation <em>costs</em>, so
    /// a rule an arriving preflight would refuse would take itself out of the count and the
    /// fixture with it. Five different thresholds rather than five copies of one, so a build that
    /// collapsed identical rules would be visible as a changed rule count rather than as a changed
    /// budget.
    /// </remarks>
    internal static IReadOnlyList<string> Conditions { get; } =
        [.. Enumerable.Range(0, ExpressionRules).Select(static at => string.Create(
            CultureInfo.InvariantCulture,
            $"$A1>{at}"))];

    /// <summary>The fixture's container bytes.</summary>
    /// <returns>The <c>.xlsx</c> bytes.</returns>
    internal static byte[] Workbook() => ZipBuilder.Build(
        ZipEntrySpec.Text("[Content_Types].xml", ContentTypes()),
        ZipEntrySpec.Text("_rels/.rels", PackageRels()),
        ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart()),
        ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels()),
        ZipEntrySpec.Text("xl/worksheets/sheet1.xml", WorksheetPart()),
        ZipEntrySpec.Text("xl/styles.xml", StylesPart()));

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
    /// The smallest complete <c>styleSheet</c>: one font, the two fills every writer emits, one
    /// border and the <c>Normal</c> style. No <c>dxfs</c>, because no rule here claims one.
    /// </summary>
    private static string StylesPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

    /// <summary>
    /// The worksheet, in CT_Worksheet's element order. No <c>dimension</c>: the element is optional
    /// and FS-01 §3 ignores it, computing the used range from the cells — so writing one would put
    /// a number in the bytes that nothing reads.
    /// </summary>
    private static string WorksheetPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");

        // Ascending numbers, so the five conditions above match a different number of cells each
        // and none of them matches nothing — a rule that could never match would cost the same
        // budget and prove less.
        xml.Append("<sheetData>");
        for (int row = 1; row <= PopulatedRows; row++)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"""<row r="{row}"><c r="A{row}"><v>{row}</v></c></row>"""));
        }

        xml.Append("</sheetData>");

        // One block, every rule over the whole populated column: the third cap is a budget for the
        // SHEET, so every rule has to see every cell for the product to be the quantity metered.
        xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{Sqref}">""");
        xml.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="colorScale" priority="{RefusedRulePriority}"><colorScale><cfvo type="percentile" val="{RefusedPercentile}"/><cfvo type="max"/><color rgb="FFF8696B"/><color rgb="FF63BE7B"/></colorScale></cfRule>"""));

        for (int at = 0; at < ExpressionRules; at++)
        {
            xml.Append(string.Create(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="expression" priority="{RefusedRulePriority + 1 + at}"><formula>{Escape(Conditions[at])}</formula></cfRule>"""));
        }

        xml.Append("</conditionalFormatting>");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>XML element content for a condition stated unescaped above.</summary>
    /// <param name="text">The formula.</param>
    /// <returns>The escaped text.</returns>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
