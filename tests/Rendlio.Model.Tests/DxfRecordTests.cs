using System.Collections.Immutable;

namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.2's differential-format records as published contracts — what
/// <see cref="DxfRecord"/>, <see cref="DxfFont"/> and <see cref="DxfBorder"/> promise a consumer,
/// at the model level where the rules live.
/// </summary>
/// <remarks>
/// What the <em>reader</em> makes of a given <c>dxf</c> is
/// <c>Rendlio.Ooxml.Tests.StyleRecordFixtureTests</c>'s and <c>DifferentialFormatTests</c>'. What
/// is here is what FS-04 §6 will hold these types to and neither of those would notice breaking:
/// the meaning of the three <c>None</c> instances, both arms of the <c>ClaimsNothing</c>
/// predicates, and the table's own answer for a <c>dxfs</c> index.
/// </remarks>
public sealed class DxfRecordTests
{
    [Fact]
    public void The_three_None_instances_claim_nothing_and_say_so()
    {
        // §6.2's "null = no override for this property", one level down. The predicate is the only
        // published way to ask, and FS-04 §6's composition is the caller — a `ClaimsNothing` that
        // came back false for a record overriding nothing would make it compose an empty overlay.
        DxfRecord.None.ClaimsNothing.ShouldBeTrue();
        DxfFont.None.ClaimsNothing.ShouldBeTrue();
        DxfBorder.None.ClaimsNothing.ShouldBeTrue();

        DxfRecord.None.Font.ShouldBeNull();
        DxfRecord.None.NumberFormat.ShouldBeNull();
        DxfRecord.None.Fill.ShouldBeNull();
        DxfRecord.None.Border.ShouldBeNull();
        DxfRecord.None.Alignment.ShouldBeNull();
        DxfRecord.None.Protection.ShouldBeNull();
    }

    [Fact]
    public void A_record_claiming_any_one_property_does_not_claim_nothing()
    {
        // The other arm, once per property, because `ClaimsNothing` is written against the whole
        // record: a predicate that had missed one member would still pass the arm above and would
        // let FS-04 §6 skip an overlay the file asked for.
        foreach (DxfRecord claiming in Claiming)
        {
            claiming.ClaimsNothing.ShouldBeFalse(claiming.ToString());
        }

        // A child element present and claiming nothing is itself a claim on the record: the file
        // wrote `<font/>`, which is not the same as writing no `font` at all.
        (DxfRecord.None with { Font = DxfFont.None }).ClaimsNothing.ShouldBeFalse();
        (DxfRecord.None with { Border = DxfBorder.None }).ClaimsNothing.ShouldBeFalse();
    }

    [Fact]
    public void A_font_or_border_claiming_any_one_member_does_not_claim_nothing()
    {
        // Per member for the same reason, and `false` is the case that matters most: a toggle
        // switched off is a claim FS-04 §6 must spend, and a predicate testing "is any member
        // truthy" rather than "is any member stated" would call it nothing.
        (DxfFont.None with { Bold = false }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { Italic = false }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { Strike = false }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { Underline = UnderlineKind.None }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { VertAlign = VertAlignKind.Baseline }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { Name = "Consolas" }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { SizePt = 11 }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { Color = Rgba.Black }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { Family = 0 }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { Charset = 0 }).ClaimsNothing.ShouldBeFalse();
        (DxfFont.None with { Scheme = FontScheme.Minor }).ClaimsNothing.ShouldBeFalse();

        // A side present and stating no style claims BorderEdge.None — "draw no edge" — which is
        // exactly the value an absent side would collapse onto if the type were not nullable.
        (DxfBorder.None with { Left = BorderEdge.None }).ClaimsNothing.ShouldBeFalse();
        (DxfBorder.None with { Right = BorderEdge.None }).ClaimsNothing.ShouldBeFalse();
        (DxfBorder.None with { Top = BorderEdge.None }).ClaimsNothing.ShouldBeFalse();
        (DxfBorder.None with { Bottom = BorderEdge.None }).ClaimsNothing.ShouldBeFalse();
        (DxfBorder.None with { Diagonal = BorderEdge.None }).ClaimsNothing.ShouldBeFalse();
        (DxfBorder.None with { DiagonalUp = false }).ClaimsNothing.ShouldBeFalse();
        (DxfBorder.None with { DiagonalDown = false }).ClaimsNothing.ShouldBeFalse();
    }

    [Fact]
    public void An_index_that_addresses_no_record_is_the_W2006_path()
    {
        // §6.2's only stated rule about a dxf index, at the model level: the check is here so the
        // CF-mapping front and FS-04 §6's evaluation cannot disagree about what is in range, and
        // the substitution overrides nothing — composing DxfRecord.None is what "differential
        // format ignored" means. The code is the caller's (FS-01 OPEN-33 (d)).
        DxfRecord first = DxfRecord.None with { Font = DxfFont.None with { Bold = true } };
        StyleTable table = Table([first, DxfRecord.None]);

        table.DifferentialFormats.ShouldBe([first, DxfRecord.None]);
        table.DifferentialFormatCount.ShouldBe(2);

        table.TryResolveDifferentialFormat(0, out DxfRecord resolved).ShouldBeTrue();
        resolved.ShouldBeSameAs(first);
        table.TryResolveDifferentialFormat(1, out _).ShouldBeTrue();

        foreach (int past in (ReadOnlySpan<int>)[2, 3, int.MaxValue, -1, int.MinValue])
        {
            table.TryResolveDifferentialFormat(past, out DxfRecord none).ShouldBeFalse();
            none.ShouldBeSameAs(DxfRecord.None);
        }
    }

    [Fact]
    public void The_dxfs_table_is_copied_rather_than_aliased()
    {
        // The promise the constructor's own comment makes for every other list it takes: a caller
        // keeping its builder alive must not be able to mutate a table already handed out. A dxfs
        // table that aliased its source would let a CF front see a record change under it between
        // the range check and the overlay.
        var supplied = new List<DxfRecord> { DxfRecord.None with { Alignment = CellAlignment.Default } };
        StyleTable table = Table(supplied);

        supplied.Add(DxfRecord.None);
        supplied[0] = DxfRecord.None;

        table.DifferentialFormatCount.ShouldBe(1);
        table.DifferentialFormats.ShouldHaveSingleItem()
            .Alignment.ShouldBe(CellAlignment.Default);
    }

    [Fact]
    public void The_synthetic_table_declares_no_differential_format()
    {
        // §6.1's synthetic defaults give the font, fill and border tables one slot each because
        // xf 0 names them. Nothing names a dxf but a CF rule, and a workbook with no styles.xml
        // has none — so every index into this table is the W2006 path.
        StyleTable.Synthetic.DifferentialFormats.ShouldBeEmpty();
        StyleTable.Synthetic.DifferentialFormatCount.ShouldBe(0);
        StyleTable.Synthetic.TryResolveDifferentialFormat(0, out DxfRecord none).ShouldBeFalse();
        none.ShouldBeSameAs(DxfRecord.None);
    }

    /// <summary>One record per property §6.2's tail carries, each claiming that one and no other.</summary>
    private static IEnumerable<DxfRecord> Claiming =>
    [
        DxfRecord.None with { Font = DxfFont.None with { Bold = true } },
        DxfRecord.None with { NumberFormat = new DxfNumberFormat(null, null) },
        DxfRecord.None with { Fill = DxfFill.None },
        DxfRecord.None with { Border = DxfBorder.None with { Left = BorderEdge.None } },
        DxfRecord.None with { Alignment = CellAlignment.Default },
        DxfRecord.None with { Protection = CellProtection.Default },
    ];

    private static StyleTable Table(IReadOnlyList<DxfRecord> differentialFormats) =>
        new(
            [CellFormat.Default],
            [],
            [],
            ImmutableDictionary<int, string>.Empty,
            fonts: [FontRecord.Default],
            fills: [Fill.None],
            borders: [BorderRecord.None],
            differentialFormats,
            tableStyleCount: 0,
            IndexedPalette.Default);
}
