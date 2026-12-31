using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="ColorReader"/>: the seam where FS-01 §6.7's substitutions become report entries.
/// </summary>
/// <remarks>
/// The arithmetic is <c>Rendlio.Model</c>'s and is tested there. What is under test here is FS-00
/// §3's "no silent approximation" as a mapping — every deviation the resolver can return reaches a
/// warning code from FS-01's table, with the FS wording, at the place the markup was read.
/// </remarks>
public sealed class ColorReaderTests
{
    private const string Element = "font/color";

    private static readonly ReportLocation Location = ReportLocation.ForObject(null, "xl/styles.xml");

    private static readonly ResolvedTheme Theme = new(
        [
            Rgba.FromRgb(0x00_0000u),
            Rgba.FromRgb(0xFF_FFFFu),
            Rgba.FromRgb(0x44_546Au),
            Rgba.FromRgb(0xE7_E6E6u),
            Rgba.FromRgb(0x44_72C4u),
            null,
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
    public void The_five_attributes_are_lifted_off_the_element_by_local_name()
    {
        // All five are unqualified in SpreadsheetML, and the reader must not pick up a same-named
        // attribute from another namespace — hence the x14ac decoy.
        ColorAttributes attributes = Attributes(
            """<color auto="0" rgb="FF112233" theme="4" tint="-0.25" indexed="8" x14ac:rgb="FFFF0000"/>""");

        attributes.ShouldBe(new ColorAttributes("0", "FF112233", "4", "-0.25", "8"));
    }

    [Fact]
    public void An_element_with_no_attributes_lifts_five_nulls()
    {
        Attributes("<color/>").ShouldBe(ColorAttributes.None);
    }

    [Fact]
    public void A_faithful_colour_records_no_warning()
    {
        CompatibilityReport report = Read(new ColorAttributes(null, "FF112233", null, null, null), out Rgba color);

        color.ShouldBe(Rgba.FromRgb(0x11_2233u));
        report.Warnings.ShouldBeEmpty();

        // Rules 1, 2 and 5 belong to neither colour feature: a literal @rgb is neither the palette
        // nor the theme, and recording it under either would inflate a published count.
        report.Features.ShouldBeEmpty();
    }

    /// <summary>
    /// Every deviation <see cref="ColorResolver"/> can return, with the code FS-01 assigns it.
    /// Spelled as raw attributes so no arm of the mapping is reachable only through a helper that
    /// might itself be wrong.
    /// </summary>
    [Theory]
    [InlineData(null, "#112233", null, null, null, ParseWarnings.InvalidColour)]
    [InlineData(null, null, "12", null, null, ParseWarnings.InvalidColour)]
    [InlineData(null, null, "5", null, null, ParseWarnings.InvalidColour)]
    [InlineData(null, null, null, null, "two", ParseWarnings.InvalidColour)]
    [InlineData(null, null, null, null, "66", ParseWarnings.IndexedColourOutOfPalette)]
    [InlineData("True", null, null, null, null, ParseWarnings.UnknownEnumValue)]
    [InlineData(null, null, "4", "2", null, ParseWarnings.UnknownEnumValue)]
    public void Every_deviation_reaches_the_code_FS_01_assigns_it(
        string? auto,
        string? rgb,
        string? theme,
        string? tint,
        string? indexed,
        string code)
    {
        CompatibilityReport report = Read(new ColorAttributes(auto, rgb, theme, tint, indexed), out _);

        report.Warnings.Select(static warning => warning.Code).ShouldContain(code);
        report.Warnings.ShouldAllBe(static warning => warning.Severity == WarningSeverity.Warn);
        report.Warnings.ShouldAllBe(warning => warning.Location == Location);
    }

    [Fact]
    public void W2002_names_the_element_the_caller_supplied_and_never_the_value()
    {
        // FS-09 §5 forbids a report entry from quoting the offending markup, so the message names
        // the place. The value below would be recognisable if it leaked.
        CompatibilityReport report = Read(
            new ColorAttributes(null, "DEADBEEFDEADBEEF", null, null, null),
            out _,
            element: "patternFill/bgColor",
            context: ColorContext.FillBackground);

        ReportWarning warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(ParseWarnings.InvalidColour);
        warning.Message.ShouldBe("Invalid colour on patternFill/bgColor; default substituted.");
        warning.Message.ShouldNotContain("DEADBEEF");
    }

    [Fact]
    public void W2005_quotes_the_index_because_FS_01s_template_asks_for_it()
    {
        CompatibilityReport report = Read(new ColorAttributes(null, null, null, null, "66"), out Rgba color);

        color.ShouldBe(Rgba.Black);
        report.Warnings.ShouldHaveSingleItem().Message.ShouldBe("Indexed colour 66 out of palette; default used.");
    }

    [Fact]
    public void W2010_names_the_attribute_path_under_the_element()
    {
        CompatibilityReport report = Read(new ColorAttributes("True", null, "4", "9", null), out Rgba color);

        // Both additive deviations at once, which is the reason the deviations are flags: neither
        // ends the ladder, so the theme slot still resolves untinted.
        color.ShouldBe(Rgba.FromRgb(0x44_72C4u));
        report.Warnings.Select(static warning => warning.Message).ShouldBe(
            [
                "Unknown enum value 'True' on font/color/@auto; default used.",
                "Unknown enum value '9' on font/color/@tint; default used.",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void A_theme_colour_is_recorded_against_F_STY_colors_theme()
    {
        CompatibilityReport report = Read(new ColorAttributes(null, null, "4", "-0.25", null), out Rgba color);

        color.ShouldBe(Rgba.FromRgb(0x2F, 0x55, 0x97));
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_STY_ColorsTheme);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Detail.ShouldBeNull();
        entry.Locations.ShouldHaveSingleItem().ShouldBe(Location);
    }

    [Fact]
    public void An_indexed_colour_is_recorded_against_F_STY_colors_indexed()
    {
        CompatibilityReport report = Read(new ColorAttributes(null, null, null, null, "2"), out Rgba color);

        color.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_STY_ColorsIndexed);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
    }

    [Theory]
    [InlineData("12", null, Features.F_STY_ColorsTheme, null)]
    [InlineData("5", null, Features.F_STY_ColorsTheme, null)]
    [InlineData("4", "2", Features.F_STY_ColorsTheme, null)]
    [InlineData(null, null, Features.F_STY_ColorsIndexed, "66")]
    [InlineData(null, null, Features.F_STY_ColorsIndexed, "two")]
    public void A_substituted_colour_is_approximated_with_the_shared_detail(
        string? theme,
        string? tint,
        string featureId,
        string? indexed)
    {
        // §7's status policy: rendered inexactly is `approximated`, not `unsupported` — the cell
        // still paints, in the wrong colour, and that is what the report has to say.
        CompatibilityReport report = Read(new ColorAttributes(null, null, theme, tint, indexed), out _);

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(featureId);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldBe(
            string.Equals(featureId, Features.F_STY_ColorsTheme, StringComparison.Ordinal)
                ? ColorReader.ThemeColorSubstituted
                : ColorReader.IndexedColorSubstituted);
    }

    [Theory]
    [InlineData(null, "2", Features.F_STY_ColorsIndexed)]
    [InlineData("4", null, Features.F_STY_ColorsTheme)]
    public void A_malformed_auto_beside_a_colour_that_resolved_exactly_does_not_demote_the_feature(
        string? theme,
        string? indexed,
        string featureId)
    {
        // <color auto="True" indexed="2"/> resolves to exactly the FF0000 the file asks for: @auto
        // is outside xsd:boolean's case-sensitive lexical space, so OPEN-19's reading takes the
        // schema default (false) and the ladder carries on to rule 4, which is faithful. The @auto
        // problem is real and is reported — W2010, naming the attribute — but it is not a colour
        // deviation.
        //
        // §7's status policy has three arms and this occurrence belongs to none of the demoting
        // ones: nothing is unsupported and nothing is "rendered inexactly". Recording the feature
        // as `approximated` also attaches ColorReader's shared detail, which then STATES something
        // that did not happen — that the index was outside §6.7.1's 0-65 or was no index, and that
        // the context default applied. A compatibility report is the product's deliverable
        // (FS-09), so a sentence in it that contradicts the resolved colour is a defect and not a
        // rounding of one. Contrast MalformedTint, which correctly demotes: there the colour
        // really does render untinted.
        CompatibilityReport report = Read(new ColorAttributes("True", null, theme, null, indexed), out Rgba color);

        color.ShouldBe(theme is null ? Rgba.FromRgb(0xFF_0000u) : Rgba.FromRgb(0x44_72C4u));
        report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(ParseWarnings.UnknownEnumValue);

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(featureId);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Detail.ShouldBeNull();
    }

    [Fact]
    public void A_malformed_auto_beside_a_colour_that_did_not_resolve_still_demotes_it()
    {
        // The other side of the line above, so the fix for it cannot go too far: when a terminal
        // deviation fires as well, the feature is still `approximated` and still carries the
        // detail. Here @indexed="66" is outside §6.7.1's 0-65, so the context default applied and
        // the shared sentence is true.
        CompatibilityReport report = Read(new ColorAttributes("True", null, null, null, "66"), out Rgba color);

        color.ShouldBe(Rgba.Black);
        report.Warnings.Select(static warning => warning.Code)
            .ShouldBe([ParseWarnings.UnknownEnumValue, ParseWarnings.IndexedColourOutOfPalette], ignoreOrder: true);

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_STY_ColorsIndexed);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldBe(ColorReader.IndexedColorSubstituted);
    }

    [Fact]
    public void Every_deviation_is_classified_as_substituting_or_not()
    {
        // ColorReader.Substituted is what decides the feature status, and it is spelled as a list
        // of six rather than as "everything but MalformedAuto" — so a deviation added to the enum
        // later would land in neither bucket and silently take `rendered` whatever it did to the
        // colour. This makes that a red test instead of a quiet mis-report.
        ColorDeviations declared = ColorDeviations.None;
        foreach (ColorDeviations deviation in Enum.GetValues<ColorDeviations>())
        {
            declared |= deviation;
        }

        (ColorReader.Substituted | ColorDeviations.MalformedAuto).ShouldBe(declared);

        // The one exception, and the one that looks like it but is not: a malformed @auto leaves
        // the resolved colour alone, while a malformed @tint renders the slot untinted.
        ColorReader.Substituted.HasFlag(ColorDeviations.MalformedAuto).ShouldBeFalse();
        ColorReader.Substituted.HasFlag(ColorDeviations.MalformedTint).ShouldBeTrue();
    }

    [Fact]
    public void Occurrences_of_one_feature_aggregate_with_one_detail()
    {
        // ReportBuilder keeps the FIRST non-null detail per (id, status), so two wordings would
        // make which one survives depend on read order. Both readers therefore use one sentence.
        var report = new ReportBuilder(GuardedRun.Messages);
        for (int repeat = 0; repeat < 3; repeat++)
        {
            ColorReader.Read(
                new ColorAttributes(null, null, "12", null, null),
                ColorContext.TextOrBorder,
                Theme,
                IndexedPalette.Default,
                report,
                Element,
                Location);
        }

        FeatureEntry entry = Seal(report).Features.ShouldHaveSingleItem();
        entry.Count.ShouldBe(3);
        entry.Detail.ShouldBe(ColorReader.ThemeColorSubstituted);
    }

    [Theory]
    [InlineData("<color/>", FontColorKind.Automatic)]
    [InlineData("<color auto=\"1\"/>", FontColorKind.Automatic)]
    [InlineData("<color indexed=\"64\"/>", FontColorKind.SystemText)]
    [InlineData("<color indexed=\"8\"/>", FontColorKind.Indexed)]
    [InlineData("<color theme=\"1\"/>", FontColorKind.ThemeText)]
    [InlineData("<color theme=\"1\" tint=\"0.5\"/>", FontColorKind.Theme)]
    [InlineData("<color theme=\"4\"/>", FontColorKind.Theme)]
    [InlineData("<color rgb=\"FF000000\"/>", FontColorKind.Stated)]
    public void One_black_is_not_another_where_a_table_colours_its_text(string element, FontColorKind kind)
    {
        // Measured in Excel 16.0.20625, fixture STY/table-style-first-font (§6.9).
        ColorReader.KindOf(Attributes(element)).ShouldBe(kind);
    }

    [Fact]
    public void An_absent_colour_element_is_the_context_default_and_says_nothing()
    {
        // §6.5's omitted fgColor/bgColor. Not a deviation: the FS states these defaults, so there
        // is nothing to report.
        Read(ColorAttributes.None, out Rgba text).Warnings.ShouldBeEmpty();
        Read(ColorAttributes.None, out Rgba fill, context: ColorContext.FillBackground).Warnings.ShouldBeEmpty();

        text.ShouldBe(Rgba.Black);
        fill.ShouldBe(Rgba.White);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        var report = new ReportBuilder(GuardedRun.Messages);

        Should.Throw<ArgumentNullException>(() => ColorReader.Attributes(null!));
        Should.Throw<ArgumentNullException>(() => ColorReader.Read(
            ColorAttributes.None, ColorContext.TextOrBorder, Theme, null!, report, Element, Location));
        Should.Throw<ArgumentNullException>(() => ColorReader.Read(
            ColorAttributes.None, ColorContext.TextOrBorder, Theme, IndexedPalette.Default, null!, Element, Location));
        Should.Throw<ArgumentNullException>(() => ColorReader.Read(
            ColorAttributes.None, ColorContext.TextOrBorder, Theme, IndexedPalette.Default, report, null!, Location));
        Should.Throw<ArgumentNullException>(() => ColorReader.Read(
            ColorAttributes.None, ColorContext.TextOrBorder, Theme, IndexedPalette.Default, report, Element, null!));
    }

    private static CompatibilityReport Read(
        ColorAttributes attributes,
        out Rgba color,
        string element = Element,
        ColorContext context = ColorContext.TextOrBorder)
    {
        var report = new ReportBuilder(GuardedRun.Messages);
        color = ColorReader.Read(attributes, context, Theme, IndexedPalette.Default, report, element, Location);
        return Seal(report);
    }

    /// <summary>
    /// Seals with a <see cref="ReportMode.Diagnose"/> envelope. FS-09 §3 keeps
    /// <see cref="FeatureStatus.Rendered"/> entries out of a convert-mode report, so a faithfully
    /// resolved theme or indexed colour would be recorded and then filtered — and every assertion
    /// about it would pass while proving nothing.
    /// </summary>
    private static CompatibilityReport Seal(ReportBuilder report) =>
        report.Build(GuardedRun.Envelope([], TerminalCondition.None) with { Mode = ReportMode.Diagnose });

    /// <summary>
    /// Lifts the attributes off one element, read through the guarded reader the styles parser will
    /// use — so the namespace handling under test is the real one and not a stub's.
    /// </summary>
    private static ColorAttributes Attributes(string element)
    {
        string xml = $"""<styleSheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:x14ac="{OoxmlNamespaces.SpreadsheetMlAc}">{element}</styleSheet>""";

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader reader = GuardedXml.CreateReader(stream, governor, "xl/styles.xml");

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.LocalName, "color", StringComparison.Ordinal))
            {
                return ColorReader.Attributes(reader);
            }
        }

        throw new InvalidOperationException("The probe markup carries no color element.");
    }
}
