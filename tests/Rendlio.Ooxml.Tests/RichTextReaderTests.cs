using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The element-level half of FS-01 §5: what one <c>si</c> or <c>is</c> becomes, and what the
/// readings §5 does not state resolve to (FS-01 <b>OPEN-24</b>). The workbook-level version lives
/// in <see cref="RichTextFixtureTests"/>; these are the shapes a fixture would only make harder to
/// read — malformed attribute values, duplicated children, and an <c>rPr</c> that says nothing.
/// </summary>
public sealed class RichTextReaderTests
{
    /// <summary>Reads run in parallel by <c>Concurrent_reads_through_one_reader...</c>.</summary>
    private const int Concurrent = 64;

    private const string MajorFace = "Cambria";
    private const string MinorFace = "Calibri";

    private static ResolvedTheme Theme { get; } =
        new(new Rgba?[ResolvedTheme.SlotCount], MajorFace, MinorFace);

    /// <summary>
    /// A run that states a property and none of the nine members: everything off, nothing from the
    /// cell's font. No typeface and no size, because these workbooks have no first font to give one.
    /// </summary>
    private static RunProperties Plain { get; } =
        new(null, null, false, false, UnderlineKind.None, false, VertAlignKind.Baseline, Rgba.Black, null)
        {
            ColorKind = FontColorKind.Automatic,
        };

    /// <summary>A first font that differs from <see cref="Plain"/> in every member.</summary>
    private static FontRecord FirstFont { get; } = new(
        "Georgia", 9, true, true, UnderlineKind.Double, true, VertAlignKind.Subscript, Rgba.FromRgb(0x00_B050u), 1, 0, FontScheme.Major);

    [Fact]
    public void Both_shapes_of_a_string_are_read_in_document_order()
    {
        // The schema admits one shape per string. A file mixing them is read rather than refused:
        // both forms are readable text, and dropping half a cell's characters to punish its
        // producer would be the silent approximation FS-00 §10 forbids.
        Read("<si><t>a</t><r><t>b</t></r></si>").Runs("a", "b");
    }

    [Fact]
    public void A_second_text_child_of_the_string_itself_is_the_same_run_twice_so_the_first_wins()
    {
        Read("<si><t>a</t><t>b</t></si>").Runs("a");
    }

    [Fact]
    public void An_empty_run_is_kept_rather_than_dropped()
    {
        // The run count is what a later formatting pass indexes, so an empty run is what the
        // markup states and not an absence.
        RichTextReading reading = Read("<si><r/><r><t>b</t></r></si>");

        reading.Runs(string.Empty, "b");
        reading.Text.Runs[0].Props.ShouldBeNull();
    }

    [Fact]
    public void A_string_holding_nothing_readable_is_the_shared_empty_instance()
    {
        Read("""<si><phoneticPr fontId="1"/></si>""").Text.ShouldBeSameAs(RichText.Empty);
        Read("<si></si>").Text.ShouldBeSameAs(RichText.Empty);
        Read("<si/>").Text.ShouldBeSameAs(RichText.Empty);
    }

    [Fact]
    public void An_rPr_that_overrides_nothing_is_the_same_as_no_rPr_at_all()
    {
        // Both are a null Props, because both mean "inherit from the cell font" — and because a
        // record full of nulls in one case and a null in the other would give the model two
        // encodings of one fact.
        Read("<si><r><rPr/><t>x</t></r></si>").Text.Runs[0].Props.ShouldBeNull();
        Read("<si><r><rPr></rPr><t>x</t></r></si>").Text.Runs[0].Props.ShouldBeNull();
        Read("<si><r><t>x</t></r></si>").Text.Runs[0].Props.ShouldBeNull();
    }

    [Theory]
    [InlineData("<scheme val=\"minor\"/>")]
    [InlineData("<extend/>")]
    [InlineData("<extend val=\"0\"/><scheme val=\"minor\"/>")]
    [InlineData("<foo/>")]
    public void An_rPr_of_children_that_give_no_font_says_nothing_either(string properties) =>
        Read(Run(properties), Theme, first: FirstFont).Text.Runs[0].Props.ShouldBeNull();

    [Theory]
    [InlineData("<rFont val=\"Arial\"/>")]
    [InlineData("<sz val=\"9\"/>")]
    [InlineData("<b/>")]
    [InlineData("<b val=\"0\"/>")]
    [InlineData("<i/>")]
    [InlineData("<u/>")]
    [InlineData("<strike/>")]
    [InlineData("<vertAlign val=\"superscript\"/>")]
    [InlineData("<color rgb=\"FF000000\"/>")]
    [InlineData("<family val=\"2\"/>")]
    [InlineData("<charset val=\"0\"/>")]
    [InlineData("<outline/>")]
    [InlineData("<shadow/>")]
    [InlineData("<condense/>")]
    public void A_run_that_states_one_property_takes_nothing_from_the_cells_font(string properties)
    {
        // §5, read from Excel 16.0.20625: what the run leaves out is off, black, and the typeface
        // and size of the workbook's first font.
        RunProperties read = Read(Run(properties), first: FirstFont).Properties();

        read.ShouldBe(Plain with
        {
            FontName = properties.StartsWith("<rFont", StringComparison.Ordinal) ? "Arial" : "Georgia",
            SizePt = 9,
            Bold = properties == "<b/>",
            Italic = properties == "<i/>",
            Underline = properties == "<u/>" ? UnderlineKind.Single : UnderlineKind.None,
            Strike = properties == "<strike/>",
            VertAlign = properties.StartsWith("<vertAlign", StringComparison.Ordinal)
                ? VertAlignKind.Superscript
                : VertAlignKind.Baseline,
            Scheme = properties.StartsWith("<rFont", StringComparison.Ordinal) ? null : FontScheme.Major,

            // The same black, and still not the same: a table's style colours the one and not the other (§6.9).
            ColorKind = properties.StartsWith("<color", StringComparison.Ordinal) ? FontColorKind.Stated : FontColorKind.Automatic,
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("<rPr/>")]
    [InlineData("<rPr><extend/></rPr>")]
    public void A_run_that_states_nothing_is_in_the_first_font_once_another_has_stated_a_property(string silent)
    {
        IReadOnlyList<RichRun> runs = Read(
            $"<si><r>{silent}<t>a</t></r><r><rPr><b/></rPr><t>b</t></r><r>{silent}<t>c</t></r></si>",
            first: FirstFont).Text.Runs;

        runs[0].Props.ShouldBeNull();
        runs[1].Props.ShouldNotBeNull().Italic.ShouldBe(false);
        runs[2].Props.ShouldBe(new RunProperties(
            "Georgia", 9, true, true, UnderlineKind.Double, true, VertAlignKind.Subscript, Rgba.FromRgb(0x00_B050u), FontScheme.Major));

        // A first font that states no colour writes in black, whatever the cell's font says.
        Read("<si><r><rPr><b/></rPr><t>b</t></r><r><t>c</t></r></si>").Text.Runs[1].Props.ShouldBe(Plain);
    }

    [Fact]
    public void A_string_whose_runs_override_nothing_is_not_a_rich_text_occurrence()
    {
        RichTextReading reading = Read("<si><r><rPr/><t>x</t></r></si>");

        reading.Report.Features.ShouldBeEmpty();
    }

    [Theory]

    // §5, and §6.4's list. "single" is both the named value and the reading of a bare element.
    [InlineData("""<u/>""", UnderlineKind.Single)]
    [InlineData("""<u val="single"/>""", UnderlineKind.Single)]
    [InlineData("""<u val="none"/>""", UnderlineKind.None)]
    [InlineData("""<u val="double"/>""", UnderlineKind.Double)]
    [InlineData("""<u val="singleAccounting"/>""", UnderlineKind.SingleAccounting)]
    [InlineData("""<u val="doubleAccounting"/>""", UnderlineKind.DoubleAccounting)]
    public void Every_underline_value_round_trips_without_a_warning(string markup, UnderlineKind expected)
    {
        RichTextReading reading = Read(Run(markup));

        reading.Properties().Underline.ShouldBe(expected);
        reading.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_underline_value_is_Single_and_W2010()
    {
        RichTextReading reading = Read(Run("""<u val="wavy"/>"""));

        reading.Properties().Underline.ShouldBe(UnderlineKind.Single);
        reading.Warning().Message.ShouldContain("rPr/u/@val");
    }

    [Theory]
    [InlineData("""<vertAlign val="baseline"/>""", VertAlignKind.Baseline)]
    [InlineData("""<vertAlign val="superscript"/>""", VertAlignKind.Superscript)]
    [InlineData("""<vertAlign val="subscript"/>""", VertAlignKind.Subscript)]
    public void Every_vertical_alignment_round_trips(string markup, VertAlignKind expected) =>
        Read(Run(markup)).Properties().VertAlign.ShouldBe(expected);

    [Fact]
    public void A_vertAlign_with_no_value_names_no_alignment_and_says_nothing()
    {
        // The attribute is required by the schema and has no default. Nothing is approximated by
        // that, so nothing is reported (OPEN-24).
        RichTextReading reading = Read(Run("<vertAlign/>"));

        reading.Properties().ShouldBe(Plain);
        reading.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_vertAlign_value_is_dropped_and_W2010()
    {
        // The alignment of a run that states none: none, and not the cell font's (OPEN-24).
        RichTextReading reading = Read(Run("""<vertAlign val="middle"/>"""));

        reading.Properties().ShouldBe(Plain);
        reading.Warning().Message.ShouldContain("rPr/vertAlign/@val");
    }

    [Theory]
    [InlineData("""<sz val="11"/>""", 11d)]
    [InlineData("""<sz val="14.5"/>""", 14.5d)]
    [InlineData("""<sz val="1e1"/>""", 10d)]
    public void A_font_size_is_read_in_the_invariant_culture(string markup, double expected)
    {
        RichTextReading reading = Read(Run(markup));

        reading.Properties().SizePt.ShouldBe(expected);
        reading.Report.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""<sz val="abc"/>""")]
    [InlineData("""<sz val="14,5"/>""")]
    [InlineData("""<sz val="0"/>""")]
    [InlineData("""<sz val="-3"/>""")]
    [InlineData("""<sz val="NaN"/>""")]
    public void A_size_that_is_not_a_positive_number_is_dropped_and_W2010(string markup)
    {
        // "14,5" is the case the invariant culture decides: on a de-DE host a culture-sensitive
        // parse would read 14.5 and the same file would render differently there (§7).
        RichTextReading reading = Read(Run(markup), first: FirstFont);

        reading.Properties().SizePt.ShouldBe(9);
        reading.Warning().Message.ShouldContain("rPr/sz/@val");
    }

    [Theory]
    [InlineData("""<sz val="14.5"/>""", 14.5d)]
    [InlineData("""<sz val="1e1"/>""", 10d)]
    public void A_font_size_is_the_same_number_on_a_German_host(string markup, double expected)
    {
        // FS-01 §7 forbids locale reads and sz is the only number §5 parses, so this is
        // where a CurrentCulture parse would land. On de-DE "." is the GROUP separator, which
        // NumberStyles.Float admits no place for: "14.5" would not parse at all and the run would
        // silently lose its size on a German machine and nowhere else.
        Read(Run(markup)).Properties().SizePt.ShouldBe(expected);
        InGerman(() => Read(Run(markup))).Properties().SizePt.ShouldBe(expected);
    }

    [Fact]
    public void A_comma_decimal_size_is_refused_on_a_German_host_too()
    {
        // The same trap from the other side: "14,5" IS a well-formed number in de-DE. §7
        // makes it a malformed one everywhere, so the reading — dropped plus W2010 — may not
        // move with the host either.
        RichTextReading german = InGerman(() => Read(Run("""<sz val="14,5"/>""")));

        german.Properties().ShouldBe(Plain);
        german.Warning().Message.ShouldContain("rPr/sz/@val");
    }

    [Theory]
    [InlineData("<b/>", true)]
    [InlineData("""<b val="1"/>""", true)]
    [InlineData("""<b val="true"/>""", true)]
    [InlineData("""<b val="0"/>""", false)]
    [InlineData("""<b val="false"/>""", false)]
    public void A_toggle_defaults_to_true_when_present_and_says_nothing(string markup, bool expected)
    {
        // CT_BooleanProperty's @val defaults to true, which is why a bare <b/> is bold: the
        // element's presence is the assertion and @val is how a file switches it off.
        RichTextReading reading = Read(Run(markup));

        reading.Properties().Bold.ShouldBe(expected);
        reading.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_toggle_outside_the_boolean_lexical_space_takes_its_schema_default_and_W2010()
    {
        // xsd:boolean is case-sensitive, so "True" is not a truth value. OPEN-19's reading applies
        // the attribute's own default — true here, not the false XmlAttributes.ReadBoolean uses for
        // the attributes whose schema default is false.
        RichTextReading reading = Read(Run("""<b val="True"/>"""));

        reading.Properties().Bold.ShouldBe(true);
        reading.Warning().Message.ShouldContain("rPr/b/@val");
    }

    [Fact]
    public void Italic_and_strike_are_read_as_their_own_members()
    {
        RunProperties properties = Read(Run("""<i/><strike val="0"/>""")).Properties();

        properties.Italic.ShouldBe(true);
        properties.Strike.ShouldBe(false);
        properties.Bold.ShouldBe(false);
    }

    [Fact]
    public void A_repeated_property_takes_its_first_stated_value()
    {
        // The schema declares each rPr child once, so a repeat is malformed markup and needs a
        // rule rather than an accident.
        Read(Run("""<b val="0"/><b/>""")).Properties().Bold.ShouldBe(false);
        Read(Run("""<rFont val="First"/><rFont val="Second"/>""")).Properties().FontName.ShouldBe("First");
    }

    [Fact]
    public void An_empty_font_name_is_no_name_at_all()
    {
        Read(Run("""<rFont val=""/>""")).Properties().ShouldBe(Plain);

        // And neither is an rFont with no @val at all. The two arrive at the same place by
        // different routes — `val=""` fails the length test, an absent attribute fails the null
        // test — so a reader that guarded only one of them would turn the other into a font
        // request for the empty string, which Rendlio.Text would then try to resolve.
        Read(Run("<rFont/>")).Properties().ShouldBe(Plain);
    }

    [Fact]
    public void An_attributeless_colour_element_is_the_automatic_colour()
    {
        // §6.7's ladder has a rule 5 — "none of the above → context default" — and a run colour's
        // context is text, so it resolves to opaque black: the colour of a run that has a property
        // and no colour element at all. A run under a red cell font therefore prints BLACK.
        RichTextReading reading = Read(Run("<color/>"));

        reading.Properties().ShouldBe(Plain);

        // Faithful, so silent: the ladder resolved and nothing was substituted for a value the
        // file gave.
        reading.Report.Warnings.ShouldBeEmpty();

        // Exactly one occurrence, and it is the rich-text one. That single item carries both
        // halves of the fact: no colour feature is recorded, because §6.7's rules 1, 2 and 5 are
        // neither the theme nor the palette and counting them under either would inflate a number
        // the compat report publishes; and the string IS a rich-text occurrence, because the run
        // overrides the cell font and §5 has a run property to report. An rPr that says nothing
        // produces no occurrence at all —
        // `A_string_whose_runs_override_nothing_is_not_a_rich_text_occurrence` is the contrast.
        FeatureEntry entry = reading.Report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_PARSE_RichText);
        entry.Status.ShouldBe(FeatureStatus.Rendered);
    }

    [Theory]
    [InlineData("major", MajorFace, FontScheme.Major)]
    [InlineData("minor", MinorFace, FontScheme.Minor)]
    public void A_scheme_replaces_the_typeface_with_the_theme_face(
        string value,
        string expectedFace,
        FontScheme expectedScheme)
    {
        // §6.4: "a scheme value replaces the typeface with the theme fontScheme major/minor latin
        // typeface at model build". The run's own rFont is the falsifier.
        RunProperties properties = Read(
            Run($"""<rFont val="Ignored"/><scheme val="{value}"/>"""),
            Theme).Properties();

        properties.FontName.ShouldBe(expectedFace);
        properties.Scheme.ShouldBe(expectedScheme);
    }

    [Fact]
    public void A_scheme_with_no_theme_face_to_take_leaves_the_run_font_standing()
    {
        // There is nothing to replace the typeface with, so the rFont stands and the scheme is
        // still recorded — reporting and font fallback both need to know it was asked for
        // (OPEN-24).
        RunProperties withFont = Read(Run("""<rFont val="Consolas"/><scheme val="minor"/>""")).Properties();
        withFont.FontName.ShouldBe("Consolas");
        withFont.Scheme.ShouldBe(FontScheme.Minor);

        RunProperties withoutFont = Read(Run("""<b/><scheme val="minor"/>"""), first: FirstFont).Properties();
        withoutFont.FontName.ShouldBe("Georgia");
        withoutFont.Scheme.ShouldBe(FontScheme.Minor);
    }

    [Fact]
    public void A_scheme_gives_the_typeface_of_a_run_that_names_none()
    {
        RunProperties properties = Read(Run("""<b/><scheme val="minor"/>"""), Theme, first: FirstFont).Properties();

        properties.FontName.ShouldBe(MinorFace);
        properties.SizePt.ShouldBe(9);
        properties.Scheme.ShouldBe(FontScheme.Minor);
    }

    [Fact]
    public void A_scheme_of_none_selects_no_face_and_says_nothing()
    {
        // ST_FontScheme's third value. The model already spells "no scheme" as a null Scheme, so
        // this is faithful rather than a substitution.
        RichTextReading reading = Read(Run("""<scheme val="none"/>"""), Theme);

        reading.Text.Runs[0].Props.ShouldBeNull();
        reading.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_scheme_value_is_dropped_and_W2010()
    {
        RichTextReading reading = Read(Run("""<scheme val="wibble"/>"""), Theme);

        reading.Text.Runs[0].Props.ShouldBeNull();
        reading.Warning().Message.ShouldContain("rPr/scheme/@val");
    }

    [Fact]
    public void A_run_colour_resolves_through_the_6_7_ladder()
    {
        // The colour is ColorReader's, so this asserts only that §5 routes through it: the alpha
        // nibble pair of @rgb is ignored and the result is opaque (§6.7).
        Read(Run("""<color rgb="80CC0000"/>""")).Properties().Color.ShouldBe(Rgba.FromRgb(0xCC_0000u));
    }

    [Fact]
    public void A_malformed_run_colour_is_W2002_naming_the_run_element()
    {
        RichTextReading reading = Read(Run("""<color rgb="nope"/>"""));

        reading.Warning(ParseWarnings.InvalidColour).Message.ShouldContain("rPr/color");

        // §6.7 rule 1's text default, substituted rather than left unset.
        reading.Properties().Color.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void Legacy_properties_switched_off_are_neither_reported_nor_modelled()
    {
        RichTextReading reading = Read(
            Run("""<outline val="0"/><shadow val="false"/><condense val="0"/><extend val="0"/>"""));

        reading.Properties().ShouldBe(Plain);
        reading.Report.Warnings.ShouldBeEmpty();
        reading.Report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Rendered);
    }

    [Theory]
    [InlineData("<outline/>")]
    [InlineData("<shadow/>")]
    [InlineData("<condense/>")]
    [InlineData("<extend/>")]
    public void Each_legacy_property_on_its_own_reaches_W2009_and_approximated(string markup)
    {
        RichTextReading reading = Read(Run(markup));

        // Parsed, ignored for rendering: none of the four has a member, and three of them make the
        // run one with a font of its own.
        reading.Text.Runs[0].Props.ShouldBe(markup == "<extend/>" ? null : Plain);
        reading.Warning(ParseWarnings.LegacyRunPropertiesIgnored).Severity.ShouldBe(WarningSeverity.Info);
        reading.Report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Approximated);
    }

    [Fact]
    public void An_unknown_value_on_a_legacy_toggle_is_W2010_and_still_switches_it_on()
    {
        // Two rules meeting. CT_BooleanProperty's @val defaults to true, and xsd:boolean is
        // case-sensitive, so "True" is outside its lexical space and takes OPEN-19's reading:
        // W2010 and the attribute's own default — which switches the legacy property ON. A
        // reader that fell back to false instead would drop the W2009 with it, and the compat
        // report would then say the run rendered faithfully.
        RichTextReading reading = Read(Run("""<shadow val="True"/>"""));

        reading.Properties().ShouldBe(Plain);
        reading.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("rPr/shadow/@val");
        reading.Warning(ParseWarnings.LegacyRunPropertiesIgnored).Severity.ShouldBe(WarningSeverity.Info);
        reading.Report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Approximated);
    }

    [Fact]
    public void W2009_is_reported_once_per_workbook_across_every_string_the_reader_reads()
    {
        // The reason RichTextReader is an object rather than a static method. Two strings here,
        // and the second is an `is` — the inline path §4.3's value reader will take — so "once"
        // has to hold across the shared-string table and the worksheets together.
        var report = new ReportBuilder(GuardedRun.Messages);
        var reader = new RichTextReader(report, null, IndexedPalette.Default);

        ReadWith(reader, report, "<si><r><rPr><outline/></rPr><t>a</t></r></si>", "si");
        ReadWith(reader, report, "<si><r><rPr><shadow/><condense/></rPr><t>b</t></r></si>", "si");
        ReadWith(reader, report, """<is><r><rPr><extend/></rPr><t>c</t></r></is>""", "is");

        CompatibilityReport built = Build(report);
        built.Warnings.Count(warning =>
                string.Equals(warning.Code, ParseWarnings.LegacyRunPropertiesIgnored, StringComparison.Ordinal))
            .ShouldBe(1);

        // The occurrences are still counted per string — one warning, three approximated strings.
        built.Features
            .Single(entry => string.Equals(entry.Id, Features.F_PARSE_RichText, StringComparison.Ordinal))
            .Count.ShouldBe(3);
    }

    [Fact]
    public void Concurrent_reads_through_one_reader_neither_throw_nor_miscount()
    {
        // The reader's remarks claim reads may run concurrently (§3 permits parallel sheet
        // parsing) and that "once per workbook" survives it. What this pins is the reachable
        // half: no read corrupts another, every occurrence is still counted, and no read
        // throws. It does NOT pin the interlock — replacing it with a plain
        // read-modify-write passes this five runs out of five, because the window between
        // the test and the store is far shorter than the XML setup around it. The interlock
        // is a code review matter; this is the net for the failures a test can see.
        var report = new ReportBuilder(GuardedRun.Messages);
        var reader = new RichTextReader(report, null, IndexedPalette.Default);

        Parallel.For(
            0,
            Concurrent,
            _ => ReadWith(reader, report, "<si><r><rPr><outline/></rPr><t>a</t></r></si>", "si"));

        CompatibilityReport built = Build(report);
        built.Warnings.Count(warning =>
                string.Equals(warning.Code, ParseWarnings.LegacyRunPropertiesIgnored, StringComparison.Ordinal))
            .ShouldBe(1);
        built.Features
            .Single(entry => string.Equals(entry.Id, Features.F_PARSE_RichText, StringComparison.Ordinal))
            .Count.ShouldBe(Concurrent);
    }

    [Fact]
    public void An_inline_string_is_read_by_the_same_rules_as_a_shared_one()
    {
        var report = new ReportBuilder(GuardedRun.Messages);
        var reader = new RichTextReader(report, Theme, IndexedPalette.Default);

        RichText text = ReadWith(
            reader,
            report,
            """<is><r><rPr><b/><scheme val="major"/></rPr><t xml:space="preserve">a_x0042_ </t></r></is>""",
            "is");

        text.Runs.ShouldHaveSingleItem().Text.ShouldBe("aB ");
        text.Runs[0].Props.ShouldNotBeNull().FontName.ShouldBe(MajorFace);
    }

    [Fact]
    public void An_inline_string_records_its_own_occurrence_and_a_shared_one_does_not()
    {
        // F-PARSE-inline-strings is the cell carrying its own text, which is a different feature
        // from the string table — so the reader records it, and the value reader that will call in
        // does not have to remember to.
        Read("<si><t>a</t></si>").Report.Features.ShouldBeEmpty();

        FeatureEntry entry = Read("<is><t>a</t></is>", localName: "is").Report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_PARSE_InlineStrings);
        entry.Status.ShouldBe(FeatureStatus.Rendered);

        // Recorded for an empty inline string too: the cell said "my text is here" and it was read.
        Read("<is/>", localName: "is").Report.Features.ShouldHaveSingleItem()
            .Id.ShouldBe(Features.F_PARSE_InlineStrings);
    }

    [Fact]
    public void Whitespace_survives_only_where_xml_space_asks_for_it()
    {
        // §5, read from Excel 16.0.20625: the blanks around a text are kept under
        // xml:space="preserve" and dropped without it, run by run.
        Read("""<si><t xml:space="preserve">  a  </t></si>""").Runs("  a  ");
        Read("""<si><t xml:space="preserve">   </t></si>""").Runs("   ");
        Read("<si><t>   </t></si>").Runs(string.Empty);
        Read("<si><t>  a  </t></si>").Runs("a");
        Read("<si><t>\ta&#10;</t></si>").Runs("a");
        Read("<si><t><![CDATA[ a ]]></t></si>").Runs("a");
        Read("<si><r><t>one </t></r><r><t> two</t></r></si>").Runs("one", "two");

        // What stands inside the text stays, and so do a no-break space and an escaped blank.
        Read("<si><t>a   b</t></si>").Runs("a   b");
        Read("<si><t>&#160;a&#160;</t></si>").Runs("\u00A0a\u00A0");
        Read("<si><t>_x0020_a_x0020_</t></si>").Runs(" a ");
    }

    [Fact]
    public void An_xml_space_scope_an_ancestor_opened_reaches_the_text_and_a_nested_default_ends_it()
    {
        // xml:space holds for everything below the element that states it, so it need not stand on
        // the t itself, and an inner xml:space="default" ends a scope an outer element opened.
        Read("""<si xml:space="preserve"><t>  a  </t></si>""").Runs("  a  ");
        Read("""<si xml:space="preserve"><t xml:space="default">  a  </t></si>""").Runs("a");
        Read("""<si xml:space="preserve"><t>   </t></si>""").Runs("   ");
        Read("""<si xml:space="preserve"><r><t>   </t></r></si>""").Runs("   ");
        Read("""<si xml:space="preserve"><t xml:space="default">   </t></si>""").Runs(string.Empty);
    }

    [Fact]
    public void Phonetic_runs_are_never_folded_into_the_string()
    {
        Read("""<si><r><t>base</t></r><rPh sb="0" eb="4"><t>guide</t></rPh></si>""").Runs("base");
        Read("""<si><t>base</t><rPh sb="0" eb="4"><t>guide</t></rPh></si>""").Runs("base");
    }

    [Fact]
    public void The_reader_refuses_null_arguments()
    {
        var report = new ReportBuilder(GuardedRun.Messages);
        var reader = new RichTextReader(report, null, IndexedPalette.Default);

        Should.Throw<ArgumentNullException>(() => new RichTextReader(null!, null, IndexedPalette.Default));
        Should.Throw<ArgumentNullException>(() => new RichTextReader(report, null, null!));
        Should.Throw<ArgumentNullException>(() => reader.Read(null!, () => ReportLocation.ForSheet("S")));
    }

    /// <summary>
    /// Runs <paramref name="body"/> with <c>de-DE</c> current — the host that swaps the decimal
    /// and group separators — and restores the ambient culture afterwards.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// A real culture rather than <see cref="CultureInfo.InvariantCulture"/> with its separators
    /// swapped: this project sets <c>InvariantGlobalization=false</c> for exactly this (see the
    /// csproj), the same way <c>LimitsSurfaceTests</c> forces de-DE, tr-TR and ar-SA.
    /// </remarks>
    private static T InGerman<T>(Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            // Self-check: on a host without the ICU data this culture would fall back to the
            // invariant one and every assertion under it would silently become a no-op.
            14.5.ToString("N1", CultureInfo.CurrentCulture).ShouldBe("14,5");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>A <c>si</c> holding one run whose <c>rPr</c> is <paramref name="properties"/>.</summary>
    private static string Run(string properties) =>
        $"<si><r><rPr>{properties}</rPr><t>x</t></r></si>";

    private static RichTextReading Read(
        string element,
        ResolvedTheme? theme = null,
        string localName = "si",
        FontRecord? first = null)
    {
        var report = new ReportBuilder(GuardedRun.Messages);
        var reader = new RichTextReader(report, theme, IndexedPalette.Default, first);
        return new RichTextReading(ReadWith(reader, report, element, localName), Build(report));
    }

    private static RichText ReadWith(
        RichTextReader strings,
        ReportBuilder report,
        string element,
        string localName)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{OoxmlNamespaces.SpreadsheetMl}">{element}</root>""");

        using var stream = new MemoryStream(bytes, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader reader = GuardedXml.CreateReader(stream, governor, "xl/sharedStrings.xml");

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.LocalName, localName, StringComparison.Ordinal))
            {
                return strings.Read(reader, () => ReportLocation.ForObject(null, "sst/si[1]"));
            }
        }

        throw new InvalidOperationException($"'{element}' holds no '{localName}'.");
    }

    private static CompatibilityReport Build(ReportBuilder report) => report.Build(
        GuardedRun.Envelope([], TerminalCondition.None) with { Mode = ReportMode.Diagnose });

    /// <summary>One element read, with the report it produced.</summary>
    private sealed record RichTextReading(RichText Text, CompatibilityReport Report)
    {
        /// <summary>The one run's properties, failing the test when it has none.</summary>
        internal RunProperties Properties() => Text.Runs.ShouldHaveSingleItem().Props.ShouldNotBeNull();

        /// <summary>Asserts the decoded text of every run, in order.</summary>
        internal void Runs(params string[] expected) =>
            Text.Runs.Select(run => run.Text).ShouldBe(expected);

        /// <summary>The one warning, failing the test when there is not exactly one.</summary>
        internal ReportWarning Warning(string? code = null) =>
            Report.Warnings
                .Where(warning => code is null || string.Equals(warning.Code, code, StringComparison.Ordinal))
                .ToList()
                .ShouldHaveSingleItem();
    }
}
