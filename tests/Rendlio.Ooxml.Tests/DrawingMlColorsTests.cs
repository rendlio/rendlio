using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="DrawingMlColors"/> — FS-01 §6.7's DrawingML ladder: the three colour choices §6.7.2
/// gives a reading, the three it reads as literal colours, the four transforms it gives formulas for, and the two
/// it names without one.
/// </summary>
/// <remarks>
/// <para><b>The expected colours are external values, not this code's own output.</b>
/// <c>accent1 = 4472C4</c> under <c>lumMod 60000</c> + <c>lumOff 40000</c> is the Office 2013+
/// theme's "Blue, Accent 1, Lighter 40%", <c>8FAADC</c> — a colour a reader can check against a
/// palette rather than against the helper that produced it. The tint and shade rows are computed
/// from §6.7.2's own formula by hand (half of linear light is <c>255·0.7354 = 188</c>), for the same reason: an
/// assertion that re-ran <see cref="DrawingMlColorTransforms"/> would pass however wrong the
/// transform was.</para>
/// <para><b>The unapplied-transform flag is the point of half of these rows.</b> §6.7 names
/// <c>a:satMod</c> and <c>a:alpha</c> and gives neither a formula, so the colour comes back
/// untransformed <em>and</em> flagged; a reader that dropped either silently would be the
/// deviation FS-00 §3 R2 forbids, and it would look identical to a faithful read from every other
/// assertion here.</para>
/// </remarks>
public sealed class DrawingMlColorsTests
{
    /// <summary>The Office 2013+ theme's accent1, which the "Lighter 40%" expectation is built on.</summary>
    private const uint Accent1 = 0x44_72C4u;

    private static readonly ResolvedTheme Theme = new(
        [
            Rgba.FromRgb(0x00_0000u),
            Rgba.FromRgb(0xFF_FFFFu),
            Rgba.FromRgb(0x44_546Au),
            Rgba.FromRgb(0xE7_E6E6u),
            Rgba.FromRgb(Accent1),
            Rgba.FromRgb(0xED_7D31u),
            null,
            null,
            null,
            null,
            null,
            null,
        ],
        null,
        null);

    [Fact]
    public void An_srgb_colour_is_its_six_hex_digits()
    {
        DrawingMlColor color = Read("""<a:srgbClr val="FF0000"/>""");

        color.Color.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        color.UnappliedTransforms.ShouldBeFalse();
        color.HasColor.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("FF00")]
    [InlineData("FF000000")]
    [InlineData("gggggg")]
    public void An_srgb_colour_that_is_not_six_hex_digits_states_no_colour(string value)
    {
        // The reading FS-01 OPEN-21 records for the same attribute inside a theme slot: the colour
        // named nothing, so nothing is substituted here and the caller applies §6.7 rule 5's
        // context default — which is the caller's, not this type's.
        Read($"""<a:srgbClr val="{value}"/>""").ShouldBe(DrawingMlColor.None);
    }

    [Fact]
    public void A_scheme_colour_resolves_through_the_theme_slot_it_names()
    {
        Read("""<a:schemeClr val="accent1"/>""", Theme).Color.ShouldBe(Rgba.FromRgb(Accent1));
        Read("""<a:schemeClr val="accent2"/>""", Theme).Color.ShouldBe(Rgba.FromRgb(0xED_7D31u));
    }

    [Fact]
    public void The_drawingml_background_and_text_names_are_the_theme_light_and_dark_slots()
    {
        // §6.7.2's dk/lt swap in DrawingML's own vocabulary: bg1 is lt1 and tx1 is dk1, which is
        // the same table the SpreadsheetML @theme index maps through (0 = lt1, 1 = dk1).
        Read("""<a:schemeClr val="bg1"/>""", Theme).Color.ShouldBe(Rgba.FromRgb(0xFF_FFFFu));
        Read("""<a:schemeClr val="lt1"/>""", Theme).Color.ShouldBe(Rgba.FromRgb(0xFF_FFFFu));
        Read("""<a:schemeClr val="tx1"/>""", Theme).Color.ShouldBe(Rgba.FromRgb(0x00_0000u));
        Read("""<a:schemeClr val="dk1"/>""", Theme).Color.ShouldBe(Rgba.FromRgb(0x00_0000u));
        Read("""<a:schemeClr val="bg2"/>""", Theme).Color.ShouldBe(Rgba.FromRgb(0xE7_E6E6u));
        Read("""<a:schemeClr val="tx2"/>""", Theme).Color.ShouldBe(Rgba.FromRgb(0x44_546Au));
    }

    [Theory]
    [InlineData("accent3")]
    [InlineData("phClr")]
    [InlineData("notAName")]
    public void A_scheme_colour_the_theme_cannot_answer_states_no_colour(string value)
    {
        // accent3 is a slot the theme declares nothing for; phClr is a placeholder resolved from a
        // style matrix this module never reads; the third is outside ST_SchemeColorVal. All three
        // fall to §6.7 rule 5 at the caller rather than to a substitution here.
        Read($"""<a:schemeClr val="{value}"/>""", Theme).ShouldBe(DrawingMlColor.None);
    }

    [Fact]
    public void A_scheme_colour_in_a_package_with_no_theme_states_no_colour()
    {
        Read("""<a:schemeClr val="accent1"/>""").ShouldBe(DrawingMlColor.None);
    }

    [Fact]
    public void A_system_colour_resolves_through_the_pinned_table_and_ignores_lastClr()
    {
        // FS-01 OPEN-6, resolved: @val decides and @lastClr is ignored even when present and
        // disagreeing. The decoy is red; windowText is black.
        Read("""<a:sysClr val="windowText" lastClr="FF0000"/>""").Color.ShouldBe(Rgba.FromRgb(0x00_0000u));
        Read("""<a:sysClr val="window"/>""").Color.ShouldBe(Rgba.FromRgb(0xFF_FFFFu));

        // A name the table does carry is the colour §6.7.2 states, not a substitution — the
        // negative half of the theory below, and what keeps its flag from being trivially true.
        Read("""<a:sysClr val="window"/>""").SubstitutedSystemColor.ShouldBeFalse();
    }

    [Theory]
    [InlineData("menuBar")]
    [InlineData("notAName")]
    public void A_system_colour_name_section_6_7_2_does_not_carry_is_substituted_and_says_so(string name)
    {
        // §6.7.2 pins 000000 for an unknown @val and calls the pair "a reported deviation, never a
        // silent one" — but the W2002 that reports it is raised where a THEME SLOT is read, and
        // nothing out here can raise it. So the substitution rides a flag to whoever paints the
        // colour, instead of passing for the colour the file stated (FS-01 OPEN-41 (d), FS-00 §3
        // R2). Black on its own is exactly what a painter cannot tell from windowText.
        //
        // menuBar is a real ST_SystemColorVal token outside §6.7.2's fourteen and notAName is no
        // token at all; §6.7.2 gives the two the same reading and so does this.
        DrawingMlColor color = Read($"""<a:sysClr val="{name}"/>""");

        color.Color.ShouldBe(ThemeColors.UnknownSystemColorFallback);
        color.SubstitutedSystemColor.ShouldBeTrue();
    }

    [Fact]
    public void A_substituted_system_colour_keeps_the_flag_through_its_transforms()
    {
        // The flag is a claim about where the base colour came from, so transforming it does not
        // make the result any more the colour the file asked for. 000000 under tint 50000 is the
        // BCBCBC the arithmetic above pins.
        DrawingMlColor color = Read("""<a:sysClr val="menuBar"><a:tint val="50000"/></a:sysClr>""");

        color.Color.ShouldBe(Rgba.FromRgb(0xBC_BCBCu));
        color.SubstitutedSystemColor.ShouldBeTrue();
    }

    /// <summary>
    /// The three choices that name a colour outright: a preset's web colour, shares of linear light and a
    /// hue with its saturation and its luminance — each as Excel paints it (FS-01 §6.7.2).
    /// </summary>
    [Theory]
    [InlineData("""<a:prstClr val="red"/>""", 0xFF_0000)]
    [InlineData("""<a:prstClr val="dkSeaGreen"/>""", 0x8F_BC8F)]
    [InlineData("""<a:scrgbClr r="100000" g="50000" b="0"/>""", 0xFF_BC00)]
    [InlineData("""<a:hslClr hue="7200000" sat="100000" lum="50000"/>""", 0x00_FF00)]
    public void A_literal_colour_is_the_colour_it_names(string markup, int rgb) =>
        Read(markup).Color.ShouldBe(Rgba.FromRgb((uint)rgb));

    /// <summary>A name outside <c>ST_PresetColorVal</c>, and a choice that states no numbers, name no colour.</summary>
    [Theory]
    [InlineData("""<a:prstClr val="notAColour"/>""")]
    [InlineData("<a:prstClr/>")]
    [InlineData("""<a:scrgbClr r="100000" g="0"/>""")]
    [InlineData("""<a:hslClr sat="100000" lum="50000"/>""")]
    public void A_literal_colour_that_names_nothing_states_no_colour(string markup) =>
        Read(markup).ShouldBe(DrawingMlColor.None);

    [Fact]
    public void A_luminance_pair_is_the_single_formula_section_6_7_2_writes()
    {
        // The Office 2013+ theme's "Blue, Accent 1, Lighter 40%" — 8FAADC — which is what
        // accent1 under lumMod 60000 + lumOff 40000 is called in Excel's own colour picker.
        DrawingMlColor color = Read(
            """<a:schemeClr val="accent1"><a:lumMod val="60000"/><a:lumOff val="40000"/></a:schemeClr>""",
            Theme);

        color.Color.ShouldBe(Rgba.FromRgb(0x8F_AADCu));
        color.UnappliedTransforms.ShouldBeFalse();
    }

    [Fact]
    public void Tint_and_shade_meet_in_the_middle_of_linearised_light()
    {
        // §6.7.2: into linear light by the sRGB curve, tint lin' = lin·t + (1 − t), shade lin' = lin·s, and
        // back by the same curve. At t = s = 0.5 both land on 255·(1.055·0.5^(1/2.4) − 0.055) = 187.5 → BC.
        Read("""<a:srgbClr val="000000"><a:tint val="50000"/></a:srgbClr>""")
            .Color.ShouldBe(Rgba.FromRgb(0xBC_BCBCu));

        Read("""<a:srgbClr val="FFFFFF"><a:shade val="50000"/></a:srgbClr>""")
            .Color.ShouldBe(Rgba.FromRgb(0xBC_BCBCu));
    }

    [Theory]
    [InlineData("""<a:satMod val="150000"/>""")]
    [InlineData("""<a:alpha val="150000"/>""")]
    [InlineData("""<a:hueMod val="120000"/>""")]
    [InlineData("""<a:gray/>""")]
    public void A_transform_with_no_formula_is_carried_on_the_flag_and_never_applied(string transform)
    {
        // §6.7 names satMod and gives it no formula, an alpha above the whole is no share of it, and the
        // other two it does not name at all. All four leave the colour where it was AND say so, which is
        // what lets the module that paints it report the deviation (FS-00 §3 R2, FS-01 OPEN-41 (a)).
        DrawingMlColor color = Read($"""<a:srgbClr val="FF0000">{transform}</a:srgbClr>""");

        color.Color.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        color.UnappliedTransforms.ShouldBeTrue();
    }

    [Fact]
    public void A_transform_whose_value_is_outside_its_type_is_carried_rather_than_clamped()
    {
        // ST_PositiveFixedPercentage runs 0–100000. A value outside it names no factor, and
        // clamping would paint a colour the file did not ask for and say nothing about it.
        DrawingMlColor color = Read("""<a:srgbClr val="FF0000"><a:tint val="150000"/></a:srgbClr>""");

        color.Color.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        color.UnappliedTransforms.ShouldBeTrue();
    }

    [Fact]
    public void Transforms_apply_in_document_order()
    {
        // Document order is the only order the file itself offers, and §6.7 states none (FS-01
        // OPEN-41 (b)). The two extremes make the claim exact rather than approximate: tint 0 takes
        // every channel to white (lin' = 1) and shade 0 takes every channel to black (lin' = 0), so
        // the pair composes to whichever came last — with no rounding anywhere in the arithmetic.
        Read("""<a:srgbClr val="FF0000"><a:tint val="0"/><a:shade val="0"/></a:srgbClr>""")
            .Color.ShouldBe(Rgba.FromRgb(0x00_0000u));

        Read("""<a:srgbClr val="FF0000"><a:shade val="0"/><a:tint val="0"/></a:srgbClr>""")
            .Color.ShouldBe(Rgba.FromRgb(0xFF_FFFFu));
    }

    [Fact]
    public void The_flag_is_never_set_on_a_colour_that_resolved_to_nothing()
    {
        // A caller reading the flag on an absent colour would be reading a claim about a colour
        // that is not there.
        Read("""<a:prstClr val="none"><a:alpha val="50000"/></a:prstClr>""").ShouldBe(DrawingMlColor.None);
    }

    [Fact]
    public void ReadFirst_takes_the_first_colour_inside_a_wrapper()
    {
        ReadFirst("""<a:solidFill><a:srgbClr val="00FF00"/></a:solidFill>""")
            .Color.ShouldBe(Rgba.FromRgb(0x00_FF00u));

        // Two colours where the schema admits one: the first wins, which makes the reading a
        // decision rather than an accident of which child the loop saw last.
        ReadFirst("""<a:solidFill><a:srgbClr val="00FF00"/><a:srgbClr val="0000FF"/></a:solidFill>""")
            .Color.ShouldBe(Rgba.FromRgb(0x00_FF00u));

        // The first colour ELEMENT, not the first that resolves: a name outside the type IS this
        // wrapper's colour choice. Reading past it would make which colour a wrapper states depend on
        // which of them this module can resolve.
        ReadFirst("""<a:solidFill><a:prstClr val="none"/><a:srgbClr val="FF0000"/></a:solidFill>""")
            .ShouldBe(DrawingMlColor.None);
    }

    /// <summary>
    /// §6.7: an <c>a:alpha</c> is the colour's own alpha, whatever stands beside it and in whichever order —
    /// as Excel writes it into a PDF, where 40 % is an opacity of 0.4.
    /// </summary>
    [Theory]
    [InlineData("""<a:alpha val="40000"/>""", 0xFF0000, 0x66)]
    [InlineData("""<a:alpha val="0"/>""", 0xFF0000, 0x00)]
    [InlineData("""<a:alpha val="50000"/><a:shade val="50000"/>""", 0xBA0000, 0x80)]
    [InlineData("""<a:shade val="50000"/><a:alpha val="50000"/>""", 0xBA0000, 0x80)]
    public void An_alpha_is_the_colours_own(string transforms, int rgb, int alpha)
    {
        DrawingMlColor color = Read($"""<a:srgbClr val="FF0000">{transforms}</a:srgbClr>""");

        color.Color.ShouldBe(new Rgba(((uint)rgb << 8) | (uint)alpha));
        color.UnappliedTransforms.ShouldBeFalse();
    }

    [Fact]
    public void ReadFirst_on_a_colour_element_reads_that_colour()
    {
        ReadFirst("""<a:srgbClr val="00FF00"><a:alpha val="50000"/></a:srgbClr>""")
            .ShouldBe(
                new DrawingMlColor(
                    new Rgba(0x00FF_0080u),
                    UnappliedTransforms: false,
                    SubstitutedSystemColor: false));
    }

    [Fact]
    public void ReadFirst_on_an_element_with_no_colour_states_none()
    {
        ReadFirst("<a:noFill/>").ShouldBe(DrawingMlColor.None);
        ReadFirst("<a:effectLst><a:outerShdw/></a:effectLst>").ShouldBe(DrawingMlColor.None);
    }

    [Fact]
    public void A_colour_outside_the_DrawingML_namespace_is_not_a_colour()
    {
        // The type dispatches on namespace as well as name: a c:srgbClr would be markup in the
        // chart's own namespace, which states nothing about a fill.
        ReadFirst("""<a:solidFill><c:srgbClr val="00FF00"/></a:solidFill>""").ShouldBe(DrawingMlColor.None);
    }

    [Fact]
    public void Every_scheme_token_the_format_declares_maps_to_a_slot_or_to_none()
    {
        // ST_SchemeColorVal's sixteen tokens, of which phClr is the one that addresses no slot.
        string[] tokens =
        [
            "bg1", "tx1", "bg2", "tx2",
            "accent1", "accent2", "accent3", "accent4", "accent5", "accent6",
            "hlink", "folHlink",
            "dk1", "lt1", "dk2", "lt2",
        ];

        foreach (string token in tokens)
        {
            DrawingMlColors.SlotFor(token).ShouldNotBeNull(token);
        }

        DrawingMlColors.SlotFor("phClr").ShouldBeNull();
        DrawingMlColors.SlotFor("bG1").ShouldBeNull("the token is case-sensitive");
    }

    [Fact]
    public void The_six_colour_choices_are_the_ones_the_format_declares()
    {
        foreach (string element in new[] { "srgbClr", "schemeClr", "sysClr", "prstClr", "scrgbClr", "hslClr" })
        {
            DrawingMlColors.IsColorElement(element).ShouldBeTrue(element);
        }

        DrawingMlColors.IsColorElement("solidFill").ShouldBeFalse();
        DrawingMlColors.IsColorElement("tint").ShouldBeFalse();
    }

    [Fact]
    public void The_reader_is_left_on_the_element_it_was_given()
    {
        // The end-tag contract every reader in this repo keeps: a caller's own walk continues with
        // the next sibling, so a helper that over-read would swallow one.
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(Wrap(
            """<a:solidFill><a:srgbClr val="00FF00"/></a:solidFill><a:ln w="12700"/>""")));
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, "part.xml");

        Position(reader);
        DrawingMlColors.ReadFirst(reader, null).Color.ShouldBe(Rgba.FromRgb(0x00_FF00u));

        // The next element node is the sibling, not something inside the fill.
        while (reader.Read() && reader.NodeType != XmlNodeType.Element)
        {
        }

        reader.LocalName.ShouldBe("ln");
    }

    [Fact]
    public void The_arguments_are_checked_at_the_boundary()
    {
        // One arm per parameter of each member, and the ParamName asserted — the reading
        // ChartPartsTests and MediaPartsTests both take. `theme` is deliberately absent from this
        // list: a package with no theme part is the normal case, not an error (FS-01 §6.7 rule 5),
        // and the rows above measure what it resolves to.
        Should.Throw<ArgumentNullException>(() => DrawingMlColors.IsColorElement(null!))
            .ParamName.ShouldBe("localName");
        Should.Throw<ArgumentNullException>(() => DrawingMlColors.SlotFor(null!))
            .ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => DrawingMlColors.Read(null!, Theme))
            .ParamName.ShouldBe("reader");
        Should.Throw<ArgumentNullException>(() => DrawingMlColors.ReadFirst(null!, Theme))
            .ParamName.ShouldBe("reader");

        // Both readers take a null theme, which is the arm the ladder's "resolves to nothing"
        // rule is written against.
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(Wrap("""<a:srgbClr val="00FF00"/>""")));
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, "part.xml");

        Position(reader);
        Should.NotThrow(() => DrawingMlColors.Read(reader, null));
    }

    [Fact]
    public void A_negative_percentage_transform_is_read_invariantly()
    {
        // The one culture-sensitive spelling this ladder has, and not an obvious one. `Percentage`
        // parses with NumberStyles.AllowLeadingSign, and a leading sign is read through the CURRENT
        // culture's NegativeSign unless the parse names the invariant one. `a:lumMod`/`a:lumOff`
        // carry ST_Percentage, which — unlike the ST_PositiveFixedPercentage of `a:tint`/`a:shade`,
        // rejected below zero a few rows above — admits a negative value, and the reader applies it.
        //
        // So this is the row a leaked culture fails. The positive spellings every other row uses
        // (`lumMod val="60000"`) carry no sign and no separator and would pass under any culture at
        // all — which is why "the ladder parses integers, so it has no culture exposure" is not a
        // safe reading of this file, and why the row is written against the signed spelling.
        DrawingMlColor ambient = Read(NegativeLuminanceOffset, Theme);
        DrawingMlColor hostile = UnderAForeignNegativeSign(() => Read(NegativeLuminanceOffset, Theme));

        hostile.ShouldBe(ambient);

        // §6.7.2 by hand over accent1 = 4472C4, the standard this class holds its other transform
        // rows to: L = 0.5176471, S = 0.5203252, H = 218.4375°. A lumOff of -30000 takes L to
        // 0.2176471, and steps 3-4 re-encode that as (27, 47, 84).
        hostile.Color.ShouldBe(Rgba.FromRgb(0x1B_2F54u));

        // The second half of the damage, separately observable: a @val the parse refuses states no
        // factor, so the colour comes back untransformed AND flagged. A culture leak would therefore
        // put FS-00 §3 R2's reportable deviation on a file that contains no deviation, purely
        // because of the locale the consumer's process happens to run under.
        hostile.UnappliedTransforms.ShouldBeFalse();

        // The control that keeps the two assertions above from passing on a read that ignored the
        // element outright: the transform really did move the colour.
        hostile.Color.ShouldNotBe(Rgba.FromRgb(Accent1));
    }

    /// <summary>accent1 under a negative <c>ST_Percentage</c> luminance offset.</summary>
    private const string NegativeLuminanceOffset =
        """<a:schemeClr val="accent1"><a:lumOff val="-30000"/></a:schemeClr>""";

    /// <summary>Runs a read under a culture that spells the negative sign differently.</summary>
    /// <typeparam name="T">What the read produces.</typeparam>
    /// <param name="body">The read.</param>
    /// <returns>What <paramref name="body"/> returned.</returns>
    /// <remarks>
    /// A clone rather than one of the named cultures <c>LimitsSurfaceTests</c> forces: every locale
    /// ICU actually ships spells the negative sign either <c>-</c>, which would make this row
    /// vacuous, or a codepoint that moves with the ICU version on the box, which would make it
    /// unstable. The clone states the one difference the row is about and behaves identically on
    /// this box and on the Linux runner.
    /// </remarks>
    private static T UnderAForeignNegativeSign<T>(Func<T> body)
    {
        var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostile.NumberFormat.NegativeSign = "!";

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = hostile;

            // Non-vacuity, asserted rather than assumed: without this, "the reader is invariant"
            // and "the culture was never hostile" produce the same green.
            int.TryParse("-30000", NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out _)
                .ShouldBeFalse("the hostile culture must reject the invariant spelling");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>Wraps a colour element in a root that declares both namespaces the tests use.</summary>
    private static string Wrap(string markup) =>
        $"""<root xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:c="{OoxmlNamespaces.Chart}">{markup}</root>""";

    /// <summary>Advances a reader to the first element inside the wrapper root.</summary>
    private static void Position(XmlReader reader)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1)
            {
                return;
            }
        }

        throw new InvalidOperationException("The markup has no element inside its root.");
    }

    private static DrawingMlColor Read(string markup, ResolvedTheme? theme = null) =>
        Over(markup, reader => DrawingMlColors.Read(reader, theme));

    private static DrawingMlColor ReadFirst(string markup, ResolvedTheme? theme = null) =>
        Over(markup, reader => DrawingMlColors.ReadFirst(reader, theme));

    /// <summary>
    /// Runs a read over markup through the hardened reader rather than a bare
    /// <see cref="XmlReader"/>, so the rows are measured through the FS-12 §4 settings the engine
    /// really applies.
    /// </summary>
    private static DrawingMlColor Over(string markup, Func<XmlReader, DrawingMlColor> read)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(Wrap(markup)));
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, "part.xml");

        Position(reader);
        return read(reader);
    }
}
