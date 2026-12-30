using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The committed fixtures under <c>spec/fixtures/PARSE/</c> for FS-01 §1.1 and §2.3. Each
/// asserts the outcome FS-01's own fixture table states for it.
/// </summary>
public sealed class ParseFixtureTests
{
    public static TheoryData<string, string, string> CompoundFiles => new()
    {
        // fixture, detail the message must carry, detail it must not
        { ParseFixtures.EncryptedCfb, ParseWarnings.EncryptedDetail, ParseWarnings.LegacyWorkbookDetail },
        { ParseFixtures.LegacyXlsCfb, ParseWarnings.LegacyWorkbookDetail, ParseWarnings.EncryptedDetail },
    };

    public static TheoryData<string> AllFixtures
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string fixture in ParseFixtures.All)
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    /// <summary>
    /// Every fixture in <see cref="AllFixtures"/> that is an OPC (ZIP) package. The two compound-file
    /// fixtures are OLE containers on purpose and have no parts to read.
    /// </summary>
    public static TheoryData<string> ZipPackagedFixtures
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string fixture in ParseFixtures.All)
            {
                if (fixture is not (ParseFixtures.EncryptedCfb or ParseFixtures.LegacyXlsCfb))
                {
                    data.Add(fixture);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void The_committed_fixture_still_matches_its_generator(string fixture)
    {
        // The tests read the committed bytes, not freshly generated ones — a self-updating
        // oracle proves nothing. This is what keeps the two from drifting apart silently.
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(ParseFixtures.Build(fixture), fixture);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Every_generator_reproduces_the_committed_bytes_under_any_current_culture(string culture)
    {
        // The test above is what keeps the committed bytes and their generator from drifting, but
        // it only ever runs invariant. So a culture-sensitive format or comparison inside a
        // generator reaches `main` green and then reds on the first machine that regenerates a
        // fixture under another locale — a failure whose cause is nowhere in that machine's diff.
        // tr-TR is load-bearing rather than decorative here: BuildConditionalFormatting picks the
        // one rule that must state `@operator` by comparing a type name against "cellIs", and that
        // capital I is the character tr-TR's casing rules move. Every fixture in one case rather
        // than a case per fixture — the generators share their helpers, so the interesting axis is
        // the culture.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            foreach (string fixture in ParseFixtures.All)
            {
                File.ReadAllBytes(RepoPaths.FixtureInput(fixture))
                    .ShouldBe(ParseFixtures.Build(fixture), $"{fixture} under {culture}");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_stays_under_the_size_limit(string fixture)
    {
        // CONTRIBUTING.md: fixtures are under 200 KB.
        new FileInfo(RepoPaths.FixtureInput(fixture)).Length.ShouldBeLessThan(200 * 1024, fixture);
    }

    [Theory]
    [MemberData(nameof(ZipPackagedFixtures))]
    public void No_committed_part_carries_the_empty_sheetViews_desktop_Excel_refuses(string fixture)
    {
        // RE-141 §§3-4. The stub sheets here used to be <worksheet><sheetViews/></worksheet>, which
        // is invalid twice over — CT_SheetViews requires at least one sheetView, CT_Worksheet
        // requires a sheetData — and desktop Excel refused two committed fixtures over it, each
        // half measured to be enough on its own.
        //
        // Over every ZIP-packaged fixture in this set rather than only the two that were fixed,
        // because SheetStub is shared: the next sheet kind added to any of them would inherit the
        // defect. Read out of the committed bytes, which is what Excel is handed.
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            if (!entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
            {
                continue;
            }

            using Stream part = entry.Open();
            string where = $"{fixture}!{entry.FullName}";

            // Asserted on the parsed element rather than on the two literal spellings the fix
            // happened to remove: `<sheetViews />` and an open/close pair split across lines are
            // the same bytes to Excel, and whoever reintroduces this through SheetStub is as
            // likely to write either. Matched by local name because PARSE/strict-namespace puts
            // these elements in the Strict namespace on purpose.
            foreach (XElement views in XDocument.Load(part).Descendants()
                .Where(static element => element.Name.LocalName == "sheetViews"))
            {
                views.Elements()
                    .Where(static child => child.Name.LocalName == "sheetView")
                    .ShouldNotBeEmpty($"{where} — CT_SheetViews requires at least one sheetView");
            }
        }
    }

    [Theory]
    [MemberData(nameof(ZipPackagedFixtures))]
    public void Every_committed_worksheet_part_carries_the_one_sheetData_desktop_Excel_requires(
        string fixture)
    {
        // The other half of the same root cause, and the half the fix actually ADDED. RE-141 §3
        // measured both: `<sheetViews/>` alone refuses, and so does
        // `<sheetViews><sheetView …/></sheetViews>` with no sheetData — the stub only opens once it
        // carries a sheetData, which is why SheetStub now writes `<worksheet><sheetData/></worksheet>`.
        //
        // The test above pins the half that was REMOVED, so an edit that regressed SheetStub to a
        // bare `<worksheet/>` would leave every assertion in this file green while handing Excel a
        // package it refuses again for the reason §3 names second. Only the ledger's sha256 would
        // notice, and on a checkout with no desktop Excel the plausible response to a moved hash is
        // to refresh it.
        //
        // Scoped to worksheet roots because it is CT_Worksheet that requires the child: measured
        // over the committed tree, all 54 worksheet parts carry exactly one, while CT_Chartsheet
        // and CT_DialogSheet have no sheetData at all and PARSE/workbook-sheets' stubs of those two
        // kinds must stay as they are (§4).
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            if (!entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
            {
                continue;
            }

            using Stream part = entry.Open();
            XElement root = XDocument.Load(part).Root!;

            if (root.Name.LocalName != "worksheet")
            {
                continue;
            }

            // By local name for the same reason as above — PARSE/strict-namespace puts these
            // elements in the Strict namespace on purpose — and as a direct child, because that is
            // where the CT_Worksheet sequence puts it.
            root.Elements()
                .Count(static child => child.Name.LocalName == "sheetData")
                .ShouldBe(
                    1,
                    $"{fixture}!{entry.FullName} — CT_Worksheet requires exactly one sheetData, and "
                        + "desktop Excel refuses the workbook without it (RE-141 §3)");
        }
    }

    [Theory]
    [MemberData(nameof(CompoundFiles))]
    public void The_compound_file_fixture_is_refused_with_its_message(
        string fixture,
        string expectedDetail,
        string otherDetail)
    {
        GraphRunResult result = GraphRun.BuildFile(RepoPaths.FixtureInput(fixture));

        result.FaultCode.ShouldBe(ParseWarnings.OleCompoundFile, fixture);
        result.ExitCode.ShouldBe(3, fixture);
        result.Status.ShouldBe(ReportStatus.InvalidInput, fixture);

        ReportWarning warning = result.Warning(ParseWarnings.OleCompoundFile);
        warning.Severity.ShouldBe(WarningSeverity.Error);

        // Which detail the message carries is the whole point of the pair: the two fixtures
        // share a code and differ only in the remedy they tell the user about.
        warning.Message.ShouldContain(expectedDetail, customMessage: fixture);
        warning.Message.ShouldNotContain(otherDetail, customMessage: fixture);
    }

    [Fact]
    public void The_xlsb_fixture_is_refused_as_W1006_with_the_xlsx_remedy()
    {
        // FS-01's fixture row: "exit 3, result invalid-input, W1006 — not W1003 — naming the part
        // and the 'save as .xlsx' remedy".
        GraphRunResult result = GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.XlsbRefusal));

        result.FaultCode.ShouldBe(ParseWarnings.BinaryWorkbookRefused);
        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);

        ReportWarning warning = result.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(ParseWarnings.BinaryWorkbookRefused);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldBe(
            $"Binary .xlsb workbook: {ParseFixtures.BinaryWorkbookPart}; not supported — save as .xlsx and retry.");

        // The clause a user acts on, asserted on its own as well as inside the sentence: it is the
        // whole reason this refusal has its own code, and it is quoted copy off this repo.
        warning.Message.ShouldContain("save as .xlsx");
    }

    [Fact]
    public void The_xlsb_fixture_is_refused_before_its_binary_part_is_opened()
    {
        // §1.1 refuses on the *declared content type*, which is what makes the placeholder in the
        // committed part legitimate — nothing reads it. Shown two ways, because either alone is
        // weak: the graph the run produced is null (the walk never got past the main part), and
        // the committed bytes say in words that they are not a record stream, so a future reader
        // that did open them would be reading a sentence rather than BIFF12.
        GraphRunResult result = GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.XlsbRefusal));

        result.Graph.ShouldBeNull();

        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(ParseFixtures.XlsbRefusal));
        using var part = new StreamReader(
            package.GetEntry(ParseFixtures.BinaryWorkbookPart).ShouldNotBeNull().Open());

        part.ReadToEnd().ShouldBe(ParseFixtures.BinaryWorkbookPlaceholder);
    }

    [Fact]
    public void The_binary_main_part_declares_the_content_type_FS_01_names()
    {
        // The generator spells the content type itself so the committed bytes are not a function
        // of the constant they test (ParseFixtures.BinaryWorkbookContentType says why). This is the
        // seam that keeps the two copies equal — and it reads the *committed* package, so a fixture
        // regenerated from a mistyped generator fails here rather than agreeing with itself.
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(ParseFixtures.XlsbRefusal));
        using Stream types = package.GetEntry("[Content_Types].xml").ShouldNotBeNull().Open();

        XElement declared = XDocument.Load(types).Root!.Elements()
            .Single(static element => element.Name.LocalName == "Override");

        declared.Attribute("PartName")!.Value.ShouldBe("/" + ParseFixtures.BinaryWorkbookPart);
        declared.Attribute("ContentType")!.Value.ShouldBe(MainPartContentTypes.BinaryWorkbook);
    }

    [Fact]
    public void The_fixture_README_quotes_the_message_the_run_actually_produces()
    {
        // The README states the sentence verbatim under "Expected outcome", and that copy is
        // read by humans writing about this refusal — the work item says the site's public XLSB
        // position cites this code and this wording. Three files now hold the sentence: FS-01's
        // table, ParseWarnings.Messages, and this README. The first two are pinned to each other
        // by ParseWarningsTests.FsTable; the README is the copy that could drift alone, because
        // no test reads it.
        string readme = File.ReadAllText(
            Path.Combine(RepoPaths.Fixture(ParseFixtures.XlsbRefusal), "README.md"));

        string produced = GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.XlsbRefusal))
            .Warning(ParseWarnings.BinaryWorkbookRefused).Message;

        readme.ShouldContain(produced);
        readme.ShouldContain(ParseWarnings.BinaryWorkbookRefused);
    }

    [Fact]
    public void FS_01_does_not_call_the_xlsb_refusal_permanent()
    {
        // W1006 and the demand-gated candidate row are one decision: the refusal is complete and
        // final for the format *today*, and F-PARSE-xlsb-input-filter is the registry saying so
        // without saying "never". A scope or §1.1 line that read "OUT permanently" again would
        // contradict the row while every other test stayed green — the wording is not derived
        // from anything a gate checks.
        //
        // A negative assertion, so the anchor comes first: a document that had lost these lines
        // altogether would otherwise pass by mentioning nothing. Scoped to the lines that name
        // the format rather than to the whole file, because FS-01 may legitimately call some
        // other exclusion permanent — `.xls` is one, and this work item left it alone.
        string[] mentions =
        [
            .. File.ReadAllLines(Path.Combine(RepoPaths.Root, "docs", "FS", "FS-01-parsing-model-styles.md"))
                .Where(static line => line.Contains(".xlsb", StringComparison.Ordinal)),
        ];

        mentions.Length.ShouldBeGreaterThanOrEqualTo(5);

        foreach (string line in mentions)
        {
            line.Contains("permanent", StringComparison.OrdinalIgnoreCase).ShouldBeFalse(line);
        }
    }

    [Fact]
    public void The_strict_fixture_is_unsupported_at_exit_2()
    {
        GraphRunResult result = GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.StrictNamespace));

        // Content, not invalid input: a strict workbook is valid and simply not renderable yet,
        // so no terminal condition is raised and the exit code comes from the FS-09 §4 ladder.
        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Fact]
    public void The_strict_fixture_raises_W1008_at_error_severity()
    {
        ReportWarning warning = GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.StrictNamespace))
            .Warning(ParseWarnings.StrictNamespace);

        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldBe("Strict Open XML workbook; not supported — save as Excel Workbook (.xlsx) and retry.");
    }

    [Fact]
    public void The_strict_fixture_records_the_feature_as_unsupported()
    {
        FeatureEntry entry = GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.StrictNamespace))
            .Features.ShouldHaveSingleItem();

        entry.Id.ShouldBe(Features.F_PARSE_StrictOoxml);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_strict_fixture_stops_before_walking_the_workbook()
    {
        OpcPartGraph graph = GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.StrictNamespace))
            .Graph.ShouldNotBeNull();

        graph.StrictNamespace.ShouldBeTrue();
        graph.OfRole(PartRole.Worksheet).ShouldBeEmpty();
    }

    [Fact]
    public void The_fixture_reads_the_fallback_and_the_understood_choice()
    {
        Read read = ReadAlternateContentFixture();

        // §2.3's three outcomes, in the fixture's own order: the Fallback when the Choice
        // cannot be taken, nothing at all when there is no usable branch, and the Choice when
        // its requirements resolve.
        read.Texts.ShouldBe([
            ParseFixtures.FallbackText,
            ParseFixtures.UnderstoodChoiceText,
            ParseFixtures.PlainText,
        ]);

        read.Texts.ShouldNotContain(ParseFixtures.RejectedChoiceText);
        read.Texts.ShouldNotContain(ParseFixtures.UnusedFallbackText);
    }

    [Fact]
    public void The_surviving_branches_reach_the_cell_model()
    {
        // The restatement this fixture's README asked for "when the worksheet reader lands": it has,
        // so the same committed bytes go through the whole parse and the assertion is about the
        // cells WorksheetReader assembled rather than about the text nodes the §2.3 filter emitted.
        // Both readings are kept — the one above shows which branch was passed through, this one
        // shows what was built from it, and a filter that spliced content at the wrong depth would
        // satisfy the first and fail this.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.McAlternateContent));

        run.Fault.ShouldBeNull();
        Cell[] cells = [.. run.Only.Sheet.Rows.SelectMany(static row => row.Cells)];

        // Row 1's Fallback, row 3's understood Choice, row 4's ignorable-attributed plain row — and
        // nothing at A2, whose element had no usable branch and was skipped whole.
        cells.Select(static cell => cell.Ref.ToA1()).ShouldBe(["A1", "A3", "A4"]);
        cells.SelectMany(CellText.Of).ShouldBe([
            ParseFixtures.FallbackText,
            ParseFixtures.UnderstoodChoiceText,
            ParseFixtures.PlainText,
        ]);

        // The two rejected branches are absent from the model and not merely from the filter's
        // output: neither the Choice requiring an unknown namespace nor the Fallback the understood
        // Choice outranked reached a cell.
        cells.SelectMany(CellText.Of).ShouldNotContain(ParseFixtures.RejectedChoiceText);
        cells.SelectMany(CellText.Of).ShouldNotContain(ParseFixtures.UnusedFallbackText);

        // §2.3's report side survives the longer composition unchanged: the occurrence is what
        // records the skip since RE-1148, and it is the same one the filter-only reading above
        // produced, reached through the whole parse rather than through the filter alone.
        run.Count(ParseWarnings.AlternateContentSkipped).ShouldBe(0);
        run.Feature(Features.F_PARSE_McCompat, FeatureStatus.Skipped).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_fixture_raises_no_warning_at_all()
    {
        Read read = ReadAlternateContentFixture();

        // W1029 fired once here until RE-1148 made §2.3's skip an occurrence and nothing else.
        // The whole array, because two claims ride on it: the skipped element says nothing, and
        // the ignorable x14ac attribute on row 4 added nothing either — honouring mc:Ignorable is
        // observable exactly as silence, and silence is now what the whole part produces.
        read.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_fixture_records_the_skipped_element_as_a_feature_occurrence()
    {
        // FS-00 §3: every deviation from faithful rendering is a ReportBuilder entry. The
        // warning says what happened; this is what makes it visible to a consumer reading
        // feature statuses rather than warning text.
        FeatureEntry entry = ReadAlternateContentFixture().Features.ShouldHaveSingleItem();

        entry.Id.ShouldBe(Features.F_PARSE_McCompat);
        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_fixture_exits_clean_with_its_skip_recorded()
    {
        Read read = ReadAlternateContentFixture();

        // Exit 0 since RE-1148. The skip is still on the record — the occurrence above is
        // `skipped` with a count — and `skipped` is not one of FS-09 §4's disjuncts, so a part
        // whose dropped element changes no printed mark leaves the verdict alone.
        read.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Skipped);
        read.Status.ShouldBe(ReportStatus.Success);
        read.ExitCode.ShouldBe(0);
    }

    /// <summary>What reading the AlternateContent fixture's worksheet produced.</summary>
    private sealed record Read(
        IReadOnlyList<string> Texts,
        IReadOnlyList<ReportWarning> Warnings,
        IReadOnlyList<FeatureEntry> Features,
        ReportStatus Status,
        int ExitCode);

    /// <summary>
    /// Builds the graph over the fixture and then reads its worksheet through the §2.3 filter,
    /// accumulating into one report — the two stages an engine runs back to back.
    /// </summary>
    private static Read ReadAlternateContentFixture()
    {
        var report = new ReportBuilder(GuardedRun.Messages);
        var texts = new List<string>();

        using var stream = new MemoryStream(
            File.ReadAllBytes(RepoPaths.FixtureInput(ParseFixtures.McAlternateContent)),
            writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);

        var graph = OpcPartGraph.Build(package, governor, report);
        GraphPart sheet = graph.OfRole(PartRole.Worksheet).ShouldHaveSingleItem();

        PartReader.Read(
            package,
            governor,
            report,
            sheet.Part.ShouldNotBeNull(),
            sheet.Requirement,
            reader =>
            {
                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.Text)
                    {
                        texts.Add(reader.Value);
                    }
                }

                return texts;
            });

        CompatibilityReport sealed_ = GraphRun.Seal(report);
        return new Read(
            texts,
            sealed_.Warnings,
            sealed_.Features,
            sealed_.Result.Status,
            sealed_.Result.ExitCode);
    }
}
