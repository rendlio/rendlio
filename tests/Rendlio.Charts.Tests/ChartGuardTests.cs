using System.Text;
using System.Xml;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The boundary FS-05 §12 draws around its own <b>W4020</b>: the pass catches
/// <see cref="XmlException"/> and nothing else, so FS-12's container guards travel out of it
/// unchanged — and a <c>chart</c> relationship that reaches no part is skipped rather than opened.
/// </summary>
/// <remarks>
/// <para><b>Why these are chart arms and not a second copy of <c>PartReaderTests</c>.</b> Before
/// §12 a chart part was <see cref="PartReadMode.Recorded"/> and its bytes were never opened, so a
/// hostile chart part reached no <see cref="XmlReader"/> at all. §12 opens it, and that puts the
/// ChartML pass on the path between the hardened reader and the caller for the first time —
/// <c>ChartParts.Pass.Run</c>'s <c>catch (XmlException)</c> is the new frame in that path.
/// Widening that catch by one word turns a refused DOCTYPE (<b>W8009</b>, <c>invalid-input</c>,
/// exit 3) into a W4020 note on a run that continues to exit 2: a security finding downgraded to a
/// chart warning, with the shipped guard still in place and nothing red. These arms are what stands
/// on it, and <c>tools/zoo-sweep</c> — which this change also pointed at the stage — carries no
/// chart part in its battery to find it.</para>
/// <para><b>The positive control is in the sibling class.</b>
/// <c>ChartPartsTests.A_malformed_part_reports_its_position_and_keeps_what_it_had_already_read</c>
/// breaks well-formedness in the same position and <em>is</em> caught, becoming W4020's detail. So
/// the escapes asserted below are the classification working rather than the pass failing to run,
/// and each arm re-states its own non-vacuity leg besides.</para>
/// </remarks>
public sealed class ChartGuardTests
{
    [Fact]
    public void A_DOCTYPE_in_a_chart_part_stays_FS_12s_W8009_and_is_not_relabelled_W4020()
    {
        // §12, verbatim: "The pass catches only XmlException; FS-12's container guards travel
        // unchanged (a DOCTYPE is W8009 ...)". DtdProcessing.Prohibit refuses the DOCTYPE with an
        // XmlException, which GuardedXmlReader.Read reclassifies from the prolog bytes before
        // handing it on — so what arrives at Pass.Run is an InvalidContainerException, and the
        // whole claim is that the pass's catch does not see it.
        InvalidContainerException fault = Should.Throw<InvalidContainerException>(() => ChartRun.Detect(
            $"""<!DOCTYPE chartSpace [<!ENTITY xxe "gotcha">]><c:chartSpace xmlns:c="{ChartParts.ChartNamespace}"><c:chart><c:plotArea><c:layout/><c:pieChart><c:ser/></c:pieChart></c:plotArea></c:chart></c:chartSpace>"""));

        fault.Fault.Code.ShouldBe(SecurityWarnings.DtdProhibited);
        fault.Fault.Terminal.ShouldBe(TerminalCondition.InvalidInput);
        fault.Fault.ExitCode.ShouldBe(3);

        // Non-vacuity: the same markup without the DOCTYPE is read to the end and yields the two
        // constructs it carries, so the throw above is the guard and not the shape of the part.
        ChartDetection clean = ChartRun.Detect(
            $"""<c:chartSpace xmlns:c="{ChartParts.ChartNamespace}"><c:chart><c:plotArea><c:layout/><c:pieChart><c:ser/></c:pieChart></c:plotArea></c:chart></c:chartSpace>""");

        clean.Failure.ShouldBeNull();
        clean.Constructs.ShouldBe([ChartConstruct.Pie, ChartConstruct.SeriesColors]);
    }

    [Fact]
    public void A_depth_breach_in_a_chart_part_stays_FS_12s_resource_limit()
    {
        // The other half of §12's sentence, and the other exit code: a quantitative breach is
        // exit 4, not the exit 3 a structural one gives and not the exit 2 a W4020 run ends on.
        // Nested past the SHIPPED default rather than a lowered one, so the arm is about the
        // configuration the engine really runs under.
        const int Levels = 200;

        var deep = new StringBuilder($"""<c:chartSpace xmlns:c="{ChartParts.ChartNamespace}">""");
        for (int level = 0; level < Levels; level++)
        {
            deep.Append("<c:x>");
        }

        for (int level = 0; level < Levels; level++)
        {
            deep.Append("</c:x>");
        }

        deep.Append("</c:chartSpace>");

        // The markup has to out-nest the limit for the arm to mean anything, and the limit is a
        // number somebody else owns — so it is read rather than assumed.
        Levels.ShouldBeGreaterThan(
            ResourceLimits.Defaults.MaxXmlDepth,
            "the markup below no longer breaches the shipped depth limit");

        ResourceLimitException fault =
            Should.Throw<ResourceLimitException>(() => ChartRun.Detect(deep.ToString()));

        fault.Kind.ShouldBe(LimitKind.XmlDepth);
        fault.Fault.Code.ShouldBe(SecurityWarnings.XmlDepthExceeded);
        fault.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        fault.Fault.ExitCode.ShouldBe(4);
    }

    [Theory]
    [InlineData("</a:t><a:t>")]
    [InlineData("<!-- cut -->")]
    [InlineData("]]><![CDATA[")]
    public void A_title_run_in_pieces_is_held_to_the_string_cap_as_one_string(string cut)
    {
        // A run's text is one string however many elements, comments and CDATA sections it is written in
        // (FS-12 §4 item 3). At the cap it is read whole, and one character more ends the run.
        int cap = ResourceLimits.Defaults.MaxStringLength;

        ChartRun.Model(Titled(cap)).ShouldNotBeNull().Title.ShouldNotBeNull().Runs.ShouldNotBeNull()
            .ShouldHaveSingleItem().Text.ShouldBe(new string('t', cap));

        ResourceLimitException fault = Should.Throw<ResourceLimitException>(() => ChartRun.Model(Titled(cap + 1)));

        fault.Kind.ShouldBe(LimitKind.StringLength);
        fault.Fault.Code.ShouldBe(SecurityWarnings.StringTooLong);
        fault.Fault.ExitCode.ShouldBe(4);

        string Titled(int length)
        {
            string text = string.Join(cut, new string('t', length).Chunk(1_000).Select(static piece => new string(piece)));
            string content = cut.Contains("CDATA", StringComparison.Ordinal) ? $"<![CDATA[{text}]]>" : text;
            return $"""<c:chartSpace xmlns:c="{ChartParts.ChartNamespace}" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>{content}</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea><c:pieChart><c:ser/></c:pieChart></c:plotArea></c:chart></c:chartSpace>""";
        }
    }

    [Fact]
    public void A_chart_relationship_whose_target_is_not_in_the_package_is_skipped()
    {
        // `part.Part is not { } entry` in ChartParts.DetectParts is the other half of the guard whose
        // `seen` half One_chart_part_two_graphic_frames_embed_is_one_chart pins. A `chart`
        // relationship pointing at a part the container does not hold is a REGISTERED type with an
        // unresolved target, so FS-01 §2's walk records a GraphPart with a null `Part` and reads
        // nothing: role Chart, no bytes. Without the guard `entry.Name` dereferences null and a
        // dangling arrow becomes exit 5.
        ChartRunResult run = ChartRun.Parts(
            (
                "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/></Types>"""),
            ("_rels/.rels", ChartRun.Rels(("rId1", "officeDocument", "xl/workbook.xml"))),
            (
                "xl/workbook.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", ChartRun.Rels(("rId1", "worksheet", "worksheets/sheet1.xml"))),
            (
                "xl/worksheets/sheet1.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData/></worksheet>"""),
            (
                "xl/worksheets/_rels/sheet1.xml.rels",
                ChartRun.Rels(("rId1", "drawing", "../drawings/drawing1.xml"))),
            ("xl/drawings/drawing1.xml", "<wsDr/>"),
            (
                "xl/drawings/_rels/drawing1.xml.rels",
                ChartRun.Rels(("rId1", "chart", "../charts/chart1.xml"))));

        // The non-vacuity leg: the stage really was handed a chart node, and it really has no part.
        // A graph that had dropped the relationship entirely would make the silence below prove
        // nothing about the guard.
        GraphPart chart = run.Graph.OfRole(PartRole.Chart).ToList().ShouldHaveSingleItem();
        chart.Part.ShouldBeNull();
        chart.Target.ShouldBe("xl/charts/chart1.xml");
        chart.External.ShouldBeFalse();

        // And §12 says nothing about a chart it never opened: no W4021 naming a part that is not
        // there, no W4020, and no F-CHT-* entry invented for bytes nobody read.
        run.All(ChartWarnings.ChartNotRendered).ShouldBeEmpty();
        run.All(ChartWarnings.ChartXmlMalformed).ShouldBeEmpty();
        run.ChartFeatureIds.ShouldBeEmpty();

        // The run finished, which is the whole point: a dangling arrow is not an internal error.
        run.Status.ShouldNotBe(ReportStatus.Error);
    }
}
