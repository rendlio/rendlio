using System.Collections.Immutable;

namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.4's font record and §6.6's border record as published contracts — the promises the
/// sections and the types' own doc comments make, at the model level where the rules live.
/// </summary>
/// <remarks>
/// What the <em>reader</em> makes of a given piece of markup is
/// <c>Rendlio.Ooxml.Tests.StyleRecordFixtureTests</c>'s and <c>StyleTableReaderTests</c>'. What is
/// here is what a later front could break without either of those noticing: the vocabulary of the
/// style enum, the two synthetic defaults §6.1 describes, and the table's own answer for an id that
/// addresses nothing.
/// </remarks>
public sealed class StyleRecordTests
{
    /// <summary>
    /// The fourteen <c>ST_BorderStyle</c> values FS-01 §6.6 lists, spelled and ordered as the
    /// section spells and orders them.
    /// </summary>
    private static readonly string[] BorderStyleNames =
    [
        "None",
        "Hair",
        "Thin",
        "Medium",
        "Thick",
        "Double",
        "Dotted",
        "Dashed",
        "DashDot",
        "DashDotDot",
        "MediumDashed",
        "MediumDashDot",
        "MediumDashDotDot",
        "SlantDashDot",
    ];

    [Fact]
    public void The_border_styles_are_section_6_6s_fourteen_in_order()
    {
        // "All 14 ST_BorderStyle values are parsed: none, hair, thin, medium, thick, double,
        // dotted, dashed, dashDot, dashDotDot, mediumDashed, mediumDashDot, mediumDashDotDot,
        // slantDashDot." Order is pinned, not just membership: the values are what the layout
        // module will key its width and dash table on (OPEN-11), and a reordering is the kind of
        // change that stays silent until a golden file moves.
        Enum.GetNames<BorderStyle>().ShouldBe(BorderStyleNames);
    }

    [Fact]
    public void None_is_the_zero_value_of_the_border_style_enum()
    {
        // `none` is CT_BorderPr/@style's own schema default, so a side that states no @style and a
        // side the record omits are the same reading — which only holds if it is the zero value.
        ((int)BorderStyle.None).ShouldBe(0);
        default(BorderStyle).ShouldBe(BorderStyle.None);
    }

    [Fact]
    public void The_synthetic_defaults_state_no_typeface_no_size_and_no_edge()
    {
        // §6.1's "xf 0 = General/default font/no fill/no border" names neither a face nor a size
        // for that default font, and CONTRIBUTING.md's first hard rule forbids inventing one — what a
        // font request with no face resolves to physically is Rendlio.Text's question (§6.4).
        FontRecord.Default.ShouldBe(new FontRecord(
            Name: null,
            SizePt: null,
            Bold: false,
            Italic: false,
            UnderlineKind.None,
            Strike: false,
            VertAlignKind.Baseline,
            Color: null,
            Family: null,
            Charset: null,
            Scheme: null));

        BorderRecord.None.ShouldBe(new BorderRecord(
            BorderEdge.None,
            BorderEdge.None,
            BorderEdge.None,
            BorderEdge.None,
            BorderEdge.None,
            DiagonalUp: false,
            DiagonalDown: false));

        BorderEdge.None.ShouldBe(new BorderEdge(BorderStyle.None, Color: null));
    }

    [Fact]
    public void An_edge_of_style_none_draws_nothing_whatever_colour_it_states()
    {
        // §6.6 stores the (style, rgba) pair verbatim, so a side may state a colour and still draw
        // no edge — which is why "is there an edge here" is a question about the style alone.
        new BorderEdge(BorderStyle.None, Rgba.FromRgb(0xFF0000u)).IsDrawn.ShouldBeFalse();
        new BorderEdge(BorderStyle.Hair, Color: null).IsDrawn.ShouldBeTrue();
    }

    [Fact]
    public void A_diagonal_flag_on_its_own_draws_no_diagonal()
    {
        // `diagonalUp="1"` states which diagonal *would* be drawn; the `diagonal` side's own style
        // states whether one is.
        (BorderRecord.None with { DiagonalUp = true, DiagonalDown = true }).IsDrawn.ShouldBeFalse();
        (BorderRecord.None with { Diagonal = new BorderEdge(BorderStyle.Thin, null) }).IsDrawn.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Every_side_of_a_border_record_is_addressable_on_its_own(int side)
    {
        // Five distinct members, not one collection and not four: a record built with a loud value
        // on one side has it on that side and the default everywhere else. The five-way loop is
        // what catches a copy-paste between two of them.
        var loud = new BorderEdge(BorderStyle.Thick, Rgba.FromRgb(0x00FF00u));
        BorderRecord record = side switch
        {
            0 => BorderRecord.None with { Left = loud },
            1 => BorderRecord.None with { Right = loud },
            2 => BorderRecord.None with { Top = loud },
            3 => BorderRecord.None with { Bottom = loud },
            _ => BorderRecord.None with { Diagonal = loud },
        };

        List<BorderEdge> edges = [record.Left, record.Right, record.Top, record.Bottom, record.Diagonal];

        edges[side].ShouldBe(loud);
        edges.Count(edge => edge == loud).ShouldBe(1);
    }

    [Fact]
    public void The_tables_a_style_table_carries_are_copied_rather_than_aliased()
    {
        // The same promise §6.2's "pure function" makes of cellXfs, for the two tables that now
        // carry records: a caller keeping its builder alive must not be able to change what an
        // already-built table resolves to.
        List<FontRecord> fonts = [FontRecord.Default with { Name = "First" }];
        List<BorderRecord> borders = [BorderRecord.None];
        StyleTable table = Table(fonts, borders);

        fonts.Add(FontRecord.Default with { Name = "Second" });
        borders.Add(BorderRecord.None with { DiagonalUp = true });

        table.Fonts.Count.ShouldBe(1);
        table.Borders.Count.ShouldBe(1);
        table.TryResolveFont(1, out _).ShouldBeFalse();
        table.TryResolveBorder(1, out _).ShouldBeFalse();
    }

    [Fact]
    public void The_slot_counts_are_the_tables_own_lengths()
    {
        // FontCount and BorderCount are what an xf's ids are range-checked against, and the records
        // are what those ids address. One source of truth, so the two cannot disagree.
        StyleTable table = Table(
            [FontRecord.Default, FontRecord.Default],
            [BorderRecord.None, BorderRecord.None, BorderRecord.None]);

        table.FontCount.ShouldBe(table.Fonts.Count);
        table.BorderCount.ShouldBe(table.Borders.Count);
        table.FontCount.ShouldBe(2);
        table.BorderCount.ShouldBe(3);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void An_id_that_addresses_no_record_is_signalled_rather_than_silently_defaulted(int id)
    {
        // FS-01 assigns no warning code to a fontId or borderId past its table — the same silence
        // §6.2 leaves for a style index past cellXfs (OPEN-28 (a), OPEN-32). So the table returns
        // the default AND says the id addressed nothing, and the consumer owns the report entry.
        StyleTable table = Table([FontRecord.Default], [BorderRecord.None]);

        table.TryResolveFont(id, out FontRecord font).ShouldBeFalse();
        font.ShouldBe(FontRecord.Default);
        table.ResolveFont(id).ShouldBe(FontRecord.Default);

        table.TryResolveBorder(id, out BorderRecord border).ShouldBeFalse();
        border.ShouldBe(BorderRecord.None);
        table.ResolveBorder(id).ShouldBe(BorderRecord.None);
    }

    [Fact]
    public void An_id_that_addresses_a_record_hands_back_the_same_instance_every_time()
    {
        // §6.2 asks for resolution to be "cached per index (pure function)"; the same holds one
        // level down, where an id addresses a record the parse already produced.
        FontRecord font = FontRecord.Default with { Name = "Real" };
        BorderRecord border = BorderRecord.None with { Left = new BorderEdge(BorderStyle.Thin, null) };
        StyleTable table = Table([font], [border]);

        table.ResolveFont(0).ShouldBeSameAs(font);
        table.ResolveFont(0).ShouldBeSameAs(table.ResolveFont(0));
        table.ResolveBorder(0).ShouldBeSameAs(border);
        table.ResolveBorder(0).ShouldBeSameAs(table.ResolveBorder(0));
    }

    [Fact]
    public void A_record_that_was_added_has_a_number_that_no_file_can_state()
    {
        // The first number behind the file's own names nothing with it and without it: a file can state that one (§6.9).
        FontRecord bold = FontRecord.Default with { Bold = true };
        FontRecord slanted = FontRecord.Default with { Italic = true };
        CellFormat heading = CellFormat.Default with { FontId = -2 };
        StyleTable plain = StyleTable.Synthetic;
        var table = new StyleTable(
            plain.CellFormats,
            [],
            [],
            plain.NumberFormats,
            plain.Fonts,
            plain.Fills,
            plain.Borders,
            differentialFormats: [],
            tableStyleCount: 0,
            plain.Palette)
        {
            AddedFormats = [heading],
            AddedFonts = [bold, slanted],
        };

        table.Resolve(-1).ShouldBeSameAs(heading);
        table.ResolveFont(-1).ShouldBeSameAs(bold);
        table.ResolveFont(-2).ShouldBeSameAs(slanted);
        foreach (int nothing in new[] { 1, 2, int.MaxValue, -3, int.MinValue })
        {
            table.TryResolve(nothing, out CellFormat format).ShouldBeFalse();
            format.ShouldBe(CellFormat.Default);
            table.TryResolveFont(nothing, out FontRecord font).ShouldBeFalse();
            font.ShouldBe(FontRecord.Default);
        }

        table.CellFormats.Count.ShouldBe(1);
        table.FontCount.ShouldBe(1);
    }

    [Fact]
    public void The_synthetic_table_carries_one_font_slot_and_one_border_slot()
    {
        // §6.1's synthetic defaults, whose whole point is that xf 0 names font 0 and border 0: a
        // table declaring zero slots would make its own default out of range.
        StyleTable.Synthetic.Fonts.ShouldHaveSingleItem().ShouldBe(FontRecord.Default);
        StyleTable.Synthetic.Borders.ShouldHaveSingleItem().ShouldBe(BorderRecord.None);

        CellFormat format = StyleTable.Synthetic.Resolve(StyleTable.DefaultStyleIndex);
        StyleTable.Synthetic.TryResolveFont(format.FontId, out _).ShouldBeTrue();
        StyleTable.Synthetic.TryResolveBorder(format.BorderId, out _).ShouldBeTrue();
    }

    private static StyleTable Table(IReadOnlyList<FontRecord> fonts, IReadOnlyList<BorderRecord> borders) =>
        new(
            [CellFormat.Default],
            [],
            [],
            ImmutableDictionary<int, string>.Empty,
            fonts,
            fills: [Fill.None],
            borders,
            differentialFormats: [],
            tableStyleCount: 0,
            IndexedPalette.Default);
}
