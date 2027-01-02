using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.CfTestRules;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Conditional formatting and sparklines on the page: every workbook under <c>spec/fixtures/CF</c> through
/// the layout engine, and what a rule does to a cell that the engine draws.
/// </summary>
public sealed class CfPageTests
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    private static readonly DxfRecord RedFill = DxfRecord.None with
    {
        Fill = new DxfFill(null, null, Rgba.FromRgb(255, 0, 0)),
    };

    /// <summary>The workbooks that show a format without an engine for formulas, and fit on few pages.</summary>
    public static TheoryData<string> Golden { get; } =
    [
        CfFixtureNames.ColorScale,
        CfFixtureNames.DataBarClassic,
        CfFixtureNames.DataBarX14,
        CfFixtureNames.IconSetsAll,
        CfFixtureNames.DxfMerge,
        CfFixtureNames.PriorityStop,
        CfFixtureNames.TextRules,
        CfFixtureNames.DupUnique,
        CfFixtureNames.SparklineLine,
        CfFixtureNames.SparklineColumn,
        CfFixtureNames.SparklineWinLoss,
        CfFixtureNames.SparklineAxes,
        CfFixtureNames.IconSetsNewer,
    ];

    [Theory]
    [MemberData(nameof(Golden))]
    public void The_pages_of_a_fixture_are_the_committed_ones(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        IrValidator.Validate(run.Result.Ir).Errors.ShouldBeEmpty();

        if (string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), run.Canonical);
        }

        IrJson.Write(run.Result.Ir).ShouldBe(File.ReadAllText(LayoutEngineRun.GoldenPath(fixture)), fixture);
    }

    [Theory]
    [MemberData(nameof(Golden))]
    public void The_pages_of_a_fixture_do_not_depend_on_the_culture_of_the_computer(string fixture)
    {
        byte[] expected = LayoutEngineRun.Layout(fixture).Canonical;
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            foreach (string culture in new[] { "de-DE", "tr-TR", "ar-SA" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                1.5.ToString(CultureInfo.CurrentCulture).ShouldNotBe("1.5", culture);
                LayoutEngineRun.Layout(fixture).Canonical.ShouldBe(expected, culture);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_rules_fill_is_painted_in_the_cells_place_and_ends_with_the_printed_block()
    {
        // The rule covers A1:H9 and the sheet ends at B2: Excel paints A1:B2 of it, blank cells included.
        CfRule notSeven = Rule(CfRuleType.CellIs, "A1", "H9", dxfId: 0) with
        {
            Operator = CfOperator.NotEqual,
            Operands = [new CfOperand(CfOperandKind.Number, 7, Str: null, Bool: null, Ref: null, false, false)],
        };

        IReadOnlyList<IrOp> ops = Page(With(Of([PlainRow(2, Number("B2", 5))]), notSeven), Styles(RedFill)).Ops;
        IrRect red = ops.OfType<IrFillRectOp>().Where(IsRed).ShouldHaveSingleItem().Rect;
        IrTextOp number = ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        red.X.ShouldBeLessThan(number.XPt - 48.0, "column A is red too");
        red.Y.ShouldBeLessThan(number.YBaselinePt - 20.0, "and row 1");
        (red.X + red.W).ShouldBeInRange(number.XPt, number.XPt + 20.0, "column C is not");
    }

    /// <summary>
    /// The characters that the number format of a rule adds to a text go on on the next page like its own. Read off Excel's
    /// pages, for a text that runs to the right and for one that runs to the left.
    /// </summary>
    /// <param name="alignment">The alignment of the text.</param>
    /// <param name="column">Its column: F is on the first page, L on the second.</param>
    /// <param name="next">The page it runs over to.</param>
    [Theory]
    [InlineData(HorizontalAlignment.General, "F", 1)]
    [InlineData(HorizontalAlignment.Right, "L", 0)]
    public void What_the_number_format_of_a_rule_adds_to_a_text_goes_on_on_the_next_page(HorizontalAlignment alignment, string column, int next)
    {
        const string Added = " and what the rule adds behind it goes over the page and on to the next one";
        CfRule twice = Rule(CfRuleType.DuplicateValues, column + "1", column + "2", dxfId: 0);
        StyleTable styles = Second(
            CellFormat.Default with { Alignment = CellAlignment.Default with { Horizontal = alignment } },
            DxfRecord.None with { NumberFormat = new DxfNumberFormat(171, "@\"" + Added + "\"") });
        Sheet sheet = Of(
        [
            PlainRow(1, TestSheets.Text(column + "1", "x", style: 1)),
            PlainRow(2, TestSheets.Text(column + "2", "x", style: 1)),
            PlainRow(3, TestSheets.Text("A3", "first"), TestSheets.Text("J3", "next"), TestSheets.Text("T3", "last")),
        ]);

        On(With(sheet, twice)).ShouldBe(["x" + Added, "x" + Added]);
        On(sheet).ShouldBeEmpty();

        string[] On(Sheet printed) =>
            [.. Pages(printed, styles).Pages[next].Ops.OfType<IrTextOp>().Select(static text => text.Unicode).Where(static text => text[0] == 'x')];
    }

    [Fact]
    public void A_rules_font_border_and_number_format_reach_the_page()
    {
        var edge = new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0, 128, 0));
        DxfRecord format = DxfRecord.None with
        {
            Font = DxfFont.None with { Bold = true, Color = Rgba.FromRgb(0, 0, 255) },
            NumberFormat = new DxfNumberFormat(170, "0.00\" kg\""),
            Border = DxfBorder.None with { Bottom = edge },
        };

        (IReadOnlyList<IrOp> ops, _, IReadOnlyList<IrFont> fonts) =
            Page(With(Of([PlainRow(1, Number("A1", 5))]), Positive("A1", "A1", 0)), Styles(format));

        IrTextOp text = ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        text.Unicode.ShouldBe("5.00 kg");
        fonts.Single(font => font.Id == text.FontId).Weight.ShouldBe(700);
        text.Rgba.ShouldBe(Rgba.FromRgb(0, 0, 255).Value);
        ops.OfType<IrLineOp>().ShouldHaveSingleItem().Rgba.ShouldBe(Rgba.FromRgb(0, 128, 0).Value);

        (ops, _, fonts) = Page(Of([PlainRow(1, Number("A1", 5))]), Styles());
        IrTextOp plain = ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        plain.Unicode.ShouldBe("5");
        fonts.Single(font => font.Id == plain.FontId).Weight.ShouldBe(400);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void The_value_a_bar_or_an_icon_hides_is_not_on_the_page(bool showValue, int texts)
    {
        Sheet sheet = Of([PlainRow(1, Number("A1", 5), Number("B1", 5))]);
        CfRule bar = Rule(CfRuleType.DataBar, "A1", "A1") with { DataBar = Bar with { ShowValue = showValue } };
        CfRule icon = Rule(CfRuleType.IconSet, "B1", "B1", priority: 2) with
        {
            IconSet = new IconSetSpec("3TrafficLights1", [Percent(0), Percent(33), Percent(67)], showValue, Reverse: false),
        };

        IReadOnlyList<IrOp> ops = Page(With(sheet, bar, icon), Styles()).Ops;
        ops.OfType<IrTextOp>().Count().ShouldBe(2 * texts);
        ops.OfType<IrFillPathOp>().ShouldNotBeEmpty();
        ops.OfType<IrFillRectOp>().Any(static op => op.Rgba == Bar.Fill.Value).ShouldBeTrue();

    }

    [Theory]
    [InlineData(5, "5")]
    [InlineData(50, "#")]
    public void A_number_with_no_room_beside_its_icon_is_hashes_in_the_middle_unless_it_is_one_digit(int value, string shown)
    {
        // Excel's page for sheet IconW of tools/oracle-probe/fs04-cf-paint-author.py: a column of two
        // characters, which the icon alone fills. Hashes stand 4 printer pixels right of the middle (FS-03 §8.1).
        Sheet narrow = Of([PlainRow(1, Number("A1", value))], columns: [ColumnsOfWidth(1, 1, 2)]);
        CfRule icon = Rule(CfRuleType.IconSet, "A1", "A1") with
        {
            IconSet = new IconSetSpec("3TrafficLights1", [Percent(0), Percent(33), Percent(67)], ShowValue: true, Reverse: false),
        };

        IReadOnlyList<IrOp> ops = Page(With(narrow, icon), Styles()).Ops;
        IrTextOp text = ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        text.Unicode.ShouldBe(shown);

        IrRect body = ops.OfType<IrClipRectOp>().First().Rect;
        double middle = text.XPt + (text.Glyphs.Sum(static glyph => glyph.AdvPt) / 2d);
        middle.ShouldBe(body.X + OnPaper.InsetPt + (OnPaper.Column(2) / 2d) + 0.48, 0.01);
    }

    [Theory]
    [InlineData(true, 2, true, false, true)]
    [InlineData(true, 2, false, true, false)]
    [InlineData(false, 2, false, true, true)]
    [InlineData(false, 2, true, false, false)]
    [InlineData(true, 3, true, false, false)]
    [InlineData(true, 3, false, true, true)]
    [InlineData(false, 1, true, false, true)]
    [InlineData(false, 1, false, true, false)]
    public void The_first_of_a_bar_and_an_icon_on_a_cell_decides_whether_its_value_is_shown(
        bool barFirst,
        int barPriority,
        bool barShows,
        bool iconShows,
        bool shown)
    {
        // Sheet TwoHide of the same workbook. The icon's priority is 2: beside a bar of the same priority the
        // place in the file decides, beside another one the lower number.
        CfRule bar = Rule(CfRuleType.DataBar, "A1", "A1", barPriority) with { DataBar = Bar with { ShowValue = barShows } };
        CfRule icon = Rule(CfRuleType.IconSet, "A1", "A1", priority: 2) with
        {
            IconSet = new IconSetSpec("3TrafficLights1", [Percent(0), Percent(33), Percent(67)], iconShows, Reverse: false),
        };
        Sheet sheet = Of([PlainRow(1, Number("A1", 5))]);

        IReadOnlyList<IrOp> ops = Page(barFirst ? With(sheet, bar, icon) : With(sheet, icon, bar), Styles()).Ops;

        ops.OfType<IrTextOp>().Count().ShouldBe(shown ? 1 : 0);
        ops.OfType<IrFillPathOp>().ShouldNotBeEmpty();
        ops.OfType<IrFillRectOp>().ShouldContain(static op => op.Rgba == Bar.Fill.Value);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center, 0)]
    [InlineData(HorizontalAlignment.CenterContinuous, 0)]
    [InlineData(HorizontalAlignment.Left, 12)]
    public void An_icon_moves_the_value_beside_it_unless_that_is_centred(HorizontalAlignment horizontal, double moved)
    {
        // Sheet IconAlone of the same workbook, its last row: the icon is 12 pt at 11 pt.
        StyleTable styles = Second(CellFormat.Default with { Alignment = CellAlignment.Default with { Horizontal = horizontal } });
        Sheet sheet = Of([PlainRow(1, Number("A1", 5, style: 1))]);
        CfRule icon = Rule(CfRuleType.IconSet, "A1", "A1") with
        {
            IconSet = new IconSetSpec("3TrafficLights1", [Percent(0), Percent(33), Percent(67)], ShowValue: true, Reverse: false),
        };

        double alone = Page(sheet, styles).Ops.OfType<IrTextOp>().ShouldHaveSingleItem().XPt;
        double beside = Page(With(sheet, icon), styles).Ops.OfType<IrTextOp>().ShouldHaveSingleItem().XPt;
        (beside - alone).ShouldBe(moved, 1e-6);
    }

    [Fact]
    public void A_bar_and_an_icon_on_a_merged_range_end_where_the_page_cuts_it()
    {
        // Two columns with a page for each, and a bar and an icon over both, the icon alone in the middle and
        // so on the cut itself. The first page shows what stands in the first column.
        Sheet sheet = Of([PlainRow(1, Number("A1", 10, style: 1), Number("C1", 1))], columns: [ColumnsOfWidth(1, 2, 60)]) with
        {
            Merges = [Range("A1", "B1")],
        };
        CfRule icon = Rule(CfRuleType.IconSet, "A1", "B1", priority: 3) with
        {
            IconSet = new IconSetSpec("3TrafficLights1", [Percent(0), Percent(33), Percent(67)], ShowValue: false, Reverse: false),
        };

        IReadOnlyList<IrOp> ops = Page(
            With(sheet, Positive("A1", "B1", 0), Rule(CfRuleType.DataBar, "A1", "B1", priority: 2) with { DataBar = Bar }, icon),
            Second(CellFormat.Default with { Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Center } }, RedFill)).Ops;

        IrFillRectOp fill = ops.OfType<IrFillRectOp>().Single(static op => op.Rgba == Rgba.FromRgb(255, 0, 0).Value);
        double cut = fill.Rect.X + fill.Rect.W - CellFillLayer.OverlapPt;
        IrFillRectOp bar = ops.OfType<IrFillRectOp>().Single(static op => op.Rgba == Bar.Fill.Value);

        (bar.Rect.X + bar.Rect.W).ShouldBeGreaterThan(cut + 100);
        ClipOver(bar).ShouldBe(cut, 0.01);
        IrFillPathOp[] glyph = [.. ops.OfType<IrFillPathOp>()];
        glyph.ShouldNotBeEmpty();
        glyph.Select(ClipOver).ShouldAllBe(right => Math.Abs(right - cut) < 0.01);

        // The right edge of what may be painted where one op stands.
        double ClipOver(IrOp drawn)
        {
            var outer = new Stack<double>();
            double right = double.PositiveInfinity;
            foreach (IrOp op in ops.TakeWhile(op => !ReferenceEquals(op, drawn)))
            {
                switch (op)
                {
                    case IrSaveOp:
                        outer.Push(right);
                        break;
                    case IrRestoreOp:
                        right = outer.Pop();
                        break;
                    case IrClipRectOp clip:
                        right = Math.Min(right, clip.Rect.X + clip.Rect.W);
                        break;
                }
            }

            return right;
        }
    }

    [Theory]
    [InlineData(CfFixtureNames.SparklineLine)]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis)]
    public void The_pages_scale_makes_a_sparklines_lines_and_a_bars_axis_thinner(string fixture)
    {
        CfRunResult run = CfRun.Of(fixture);
        double[] whole = Widths(100);

        whole.ShouldNotBeEmpty();
        Widths(50).ShouldBe([.. whole.Select(static width => width / 2)], 1e-9);

        double[] Widths(int scale) =>
        [
            .. Page(
                    run.Sheet with { Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = scale }) },
                    run.Styles)
                .Ops
                .Select(static op => op switch
                {
                    IrStrokePathOp stroke => stroke.WidthPt,
                    IrLineOp line => line.WidthPt,
                    _ => 0,
                })
                .Where(static width => width > 0)
                .Distinct()
                .Order(),
        ];
    }

    [Theory]
    [InlineData(SparklineType.Line, SparklineType.Column, false)]
    [InlineData(SparklineType.Column, SparklineType.Line, true)]
    public void Of_two_sparklines_a_file_states_for_one_cell_the_later_is_drawn(SparklineType first, SparklineType later, bool line)
    {
        // Excel's export of a line and a column sparkline in one cell, in both orders of the file.
        CfRunResult run = CfRun.Of(CfFixtureNames.SparklineLine);
        SparklineGroup group = run.Sheet.SparklineGroups[^1] with { DisplayXAxis = false };

        IReadOnlyList<IrOp> ops = Page(
            run.Sheet with { SparklineGroups = [group with { Type = first }, group with { Type = later }] },
            run.Styles).Ops;

        ops.OfType<IrStrokePathOp>().Any().ShouldBe(line);
    }

    [Fact]
    public void The_colour_of_a_rule_is_over_the_one_a_number_format_states()
    {
        // Excel's export of a negative number under "0.0;[Red]-0.0" is green where a rule says green.
        StyleTable styles = Second(
            CellFormat.Default with { NumberFormatId = 170 },
            DxfRecord.None with { Font = DxfFont.None with { Color = Rgba.FromRgb(0, 128, 0) } });
        Sheet sheet = Of([PlainRow(1, Number("A1", 5, style: 1), Number("B1", 5, style: 1))]);

        IReadOnlyList<IrOp> ops = Page(With(sheet, Positive("B1", "B1", 0)), styles).Ops;

        ops.OfType<IrTextOp>().Select(static op => op.Rgba).ShouldBe(
            [Rgba.FromRgb(255, 0, 0).Value, Rgba.FromRgb(0, 128, 0).Value]);
    }

    [Fact]
    public void A_hatched_fill_of_a_rule_lies_over_the_cells_own_colour()
    {
        // Page 3 of a workbook of Microsoft's: a pattern without a colour over cells that are blue and green.
        var blue = Rgba.FromRgb(0, 0, 200);
        StyleTable plain = Styles();
        var styles = new StyleTable(
            [CellFormat.Default, CellFormat.Default with { FillId = 1 }],
            plain.NamedFormats,
            plain.NamedStyles,
            plain.NumberFormats,
            plain.Fonts,
            [Fill.None, new Fill.Pattern(PatternType.Solid, blue, Rgba.White)],
            plain.Borders,
            [DxfRecord.None with { Fill = new DxfFill(PatternType.LightUp, null, null) }],
            tableStyleCount: 0,
            IndexedPalette.Default);
        Sheet sheet = With(
            Of([PlainRow(1, Number("A1", 5, style: 1))]),
            Positive("A1", "A1", dxfId: 0));

        (IReadOnlyList<IrOp> ops, CompatibilityReport report, _) = Page(sheet, styles);

        IrFillRectOp fill = ops.OfType<IrFillRectOp>().Last();
        fill.Rgba.ShouldBe(Rgba.Black.Value);
        fill.Tile.ShouldNotBeNull().Rgba.ShouldBe(blue.Value);
        report.Features.Single(static entry => entry.Id == Features.F_CF_Dxf).Status.ShouldBe(FeatureStatus.Rendered);
    }

    [Fact]
    public void A_fill_a_rule_gives_suppresses_the_printed_gridlines_and_a_bar_does_not()
    {
        Sheet sheet = Of([PlainRow(1, Number("A1", 5), Number("B1", 5), Number("C1", 5))]) with
        {
            Print = PageSetupRun.Print() with { PrintOptions = PageSetupRun.EmptyPrintOptions with { Gridlines = true } },
        };

        int without = Lines(sheet);
        Lines(With(sheet, Positive("B1", "B1", 0))).ShouldBeLessThan(without);
        Lines(With(sheet, Rule(CfRuleType.DataBar, "B1", "B1") with { DataBar = Bar })).ShouldBe(without);

        static int Lines(Sheet sheet) => Page(sheet, Styles(RedFill)).Ops.OfType<IrLineOp>().Count();
    }

    [Fact]
    public void A_rule_list_written_to_cost_endless_time_ends_at_its_limit()
    {
        // Two thousand rules over the same million cells: without a limit, two thousand million
        // evaluations. The rules past the limit are said to be skipped, and the page is printed.
        CfRule[] rules = [.. Enumerable.Range(1, 2_000).Select(static at => Positive("A1", "Z40000", 0, at))];
        Sheet sheet = Of([PlainRow(1, Number("A1", 5)), PlainRow(40_000, Number("Z40000", 5))]) with
        {
            ConditionalFormatting = [new CfBlock([Range("A1", "Z40000")], rules, Pivot: false)],
        };

        (IReadOnlyList<IrOp> ops, CompatibilityReport report, _) = Page(
            sheet,
            Styles(RedFill),
            ResourceLimits.Defaults with { MaxCfEvaluations = 100_000 });

        ops.ShouldNotBeEmpty();
        report.Warnings.Count(static warning => warning.Code == CfWarnings.LimitExceeded).ShouldBe(1);
        report.Features.Where(static entry => entry.Status == FeatureStatus.Skipped).ShouldNotBeEmpty();
    }

    [Fact]
    public void A_cell_is_evaluated_once_for_all_the_layers_that_ask_about_it()
    {
        // Sixteen cells under one rule: sixteen evaluations are enough for the gridlines, the fills, the
        // borders with their neighbours, the bars and the text, so a limit of sixteen skips nothing.
        Sheet sheet = With(Of([.. Enumerable.Range(1, 4).Select(static row => PlainRow(
            row,
            [.. "ABCD".Select(column => Number(column + row.ToString(CultureInfo.InvariantCulture), 5))]))]), Positive("A1", "D4", 0));

        (IReadOnlyList<IrOp> ops, CompatibilityReport report, _) = Page(
            sheet,
            Styles(RedFill),
            ResourceLimits.Defaults with { MaxCfEvaluations = 16 });

        report.Warnings.Select(static warning => warning.Code).ShouldNotContain(CfWarnings.LimitExceeded);
        ops.OfType<IrFillRectOp>().Count(IsRed).ShouldBe(1, "all sixteen are one area");
    }

    [Fact]
    public void A_page_that_repeats_a_row_repeats_its_bar_and_the_colour_of_its_rule()
    {
        // Sheet BandBar of tools/oracle-probe/fs03-borders.py: Excel draws both again on every page.
        Sheet sheet = Of([PlainRow(1, Number("A1", 5), Number("B1", 1)), PlainRow(2, Number("A2", 1)), PlainRow(3, Number("A3", 1))]) with
        {
            Print = new PrintSettings(
                FitToPage: null,
                PageSetupRun.EmptyPageSetup,
                PrintOptions: null,
                PageMargins: null,
                HeaderFooter: null,
                [new PageBreak(Id: 2, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true)],
                ColumnBreaks: []),
        };
        var titles = new DefinedName(
            DefinedName.PrintTitles,
            LocalSheetId: 0,
            "Sheet1!$1:$1",
            [new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)))]);

        IReadOnlyList<IrPage> pages = Pages(
            With(sheet, Rule(CfRuleType.DataBar, "A1", "A1") with { DataBar = Bar }, Positive("B1", "B1", 0)),
            Styles(RedFill),
            limits: null,
            titles).Pages;

        pages.Count.ShouldBe(2);
        foreach (IrPage page in pages)
        {
            page.Ops.OfType<IrFillRectOp>().Count(static op => op.Rgba == Bar.Fill.Value).ShouldBe(1);
            page.Ops.OfType<IrFillRectOp>().Count(IsRed).ShouldBe(1);
        }
    }

    private static bool IsRed(IrFillRectOp fill) => fill.Rgba == Rgba.FromRgb(255, 0, 0).Value;

    /// <summary>A style table with a second cell format, <c>[Red]0.0</c> as number format 170, and differential formats.</summary>
    private static StyleTable Second(CellFormat format, params DxfRecord[] formats)
    {
        StyleTable plain = Styles();
        return new StyleTable(
            [CellFormat.Default, format],
            plain.NamedFormats,
            plain.NamedStyles,
            new Dictionary<int, string> { [170] = "[Red]0.0" },
            plain.Fonts,
            plain.Fills,
            plain.Borders,
            formats,
            tableStyleCount: 0,
            IndexedPalette.Default);
    }

    private static Cfvo Percent(double value) => new(CfvoType.Percent, value, Gte: true, Formula: null);

    private static DataBarSpec Bar { get; } = new(
        new Cfvo(CfvoType.Num, 0, Gte: true, Formula: null),
        new Cfvo(CfvoType.Num, 10, Gte: true, Formula: null),
        Rgba.FromRgb(0, 0, 255),
        MinLength: 0,
        MaxLength: 100,
        ShowValue: true,
        Gradient: false,
        Border: false,
        BorderColor: null,
        NegativeFill: null,
        NegativeBorderColor: null,
        AxisColor: null,
        DataBarDirection.Context,
        DataBarAxisPosition.None,
        NegativeSameAsPositive: true,
        NegativeBorderSameAsPositive: true);
}
