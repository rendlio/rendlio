using System.Collections.Immutable;

namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.1's tables, §6.2's <c>s(cell)</c> selection and xf resolution, and §6.3's id
/// plumbing — at the model level, where the rules live.
/// </summary>
public sealed class StyleTableTests
{
    private const int NoStyle = StyleTable.DefaultStyleIndex;

    /// <summary>
    /// §6.2's <c>s(cell)</c>, first match wins. Every row is one line of the section: what the
    /// cell, its row and its columns state, and the index that comes out.
    /// </summary>
    public static TheoryData<int?, bool, int, int?, int, string> SelectionCases => new()
    {
        // cell @s present → the cell's own, whatever the row and column say.
        { 1, true, 2, 3, 1, "cell @s beats a customFormat row and a styled column" },
        { 1, false, 2, 3, 1, "cell @s beats a styled column" },

        // An explicit s="0" is present, so it wins — the whole reason XfIndex is nullable.
        { 0, true, 2, 3, 0, "an explicit s=0 beats a customFormat row" },

        // No cell @s: the row, but only when it says customFormat.
        { null, true, 2, 3, 2, "row @s wins when the row is customFormat" },
        { null, false, 2, 3, 3, "row @s is ignored without customFormat" },
        { null, true, 0, 3, 0, "a customFormat row with no @s of its own still wins, at 0" },

        // No cell @s and no customFormat row: the column span, when one covering it states @style.
        { null, false, 0, 3, 3, "a covering span's @style applies" },
        { null, false, 0, null, 0, "a covering span that states no @style leaves the default" },
    };

    [Theory]
    [MemberData(nameof(SelectionCases))]
    public void The_style_index_follows_section_6_2s_order(
        int? cellXf,
        bool customFormat,
        int rowXf,
        int? columnXf,
        int expected,
        string because)
    {
        var cell = new Cell(new CellRef(1, 2), CellValue.Blank.Instance, cellXf, Formula: null);
        var row = new Row(1, HeightPt: null, false, false, rowXf, customFormat, 0, [cell]);
        ColumnSpan[] columns = [new(1, 4, null, false, false, columnXf, 0)];

        StyleTable.StyleIndexFor(cell, row, columns).ShouldBe(expected, because);
    }

    [Fact]
    public void A_column_outside_every_span_takes_the_default()
    {
        // §6.2's last line: "else 0". The spans below cover columns 1-2 and 5-6; the cell is in 4.
        var cell = new Cell(new CellRef(1, 4), CellValue.Blank.Instance, XfIndex: null, Formula: null);
        var row = new Row(1, null, false, false, 9, CustomFormat: false, 0, [cell]);
        ColumnSpan[] columns =
        [
            new(1, 2, null, false, false, 7, 0),
            new(5, 6, null, false, false, 8, 0),
        ];

        StyleTable.StyleIndexFor(cell, row, columns).ShouldBe(NoStyle);
    }

    [Fact]
    public void The_first_covering_span_that_states_a_style_wins()
    {
        // Overlapping spans are not a valid file and §6.2 states no tie-break, so document order
        // decides (FS-01 OPEN-28). The first span covering the column states no @style, so it does
        // not end the search — §6.2's condition is that a covering span *defines* one.
        var cell = new Cell(new CellRef(1, 3), CellValue.Blank.Instance, XfIndex: null, Formula: null);
        var row = new Row(1, null, false, false, 0, false, 0, [cell]);
        ColumnSpan[] columns =
        [
            new(1, 5, null, false, false, StyleXf: null, 0),
            new(2, 4, null, false, false, StyleXf: 6, 0),
            new(3, 3, null, false, false, StyleXf: 7, 0),
        ];

        StyleTable.StyleIndexFor(cell, row, columns).ShouldBe(6);
    }

    [Fact]
    public void Selecting_a_style_index_needs_all_three_inputs()
    {
        var cell = new Cell(new CellRef(1, 1), CellValue.Blank.Instance, null, null);
        var row = new Row(1, null, false, false, 0, false, 0, [cell]);

        Should.Throw<ArgumentNullException>(() => StyleTable.StyleIndexFor(null!, row, []));
        Should.Throw<ArgumentNullException>(() => StyleTable.StyleIndexFor(cell, null!, []));
        Should.Throw<ArgumentNullException>(() => StyleTable.StyleIndexFor(cell, row, null!));
    }

    [Fact]
    public void Resolving_the_same_index_twice_yields_the_same_instance()
    {
        // §6.2: "The resolved xf is cached per cellXfs index (pure function)."
        StyleTable table = Table([Format(numberFormatId: 3), Format(numberFormatId: 4)]);

        table.Resolve(1).ShouldBeSameAs(table.Resolve(1));
        table.Resolve(0).ShouldNotBeSameAs(table.Resolve(1));
        table.Resolve(1).NumberFormatId.ShouldBe(4);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public void An_index_that_addresses_nothing_resolves_to_the_schema_default(int index)
    {
        // FS-01 states no rule and no code for this, so the reading is signalled rather than
        // reported here: TryResolve says false and the consumer owns the report entry (OPEN-28).
        StyleTable table = Table([Format(numberFormatId: 3), Format(numberFormatId: 4)]);

        table.TryResolve(index, out CellFormat format).ShouldBeFalse();
        format.ShouldBe(CellFormat.Default);
        table.Resolve(index).ShouldBe(CellFormat.Default);
    }

    [Fact]
    public void The_synthetic_table_is_section_6_1s_missing_styles_reading()
    {
        // §6.1: "Missing styles.xml → synthetic defaults (xf 0 = General/default font/no
        // fill/no border)."
        StyleTable table = StyleTable.Synthetic;

        table.CellFormats.ShouldHaveSingleItem().ShouldBe(CellFormat.Default);
        table.Resolve(0).NumberFormatId.ShouldBe(BuiltInNumberFormats.General);
        table.Resolve(0).FontId.ShouldBe(0);
        table.Resolve(0).FillId.ShouldBe(0);
        table.Resolve(0).BorderId.ShouldBe(0);
        table.DefaultFontId.ShouldBe(0);
        table.NormalStyle.ShouldBeNull();
        table.NamedFormats.ShouldBeEmpty();
        table.NumberFormats.ShouldBeEmpty();
        table.Palette.ShouldBeSameAs(IndexedPalette.Default);

        // xf 0 names font 0, fill 0 and border 0, so each table has to have that slot.
        table.FontCount.ShouldBe(1);
        table.FillCount.ShouldBe(1);
        table.Fills.ShouldHaveSingleItem().ShouldBeSameAs(Fill.None);
        table.BorderCount.ShouldBe(1);
        table.DifferentialFormatCount.ShouldBe(0);
        table.TableStyleCount.ShouldBe(0);
    }

    [Fact]
    public void The_default_font_is_the_one_the_Normal_style_names()
    {
        // §6.1: the cellStyles entry with @builtinId="0" identifies the workbook default font.
        StyleTable table = Table(
            [Format()],
            namedFormats: [Format(fontId: 4), Format(fontId: 9)],
            namedStyles: [new NamedCellStyle("Heading 1", 0, 16), new NamedCellStyle("Normal", 1, 0)]);

        table.NormalStyle.ShouldBe(new NamedCellStyle("Normal", 1, 0));
        table.DefaultFontId.ShouldBe(9);
    }

    [Fact]
    public void Without_a_Normal_style_the_default_font_is_cellStyleXfs_zeros()
    {
        // §6.1's own fallback: "if absent, cellStyleXfs[0]'s font is the default".
        StyleTable table = Table(
            [Format()],
            namedFormats: [Format(fontId: 4), Format(fontId: 9)],
            namedStyles: [new NamedCellStyle("Heading 1", 1, 16)]);

        table.NormalStyle.ShouldBeNull();
        table.DefaultFontId.ShouldBe(4);
    }

    [Fact]
    public void A_Normal_style_pointing_at_nothing_takes_the_absent_branch()
    {
        // The reference resolves to no record, so §6.1's "if absent" arm is the honest reading;
        // the reader reports the dangling @xfId with W2007 (FS-01 OPEN-28).
        StyleTable table = Table(
            [Format()],
            namedFormats: [Format(fontId: 4)],
            namedStyles: [new NamedCellStyle("Normal", 99, 0)]);

        table.DefaultFontId.ShouldBe(4);
    }

    [Fact]
    public void A_workbook_with_no_cellStyleXfs_defaults_to_font_zero()
    {
        Table([Format()], namedStyles: [new NamedCellStyle("Normal", 0, 0)]).DefaultFontId.ShouldBe(0);
    }

    [Fact]
    public void The_Normal_style_is_matched_on_builtinId_and_not_on_having_a_name()
    {
        // §6.1's rule keys on @builtinId alone. A nameless entry is still Normal, and dropping it
        // for want of a name would take cellStyleXfs[0]'s font instead of the one it names —
        // silently changing the MDW metrics FS-03 §2 measures (FS-01 OPEN-28).
        StyleTable table = Table(
            [Format()],
            namedFormats: [Format(fontId: 4), Format(fontId: 9)],
            namedStyles: [new NamedCellStyle(Name: null, 1, 0)]);

        table.NormalStyle.ShouldBe(new NamedCellStyle(null, 1, 0));
        table.DefaultFontId.ShouldBe(9);
    }

    [Fact]
    public void A_Normal_style_that_names_no_record_takes_the_absent_branch()
    {
        // StyleXfId is nullable because "states nothing readable" and "states record 0" are
        // different documents: reading a malformed cellStyle/@xfId as 0 would silently make Normal
        // resolve to cellStyleXfs[0] (FS-01 OPEN-28).
        StyleTable table = Table(
            [Format()],
            namedFormats: [Format(fontId: 4), Format(fontId: 9)],
            namedStyles: [new NamedCellStyle("Normal", StyleXfId: null, 0)]);

        table.NormalStyle.ShouldNotBeNull().StyleXfId.ShouldBeNull();
        table.DefaultFontId.ShouldBe(4);
    }

    [Fact]
    public void The_first_builtinId_zero_entry_is_the_Normal_style()
    {
        // §6.1 speaks of "the" Normal style and the schema does not stop a producer writing two.
        StyleTable table = Table(
            [Format()],
            namedFormats: [Format(fontId: 1), Format(fontId: 2)],
            namedStyles: [new NamedCellStyle("Normal", 0, 0), new NamedCellStyle("Normal again", 1, 0)]);

        table.DefaultFontId.ShouldBe(1);
    }

    [Fact]
    public void A_custom_number_format_is_known_and_carries_its_code()
    {
        StyleTable table = Table([Format()], numberFormats: new Dictionary<int, string> { [164] = "0.000" });

        table.TryGetNumberFormatCode(164, out string? code).ShouldBeTrue();
        code.ShouldBe("0.000");
        table.IsKnownNumberFormatId(164).ShouldBeTrue();
    }

    [Fact]
    public void A_custom_entry_may_redefine_a_built_in_id()
    {
        // §6.3: "Custom numFmts/numFmt entries map id → code and override the built-in table on
        // collision (valid per ECMA-376; no warning)." The warning half is the reader's; here the
        // point is that the id resolves to the workbook's code and not to FS-02 §16's.
        StyleTable table = Table([Format()], numberFormats: new Dictionary<int, string> { [5] = "\"OWN\"0" });

        table.TryGetNumberFormatCode(5, out string? code).ShouldBeTrue();
        code.ShouldBe("\"OWN\"0");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(49, true)]
    [InlineData(58, true)]
    [InlineData(59, false)]
    [InlineData(164, false)]
    [InlineData(-1, false)]
    public void An_id_is_known_when_it_is_built_in(int id, bool known)
    {
        // §6.3's second step. A workbook that declares nothing of its own falls straight to
        // FS-02 §16's set, and anything outside it is the W2001 path.
        Table([Format()]).IsKnownNumberFormatId(id).ShouldBe(known);
        BuiltInNumberFormats.Contains(id).ShouldBe(known);
    }

    [Fact]
    public void A_number_format_the_workbook_does_not_define_has_no_code()
    {
        StyleTable table = Table([Format()]);

        table.TryGetNumberFormatCode(BuiltInNumberFormats.General, out string? code).ShouldBeFalse();
        code.ShouldBeNull();

        // The built-in code strings are FS-02 §16's; FS-01 only knows the id exists.
        table.IsKnownNumberFormatId(BuiltInNumberFormats.General).ShouldBeTrue();
    }

    [Fact]
    public void The_tables_are_copied_rather_than_aliased()
    {
        // §6.2 calls resolution a pure function; a caller holding the builder it passed in must not
        // be able to change what an already-built table resolves to.
        List<CellFormat> formats = [Format(numberFormatId: 3)];
        StyleTable table = Table(formats);

        formats.Add(Format(numberFormatId: 4));

        table.CellFormats.Count.ShouldBe(1);
        table.TryResolve(1, out _).ShouldBeFalse();
    }

    [Fact]
    public void Building_a_table_needs_every_list_and_a_palette()
    {
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            null!, [], [], ImmutableDictionary<int, string>.Empty, [], [], [], [], 0, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            [], null!, [], ImmutableDictionary<int, string>.Empty, [], [], [], [], 0, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            [], [], null!, ImmutableDictionary<int, string>.Empty, [], [], [], [], 0, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            [], [], [], null!, [], [], [], [], 0, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            [], [], [], ImmutableDictionary<int, string>.Empty, null!, [], [], [], 0, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            [], [], [], ImmutableDictionary<int, string>.Empty, [], null!, [], [], 0, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            [], [], [], ImmutableDictionary<int, string>.Empty, [], [], null!, [], 0, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            [], [], [], ImmutableDictionary<int, string>.Empty, [], [], [], null!, 0, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new StyleTable(
            [], [], [], ImmutableDictionary<int, string>.Empty, [], [], [], [], 0, null!));
    }

    [Fact]
    public void A_negative_slot_count_is_not_a_table()
    {
        // `tableStyleCount` is the only count left: since §6.4, §6.5, §6.6 and §6.2's dxf tail
        // landed, the fonts, fills, borders and dxfs tables are each a list of records rather than
        // a count, and a list cannot be negative. §6.1 keeps `tableStyles` "recorded only".
        Should.Throw<ArgumentOutOfRangeException>(() => new StyleTable(
            [], [], [], ImmutableDictionary<int, string>.Empty, [], [], [], [], -1, IndexedPalette.Default));
    }

    [Fact]
    public void The_schema_defaults_are_the_ones_section_6_2_lists()
    {
        // "numFmtId 0 (General), fontId 0, fillId 0 (patternType none), borderId 0 (no sides), no
        // alignment (horizontal general, vertical bottom, no wrap, indent 0), and no protection
        // (locked, not hidden)."
        CellFormat.Default.ShouldBe(new CellFormat(
            0,
            0,
            0,
            0,
            new CellAlignment(
                HorizontalAlignment.General,
                VerticalAlignment.Bottom,
                WrapText: false,
                ShrinkToFit: false,
                Indent: 0,
                TextReadingOrder.Context,
                TextRotation: 0),
            new CellProtection(Locked: true, Hidden: false),
            StyleXfId: null));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(45, 45)]
    [InlineData(90, 90)]
    [InlineData(91, -1)]
    [InlineData(135, -45)]
    [InlineData(180, -90)]
    public void A_text_rotation_over_ninety_is_a_negative_angle(int rotation, int expected)
    {
        // §6.8: "0–180 (91–180 = negative angles: angle = 90 − v)".
        CellAlignment alignment = CellAlignment.Default with { TextRotation = rotation };

        alignment.AngleDegrees.ShouldBe(expected);
        alignment.IsStacked.ShouldBeFalse();
    }

    [Fact]
    public void Rotation_255_is_stacked_and_has_no_angle()
    {
        CellAlignment alignment = CellAlignment.Default with { TextRotation = CellAlignment.StackedRotation };

        alignment.IsStacked.ShouldBeTrue();
        alignment.AngleDegrees.ShouldBeNull();
    }

    [Fact]
    public void The_fills_table_is_a_snapshot_of_the_list_it_was_built_from()
    {
        // §6.5 turned `fills` from a slot count into a public list of records, so the copy the
        // constructor takes is now part of the contract: a caller that kept its builder list must
        // not be able to reach into a built table, which every stage downstream of parsing shares.
        // §6.4's fonts and §6.6's borders take the same copy for the same reason; the two
        // tables that remain counts cannot be reached into at all.
        List<Fill> supplied = [Fill.None];

        StyleTable table = new(
            [CellFormat.Default],
            [],
            [],
            ImmutableDictionary<int, string>.Empty,
            fonts: [FontRecord.Default],
            fills: supplied,
            borders: [BorderRecord.None],
            differentialFormats: [],
            tableStyleCount: 0,
            IndexedPalette.Default);

        supplied[0] = new Fill.Pattern(PatternType.DarkGrid, Rgba.Black, Rgba.White);
        supplied.Add(new Fill.Pattern(PatternType.Solid, Rgba.Black, Rgba.White));

        table.Fills.ShouldHaveSingleItem().ShouldBeSameAs(Fill.None);
        table.FillCount.ShouldBe(1);
    }

    private static CellFormat Format(int numberFormatId = 0, int fontId = 0, int? styleXfId = null) =>
        CellFormat.Default with { NumberFormatId = numberFormatId, FontId = fontId, StyleXfId = styleXfId };

    private static StyleTable Table(
        IReadOnlyList<CellFormat> cellFormats,
        IReadOnlyList<CellFormat>? namedFormats = null,
        IReadOnlyList<NamedCellStyle>? namedStyles = null,
        IReadOnlyDictionary<int, string>? numberFormats = null) =>
        new(
            cellFormats,
            namedFormats ?? [],
            namedStyles ?? [],
            numberFormats ?? ImmutableDictionary<int, string>.Empty,
            fonts: [FontRecord.Default],
            fills: [Fill.None],
            borders: [BorderRecord.None],
            differentialFormats: [],
            tableStyleCount: 0,
            IndexedPalette.Default);
}
