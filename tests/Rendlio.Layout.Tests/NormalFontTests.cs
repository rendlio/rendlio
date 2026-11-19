using System.Collections.Immutable;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="NormalFont"/> — the FS-06 §1 request a host has to make before it can hand
/// <see cref="LayoutInputs.NormalFace"/> and <see cref="LayoutInputs.NormalSizePt"/> to the layout
/// stage (FS-03 §2.1).
/// </summary>
/// <remarks>
/// <para>
/// The two fallback arms are the subject. Neither is reachable from a workbook whose Normal record
/// states a face and a size — which is every workbook a producer writes — so nothing in the fixture
/// corpus exercises them, and they are exactly the arms whose values would otherwise be free to
/// drift: FS-01 <b>OPEN-32 (e)</b> records that §6.1's "default font" names neither a typeface nor a
/// size, and says outright that picking Calibri 11 would be guessing. What ships instead is FS-06 §1
/// step 6's last resort and FS-06 §5's acceptance anchor, and this file is what holds them to those
/// two rules rather than to whatever a later edit finds convenient.
/// </para>
/// <para>
/// <see cref="StyleTable.Synthetic"/> is not a contrived input for this: it is FS-01 §6.1's table for
/// a workbook with no <c>styles.xml</c> at all, whose font slot is <see cref="FontRecord.Default"/> —
/// no name, no size. A real workbook reaches both arms at once by simply omitting the part.
/// </para>
/// </remarks>
public sealed class NormalFontTests
{
    [Fact]
    public void A_workbook_with_no_styles_part_asks_for_FS_06_1_step_6s_last_resort()
    {
        // FS-01 §6.1's synthetic table, which is what a workbook omitting styles.xml is parsed to.
        FontKey key = NormalFont.KeyOf(StyleTable.Synthetic);

        key.Family.ShouldBe(NormalFont.FallbackFamily);
        key.Bold.ShouldBeFalse();
        key.Italic.ShouldBeFalse();
    }

    [Fact]
    public void A_workbook_with_no_styles_part_asks_for_FS_06_5s_anchor_size()
    {
        NormalFont.SizePtOf(StyleTable.Synthetic).ShouldBe(NormalFont.FallbackSizePt);

        // Pinned to the number the two anchors are written at, not merely to "whatever the constant
        // says": FS-06 §5 acceptance is "Calibri/Carlito 11pt must yield 20 px = 15 pt" and FS-03
        // §3.2's sanity check is written at Calibri 11. A different value here would silently move
        // the default row height of every workbook that states no size.
        NormalFont.FallbackSizePt.ShouldBe(11.0);
    }

    [Fact]
    public void The_fallback_family_is_read_through_rather_than_baked_in()
    {
        // A const forwarding FontResolver.LastResortFamily would be copied into this assembly at
        // compile time, so a rename in Rendlio.Text would leave a literal here that still compiled
        // and no longer named a bundled face. The property is what makes that impossible, and this
        // is the assertion that would notice if it became a const again.
        NormalFont.FallbackFamily.ShouldBe(FontResolver.LastResortFamily);
    }

    [Fact]
    public void A_stated_face_is_asked_for_as_the_record_writes_it()
    {
        // FS-01 §6.4 stores bold and italic as facts about the Normal style rather than as a run's
        // overrides, so a workbook whose default font is bold measures its columns with a bold face.
        // Forcing them off here would make the resolved face differ from the one every cell inherits.
        FontKey key = NormalFont.KeyOf(
            Table(FontRecord.Default with { Name = "Arial", SizePt = 14.0, Bold = true, Italic = true }));

        key.Family.ShouldBe("Arial");
        key.Bold.ShouldBeTrue();
        key.Italic.ShouldBeTrue();
    }

    [Fact]
    public void A_stated_size_is_carried_rather_than_replaced_by_the_anchor()
    {
        NormalFont.SizePtOf(Table(FontRecord.Default with { SizePt = 14.0 })).ShouldBe(14.0);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void A_family_FS_06_1_would_refuse_as_empty_falls_back_rather_than_being_asked_for(string name)
    {
        // FontResolver.Resolve refuses a blank family, so a record whose name is present but empty
        // has to reach the same arm a record stating no name at all does. Routed through
        // CellFonts.NonBlank so that the Normal face and every cell that inherits it apply one test.
        NormalFont.KeyOf(Table(FontRecord.Default with { Name = name })).Family
            .ShouldBe(NormalFont.FallbackFamily);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-11.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_size_FS_06_6_would_refuse_falls_back_rather_than_reaching_the_layout_stage(double sizePt)
    {
        // Rendlio.Model is public API and a FontRecord carrying any of these can be built, so the
        // guard is not theoretical. LayoutInputs.NormalSizePt is not nullable and a non-finite or
        // non-positive size would propagate into every measurement the stage makes.
        NormalFont.SizePtOf(Table(FontRecord.Default with { SizePt = sizePt }))
            .ShouldBe(NormalFont.FallbackSizePt);
    }

    [Fact]
    public void A_null_style_table_is_refused_at_the_boundary()
    {
        Should.Throw<ArgumentNullException>(static () => NormalFont.KeyOf(null!));
        Should.Throw<ArgumentNullException>(static () => NormalFont.SizePtOf(null!));
    }

    /// <summary>
    /// A style table whose Normal font is <paramref name="normal"/>.
    /// </summary>
    /// <param name="normal">The record the workbook's default font slot holds.</param>
    /// <returns>The table.</returns>
    /// <remarks>
    /// No named styles and no named formats, so <c>DefaultFontId</c> resolves to slot 0 — the shape
    /// <see cref="StyleTable.Synthetic"/> already has, with one font substituted in.
    /// </remarks>
    private static StyleTable Table(FontRecord normal) => new(
        cellFormats: [CellFormat.Default],
        namedFormats: [],
        namedStyles: [],
        numberFormats: ImmutableDictionary<int, string>.Empty,
        fonts: [normal],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);
}
