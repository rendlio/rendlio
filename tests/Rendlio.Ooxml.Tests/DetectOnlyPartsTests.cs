using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §2.2's part table, one row at a time: the relationship type, the warning it raises, and
/// the compat status it records.
/// </summary>
/// <remarks>
/// Every row of the FS table appears here, including the one the
/// <c>PARSE/detect-only-parts</c> fixture deliberately leaves out — an embedded object reports
/// <c>unsupported</c>, which would take that fixture off its exit-1 claim. A table part has a row
/// there and none here: <see cref="TableReader"/> reads it and says what became of it.
/// </remarks>
public sealed class DetectOnlyPartsTests
{
    private const string ThreadedCommentType =
        "http://schemas.microsoft.com/office/2017/10/relationships/threadedComment";

    private const string VbaProjectType =
        "http://schemas.microsoft.com/office/2006/relationships/vbaProject";

    /// <summary>
    /// Every §2.2 row that records something: relationship type, target, code, severity, id,
    /// status. A <see langword="null"/> code is a row whose detection is an occurrence and
    /// nothing else — §2.2's W1012 family, where "{kind} present; ignored." said nothing the
    /// occurrence does not and charged an exit 1 for a part on no path to a printed page.
    /// </summary>
    public static TheoryData<string, string, string?, WarningSeverity?, string, FeatureStatus> Rows => new()
    {
        {
            VbaProjectType,
            "xl/vbaProject.bin",
            ParseWarnings.VbaProjectPresent,
            WarningSeverity.Info,
            Features.F_PARSE_Macros,
            FeatureStatus.Skipped
        },
        {
            Office("externalLink"),
            "xl/externalLinks/externalLink1.xml",
            ParseWarnings.ExternalLinksPresent,
            WarningSeverity.Info,
            Features.F_PARSE_ExternalLinksDetect,
            FeatureStatus.Skipped
        },
        {
            Office("connections"),
            "xl/connections.xml",
            null,
            null,
            Features.F_PARSE_PivotRefresh,
            FeatureStatus.Skipped
        },
        {
            Office("pivotCacheDefinition"),
            "xl/pivotCache/pivotCacheDefinition1.xml",
            null,
            null,
            Features.F_PARSE_PivotRefresh,
            FeatureStatus.Skipped
        },
        {
            Office("customXml"),
            "customXml/item1.xml",
            null,
            null,
            Features.F_PARSE_PivotRefresh,
            FeatureStatus.Skipped
        },
        {
            Office("comments"),
            "xl/comments1.xml",
            ParseWarnings.CommentsPresent,
            WarningSeverity.Info,

            // §2.2 gives the row a status but FS-01 registers no comments feature; §4.9 names
            // FS-03's, and this is the reading FS-01 OPEN-25 records.
            Features.F_LAY_CommentsPrint,
            FeatureStatus.Skipped
        },
        {
            ThreadedCommentType,
            "xl/threadedComments/threadedComment1.xml",
            ParseWarnings.CommentsPresent,
            WarningSeverity.Info,
            Features.F_LAY_CommentsPrint,
            FeatureStatus.Skipped
        },
        {
            Office("oleObject"),
            "xl/embeddings/oleObject1.bin",
            ParseWarnings.EmbeddedObjectNotRendered,
            WarningSeverity.Warn,
            Features.F_PARSE_EmbeddedObjects,
            FeatureStatus.Unsupported
        },
        {
            Office("control"),
            "xl/activeX/activeX1.xml",
            ParseWarnings.EmbeddedObjectNotRendered,
            WarningSeverity.Warn,
            Features.F_PARSE_EmbeddedObjects,
            FeatureStatus.Unsupported
        },
    };

    [Fact]
    public void The_part_of_an_object_on_a_sheet_and_the_data_of_a_chart_are_no_entry_by_themselves()
    {
        // FS-03 §14.3 reports the object, where it is drawn. A part that no oleObject names is not shown
        // in Excel either.
        WorksheetRunResult onASheet = WorksheetRun.Build(TestPackage.WithWorksheetBody(
            "<sheetData/>",
            [Rel.Office("rId1", "package", "../embeddings/Microsoft_Word_Document1.docx")],
            ("xl/embeddings/Microsoft_Word_Document1.docx", "x")));
        onASheet.Features.ShouldNotContain(static entry => entry.Id == Features.F_PARSE_EmbeddedObjects);
        onASheet.Count(ParseWarnings.UnknownPart).ShouldBe(0);

        WorksheetRunResult onAChart = WorksheetRun.Build(TestPackage.WithWorksheetBody(
            """<sheetData/><drawing r:id="rId1"/>""",
            [Rel.Office("rId1", "drawing", "../drawings/drawing1.xml")],
            ("xl/drawings/drawing1.xml", "<wsDr/>"),
            ("xl/drawings/_rels/drawing1.xml.rels", TestPackage.Rels(Rel.Office("rId1", "chart", "../charts/chart1.xml"))),
            ("xl/charts/chart1.xml", "<chartSpace/>"),
            ("xl/charts/_rels/chart1.xml.rels", TestPackage.Rels(Rel.Office("rId1", "package", "../embeddings/data.xlsx"))),
            ("xl/embeddings/data.xlsx", "x")));
        onAChart.Features.ShouldNotContain(static entry => entry.Id == Features.F_PARSE_EmbeddedObjects);
        onAChart.Count(ParseWarnings.UnknownPart).ShouldBe(0);
    }

    /// <summary>
    /// A legacy drawing holds the shapes of notes, of objects and of form controls: only beside a part with
    /// notes does it say that the sheet has any.
    /// </summary>
    [Fact]
    public void A_legacy_drawing_without_notes_beside_it_is_not_reported_as_notes()
    {
        WorksheetRunResult run = Read(Office("vmlDrawing"), "xl/drawings/vmlDrawing1.vml");

        run.Warnings.ShouldBeEmpty();
        run.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_CommentsPrint);
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Each_row_of_the_part_table_warns_and_records_its_status(
        string relationshipType,
        string target,
        string? code,
        WarningSeverity? severity,
        string featureId,
        FeatureStatus status)
    {
        WorksheetRunResult run = Read(relationshipType, target);

        if (code is null)
        {
            // The occurrence-only rows. Empty rather than "some other warning": the point of the
            // row is that detecting this part says nothing at all in `warnings`, which an
            // assertion about one absent code would not establish.
            run.Warnings.ShouldBeEmpty();
        }
        else
        {
            run.Warning(code).Severity.ShouldBe(severity!.Value);
        }

        FeatureEntry entry = run.Feature(featureId, status);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();

        // §2.2's parts belong to no cell, so FS-09 §2's objectId carries the part name — the
        // reading OPEN-12 records and the only field that can hold one.
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(target);

        // FS-09 §4's ladder, read off this row's own two columns rather than restated. Exit 2
        // when the status is `unsupported`; otherwise exit 1 only if the row says something at
        // `warn` or above, because §4's severity floor is what separates "we changed nothing and
        // are telling you so" from "check this". So the three shapes §2.2 now has — a warn row, an
        // info row, an occurrence-only row — reach 1, 0 and 0, and no row's verdict is a constant
        // this test supplies.
        int expected = status == FeatureStatus.Unsupported ? 2
            : severity >= WarningSeverity.Warn ? 1
            : 0;

        run.ExitCode.ShouldBe(expected);
        run.Status.ShouldBe(expected switch
        {
            2 => ReportStatus.UnsupportedContent,
            1 => ReportStatus.Warnings,
            _ => ReportStatus.Success,
        });
    }

    [Fact]
    public void The_calc_chain_part_raises_nothing_at_all()
    {
        // §2.2's last row is the only part row with no warning and no status at all — the W1012
        // family lost its warning but kept its occurrence, so calcChain is still alone in being
        // absent from both arrays. The graph still holds it, so this is silence rather than an
        // absent detection.
        WorksheetRunResult run = Read(Office("calcChain"), "xl/calcChain.xml");

        run.Warnings.ShouldBeEmpty();

        // And no occurrence names the part either. Scoped to the part rather than asserted as an
        // empty array, because the harness runs in diagnose mode and the two faithful-parse
        // entries (F-PARSE-workbook, F-PARSE-worksheet, both `rendered`) are there for every
        // package this class reads.
        run.Features.ShouldAllBe(entry => entry.Status == FeatureStatus.Rendered);
        run.Features.SelectMany(static entry => entry.Locations)
            .ShouldNotContain(static location => location.ObjectId == "xl/calcChain.xml");

        run.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("legacyDrawing", "../drawings/vmlDrawing1.vml")]
    [InlineData("legacyDrawing", "")]
    [InlineData("legacyDrawingHF", "../drawings/vmlDrawing1.vml")]
    [InlineData("legacyDrawingHF", "")]
    public void A_vml_drawing_without_comments_is_never_called_a_comment(string element, string target)
    {
        // §2.2: what a VML part holds is known only from the element that names it. Without comments beside it
        // the shapes are those of objects and form controls, which are §4.13's, or of a header, which are §4.12's.
        WorksheetRunResult run = WorksheetRun.Build(TestPackage.Of(
        [
            .. Parts([]).Where(static part => part.Name != "xl/worksheets/sheet1.xml"),
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet($"""<sheetData/><{element} r:id="rIdV"/>""")),
            ("xl/worksheets/_rels/sheet1.xml.rels", TestPackage.Rels(Rel.Office("rIdV", "vmlDrawing", target))),
            ("xl/drawings/vmlDrawing1.vml", Stub("xml")),
        ]));

        run.Has(ParseWarnings.CommentsPresent).ShouldBeFalse();
        run.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_CommentsPrint);
    }

    [Fact]
    public void A_placeholderless_code_is_emitted_once_however_many_parts_provoke_it()
    {
        // W1013's template has no hole, so three comment-ish parts say one sentence — while the
        // feature entry counts all three and names each. A warning list with three byte-identical
        // lines would be noise, and the multiplicity has somewhere better to live.
        WorksheetRunResult run = Read(
            (Office("comments"), "xl/comments1.xml"),
            (ThreadedCommentType, "xl/threadedComments/threadedComment1.xml"),
            (Office("vmlDrawing"), "xl/drawings/vmlDrawing1.vml"));

        run.Count(ParseWarnings.CommentsPresent).ShouldBe(1);

        FeatureEntry entry = run.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Skipped);
        entry.Count.ShouldBe(3);
        entry.Locations.Select(static location => location.ObjectId).ShouldBe(
            [
                "xl/comments1.xml",
                "xl/drawings/vmlDrawing1.vml",
                "xl/threadedComments/threadedComment1.xml",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void A_code_with_a_hole_is_emitted_once_per_distinct_value()
    {
        // The mirror of the case above. W1021 names the part, so two embedded objects are two
        // different sentences and both have to be said.
        WorksheetRunResult run = Read(
            (Office("oleObject"), "xl/embeddings/oleObject1.bin"),
            (Office("oleObject"), "xl/embeddings/oleObject2.bin"));

        run.Count(ParseWarnings.EmbeddedObjectNotRendered).ShouldBe(2);
        run.Feature(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported).Count.ShouldBe(2);
    }

    [Fact]
    public void One_part_reached_twice_is_one_detection()
    {
        // An object shared by two sheets, a VML drawing referenced twice: the graph records
        // one node per *relationship*, and reporting per node would warn about the same file
        // twice and inflate the count.
        WorksheetRunResult run = Read(
            (Office("oleObject"), "xl/embeddings/oleObject1.bin"),
            (Office("oleObject"), "xl/embeddings/oleObject1.bin"));

        run.Count(ParseWarnings.EmbeddedObjectNotRendered).ShouldBe(1);
        run.Feature(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Fact]
    public void External_links_record_the_refresh_feature_exactly_once()
    {
        // FS-01 §7 names "external-link refresh" among the no-visual-impact detections, so the
        // OUT id is owned here. One occurrence for the workbook however many link parts there
        // are: refreshing is a capability the engine does not have, not a property of each part.
        WorksheetRunResult run = Read(
            (Office("externalLink"), "xl/externalLinks/externalLink1.xml"),
            (Office("externalLink"), "xl/externalLinks/externalLink2.xml"));

        run.Count(ParseWarnings.ExternalLinksPresent).ShouldBe(1);
        run.Feature(Features.F_PARSE_ExternalLinksDetect, FeatureStatus.Skipped).Count.ShouldBe(2);
        run.Feature(Features.F_PARSE_ExternalLinksRefresh, FeatureStatus.Skipped).Count.ShouldBe(1);

        // FS-11 §2.4's F-REC-external-ref is a different claim, of a cell whose formula refers to
        // another workbook, and this workbook has no such cell.
        run.HasFeature(Features.F_REC_ExternalRef, FeatureStatus.Skipped).ShouldBeFalse();
    }

    [Fact]
    public void The_embedded_object_warning_names_the_part()
    {
        // §2.2 forbids following a detect-only part, so the object's own name — which lives
        // inside it — is not available and W1021's {name} is the part (FS-01 OPEN-26).
        WorksheetRunResult run = Read(Office("oleObject"), "xl/embeddings/oleObject1.bin");

        run.Warning(ParseWarnings.EmbeddedObjectNotRendered)
            .Message
            .ShouldBe("Embedded object 'xl/embeddings/oleObject1.bin' not rendered.");
    }

    [Fact]
    public void An_embedded_object_whose_link_is_empty_is_named_by_the_link()
    {
        WorksheetRunResult run = Read([new Rel("rId9", Office("oleObject"), string.Empty)], extra: []);

        run.Warning(ParseWarnings.EmbeddedObjectNotRendered)
            .Message
            .ShouldBe("Embedded object 'xl/workbook.xml#rId9' not rendered.");
    }

    [Fact]
    public void A_detect_only_part_whose_payload_cannot_be_decompressed_is_still_only_detected()
    {
        // "Never executed, never followed" (§2.2) plus FS-01 §1.2 rule 3: an embedded object's
        // bytes are never decompressed. Proven rather than asserted about — the entry's stored
        // payload is garbage while both its headers describe a well-formed one, so anything that
        // opened the stream would fail. The run reaches its ordinary W1021 verdict instead.
        var undecodable = new ZipEntrySpec(
            "xl/embeddings/oleObject1.bin",
            System.Text.Encoding.UTF8.GetBytes(Stub("oleObject")),
            RawPayload: [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);

        byte[] container = ZipBuilder.Build(
        [
            .. Parts([Rel.Office("rIdX", "oleObject", "embeddings/oleObject1.bin")])
                .Select(static part => ZipEntrySpec.Text(part.Name, part.Content)),
            undecodable,
        ]);

        WorksheetRunResult run = WorksheetRun.Build(container);

        run.Fault.ShouldBeNull();
        run.Warning(ParseWarnings.EmbeddedObjectNotRendered).Severity.ShouldBe(WarningSeverity.Warn);
        run.Feature(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void A_detect_only_target_outside_the_package_is_still_a_detection()
    {
        // An oleObject may be *linked* rather than embedded, in which case the relationship is
        // external and there is no part at all. The file still says the sheet carries an object
        // Rendlio does not render, and the target it names is the only thing to call it.
        WorksheetRunResult run = Read(
            [new Rel("rIdX", Office("oleObject"), "https://example.invalid/report.docx", External: true)],
            extra: []);

        run.Warning(ParseWarnings.EmbeddedObjectNotRendered)
            .Message
            .ShouldBe("Embedded object 'https://example.invalid/report.docx' not rendered.");
        run.Feature(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Fact]
    public void Reporting_the_same_graph_twice_would_double_every_entry()
    {
        // The idempotence the type's doc-comment promises is per *part*, not per call — this is
        // what pins the pipeline to calling it once, and what would go red if someone made
        // DetectOnlyParts a second consumer of an already-reported graph.
        var builder = new ReportBuilder(GuardedRun.Messages);
        byte[] container = Package(
            [Rel.Office("rIdX", "oleObject", "../embeddings/oleObject1.bin")],
            [("xl/embeddings/oleObject1.bin", Stub("oleObject"))]);

        using var stream = new MemoryStream(container, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, builder);

        DetectOnlyParts.Report(graph, builder);
        DetectOnlyParts.Report(graph, builder);

        CompatibilityReport report = GraphRun.Seal(builder);
        report.Warnings.Count(static warning =>
                string.Equals(warning.Code, ParseWarnings.EmbeddedObjectNotRendered, StringComparison.Ordinal))
            .ShouldBe(2);
    }

    private static string Office(string suffix) => RelationshipRegistry.OfficeDocumentPrefix + suffix;

    private static WorksheetRunResult Read(string relationshipType, string target) =>
        Read((relationshipType, target));

    private static WorksheetRunResult Read(params (string Type, string Target)[] parts)
    {
        var relationships = new List<Rel>();
        var extra = new List<(string Name, string Content)>();
        var written = new HashSet<string>(StringComparer.Ordinal);

        for (int index = 0; index < parts.Length; index++)
        {
            (string type, string target) = parts[index];

            // Relationship targets are written relative to xl/_rels/, which is where the
            // workbook's own .rels lives — the same spelling a producer uses.
            relationships.Add(new Rel(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"rIdX{index}"),
                type,
                target.StartsWith("xl/", StringComparison.Ordinal) ? target["xl/".Length..] : "../" + target));

            if (written.Add(target))
            {
                extra.Add((target, Stub(Path.GetFileNameWithoutExtension(target))));
            }
        }

        return Read(relationships, [.. extra]);
    }

    private static WorksheetRunResult Read(
        IReadOnlyList<Rel> workbookRels,
        params (string Name, string Content)[] extra) =>
        WorksheetRun.Build(Package(workbookRels, extra));

    private static byte[] Package(
        IReadOnlyList<Rel> workbookRels,
        params (string Name, string Content)[] extra) =>
        TestPackage.Of([.. Parts(workbookRels), .. extra]);

    /// <summary>
    /// The ordinary five-part package, with the workbook's relationships extended by the ones
    /// under test. Separate from <see cref="Package"/> so the one case that needs a hand-built
    /// ZIP entry can reuse the parts without going through <see cref="ZipEntrySpec.Text"/>.
    /// </summary>
    private static IReadOnlyList<(string Name, string Content)> Parts(IReadOnlyList<Rel> workbookRels) =>
    [
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", TestPackage.Workbook()),
        (
            "xl/_rels/workbook.xml.rels",
            TestPackage.Rels([Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"), .. workbookRels])),
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
    ];

    /// <summary>
    /// A well-formed part with a root element and nothing inside it. Content is irrelevant by
    /// construction: §2.2's parts are never opened, so a fixture that depended on what is in one
    /// would be asserting against a reader that must not exist.
    /// </summary>
    private static string Stub(string root) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><{root}/>""";
}
