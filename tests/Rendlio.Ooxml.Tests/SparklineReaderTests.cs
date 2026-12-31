using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-04 §9.1's source model mapped into §9.2's records through the FS-01 §3 seam, asserted against
/// the committed bytes of <c>CF/sparkline-line</c>, <c>CF/sparkline-column</c>,
/// <c>CF/sparkline-winloss</c> and <c>CF/sparkline-unsupported</c>.
/// </summary>
public sealed class SparklineReaderTests
{
    [Fact]
    public void The_sheets_groups_come_back_in_document_order_with_their_types()
    {
        // §9.1: an absent @type is `line`, measured on both sides of Excel (probe §3, §5). The
        // fourth group of CF/sparkline-line states none at all, which is the shape Excel itself
        // writes — so a reader that required the attribute would drop the commonest group there is.
        Groups(CfFixtures.SparklineLine).Select(static group => group.Type).ShouldBe(
            [SparklineType.Line, SparklineType.Line, SparklineType.Line, SparklineType.Line]);

        Groups(CfFixtures.SparklineColumn).ShouldAllBe(group => group.Type == SparklineType.Column);
        Groups(CfFixtures.SparklineWinLoss).ShouldHaveSingleItem().Type.ShouldBe(SparklineType.Stacked);
    }

    [Fact]
    public void A_group_carries_every_sparkline_in_it_and_each_ones_host_and_range()
    {
        // §9.1: "The group's attributes and colours are shared by every sparkline in it." The last
        // group of CF/sparkline-line holds two, which is what makes that sentence testable at all.
        IReadOnlyList<SparklineGroup> groups = Groups(CfFixtures.SparklineLine);
        groups.Select(static group => group.Sparklines.Count).ShouldBe([1, 1, 1, 2]);

        SparklineGroup shared = groups[3];
        shared.Sparklines.Select(static line => line.Host.ToA1()).ShouldBe(["H4", "H5"]);
        shared.Sparklines.Select(static line => line.Source).ShouldBe(
            [Range(4, 1, 4, 6), Range(5, 1, 5, 6)]);

        // Every one of them names the fixture's own sheet, qualified — which is what Excel writes —
        // so the SheetName is the name and not null.
        shared.Sparklines.ShouldAllBe(line => line.SheetName == CfFixtures.SparklineLineSheet);
    }

    [Fact]
    public void The_flag_family_is_read_and_an_absent_flag_is_clear()
    {
        // §9.1: "Excel writes an attribute only when it is on, so absence is never ambiguous."
        SparklineGroup all = Groups(CfFixtures.SparklineLine)[0];
        all.ShowMarkers.ShouldBeTrue();
        all.ShowHigh.ShouldBeTrue();
        all.ShowLow.ShouldBeTrue();
        all.ShowFirst.ShouldBeTrue();
        all.ShowLast.ShouldBeTrue();
        all.ShowNegative.ShouldBeTrue();
        all.DisplayXAxis.ShouldBeTrue();
        all.LineWeightPt.ShouldBe(1.75);
        all.HasPointMarks.ShouldBeTrue();

        SparklineGroup none = Groups(CfFixtures.SparklineLine)[1];
        none.ShowMarkers.ShouldBeFalse();
        none.ShowHigh.ShouldBeFalse();
        none.ShowLow.ShouldBeFalse();
        none.ShowFirst.ShouldBeFalse();
        none.ShowLast.ShouldBeFalse();
        none.ShowNegative.ShouldBeFalse();
        none.DisplayXAxis.ShouldBeFalse();
        none.HasPointMarks.ShouldBeFalse();

        // The measured default, not a guess: the probe stripped @lineWeight out of a saved part and
        // read 0.75 back off Excel's own object model (probe §5).
        none.LineWeightPt.ShouldBe(SparklineGroup.DefaultLineWeightPt);
        none.LineWeightPt.ShouldBe(0.75);
    }

    [Fact]
    public void An_absent_displayEmptyCellsAs_is_zero_and_not_gap()
    {
        // The one default in §9.1 a reader is most likely to get wrong, because Excel's own UI puts
        // `gap` on every group it authors. It is measured on BOTH sides (probe §5): `zero` is the
        // value Excel's writer omits, and an absent attribute is what its reader resolves to.
        IReadOnlyList<SparklineGroup> groups = Groups(CfFixtures.SparklineLine);
        groups[0].EmptyCells.ShouldBe(SparklineEmptyCells.Zero);
        groups[3].EmptyCells.ShouldBe(SparklineEmptyCells.Zero);

        // And the two that state one are read as stated.
        groups[1].EmptyCells.ShouldBe(SparklineEmptyCells.Gap);
        groups[2].EmptyCells.ShouldBe(SparklineEmptyCells.Span);
    }

    [Fact]
    public void All_eight_colour_children_are_resolved_and_an_absent_one_is_null()
    {
        // §9.1's eight, in the section's order. The fixture states a distinguishable colour for each
        // rather than Excel's defaults, so a reader that mapped two children to one member — the
        // easy mistake in a list this long — cannot pass.
        SparklineColors colors = Groups(CfFixtures.SparklineLine)[0].Colors;
        colors.Series.ShouldBe(Rgba.FromRgb(0x1F, 0x77, 0xB4));
        colors.Negative.ShouldBe(Rgba.FromRgb(0xD6, 0x27, 0x28));
        colors.Axis.ShouldBe(Rgba.FromRgb(0x7F, 0x7F, 0x7F));
        colors.Markers.ShouldBe(Rgba.FromRgb(0x94, 0x67, 0xBD));
        colors.First.ShouldBe(Rgba.FromRgb(0x2C, 0xA0, 0x2C));
        colors.Last.ShouldBe(Rgba.FromRgb(0xFF, 0x7F, 0x0E));
        colors.High.ShouldBe(Rgba.FromRgb(0x17, 0xBE, 0xCF));
        colors.Low.ShouldBe(Rgba.FromRgb(0x8C, 0x56, 0x4B));

        // A group that states none carries eight nulls, so §9.5's fallbacks are reachable.
        Groups(CfFixtures.SparklineLine)[1].Colors.ShouldBe(SparklineColors.None);
    }

    [Fact]
    public void A_colour_child_does_not_imply_its_mark_is_drawn()
    {
        // §9.1's measured warning: Excel writes all eight colours on every group, including the five
        // whose flags it never set (probe §3). CF/sparkline-column's last group is that shape — it
        // states every colour and no flag — and a reader that inferred visibility from a colour
        // would have it drawing five marks Excel does not.
        SparklineGroup group = Groups(CfFixtures.SparklineColumn)[3];
        group.Colors.Markers.ShouldNotBeNull();
        group.Colors.High.ShouldNotBeNull();
        group.Colors.Low.ShouldNotBeNull();
        group.Colors.First.ShouldNotBeNull();
        group.Colors.Last.ShouldNotBeNull();

        group.HasPointMarks.ShouldBeFalse();
        group.ShowNegative.ShouldBeFalse();
        group.DisplayXAxis.ShouldBeFalse();
    }

    [Fact]
    public void A_formula_outside_the_grammar_keeps_its_text_and_carries_no_range()
    {
        // §9.2: "`Formula` keeps `xm:f` verbatim so §9.6's `unsupported` detail can quote what it
        // refused, and `Source` is null exactly when §9.1's grammar refused it." A sparkline the
        // engine will not draw is NOT dropped — it still has a host cell to be reported against.
        IReadOnlyList<SparklineGroup> groups = Groups(CfFixtures.SparklineUnsupported);
        Sparkline name = groups[1].Sparklines.ShouldHaveSingleItem();
        name.Formula.ShouldBe("SparkRange");
        name.Source.ShouldBeNull();
        name.SheetName.ShouldBeNull();
        name.Host.ToA1().ShouldBe("H2");

        // A rectangle on a sheet the workbook does not hold parses — it IS a reference — and is
        // refused later, by §9.3's lookup. The two refusals are different facts about the file.
        Sparkline absent = groups[2].Sparklines.ShouldHaveSingleItem();
        absent.Source.ShouldBe(Range(1, 1, 1, 6));
        absent.SheetName.ShouldBe("Absent");
    }

    [Fact]
    public void A_groups_axis_and_its_direction_are_read()
    {
        IReadOnlyList<SparklineGroup> groups = Groups(CfFixtures.SparklineAxes);

        (groups[0].MinAxis, groups[0].MaxAxis).ShouldBe((SparklineAxisEnd.Group, SparklineAxisEnd.Group));
        (groups[1].MinAxis, groups[1].MaxAxis).ShouldBe((SparklineAxisEnd.Individual, SparklineAxisEnd.Group));
        (groups[2].MinAxis, groups[2].MaxAxis).ShouldBe((SparklineAxisEnd.Custom, SparklineAxisEnd.Custom));
        (groups[2].ManualMin, groups[2].ManualMax).ShouldBe((0d, 100d));
        groups[8].MaxAxis.ShouldBe(SparklineAxisEnd.Custom);
        groups[8].ManualMax.ShouldBeNull();

        groups[4].RightToLeft.ShouldBeTrue();
        groups[22].DisplayHidden.ShouldBeTrue();

        // Dates: a flag without a range, and a range with it.
        (groups[7].DateAxis, groups[7].Dates).ShouldBe((true, null));
        groups[10].DateAxis.ShouldBeTrue();
        groups[10].Dates.ShouldBe(new SparklineDates("Axes", Range(3, 1, 3, 6)));
    }

    [Fact]
    public void A_group_that_states_none_of_it_has_an_axis_of_its_own_from_left_to_right()
    {
        foreach (SparklineGroup group in Groups(CfFixtures.SparklineLine))
        {
            (group.MinAxis, group.MaxAxis).ShouldBe((SparklineAxisEnd.Individual, SparklineAxisEnd.Individual));
            (group.ManualMin, group.ManualMax).ShouldBe((null, null));
            (group.DateAxis, group.RightToLeft, group.DisplayHidden).ShouldBe((false, false, false));
            group.Dates.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("rightToLeft=\"yes\"")]
    [InlineData("dateAxis=\"yes\"")]
    [InlineData("displayHidden=\"yes\"")]
    [InlineData("minAxisType=\"foo\"")]
    [InlineData("maxAxisType=\"Group\"")]
    public void An_option_with_a_value_nobody_knows_is_not_stated_and_is_told(string attribute)
    {
        // Measured: Excel opens these, and draws the group as if the attribute were not there.
        WorksheetRunResult run = WorksheetRun.Build(Synthetic(" " + attribute));

        SparklineGroup group = run.Only.Sheet.SparklineGroups.ShouldHaveSingleItem();
        (group.DateAxis, group.RightToLeft, group.DisplayHidden).ShouldBe((false, false, false));
        (group.MinAxis, group.MaxAxis).ShouldBe((SparklineAxisEnd.Individual, SparklineAxisEnd.Individual));
        run.Report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(ParseWarnings.UnknownEnumValue);
    }

    [Theory]
    [InlineData("-12.5", -12.5, 0)]
    [InlineData("1e300", 1e300, 0)]
    [InlineData("abc", 0d, 1)]
    [InlineData("INF", 0d, 1)]
    [InlineData("NaN", 0d, 1)]
    [InlineData("1e400", 0d, 1)]
    public void An_end_that_is_no_number_is_zero_and_is_told(string value, double expected, int warnings)
    {
        // Measured, but for the last one, over which Excel does not open the workbook.
        WorksheetRunResult run = WorksheetRun.Build(Synthetic($" maxAxisType=\"custom\" manualMax=\"{value}\""));

        run.Only.Sheet.SparklineGroups.ShouldHaveSingleItem().ManualMax.ShouldBe(expected);
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(warnings);
        run.Report.Warnings.Count.ShouldBe(warnings);
    }

    [Fact]
    public void The_ends_of_an_axis_are_read_the_same_under_a_culture_with_a_decimal_comma()
    {
        // FS-01 §7. The numbers in CF/sparkline-axes are whole and would come through a wrong culture unharmed;
        // under de-DE that culture takes 0.5 for 5, and 1,5 for a number, which it is not in a file.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            WorksheetRunResult run = WorksheetRun.Build(Synthetic(
                """ minAxisType="custom" manualMin="0.5" maxAxisType="custom" manualMax="1,5" """.TrimEnd()));

            SparklineGroup group = run.Only.Sheet.SparklineGroups.ShouldHaveSingleItem();
            (group.ManualMin, group.ManualMax).ShouldBe((0.5, 0d));
            run.Report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(ParseWarnings.UnknownEnumValue);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("1584", 1584.0, 0)]
    [InlineData("1585", 0.75, 1)]
    [InlineData("1e39", 0.75, 1)]
    public void A_line_no_workbook_of_Excels_can_have_is_reported_and_takes_the_default(
        string value, double points, int warnings)
    {
        WorksheetRunResult run = WorksheetRun.Build(Synthetic($""" lineWeight="{value}" """.TrimEnd()));

        run.Only.Sheet.SparklineGroups.ShouldHaveSingleItem().LineWeightPt.ShouldBe(points);
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(warnings);
        run.Report.Warnings.Count.ShouldBe(warnings);
    }

    /// <summary>A one-group worksheet whose <c>x14:sparklineGroup</c> carries <paramref name="attributes"/>.</summary>
    /// <remarks>
    /// Built here rather than added to <c>CF/sparkline-unsupported</c>: a malformed attribute is a
    /// statement about what this reader does with bytes Excel would never write, and a committed
    /// workbook under <c>spec/</c> owes an observed Excel verdict (FS-00 §11) that such a file
    /// cannot honestly carry.
    /// </remarks>
    /// <param name="attributes">The attribute text, leading space included.</param>
    /// <returns>The container bytes.</returns>
    private static byte[] Synthetic(string attributes) => TestPackage.WithWorksheetBody(
        $"""<sheetData><row r="1"><c r="A1"><v>1</v></c><c r="B1"><v>2</v></c></row></sheetData><extLst><ext uri="{SparklineReader.X14SparklineUri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><x14:sparklineGroups><x14:sparklineGroup{attributes}><x14:sparklines><x14:sparkline><xm:f>A1:B1</xm:f><xm:sqref>H1</xm:sqref></x14:sparkline></x14:sparklines></x14:sparklineGroup></x14:sparklineGroups></ext></extLst>""");

    [Fact]
    public void A_sparkline_ext_is_not_claimed_by_the_conditional_formatting_reader()
    {
        // The seam SheetExtensionList exists for: two FS-04 extensions in one extLst under different
        // uris. A sparkline fixture states no conditionalFormatting at all, so a reader that matched
        // the list by shape rather than by @uri would show up here as CF blocks appearing from
        // nowhere — and the sparkline groups going missing.
        foreach (string fixture in Fixtures)
        {
            Sheet sheet = Read(fixture);
            sheet.ConditionalFormatting.ShouldBeEmpty(fixture);
            sheet.ConditionalFormattingExtensions.ShouldBeEmpty(fixture);
            sheet.SparklineGroups.ShouldNotBeEmpty(fixture);
        }
    }

    [Fact]
    public void Reading_a_sparkline_fixture_reports_nothing_at_the_parse()
    {
        // FS-04 §9.6: "No W25xx code is raised by this section", and the reader's own rule — faithful
        // model building is not a deviation and reports nothing at all. Every §9.6 status is the CF
        // module's, raised where the drawing decision is made; a parse that pre-empted it would
        // double-count every sparkline in the report.
        foreach (string fixture in Fixtures)
        {
            WorksheetRunResult run = Run(fixture);
            run.Report.Warnings.ShouldBeEmpty(fixture);
            // The ids are matched one by one rather than by a shared prefix, and that prefix is not
            // written down here: `gen-features validate` scans source — comments included — for
            // anything shaped like a feature id, and REG001 refuses a truncated one.
            run.Report.Features
                .Where(static entry =>
                    entry.Id == Features.F_CF_SparklineLine
                    || entry.Id == Features.F_CF_SparklineColumn
                    || entry.Id == Features.F_CF_SparklineWinloss)
                .ShouldBeEmpty(fixture);
        }
    }

    private static IReadOnlyList<string> Fixtures =>
    [
        CfFixtures.SparklineLine,
        CfFixtures.SparklineColumn,
        CfFixtures.SparklineWinLoss,
        CfFixtures.SparklineAxes,
        CfFixtures.SparklineUnsupported,
    ];

    private static CellRange Range(int fromRow, int fromColumn, int toRow, int toColumn) =>
        new(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn));

    private static IReadOnlyList<SparklineGroup> Groups(string fixture) => Read(fixture).SparklineGroups;

    /// <summary>The sheet with the charts, which is the first of a workbook that has a second one.</summary>
    private static Sheet Read(string fixture) => Run(fixture).Contents[0].Sheet;

    private static WorksheetRunResult Run(string fixture) =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture));
}
