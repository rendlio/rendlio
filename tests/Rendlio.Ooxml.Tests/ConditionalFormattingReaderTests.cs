using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="ConditionalFormattingReader"/> against the markup
/// <c>spec/fixtures/PARSE/cf-blocks-parse</c> deliberately does not hold: the shapes that cannot
/// be represented, the attribute values outside their declared sets, and the placements FS-04 §1
/// does not put its elements in.
/// </summary>
/// <remarks>
/// The fixture is a faithful document, so that "a faithful parse reports nothing" is assertable.
/// Everything that has to be dropped or reported lives here, one shape per test, written inline —
/// which is also the only way to write markup Excel would refuse to save.
/// </remarks>
public sealed class ConditionalFormattingReaderTests
{
    [Fact]
    public void A_cfRule_with_no_type_is_dropped_and_reported()
    {
        // FS-04 §1 makes @type required and states no fallback, so there is no rule to build. The
        // drop follows FS-01 OPEN-20's reading of schema-invalid markup — dropped, and the
        // occurrence is the whole entry, because FS-01 offers no warning code for it and W25xx is
        // FS-04's range.
        WorksheetRunResult run = Run("""<conditionalFormatting sqref="A1:A2"><cfRule priority="1"/></conditionalFormatting>""");

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldBeEmpty();
        run.Warnings.ShouldBeEmpty();
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported)
            .Detail.ShouldBe(ConditionalFormattingReader.RuleDroppedDetail);
    }

    [Fact]
    public void A_type_outside_ST_CfType_is_reported_and_the_rule_dropped()
    {
        // Two separate facts, and both are owed: W2010 names the value that was not in the set
        // (FS-01 OPEN-19), and the occurrence records that formatting the file states is not
        // applied. §7's status policy makes it `unsupported` rather than `skipped`, because a CF
        // rule that does not run is output the file asked for and did not get.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="dataBarFuture" priority="1"/></conditionalFormatting>""");

        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("dataBarFuture");
        Blocks(run).ShouldHaveSingleItem().Rules.ShouldBeEmpty();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeTrue();
    }

    [Theory]

    // Absent: §1 makes it required.
    [InlineData("""<cfRule type="cellIs" operator="equal"><formula>1</formula></cfRule>""")]

    // Zero: §1 makes it a *positive* int, and 0 would sort ahead of every real rule.
    [InlineData("""<cfRule type="cellIs" priority="0" operator="equal"><formula>1</formula></cfRule>""")]

    // Negative: refused as an unsigned index first (W2010), then dropped for having none.
    [InlineData("""<cfRule type="cellIs" priority="-1" operator="equal"><formula>1</formula></cfRule>""")]
    public void A_rule_with_no_positive_priority_is_dropped(string rule)
    {
        // §3 step 2 sorts ascending by priority and breaks ties by document order; a rule with no
        // usable priority has no place in that order, and inventing one would silently decide
        // which of two rules paints a cell.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2">{rule}</conditionalFormatting>"""));

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldBeEmpty();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeTrue();
    }

    [Theory]

    // §1: "2 cfvo + 1 color". One cfvo cannot fill DataBarSpec's Min and Max.
    [InlineData("""<dataBar><cfvo type="min"/><color rgb="FF000000"/></dataBar>""")]

    // No colour: DataBarSpec.Fill is not nullable, and a bar with no colour paints nothing.
    [InlineData("""<dataBar><cfvo type="min"/><cfvo type="max"/></dataBar>""")]

    // Two colours: taking the first would silently ignore the second.
    [InlineData(
        """<dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></dataBar>""")]

    // Three cfvos: the same, one level up.
    [InlineData(
        """<dataBar><cfvo type="min"/><cfvo type="num" val="5"/><cfvo type="max"/><color rgb="FF000000"/></dataBar>""")]
    public void A_dataBar_that_cannot_fill_DataBarSpec_drops_its_rule(string bar)
    {
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2"><cfRule type="dataBar" priority="1">{bar}</cfRule></conditionalFormatting>"""));

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldBeEmpty();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeTrue();
    }

    [Fact]
    public void A_colorScale_outside_FS_04_1s_two_or_three_stops_is_kept_for_the_CF_module()
    {
        // The other side of the line: ColorScaleSpec holds lists, so a four-stop scale round-trips
        // and §5.8 — which reads m off the count — keeps the decision. Dropping it here would be
        // this reader deciding an evaluation question, and there is nothing it could report it as
        // that FS-04 would not report better.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="min"/><cfvo type="num" val="1"/><cfvo type="num" val="2"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FF111111"/><color rgb="FF222222"/><color rgb="FF333333"/></colorScale></cfRule></conditionalFormatting>""");

        ColorScaleSpec scale = Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem()
            .ColorScale.ShouldNotBeNull();

        scale.Cfvos.Count.ShouldBe(4);
        scale.Colors.Count.ShouldBe(4);
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    [Fact]
    public void An_iconSet_cfvo_count_is_left_to_FS_04_5_10()
    {
        // §5.10: "n icons require n cfvos" — a claim about the *set name*, which this reader keeps
        // as the file's own string and does not resolve. So a cfvo-less iconSet is kept, and
        // W2508 stays FS-04's to raise if the name turns out to want three.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="iconSet" priority="1"><iconSet iconSet="3Arrows"/></cfRule></conditionalFormatting>""");

        IconSetSpec icons = Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem()
            .IconSet.ShouldNotBeNull();

        icons.SetName.ShouldBe("3Arrows");
        icons.Cfvos.ShouldBeEmpty();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    [Fact]
    public void An_iconSet_with_no_set_name_takes_FS_04_1s_default()
    {
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="iconSet" priority="1"><iconSet/></cfRule></conditionalFormatting>""");

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().IconSet.ShouldNotBeNull()
            .SetName.ShouldBe(ConditionalFormattingReader.DefaultIconSet);
    }

    [Fact]
    public void An_sqref_token_that_names_nothing_is_dropped_and_the_rest_of_the_list_survives()
    {
        // §4.2's range admits nothing outside it, so the token names no cell in any workbook and
        // W1016 — FS-01's only code for a reference it could not place — is the whole story. The
        // status is `skipped` rather than `unsupported` for the same reason the streamed pass uses
        // it for an off-grid cell: nothing that would have printed was lost.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2 ZZZZ1 B1"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula></cfRule></conditionalFormatting>""");

        run.Warning(ParseWarnings.CellOutsideSheetLimits).Message.ShouldContain("ZZZZ1");
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Skipped)
            .Detail.ShouldBe(ConditionalFormattingReader.RangeNotAddressableDetail);
        Blocks(run).ShouldHaveSingleItem().Ranges.ShouldBe([
            new CellRange(new CellRef(1, 1), new CellRef(2, 1)),
            new CellRange(new CellRef(1, 2), new CellRef(1, 2)),
        ]);
    }

    [Theory]

    // A whole-column band. FS-01 §4.6 states the expansion — "a column range rows 1..1 048 576"
    // — so the extent is this module's own documented convention rather than an inference, and
    // FS-04 expects the shape to arrive: its W2509 is for a "whole-column CF range" and its §8
    // caps a statistics domain at the four million cells one costs.
    [InlineData("A:C", 1, 1, CellRef.MaxRow, 3)]

    // The same, reversed: the corners are ordered, so `C:A` is `A:C`.
    [InlineData("C:A", 1, 1, CellRef.MaxRow, 3)]

    // A whole-row band — "a row range spans columns 1..16 384" (§4.6).
    [InlineData("1:3", 1, 1, 3, CellRef.MaxColumn)]

    // The form Excel itself writes for a whole column, which goes through the rectangle arm. Here
    // so the two spellings are pinned to the same extent and cannot drift apart.
    [InlineData("A1:C1048576", 1, 1, CellRef.MaxRow, 3)]
    public void A_whole_band_sqref_token_expands_to_the_extent_FS_01_4_6_states(
        string sqref,
        int fromRow,
        int fromColumn,
        int toRow,
        int toColumn)
    {
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="{sqref}"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula></cfRule></conditionalFormatting>"""));

        Blocks(run).ShouldHaveSingleItem().Ranges.ShouldBe([
            new CellRange(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn)),
        ]);

        // Nothing is reported: the token names cells, so there is no deviation to record — and
        // W1016 would have said it was "outside sheet limits", which is false of `A:C`.
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Theory]

    // Not an A1 range at all.
    [InlineData("nonsense")]

    // Three corners.
    [InlineData("A1:B2:C3")]

    // Mixed ends: neither a rectangle nor a band, and picking one reading would invent the corner
    // the token does not carry.
    [InlineData("A1:C")]
    [InlineData("A:C3")]

    // A band with no separator. §4.6 spells both band forms with one, so a lone letter or digit
    // run matches no production — the same line `DefinedNameGrammar` draws.
    [InlineData("A")]
    [InlineData("7")]

    // Column letters past XFD: 4 letters cannot name a column (§4.2).
    [InlineData("ZZZZ1")]
    public void A_token_outside_FS_04_1s_A1_range_grammar_is_refused(string sqref)
    {
        // Every token here names **no cell**, which is the scope FS-01 OPEN-23 (a) puts on reusing
        // W1016 for something that is not a cell reference.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="{sqref}"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula></cfRule></conditionalFormatting>"""));

        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeTrue();
        Blocks(run).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("dataBar", "", Features.F_CF_DataBar, ConditionalFormattingReader.MissingDataBarDetail)]
    [InlineData("dataBar", "<iconSet><cfvo type=\"percent\" val=\"0\"/></iconSet>", Features.F_CF_DataBar, ConditionalFormattingReader.MissingDataBarDetail)]
    [InlineData("iconSet", "", Features.F_CF_IconSet, ConditionalFormattingReader.MissingIconSetDetail)]
    public void A_rule_that_asks_for_bars_or_icons_and_names_none_is_reported(
        string type,
        string children,
        string feature,
        string detail)
    {
        // Excel prints something else than the plain cells (measured), so the silence would be a lost format.
        WorksheetRunResult run = Run(
            $"""<conditionalFormatting sqref="B2:B6"><cfRule type="{type}" priority="1">{children}</cfRule></conditionalFormatting>""");

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem();
        FeatureEntry entry = run.Feature(feature, FeatureStatus.Unsupported);
        entry.Detail.ShouldBe(detail);
        entry.Locations.Single().Ref.ShouldBe("B2:B6");
    }

    [Fact]
    public void A_block_whose_sqref_addresses_nothing_is_dropped()
    {
        // §3 step 1 attaches "each rule's range union". With no union the block's rules can never
        // match a cell, and the markup meant to format something — so the block goes and the loss
        // is recorded rather than left as a rule that silently never fires.
        WorksheetRunResult run = Run(
            """<conditionalFormatting><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula></cfRule></conditionalFormatting>""");

        Blocks(run).ShouldBeEmpty();
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported)
            .Detail.ShouldBe(ConditionalFormattingReader.RuleDroppedDetail);
    }

    [Fact]
    public void An_empty_block_is_dropped_without_being_called_unsupported()
    {
        // The other half of the rule above. §7's status policy makes lost formatting
        // `unsupported`, which is exit 2 — and an element with no rules in it loses nothing, so
        // reporting the drop unconditionally would fail a clean file on markup a producer or an
        // mc:Fallback can leave behind.
        WorksheetRunResult run = Run("<conditionalFormatting/><sheetData/>");

        Blocks(run).ShouldBeEmpty();
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_block_with_ranges_but_no_rules_is_kept_as_written()
    {
        // Faithful to the markup: the element exists, and §3 step 1 collecting no rules from it is
        // not the same fact as the block never having been there. Nothing is reported either way.
        WorksheetRunResult run = Run("""<conditionalFormatting sqref="A1:A2"/><sheetData/>""");

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_reversed_sqref_range_comes_back_with_its_corners_ordered()
    {
        // "B5:A1" names the same rectangle as "A1:B5", which is the rule FS-01 §4.6's areas
        // already follow — done once here so no consumer has to cope with a From below its To.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="B5:A1"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula></cfRule></conditionalFormatting>""");

        Blocks(run).ShouldHaveSingleItem().Ranges.ShouldBe([
            new CellRange(new CellRef(1, 1), new CellRef(5, 2)),
        ]);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_malformed_flag_takes_the_attributes_own_default_and_not_false()
    {
        // W2010's wording is "default used", and @aboveAverage's default is 1 (§1). Reading a
        // malformed value as false would flip the rule from "above the mean" to "below it" — the
        // opposite of what the file asked for — while the warning claimed the default was used.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="aboveAverage" priority="1" aboveAverage="yes"/></conditionalFormatting>""");

        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("cfRule/@aboveAverage");
        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().AboveAverage.ShouldBeTrue();
    }

    [Fact]
    public void An_operator_outside_its_set_is_reported_and_left_null()
    {
        // The rule still stands: §5.1 decides what an operator-less cellIs matches, and dropping
        // the rule here would take that decision away as well as the stopIfTrue §3 step 4 reads
        // off it.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="approximately"><formula>1</formula></cfRule></conditionalFormatting>""");

        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("approximately");
        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().Operator.ShouldBeNull();
    }

    [Theory]
    [InlineData("containsText", "containsText")]
    [InlineData("notContainsText", "notContains")]
    [InlineData("beginsWith", "beginsWith")]
    [InlineData("endsWith", "endsWith")]
    public void The_operator_Excel_writes_on_a_text_rule_is_no_unknown_value(string type, string written)
    {
        // The other four values of ST_ConditionalFormattingOperator. A text rule is its formula (FS-04
        // §5.2), so the model has nothing to keep of one.
        WorksheetRunResult run = Run(
            $"""<conditionalFormatting sqref="A1:A2"><cfRule type="{type}" priority="1" operator="{written}" text="AL"><formula>LEFT(A1,2)="AL"</formula></cfRule></conditionalFormatting>""");

        run.Warnings.ShouldBeEmpty();
        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().Operator.ShouldBeNull();
    }

    [Fact]
    public void A_cfvo_type_outside_its_set_falls_back_to_num_so_a_missing_val_still_reports()
    {
        // §4 gives no default for @type. `num` is the fallback because its whole meaning is in
        // @val: a cfvo with no usable number then reaches FS-04's W2505, where `min` or `max`
        // would have silently become a threshold the file never wrote.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="quartile"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule></conditionalFormatting>""");

        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("cfvo/@type");
        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().ColorScale.ShouldNotBeNull()
            .Cfvos[0].ShouldBe(new Cfvo(CfvoType.Num, Val: null, Gte: true, Formula: null));
    }

    [Theory]

    // §5.1's `number` production has no leading '+'.
    [InlineData("+1")]

    // An exponent marker with no digits.
    [InlineData("1e")]

    // The invariant culture's own spellings, which double.TryParse accepts whatever the
    // NumberStyles say — and which name no number a cell can hold.
    [InlineData("NaN")]
    [InlineData("Infinity")]

    // Overflows the type: TryParse returns true with +∞ since .NET Core 3.0.
    [InlineData("1e999")]

    // Thousands separators are not in the production either.
    [InlineData("1,000")]
    public void A_token_outside_FS_04_5_1s_number_production_is_an_expression(string formula)
    {
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="equal"><formula>{formula}</formula></cfRule></conditionalFormatting>"""));

        CfOperand operand = Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem()
            .Operands.ShouldHaveSingleItem();

        operand.Kind.ShouldBe(CfOperandKind.Expression);
        operand.Str.ShouldBe(formula);
        operand.Number.ShouldBeNull();
    }

    [Theory]
    [InlineData("B7", false, false)]
    [InlineData("$B7", true, false)]
    [InlineData("B$7", false, true)]
    [InlineData("$B$7", true, true)]
    public void A_cellref_operand_keeps_its_own_dollar_markers(string formula, bool column, bool row)
    {
        // FS-04 §2's ColAbsolute/RowAbsolute, and the one place FS-01 §4.2 keeps the markers
        // rather than discarding them: §5.1 shifts an operand's row/column parts by the evaluated
        // cell's Δ and holds the `$`-marked parts fixed, so absoluteness is what decides whether
        // the reference moves. All four spellings name the same address, so before the amendment
        // all four arrived here identical and §5.1 was unimplementable from the record.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="greaterThan"><formula>{formula}</formula></cfRule></conditionalFormatting>"""));

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().Operands.ShouldHaveSingleItem()
            .ShouldBe(new CfOperand(
                CfOperandKind.Reference,
                null,
                null,
                null,
                new CellRef(7, 2),
                column,
                row));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("\"a\"")]
    [InlineData("TRUE")]
    [InlineData("SUM(A1:A2)")]
    public void Only_a_cellref_operand_carries_absoluteness(string formula)
    {
        // FS-04 §2: the two flags are false on every kind but Reference. A literal has no row or
        // column to mark, so a reader that let a stray flag through would be describing a `$` the
        // file never wrote — and §5.1 would then hold a part fixed that has no part.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="equal"><formula>{formula}</formula></cfRule></conditionalFormatting>"""));

        CfOperand operand = Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem()
            .Operands.ShouldHaveSingleItem();

        operand.Kind.ShouldNotBe(CfOperandKind.Reference);
        operand.ColAbsolute.ShouldBeFalse();
        operand.RowAbsolute.ShouldBeFalse();
    }

    [Theory]

    // A `$` introducing nothing — the row half of A1Reference's own refusal.
    [InlineData("$B$")]
    [InlineData("B$")]

    // Past the addressable grid (FS-01 §4.2), which the operand grammar does not repair.
    [InlineData("$XFE$1")]
    [InlineData("$B$1048577")]
    public void A_dollar_spelling_the_A1_grammar_refuses_is_an_expression_and_not_a_reference(string formula)
    {
        // Keeping the markers widened what the operand grammar *reports*, not what it *admits*:
        // a token §4.2 refuses is still §5.1's whole-rule refusal, kept verbatim for W2501 rather
        // than repaired into an address the file never wrote.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="equal"><formula>{formula}</formula></cfRule></conditionalFormatting>"""));

        CfOperand operand = Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem()
            .Operands.ShouldHaveSingleItem();

        operand.Kind.ShouldBe(CfOperandKind.Expression);
        operand.Str.ShouldBe(formula);
        operand.Ref.ShouldBeNull();
        operand.ColAbsolute.ShouldBeFalse();
        operand.RowAbsolute.ShouldBeFalse();
    }

    [Fact]
    public void A_string_operand_with_an_unescaped_quote_is_not_a_string_literal()
    {
        // §5.1: `'"' (any char, '""' escapes a quote) '"'`. A lone quote inside ends the literal
        // early, so the token as a whole is not one string — refused rather than repaired by
        // guessing where the author meant it to end.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="equal"><formula>"a"b"</formula></cfRule></conditionalFormatting>""");

        CfOperand operand = Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem()
            .Operands.ShouldHaveSingleItem();

        operand.Kind.ShouldBe(CfOperandKind.Expression);
        operand.Str.ShouldBe("\"a\"b\"");
    }

    [Fact]
    public void An_empty_string_operand_is_a_text_literal_and_not_an_expression()
    {
        // The degenerate case of the same production. §5.2 makes an empty needle meaningful, so an
        // empty operand has to arrive as Text("") rather than as an unparseable token.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="equal"><formula>""</formula></cfRule></conditionalFormatting>""");

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().Operands.ShouldHaveSingleItem()
            .ShouldBe(new CfOperand(CfOperandKind.Text, null, string.Empty, null, null, false, false));
    }

    [Fact]
    public void Formula_children_are_kept_for_every_rule_type_not_only_cellIs()
    {
        // §2's comment scopes who *reads* Operands to cellIs and §5 ignores them for the other
        // types — but discarding them at parse would also discard an `expression` rule's formula,
        // which §5 pointedly does not call ignorable and which M4's recalc is the consumer of.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="expression" priority="1"><formula>NOT(ISERROR(A1))</formula></cfRule></conditionalFormatting>""");

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().Operands.ShouldHaveSingleItem()
            .ShouldBe(new CfOperand(CfOperandKind.Expression, null, "NOT(ISERROR(A1))", null, null, false, false));
    }

    [Theory]

    // The plain shape Excel writes: no leading `=` on a cfRule/formula.
    [InlineData("NOT(ISERROR(A1))")]

    // A producer that writes one. §5.11 evaluates "the text of cfRule/formula[1]" and §5.1 keeps a
    // computed operand's text "verbatim"; neither licenses stripping a character, and the engine
    // is the front that owns what a leading `=` means (FS-11 §2.7).
    [InlineData("=NOT(ISERROR(A1))")]

    // Sheet-qualified — a `cellref` under §5.1's grammar until the sheet part, after which it is a
    // computed operand and its text is what reaches the engine. Dropping the sheet name "silently
    // retargets it at this sheet's own cell" (§5.1), which is the one repair explicitly forbidden.
    [InlineData("'Na me'!$A$1")]

    // Whitespace is *not* trimmed off an operand, unlike a cfvo's: the classifier trims to decide
    // the kind, and Str keeps the element's text. Pinned so the two contracts stay distinguishable.
    [InlineData("  SUM(A1:A2)  ")]
    public void An_expression_rules_formula_text_reaches_the_model_exactly_as_the_file_wrote_it(
        string formula)
    {
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2"><cfRule type="expression" priority="1"><formula>{formula}</formula></cfRule></conditionalFormatting>"""));

        CfOperand operand = Rule(run).Operands.ShouldHaveSingleItem();

        operand.Kind.ShouldBe(CfOperandKind.Expression);
        operand.Str.ShouldBe(formula);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_pivot_conditional_format_is_recorded_and_not_acted_on()
    {
        // FS-04 §Scope detects @pivot=1 and reports it with its own W2513, so the flag is carried
        // and nothing is emitted here — the rule is still parsed, because the CF module needs it
        // to report what it skipped.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2" pivot="1"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula></cfRule></conditionalFormatting>""");

        CfBlock block = Blocks(run).ShouldHaveSingleItem();
        block.Pivot.ShouldBeTrue();
        block.Rules.ShouldHaveSingleItem();
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_conditionalFormatting_nested_where_FS_01_3_does_not_put_it_is_not_read()
    {
        // §3's list names the worksheet element's *own* children. A block one level down is markup
        // the streamed pass consumes, so a producer's extension holding CF-shaped children cannot
        // add rules to the sheet.
        WorksheetRunResult run = Run(
            """<sheetPr><conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1"/></conditionalFormatting></sheetPr><sheetData/>""");

        Blocks(run).ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_cfvo_nested_below_a_dataBars_own_children_is_not_read_as_the_bars()
    {
        // The depth guard inside the reader, which mirrors the streamed pass's own. `dataBar` has
        // an `extLst` of its own, and a walk that stepped into it would find the cfvo inside and
        // count three — turning a droppable bar into a plausible one built from a threshold the
        // file hung somewhere else.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="dataBar" priority="1"><dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="FF000000"/><extLst><ext uri="{X}"><cfvo type="num" val="9"/></ext></extLst></dataBar></cfRule></conditionalFormatting>""");

        DataBarSpec bar = Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem()
            .DataBar.ShouldNotBeNull();

        bar.Min.Type.ShouldBe(CfvoType.Min);
        bar.Max.Type.ShouldBe(CfvoType.Max);
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeFalse();
    }

    [Fact]
    public void The_x14_ext_uri_matches_whatever_case_the_producer_wrote_the_GUID_in()
    {
        // The uri is a GUID in registry format, whose hex digits are case-insensitive (RFC 4122
        // §3). FS-04 §1 quotes one spelling of it — with `407d` in lower case — and matching
        // ordinal-exact would drop the whole extension for a producer that wrote `407D`.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri.ToUpperInvariant(),
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        Extensions(run).ShouldHaveSingleItem().Id.ShouldBe("{Z}");
    }

    [Fact]
    public void An_x14_dataBar_stating_nothing_states_nothing()
    {
        // §1's override rule reads absence: "an attribute the x14 element omits overrides nothing".
        // So seven of the eight attributes come back null — not §1's x14 default column, which is a
        // contrast in that table and never a value this reader writes. An absent @minLength must
        // not arrive as the 0 the override would then write over the classic 10, and an absent
        // @axisPosition must not arrive as the `automatic` that would draw an axis line on a bar
        // whose file asked for none.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfRuleExtension entry = Extensions(run).ShouldHaveSingleItem();
        CfDataBarExtension bar = entry.DataBar.ShouldNotBeNull();

        bar.MinLength.ShouldBeNull();
        bar.MaxLength.ShouldBeNull();
        bar.Border.ShouldBeNull();
        bar.Gradient.ShouldBeNull();
        bar.Direction.ShouldBeNull();
        bar.AxisPosition.ShouldBeNull();
        bar.NegativeBarColorSameAsPositive.ShouldBeNull();

        // The eighth is not nullable, and this is the reason: §1's merge gives it "this section's
        // x14 defaults" — 1 — where no twin states it, which is the same value an explicit 1 would
        // merge to. Its statedness carries nothing, so it is not modelled.
        bar.NegativeBarBorderColorSameAsPositive.ShouldBeTrue();
        entry.UnreadContent.ShouldBe(CfUnreadX14Content.None);
    }

    [Fact]
    public void An_x14_attribute_stating_its_classic_counterparts_value_still_comes_back_stated()
    {
        // The other half of the nullable reading, and the half a fallback would pass without: an
        // attribute the element DOES state has to come back stated. Every value here is one §1's
        // classic default column also carries, so a reader that resolved them to a default instead
        // of reading them would still look right on a bar with no twin — and would silently drop
        // the override on one that has a twin.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar border="0" gradient="1" direction="context" axisPosition="none" negativeBarColorSameAsPositive="1"/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfDataBarExtension bar = Extensions(run).ShouldHaveSingleItem().DataBar.ShouldNotBeNull();

        bar.Border.ShouldBe(false);
        bar.Gradient.ShouldBe(true);
        bar.Direction.ShouldBe(DataBarDirection.Context);
        bar.AxisPosition.ShouldBe(DataBarAxisPosition.None);
        bar.NegativeBarColorSameAsPositive.ShouldBe(true);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_x14_flag_outside_its_declared_set_is_reported_and_left_unstated()
    {
        // FS-01 OPEN-19's reading, applied to a nullable member: "the file stated nothing usable,
        // W2010 says so, and the module that owns the default applies it". The module that owns
        // these defaults is FS-04 §1, so the value it gets is null and not x14's own `automatic` —
        // which would put a value on the merge that the file never wrote.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar axisPosition="sideways" gradient="True"/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfDataBarExtension bar = Extensions(run).ShouldHaveSingleItem().DataBar.ShouldNotBeNull();

        bar.AxisPosition.ShouldBeNull();
        bar.Gradient.ShouldBeNull();
        run.Warnings.Count(static warning =>
            string.Equals(warning.Code, ParseWarnings.UnknownEnumValue, StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public void An_x14_cfvos_xm_f_is_read_onto_Cfvo_Formula_and_is_not_unread_content()
    {
        // §1's x14 read list now names "the text of an x14:cfvo's xm:f child, kept verbatim on
        // §2's Cfvo.Formula and resolved by §4 through the external engine", so the element that
        // was the worked example of unread content is content this front reads. Both halves are
        // asserted, because either alone would pass a reader that kept the text and still flagged
        // it, or that cleared the flag and dropped the text.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar><x14:cfvo type="formula"><xm:f>SUM(A1:A2)</xm:f></x14:cfvo><x14:cfvo type="autoMax"/></x14:dataBar></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfRuleExtension entry = Extensions(run).ShouldHaveSingleItem();

        entry.UnreadContent.ShouldBe(CfUnreadX14Content.None);
        entry.DataBar.ShouldNotBeNull().Cfvos[0]
            .ShouldBe(new Cfvo(CfvoType.Formula, Val: null, Gte: true, Formula: "SUM(A1:A2)"));

        // The sibling states no threshold at all, and §2's "Formula is null whenever Val is not"
        // reads the other way too: a type that takes no value takes no formula either.
        entry.DataBar.ShouldNotBeNull().Cfvos[1]
            .ShouldBe(new Cfvo(CfvoType.AutoMax, Val: null, Gte: true, Formula: null));
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]

    // §1's read-list sentence is not conditioned on @type — it is "the text of an x14:cfvo's xm:f
    // child", full stop — so the absent @type that resolves to `num` still keeps the text. What
    // §4 then does with a `num` whose threshold is a formula is §4's; dropping it here would
    // decide that question by silence.
    [InlineData("""<x14:cfvo><xm:f>MAX($B$1:$B$9)*0.8</xm:f></x14:cfvo>""", "MAX($B$1:$B$9)*0.8")]

    // Whitespace around the text is the one normalisation §2 licenses ("trimmed of surrounding
    // whitespace and otherwise unnormalised"). Nothing inside it moves.
    [InlineData("""<x14:cfvo type="formula"><xm:f>  A1 + A2  </xm:f></x14:cfvo>""", "A1 + A2")]

    // An empty xm:f states no threshold — a "" would be a formula text the file never wrote, and
    // §4 would hand the engine an empty string to parse.
    [InlineData("""<x14:cfvo type="formula"><xm:f/></x14:cfvo>""", null)]

    // Open 45's fallback, on the element whose own carrier is xm:f: it wins over the @val beside
    // it, and Val comes back null rather than both being populated.
    [InlineData("""<x14:cfvo type="formula" val="7"><xm:f>SUM(A1:A2)</xm:f></x14:cfvo>""", "SUM(A1:A2)")]
    public void An_x14_cfvos_own_carrier_is_its_xm_f(string cfvo, string? expected)
    {
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar>{{cfvo}}<x14:cfvo type="autoMax"/></x14:dataBar></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>""")));

        Cfvo first = Extensions(run).ShouldHaveSingleItem().DataBar.ShouldNotBeNull().Cfvos[0];

        first.Formula.ShouldBe(expected);
        first.Val.ShouldBeNull();
    }

    [Theory]

    // The x14 side of Open 45: the xm:f wins and the @val beside it is gone from the model.
    [InlineData(
        """<x14:cfvo type="formula" val="7"><xm:f>SUM(A1:A2)</xm:f></x14:cfvo>""",
        CfvoType.Formula,
        "SUM(A1:A2)")]

    // And the same element stating a @val the reader could not have used either way: the loss is
    // that the file stated two carriers, not that one of them parsed.
    [InlineData(
        """<x14:cfvo type="percent" val="not a number"><xm:f>A1</xm:f></x14:cfvo>""",
        CfvoType.Percent,
        "A1")]
    public void An_x14_cfvo_stating_both_carriers_decides_the_contest_and_charges_nothing(
        string cfvo,
        CfvoType type,
        string formula)
    {
        // Open 45's fallback is applied to this element — its own carrier, the xm:f, wins — and §1
        // scopes the occurrence out of the x14 direction while Open 13 stands: the twin-merge
        // bullet keeps the twin's own pair out of the bar ("until it is settled they do not"), so
        // neither carrier of that pair is a threshold the bar renders from and `approximated` —
        // FS-09 §3's "rendered, but a documented deviation applies" — would charge a bar that
        // renders exactly the classic pair it always did. What the merge declines there is the
        // pair, whole, and that is Open 13's entry (CfTwinMerge.Apply), raised where the decision
        // is and where the twin's fate is known — a thing this front cannot see, since an
        // unmatchable twin merges onto nothing at all.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar>{{cfvo}}<x14:cfvo type="autoMax"/></x14:dataBar></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>""")));

        // The contest was really decided — the loser is off the model — so this pins a discard the
        // report is silent about, and not a shape that never reached the branch.
        Extensions(run).ShouldHaveSingleItem().DataBar.ShouldNotBeNull().Cfvos[0]
            .ShouldBe(new Cfvo(type, Val: null, Gte: true, Formula: formula));

        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]

    // The other two rule types §5 gives a cfvo-bearing child, so that all three arms of the
    // dispatch are driven and none can be the one that fell back to the reader's own id.
    [InlineData(
        """<cfRule type="colorScale" priority="1"><colorScale><cfvo type="formula" val="42"><xm:f>SUM(A1:A2)</xm:f></cfvo><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule>""",
        Features.F_CF_ColorScale)]
    [InlineData(
        """<cfRule type="dataBar" priority="1"><dataBar><cfvo type="formula" val="42"><xm:f>SUM(A1:A2)</xm:f></cfvo><cfvo type="max"/><color rgb="FF638EC6"/></dataBar></cfRule>""",
        Features.F_CF_DataBar)]
    [InlineData(
        """<cfRule type="iconSet" priority="1"><iconSet><cfvo type="formula" val="42"><xm:f>SUM(A1:A2)</xm:f></cfvo><cfvo type="percent" val="33"/><cfvo type="percent" val="67"/></iconSet></cfRule>""",
        Features.F_CF_IconSet)]
    public void A_classic_cfvo_stating_both_carriers_records_it_against_the_rules_own_feature(
        string rule,
        string featureId)
    {
        // The mirror, on the element whose own carrier is @val: it is the xm:f that loses, and the
        // entry is owed for the same reason and reads the same way. Open 45 names the id as well as
        // the status — "against the feature its type is registered under" — so an occurrence
        // against this front's own F-PARSE-worksheet would put the row's fact on a feature no CF
        // rule type is registered under, and the same wording governs Open 13 in Rendlio.Layout.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}">{rule}</conditionalFormatting>"""));

        run.Feature(featureId, FeatureStatus.Approximated)
            .Detail.ShouldBe(ConditionalFormattingReader.TwoCarrierCfvoDetail);
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
    }

    [Fact]
    public void A_discarding_cfvo_in_a_child_the_rules_type_does_not_render_records_nothing()
    {
        // The scope half of the row above. §5 reads a rule's <colorScale>, <dataBar> or <iconSet>
        // by the rule's @type, and this reader attaches whichever of the three the file states —
        // so a `colorScale` rule can carry a well-formed <dataBar> that nothing will ever draw.
        // The cfvo that lost a carrier is inside that one, and `approximated` is FS-09 §3's
        // "rendered, but a documented deviation applies": this scale rendered from its own two
        // thresholds, exactly as the file stated them. An occurrence against F-CF-color-scale
        // would put the loss on the feature that did not suffer it, and one against F-CF-data-bar
        // would report a bar the rule does not draw.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="min"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale><dataBar><cfvo type="formula" val="42"><xm:f>SUM(A1:A2)</xm:f></cfvo><cfvo type="max"/><color rgb="FF638EC6"/></dataBar></cfRule></conditionalFormatting>"""));

        // The discard really happened — the <dataBar>'s cfvo kept its @val and dropped the xm:f —
        // so this pins which id the switch chose and not whether it was reached at all.
        Rule(run).DataBar.ShouldNotBeNull().Min
            .ShouldBe(new Cfvo(CfvoType.Formula, Val: 42, Gte: true, Formula: null));

        run.HasFeature(Features.F_CF_ColorScale, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
    }

    [Fact]
    public void The_classic_carrier_that_won_is_the_val_and_the_xm_f_is_gone()
    {
        // The model half of the row above: on a classic cfvo it is @val that survives, so the
        // entry's "the rule is read from the carrier that won" is a statement about this Cfvo.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="formula" val="42"><xm:f>SUM(A1:A2)</xm:f></cfvo><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule></conditionalFormatting>"""));

        Rule(run).ColorScale.ShouldNotBeNull().Cfvos[0]
            .ShouldBe(new Cfvo(CfvoType.Formula, Val: 42, Gte: true, Formula: null));
    }

    [Fact]
    public void Three_cfvos_each_stating_both_carriers_are_one_occurrence_and_not_three()
    {
        // Open 45's cadence, which is the half a per-cfvo call site gets wrong without ever being
        // visible in a single-stop test: "the RULE counts one approximated occurrence". A scale has
        // as many cfvos as it has stops, and ReportBuilder.Add raises the count per call.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="formula" val="1"><xm:f>A1</xm:f></cfvo><cfvo type="formula" val="2"><xm:f>A2</xm:f></cfvo><cfvo type="formula" val="3"><xm:f>A3</xm:f></cfvo><color rgb="FF000000"/><color rgb="FF808080"/><color rgb="FFFFFFFF"/></colorScale></cfRule></conditionalFormatting>"""));

        run.Feature(Features.F_CF_ColorScale, FeatureStatus.Approximated).Count.ShouldBe(1);
    }

    [Fact]
    public void A_rule_this_reader_dropped_records_no_discarded_carrier()
    {
        // A dataBar short of §1's "2 cfvo + 1 color" is dropped whole, and a rule that renders
        // nothing approximated nothing — so the drop is the only entry the run carries. Raising
        // both would have the report say the bar rendered from a threshold and that there was no
        // bar.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><cfRule type="dataBar" priority="1"><dataBar><cfvo type="formula" val="42"><xm:f>SUM(A1:A2)</xm:f></cfvo><color rgb="FF638EC6"/></dataBar></cfRule></conditionalFormatting>"""));

        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Approximated).ShouldBeFalse();
        run.Feature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported)
            .Detail.ShouldBe(ConditionalFormattingReader.RuleDroppedDetail);
    }

    [Theory]

    // One carrier only: nothing was discarded, so nothing is reported. These are the rows that
    // keep the entry above from being raised on every formula cfvo in the wild.
    [InlineData("""<cfvo type="formula"><xm:f>SUM(A1:A2)</xm:f></cfvo>""")]
    [InlineData("""<cfvo type="formula" val="A1+1"/>""")]

    // §2 makes autoMin/autoMax valueless, so the @val beside the xm:f held no threshold to lose.
    [InlineData("""<cfvo type="autoMin" val="0"><xm:f>A1</xm:f></cfvo>""")]

    // An xm:f with no text states no threshold — the same answer Cfvo.Formula gets — so the @val
    // beside it won no contest and the entry would assert a discard that did not happen.
    [InlineData("""<cfvo type="num" val="5"><xm:f/></cfvo>""")]
    [InlineData("""<cfvo type="num" val="5"><xm:f>   </xm:f></cfvo>""")]
    public void A_cfvo_that_discarded_no_carrier_reports_nothing(string cfvo)
    {
        // Driven on the classic element, which is the direction §1 charges at all: on an x14:cfvo
        // the occurrence is scoped out however the contest goes, so a negative written there would
        // pass just as well on a reader that had stopped deciding the contest.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><cfRule type="dataBar" priority="1"><dataBar>{cfvo}<cfvo type="max"/><color rgb="FF638EC6"/></dataBar></cfRule></conditionalFormatting>"""));

        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Approximated).ShouldBeFalse();
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_xm_f_leaves_the_val_beside_it_on_the_model()
    {
        // The model half of the row above, and the one that makes the two agree: an empty xm:f
        // states no threshold, so it is not the element's carrier winning empty — the @val is
        // simply the only threshold stated, and it is kept. The other reading (an empty carrier
        // wins and Val comes back null) is the one the entry would have been asserting.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar><x14:cfvo type="num" val="5"><xm:f/></x14:cfvo><x14:cfvo type="autoMax"/></x14:dataBar></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        Extensions(run).ShouldHaveSingleItem().DataBar.ShouldNotBeNull().Cfvos[0]
            .ShouldBe(new Cfvo(CfvoType.Num, Val: 5, Gte: true, Formula: null));
    }

    [Fact]
    public void The_first_xm_f_that_states_a_threshold_is_the_one_kept()
    {
        // "First one kept" means the first that states one: a second xm:f states the threshold
        // twice over, and taking the last would make the answer depend on how far the reader had
        // walked — but an empty child is not a statement to be first, here or in the entry above.
        // Both orders, so neither reading can pass by accident.
        Cfvo Read(string children) => Extensions(Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar><x14:cfvo type="formula">{{children}}</x14:cfvo><x14:cfvo type="autoMax"/></x14:dataBar></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""))))
            .ShouldHaveSingleItem().DataBar.ShouldNotBeNull().Cfvos[0];

        Read("""<xm:f/><xm:f>A1</xm:f>""").Formula.ShouldBe("A1");
        Read("""<xm:f>A1</xm:f><xm:f>A2</xm:f>""").Formula.ShouldBe("A1");
    }

    [Theory]

    // An icon set is read in a rule of that type, and named in any other.
    [InlineData("""<x14:iconSet iconSet="3Symbols"><x14:cfIcon iconSet="3Flags" iconId="0"/></x14:iconSet>""", CfUnreadX14Content.IconSet, "dataBar")]
    [InlineData("""<x14:colorScale><x14:cfvo type="min"/><x14:cfvo type="max"/></x14:colorScale>""", CfUnreadX14Content.ColorScale)]

    // A cfIcon the producer hung on the rule itself rather than inside an iconSet. Its own member,
    // because it is a different element from the one above and the enum names what was met.
    [InlineData("""<x14:cfIcon iconSet="3Flags" iconId="0"/>""", CfUnreadX14Content.CfIconList)]

    // An x14 child §1 names nowhere, and a child in neither extension namespace.
    [InlineData("""<x14:dxf/>""", CfUnreadX14Content.Other)]
    [InlineData("""<xm:sqref>Z9</xm:sqref>""", CfUnreadX14Content.Other)]
    public void An_unread_x14_cfRule_child_is_named_by_the_element_the_reader_met(
        string child,
        CfUnreadX14Content expected,
        string type = "iconSet")
    {
        // Open 14's branch: "widen CfRuleExtension to name the unread element (an enum, not the
        // subtree — FS-01 §3 owns the read list and this must not become a second parse of x14)".
        // So each answer is the element at the level this walk reaches: the iconSet row carries an
        // x14:cfIcon inside it and still answers IconSet, which is what "not the subtree" means.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="{{type}}" id="{Z}">{{child}}</x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>""")));

        Extensions(run).ShouldHaveSingleItem().UnreadContent.ShouldBe(expected);
    }

    [Fact]
    public void An_icon_set_of_the_newer_part_keeps_its_priority_its_thresholds_and_its_icons()
    {
        CfRuleExtension rule = NewerIcons(
            """priority="7" stopIfTrue="1" """,
            """iconSet="4Rating" custom="1" showValue="0" reverse="1" """,
            """<x14:cfvo type="percent"><xm:f>0</xm:f></x14:cfvo><x14:cfvo type="num" gte="0"><xm:f>12.5</xm:f></x14:cfvo>"""
            + """<x14:cfvo type="num"><xm:f>$C$1</xm:f></x14:cfvo><x14:cfvo type="formula"><xm:f>$C$1*2</xm:f></x14:cfvo>"""
            + """<x14:cfIcon iconSet="3Flags" iconId="2"/><x14:cfIcon iconSet="NoIcons" iconId="0"/>""");

        (rule.Priority, rule.StopIfTrue, rule.UnreadContent).ShouldBe((7, true, CfUnreadX14Content.None));
        IconSetSpec set = rule.IconSet.ShouldNotBeNull();
        (set.SetName, set.ShowValue, set.Reverse, set.Newer).ShouldBe(("4Rating", false, true, true));
        set.CustomIcons.ShouldBe([new CfCustomIcon("3Flags", 2), new CfCustomIcon("NoIcons", 0)]);

        // A number is a number, and a num that names a cell is worked out as a formula is (measured).
        set.Cfvos.Select(static cfvo => (cfvo.Type, cfvo.Val, cfvo.Gte, cfvo.Formula)).ShouldBe(
        [
            (CfvoType.Percent, 0d, true, null),
            (CfvoType.Num, 12.5, false, null),
            (CfvoType.Formula, null, true, "$C$1"),
            (CfvoType.Formula, null, true, "$C$1*2"),
        ]);
    }

    [Fact]
    public void The_thresholds_of_a_newer_icon_set_are_read_the_same_under_a_culture_with_a_decimal_comma()
    {
        // Under de-DE that culture takes 12.5 for 125, and 12,5 for a number, which is a formula in a file.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CfRuleExtension rule = NewerIcons(
                "priority=\"-3\"",
                "iconSet=\"3Stars\"",
                """<x14:cfvo type="num"><xm:f>-2.5</xm:f></x14:cfvo><x14:cfvo type="percent"><xm:f>12.5</xm:f></x14:cfvo>"""
                + """<x14:cfvo type="num"><xm:f>12,5</xm:f></x14:cfvo>""");

            rule.Priority.ShouldBe(-3);
            rule.IconSet.ShouldNotBeNull().Cfvos.Select(static cfvo => (cfvo.Type, cfvo.Val, cfvo.Formula)).ShouldBe(
            [
                (CfvoType.Num, -2.5, null),
                (CfvoType.Percent, 12.5, null),
                (CfvoType.Formula, null, "12,5"),
            ]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("priority=\"0\"", 0)]
    [InlineData("priority=\"-3\"", -3)]
    [InlineData("priority=\"abc\"", null)]
    [InlineData("", null)]
    public void A_newer_rule_may_have_any_whole_priority_and_without_one_it_is_none(string attribute, int? priority) =>
        NewerIcons(attribute, "iconSet=\"3Stars\"", string.Empty).Priority.ShouldBe(priority);

    [Fact]
    public void Icons_named_by_a_set_that_does_not_say_it_is_custom_do_not_count()
    {
        const string icon = """<x14:cfIcon iconSet="3Flags" iconId="0"/>""";

        NewerIcons("priority=\"1\"", "iconSet=\"3Stars\"", icon).IconSet.ShouldNotBeNull().CustomIcons.ShouldBeNull();
        NewerIcons("priority=\"1\"", "iconSet=\"3Stars\" custom=\"1\"", icon).IconSet.ShouldNotBeNull()
            .CustomIcons.ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_block_of_the_newer_part_says_whether_it_is_a_pivot_tables()
    {
        static string Block(string pivot) =>
            $"""<x14:conditionalFormatting{pivot}><x14:cfRule type="iconSet" priority="1"><x14:iconSet iconSet="3Stars"/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting>""";

        Extensions(Run(Ext(
                ConditionalFormattingReader.X14ConditionalFormattingUri,
                $"<x14:conditionalFormattings>{Block(" pivot=\"1\"")}{Block(string.Empty)}</x14:conditionalFormattings>")))
            .Select(static rule => rule.Pivot).ShouldBe([true, false]);
    }

    [Fact]
    public void A_newer_rule_in_a_block_without_cells_is_told_as_dropped()
    {
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="iconSet" priority="1"><x14:iconSet iconSet="3Stars"/></x14:cfRule></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        run.Report.Features.Single(static entry => entry.Status == FeatureStatus.Unsupported).Detail
            .ShouldBe(ConditionalFormattingReader.RuleDroppedDetail);
    }

    /// <summary>One <c>x14:iconSet</c> rule over <c>A1:A2</c>, as the reader hands it on.</summary>
    private static CfRuleExtension NewerIcons(string rule, string set, string children) => Extensions(Run(Ext(
        ConditionalFormattingReader.X14ConditionalFormattingUri,
        $"""<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="iconSet" {rule}><x14:iconSet {set}>{children}</x14:iconSet></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>""")))
        .ShouldHaveSingleItem();

    [Fact]
    public void Two_unread_x14_elements_are_both_named_whatever_order_they_are_written_in()
    {
        // The reason the carrier is a flags enum and not "the first one seen": a rule may hold
        // more than one element off the read list, and an OR is order-free where a first-wins
        // field would make the report depend on how the producer serialised the subtree.
        const string icons = """<x14:iconSet iconSet="3Symbols"/>""";
        const string scale = """<x14:colorScale/>""";

        CfUnreadX14Content Read(string children) => Extensions(Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}">{{children}}</x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""))))
            .ShouldHaveSingleItem().UnreadContent;

        Read(icons + scale).ShouldBe(CfUnreadX14Content.IconSet | CfUnreadX14Content.ColorScale);
        Read(scale + icons).ShouldBe(CfUnreadX14Content.IconSet | CfUnreadX14Content.ColorScale);
    }

    [Fact]
    public void An_x14_dataBar_child_off_the_read_list_is_the_rules_unread_content_too()
    {
        // §1's read list reaches inside the x14:dataBar — four colours and the cfvos — so a child
        // of it that is not one of those is unread content of the rule, not of nothing. The bar
        // itself is still read: the flag records what was skipped, it does not discard the element
        // it was skipped inside.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar minLength="0"><x14:fillColor rgb="FF000000"/></x14:dataBar></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfRuleExtension entry = Extensions(run).ShouldHaveSingleItem();

        entry.UnreadContent.ShouldBe(CfUnreadX14Content.Other);
        entry.DataBar.ShouldNotBeNull().MinLength.ShouldBe(0);
    }

    [Fact]
    public void An_x14_rule_with_no_id_still_carries_its_sqref()
    {
        // Half a twin key is still worth handing on: §1 matches on the GUID *and* xm:sqref, and a
        // carrier entry that dropped itself for want of one would take the ranges with it.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfRuleExtension entry = Extensions(run).ShouldHaveSingleItem();

        entry.Id.ShouldBeNull();
        entry.Ranges.ShouldBe([new CellRange(new CellRef(1, 1), new CellRef(2, 1))]);
    }

    [Fact]
    public void Every_x14_rule_of_one_block_shares_that_blocks_sqref()
    {
        // xm:sqref is a sibling of the rules and scopes all of them, the way a classic block's
        // @sqref scopes its cfRules. It also arrives *after* them in document order, which is why
        // the entries are combined once the element closes.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{A}"><x14:dataBar/></x14:cfRule><x14:cfRule type="dataBar" id="{B}"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2 B1</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        Extensions(run).Select(static entry => entry.Id).ShouldBe(["{A}", "{B}"]);
        Extensions(run).ShouldAllBe(entry => entry.Ranges.Count == 2);
    }

    [Fact]
    public void An_x14_ext_uri_the_CF_module_does_not_own_is_left_alone()
    {
        // The same markup under a different uri. FS-04 §1 names one extension; an ordinary
        // workbook carries several, and reading them by shape rather than by uri would claim
        // sparklines, slicers and data-validation extensions as conditional formatting.
        WorksheetRunResult run = Run(Ext(
            "{05C60535-1F16-4fd2-B633-F4F36F0B64E0}",
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        Extensions(run).ShouldBeEmpty();
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_sqref_keeps_no_trace_of_FS_01_4_2s_absolute_markers()
    {
        // §4.2 discards the `$` markers on a reference naming a *fixed area*, and a CF range is
        // one: it is a set of cells, so `$A$1:$B$3` and `A1:B3` are the same set — and a reader
        // that refused the marked spelling would drop the whole block on a hand-authored producer.
        // The markers are kept only on FS-04 §5.1's cellIs operand, which §5.1 *shifts*; the
        // assertions on ReadOperand a few hundred lines up are the other side of that rule.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="$A$1:$B$3 $D$2"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula></cfRule></conditionalFormatting>""");

        Blocks(run).ShouldHaveSingleItem().Ranges.ShouldBe([
            new CellRange(new CellRef(1, 1), new CellRef(3, 2)),
            new CellRange(new CellRef(2, 4), new CellRef(2, 4)),
        ]);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_xm_sqref_written_before_its_rules_still_keys_them()
    {
        // §1 names the twin key as "@id (GUID) and xm:sqref" and fixes no order between the two.
        // Excel writes the sqref last, so a reader that keyed each rule as it met it would pass
        // every Excel file and hand FS-04 an unkeyable twin on a producer that writes it first.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><xm:sqref>B2:B4</xm:sqref><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar/></x14:cfRule></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfRuleExtension entry = Extensions(run).ShouldHaveSingleItem();

        entry.Id.ShouldBe("{Z}");
        entry.Ranges.ShouldBe([new CellRange(new CellRef(2, 2), new CellRef(4, 2))]);
    }

    [Fact]
    public void One_x14_blocks_sqref_does_not_reach_the_next_block()
    {
        // Each `x14:conditionalFormatting` carries its own half of the key. A reader holding the
        // ranges across blocks would key the second rule to the cells of the first, and §1's
        // override would then fire on a range the file never wrote it for — the block stating no
        // sqref at all is the case that makes a leak visible rather than merely wrong.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{A}"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{B}"><x14:dataBar/></x14:cfRule><xm:sqref>C5:C6</xm:sqref></x14:conditionalFormatting><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{C}"><x14:dataBar/></x14:cfRule></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        Extensions(run).Select(static entry => entry.Id).ShouldBe(["{A}", "{B}", "{C}"]);
        Extensions(run).Select(static entry => entry.Ranges).ShouldBe([
            new[] { new CellRange(new CellRef(1, 1), new CellRef(2, 1)) },
            [new CellRange(new CellRef(5, 3), new CellRef(6, 3))],
            [],
        ]);
    }

    [Fact]
    public void An_x14_length_stating_its_own_default_is_not_the_same_as_stating_nothing()
    {
        // `maxLength="100"` is x14's own default written out. It has to come back as 100 and not
        // as null, because null is what §1's override reads as "the x14 side said nothing, keep
        // the classic 90" — collapsing the two would render a file that explicitly asked for 100
        // at 90, while An_x14_dataBar_stating_nothing_takes_FS_04_1s_x14_defaults still passed.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar minLength="0" maxLength="100"/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfDataBarExtension bar = Extensions(run).ShouldHaveSingleItem().DataBar.ShouldNotBeNull();

        (bar.MinLength, bar.MaxLength).ShouldBe((0, 100));
    }

    [Fact]
    public void An_x14_rule_carrying_no_dataBar_is_still_handed_on_with_its_key()
    {
        // §1 reads a dataBar and an iconSet, so an x14 rule holding anything else models nothing —
        // but dropping the entry would take the twin key with it, and with it the report that such a
        // rule was seen and not read.
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            """<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="expression" id="{Z}"><xm:f>A1&gt;0</xm:f></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>"""));

        CfRuleExtension entry = Extensions(run).ShouldHaveSingleItem();

        entry.Id.ShouldBe("{Z}");
        entry.Type.ShouldBe(CfRuleType.Expression);
        entry.Ranges.ShouldBe([new CellRange(new CellRef(1, 1), new CellRef(2, 1))]);
        entry.DataBar.ShouldBeNull();

        // `Other`, and this is the shape that keeps CfUnreadX14Content honest about its own scope:
        // an xm:f is read where §1's list puts it — under an x14:cfvo — and nowhere else. Here it
        // is a child of the x14:cfRule itself, which is an x14 expression rule's own condition and
        // not a threshold, so it is content this front did not read.
        entry.UnreadContent.ShouldBe(CfUnreadX14Content.Other);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_classic_twin_ext_uri_matches_whatever_case_the_producer_wrote_the_GUID_in()
    {
        // The same RFC 4122 §3 rule the x14 CF uri is matched under, on the other half of §1's
        // twin key: registry-format GUIDs have case-insensitive hex digits, so an ordinal-exact
        // test against §1's one spelling would leave the rule with no TwinId — after which §1's
        // match would silently fall back on `xm:sqref` alone, which "cannot choose between rules
        // that all share their block's @sqref".
        WorksheetRunResult run = Run(ClassicTwin(
            ConditionalFormattingReader.ClassicTwinIdUri.ToLowerInvariant(),
            "<x14:id>{Z}</x14:id>"));

        Rule(run).TwinId.ShouldBe("{Z}");
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_ext_under_a_cfRule_that_is_not_FS_04_1s_twin_key_leaves_TwinId_null()
    {
        // The decoy a uri-blind reader would claim. §1 names one uri on the classic side, and an
        // `x14:id` under any other ext is a producer's own business — reading it would key the
        // twin match on a GUID that means something else entirely.
        WorksheetRunResult run = Run(ClassicTwin("{05C60535-1F16-4fd2-B633-F4F36F0B64E0}", "<x14:id>{Z}</x14:id>"));

        Rule(run).TwinId.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_ext_holding_no_x14_id_leaves_TwinId_null_rather_than_empty()
    {
        // §1: "null when the rule states no such ext" — and an ext that states no id states no
        // key either. The distinction matters downstream: §1 makes an x14 twin with no `@id`
        // unmatchable, so a "" here would be a key that could match one.
        WorksheetRunResult run = Run(ClassicTwin(
            ConditionalFormattingReader.ClassicTwinIdUri,
            "<x14:sparklineGroups/>"));

        Rule(run).TwinId.ShouldBeNull();
    }

    [Fact]
    public void A_second_twin_ext_under_one_cfRule_does_not_displace_the_first()
    {
        // §2's CfRule holds one TwinId and §1 states one ext, so a rule stating two is markup the
        // record cannot hold whole. Document order decides — the tie-break §1 already applies to
        // a duplicate @priority — and, more importantly, the second `extLst` is *consumed*: a
        // reader that claimed it without reading it would leave the walk inside it and read its
        // children as the rule's own.
        WorksheetRunResult run = Run(ClassicTwin(
            ConditionalFormattingReader.ClassicTwinIdUri,
            "<x14:id>{FIRST}</x14:id>",
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""<extLst><ext uri="{{ConditionalFormattingReader.ClassicTwinIdUri}}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}"><x14:id>{SECOND}</x14:id></ext></extLst>""")));

        Rule(run).TwinId.ShouldBe("{FIRST}");
        Rule(run).Type.ShouldBe(CfRuleType.CellIs);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_x14_id_below_a_dataBars_own_extLst_is_not_read_as_the_rules()
    {
        // The depth guard again (see A_cfvo_nested_below_a_dataBars_own_children_is_not_read_as
        // _the_bars): §1 puts the twin key on `cfRule/extLst`, and `dataBar` has an `extLst` of
        // its own. A walk that stepped into it would key the twin match on a GUID one level down.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $$"""<conditionalFormatting sqref="A1:A2"><cfRule type="dataBar" priority="1"><dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="FF000000"/><extLst><ext uri="{{ConditionalFormattingReader.ClassicTwinIdUri}}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}"><x14:id>{Z}</x14:id></ext></extLst></dataBar></cfRule></conditionalFormatting>"""));

        CfRule rule = Rule(run);

        rule.TwinId.ShouldBeNull();
        rule.DataBar.ShouldNotBeNull().Min.Type.ShouldBe(CfvoType.Min);
    }

    [Fact]
    public void An_id_the_twin_ext_states_outside_the_x14_namespace_leaves_TwinId_null()
    {
        // The namespace half of §1's read list: it names `x14:id`, and the `ext` itself is in the
        // spreadsheetml namespace the worksheet root declares as the default — so an unprefixed
        // `<id>` under it is a *different* element that a namespace-blind local-name match would
        // read as the key. Written the way a producer's own extension would arrive, which is the
        // only way this decoy occurs.
        WorksheetRunResult run = Run(ClassicTwin(
            ConditionalFormattingReader.ClassicTwinIdUri,
            "<id>{Z}</id>"));

        Rule(run).TwinId.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_x14_id_below_a_child_of_the_twin_ext_is_not_read_as_the_exts()
    {
        // The depth guard one level up from An_x14_id_below_a_dataBars_own_extLst_…: §1 puts the
        // key at `ext/x14:id`, so an `x14:id` under some other child of that same `ext` is that
        // child's, not the key. A walk that recursed instead of stepping one level would take it.
        WorksheetRunResult run = Run(ClassicTwin(
            ConditionalFormattingReader.ClassicTwinIdUri,
            "<x14:sparklineGroups><x14:id>{Z}</x14:id></x14:sparklineGroups>"));

        Rule(run).TwinId.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_twin_ext_is_found_among_the_other_exts_a_producer_writes_under_one_extLst()
    {
        // The shape ordinary producer output has: one `extLst` holding several `ext` children,
        // §1's among them rather than first. A_second_twin_ext_under_one_cfRule_… covers two
        // *lists*; this covers one list, which is where a reader that stopped at the first
        // unclaimed child — or that never resumed after skipping one — would lose the key.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $$"""<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula><extLst><ext uri="{05C60535-1F16-4fd2-B633-F4F36F0B64E0}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}"><x14:id>{DECOY}</x14:id></ext><ext uri="{{ConditionalFormattingReader.ClassicTwinIdUri}}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}"><x14:id>{REAL}</x14:id></ext><ext uri="{FC87AEE6-9EDD-4A0A-B7FB-166176984837}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}"><x14:id>{AFTER}</x14:id></ext></extLst></cfRule></conditionalFormatting>"""));

        Rule(run).TwinId.ShouldBe("{REAL}");
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_x14_id_reaches_TwinId_as_the_empty_string_the_rule_states()
    {
        // The other side of An_ext_holding_no_x14_id_leaves_TwinId_null_rather_than_empty: a rule
        // that *states* the element states a key, and §1 has this reader keep it "exactly as
        // written". Stated-and-empty is therefore "" where not-stated-at-all is null, and the two
        // stay distinguishable — which is what lets §1's match treat them differently if it must.
        // Neither can match an x14 twin that omits `@id`, because that side comes back null too.
        WorksheetRunResult run = Run(ClassicTwin(ConditionalFormattingReader.ClassicTwinIdUri, "<x14:id/>"));

        Rule(run).TwinId.ShouldBe(string.Empty);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_twin_ext_on_one_rule_does_not_reach_the_sibling_rules_of_its_block()
    {
        // §1 hangs the key on the `cfRule`, not the block, and every rule of a block shares that
        // block's `@sqref` — which is the whole reason the key has an id half. A slot held across
        // the block's rules, or filled from the rule the reader happened to be on, would give the
        // GUID to more than one and make §1's "several matches → W2514" fire on faithful markup.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $$"""<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula><extLst><ext uri="{{ConditionalFormattingReader.ClassicTwinIdUri}}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}"><x14:id>{Z}</x14:id></ext></extLst></cfRule><cfRule type="cellIs" priority="2" operator="equal"><formula>2</formula></cfRule></conditionalFormatting>"""));

        Blocks(run).ShouldHaveSingleItem().Rules.Select(static rule => rule.TwinId).ShouldBe(["{Z}", null]);
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]

    // §4: "text that parses as a bare numeric literal is that number and nothing is evaluated".
    // The number goes to Val and no text is kept, so the two members never both state a threshold.
    [InlineData("""<cfvo type="formula" val="42"/>""", 42.0, null)]

    // §4's other arm, and the one the text was dropped on before: "anything else is a formula".
    [InlineData("""<cfvo type="formula" val="A1+1"/>""", null, "A1+1")]

    // Verbatim, and that includes an operator character a reader might be tempted to strip: the
    // engine parses this text and any tokenising here is what FS-11 §1 reserves to detection.
    [InlineData("""<cfvo type="formula" val="=SUM($A$1:$A$9)"/>""", null, "=SUM($A$1:$A$9)")]

    // The one normalisation §2 licenses.
    [InlineData("""<cfvo type="formula" val="  A1+1  "/>""", null, "A1+1")]

    // An empty @val states no threshold in either member — a "" would be text the file never
    // wrote, and it is W2505's missing @val rather than a formula.
    [InlineData("""<cfvo type="formula" val=""/>""", null, null)]

    // Open 45's fallback, on the element whose own carrier is @val: it wins over the xm:f beside
    // it. §1's classic cfvo bullet names no child at all, so the xm:f is read past rather than
    // preferred — the mirror of An_x14_cfvos_own_carrier_is_its_xm_f.
    [InlineData("""<cfvo type="formula" val="42"><xm:f>SUM(A1:A2)</xm:f></cfvo>""", 42.0, null)]

    // The same, with nothing in @val to win with: the classic element still has no xm:f in its
    // schema, so it states no threshold and takes W2505 rather than borrowing the other carrier.
    [InlineData("""<cfvo type="formula"><xm:f>SUM(A1:A2)</xm:f></cfvo>""", null, null)]

    // Not a `formula` cfvo: a non-numeric @val on the other types is W2505's malformed threshold,
    // which §4 states in the same breath, and never an expression the file asked to have run.
    [InlineData("""<cfvo type="num" val="A1+1"/>""", null, null)]
    [InlineData("""<cfvo type="percentile" val="A1+1"/>""", null, null)]
    public void A_classic_cfvos_own_carrier_is_its_val(string cfvo, double? value, string? formula)
    {
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><cfRule type="colorScale" priority="1"><colorScale>{cfvo}<cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule></conditionalFormatting>"""));

        Cfvo first = Rule(run).ColorScale.ShouldNotBeNull().Cfvos[0];

        first.Val.ShouldBe(value);
        first.Formula.ShouldBe(formula);
    }

    [Fact]
    public void A_cfRule_extLst_stating_nothing_leaves_TwinId_null_and_the_rest_of_the_rule_read()
    {
        // A self-closing `extLst` is claimed like any other — it has no end tag to leave the
        // reader on, so a visitor that assumed one would resume the walk in the wrong place and
        // read the `dataBar` after it as something else. The bar is asserted for that reason, not
        // for its own sake.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $$"""<conditionalFormatting sqref="A1:A2"><cfRule type="dataBar" priority="1"><extLst/><dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="FF000000"/></dataBar></cfRule></conditionalFormatting>"""));

        CfRule rule = Rule(run);

        rule.TwinId.ShouldBeNull();
        rule.DataBar.ShouldNotBeNull().Max.Type.ShouldBe(CfvoType.Max);
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]

    // A decimal comma: the de-DE spelling of 1.5, which §5.1's production does not admit and an
    // ambient-culture parse would read as 15.
    [InlineData("1,5")]

    // Stated and empty.
    [InlineData("")]

    // Not a number at all.
    [InlineData("abc")]

    // Overflows the type: double.TryParse returns +infinity for it, which is not a threshold.
    [InlineData("1e999")]
    public void A_cfvo_val_outside_FS_04_5_1s_number_production_is_left_null(string value)
    {
        // The other half of A_formula_cfvo_resolves_only_when_its_val_is_a_bare_numeric_literal:
        // §4 splits a null Val by type, and for `num` it is W2505 ("missing/non-numeric @val where
        // required"). FS-04 raises it; this reader owes it a null rather than a 0 that would
        // resolve as a threshold the file never wrote.
        WorksheetRunResult run = Run(string.Create(
            CultureInfo.InvariantCulture,
            $"""<conditionalFormatting sqref="A1:A2"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="num" val="{value}"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule></conditionalFormatting>"""));

        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().ColorScale.ShouldNotBeNull()
            .Cfvos[0].ShouldBe(new Cfvo(CfvoType.Num, Val: null, Gte: true, Formula: null));
    }

    [Theory]
    [InlineData("-2.5", -2.5)]
    [InlineData("1E3", 1000d)]
    [InlineData("0.5", 0.5)]
    public void A_cfvo_val_is_read_invariantly_whatever_the_ambient_culture(string value, double expected)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)". Under de-DE a reader using
        // the ambient culture reads `-2.5` as −25 and `0.5` as 5 — a threshold off by an order of
        // magnitude, which no later stage can detect. Asserted here and not only on the fixture,
        // whose cfvo values are whole numbers that survive the wrong culture intact.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            WorksheetRunResult run = Run(string.Create(
                CultureInfo.InvariantCulture,
                $"""<conditionalFormatting sqref="A1:A2"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="num" val="{value}"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule></conditionalFormatting>"""));

            Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem().ColorScale.ShouldNotBeNull()
                .Cfvos[0].Val.ShouldBe(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]

    // The de-DE spelling of 1.5. Under that culture an ambient-culture parse reads it as a number,
    // so `value is not null` would be true and the text would be dropped — the threshold lands in
    // Val as 1.5, and the formula the file wrote reaches §4 as a silence.
    [InlineData("1,5", null, "1,5")]

    // The invariant spelling, whose answer must not move either: the same reader switched to the
    // ambient culture reads `1.5` under de-DE as a grouped 15 or as nothing at all, and a
    // threshold §4 resolves without an engine would arrive as one that needs one.
    [InlineData("1.5", 1.5, null)]
    public void Which_carrier_a_formula_cfvos_val_lands_in_does_not_move_with_the_ambient_culture(
        string value,
        double? expected,
        string? formula)
    {
        // A_cfvo_val_is_read_invariantly_whatever_the_ambient_culture pins the *number*; this pins
        // the branch RE-1177 added above it. §4 splits a `formula` cfvo on whether its text "parses
        // as a bare numeric literal", so the culture decides which of the two members carries the
        // threshold at all — a wrong-culture read moves it from Formula to Val (or back) rather
        // than merely scaling it, and neither member's own test would see that.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            WorksheetRunResult run = Run(string.Create(
                CultureInfo.InvariantCulture,
                $"""<conditionalFormatting sqref="A1:A2"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="formula" val="{value}"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule></conditionalFormatting>"""));

            Rule(run).ColorScale.ShouldNotBeNull().Cfvos[0]
                .ShouldBe(new Cfvo(CfvoType.Formula, expected, Gte: true, formula));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_classic_thresholds_XML_escapes_reach_Cfvo_Formula_decoded()
    {
        // `<` cannot appear literally in an attribute value, so every comparison a threshold
        // formula states is escaped in the file — which makes this the ordinary spelling and not an
        // edge case. §2 keeps the text "trimmed of surrounding whitespace and otherwise
        // unnormalised", and a reader that handed on the source characters would give §4's engine
        // `A1&lt;5` to parse.
        WorksheetRunResult run = Run(
            """<conditionalFormatting sqref="A1:A2"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="formula" val="IF(A1&lt;5,&quot;a&quot;,B1&amp;C1)"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule></conditionalFormatting>""");

        Rule(run).ColorScale.ShouldNotBeNull().Cfvos[0].Formula.ShouldBe("""IF(A1<5,"a",B1&C1)""");
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]

    // The same escapes one level down, where the carrier is an element's text rather than an
    // attribute's value.
    [InlineData("""<xm:f>IF(A1&lt;5,B1&amp;C1,"")</xm:f>""")]

    // CDATA, which is the other spelling a producer may write the same characters in. XmlText
    // concatenates text, CDATA and significant whitespace, so both arrive at Formula identically —
    // asserted because a reader taking only the first Text node would return "IF(A1" here.
    [InlineData("""<xm:f><![CDATA[IF(A1<5,B1&C1,"")]]></xm:f>""")]

    // And mixed, which is what an editor that escaped one operator and wrapped another produces.
    [InlineData("""<xm:f>IF(A1&lt;5,<![CDATA[B1&C1]]>,"")</xm:f>""")]
    public void An_x14_thresholds_formula_is_concatenated_and_decoded_whichever_spelling_it_takes(
        string moniker)
    {
        WorksheetRunResult run = Run(Ext(
            ConditionalFormattingReader.X14ConditionalFormattingUri,
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""<x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar><x14:cfvo type="formula">{{moniker}}</x14:cfvo><x14:cfvo type="autoMax"/></x14:dataBar></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings>""")));

        Extensions(run).ShouldHaveSingleItem().DataBar.ShouldNotBeNull().Cfvos[0]
            .Formula.ShouldBe("""IF(A1<5,B1&C1,"")""");
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void One_workbook_hands_on_every_formula_text_RE_1177_put_on_the_model()
    {
        // The four carriers together, in one file, through the real front — because each of them
        // is read by a different method and three of them were already there, so the only way to
        // state "the model carries every formula the engine will be asked to evaluate" is to ask
        // one workbook for all four. The defined name is the fifth fact and the one that is a
        // *silence*: FS-01 §4.6 scopes W1023 to the two print built-ins, so an ordinary name whose
        // text is a function call is recorded and not complained about.
        WorksheetRunResult run = WorksheetRun.Build(Package(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="today">TODAY()</definedName></definedNames>""",
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""<sheetData/><conditionalFormatting sqref="A1:A9"><cfRule type="colorScale" priority="1"><colorScale><cfvo type="formula" val="A1+1"/><cfvo type="max"/><color rgb="FF000000"/><color rgb="FFFFFFFF"/></colorScale></cfRule><cfRule type="expression" priority="2"><formula>NOT(ISERROR(A1))</formula></cfRule><cfRule type="cellIs" priority="3" operator="greaterThan"><formula>SUM($A$1:$A$9)</formula></cfRule></conditionalFormatting><extLst><ext uri="{{ConditionalFormattingReader.X14ConditionalFormattingUri}}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}" xmlns:xm="{{OoxmlNamespaces.ExcelMonikers}}"><x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar><x14:cfvo type="formula"><xm:f>MAX($B$1:$B$9)*0.8</xm:f></x14:cfvo><x14:cfvo type="autoMax"/></x14:dataBar></x14:cfRule><xm:sqref>B1:B9</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings></ext></extLst>""")));

        IReadOnlyList<CfRule> rules = Blocks(run).ShouldHaveSingleItem().Rules;

        // The classic `formula` cfvo, whose @val is not a bare numeric literal: typed as a formula
        // and carried as text, where before RE-1177 it was typed and then dropped.
        rules[0].ColorScale.ShouldNotBeNull().Cfvos[0]
            .ShouldBe(new Cfvo(CfvoType.Formula, Val: null, Gte: true, Formula: "A1+1"));

        // The `expression` rule's condition and a `cellIs` operand that is not one of §5.1's four
        // literal productions — both already kept, and both asserted here so the sentence this
        // workbook stands for is about the model and not about one member of it.
        rules[1].Operands.ShouldHaveSingleItem()
            .ShouldBe(new CfOperand(
                CfOperandKind.Expression,
                null,
                "NOT(ISERROR(A1))",
                null,
                null,
                false,
                false));
        rules[2].Operands.ShouldHaveSingleItem()
            .ShouldBe(new CfOperand(
                CfOperandKind.Expression,
                null,
                "SUM($A$1:$A$9)",
                null,
                null,
                false,
                false));

        // The x14 carrier, and the flag that used to stand in for it: this twin holds nothing off
        // §1's read list now, so it reaches the twin-merge as content rather than as a refusal.
        CfRuleExtension twin = Extensions(run).ShouldHaveSingleItem();

        twin.UnreadContent.ShouldBe(CfUnreadX14Content.None);
        twin.DataBar.ShouldNotBeNull().Cfvos[0]
            .ShouldBe(new Cfvo(CfvoType.Formula, Val: null, Gte: true, Formula: "MAX($B$1:$B$9)*0.8"));

        // The name is recorded with its text, and §4.6's warning does not fire for it.
        DefinedName name = run.Workbook.ShouldNotBeNull().DefinedNames.ShouldHaveSingleItem();

        name.Name.ShouldBe("today");
        name.Text.ShouldBe("TODAY()");
        name.IsReferenceUnion.ShouldBeFalse();
        run.Has(ParseWarnings.DefinedNameNotReferenceUnion).ShouldBeFalse();

        // Nothing here is a deviation at the parse: every one of the five is carried whole, and a
        // front that reported one would be reporting a loss it did not take.
        run.Warnings.ShouldBeEmpty();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    private static WorksheetRunResult Run(string worksheetBody) =>
        WorksheetRun.Build(TestPackage.WithWorksheetBody(worksheetBody));

    /// <summary>
    /// The ordinary package with <em>both</em> halves stated — <c>workbook.xml</c>'s children for
    /// the <c>definedNames</c> and the worksheet's for the markup under test.
    /// </summary>
    /// <param name="workbookBody">The <c>workbook</c> element's children.</param>
    /// <param name="worksheetBody">The <c>worksheet</c> element's children.</param>
    /// <remarks>
    /// <see cref="TestPackage.WithWorksheetBody"/> writes a fixed workbook part and
    /// <see cref="TestPackage.WithWorkbookBody"/> implies no worksheet, and one test here needs a
    /// defined name and a sheet's conditional formatting in one file.
    /// </remarks>
    private static byte[] Package(string workbookBody, string worksheetBody) => TestPackage.Of(
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        (
            "xl/workbook.xml",
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">{workbookBody}</workbook>""")),
        ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
        (
            "xl/worksheets/sheet1.xml",
            string.Create(
                CultureInfo.InvariantCulture,
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">{worksheetBody}</worksheet>""")));

    private static IReadOnlyList<CfBlock> Blocks(WorksheetRunResult run) => run.Only.Sheet.ConditionalFormatting;

    private static CfRule Rule(WorksheetRunResult run) =>
        Blocks(run).ShouldHaveSingleItem().Rules.ShouldHaveSingleItem();

    private static IReadOnlyList<CfRuleExtension> Extensions(WorksheetRunResult run) =>
        run.Only.Sheet.ConditionalFormattingExtensions;

    /// <summary>
    /// One block holding one <c>cellIs</c> rule whose own <c>extLst</c> carries a single
    /// <c>ext</c> — the placement FS-04 §1 puts the classic half of its twin key in.
    /// </summary>
    /// <param name="uri">The <c>ext/@uri</c>.</param>
    /// <param name="content">The <c>ext</c>'s children.</param>
    /// <param name="tail">
    /// Optional further children of the <c>cfRule</c>, after that <c>extLst</c>.
    /// </param>
    /// <remarks>
    /// The x14 namespace is declared on the <c>ext</c> itself, because the worksheet root
    /// <see cref="TestPackage.WithWorksheetBody"/> writes declares none — the same reason
    /// <see cref="Ext"/> declares its two there.
    /// </remarks>
    private static string ClassicTwin(string uri, string content, string tail = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"""<conditionalFormatting sqref="A1:A2"><cfRule type="cellIs" priority="1" operator="equal"><formula>1</formula><extLst><ext uri="{uri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}">{content}</ext></extLst>{tail}</cfRule></conditionalFormatting>""");

    /// <summary>
    /// A sheet-level <c>extLst</c> holding one <c>ext</c>. The two extension namespaces are
    /// declared on the <c>ext</c> itself, because the worksheet root
    /// <see cref="TestPackage.WithWorksheetBody"/> writes declares neither.
    /// </summary>
    private static string Ext(string uri, string content) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<sheetData/><extLst><ext uri="{uri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}">{content}</ext></extLst>""");
}
