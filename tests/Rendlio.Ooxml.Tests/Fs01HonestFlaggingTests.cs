using System.Text.RegularExpressions;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// G1's honest-flagging criterion over the whole FS-01 detection matrix: for every construct this
/// front detects and does not render, the report carries an entry with a non-<c>rendered</c> status
/// and a count of at least one — never <c>rendered</c>, and never absent.
/// </summary>
/// <remarks>
/// <para><b>The matrix is FS-01's own lists</b> — §2.2's part table, §4.9's content rules, §2.1's
/// M1 media-detection table and §2.3's two — and each row here is driven rather than described.
/// The lists are transcribed, so a row added there does not arrive here by itself.
/// The sibling suites already assert each row's
/// wording, severity and count in detail (<see cref="DetectOnlyPartsTests"/>,
/// <see cref="DetectOnlyContentTests"/>, <see cref="UnrenderedSheetsTests"/>,
/// <see cref="DetectOnlyFixtureTests"/>); what none of them can assert is the property that makes
/// G1's criterion a criterion — that the matrix is <em>complete</em>, that no row of it is missing
/// an entry, and that no row of it is claimed as rendered. A construct is only dishonestly reported
/// once, and it is at the point somebody adds a detection and forgets the <c>Add</c>.</para>
/// <para><b>Not one aggregate workbook.</b> Four rows of the matrix are <c>unsupported</c> and would
/// take a single aggregate off exit 1, which is the claim <c>PARSE/detect-only-parts</c> exists to
/// make — its README says so, and the four are deliberately absent from it for that reason. So the
/// inventory is driven one row at a time, over the fixture where the row lives and over an
/// in-memory package where it does not, and the aggregate assertion is over the <em>union</em> of
/// what those drives report.</para>
/// </remarks>
public sealed partial class Fs01HonestFlaggingTests
{
    /// <summary>
    /// One row per construct FS-01 §2.2 and §4.9 detect without rendering: what it is, the feature
    /// id it reports under, and the status the FS gives it.
    /// </summary>
    /// <remarks>
    /// <c>Rendered</c> appears nowhere on purpose — a row of these two lists that reported
    /// <c>rendered</c> would be the exact failure G1 criterion 2 is about.
    /// </remarks>
    public static TheoryData<string, string, FeatureStatus> Matrix => new()
    {
        // ---- §2.2, the parts ----
        { "vbaProject", Features.F_PARSE_Macros, FeatureStatus.Skipped },
        { "externalLink", Features.F_PARSE_ExternalLinksDetect, FeatureStatus.Skipped },
        { "external-link refresh", Features.F_PARSE_ExternalLinksRefresh, FeatureStatus.Skipped },
        { "connections", Features.F_PARSE_PivotRefresh, FeatureStatus.Skipped },
        { "pivotCacheDefinition", Features.F_PARSE_PivotRefresh, FeatureStatus.Skipped },
        { "customXml", Features.F_PARSE_PivotRefresh, FeatureStatus.Skipped },
        { "comments", Features.F_LAY_CommentsPrint, FeatureStatus.Skipped },
        { "threadedComment", Features.F_LAY_CommentsPrint, FeatureStatus.Skipped },
        { "vmlDrawing", Features.F_LAY_CommentsPrint, FeatureStatus.Skipped },
        { "table", Features.F_PARSE_Tables, FeatureStatus.Unsupported },
        { "oleObject", Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported },
        { "control", Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported },
        { "package", Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported },

        // ---- §4.9, the content ----
        { "dataValidations", Features.F_PARSE_DataValidation, FeatureStatus.Skipped },
        { "hyperlinks", Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped },
        { "phonetic present", Features.F_PARSE_Phonetic, FeatureStatus.Skipped },
        { "phonetic displayed", Features.F_PARSE_Phonetic, FeatureStatus.Unsupported },
        { "chartsheet unselected", Features.F_LAY_Chartsheet, FeatureStatus.Skipped },
        { "chartsheet selected", Features.F_LAY_Chartsheet, FeatureStatus.Unsupported },
        { "dialog sheet unselected", Features.F_PARSE_Workbook, FeatureStatus.Skipped },
        { "dialog sheet selected", Features.F_PARSE_Workbook, FeatureStatus.Unsupported },
        { "macro sheet unselected", Features.F_PARSE_Workbook, FeatureStatus.Skipped },
        { "macro sheet selected", Features.F_PARSE_Workbook, FeatureStatus.Unsupported },

        // ---- §2.1, the media parts nothing draws at this milestone ----
        { "media part (EMF/WMF metafile)", Features.F_IMG_Metafile, FeatureStatus.Unsupported },
        // Not a raster any more: since RE-1253 the images module transcodes a BMP, GIF or TIFF and
        // grades it itself, a stage this run does not reach. What this front still detects and no
        // stage decodes is a declared format §2.1 names no arm for — OPEN-38's fallback.
        { "media part (a format §2.1 does not name)", Features.F_IMG_Transcode, FeatureStatus.Unsupported },

        // ---- §2.3, the other construct that is present and not rendered ----
        { "strict namespace", Features.F_PARSE_StrictOoxml, FeatureStatus.Unsupported },
        { "AlternateContent with no Choice and no Fallback", Features.F_PARSE_McCompat, FeatureStatus.Skipped },
    };

    /// <summary>
    /// The worksheet elements FS-01 §3's document-order bullet dispatches on, transcribed.
    /// </summary>
    private static readonly string[] Section3Elements =
    [
        "sheetPr", "pageSetUpPr", "dimension", "sheetViews", "sheetView", "sheetFormatPr",
        "cols", "sheetData", "sheetProtection", "autoFilter", "mergeCells",
        "conditionalFormatting", "dataValidations", "hyperlinks", "printOptions", "pageMargins",
        "pageSetup", "headerFooter", "rowBreaks", "colBreaks", "drawing", "legacyDrawing",
        "picture", "tableParts", "extLst",
    ];

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Every_construct_the_front_detects_and_does_not_render_is_flagged(
        string construct,
        string featureId,
        FeatureStatus status)
    {
        IReadOnlyList<FeatureEntry> features = Drive(construct);

        FeatureEntry entry = features
            .Where(candidate => string.Equals(candidate.Id, featureId, StringComparison.Ordinal)
                && candidate.Status == status)
            .ToList()
            .ShouldHaveSingleItem($"{construct}: no {featureId}/{status} entry");

        // G1 criterion 2, spelled: an entry, a status that is not `rendered`, and a count that says
        // the construct was actually there.
        entry.Status.ShouldNotBe(FeatureStatus.Rendered, construct);
        entry.Count.ShouldBeGreaterThanOrEqualTo(1, construct);
        entry.Locations.ShouldNotBeEmpty(construct);

        // And nothing claims the same construct was rendered at the same time. A `rendered`
        // aggregate beside the honest one would put both sentences in the report, and the reader has
        // no way to tell which occurrence each covers.
        features
            .Where(candidate => string.Equals(candidate.Id, featureId, StringComparison.Ordinal)
                && candidate.Status == FeatureStatus.Rendered)
            .ShouldBeEmpty($"{construct}: {featureId} also claims rendered");
    }

    [Fact]
    public void The_calc_chain_row_and_the_auto_filter_are_the_only_sanctioned_silences()
    {
        // The two constructs FS-01 lets the front say nothing about — §2.2's calcChain row ("none /
        // ignored silently (no fidelity impact)") and §4.9's autoFilter ("ignored silently — filter
        // buttons are screen-only") — plus §3's `dimension`, which §3 words as "ignored" and whose
        // silence is a security property rather than a fidelity one (a file must not be able to
        // spoof the used range).
        //
        // Named here rather than left implicit, because "the front says nothing about this" is the
        // one shape the theory above cannot audit: an entry that is absent because the FS says so
        // and one that is absent because somebody forgot look identical in a report.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DetectOnlyParts));

        foreach (string silent in new[] { "calcChain", "autoFilter", "dimension" })
        {
            run.Warnings
                .Where(warning => warning.Message.Contains(silent, StringComparison.Ordinal))
                .ShouldBeEmpty(silent);

            run.Features
                .SelectMany(static entry => entry.Locations)
                .Where(location => location.ObjectId is not null
                    && location.ObjectId.Contains(silent, StringComparison.Ordinal))
                .ShouldBeEmpty(silent);
        }
    }

    [Fact]
    public void The_worksheet_dispatch_seam_carries_no_no_op_handler()
    {
        // The seam's own contract: WorksheetChildren replaced the IWorksheetElementHandler /
        // DeferredWorksheetElements pair, whose whole job was to route §3 elements to modules that
        // had not landed. §3's list has no such element left, so the placeholder is gone — and this
        // is what keeps it gone, because a future front reaching for deferral again would otherwise
        // reintroduce a silent drop with nothing failing.
        FrontSource.Hits(["IWorksheetElementHandler", "DeferredWorksheetElements"]).ShouldBeEmpty();
    }

    [Fact]
    public void Every_element_section_3_lists_has_an_owner_in_the_dispatch()
    {
        // The other half: not "no placeholder" but "no gap". Every element §3's document-order list
        // names is recognised somewhere in the front's sources, so an element the switch never
        // learned about — which a forward reader would walk *into*, reading its children as the
        // sheet's own — cannot sit unnoticed behind a passing suite.
        foreach (string element in Section3Elements)
        {
            FrontSource.Mentioning([$"\"{element}\""]).ShouldNotBeEmpty(
                $"§3 lists <{element}> and no front source names it");
        }
    }

    [Fact]
    public void Every_M1_feature_FS_01_owns_has_at_least_one_fixture()
    {
        // AUDIT 5's last clause, asked of the registry rather than of gen-features' console output:
        // REG002 is "needs at least one fixture at gate G1", and the fixtures field is what it
        // reads. Scoped to FS-01's own M1 rows — the registry as a whole is pre-G1 by design, so a
        // sweep of every row would report whatever the tree's fixture-writing backlog happens to
        // stand at and say nothing about this front. That backlog is 17 REG002 rows as of RE-1157,
        // measured with `dotnet run --project tools/gen-features -- validate --gate G1`; seven left
        // it in that change, when FS-03 §14's six drawing ids and FS-01's F-IMG-picture got their
        // fixtures. The number is a reading, not a floor: nothing here asserts it.
        IReadOnlyList<string> missing =
        [
            .. from row in RegistryRows()
               where string.Equals(row.Fs, "FS-01", StringComparison.Ordinal)
                  && string.Equals(row.Milestone, "M1", StringComparison.Ordinal)
                  && row.Fixtures.Count == 0
               select row.Id,
        ];

        missing.ShouldBeEmpty();
    }

    [Fact]
    public void The_registry_reader_this_audit_rests_on_actually_reads_FS_01_s_rows()
    {
        // Without this, a regex that matched nothing would report "no FS-01 row is missing a
        // fixture" and be believed. FS-01's registry table declares 40 ids — re-measured off the
        // table and the yaml together, which REG008 keeps equal — and the floor is that many rows
        // found and every one of them carrying a milestone. It was 33 when this audit was written,
        // had drifted to 39 behind rows that landed after it, and is 40 since RE-784 added
        // F-IMG-picture — six of the seven are that drift, one is this change. A floor left behind
        // is a reader that has stopped proving it reads the whole table.
        IReadOnlyList<(string Id, string Fs, string Milestone, IReadOnlyList<string> Fixtures)> rows =
            [.. RegistryRows().Where(static row => string.Equals(row.Fs, "FS-01", StringComparison.Ordinal))];

        rows.Count.ShouldBeGreaterThanOrEqualTo(40);
        rows.ShouldAllBe(row => row.Milestone.Length > 0);
        rows.Select(static row => row.Id).ShouldContain(Features.F_PARSE_XmlHardening);
        rows.Where(static row => row.Fixtures.Count > 0).ShouldNotBeEmpty();
    }

    [Fact]
    public void The_fixture_reader_counts_the_list_the_gate_counts()
    {
        // The reader above stands in for gen-features' REG002, whose arm is
        // `entry.Fixtures.Count == 0` (RegistryValidator.CheckFixtures) — so `fixtures: []` is a row
        // the gate reports. It used to stand in with a substring test for the field's *name*, which
        // is green on exactly that row. Measured rather than argued: setting F-PARSE-container to
        // `fixtures: []` makes `validate --gate G1` print "REG002: 'F-PARSE-container' (milestone
        // M1) needs at least one fixture at gate G1" while
        // `Every_M1_feature_FS_01_owns_has_at_least_one_fixture` stays green.
        //
        // It matters more than a proxy nit because nothing else in the repo covers it: Gate.None
        // "switches REG002 off entirely", so the CI-blocking `validate` never asks the question, and
        // `--gate G1` is informational while the registry is pre-G1. Until G1 goes green this test
        // is the only thing standing between FS-01 and an M1 row with no fixture.
        //
        // The companion rule — REG003, a path naming no directory — is deliberately not restated
        // here: it is ungated, so the bare `validate` this repo blocks on already fails on it.
        // The row below is F-PARSE-container's own, carrying its real id. ListedFixtures reads the
        // fixtures cell alone, so the id is decoration — but an invented one is not free, and
        // not free in a comment either: gen-features' REG001 reads every `F-<AREA>-<name>` token
        // under tests/ as a reference, whether it sits in code or in prose, and an unregistered one
        // fails the CI-blocking `validate`. Both drafts of this test learned that the hard way. The
        // rest of the row stays so the cell's regex has the neighbours it has to not over-match.
        const string Row = "  - { id: F-PARSE-container, area: PARSE, title: \"t\", milestone: M1, fs: FS-01";

        ListedFixtures(Row + ", fixtures: [PARSE/one, PARSE/two] }").ShouldBe(["PARSE/one", "PARSE/two"]);
        ListedFixtures(Row + ", fixtures: [PARSE/one] }").ShouldBe(["PARSE/one"]);
        ListedFixtures(Row + ", fixtures: [] }").ShouldBeEmpty();
        ListedFixtures(Row + ", fixtures: [ ] }").ShouldBeEmpty();
        ListedFixtures(Row + " }").ShouldBeEmpty();

        // And it reads the real file rather than only synthetic lines: FS-01's own M1 rows all carry
        // fixtures today, so a reader that returned empty for everything would fail
        // `Every_M1_feature_FS_01_owns_has_at_least_one_fixture` — and one that returned a path for
        // everything is what the `[]` cases above rule out.
        RegistryRows()
            .Where(static row => string.Equals(row.Fs, "FS-01", StringComparison.Ordinal))
            .SelectMany(static row => row.Fixtures)
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBeGreaterThan(1);
    }

    /// <summary>Drives one row of the matrix and returns the features it reported.</summary>
    private static IReadOnlyList<FeatureEntry> Drive(string construct) => construct switch
    {
        // Everything the committed detect-only fixture already carries — it is built to hold §2.2's
        // and §4.9's whole `skipped` half at once.
        "vbaProject" or "externalLink" or "external-link refresh" or "connections"
            or "pivotCacheDefinition" or "customXml" or "comments" or "threadedComment"
            or "vmlDrawing" or "dataValidations" or "hyperlinks" or "phonetic present" =>
            WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DetectOnlyParts)).Report.Features,

        // The `unsupported` part rows, which the fixture deliberately leaves out: one relationship
        // each, because either would take it off its exit-1 claim.
        "table" => PartRun("table", "xl/tables/table1.xml"),
        "oleObject" => PartRun("oleObject", "xl/embeddings/oleObject1.bin"),
        "control" => PartRun("control", "xl/activeX/activeX1.xml"),
        "package" => PartRun("package", "xl/embeddings/Microsoft_Word_Document1.docx"),

        // §4.9's escalation: `c/@ph` on a cell that renders.
        "phonetic displayed" => WorksheetRun.Build(TestPackage.WithWorksheetBody(
            """<sheetData><row r="1"><c r="A1" ph="1"><v>1</v></c></row></sheetData>""")).Report.Features,

        "chartsheet unselected" => SheetRun(SheetKind.Chartsheet, selected: false),
        "chartsheet selected" => SheetRun(SheetKind.Chartsheet, selected: true),
        "dialog sheet unselected" => SheetRun(SheetKind.DialogSheet, selected: false),
        "dialog sheet selected" => SheetRun(SheetKind.DialogSheet, selected: true),
        "macro sheet unselected" => SheetRun(SheetKind.MacroSheet, selected: false),
        "macro sheet selected" => SheetRun(SheetKind.MacroSheet, selected: true),

        // §2.1's media arms, one part each: the committed IMG fixtures carry two and three, and the
        // theory below wants a single entry per (id, status). Driven off a package rather than the
        // fixtures for the same reason the `unsupported` part rows are — either fixture is the
        // exit-2 case for its own arm and ImageFixtureTests asserts it there.
        "media part (EMF/WMF metafile)" =>
            WorksheetRun.Build(TestPackage.WithAnchoredMedia("xl/media/image1.emf", "image/x-emf"))
                .Report.Features,

        "media part (a format §2.1 does not name)" =>
            WorksheetRun.Build(TestPackage.WithAnchoredMedia("xl/media/image1.webp", "image/webp"))
                .Report.Features,

        "strict namespace" =>
            GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.StrictNamespace)).Report.Features,

        "AlternateContent with no Choice and no Fallback" =>
            WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.McAlternateContent)).Report.Features,

        _ => throw new InvalidOperationException(
            $"'{construct}' is in the matrix with no drive: add one rather than dropping the row."),
    };

    /// <summary>A workbook whose only extra is one §2.2 relationship.</summary>
    private static IReadOnlyList<FeatureEntry> PartRun(string suffix, string target) =>
        WorksheetRun.Build(TestPackage.WithWorkbookRels(
        [
            Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
            new Rel("rId2", RelationshipRegistry.OfficeDocumentPrefix + suffix, target["xl/".Length..]),
        ],
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
            (target, "<stub/>"))).Report.Features;

    /// <summary>§4.9's unrendered-sheet reporter, over one sheet of one kind.</summary>
    private static IReadOnlyList<FeatureEntry> SheetRun(SheetKind kind, bool selected)
    {
        var builder = new ReportBuilder(GuardedRun.Messages);
        var sheet = new Sheet(
            0,
            null,
            "Target",
            kind,
            SheetVisibility.Visible,
            RightToLeft: false,
            SheetFormat.Unspecified,
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            null,
            SheetDetections.None,
            Drawings: []);

        UnrenderedSheets.Report([sheet], selected ? new HashSet<int> { 0 } : [], builder);
        return GraphRun.Seal(builder).Features;
    }

    /// <summary>Every row of <c>spec/features.yaml</c>: id, owning FS, milestone, listed fixtures.</summary>
    private static IEnumerable<(string Id, string Fs, string Milestone, IReadOnlyList<string> Fixtures)> RegistryRows()
    {
        foreach (string line in File.ReadLines(Path.Combine(RepoPaths.Root, "spec", "features.yaml")))
        {
            Match match = RegistryRow().Match(line);
            if (match.Success)
            {
                yield return (
                    match.Groups["id"].Value,
                    match.Groups["fs"].Value,
                    match.Groups["milestone"].Value,
                    ListedFixtures(line));
            }
        }
    }

    /// <summary>The fixture paths one registry line lists.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The paths, or an empty list when the row lists none.</returns>
    /// <remarks>
    /// The list's <em>contents</em>, not the presence of the field: REG002's arm is
    /// <c>entry.Fixtures.Count == 0</c>, so <c>fixtures: []</c> is a row the gate reports and a
    /// substring test for <c>"fixtures:"</c> is not. Pinned by
    /// <see cref="The_fixture_reader_counts_the_list_the_gate_counts"/>.
    /// </remarks>
    private static IReadOnlyList<string> ListedFixtures(string line)
    {
        Match cell = FixturesCell().Match(line);

        return cell.Success
            ?
            [
                .. from path in cell.Groups["paths"].Value.Split(',')
                   let trimmed = path.Trim()
                   where trimmed.Length > 0
                   select trimmed,
            ]
            : [];
    }

    /// <summary>A §2.2 row: the part cell, then the relationship-type cell, of four.</summary>
    [GeneratedRegex(
        @"^\|(?<part>[^|]*)\|(?<types>[^|]*)\|[^|]*\|[^|]*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex PartRow();

    /// <summary>A <c>spec/features.yaml</c> row's <c>fixtures</c> cell, contents captured.</summary>
    [GeneratedRegex(@"fixtures:\s*\[(?<paths>[^\]]*)\]", RegexOptions.CultureInvariant)]
    private static partial Regex FixturesCell();

    /// <summary>A <c>spec/features.yaml</c> entry line.</summary>
    [GeneratedRegex(
        @"id:\s*(?<id>F-[A-Za-z0-9-]+).*?milestone:\s*(?<milestone>[A-Za-z0-9]+).*?fs:\s*(?<fs>FS-[0-9]+)",
        RegexOptions.CultureInvariant)]
    private static partial Regex RegistryRow();
}
