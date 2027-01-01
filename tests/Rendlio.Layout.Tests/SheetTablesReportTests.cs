using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What the report says of a table whose style asks for something that this release prints otherwise than Excel
/// (FS-01 §6.9): the place is the table, and a part that the table has switched off says nothing.
/// </summary>
public sealed class SheetTablesReportTests
{
    private static readonly DxfRecord Red = DxfRecord.None with
    {
        Font = DxfFont.None with { Bold = true },
        Fill = DxfFill.None with { Pattern = PatternType.Solid, Background = Rgba.FromRgb(0xFF, 0, 0) },
    };

    private static readonly DxfRecord Hatched = Red with { Fill = new DxfFill(PatternType.DarkUp, Rgba.Black, Rgba.White) };

    private static readonly DxfRecord Blended = Red with
    {
        Fill = DxfFill.None with
        {
            Gradient = new Fill.Gradient(
                GradientType.Linear,
                Degree: 0,
                Left: 0,
                Right: 0,
                Top: 0,
                Bottom: 0,
                [new GradientStop(0.0, Rgba.Black), new GradientStop(1.0, Rgba.White)]),
        },
    };

    private static readonly Cell Heading = TestSheets.Text("B2", "Heading");

    private static readonly DxfRecord Tall = Red with { Font = DxfFont.None with { SizePt = 20 } };

    [Fact]
    public void A_table_that_prints_as_in_Excel_adds_nothing()
    {
        // A pattern too: it is drawn as in a cell (FS-01 §6.5).
        foreach (DxfRecord part in new[] { Red, Hatched })
        {
            CompatibilityReport report = Report(part);

            report.Warnings.ShouldBeEmpty();
            report.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Approximated);
        }
    }

    [Fact]
    public void A_blended_part_is_named()
    {
        CompatibilityReport report = Report(Blended);

        report.Warnings.ShouldBeEmpty();
        Approximated(report, Features.F_STY_FillsGradient).Detail.ShouldBe(SheetTables.FillDetail);
    }

    /// <summary>A sheet in black and white, or a draft, prints no fill, so that none is another than Excel's (FS-03 §5.5).</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void No_fill_of_a_part_is_named_where_the_sheet_prints_none(bool blackAndWhite, bool draft)
    {
        PageSetup asked = PageSetupRun.EmptyPageSetup with { BlackAndWhite = blackAndWhite, Draft = draft };
        foreach (DxfRecord part in new[] { Hatched, Blended })
        {
            CompatibilityReport report = Report(part, asked: asked);

            report.Warnings.ShouldBeEmpty();
            report.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Approximated);
        }
    }

    [Fact]
    public void A_part_that_states_a_size_a_number_format_or_an_alignment_is_named()
    {
        DxfRecord[] parts =
        [
            Tall,
            Red with { NumberFormat = new DxfNumberFormat(170, "0.000") },
            Red with { Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Center } },
        ];
        foreach (DxfRecord part in parts)
        {
            CompatibilityReport report = Report(part);

            report.Warnings.ShouldBeEmpty();
            Approximated(report, Features.F_PARSE_Tables).Detail.ShouldBe(SheetTables.TextDetail);
        }
    }

    [Fact]
    public void A_fill_or_a_font_of_the_tables_own_is_named_and_its_lines_are_not()
    {
        foreach (DxfRecord own in new[] { Red with { Font = null }, Red with { Fill = null } })
        {
            Approximated(Report(Red, own: own), Features.F_PARSE_Tables).Detail.ShouldBe(SheetTables.TextDetail);
        }

        DxfRecord lines = DxfRecord.None with
        {
            Border = DxfBorder.None with { Top = new BorderEdge(BorderStyle.Thin, Rgba.Black) },
        };
        Report(Red, own: lines).Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Approximated);
    }

    [Fact]
    public void A_part_that_the_table_has_switched_off_says_nothing()
    {
        CompatibilityReport report = Report(Red, new TableStyleElement(TableStylePart.FirstColumn, Blended));

        report.Warnings.ShouldBeEmpty();
        report.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Approximated);
    }

    [Fact]
    public void The_format_of_the_table_itself_is_asked_too()
    {
        Approximated(Report(Red, own: Blended), Features.F_STY_FillsGradient).Detail.ShouldBe(SheetTables.FillDetail);
    }

    [Theory]
    [InlineData(true, true, 2, true)]
    [InlineData(false, true, 2, false)]
    [InlineData(true, false, 2, false)]
    [InlineData(true, true, 1, false)]
    public void The_buttons_that_Excel_prints_in_a_pivot_table_are_named(bool printed, bool shown, int fields, bool named)
    {
        var field = new PivotAxisField(IsValues: false, Outline: true, Compact: true, BreaksPages: false);
        Sheet sheet = TestSheets.Of(rows: []) with
        {
            PivotTables =
            [
                new SheetPivotTable("P", TestSheets.Range("B2", "C4"), 1, 1, 1, Style: null)
                {
                    Rows = new PivotAxis([.. Enumerable.Repeat(field, fields)], []),
                    FoldButtons = shown,
                    PrintsFoldButtons = printed,
                },
            ],
        };
        var report = new ReportBuilder(LayoutEngineRun.Messages);

        SheetTables.Classify(sheet, StyleTable.Synthetic, report);

        CompatibilityReport sealedReport = CfRun.Seal(report);
        if (named)
        {
            Approximated(sealedReport, Features.F_PARSE_Tables).Detail.ShouldBe(SheetTables.TextDetail);
        }
        else
        {
            sealedReport.Features.ShouldBeEmpty();
        }
    }

    [Fact]
    public void A_probe_finds_the_row_as_high_as_the_page_has_it()
    {
        // The heading's 20 pt text is the style's, and a probe that did not know of it would leave its row at 15 pt.
        LayoutEngine engine = Engine(Tall, null, null, null, out WorkbookModel model, out ReportBuilder report, out TextStage text);
        using (text)
        {
            engine.Probe(model, LayoutEngineRun.Options, report).ShouldHaveSingleItem()
                .Grid.Rows.Single(static row => row.Index == 2).HeightPt.ShouldBeGreaterThan(20.0);
        }
    }

    private static FeatureEntry Approximated(CompatibilityReport report, string feature)
    {
        FeatureEntry entry = report.Features
            .Where(one => one.Id == feature && one.Status == FeatureStatus.Approximated)
            .ToList()
            .ShouldHaveSingleItem();
        ReportLocation where = entry.Locations.ShouldHaveSingleItem();
        (where.Sheet, where.Ref).ShouldBe(("Sheet1", "B2:C4"));
        return entry;
    }

    /// <summary>What a layout reports of one table whose whole look is one format.</summary>
    private static CompatibilityReport Report(DxfRecord whole, TableStyleElement? more = null, DxfRecord? own = null, PageSetup? asked = null)
    {
        LayoutEngine engine = Engine(whole, more, own, asked, out WorkbookModel model, out ReportBuilder report, out TextStage text);
        using (text)
        {
            _ = engine.Layout(model, LayoutEngineRun.Options, report);
            return CfRun.Seal(report);
        }
    }

    private static LayoutEngine Engine(
        DxfRecord whole,
        TableStyleElement? more,
        DxfRecord? own,
        PageSetup? asked,
        out WorkbookModel model,
        out ReportBuilder report,
        out TextStage text)
    {
        StyleTable plain = StyleTable.Synthetic;
        List<TableStyleElement> elements = [new TableStyleElement(TableStylePart.WholeTable, whole)];
        if (more is not null)
        {
            elements.Add(more);
        }

        var styles = new StyleTable(
            plain.CellFormats,
            plain.NamedFormats,
            plain.NamedStyles,
            plain.NumberFormats,
            fonts: [FontRecord.Default with { Name = "Carlito" }],
            plain.Fills,
            plain.Borders,
            own is null ? [] : [own],
            tableStyleCount: 1,
            plain.Palette)
        {
            TableStyles = plain.TableStyles.Add("Mine", new TableStyle("Mine", elements)),
        };
        Sheet sheet = TestSheets.Of(rows: [TestSheets.PlainRow(2, Heading), TestSheets.PlainRow(3)]) with
        {
            Print = PageSetupRun.Print(asked ?? PageSetupRun.EmptyPageSetup),
            Tables =
            [
                new SheetTable(
                    "T",
                    TestSheets.Range("B2", "C4"),
                    HeaderRow: true,
                    TotalRow: false,
                    new TableStyleInfo("MINE", FirstColumn: false, LastColumn: false, RowStripes: true, ColumnStripes: true))
                {
                    BorderDxfId = own is null ? null : 0,
                },
            ],
        };

        report = new ReportBuilder(LayoutEngineRun.Messages);
        text = TextStage.Create(report);
        var inputs = new LayoutInputs(
            styles,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64));
        model = new WorkbookModel(DateSystem.Date1900, [sheet], [], DocProps: null, WorkbookDetections.None);
        return new LayoutEngine(inputs);
    }
}
