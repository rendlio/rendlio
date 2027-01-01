using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §6.5 through the real reader: <c>patternFill</c> and <c>gradientFill</c> against
/// hand-built style parts, the W2003/W2004 decisions, and every reading <b>OPEN-29</b> records.
/// </summary>
/// <remarks>
/// The arithmetic itself is <c>Rendlio.Model.Tests.FillsTests</c>'s subject. What is asserted here
/// is what the markup means, which colours reach the model, and what the report says — the three
/// things a reader can get wrong without the arithmetic ever being consulted.
/// </remarks>
public sealed class FillReaderTests
{
    /// <summary>The pair <c>STY/pattern-fills-all</c> uses: orange over azure.</summary>
    private const string Colors = """<fgColor rgb="FFFF8000"/><bgColor rgb="FF0040FF"/>""";

    /// <summary>
    /// One <c>cellStyleXfs</c> record, so the <c>xfId="0"</c> every <c>cellXfs</c> entry carries
    /// addresses something and no W2007 lands in the warning assertions below (FS-01 §6.2).
    /// </summary>
    private const string NamedFormats =
        """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""";

    /// <summary>
    /// One <c>fill</c> exercising every number §6.5 reads: <c>@degree</c>, the four insets and two
    /// stop positions, each written with a fraction no locale-sensitive parse survives.
    /// </summary>
    private const string CultureGradient =
        """<fill><gradientFill type="linear" degree="45.5" left="0.125" right="0.25" top="0.375" bottom="0.625">"""
        + """<stop position="0.25"><color rgb="FF000000"/></stop>"""
        + """<stop position="0.75"><color rgb="FFFFFFFF"/></stop></gradientFill></fill>""";

    private static readonly Rgba Orange = Rgba.FromRgb(0xFF, 0x80, 0x00);
    private static readonly Rgba Azure = Rgba.FromRgb(0x00, 0x40, 0xFF);

    /// <summary>Every <c>ST_PatternType</c> spelling, with the enum member §6.5 maps it to.</summary>
    public static TheoryData<string, PatternType> Spellings =>
        new()
        {
            { "none", PatternType.None },
            { "solid", PatternType.Solid },
            { "gray0625", PatternType.Gray0625 },
            { "gray125", PatternType.Gray125 },
            { "lightGray", PatternType.LightGray },
            { "mediumGray", PatternType.MediumGray },
            { "darkGray", PatternType.DarkGray },
            { "lightHorizontal", PatternType.LightHorizontal },
            { "lightVertical", PatternType.LightVertical },
            { "lightDown", PatternType.LightDown },
            { "lightUp", PatternType.LightUp },
            { "lightGrid", PatternType.LightGrid },
            { "lightTrellis", PatternType.LightTrellis },
            { "darkHorizontal", PatternType.DarkHorizontal },
            { "darkVertical", PatternType.DarkVertical },
            { "darkDown", PatternType.DarkDown },
            { "darkUp", PatternType.DarkUp },
            { "darkGrid", PatternType.DarkGrid },
            { "darkTrellis", PatternType.DarkTrellis },
        };

    [Theory]
    [MemberData(nameof(Spellings))]
    public void Every_spelling_maps_to_its_own_pattern_and_quotes_itself_in_W2003(
        string spelling,
        PatternType expected)
    {
        StyleRunResult run = Read($"""<fill><patternFill patternType="{spelling}">{Colors}</patternFill></fill>""");

        Pattern(run, 0).Type.ShouldBe(expected);

        // The name W2003 quotes has to be the file's own vocabulary — an enum member name leaking
        // into the message would name something no @patternType can carry.
        if (PatternFills.IsApproximated(expected))
        {
            run.Warning(ParseWarnings.PatternFillApproximated).Message.ShouldBe(
                $"Pattern fill '{spelling}' approximated as coverage blend.");
        }
        else
        {
            run.Has(ParseWarnings.PatternFillApproximated).ShouldBeFalse();
        }
    }

    [Fact]
    public void The_nineteen_spellings_are_all_of_them_and_each_is_distinct()
    {
        // Guards the theory above from going stale in either direction: a PatternType added without
        // a spelling, or two spellings mapped onto one member.
        PatternType[] mapped = [.. Spellings.Select(row => (PatternType)row[1]!)];

        mapped.Length.ShouldBe(19);
        mapped.Distinct().Count().ShouldBe(19);
        mapped.ShouldBe(Enum.GetValues<PatternType>(), ignoreOrder: true);
    }

    [Fact]
    public void An_absent_patternType_is_none()
    {
        // §6.5 states it: "@patternType (default `none` when the attribute is absent)".
        StyleRunResult run = Read($"<fill><patternFill>{Colors}</patternFill></fill>");

        Fill.Pattern fill = Pattern(run, 0);
        fill.Type.ShouldBe(PatternType.None);
        fill.M1Solid.ShouldBeNull();

        // The colours are still parsed and still resolved — §6.5 ignores them when painting, which
        // is not the same as discarding them from the model.
        fill.Foreground.ShouldBe(Orange);
        fill.Background.ShouldBe(Azure);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_patternType_takes_W2010_and_the_absent_default()
    {
        // A name ST_PatternType does not contain names no pattern, and §6.5 gives the attribute no
        // other default — so OPEN-19's reading applies the one an absent attribute takes (OPEN-29).
        StyleRunResult run = Read($"""<fill><patternFill patternType="checkerboard">{Colors}</patternFill></fill>""");

        Pattern(run, 0).Type.ShouldBe(PatternType.None);
        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldBe(
            "Unknown enum value 'checkerboard' on patternFill/@patternType; default used.");

        // No W2003: nothing was approximated, because the file named no pattern to approximate.
        run.Has(ParseWarnings.PatternFillApproximated).ShouldBeFalse();
    }

    [Fact]
    public void A_fill_with_no_child_at_all_is_a_none_pattern_and_says_nothing()
    {
        // An element present but empty equalling the default is the reading §6.2 already takes for
        // `alignment` and `protection`, so there is nothing to report (OPEN-29).
        StyleRunResult run = Read("<fill/>", "<fill></fill>");

        run.Table.Fills.Count.ShouldBe(2);
        foreach (int index in (int[])[0, 1])
        {
            Fill.Pattern fill = Pattern(run, index);
            fill.Type.ShouldBe(PatternType.None);
            fill.Foreground.ShouldBe(Rgba.Black);
            fill.Background.ShouldBe(Rgba.White);
        }

        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_fill_declaring_both_children_keeps_the_first_and_consumes_the_second()
    {
        // CT_Fill is a choice, so this is schema-invalid markup. First-wins is the convention this
        // project already uses for a slot the format admits exactly once (OPEN-29). Both orders are
        // asserted, because "first" has to mean document order and not "the pattern one".
        Fill patternFirst = Read(
                $"""<fill><patternFill patternType="solid">{Colors}</patternFill><gradientFill><stop position="0"><color rgb="FF00FF00"/></stop></gradientFill></fill>""")
            .Table.Fills[0];

        patternFirst.ShouldBeOfType<Fill.Pattern>().M1Solid.ShouldBe(Orange);

        StyleRunResult gradientFirst = Read(
            $"""<fill><gradientFill><stop position="0"><color rgb="FF00FF00"/></stop></gradientFill><patternFill patternType="solid">{Colors}</patternFill></fill>""");

        gradientFirst.Table.Fills[0].ShouldBeOfType<Fill.Gradient>()
            .M1Solid
            .ShouldBe(Rgba.FromRgb(0x00, 0xFF, 0x00));

        // And the loser is consumed rather than half-read: exactly one fill, and only the winner's
        // warning.
        gradientFirst.Table.Fills.Count.ShouldBe(1);
        gradientFirst.Count(ParseWarnings.GradientFillApproximated).ShouldBe(1);
        gradientFirst.Has(ParseWarnings.PatternFillApproximated).ShouldBeFalse();
    }

    [Fact]
    public void A_solid_fill_carrying_only_a_bgColor_paints_black()
    {
        // §6.5's headline trap, and the one real-world shape a producer gets wrong: the omitted
        // fgColor takes the black default and bgColor is NOT substituted for it. Excel's object
        // model reports white here; its print paints black, and the print governs (OPEN-7).
        StyleRunResult run = Read("""<fill><patternFill patternType="solid"><bgColor rgb="FFFF0000"/></patternFill></fill>""");

        Fill.Pattern fill = Pattern(run, 0);
        fill.Foreground.ShouldBe(Rgba.Black);
        fill.Background.ShouldBe(Rgba.FromRgb(0xFF, 0x00, 0x00));
        fill.M1Solid.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void An_omitted_fgColor_is_black_and_an_omitted_bgColor_is_white()
    {
        // §6.5's two defaults, on a pattern where both are visible in the blend rather than one
        // being ignored (OPEN-7). darkGray is c = 0.5, so each channel is the mean.
        StyleRunResult run = Read(
            """<fill><patternFill patternType="darkGray"><fgColor rgb="FF00FF00"/></patternFill></fill>""",
            """<fill><patternFill patternType="darkGray"><bgColor rgb="FFFF0000"/></patternFill></fill>""",
            """<fill><patternFill patternType="darkGray"/></fill>""");

        // fg green over the white default: (0+255)/2, (255+255)/2, (0+255)/2.
        Pattern(run, 0).Background.ShouldBe(Rgba.White);
        Pattern(run, 0).M1Solid.ShouldBe(Rgba.FromRgb(0x80, 0xFF, 0x80));

        // the black default over bg red: (0+255)/2, 0, 0.
        Pattern(run, 1).Foreground.ShouldBe(Rgba.Black);
        Pattern(run, 1).M1Solid.ShouldBe(Rgba.FromRgb(0x80, 0x00, 0x00));

        // both defaults: mid grey.
        Pattern(run, 2).M1Solid.ShouldBe(Rgba.FromRgb(0x80, 0x80, 0x80));

        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
    }

    [Fact]
    public void A_fill_colour_resolves_against_an_indexedColors_override_written_after_it()
    {
        // The reason a fill's colours are resolved in Complete rather than while the element is in
        // hand: CT_Stylesheet puts `colors` LAST and `fills` third, so a reader that resolved
        // @indexed on sight would take the default palette for the whole table. Index 2 defaults to
        // FF0000; the override below makes it 102030 (§6.7.1).
        string body =
            """<fills count="1"><fill><patternFill patternType="solid"><fgColor indexed="2"/></patternFill></fill></fills>"""
            + StylePackage.CellFormats(1)
            + """<colors><indexedColors><rgbColor rgb="FF000000"/><rgbColor rgb="FF111111"/>"""
            + """<rgbColor rgb="FF102030"/></indexedColors></colors>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        Pattern(run, 0).M1Solid.ShouldBe(Rgba.FromRgb(0x10, 0x20, 0x30));
        run.Feature(Features.F_STY_ColorsIndexed, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void A_fill_colour_resolves_against_the_workbook_theme()
    {
        // §6.7's @theme rung, reached from a fill — which is what StyleTableReader's new `theme`
        // argument exists for. accent1 = 4472C4, untinted.
        byte[] container = StylePackage.WithTheme(
            """<fills count="1"><fill><patternFill patternType="solid"><fgColor theme="4"/></patternFill></fill></fills>"""
            + StylePackage.CellFormats(1),
            """<a:dk1><a:srgbClr val="000000"/></a:dk1><a:accent1><a:srgbClr val="4472C4"/></a:accent1>""");

        StyleRunResult run = StyleRun.Build(container);

        run.Theme.ShouldNotBeNull();
        Pattern(run, 0).M1Solid.ShouldBe(Rgba.FromRgb(0x44, 0x72, 0xC4));
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();

        // Two occurrences, and both are right: ThemeReader records one for reading the clrScheme,
        // and the fill's own colour records the second where §6.7's ladder ran.
        run.Feature(Features.F_STY_ColorsTheme, FeatureStatus.Rendered).Count.ShouldBe(2);
    }

    [Fact]
    public void A_theme_coloured_fill_in_a_workbook_with_no_theme_takes_the_colour_of_Excels_own()
    {
        // §6.7.3, measured: the first accent of the theme of 2023, and nothing to report.
        StyleRunResult run = Read("""<fill><patternFill patternType="solid"><fgColor theme="4"/></patternFill></fill>""");

        Pattern(run, 0).M1Solid.ShouldBe(Rgba.FromRgb(0x15, 0x60, 0x82));
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
        run.Feature(Features.F_STY_ColorsTheme, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void A_fill_in_a_slot_the_theme_does_not_declare_takes_W2002()
    {
        // The other side of the same wiring: §6.7's theme-slot-unavailable arm is W2002 plus the
        // context default, so a fill is never silently painted a colour nothing declared.
        StyleRunResult run = StyleRun.Build(StylePackage.WithTheme(
            """<fills><fill><patternFill patternType="solid"><fgColor theme="4"/></patternFill></fill></fills>""",
            """<a:dk1><a:srgbClr val="000000"/></a:dk1>"""));

        Pattern(run, 0).M1Solid.ShouldBe(Rgba.Black);
        run.Warning(ParseWarnings.InvalidColour).Message.ShouldBe(
            "Invalid colour on fills/fill[1]/patternFill/fgColor; default substituted.");
        run.HasFeature(Features.F_STY_ColorsTheme, FeatureStatus.Approximated).ShouldBeTrue();
    }

    [Fact]
    public void Only_the_seventeen_approximated_patterns_report_and_they_report_once_each()
    {
        // The count STY/pattern-fills-all exists to pin, asserted here on a part that writes every
        // spelling exactly once: 19 records, 17 W2003, 17 approximated occurrences and 2 rendered.
        string[] fills =
        [
            .. Spellings.Select(row =>
                $"""<fill><patternFill patternType="{(string)row[0]!}">{Colors}</patternFill></fill>"""),
        ];

        StyleRunResult run = Read(fills);

        run.Table.Fills.Count.ShouldBe(19);
        run.Count(ParseWarnings.PatternFillApproximated).ShouldBe(17);
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).Count.ShouldBe(17);
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).Count.ShouldBe(2);

        // The exact tiling is M4 and this WI must not claim it.
        run.Report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_STY_FillsPatternExact, StringComparison.Ordinal));

        // §7's status policy: "rendered inexactly" is `approximated`, which is exit 1 and not 2.
        run.ExitCode.ShouldBe(1);
        run.Status.ShouldBe(ReportStatus.Warnings);
    }

    [Fact]
    public void A_pattern_blend_is_never_reported_as_rendered()
    {
        // The sanctioned M1 approximation still has to read as one. A `rendered` occurrence here
        // would put a false sentence in the compat report, which FS-09 makes a product defect.
        StyleRunResult run = Read($"""<fill><patternFill patternType="darkTrellis">{Colors}</patternFill></fill>""");

        run.HasFeature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).ShouldBeFalse();
        FeatureEntry entry = run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Approximated);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(FillReader.PatternBlendDetail);
    }

    [Fact]
    public void A_gradient_is_always_approximated_and_always_raises_W2004()
    {
        // §6.5's M1 rule has no faithful arm, and F-STY-fills-gradient is an M4 id — so a gradient
        // never reports `rendered` at this milestone, not even the empty one.
        StyleRunResult run = Read(
            """<fill><gradientFill><stop position="0"><color rgb="FF000000"/></stop>"""
            + """<stop position="1"><color rgb="FFFFFFFF"/></stop></gradientFill></fill>""",
            """<fill><gradientFill type="path"/></fill>""");

        // Two identical warnings, deliberately: §6.5's own fixtures count occurrences, not
        // distinct sentences, and W2004's template carries no argument to tell them apart. The
        // locations do that job, and the occurrence count is the number a reader wants.
        run.Warnings.Where(warning =>
                string.Equals(warning.Code, ParseWarnings.GradientFillApproximated, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([
                "Gradient fill approximated as midpoint solid.",
                "Gradient fill approximated as midpoint solid.",
            ]);

        FeatureEntry entry = run.Feature(Features.F_STY_FillsGradient, FeatureStatus.Approximated);
        entry.Count.ShouldBe(2);
        entry.Detail.ShouldBe(FillReader.GradientMidpointDetail);
        run.HasFeature(Features.F_STY_FillsGradient, FeatureStatus.Rendered).ShouldBeFalse();

        Gradient(run, 0).M1Solid.ShouldBe(Rgba.FromRgb(0x80, 0x80, 0x80));
        Gradient(run, 1).M1Solid.ShouldBeNull();
    }

    [Fact]
    public void A_gradient_keeps_its_geometry_and_its_stops_in_document_order()
    {
        StyleRunResult run = Read(
            """<fill><gradientFill type="path" degree="45" left="0.25" right="0.5" top="0.75" bottom="0.125">"""
            + """<stop position="0.875"><color rgb="FFFF00FF"/></stop>"""
            + """<stop position="0.125"><color rgb="FF00FFFF"/></stop></gradientFill></fill>""");

        Fill.Gradient fill = Gradient(run, 0);
        fill.Type.ShouldBe(GradientType.Path);
        fill.Degree.ShouldBe(45);
        fill.Left.ShouldBe(0.25);
        fill.Right.ShouldBe(0.5);
        fill.Top.ShouldBe(0.75);
        fill.Bottom.ShouldBe(0.125);

        // Document order, not sorted: the model records what the file wrote, and the midpoint rule
        // does its own ordering (§6.5's M4 bands need the file's own stops).
        fill.Stops.Select(stop => stop.Position).ShouldBe([0.875, 0.125]);
        fill.Stops[0].Color.ShouldBe(Rgba.FromRgb(0xFF, 0x00, 0xFF));
        fill.M1Solid.ShouldBe(Rgba.FromRgb(0x80, 0x80, 0xFF));
    }

    [Fact]
    public void An_absent_gradient_type_is_linear_and_an_unknown_one_takes_W2010()
    {
        StyleRunResult absent = Read("<fill><gradientFill/></fill>");
        Gradient(absent, 0).Type.ShouldBe(GradientType.Linear);
        absent.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();

        StyleRunResult unknown = Read("""<fill><gradientFill type="radial"/></fill>""");
        Gradient(unknown, 0).Type.ShouldBe(GradientType.Linear);
        unknown.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldBe(
            "Unknown enum value 'radial' on gradientFill/@type; default used.");
    }

    [Fact]
    public void An_absent_or_unreadable_numeric_attribute_reads_as_zero()
    {
        // §6.5 states no defaults for the five, so 0 is a documented reading (OPEN-29): an absent
        // inset is no inset, and an absent @degree leaves the axis horizontal. Unreadable takes the
        // same 0 with a W2010, which is OPEN-19's established shape.
        StyleRunResult run = Read(
            """<fill><gradientFill degree="ninety" left="1e309" right="0.5"/></fill>""");

        Fill.Gradient fill = Gradient(run, 0);
        fill.Degree.ShouldBe(0);
        fill.Left.ShouldBe(0);
        fill.Right.ShouldBe(0.5);
        fill.Top.ShouldBe(0);
        fill.Bottom.ShouldBe(0);

        // Two: the unparseable word, and the overflowing literal — which double.TryParse accepts as
        // +∞, so it takes the finiteness check rather than the parse.
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(2);
    }

    [Fact]
    public void A_stop_with_no_position_is_dropped_and_the_gradients_own_entry_is_the_report()
    {
        // W2010's template quotes the value and there is none, so emitting it would produce the
        // empty hole FS-01 OPEN-27 (a) refused for W1016. The gradient is `approximated` with a
        // W2004 either way, and that is the whole record (OPEN-29).
        StyleRunResult run = Read(
            """<fill><gradientFill><stop><color rgb="FFFF0000"/></stop>"""
            + """<stop position="1"><color rgb="FF00FF00"/></stop></gradientFill></fill>""");

        Fill.Gradient fill = Gradient(run, 0);
        fill.Stops.ShouldHaveSingleItem().Position.ShouldBe(1.0);
        fill.M1Solid.ShouldBe(Rgba.FromRgb(0x00, 0xFF, 0x00));

        run.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
        run.Count(ParseWarnings.GradientFillApproximated).ShouldBe(1);
    }

    [Theory]
    [InlineData("half", "Unknown enum value 'half' on gradientFill/stop/@position; default used.")]
    [InlineData("-0.5", "Unknown enum value '-0.5' on gradientFill/stop/@position; default used.")]
    [InlineData("1.5", "Unknown enum value '1.5' on gradientFill/stop/@position; default used.")]
    [InlineData("NaN", "Unknown enum value 'NaN' on gradientFill/stop/@position; default used.")]
    public void A_stop_positioned_off_the_axis_is_dropped_with_W2010(string position, string message)
    {
        // Unreadable and out-of-range get one treatment: neither names a point on §6.5's 0..1 axis,
        // and clamping would move a colour the file placed somewhere else (OPEN-29).
        StyleRunResult run = Read(
            $"""<fill><gradientFill><stop position="{position}"><color rgb="FFFF0000"/></stop>"""
            + """<stop position="0.5"><color rgb="FF00FF00"/></stop></gradientFill></fill>""");

        Fill.Gradient fill = Gradient(run, 0);
        fill.Stops.ShouldHaveSingleItem().Position.ShouldBe(0.5);
        fill.M1Solid.ShouldBe(Rgba.FromRgb(0x00, 0xFF, 0x00));
        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldBe(message);
    }

    [Fact]
    public void A_stop_with_no_colour_takes_the_text_default()
    {
        // §6.7 rule 1's text default, not the fill-background one: a stop's colour is a foreground,
        // which is the same reading §6.5 gives an omitted fgColor and the one
        // ConditionalFormattingReader takes for a CF colour (OPEN-29).
        StyleRunResult run = Read("""<fill><gradientFill><stop position="0.5"/></gradientFill></fill>""");

        Fill.Gradient fill = Gradient(run, 0);
        fill.Stops.ShouldHaveSingleItem().Color.ShouldBe(Rgba.Black);
        fill.M1Solid.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void A_fill_no_format_can_select_is_parsed_and_reports_nothing()
    {
        // OPEN-29 (k). Fill 1 of every workbook Excel authors is a bare
        // `<patternFill patternType="gray125"/>` that no `xf` names — 15 of the 16 workbooks under
        // spec/fixtures carry exactly that — and §6.5 approximates `gray125`. Reporting per table
        // SLOT would therefore put an `approximated` occurrence, a W2003 and exit 1 on every
        // faithful conversion of a real workbook. A slot nothing can select paints nothing, so
        // FS-00 §3 has no deviation to record.
        //
        // Written as its own part rather than through Read(), because Read() gives every fill an xf
        // on purpose and the subject here is the fill that has none.
        string body =
            """<fills><fill><patternFill patternType="solid"><fgColor rgb="FFFF8000"/></patternFill></fill>"""
            + """<fill><patternFill patternType="gray125"/></fill>"""
            + """<fill><gradientFill><stop position="0.5"><color rgb="FF102030"/></stop></gradientFill></fill>"""
            + "</fills>"
            + NamedFormats
            + StylePackage.CellFormats("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        // All three slots are in the model — `fillId` has to index the table the part declared.
        run.Table.Fills.Count.ShouldBe(3);
        Pattern(run, 1).Type.ShouldBe(PatternType.Gray125);
        Gradient(run, 2).M1Solid.ShouldBe(Rgba.FromRgb(0x10, 0x20, 0x30));

        // Only fill 0 is selectable, and only fill 0 is reported. Fill 0 is `solid`, so what it
        // reports is `rendered` and no warning at all.
        run.Warnings.ShouldBeEmpty();
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.HasFeature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).ShouldBeFalse();
        run.Report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_STY_FillsGradient, StringComparison.Ordinal));

        // And the whole point: a faithful conversion stays at exit 0.
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_cellStyleXfs_reference_is_enough_to_make_a_fill_selectable()
    {
        // The conservative half of OPEN-29 (k). §6.2 says `cellStyleXfs` content "can never change
        // a cell's appearance", which argues for the narrower `cellXfs`-only set — but a slot the
        // file did name is the safer half to over-report, so a named-style reference counts. No
        // fixture distinguishes the two readings; this test is what makes the choice visible.
        string body =
            """<fills><fill><patternFill patternType="none"/></fill>"""
            + """<fill><patternFill patternType="darkTrellis"><fgColor rgb="FFFF8000"/></patternFill></fill>"""
            + "</fills>"
            + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="1" borderId="0"/></cellStyleXfs>"""
            + StylePackage.CellFormats("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Count(ParseWarnings.PatternFillApproximated).ShouldBe(1);
        run.Warning(ParseWarnings.PatternFillApproximated).Message.ShouldBe(
            "Pattern fill 'darkTrellis' approximated as coverage blend.");
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).Count.ShouldBe(1);
    }

    [Fact]
    public void A_part_declaring_no_cellXfs_still_counts_its_own_fill_zero()
    {
        // §6.1's synthetic xf 0 names fill 0, so the selectable set is built from the effective
        // cellXfs list rather than from the raw one — otherwise a part with no cellXfs would report
        // nothing about a fill every cell in it resolves to.
        StyleRunResult run = StyleRun.Build(StylePackage.With(
            """<fills><fill><patternFill patternType="darkGrid"><fgColor rgb="FFFF8000"/></patternFill></fill></fills>"""));

        run.Table.CellFormats.ShouldHaveSingleItem().ShouldBe(CellFormat.Default);
        run.Count(ParseWarnings.PatternFillApproximated).ShouldBe(1);
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).Count.ShouldBe(1);
    }

    [Fact]
    public void A_second_colour_element_states_nothing_and_the_first_wins()
    {
        // CT_PatternFill declares fgColor and bgColor once each, and CT_GradientStop declares one
        // `color` — so a second of any of them is markup §6.5 does not define, and first-wins is
        // this project's convention for a slot the format admits once (OPEN-29).
        StyleRunResult run = Read(
            """<fill><patternFill patternType="mediumGray"><fgColor rgb="FF00FF00"/>"""
            + """<fgColor rgb="FF0000FF"/><bgColor rgb="FFFFFFFF"/><bgColor rgb="FF000000"/>"""
            + """</patternFill></fill>""",
            """<fill><gradientFill><stop position="0.5"><color rgb="FF102030"/>"""
            + """<color rgb="FFFFFFFF"/></stop></gradientFill></fill>""");

        Pattern(run, 0).Foreground.ShouldBe(Rgba.FromRgb(0x00, 0xFF, 0x00));
        Pattern(run, 0).Background.ShouldBe(Rgba.White);
        Gradient(run, 1).Stops.ShouldHaveSingleItem().Color.ShouldBe(Rgba.FromRgb(0x10, 0x20, 0x30));

        // The losers are consumed rather than resolved: a second colour element that reached §6.7's
        // ladder would show up as an extra F-STY-colors-indexed or F-STY-colors-theme occurrence
        // even when it resolved cleanly. Both ids are spelled in full deliberately — gen-features'
        // REG001 scanner reads a glob as a reference to a feature id that does not exist.
        run.Report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_STY_ColorsIndexed, StringComparison.Ordinal));
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
    }

    [Fact]
    public void A_fill_child_in_a_foreign_namespace_is_consumed_and_never_adopted()
    {
        // §2.3 read the way FS-01 OPEN-23 (f) records it: markup this module does not read is
        // consumed WHOLE, so a patternFill one level inside a foreign wrapper is not a child of
        // `fill`, and a fgColor inside one is not a child of `patternFill`.
        StyleRunResult run = Read(
            """<fill><foo:ext><patternFill patternType="solid"><fgColor rgb="FF00FF00"/></patternFill></foo:ext></fill>""",
            """<fill><patternFill patternType="solid"><foo:ext><fgColor rgb="FF00FF00"/></foo:ext></patternFill></fill>""");

        // First fill: nothing was declared at all, so it is the `none` default.
        Pattern(run, 0).Type.ShouldBe(PatternType.None);

        // Second: a solid whose fgColor is out of reach, so §6.5's omitted default stands.
        Pattern(run, 1).Type.ShouldBe(PatternType.Solid);
        Pattern(run, 1).M1Solid.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void A_fill_element_outside_the_fills_table_is_not_a_fill()
    {
        // The walk is depth-keyed and table-keyed: `fill` is a child of `fills` and also of every
        // `dxf`, and a name-keyed reader would count the dxf's as a workbook fill and shift every
        // later fillId.
        string body =
            """<fills count="1"><fill><patternFill patternType="solid">"""
            + Colors
            + """</patternFill></fill></fills>"""
            + StylePackage.CellFormats(1)
            + """<dxfs count="1"><dxf><fill><patternFill patternType="darkGrid">"""
            + """<fgColor rgb="FF00FF00"/></patternFill></fill></dxf></dxfs>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.Fills.ShouldHaveSingleItem().ShouldBeOfType<Fill.Pattern>().M1Solid.ShouldBe(Orange);
        run.Table.DifferentialFormatCount.ShouldBe(1);

        // And the dxf's own pattern raised nothing: the CF front owns dxf contents (§6.2).
        run.Has(ParseWarnings.PatternFillApproximated).ShouldBeFalse();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Every_number_section_6_5_reads_is_read_invariantly(string culture)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)". §6.5's numeric surface is six
        // attributes wide — @degree, the four insets and every stop's @position — and none of them
        // is reached by StyleTableReaderTests' culture probe, whose fills table is a bare
        // `patternType="none"`. Under de-DE and tr-TR alike `0.25` is not a number at all
        // (NumberStyles.Float admits no group separator), so an ambient-culture parse would drop
        // both stops with a W2010 and paint nothing, and `45.5` would become 0. Compared against
        // the invariant run and then stated outright, so a run agreeing with a silently-broken
        // baseline still fails.
        StyleRunResult invariant = Read(CultureGradient);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The culture has to be live for any of this to mean anything: this project sets
            // InvariantGlobalization=false, and under the repo-wide default every CultureInfo here
            // would collapse to the invariant one and the theory would pass vacuously.
            CultureInfo.CurrentCulture.Name.ShouldBe(culture);
            CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator
                .ShouldNotBe(CultureInfo.InvariantCulture.NumberFormat.NumberDecimalSeparator, culture);

            StyleRunResult run = Read(CultureGradient);
            Fill.Gradient fill = Gradient(run, 0);

            fill.Degree.ShouldBe(45.5);
            fill.Left.ShouldBe(0.125);
            fill.Right.ShouldBe(0.25);
            fill.Top.ShouldBe(0.375);
            fill.Bottom.ShouldBe(0.625);
            fill.Stops.Select(static stop => stop.Position).ShouldBe([0.25, 0.75]);

            // (0.5 − 0.25) / (0.75 − 0.25) = 0.5, so each channel is round(255 × 0.5) = 128.
            fill.M1Solid.ShouldBe(Rgba.FromRgb(0x80, 0x80, 0x80));

            // Nothing was unreadable, and the report reads exactly as the invariant run's does.
            run.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
            run.Count(ParseWarnings.GradientFillApproximated).ShouldBe(1);
            run.Warnings.Select(static warning => (warning.Code, warning.Message))
                .ShouldBe(invariant.Warnings.Select(static warning => (warning.Code, warning.Message)));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void A_decimal_comma_is_not_a_number_in_section_6_5_even_under_its_own_culture(string culture)
    {
        // The other half of the reading above. `0,5` is the de-DE spelling of a half and is outside
        // xsd:double's lexical space, so §6.5 has no point on the axis to place the stop at: it is
        // dropped with a W2010 and the gradient paints nothing, on every machine (FS-00 §3 R4). A
        // reader that accepted it would make the same file render differently per host locale.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            CultureInfo.CurrentCulture.Name.ShouldBe(culture);

            StyleRunResult run = Read(
                """<fill><gradientFill degree="45,5"><stop position="0,5">"""
                + """<color rgb="FF00FF00"/></stop></gradientFill></fill>""");

            Fill.Gradient fill = Gradient(run, 0);
            fill.Degree.ShouldBe(0.0);
            fill.Stops.ShouldBeEmpty();
            fill.M1Solid.ShouldBeNull();

            // One W2010 per attribute, each quoting the value verbatim and in the order the reader
            // met them — @degree is an attribute of the element, the stop is a child of it. Both
            // tie on severity, code and location, and FS-09 §6's sort is stable.
            run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(2);
            run.Warnings
                .Where(warning => string.Equals(
                    warning.Code,
                    ParseWarnings.UnknownEnumValue,
                    StringComparison.Ordinal))
                .Select(static warning => warning.Message)
                .ShouldBe([
                    "Unknown enum value '45,5' on gradientFill/@degree; default used.",
                    "Unknown enum value '0,5' on gradientFill/stop/@position; default used.",
                ]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Reads a style part whose <c>fills</c> table is the caller's fill elements, with <b>one
    /// <c>cellXfs</c> entry per fill</b> so every fill under test is one a declared format can
    /// select.
    /// </summary>
    /// <remarks>
    /// <para>The per-fill <c>xf</c> is not decoration. §6.5's W2003/W2004 are raised only for a
    /// fill some <c>cellXfs</c> or <c>cellStyleXfs</c> entry names (FS-01 <b>OPEN-29 (k)</b>), so a
    /// helper that wrote one <c>xf</c> for a table of nineteen would silence eighteen of them and
    /// every warning assertion below would pass vacuously. The one test whose subject <em>is</em>
    /// the unselectable slot writes its own part.</para>
    /// <para>The <c>fills/@count</c> is deliberately absent: §6.1 takes the slot count from the
    /// elements, so a helper that computed one would be asserting a number the reader must not
    /// read.</para>
    /// <para><see cref="NamedFormats"/> is written because <see cref="StylePackage.CellFormats(int)"/>
    /// writes <c>xfId="0"</c>: with no <c>cellStyleXfs</c> table that back-pointer addresses nothing
    /// and takes a W2007 (§6.2), which would then be noise in every warning assertion here.</para>
    /// </remarks>
    /// <param name="fillElements">The <c>fill</c> elements, one per argument, already serialised.</param>
    /// <returns>The outcome of the read.</returns>
    private static StyleRunResult Read(params string[] fillElements) =>
        StyleRun.Build(StylePackage.With(
            $"<fills>{string.Concat(fillElements)}</fills>"
            + NamedFormats
            + StylePackage.CellFormats([
                .. Enumerable.Range(0, fillElements.Length).Select(static fillId =>
                    FormattableString.Invariant(
                        $"""<xf numFmtId="0" fontId="0" fillId="{fillId}" borderId="0" xfId="0"/>""")),
            ])));

    private static Fill.Pattern Pattern(StyleRunResult run, int index) =>
        run.Table.Fills[index].ShouldBeOfType<Fill.Pattern>();

    private static Fill.Gradient Gradient(StyleRunResult run, int index) =>
        run.Table.Fills[index].ShouldBeOfType<Fill.Gradient>();
}
