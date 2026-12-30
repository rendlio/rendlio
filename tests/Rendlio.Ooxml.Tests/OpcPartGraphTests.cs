using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §2 — the part graph: relationship-type classification, the W1003/W1004/W1005/W1009
/// paths, the §1.1 main-part content-type list, and <c>docProps/core.xml</c>.
/// </summary>
public sealed class OpcPartGraphTests
{
    private const string ThemeType =
        "application/vnd.openxmlformats-officedocument.theme+xml";

    public static TheoryData<string, PartRole> RelationshipRoles => new()
    {
        { "worksheet", PartRole.Worksheet },
        { "sharedStrings", PartRole.SharedStrings },
        { "styles", PartRole.Styles },
        { "theme", PartRole.Theme },
        { "vmlDrawing", PartRole.VmlDrawing },
        { "externalLink", PartRole.ExternalLink },
        { "connections", PartRole.Connections },
        { "pivotCacheDefinition", PartRole.PivotCacheDefinition },
        { "customXml", PartRole.CustomXml },
        { "comments", PartRole.Comments },
        { "table", PartRole.Table },
        { "oleObject", PartRole.EmbeddedObject },
        { "control", PartRole.EmbeddedObject },
        { "package", PartRole.EmbeddedObject },
        { "chartsheet", PartRole.Chartsheet },
        { "calcChain", PartRole.CalcChain },
    };

    public static TheoryData<string> AcceptedMainPartTypes => new()
    {
        MainPartContentTypes.Workbook,
        MainPartContentTypes.Template,
        MainPartContentTypes.MacroEnabledWorkbook,
        MainPartContentTypes.MacroEnabledTemplate,
    };

    [Fact]
    public void Roles_come_from_the_relationship_type_not_from_the_part_name()
    {
        // §2: "never by hard-coded part names — part names below are the conventional locations
        // only". Nothing here is named conventionally, so a name-matching implementation finds
        // nothing at all.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/spreadsheet/main.xml", TestPackage.WorkbookType),
                ("/data/tab-one.xml", TestPackage.WorksheetType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("pkg1", "officeDocument", "spreadsheet/main.xml"))),
            ("spreadsheet/main.xml", TestPackage.Workbook()),
            ("spreadsheet/_rels/main.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "../data/tab-one.xml"),
                Rel.Office("rId2", "styles", "../data/look.xml"))),
            ("data/tab-one.xml", TestPackage.Worksheet()),
            ("data/look.xml", "<styleSheet/>"));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.Workbook.ShouldNotBeNull().Target.ShouldBe("spreadsheet/main.xml");
        graph.OfRole(PartRole.Worksheet).ShouldHaveSingleItem().Target.ShouldBe("data/tab-one.xml");
        graph.OfRole(PartRole.Styles).ShouldHaveSingleItem().Target.ShouldBe("data/look.xml");
        result.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(RelationshipRoles))]
    public void Each_listed_relationship_type_confers_its_role(string suffix, PartRole role)
    {
        GraphRunResult result = GraphRun.Build(TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", suffix, "target.xml")],
            ("xl/target.xml", "<any/>")));

        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        GraphPart part = graph.OfRole(role).ShouldHaveSingleItem();
        part.Target.ShouldBe("xl/target.xml");
        part.Part.ShouldNotBeNull();

        // A type FS-01 §2 lists is never W1009, whichever of the two tables it comes from.
        result.Has(ParseWarnings.UnknownPart).ShouldBeFalse();
    }

    [Fact]
    public void An_unrecognised_relationship_type_is_W1009_and_is_not_followed()
    {
        byte[] container = TestPackage.WithWorkbookRels(
            [new Rel("rId1", "http://example.invalid/relationships/mystery", "mystery.xml")],
            ("xl/mystery.xml", "<any/>"),
            ("xl/_rels/mystery.xml.rels", TestPackage.Rels(
                Rel.Office("rIdX", "worksheet", "should-not-be-followed.xml"))));

        GraphRunResult result = GraphRun.Build(container);

        ReportWarning warning = result.Warning(ParseWarnings.UnknownPart);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Unknown part ignored: xl/mystery.xml.");

        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.OfRole(PartRole.Unknown).ShouldHaveSingleItem();

        // Not followed: had the walk read the unknown part's own relationships it would have
        // discovered a worksheet, and a missing worksheet target is a hard W1003.
        graph.OfRole(PartRole.Worksheet).ShouldBeEmpty();
    }

    [Fact]
    public void An_ordinary_Excel_package_is_silent_about_its_housekeeping_parts()
    {
        // §2.4, and the inversion of what this test asserted while FS-01 OPEN-14 was open.
        // Excel writes docProps/app.xml through the extended-properties relationship in every
        // file it saves — 768 of 768 in OPEN-14's population measurement — and §2 listed no row
        // for it, so the literal rule made "Unknown part ignored: docProps/app.xml." the headline
        // of a perfect conversion of an empty workbook. §2.4 gives the type a PartRole recorded
        // silently, on the calcChain precedent: the part carries nothing a page renders from.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/docProps/app.xml", "application/vnd.openxmlformats-officedocument.extended-properties+xml"))),
            ("_rels/.rels", TestPackage.Rels(
                Rel.Office("rId1", "officeDocument", "xl/workbook.xml"),
                Rel.Office("rId2", "extended-properties", "docProps/app.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()),
            ("docProps/app.xml", "<Properties/>"));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.Warnings.ShouldBeEmpty();
        result.ExitCode.ShouldBe(0);
        result.Status.ShouldBe(ReportStatus.Success);

        // Silent, but not invisible: the part is in the graph under its role, which is what
        // separates §2.4 from deleting the relationship. The walk still accounts for every arrow.
        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.OfRole(PartRole.Housekeeping).ShouldHaveSingleItem().Target.ShouldBe("docProps/app.xml");
        graph.OfRole(PartRole.Unknown).ShouldBeEmpty();
    }

    [Theory]
    // §2.4's housekeeping rows, one per distinct shape the table has: the type every Excel file
    // carries, the one 44% of them carry, a package-prefixed one, and two Microsoft-extension
    // ones — the last being the sensitivity label whose LabelInfo part named itself in the
    // W1009 flood OPEN-14 recorded.
    [InlineData("extended-properties", "docProps/app.xml")]
    [InlineData("printerSettings", "xl/printerSettings/printerSettings1.bin")]
    [InlineData("custom-properties", "docProps/custom.xml")]
    [InlineData("sheetMetadata", "xl/metadata.xml")]
    [InlineData("xmlMaps", "xl/xmlMaps.xml")]
    public void A_housekeeping_relationship_is_recorded_and_never_warned_about(string suffix, string target) =>
        HousekeepingIsSilent(RelationshipRegistry.OfficeDocumentPrefix + suffix, target);

    [Theory]
    [InlineData("http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail", "docProps/thumbnail.jpeg")]
    [InlineData("http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels", "docMetadata/LabelInfo.xml")]
    [InlineData("http://schemas.microsoft.com/office/2007/relationships/slicerCache", "xl/slicerCaches/slicerCache1.xml")]
    public void A_non_office_prefixed_housekeeping_relationship_is_recorded_and_never_warned_about(
        string type,
        string target) =>
        HousekeepingIsSilent(type, target);

    [Theory]
    // §2.4's other half: recorded, not housekeeping. Each changes what prints and each belongs to
    // a module that has not landed, so the graph holds it under a role that says so — W1009 would
    // claim FS-01 has never seen a SmartArt diagram.
    [InlineData("themeOverride", "xl/theme/themeOverride1.xml")]
    [InlineData("diagramData", "xl/diagrams/data1.xml")]
    [InlineData("diagramLayout", "xl/diagrams/layout1.xml")]
    [InlineData("diagramColors", "xl/diagrams/colors1.xml")]
    [InlineData("diagramQuickStyle", "xl/diagrams/quickStyle1.xml")]
    public void A_deferred_relationship_is_recorded_under_its_own_role_rather_than_warned_about(
        string suffix,
        string target)
    {
        GraphRunResult result = ReadFromWorkbook(RelationshipRegistry.OfficeDocumentPrefix + suffix, target);

        result.Fault.ShouldBeNull();
        result.Warnings.ShouldBeEmpty();
        result.ExitCode.ShouldBe(0);

        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.OfRole(PartRole.DeferredToModule).ShouldHaveSingleItem().Target.ShouldBe(target);
        graph.OfRole(PartRole.Unknown).ShouldBeEmpty();
    }

    [Fact]
    public void A_ctrlProp_relationship_is_recorded_under_its_own_role_rather_than_the_deferred_one()
    {
        // §2.4's ctrlProp row used to sit in the theory above, under the shared deferred role. It
        // has its own now, because FS-03 §14 gave the drawing layer an id to report a form control
        // with (F-LAY-form-control) and GraphPart records a part's ROLE and not the relationship
        // type behind it — so a reporter that could not tell a ctrlProp from a diagramData could
        // report neither. The rest of the row is unchanged and asserted here to prove it: still
        // silent, still exit 0, still never PartRole.Unknown, and — pinned by
        // RelationshipRegistryTests.Detect_only_roles_are_the_ones_that_are_never_followed — still
        // never opened.
        GraphRunResult result = ReadFromWorkbook(
            RelationshipRegistry.OfficeDocumentPrefix + "ctrlProp",
            "xl/ctrlProps/ctrlProp1.xml");

        result.Fault.ShouldBeNull();
        result.Warnings.ShouldBeEmpty();
        result.ExitCode.ShouldBe(0);

        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.OfRole(PartRole.FormControl).ShouldHaveSingleItem().Target.ShouldBe("xl/ctrlProps/ctrlProp1.xml");
        graph.OfRole(PartRole.DeferredToModule).ShouldBeEmpty();
        graph.OfRole(PartRole.Unknown).ShouldBeEmpty();
    }

    [Theory]
    // The control arm for every row above: §2.4 reserves W1009 for a type nobody has seen rather
    // than retiring it, so the silence has to be the registry's answer and not the graph's.
    // Without this, a change that dropped W1009 outright would pass them all.
    [InlineData("http://schemas.example.invalid/2026/relationships/nothing-has-this", "xl/mystery.xml")]

    // And the four types §2.4 measured, could reach, and deliberately did NOT classify — FS-01
    // OPEN-39. Their W1009 is a decision rather than an oversight: `richValueRel` backs images
    // placed *in cells*, which do print, so the family is neither housekeeping nor any landed
    // module's. Real URIs rather than a synthetic one, because what the row asserts is that these
    // particular types are still unclassified; answering OPEN-39 reddens exactly this list.
    [InlineData("http://schemas.microsoft.com/office/2022/10/relationships/richValueRel", "xl/richData/richValueRel.xml")]
    [InlineData("http://schemas.microsoft.com/office/2017/06/relationships/rdRichValue", "xl/richData/rdrichvalue.xml")]
    [InlineData("http://schemas.microsoft.com/office/2017/06/relationships/rdRichValueStructure", "xl/richData/rdrichvaluestructure.xml")]
    [InlineData("http://schemas.microsoft.com/office/2017/06/relationships/rdRichValueTypes", "xl/richData/rdRichValueTypes.xml")]

    // The two OPEN-14's ruling named that neither measurement produced. No row was written for a
    // URI nobody observed, so the documented fallback stands — and this is where that shows.
    [InlineData("http://schemas.openxmlformats.org/officeDocument/2006/relationships/revisionHeaders", "xl/revisions/revisionHeaders.xml")]
    [InlineData("http://schemas.openxmlformats.org/officeDocument/2006/relationships/volatileDependencies", "xl/volatileDependencies.xml")]
    public void A_type_the_registry_does_not_list_is_still_W1009(string type, string target)
    {
        GraphRunResult result = ReadFromWorkbook(type, target);

        result.Warning(ParseWarnings.UnknownPart).Severity.ShouldBe(WarningSeverity.Warn);
        result.ExitCode.ShouldBe(1);
        result.Graph.ShouldNotBeNull().OfRole(PartRole.Unknown).ShouldHaveSingleItem();
    }

    private static void HousekeepingIsSilent(string type, string target)
    {
        GraphRunResult result = ReadFromWorkbook(type, target);

        result.Fault.ShouldBeNull();
        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldBeEmpty();
        result.ExitCode.ShouldBe(0);

        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.OfRole(PartRole.Housekeeping).ShouldHaveSingleItem().Target.ShouldBe(target);
        graph.OfRole(PartRole.Unknown).ShouldBeEmpty();
    }

    private static GraphRunResult ReadFromWorkbook(string type, string target) => GraphRun.Build(
        TestPackage.WithWorkbookRels(
            [new Rel("rId1", type, RelativeToWorkbook(target))],
            (target, "<r/>")));

    // The workbook part sits in xl/, so a rels target naming a package-absolute path has to be
    // written relative to it — otherwise the part resolves to xl/docProps/app.xml and is absent.
    private static string RelativeToWorkbook(string target) =>
        target.StartsWith("xl/", StringComparison.Ordinal) ? target["xl/".Length..] : "../" + target;

    [Fact]
    public void Detect_only_parts_are_recorded_and_never_followed()
    {
        // §2.2: "never executed, never followed". The vbaProject part here has a relationships
        // part pointing at a worksheet; following it would both invent a sheet and, because the
        // target is absent, end the run at W1003.
        byte[] container = TestPackage.WithWorkbookRels(
            [new Rel("rId1", RelationshipRegistry.MicrosoftOfficePrefix + "2006/relationships/vbaProject", "vbaProject.bin")],
            ("xl/vbaProject.bin", "not xml at all"),
            ("xl/_rels/vbaProject.bin.rels", TestPackage.Rels(
                Rel.Office("rIdX", "worksheet", "ghost.xml"))));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        GraphPart vba = graph.OfRole(PartRole.VbaProject).ShouldHaveSingleItem();
        vba.ReadMode.ShouldBe(PartReadMode.Detected);
        graph.OfRole(PartRole.Worksheet).ShouldBeEmpty();

        // W1010 belongs to the reader that consumes the graph, not to the graph.
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Read_modes_follow_the_section_2_1_table()
    {
        GraphRunResult result = GraphRun.Build(TestPackage.WithWorkbookRels(
            [
                Rel.Office("rId1", "worksheet", "sheet.xml"),
                Rel.Office("rId2", "styles", "styles.xml"),
                Rel.Office("rId3", "theme", "theme.xml"),
                Rel.Office("rId4", "drawing", "drawing.xml"),
                Rel.Office("rId5", "chart", "chart.xml"),
                Rel.Office("rId6", "image", "image.png"),
            ],
            ("xl/sheet.xml", TestPackage.Worksheet()),
            ("xl/styles.xml", "<styleSheet/>"),
            ("xl/theme.xml", "<theme/>"),
            ("xl/drawing.xml", "<wsDr/>"),
            ("xl/chart.xml", "<chartSpace/>"),
            ("xl/image.png", "not really a png")));

        OpcPartGraph graph = GraphRun.Build(TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "sheet.xml")],
            ("xl/sheet.xml", TestPackage.Worksheet()))).Graph.ShouldNotBeNull();
        graph.OfRole(PartRole.Worksheet).ShouldHaveSingleItem().ReadMode.ShouldBe(PartReadMode.Streamed);

        OpcPartGraph full = result.Graph.ShouldNotBeNull();
        Mode(full, PartRole.Styles).ShouldBe(PartReadMode.FullyParsed);
        Mode(full, PartRole.Theme).ShouldBe(PartReadMode.FullyParsed);

        // Drawings are streamed since FS-03 §14 landed — DrawingReader opens the part for its
        // anchors. Media are still recorded at M1: present by id, bytes untouched.
        Mode(full, PartRole.Drawing).ShouldBe(PartReadMode.Streamed);
        Mode(full, PartRole.Image).ShouldBe(PartReadMode.Recorded);

        // A chart part is not: §2.1's row moved off `recorded` with FS-05 §12's detection and on
        // to `fully parsed` with §1-§2's model read, which materialises the ChartSpace the families
        // of §3 render from. The walk treats every mode identically — it skips only `Detected` — so
        // a chart's own .rels are followed either way, which is what keeps a chart-sourced picture
        // fill arriving as a PartRole.Image whose Source is the chart part.
        Mode(full, PartRole.Chart).ShouldBe(PartReadMode.FullyParsed);
    }

    [Fact]
    public void An_external_hyperlink_is_recorded_by_target_and_never_resolved()
    {
        byte[] container = TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "sheet.xml")],
            ("xl/sheet.xml", TestPackage.Worksheet()),
            ("xl/_rels/sheet.xml.rels", TestPackage.Rels(
                new Rel(
                    "rId9",
                    RelationshipRegistry.OfficeDocumentPrefix + "hyperlink",
                    "https://example.invalid/target",
                    External: true))));

        OpcPartGraph graph = GraphRun.Build(container).Graph.ShouldNotBeNull();

        GraphPart link = graph.OfRole(PartRole.Hyperlink).ShouldHaveSingleItem();
        link.External.ShouldBeTrue();
        link.Target.ShouldBe("https://example.invalid/target");
        link.Part.ShouldBeNull();
        link.ReadMode.ShouldBe(PartReadMode.MetadataOnly);
    }

    [Fact]
    public void A_relationship_id_resolves_against_the_part_that_declared_it()
    {
        // Two sheets each declaring "rId1" for a different drawing: the id alone is ambiguous,
        // so Related takes the source part too.
        byte[] container = TestPackage.WithWorkbookRels(
            [
                Rel.Office("rIdA", "worksheet", "sheet1.xml"),
                Rel.Office("rIdB", "worksheet", "sheet2.xml"),
            ],
            ("xl/sheet1.xml", TestPackage.Worksheet()),
            ("xl/sheet2.xml", TestPackage.Worksheet()),
            ("xl/_rels/sheet1.xml.rels", TestPackage.Rels(Rel.Office("rId1", "drawing", "d1.xml"))),
            ("xl/_rels/sheet2.xml.rels", TestPackage.Rels(Rel.Office("rId1", "drawing", "d2.xml"))),
            ("xl/d1.xml", "<wsDr/>"),
            ("xl/d2.xml", "<wsDr/>"));

        OpcPartGraph graph = GraphRun.Build(container).Graph.ShouldNotBeNull();

        graph.Related("xl/sheet1.xml", "rId1").ShouldNotBeNull().Target.ShouldBe("xl/d1.xml");
        graph.Related("xl/sheet2.xml", "rId1").ShouldNotBeNull().Target.ShouldBe("xl/d2.xml");
        graph.Related("xl/sheet1.xml", "rId404").ShouldBeNull();
        graph.Related(string.Empty, "rId1").ShouldNotBeNull().Role.ShouldBe(PartRole.Workbook);
    }

    [Fact]
    public void No_officeDocument_relationship_is_W1003_at_exit_3()
    {
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes()),
            ("_rels/.rels", TestPackage.Rels()));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);
        result.Warning(ParseWarnings.RequiredPartMissing).Message.ShouldContain("officeDocument");
    }

    [Fact]
    public void An_officeDocument_target_the_package_lacks_is_W1003_at_exit_3()
    {
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void A_missing_worksheet_target_is_W1003_at_exit_3()
    {
        // One of the three W1003 cases FS-01 §1.1's table names: "missing sheet target".
        GraphRunResult result = GraphRun.Build(
            TestPackage.WithWorkbookRels([Rel.Office("rId1", "worksheet", "worksheets/ghost.xml")]));

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);
        result.Warning(ParseWarnings.RequiredPartMissing).Message.ShouldContain("xl/worksheets/ghost.xml");
    }

    [Fact]
    public void A_missing_optional_target_is_recorded_rather_than_fatal()
    {
        // §1.1 lists the fatal absences explicitly; a theme that is declared and not present is
        // not one of them, so the graph records the absence and leaves the judgment to whoever
        // wanted the part.
        GraphRunResult result = GraphRun.Build(TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "theme", "theme/theme1.xml")]));

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(0);
        GraphPart theme = result.Graph.ShouldNotBeNull().OfRole(PartRole.Theme).ShouldHaveSingleItem();
        theme.IsMissing.ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(AcceptedMainPartTypes))]
    public void Every_accepted_main_part_content_type_parses(string contentType)
    {
        // §1.1: four accepted types, and "templates (.xltx/.xltm) are parsed identically to
        // workbooks" — so all four reach the same place.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", contentType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull(contentType);
        result.ExitCode.ShouldBe(0, contentType);
    }

    [Fact]
    public void An_xlsb_main_part_is_W1006_naming_the_binary_format()
    {
        // §1.1: ".xlsb → W1006 (error), result invalid-input, exit 3, refused before the part is
        // opened". Its own code rather than a W1003 variant — the part is present and identified.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.bin", MainPartContentTypes.BinaryWorkbook))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.bin"))),
            ("xl/workbook.bin", "binary workbook bytes"));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.BinaryWorkbookRefused);
        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);

        // W1003 is not merely un-faulted: it must not be in the report at all, or a consumer
        // matching on "required part missing" would still see the old shape beside the new one.
        result.Warnings
            .ShouldHaveSingleItem()
            .Message.ShouldBe("Binary .xlsb workbook: xl/workbook.bin; not supported — save as .xlsx and retry.");
    }

    [Fact]
    public void A_main_part_of_some_other_content_type_is_W1003()
    {
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", ThemeType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
        result.ExitCode.ShouldBe(3);

        // The generic branch must not claim the file is an .xlsb — asserted on the format name
        // rather than on a shared constant, because after §1.1 gave the refusal its own code there
        // is no shared constant left, and the claim that matters is the word a reader would see.
        result.Warning(ParseWarnings.RequiredPartMissing).Message.ShouldNotContain(".xlsb");
    }

    [Fact]
    public void A_main_part_with_no_declared_content_type_is_W1003()
    {
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes()),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()));

        GraphRun.Build(container).FaultCode.ShouldBe(ParseWarnings.RequiredPartMissing);
    }

    [Fact]
    public void A_strict_workbook_is_W1008_unsupported_at_exit_2()
    {
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook(OoxmlNamespaces.SpreadsheetMlStrict)),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()));

        GraphRunResult result = GraphRun.Build(container);

        // Content, not invalid input: no terminal fault, and the exit code comes from the
        // FS-09 §4 ladder seeing an unsupported occurrence.
        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);

        ReportWarning warning = result.Warning(ParseWarnings.StrictNamespace);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldBe("Strict Open XML workbook; not supported — save as Excel Workbook (.xlsx) and retry.");

        FeatureEntry entry = result.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_PARSE_StrictOoxml);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();

        // The occurrence's location, which FS-01 OPEN-12 is about: FS-09 §2's model is
        // (sheet, ref, objectId) and requires one of them, but a strict workbook cannot be read
        // far enough to know a sheet name, so the part name goes in objectId. OPEN-12 says this
        // spelling "stands and is asserted by" this test until the FS-09 owner settles it —
        // which is what the next three lines are. If the schema gains a `part` field, or
        // objectId's documented meaning is widened, this is the assertion that flags it.
        ReportLocation location = entry.Locations.ShouldHaveSingleItem();
        location.ObjectId.ShouldBe("xl/workbook.xml");
        location.Sheet.ShouldBeNull();
        location.Ref.ShouldBeNull();

        // The walk stopped: nothing downstream can act on a dialect it cannot read.
        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.StrictNamespace.ShouldBeTrue();
        graph.OfRole(PartRole.Worksheet).ShouldBeEmpty();
    }

    [Fact]
    public void A_package_with_the_strict_relationships_Excel_writes_is_W1008_and_nothing_else()
    {
        // The four package relationships of a workbook with a custom property that Excel 16.0.20625
        // saved as "Strict Open XML Spreadsheet": three of them are strict types and the core
        // properties are not. Before RE-1920 this was "Required part missing: workbook", with the
        // workbook itself named as an unknown part.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(
                new Rel("rId4", RelationshipRegistry.StrictOfficeDocumentPrefix + "customProperties", "docProps/custom.xml"),
                new Rel("rId3", RelationshipRegistry.StrictOfficeDocumentPrefix + "extendedProperties", "docProps/app.xml"),
                new Rel("rId2", RelationshipRegistry.PackagePrefix + "metadata/core-properties", "docProps/core.xml"),
                new Rel("rId1", RelationshipRegistry.StrictOfficeDocumentPrefix + "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook(OoxmlNamespaces.SpreadsheetMlStrict)));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(2);
        result.Warnings.ShouldHaveSingleItem().Code.ShouldBe(ParseWarnings.StrictNamespace);
        result.Features.ShouldHaveSingleItem().Id.ShouldBe(Features.F_PARSE_StrictOoxml);
        result.Graph.ShouldNotBeNull().StrictNamespace.ShouldBeTrue();
    }

    [Fact]
    public void A_transitional_workbook_is_not_flagged_strict()
    {
        GraphRunResult result = GraphRun.Build(TestPackage.WithWorkbookRels([]));

        result.Graph.ShouldNotBeNull().StrictNamespace.ShouldBeFalse();
        result.Has(ParseWarnings.StrictNamespace).ShouldBeFalse();
        result.Features.ShouldBeEmpty();
    }

    [Fact]
    public void Core_properties_yield_title_and_creator_and_nothing_else()
    {
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/docProps/core.xml", TestPackage.CorePropertiesType))),
            ("_rels/.rels", TestPackage.Rels(
                Rel.Office("rId1", "officeDocument", "xl/workbook.xml"),
                new Rel("rId2", RelationshipRegistry.PackagePrefix + "metadata/core-properties", "docProps/core.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()),
            ("docProps/core.xml", TestPackage.CoreProperties("Quarterly report", "A. Person")));

        GraphRunResult result = GraphRun.Build(container);

        OpcPartGraph graph = result.Graph.ShouldNotBeNull();
        graph.Properties.Title.ShouldBe("Quarterly report");
        graph.Properties.Creator.ShouldBe("A. Person");
        graph.Properties.IsEmpty.ShouldBeFalse();
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_absent_core_properties_part_leaves_the_properties_empty()
    {
        OpcPartGraph graph = GraphRun.Build(TestPackage.WithWorkbookRels([])).Graph.ShouldNotBeNull();

        graph.Properties.ShouldBe(DocProperties.Empty);
        graph.Properties.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_core_properties_part_with_neither_element_leaves_the_properties_empty()
    {
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/docProps/core.xml", TestPackage.CorePropertiesType))),
            ("_rels/.rels", TestPackage.Rels(
                Rel.Office("rId1", "officeDocument", "xl/workbook.xml"),
                new Rel("rId2", RelationshipRegistry.PackagePrefix + "metadata/core-properties", "docProps/core.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()),
            ("docProps/core.xml", TestPackage.CoreProperties(null, null)));

        GraphRun.Build(container).Graph.ShouldNotBeNull().Properties.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_malformed_workbook_part_is_W1004_at_exit_3()
    {
        // Malformed at the root, which is the part of workbook.xml the graph reads.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", "<workbook xmlns=\"unterminated"));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.MalformedRequiredPart);
        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);
        result.Warning(ParseWarnings.MalformedRequiredPart).Message.ShouldContain("xl/workbook.xml");
    }

    [Fact]
    public void Markup_past_the_workbook_root_is_not_the_graphs_to_validate()
    {
        // The graph reads exactly one thing out of workbook.xml: the root element's namespace
        // (§2.3). Everything after it belongs to the workbook model (§4), which reads the same
        // part as Required and so raises W1004 there. Pinned deliberately: re-reading the whole
        // part here to fail a little earlier would duplicate the next stage's work and charge
        // the run twice against the FS-12 §5 uncompressed-total cap.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml",
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.Graph.ShouldNotBeNull().StrictNamespace.ShouldBeFalse();
    }

    [Fact]
    public void A_malformed_content_types_part_is_W1004_at_exit_3()
    {
        // Neither of §1.4's two example lists names [Content_Types].xml, but its optional branch
        // is defined by its consequence — "the part is skipped, conversion continues" — and that
        // is not available for the part that types every other one.
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", "<Types><Default></Types>"),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.MalformedRequiredPart);
        result.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void A_malformed_worksheet_relationships_part_is_W1005_and_the_run_continues()
    {
        // A sheet's relationships carry only optional targets — hyperlinks and drawings — so
        // losing them is a warning, not the end of the conversion.
        byte[] container = TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "sheet.xml")],
            ("xl/sheet.xml", TestPackage.Worksheet()),
            ("xl/_rels/sheet.xml.rels", "<Relationships><Relationship></Relationships>"));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(1);
        result.Status.ShouldBe(ReportStatus.Warnings);

        ReportWarning warning = result.Warning(ParseWarnings.MalformedOptionalPart);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Malformed XML in optional part xl/_rels/sheet.xml.rels; part skipped.");

        // The sheet itself survived the loss of its relationships.
        result.Graph.ShouldNotBeNull().OfRole(PartRole.Worksheet).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_malformed_core_properties_part_is_W1005_and_the_run_continues()
    {
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/docProps/core.xml", TestPackage.CorePropertiesType))),
            ("_rels/.rels", TestPackage.Rels(
                Rel.Office("rId1", "officeDocument", "xl/workbook.xml"),
                new Rel("rId2", RelationshipRegistry.PackagePrefix + "metadata/core-properties", "docProps/core.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels()),
            ("docProps/core.xml", "<coreProperties><dc:title></coreProperties>"));

        GraphRunResult result = GraphRun.Build(container);

        result.Fault.ShouldBeNull();
        result.Warning(ParseWarnings.MalformedOptionalPart).Message.ShouldContain("docProps/core.xml");
        result.Graph.ShouldNotBeNull().Properties.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void An_unhonoured_declared_encoding_in_a_required_part_is_W1004()
    {
        // §1.4: "Encodings honoured: UTF-8 (with or without BOM) and UTF-16; any other declared
        // encoding → W1004, exit 3."
        byte[] container = TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml",
                """<?xml version="1.0" encoding="windows-1252"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"/>"""));

        GraphRunResult result = GraphRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.MalformedRequiredPart);
        result.ExitCode.ShouldBe(3);
        result.Warning(ParseWarnings.MalformedRequiredPart).Message.ShouldContain("windows-1252");
    }

    [Fact]
    public void A_relationship_target_climbing_out_of_the_package_is_not_resolved()
    {
        // A relationship is not a licence to name something the container walk would have
        // refused (FS-12 §3.2). The arrow is recorded; it points at nothing.
        GraphRunResult result = GraphRun.Build(TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "theme", "../../../etc/passwd")]));

        result.Fault.ShouldBeNull();
        GraphPart theme = result.Graph.ShouldNotBeNull().OfRole(PartRole.Theme).ShouldHaveSingleItem();
        theme.IsMissing.ShouldBeTrue();
    }

    [Fact]
    public void Build_rejects_null_arguments()
    {
        using var stream = new MemoryStream(HostileFileFactory.BuildBenign(), writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(GuardedRun.Messages);

        Should.Throw<ArgumentNullException>(() => OpcPartGraph.Build(null!, governor, report));
        Should.Throw<ArgumentNullException>(() => OpcPartGraph.Build(package, null!, report));
        Should.Throw<ArgumentNullException>(() => OpcPartGraph.Build(package, governor, null!));
    }

    private static PartReadMode Mode(OpcPartGraph graph, PartRole role) =>
        graph.OfRole(role).ShouldHaveSingleItem().ReadMode;
}
