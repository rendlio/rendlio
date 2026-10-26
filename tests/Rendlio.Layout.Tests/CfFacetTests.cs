using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §6's facet vocabulary: which facets a dxf defines, and what
/// <see cref="CfResolvedFacets"/> answers about a cell once they are claimed.
/// </summary>
public sealed class CfFacetTests
{
    [Fact]
    public void The_enum_is_exactly_the_eleven_facets_FS_04_6_names()
    {
        // §6: "facets a dxf may claim: font.bold, font.italic, font.strike, font.underline,
        // font.color, fill, border.left, border.right, border.top, border.bottom, numFmt".
        Enum.GetValues<CfFacet>().ShouldBe(
        [
            CfFacet.FontBold,
            CfFacet.FontItalic,
            CfFacet.FontStrike,
            CfFacet.FontUnderline,
            CfFacet.FontColor,
            CfFacet.Fill,
            CfFacet.BorderLeft,
            CfFacet.BorderRight,
            CfFacet.BorderTop,
            CfFacet.BorderBottom,
            CfFacet.NumberFormat,
        ]);
    }

    [Fact]
    public void A_dxf_claims_the_facets_it_states_and_no_others()
    {
        // §6 step 2 reads presence, never value: a dxf that makes a cell bold says nothing about
        // its italic, so `false` and `null` on DxfFont are different answers and only the second
        // means "unclaimed".
        CfDxfFacets.Of(new DxfRecord(
            Font: DxfFont.None with { Bold = false },
            NumberFormat: null,
            Fill: null,
            Border: null,
            Alignment: null,
            Protection: null))
            .ShouldBe([CfFacet.FontBold]);

        CfDxfFacets.Of(new DxfRecord(
            Font: DxfFont.None with { Italic = true, Color = Rgba.FromRgb(0xFF0000u) },
            NumberFormat: new DxfNumberFormat(165, "0.00"),
            Fill: null,
            Border: DxfBorder.None with { Left = BorderEdge.None, Bottom = BorderEdge.None },
            Alignment: null,
            Protection: null))
            .ShouldBe(
            [
                CfFacet.FontItalic,
                CfFacet.FontColor,
                CfFacet.BorderLeft,
                CfFacet.BorderBottom,
                CfFacet.NumberFormat,
            ]);
    }

    [Fact]
    public void An_element_that_is_present_and_claims_nothing_claims_nothing()
    {
        // FS-01 keeps the difference between "no font child" and "&lt;font/&gt;" because the markup
        // does, and §6 spends neither: both claim no facet. A reader that treated a present
        // element as a claim would make every such dxf override the cell's whole font.
        CfDxfFacets.Of(DxfRecord.None).ShouldBeEmpty();

        CfDxfFacets.Of(new DxfRecord(
            Font: DxfFont.None,
            NumberFormat: null,
            Fill: null,
            Border: DxfBorder.None,
            Alignment: null,
            Protection: null))
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_dxf_content_FS_04_6_ignores_claims_no_facet()
    {
        // §6: "dxf content outside these (font name/size/family/scheme, alignment, protection,
        // diagonal borders) is ignored with W2510". Ignored means it claims nothing here — the
        // warning itself is the §6 composition child's, which is why this dxf yields an empty set
        // rather than an exception.
        CfDxfFacets.Of(new DxfRecord(
            Font: DxfFont.None with { Name = "Calibri", SizePt = 14, Family = 2, Scheme = FontScheme.Major },
            NumberFormat: null,
            Fill: null,
            Border: DxfBorder.None with { Diagonal = BorderEdge.None, DiagonalUp = true },
            Alignment: new CellAlignment(
                Horizontal: HorizontalAlignment.Center,
                Vertical: VerticalAlignment.Top,
                WrapText: false,
                ShrinkToFit: false,
                Indent: 0,
                ReadingOrder: TextReadingOrder.Context,
                TextRotation: 0),
            Protection: new CellProtection(Locked: true, Hidden: false)))
            .ShouldBeEmpty();
    }

    [Fact]
    public void A_facet_a_rule_did_not_claim_reads_back_as_absent()
    {
        CfResolvedFacets.None.Claim(CfFacet.Fill).ShouldBeNull();
        CfResolvedFacets.None.IsEmpty.ShouldBeTrue();
        CfResolvedFacets.None.AppliesVisibleFormatting.ShouldBeFalse();
        CfResolvedFacets.None.SuppressTextOps.ShouldBeFalse();
    }

    [Theory]
    [InlineData(CfFacet.Fill, true)]
    [InlineData(CfFacet.BorderLeft, true)]
    [InlineData(CfFacet.BorderRight, true)]
    [InlineData(CfFacet.BorderTop, true)]
    [InlineData(CfFacet.BorderBottom, true)]
    [InlineData(CfFacet.FontBold, false)]
    [InlineData(CfFacet.FontItalic, false)]
    [InlineData(CfFacet.FontStrike, false)]
    [InlineData(CfFacet.FontUnderline, false)]
    [InlineData(CfFacet.FontColor, false)]
    [InlineData(CfFacet.NumberFormat, false)]
    public void Only_a_fill_or_a_border_makes_a_cell_significant(CfFacet facet, bool significant)
    {
        // FS-03 §4.2(d) names "a fill, border, icon, or data bar" and no other facet, matching its
        // own (b) for base styles: "font-only or number-format-only styling does not count". Every
        // facet is a row, so a facet added to either side of that line has to be decided here.
        var resolved = new CfResolvedFacets(
            Matched: [Rule()],
            Claims: [new CfFacetClaim(facet, Rule(), Dxf: null)],
            DataBar: null,
            Icon: null,
            SuppressTextOps: false);

        resolved.AppliesVisibleFormatting.ShouldBe(significant);
        resolved.Claim(facet).ShouldNotBeNull().Priority.ShouldBe(1);
    }

    private static CfRule Rule() => new(
        Priority: 1,
        Type: CfRuleType.ContainsBlanks,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: true,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);
}
