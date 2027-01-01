using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/cf-blocks-parse</c> — FS-04 §1's source model mapped into §2's records
/// through the FS-01 §3 seam, asserted against the committed bytes.
/// </summary>
public sealed class CfBlocksFixtureTests
{
    private static readonly CellRange A1B10 = Range(1, 1, 10, 2);
    private static readonly CellRange D2D20 = Range(2, 4, 20, 4);
    private static readonly CellRange C1C10 = Range(1, 3, 10, 3);
    private static readonly CellRange F1F18 = Range(1, 6, 18, 6);
    private static readonly CellRange H1H5 = Range(1, 8, 5, 8);
    private static readonly CellRange E1E5 = Range(1, 5, 5, 5);

    [Fact]
    public void The_blocks_come_back_in_document_order_with_their_sqref_ranges()
    {
        // FS-04 §1: "@sqref is a space-separated list of A1 ranges". Block 1 states two, so the
        // list is order-bearing, and the four blocks themselves are what §3 step 1 collects
        // "from all conditionalFormatting blocks of the sheet" in document order.
        Blocks().Select(static block => block.Ranges).ShouldBe([
            new[] { A1B10, D2D20 },
            [C1C10],
            [F1F18],
            [H1H5],
        ]);
    }

    [Fact]
    public void No_block_declares_itself_a_pivot_table_conditional_format()
    {
        // @pivot is carried for FS-04 §Scope's detection and its W2513, which this reader never
        // raises. Every block here is an ordinary one, so the flag must be false everywhere —
        // a reader defaulting it the other way would make the CF module report every file.
        Blocks().ShouldAllBe(static block => !block.Pivot);
    }

    [Fact]
    public void The_rules_keep_document_order_and_are_not_sorted_by_priority()
    {
        // §3 step 2's ascending sort is the CF module's, and the fixture's first block states its
        // priorities out of order on purpose. A reader that sorted here would come back
        // 1, 2, 3, 4, 5, 6, 7, 9 and look tidy while destroying the tie-break §1 defines
        // ("duplicates broken by document order").
        Block(0).Rules.Select(static rule => rule.Priority).ShouldBe([3, 1, 5, 2, 8, 11, 12, 6, 7, 4, 9]);
    }

    [Fact]
    public void Every_rule_carries_its_blocks_range_union()
    {
        // §2: "IReadOnlyList<CellRange> Ranges // union of sqref, document order". §3 attaches it
        // per rule, because a rule leaves its block behind once the sheet's rules are one list.
        Block(0).Rules.ShouldAllBe(rule => rule.Ranges.Count == 2);
        Block(0).Rules.SelectMany(static rule => rule.Ranges).Distinct().ShouldBe([A1B10, D2D20]);
    }

    [Fact]
    public void A_cellIs_rule_records_every_attribute_it_states_and_defaults_the_rest()
    {
        // The whole record in one assertion, so an attribute read into a neighbouring slot cannot
        // hide behind a null. @stopIfTrue is stated 1 here and @aboveAverage is absent — which
        // §1 defaults to 1, the one flag whose default is not false.
        CfRule rule = Block(0).Rules[0];

        rule.ShouldBe(new CfRule(
            Priority: 3,
            Type: CfRuleType.CellIs,
            StopIfTrue: true,
            DxfId: 0,
            Ranges: rule.Ranges,
            Operator: CfOperator.Between,
            Text: null,
            TimePeriod: null,
            Rank: null,
            Percent: false,
            Bottom: false,
            AboveAverage: true,
            EqualAverage: false,
            StdDev: null,
            Operands: rule.Operands,
            ColorScale: null,
            DataBar: null,
            IconSet: null,
            TwinId: null));

        rule.Operands.ShouldBe([
            new CfOperand(CfOperandKind.Number, -2.5, null, null, null, false, false),
            new CfOperand(CfOperandKind.Number, 1000, null, null, null, false, false),
        ]);
    }

    [Fact]
    public void The_operand_grammar_classifies_every_shape_FS_04_5_1_admits()
    {
        // §5.1's four productions plus the two the record cannot hold. Written as one flattened
        // list so a misclassification reads as a diff rather than as six separate near-misses.
        Block(0).Rules.Where(static rule => rule.Type == CfRuleType.CellIs)
            .SelectMany(static rule => rule.Operands)
            .Select(Describe)
            .ShouldBe([
                "Number=-2.5",
                "Number=1000",

                // `""` unescapes to one quote inside the literal.
                "Text=quoted \"text\"",

                // §5.1 spells the production `'TRUE' | 'FALSE'` and calls it case-insensitive;
                // the fixture writes one of each case.
                "Boolean=True",
                "Boolean=False",

                // The four `$` spellings of one address, in the order the fixture writes them.
                // FS-01 §4.2 keeps the markers on this reference and only on this reference:
                // §5.1 shifts the parts that carry none, so discarding them — which §4.2 said to
                // do before it was amended — would collapse all four of these rows into one.
                "Reference=R7C2 col$=True row$=True",
                "Reference=R7C2 col$=False row$=False",
                "Reference=R7C2 col$=True row$=False",
                "Reference=R7C2 col$=False row$=True",

                // Not a literal and not a single cell reference: M4 recalc territory, kept
                // verbatim for the W2501 FS-04 raises.
                "Expression=SUM(A1:A2)",

                // A sheet-qualified cell reference. §5.1 puts one out of scope at M1 and refuses
                // the whole rule (FS-04 Open 10 (b), resolved), so it arrives verbatim rather than
                // retargeted at this sheet's A1 by dropping the name.
                "Expression='CF'!$A$1",
            ]);
    }

    [Fact]
    public void A_colorScale_keeps_its_cfvos_and_resolved_colours_in_document_order()
    {
        // §1: "colorScale (2-3 cfvo + equal count color)"; §5.8 reads both positionally, so the
        // order is the meaning. The three colours reach three different rungs of FS-01 §6.7's
        // ladder — @rgb, @theme (accent1 through §6.7.2's swap table) and @indexed (§6.7.1's
        // palette) — which is what proves the resolver is wired and not bypassed.
        ColorScaleSpec scale = Rule(0, CfRuleType.ColorScale).ColorScale.ShouldNotBeNull();

        scale.Cfvos.ShouldBe([
            new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null),
            new Cfvo(CfvoType.Percentile, Val: 50, Gte: true, Formula: null),
            new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null),
        ]);
        scale.Colors.ShouldBe([
            Rgba.FromRgb(0xF8696Bu),
            Rgba.FromRgb(uint.Parse(ParseFixtures.CfThemeAccent1, NumberStyles.HexNumber, CultureInfo.InvariantCulture)),

            // §6.7.1's palette index 3.
            Rgba.FromRgb(0x00FF00u),
        ]);
    }

    [Fact]
    public void Every_resolved_colour_is_opaque()
    {
        // §6.7: "alpha forced FF — the @rgb alpha nibble pair is ignored". The data bar's fill is
        // written `00638EC6`, so a reader that carried the file's alpha through would produce an
        // invisible bar and every assertion about its colour would still pass on the RGB bytes.
        Colors().ShouldNotBeEmpty();
        Colors().ShouldAllBe(color => color.IsOpaque);
    }

    [Fact]
    public void A_classic_dataBar_keeps_the_lengths_and_showValue_FS_04_1_defaults()
    {
        // §1: "@minLength default 10, @maxLength default 90, @showValue default 1". The fixture's
        // dataBar states none of them, and its x14 twin states minLength="0" — so this is the
        // assertion the twin-merge could destroy, and the reason the merge is FS-04's.
        DataBarSpec bar = Rule(1, CfRuleType.DataBar).DataBar.ShouldNotBeNull();

        bar.MinLength.ShouldBe(10);
        bar.MaxLength.ShouldBe(90);
        bar.ShowValue.ShouldBeTrue();
        bar.Min.ShouldBe(new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null));
        bar.Max.ShouldBe(new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null));
        bar.Fill.ShouldBe(Rgba.FromRgb(0x638EC6u));
    }

    [Fact]
    public void A_classic_dataBar_takes_the_classic_defaults_for_the_members_with_no_classic_source()
    {
        // FS-04 §1's *classic* default column — the five members §1 otherwise defaults only on the
        // x14 element, measured on the oracle rig (Open 9, resolved). Two of them are NOT the x14
        // default: `automatic` and `false` would draw an axis line and paint negative bars
        // sRGB(255,0,0), and Excel paints plain leading-edge bars in the positive colour.
        DataBarSpec bar = Rule(1, CfRuleType.DataBar).DataBar.ShouldNotBeNull();

        bar.Gradient.ShouldBeTrue();
        bar.Border.ShouldBeFalse();
        bar.Direction.ShouldBe(DataBarDirection.Context);
        bar.AxisPosition.ShouldBe(DataBarAxisPosition.None);
        bar.NegativeSameAsPositive.ShouldBeTrue();

        // Open 9's probe did not measure this one — §5.9's negative outline came after it (Open
        // 10), so it stays on the x14 reading. It is the one member of the class whose x14
        // default is 1, so a fallback of `default(bool)` would look like every other flag §1
        // defaults to 0 and be wrong (§1's twin-merge bullet).
        bar.NegativeBorderSameAsPositive.ShouldBeTrue();

        bar.BorderColor.ShouldBeNull();
        bar.NegativeFill.ShouldBeNull();
        bar.NegativeBorderColor.ShouldBeNull();
        bar.AxisColor.ShouldBeNull();
    }

    [Fact]
    public void An_iconSet_records_its_set_name_its_flags_and_every_cfvo()
    {
        // §1: "@iconSet default 3TrafficLights1, @showValue 1, @reverse 0, @percent ignored —
        // cfvo types are authoritative". The fixture states all four; @percent="1" must reach
        // nothing, and IconSetSpec has no member for it to reach.
        IconSetSpec icons = Rule(0, CfRuleType.IconSet).IconSet.ShouldNotBeNull();

        // Member by member rather than against one `new IconSetSpec(...)`, because a record's
        // generated Equals compares its IReadOnlyList member by reference — and all four members
        // are here, so nothing hides behind the split.
        icons.SetName.ShouldBe("3Arrows");
        icons.ShowValue.ShouldBeFalse();
        icons.Reverse.ShouldBeTrue();
        icons.Cfvos.ShouldBe([
            new Cfvo(CfvoType.Percent, Val: 0, Gte: true, Formula: null),

            // @gte stated 0 — the one flag §1 defaults to 1 on a cfvo.
            new Cfvo(CfvoType.Percent, Val: 33, Gte: false, Formula: null),
            new Cfvo(CfvoType.Percent, Val: 67, Gte: true, Formula: null),
        ]);
    }

    [Fact]
    public void All_eighteen_ST_CfType_values_round_trip_the_enum()
    {
        // §1 names "all 18 values listed in §5", and the third block writes one minimal rule per
        // value. Compared against Enum.GetValues rather than a hand-written list, so an enum
        // member added or reordered later cannot leave a type unreachable from the markup.
        Block(2).Rules.Select(static rule => rule.Type).ShouldBe(Enum.GetValues<CfRuleType>());
        ParseFixtures.CfRuleTypeNames.Count.ShouldBe(18);
    }

    [Fact]
    public void A_rule_stating_no_optional_attribute_takes_FS_04_1s_defaults()
    {
        // The mirror of the "every attribute stated" case: the third block's rules carry nothing
        // but @type and @priority — bar the cellIs rule's measured @operator, which desktop Excel
        // refuses the package without (the unpublished oracle-probe record cf-blocks-parse-refusal
        // §4.3) — so this is §1's default column on its own. It reads the aboveAverage rule, which
        // is still attribute-free, so the exception costs it nothing; stripping @operator back off
        // to "restore consistency" would red
        // ExcelVerdictFixturePackageTests.The_cf_blocks_minimal_cellIs_rule_still_states_an_operator.
        CfRule rule = Block(2).Rules.Single(static rule => rule.Type == CfRuleType.AboveAverage);

        rule.ShouldBe(new CfRule(
            Priority: 113,
            Type: CfRuleType.AboveAverage,
            StopIfTrue: false,
            DxfId: null,
            Ranges: rule.Ranges,
            Operator: null,
            Text: null,
            TimePeriod: null,
            Rank: null,
            Percent: false,
            Bottom: false,
            AboveAverage: true,
            EqualAverage: false,
            StdDev: null,
            Operands: rule.Operands,
            ColorScale: null,
            DataBar: null,
            IconSet: null,
            TwinId: null));

        rule.Operands.ShouldBeEmpty();
    }

    [Fact]
    public void The_attributes_the_other_blocks_leave_defaulted_come_back_as_written()
    {
        // Same six defaults, stated the other way round, so a reader that hard-coded them instead
        // of reading them fails here rather than passing both cases.
        CfRule average = Block(3).Rules[0];
        CfRule top10 = Block(3).Rules[1];

        average.AboveAverage.ShouldBeFalse();
        average.EqualAverage.ShouldBeTrue();
        average.StdDev.ShouldBe(2);

        top10.Rank.ShouldBe(10);
        top10.Percent.ShouldBeTrue();
        top10.Bottom.ShouldBeTrue();

        Block(3).Rules[2].Text.ShouldBe("abc");
        Block(3).Rules[3].TimePeriod.ShouldBe(TimePeriod.LastWeek);
    }

    [Fact]
    public void A_formula_cfvo_resolves_only_when_its_val_is_a_bare_numeric_literal()
    {
        // §4: "text that parses as a bare numeric literal is that number and nothing is evaluated.
        // Anything else is a formula: §2's Cfvo.Formula carries it". Both cfvos are
        // type="formula"; only one has a number, and the other's text is kept rather than dropped
        // — the null Val is still what FS-04 keys its refusal on, but the text the engine will
        // need now reaches the model beside it. Neither is coerced into the other.
        ColorScaleSpec scale = Block(3).Rules[4].ColorScale.ShouldNotBeNull();

        scale.Cfvos.ShouldBe([
            new Cfvo(CfvoType.Formula, Val: 42, Gte: true, Formula: null),
            new Cfvo(CfvoType.Formula, Val: null, Gte: true, Formula: "A1+1"),
        ]);
    }

    [Fact]
    public void The_x14_twins_come_back_unmerged_with_their_GUID_and_sqref_intact()
    {
        // §1's twin key is "@id (GUID) and xm:sqref", and the sqref is a *sibling* of the rule in
        // document order — so a reader that expected it first, or that built the entry before
        // reading it, comes back with empty ranges.
        Extensions().Select(static entry => (entry.Id, entry.Type)).ShouldBe([
            (ParseFixtures.CfDataBarTwinId, CfRuleType.DataBar),
            (ParseFixtures.CfIconSetTwinId, CfRuleType.IconSet),
        ]);
        Extensions().Select(static entry => entry.Ranges).ShouldBe([new[] { C1C10 }, [E1E5]]);
    }

    [Fact]
    public void The_x14_dataBar_carries_every_attribute_and_colour_FS_04_1_lists()
    {
        // The x14 read list in one assertion. @maxLength is absent and stays null: §1 gives the
        // x14 attribute a default of 100, and materialising it here would make an absent
        // attribute indistinguishable from an explicit one — after which §1's own override rule
        // would replace the classic 90 with a number the file never wrote. The same reading now
        // covers the five per-element flags, which is why they arrive as nullables carrying the
        // values this element states rather than as the x14 default column.
        CfDataBarExtension bar = Extensions()[0].DataBar.ShouldNotBeNull();

        bar.ShouldBe(new CfDataBarExtension(
            MinLength: 0,
            MaxLength: null,
            Border: true,
            Gradient: false,
            Direction: DataBarDirection.RightToLeft,
            AxisPosition: DataBarAxisPosition.Middle,
            NegativeBarColorSameAsPositive: true,
            NegativeBarBorderColorSameAsPositive: false,
            BorderColor: Rgba.FromRgb(0x638EC6u),
            NegativeFillColor: Rgba.FromRgb(0xFF0000u),

            // Absent, so null rather than a colour standing in for one.
            NegativeBorderColor: null,
            AxisColor: Rgba.FromRgb(
                uint.Parse(ParseFixtures.CfThemeDark1, NumberStyles.HexNumber, CultureInfo.InvariantCulture)),
            Cfvos: bar.Cfvos));

        // The two types the x14 extension adds (§1, §4).
        bar.Cfvos.ShouldBe([
            new Cfvo(CfvoType.AutoMin, Val: null, Gte: true, Formula: null),
            new Cfvo(CfvoType.AutoMax, Val: null, Gte: true, Formula: null),
        ]);
    }

    [Fact]
    public void The_x14_lengths_never_reach_the_classic_dataBar()
    {
        // The one assertion the whole unmerged-carrier design exists for. The twin states
        // minLength="0" and omits @maxLength; the classic element states neither. If the merge
        // happened at parse, the classic 10/90/1 would be 0/100 and nothing downstream could tell
        // that the file had ever said otherwise — §1's override is FS-04's to apply, with both
        // sides still in hand.
        DataBarSpec classic = Rule(1, CfRuleType.DataBar).DataBar.ShouldNotBeNull();
        CfDataBarExtension twin = Extensions()[0].DataBar.ShouldNotBeNull();

        (classic.MinLength, classic.MaxLength, classic.ShowValue).ShouldBe((10, 90, true));
        (twin.MinLength, twin.MaxLength).ShouldBe((0, null));
    }

    [Fact]
    public void An_icon_set_of_the_newer_part_is_read_as_the_file_states_it()
    {
        // §1: twin 2 is an x14:iconSet with one threshold in an xm:f and one x14:cfIcon, in a rule that
        // states no priority. The set does not say it is a custom one, so its icons do not count.
        CfRuleExtension icons = Extensions()[1];

        icons.Priority.ShouldBeNull();
        icons.UnreadContent.ShouldBe(CfUnreadX14Content.None);
        icons.DataBar.ShouldBeNull();
        IconSetSpec set = icons.IconSet.ShouldNotBeNull();
        (set.SetName, set.Newer, set.ShowValue, set.Reverse).ShouldBe(("3Triangles", true, true, false));
        set.Cfvos.ShouldHaveSingleItem().Val.ShouldBe(0d);
        set.CustomIcons.ShouldBeNull();
        Extensions()[0].IconSet.ShouldBeNull();
    }

    [Fact]
    public void An_ext_the_CF_module_does_not_own_yields_no_carrier_entry()
    {
        // Two decoys, both of which a uri-blind reader would claim: a sparkline `ext` beside the
        // CF one on the sheet, and the `extLst` inside the classic dataBar rule where a producer
        // keeps the classic side's twin GUID. Neither yields a *carrier* entry, which is what this
        // pins — exactly the two x14 CF rules arrive. The classic-side GUID is read, but it is
        // read onto its own rule's TwinId (the test below), not into this list.
        Extensions().Count.ShouldBe(2);
    }

    [Fact]
    public void The_classic_rule_keeps_its_half_of_FS_04_1s_twin_key_on_TwinId()
    {
        // §1's read list: cfRule/extLst/ext[@uri="{B025F937-…}"]/x14:id, held by §2's
        // CfRule.TwinId. One rule in the fixture states one, and a second rule carrying the same
        // GUID would make it select two — §1's W2514, which is FS-04's to raise, not this
        // reader's. So the assertion is over every rule of the sheet, not just the one.
        Rules().Where(static rule => rule.TwinId is not null)
            .Select(static rule => (rule.Type, rule.TwinId))
            .ShouldBe([(CfRuleType.DataBar, ParseFixtures.CfDataBarTwinId)]);

        // The relation the key needs, in one assertion: the same GUID on both sides, compared the
        // way §1 says to compare it — "ASCII case-insensitive, a GUID's hex digits are
        // case-insensitive (RFC 4122 §3)".
        Rule(1, CfRuleType.DataBar).TwinId.ShouldBe(Extensions()[0].Id, StringCompareShould.IgnoreCase);

        // And the range half agrees on the same pair, which is what makes this twin the matchable
        // one: both halves select block 2 and nothing else.
        Extensions()[0].Ranges.ShouldBe([C1C10]);
        Block(1).Ranges.ShouldBe([C1C10]);
    }

    [Fact]
    public void A_rule_stating_no_twin_ext_carries_no_TwinId()
    {
        // The other direction, over every other rule of the sheet: §1 makes the member "null
        // when the rule states no such ext", and a reader that hung the GUID on the block, or on
        // the rule it happened to be reading when the ext arrived, would fill more than one slot.
        Rules().Count(static rule => rule.TwinId is null).ShouldBe(Rules().Count - 1);
    }

    [Fact]
    public void The_second_x14_twin_misses_on_both_halves_of_the_key()
    {
        // The shape §1's unmatchable-twin case — its W2514 — is read against, and the second
        // fixture fact Open 10 (c)'s resolution rests on. Both halves have to miss for the twin
        // to be unmatchable rather than merely mis-keyed, and neither miss is asserted anywhere
        // else in this class.
        CfRuleExtension twin = Extensions()[1];

        twin.Id.ShouldBe(ParseFixtures.CfIconSetTwinId);
        twin.Ranges.ShouldBe([E1E5]);

        // The id half: no classic rule in the sheet keeps this GUID under its own ext. Compared
        // case-insensitively, so a fixture that later re-cased either side still misses here for
        // the reason §1 gives rather than for a spelling.
        Rules().ShouldNotContain(
            rule => string.Equals(rule.TwinId, twin.Id, StringComparison.OrdinalIgnoreCase));

        // The range half, as the cell set §1 compares: no classic block's sqref reaches E1:E5 at
        // all, so the twin is unmatchable however the two sides are spelt. Asserted as overlap
        // rather than range equality — a block on E1:E10 would cover these cells while comparing
        // unequal, and would quietly make this fixture's twin matchable again.
        Blocks().SelectMany(static block => block.Ranges).ShouldNotContain(range => Overlaps(range, E1E5));
    }

    [Fact]
    public void A_faithful_CF_parse_reports_only_the_two_rules_that_say_nothing_of_themselves()
    {
        // "Faithful model building is not a deviation": every rule in this fixture is
        // representable, so the read owes the report no warning. Of the eighteen bare types two ask
        // for something that only their missing element could say: a data bar and an icon set
        // (FS-04 §5.9, §5.10).
        WorksheetRunResult run = Run();

        run.Warnings.ShouldBeEmpty();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Skipped).ShouldBeFalse();
        run.HasFeature(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported).ShouldBeFalse();
        run.Features
            .Where(static entry => entry.Id.StartsWith("F-CF-", StringComparison.Ordinal))
            .Select(static entry => (entry.Id, entry.Status, entry.Count))
            .ShouldBe(
                [
                    (Features.F_CF_DataBar, FeatureStatus.Unsupported, 1),
                    (Features.F_CF_IconSet, FeatureStatus.Unsupported, 1),
                ],
                ignoreOrder: true);
    }

    [Fact]
    public void The_feature_registry_lists_this_fixture_under_F_PARSE_worksheet()
    {
        // CF blocks are worksheet content parsed by this front, so the fixture is registered
        // under the front's own feature rather than under one of FS-04's — those are the
        // evaluation module's to claim. gen-features' REG006 catches a directory no entry lists;
        // nothing checks *which* entry claims it.
        string[] registry = File.ReadAllLines(Path.Combine(RepoPaths.Root, "spec", "features.yaml"));
        string entry = Array.Find(
                registry,
                static line => line.Contains(Features.F_PARSE_Worksheet + ",", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("spec/features.yaml has no F-PARSE-worksheet entry.");

        entry.ShouldContain(ParseFixtures.ConditionalFormattingBlocks);
        Directory.Exists(RepoPaths.Fixture(ParseFixtures.ConditionalFormattingBlocks)).ShouldBeTrue();
    }

    [Fact]
    public void Reading_the_fixture_twice_yields_deep_equal_models_and_identical_reports()
    {
        // FS-01 §7: "parsing is a pure function of input bytes + options". Compared through a
        // flattened description, because a record's generated Equals compares its
        // IReadOnlyList members by reference.
        WorksheetRunResult first = Run();
        WorksheetRunResult second = Run();

        Describe(second.Only.Sheet).ShouldBe(Describe(first.Only.Sheet));
        CompatibilityReportSerializer.ToJson(second.Report)
            .ShouldBe(CompatibilityReportSerializer.ToJson(first.Report));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Reading_the_fixture_under_any_current_culture_changes_nothing(string culture)
    {
        // §7: "no locale reads (invariant culture everywhere)". This fixture leans on it harder
        // than most: `-2.5` and `1E3` are operands, `val="50"` and `val="33"` are cfvo
        // thresholds, and under de-DE a reader using the ambient culture reads `-2.5` as −25.
        // tr-TR's dotless i changes how `dataBar` or `iconSet` compares under a culture-sensitive
        // Equals, and ar-SA can select Arabic-Indic digits.
        string invariant = Describe(Run().Only.Sheet);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Describe(Run().Only.Sheet).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static CellRange Range(int fromRow, int fromColumn, int toRow, int toColumn) =>
        new(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn));

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.ConditionalFormattingBlocks));

    private static IReadOnlyList<CfBlock> Blocks() => Run().Only.Sheet.ConditionalFormatting;

    private static IReadOnlyList<CfRuleExtension> Extensions() =>
        Run().Only.Sheet.ConditionalFormattingExtensions;

    private static CfBlock Block(int index) => Blocks()[index];

    private static CfRule Rule(int block, CfRuleType type) => Block(block).Rules.Single(rule => rule.Type == type);

    /// <summary>Every rule of the sheet, block by block in document order — §3 step 1's list.</summary>
    private static List<CfRule> Rules() => Blocks().SelectMany(static block => block.Rules).ToList();

    /// <summary>Whether two ranges share a cell — §1 compares the twin key's range half as a set.</summary>
    private static bool Overlaps(CellRange range, CellRange other) =>
        range.From.Row1 <= other.To.Row1
        && other.From.Row1 <= range.To.Row1
        && range.From.Col1 <= other.To.Col1
        && other.From.Col1 <= range.To.Col1;

    /// <summary>Every colour the fixture's CF markup resolves, classic and x14 alike.</summary>
    private static List<Rgba> Colors()
    {
        Sheet sheet = Run().Only.Sheet;
        List<Rgba> colors = [];
        foreach (CfRule rule in sheet.ConditionalFormatting.SelectMany(static block => block.Rules))
        {
            colors.AddRange(rule.ColorScale?.Colors ?? []);
            if (rule.DataBar is DataBarSpec bar)
            {
                colors.Add(bar.Fill);
            }
        }

        foreach (CfDataBarExtension bar in sheet.ConditionalFormattingExtensions
            .Select(static entry => entry.DataBar)
            .OfType<CfDataBarExtension>())
        {
            colors.AddRange(new[] { bar.BorderColor, bar.NegativeFillColor, bar.NegativeBorderColor, bar.AxisColor }
                .OfType<Rgba>());
        }

        return colors;
    }

    /// <summary>One operand as <c>Kind=payload</c>, so a misclassification reads as a diff.</summary>
    private static string Describe(CfOperand operand) => operand.Kind switch
    {
        CfOperandKind.Number => "Number=" + operand.Number?.ToString("R", CultureInfo.InvariantCulture),
        CfOperandKind.Text => "Text=" + operand.Str,
        CfOperandKind.Boolean => "Boolean=" + operand.Bool,
        CfOperandKind.Reference => string.Create(
            CultureInfo.InvariantCulture,

            // The two markers ride in the description because FS-04 §5.1 shifts the parts without
            // one, so a Reference that lost them would read here exactly like one that kept them.
            $"Reference=R{operand.Ref?.Row1}C{operand.Ref?.Col1} col$={operand.ColAbsolute} row$={operand.RowAbsolute}"),
        _ => "Expression=" + operand.Str,
    };

    /// <summary>
    /// The sheet's whole conditional-formatting model flattened to text, for the determinism and
    /// culture assertions — which have to reach inside the records' list members, and must not
    /// route a <c>double</c> through the ambient culture on the way.
    /// </summary>
    private static string Describe(Sheet sheet)
    {
        var text = new StringBuilder();
        foreach (CfBlock block in sheet.ConditionalFormatting)
        {
            text.Append(CultureInfo.InvariantCulture, $"block {Ranges(block.Ranges)} pivot={block.Pivot}\n");
            foreach (CfRule rule in block.Rules)
            {
                text.Append(CultureInfo.InvariantCulture, $"  rule p={rule.Priority} {rule.Type} ");
                text.Append(CultureInfo.InvariantCulture, $"stop={rule.StopIfTrue} dxf={rule.DxfId} ");
                text.Append(CultureInfo.InvariantCulture, $"op={rule.Operator} text={rule.Text} ");
                text.Append(CultureInfo.InvariantCulture, $"period={rule.TimePeriod} rank={rule.Rank} ");
                text.Append(CultureInfo.InvariantCulture, $"pct={rule.Percent} bottom={rule.Bottom} ");
                text.Append(CultureInfo.InvariantCulture, $"above={rule.AboveAverage} equal={rule.EqualAverage} ");
                text.Append(CultureInfo.InvariantCulture, $"sd={rule.StdDev} twin={rule.TwinId} ");
                text.Append(CultureInfo.InvariantCulture, $"ranges={Ranges(rule.Ranges)}\n");
                foreach (CfOperand operand in rule.Operands)
                {
                    text.Append(CultureInfo.InvariantCulture, $"    operand {Describe(operand)}\n");
                }

                if (rule.ColorScale is ColorScaleSpec scale)
                {
                    text.Append(CultureInfo.InvariantCulture, $"    scale {Cfvos(scale.Cfvos)} ");
                    text.Append(
                        CultureInfo.InvariantCulture,
                        $"{string.Join(',', scale.Colors.Select(static color => Hex(color)))}\n");
                }

                if (rule.DataBar is DataBarSpec bar)
                {
                    text.Append(CultureInfo.InvariantCulture, $"    bar {Cfvos([bar.Min, bar.Max])} ");
                    text.Append(CultureInfo.InvariantCulture, $"fill={Hex(bar.Fill)} min={bar.MinLength} ");
                    text.Append(CultureInfo.InvariantCulture, $"max={bar.MaxLength} show={bar.ShowValue} ");
                    text.Append(CultureInfo.InvariantCulture, $"grad={bar.Gradient} border={bar.Border} ");
                    text.Append(CultureInfo.InvariantCulture, $"bc={Hex(bar.BorderColor)} nf={Hex(bar.NegativeFill)} ");
                    text.Append(CultureInfo.InvariantCulture, $"nbc={Hex(bar.NegativeBorderColor)} ");
                    text.Append(CultureInfo.InvariantCulture, $"ac={Hex(bar.AxisColor)} dir={bar.Direction} ");
                    text.Append(CultureInfo.InvariantCulture, $"axis={bar.AxisPosition} ");
                    text.Append(CultureInfo.InvariantCulture, $"ns={bar.NegativeSameAsPositive} ");
                    text.Append(CultureInfo.InvariantCulture, $"nbs={bar.NegativeBorderSameAsPositive}\n");
                }

                if (rule.IconSet is IconSetSpec icons)
                {
                    text.Append(CultureInfo.InvariantCulture, $"    icons {icons.SetName} {Cfvos(icons.Cfvos)} ");
                    text.Append(CultureInfo.InvariantCulture, $"show={icons.ShowValue} reverse={icons.Reverse}\n");
                }
            }
        }

        foreach (CfRuleExtension entry in sheet.ConditionalFormattingExtensions)
        {
            text.Append(CultureInfo.InvariantCulture, $"x14 {entry.Id} {entry.Type} {Ranges(entry.Ranges)} ");
            text.Append(CultureInfo.InvariantCulture, $"unread={entry.UnreadContent}\n");
            if (entry.DataBar is not CfDataBarExtension bar)
            {
                continue;
            }

            text.Append(CultureInfo.InvariantCulture, $"  x14bar min={bar.MinLength} max={bar.MaxLength} ");
            text.Append(CultureInfo.InvariantCulture, $"border={bar.Border} grad={bar.Gradient} ");
            text.Append(CultureInfo.InvariantCulture, $"dir={bar.Direction} axis={bar.AxisPosition} ");
            text.Append(CultureInfo.InvariantCulture, $"nf={bar.NegativeBarColorSameAsPositive} ");
            text.Append(CultureInfo.InvariantCulture, $"nb={bar.NegativeBarBorderColorSameAsPositive} ");
            text.Append(CultureInfo.InvariantCulture, $"bc={Hex(bar.BorderColor)} nfc={Hex(bar.NegativeFillColor)} ");
            text.Append(CultureInfo.InvariantCulture, $"nbc={Hex(bar.NegativeBorderColor)} ");
            text.Append(CultureInfo.InvariantCulture, $"ac={Hex(bar.AxisColor)} {Cfvos(bar.Cfvos)}\n");
        }

        return text.ToString();
    }

    private static string Ranges(IReadOnlyList<CellRange> ranges) => string.Join(
        ' ',
        ranges.Select(static range => string.Create(
            CultureInfo.InvariantCulture,
            $"R{range.From.Row1}C{range.From.Col1}:R{range.To.Row1}C{range.To.Col1}")));

    private static string Cfvos(IReadOnlyList<Cfvo> cfvos) => string.Join(
        ',',
        cfvos.Select(static cfvo => string.Create(
            CultureInfo.InvariantCulture,
            $"{cfvo.Type}({cfvo.Val?.ToString("R", CultureInfo.InvariantCulture)},{cfvo.Gte},{cfvo.Formula})")));

    private static string Hex(Rgba? color) =>
        color is Rgba value ? value.Value.ToString("X8", CultureInfo.InvariantCulture) : "-";
}
