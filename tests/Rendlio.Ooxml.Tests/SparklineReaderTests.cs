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
    public void The_four_unread_option_families_are_collapsed_to_one_flag()
    {
        // §9.2: one bit and not four values, because §9.6 gives every one of them the same outcome.
        IReadOnlyList<SparklineGroup> groups = Groups(CfFixtures.SparklineUnsupported);
        groups[3].StatesUnreadOptions.ShouldBeTrue();   // @rightToLeft
        groups[4].StatesUnreadOptions.ShouldBeTrue();   // @dateAxis + @minAxisType + @manualMin

        // And an ordinary group does not set it — the flag has to be able to be false, or §9.6 would
        // refuse every sparkline in the tree.
        groups[0].StatesUnreadOptions.ShouldBeFalse();
        Groups(CfFixtures.SparklineLine).ShouldAllBe(group => !group.StatesUnreadOptions);
        Groups(CfFixtures.SparklineColumn).ShouldAllBe(group => !group.StatesUnreadOptions);
    }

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
        CfFixtures.SparklineUnsupported,
    ];

    private static CellRange Range(int fromRow, int fromColumn, int toRow, int toColumn) =>
        new(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn));

    private static IReadOnlyList<SparklineGroup> Groups(string fixture) => Read(fixture).SparklineGroups;

    private static Sheet Read(string fixture) => Run(fixture).Only.Sheet;

    private static WorksheetRunResult Run(string fixture) =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture));
}
