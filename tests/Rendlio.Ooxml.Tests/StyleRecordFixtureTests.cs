using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The four FS-01 §6 record fixtures: <c>STY/fonts-theme-scheme</c> (§6.4),
/// <c>STY/borders-all-styles</c> (§6.6), <c>STY/alignment-model</c> (§6.8) and
/// <c>STY/dxf-records</c> (§6.2's dxf tail).
/// </summary>
/// <remarks>
/// <para>All four run end to end: the committed workbook goes through the real container guards,
/// the real part graph, the real <see cref="ThemeReader"/> and the real
/// <see cref="StyleTableReader"/>, and every record its <c>styles.xml</c> declares is compared to
/// the record the FS makes of it. The expectations are hand-authored in
/// <see cref="StyleFixtures"/> from the section text, never read back from Rendlio, so the
/// comparison is double entry.</para>
/// <para>Fixture hygiene — size, README part counts, and the committed bytes matching the
/// generator — is <see cref="StyleFixtureTests"/>'s, which loops over
/// <see cref="StyleFixtures.All"/> and therefore covers these four the moment they are listed
/// there.</para>
/// </remarks>
public sealed class StyleRecordFixtureTests
{
    private static readonly XNamespace Spreadsheet =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static readonly XNamespace Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>The four style lists <c>CT_StyleMatrix</c> declares, in its own order.</summary>
    private static readonly string[] StyleMatrixLists =
        ["fillStyleLst", "lnStyleLst", "effectStyleLst", "bgFillStyleLst"];

    /// <summary>The order <c>CT_Border</c> sequences a <c>border</c>'s children in.</summary>
    private static readonly string[] BorderChildSequence =
        ["left", "right", "top", "bottom", "diagonal", "vertical", "horizontal"];

    /// <summary>Every <c>fonts/font</c> the §6.4 fixture declares, by index.</summary>
    public static TheoryData<int> FontCases => Indices(StyleFixtures.FontCases.Count);

    /// <summary>Every <c>borders/border</c> the §6.6 fixture declares, by index.</summary>
    public static TheoryData<int> BorderCases => Indices(StyleFixtures.BorderCases.Count);

    /// <summary>Every <c>xf</c> the §6.8 fixture declares, by index.</summary>
    public static TheoryData<int> AlignmentCases => Indices(StyleFixtures.AlignmentCases.Count);

    /// <summary>Every <c>dxfs/dxf</c> the §6.2 fixture's main workbook declares, by index.</summary>
    public static TheoryData<int> DxfCases => Indices(StyleFixtures.DxfCases.Count);

    /// <summary>Every <c>dxfs/dxf</c> its schema-invalid workbook declares, by index.</summary>
    public static TheoryData<int> SchemaInvalidDxfCases => Indices(StyleFixtures.SchemaInvalidDxfCases.Count);

    [Theory]
    [MemberData(nameof(FontCases))]
    public void Every_font_case_parses_to_the_record_section_6_4_states(int index)
    {
        StyleFixtures.FontCase one = StyleFixtures.FontCases[index];
        StyleTable table = Run(StyleFixtures.FontsThemeScheme).Table;

        table.Fonts.Count.ShouldBe(StyleFixtures.FontCases.Count);
        table.ResolveFont(index).ShouldBe(one.Expected, one.Description);
    }

    [Fact]
    public void The_scheme_replaces_the_typeface_and_never_with_a_script_face()
    {
        // §6.4: "a scheme value replaces the typeface with the theme fontScheme major/minor LATIN
        // typeface at model build". Two halves, and the second is the one a reader gets wrong:
        // east-asian and complex-script faces are the text module's at M5 and must not be selected
        // here. The theme declares both as the same tripwire string, so a reader that took a:ea or
        // a:cs comes back holding it.
        string theme = Part(StyleFixtures.FontsThemeScheme, "xl/theme/theme1.xml");
        theme.ShouldContain($"""<a:ea typeface="{StyleFixtures.SchemeScriptDecoy}"/>""");
        theme.ShouldContain($"""<a:cs typeface="{StyleFixtures.SchemeScriptDecoy}"/>""");

        StyleTable table = Run(StyleFixtures.FontsThemeScheme).Table;

        table.Fonts.Select(static font => font.Name).ShouldNotContain(StyleFixtures.SchemeScriptDecoy);

        // And the replacement itself, stated as the FS states it rather than only through the case
        // table: every font that recorded a scheme holds that scheme's latin face, and no font
        // that recorded one kept the typeface it wrote next to it.
        foreach (FontRecord font in table.Fonts.Where(static font => font.Scheme is not null))
        {
            font.Name.ShouldBe(font.Scheme == FontScheme.Major
                ? StyleFixtures.SchemeMajorLatin
                : StyleFixtures.SchemeMinorLatin);
        }

        // The falsifier: the styles part really does write a competing typeface on those fonts.
        Part(StyleFixtures.FontsThemeScheme, "xl/styles.xml")
            .ShouldContain($"""<name val="{StyleFixtures.SchemeOverriddenFace}"/><scheme val="major"/>""");
    }

    [Theory]
    [MemberData(nameof(BorderCases))]
    public void Every_border_case_parses_to_the_record_section_6_6_states(int index)
    {
        StyleFixtures.BorderCase one = StyleFixtures.BorderCases[index];
        StyleTable table = Run(StyleFixtures.BordersAllStyles).Table;

        table.Borders.Count.ShouldBe(StyleFixtures.BorderCases.Count);
        table.ResolveBorder(index).ShouldBe(one.Expected, one.Description);
    }

    [Fact]
    public void The_border_fixture_declares_all_fourteen_styles_and_parses_each()
    {
        // §6.6 lists the fourteen ST_BorderStyle values and says all of them are parsed. Two
        // claims: the fixture writes every token, and every model value is reached by one.
        StyleFixtures.BorderStyleTokens.Count.ShouldBe(14);
        StyleFixtures.BorderStyleTokens.Select(static row => row.Style)
            .ShouldBe(Enum.GetValues<BorderStyle>(), ignoreOrder: true);

        string styles = Part(StyleFixtures.BordersAllStyles, "xl/styles.xml");
        foreach ((string token, BorderStyle _) in StyleFixtures.BorderStyleTokens)
        {
            styles.ShouldContain(FormattableString.Invariant($"style=\"{token}\""));
        }

        StyleTable table = Run(StyleFixtures.BordersAllStyles).Table;

        table.Borders.SelectMany(Edges)
            .Select(static edge => edge.Style)
            .Distinct()
            .ShouldBe(Enum.GetValues<BorderStyle>(), ignoreOrder: true);
    }

    [Fact]
    public void Each_border_side_keeps_its_own_style_and_colour()
    {
        // The per-(style, side) colours are what make the sides falsifiable: a reader that read
        // `right` into `left`, or that shared one colour across a record, comes back with the
        // wrong bytes rather than with the right ones by luck. Asserted against
        // StyleFixtures.BorderSideColor directly rather than through the case table, so the two
        // encodings of the same fact have to agree.
        StyleTable table = Run(StyleFixtures.BordersAllStyles).Table;

        for (int index = 0; index < StyleFixtures.BorderStyleTokens.Count; index++)
        {
            IReadOnlyList<BorderEdge> edges = Edges(table.ResolveBorder(index));
            for (int side = 0; side < edges.Count; side++)
            {
                edges[side].Style.ShouldBe(StyleFixtures.BorderStyleTokens[index].Style);
                edges[side].Color.ShouldBe(
                    Rgba.FromRgb(StyleFixtures.BorderSideColor(index, side)),
                    FormattableString.Invariant($"border {index}, side {StyleFixtures.BorderSides[side]}"));
            }
        }
    }

    [Theory]
    [MemberData(nameof(AlignmentCases))]
    public void Every_alignment_case_parses_to_the_record_section_6_8_states(int index)
    {
        StyleFixtures.AlignmentCase one = StyleFixtures.AlignmentCases[index];
        StyleTable table = Run(StyleFixtures.AlignmentModel).Table;

        table.CellFormats.Count.ShouldBe(StyleFixtures.AlignmentCases.Count);
        table.Resolve(index).Alignment.ShouldBe(one.Expected, one.Description);
    }

    [Fact]
    public void The_rotation_model_maps_91_to_180_onto_negative_angles_and_255_onto_stacked()
    {
        // §6.8's rotation model, read off the parsed records rather than off a constructed
        // CellAlignment: 0-90 are the angle itself, 91-180 are `90 - v`, and 255 is vertically
        // stacked and has no angle at all. StyleFixtures.RotationAngles is the hand-computed
        // column; CellAlignment.AngleDegrees is the engine's.
        StyleTable table = Run(StyleFixtures.AlignmentModel).Table;
        List<CellAlignment> parsed = [.. table.CellFormats.Select(static format => format.Alignment)];

        foreach ((int rotation, int? angle) in StyleFixtures.RotationAngles)
        {
            List<CellAlignment> matches = [.. parsed.Where(one => one.TextRotation == rotation)];
            matches.ShouldNotBeEmpty(FormattableString.Invariant($"no case parsed to textRotation {rotation}"));
            CellAlignment alignment = matches[0];

            alignment.AngleDegrees.ShouldBe(angle, FormattableString.Invariant($"textRotation {rotation}"));
            alignment.IsStacked.ShouldBe(rotation == CellAlignment.StackedRotation);
        }

        // The mapping is not the identity, which is the whole point of the negative half.
        parsed.ShouldContain(one => one.TextRotation == 135 && one.AngleDegrees == -45);
    }

    [Theory]
    [MemberData(nameof(DxfCases))]
    public void Every_dxf_case_parses_to_the_record_section_6_2_states(int index)
    {
        StyleFixtures.DxfCase one = StyleFixtures.DxfCases[index];
        StyleTable table = Run(StyleFixtures.DxfRecords).Table;

        table.DifferentialFormats.Count.ShouldBe(StyleFixtures.DxfCases.Count);
        table.TryResolveDifferentialFormat(index, out DxfRecord dxf).ShouldBeTrue();
        dxf.ShouldBe(one.Expected, one.Description);
    }

    [Theory]
    [MemberData(nameof(SchemaInvalidDxfCases))]
    public void Every_schema_invalid_dxf_case_parses_to_the_record_section_6_2_states(int index)
    {
        // The second workbook: three `dxf` shapes CT_Dxf and CT_NumFmt forbid, which desktop Excel
        // refuses to open — each isolated by probing a variant that keeps that one dxf and nothing
        // else (see the fixture's README). They are pinned all the same, because a producer can
        // write them and FS-01 states no rule for any of the three.
        StyleFixtures.DxfCase one = StyleFixtures.SchemaInvalidDxfCases[index];
        StyleRunResult run = SchemaInvalidRun();

        run.Table.DifferentialFormats.Count.ShouldBe(StyleFixtures.SchemaInvalidDxfCases.Count);
        run.Table.TryResolveDifferentialFormat(index, out DxfRecord dxf).ShouldBeTrue();
        dxf.ShouldBe(one.Expected, one.Description);
    }

    [Fact]
    public void The_schema_invalid_dxfs_are_carried_verbatim_and_report_nothing()
    {
        // Each reading is the markup as written — a numFmt with one half missing keeps the half it
        // has, a child written twice takes the first — so nothing is approximated and there is
        // nothing to report. FS-00 §3's rule is that a *deviation* is recorded; a record that says
        // exactly what the element said is not one.
        StyleRunResult run = SchemaInvalidRun();

        run.Fault.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        run.Feature(Features.F_STY_Dxf, FeatureStatus.Rendered)
            .Count.ShouldBe(StyleFixtures.SchemaInvalidDxfCases.Count);
    }

    [Fact]
    public void A_dxf_claims_the_properties_its_markup_states_and_no_others()
    {
        // §6.2's tail, stated as the section states it: "per-property nullable overrides … null =
        // no override for this property". A dxf whose font writes `<b/>` claims bold, and says
        // nothing whatever about italic, about the other four properties, or about the six members
        // of the font it did not write. This is the claim the whole type exists for, and the one a
        // reader gets wrong by reusing FontRecord — whose Italic is a bool that would come back
        // false and clear an italic the cell's own xf set.
        StyleTable table = Run(StyleFixtures.DxfRecords).Table;
        DxfRecord bold = Claiming("""<dxf><font><b/></font></dxf>""", table);

        bold.Font.ShouldNotBeNull().Bold.ShouldBe(true);
        bold.Font.Italic.ShouldBeNull();
        bold.Font.Strike.ShouldBeNull();
        bold.Font.Underline.ShouldBeNull();
        bold.Font.Color.ShouldBeNull();
        bold.Font.Name.ShouldBeNull();
        bold.Font.SizePt.ShouldBeNull();
        bold.NumberFormat.ShouldBeNull();
        bold.Fill.ShouldBeNull();
        bold.Border.ShouldBeNull();
        bold.Alignment.ShouldBeNull();
        bold.Protection.ShouldBeNull();

        // The other half, which is what makes the first half a distinction rather than a default:
        // `<b val="0"/>` claims *not* bold, and false is not null.
        DxfRecord off = Claiming("""<dxf><font><b val="0"/><i val="1"/></font></dxf>""", table);

        off.Font.ShouldNotBeNull().Bold.ShouldBe(false);
        off.Font.Italic.ShouldBe(true);
        off.Font.Strike.ShouldBeNull();

        // And a border, where the same distinction is per edge: FS-04 §6 claims border.left,
        // border.right, border.top and border.bottom one at a time. A side present and stating no
        // style claims BorderEdge.None — "draw no edge" — which an absent side does not.
        DxfRecord edge = Claiming("""<dxf><border><right/></border></dxf>""", table);

        edge.Border.ShouldNotBeNull().Right.ShouldBe(BorderEdge.None);
        edge.Border.Left.ShouldBeNull();
        edge.Border.Top.ShouldBeNull();
        edge.Border.Bottom.ShouldBeNull();
        edge.Border.Diagonal.ShouldBeNull();
        edge.Border.DiagonalUp.ShouldBeNull();
        edge.Border.DiagonalDown.ShouldBeNull();

        // A child element present and claiming nothing is still not an absent child.
        DxfRecord empty = Claiming("<dxf><font/></dxf>", table);

        empty.Font.ShouldBe(DxfFont.None);
        empty.Font!.ClaimsNothing.ShouldBeTrue();
        empty.ClaimsNothing.ShouldBeFalse();
        Claiming("<dxf/>", table).ClaimsNothing.ShouldBeTrue();
    }

    [Fact]
    public void A_dxfs_children_are_not_records_of_the_tables_that_share_their_names()
    {
        // The tripwire the depth-keyed walk exists for. `numFmt` is a child of `numFmts` AND of
        // every dxf; `font`, `fill` and `border` name a table each. The fixture's dxfs write all
        // four, and none of them may reach a table: a dxf's numFmt that landed in the workbook
        // table would silently redefine a format code for every cell naming that id.
        StyleRunResult run = Run(StyleFixtures.DxfRecords);
        StyleTable table = run.Table;

        table.NumberFormats.Keys.ShouldBe([StyleFixtures.WorkbookNumberFormatId]);
        table.Fonts.ShouldHaveSingleItem().Name.ShouldBe("Calibri");
        table.Borders.ShouldHaveSingleItem().ShouldBe(BorderRecord.None);
        table.FillCount.ShouldBe(StyleFixtures.BaseFillCount);
        table.CellFormats.ShouldHaveSingleItem().NumberFormatId.ShouldBe(StyleFixtures.WorkbookNumberFormatId);

        // The falsifier: a dxf really does claim a numFmt, and it is a different id from the one
        // the workbook table declares.
        table.DifferentialFormats
            .Select(static dxf => dxf.NumberFormat?.Id)
            .ShouldContain(StyleFixtures.DxfNumberFormatId);
        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
    }

    [Fact]
    public void A_dxf_colour_resolves_through_the_same_section_6_7_ladder()
    {
        // §6.7's opening sentence names dxf colours among the ones that resolve at model build,
        // and the rungs are the ladder's, not a copy: @rgb literal, @indexed through the palette,
        // @auto through the text/border context default. The indexed case is the falsifier — a
        // reader that carried the attribute through would come back with 10, not with FF0000.
        StyleTable table = Run(StyleFixtures.DxfRecords).Table;

        Claiming("""<dxf><font><i/><strike/><u val="double"/><color rgb="FF7030A0"/></font></dxf>""", table)
            .Font.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0x7030A0u));
        Claiming("""<dxf><font><color indexed="10"/></font></dxf>""", table)
            .Font.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0xFF0000u));
        Claiming("""<dxf><font><color auto="1"/></font></dxf>""", table)
            .Font.ShouldNotBeNull().Color.ShouldBe(Rgba.Black);

        // A border side inside a dxf reaches the same ladder.
        Claiming(
                """<dxf><border diagonalUp="1"><diagonal style="thick"><color indexed="10"/></diagonal></border></dxf>""",
                table)
            .Border.ShouldNotBeNull().Diagonal.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0xFF0000u));
    }

    [Fact]
    public void A_dxfs_fill_makes_no_claim_about_how_M1_paints_it()
    {
        // §6.5's W2003/W2004 are claims about a fill a *cell format* selects, and no xf can select
        // a dxf. What a differential fill paints is FS-04 §6's — down to its own W2511 for a
        // gradient — so a `darkGrid` dxf reports nothing here, while the same patternType in the
        // `fills` table would take a W2003 (STY/pattern-fills-all pins that side).
        StyleRunResult run = Run(StyleFixtures.DxfRecords);

        run.Table.DifferentialFormats
            .Select(static dxf => dxf.Fill)
            .OfType<Fill.Pattern>()
            .Select(static pattern => pattern.Type)
            .ShouldContain(PatternType.DarkGrid);
        run.Count(ParseWarnings.PatternFillApproximated).ShouldBe(0);
        run.Count(ParseWarnings.GradientFillApproximated).ShouldBe(0);
        run.HasFeature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).ShouldBeFalse();

        // One `rendered` occurrence, and it is the `fills` table's slot 0 — the only fill an xf of
        // this workbook names. The dxfs contribute none.
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void A_malformed_colour_in_a_dxf_names_the_dxf_and_not_a_table_record()
    {
        // FS-09 §5: name the place, never the value. A dxf is a different place from the `fonts`
        // table, so a reader that reported a dxf's colour under `fonts/font[n]/color` would send a
        // user to a record that is not the one carrying the bad @rgb.
        (int index, StyleFixtures.DxfCase one) = OnlyCase(static one => one.InvalidColorPath is not null);
        StyleRunResult run = Run(StyleFixtures.DxfRecords);

        run.Warning(ParseWarnings.InvalidColour).Message.ShouldBe(FormattableString.Invariant(
            $"Invalid colour on dxfs/dxf[{index + 1}]/{one.InvalidColorPath}; default substituted."));

        // §6.7 rule 2's other half: the malformed value takes the context default rather than
        // leaving the property unclaimed, because the element did claim it.
        run.Table.DifferentialFormats[index].Font.ShouldNotBeNull().Color.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void An_out_of_set_enum_in_a_dxf_takes_the_readers_own_W2010()
    {
        // The point is that there is no second grammar: a dxf's `font` is read by the method the
        // `fonts` table is read by, so `u/@val="wavy"` decides exactly as §6.4 decides — Single,
        // and one W2010 naming the attribute.
        (int index, StyleFixtures.DxfCase one) = OnlyCase(static one => one.UnknownEnumAttribute is not null);
        StyleRunResult run = Run(StyleFixtures.DxfRecords);

        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain(one.UnknownEnumAttribute!);
        run.Table.DifferentialFormats[index].Font.ShouldNotBeNull().Underline.ShouldBe(UnderlineKind.Single);

        // The whole fixture warns twice and no more: this W2010 and the W2002 above. One more
        // would be a reading this suite does not describe, one fewer a substitution made silently.
        run.Warnings.Count.ShouldBe(2);
        run.ExitCode.ShouldBe(1);
    }

    [Theory]
    [InlineData(StyleFixtures.FontsThemeScheme)]
    [InlineData(StyleFixtures.BordersAllStyles)]
    [InlineData(StyleFixtures.AlignmentModel)]
    public void An_out_of_set_value_is_W2010_naming_the_attribute_and_nothing_else(string fixture)
    {
        // FS-00 §10: every deviation is a report entry at the moment of decision. Each fixture
        // states a handful of values outside their declared sets and nothing else that warns, so
        // the W2010 count is exactly the case table's — one more would be a reading this suite does
        // not describe, one fewer a substitution made silently.
        IReadOnlyList<string> expected = UnknownEnumAttributes(fixture);
        StyleRunResult run = Run(fixture);

        run.Fault.ShouldBeNull();
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(expected.Count);
        foreach (string attribute in expected)
        {
            run.Warnings
                .Where(warning => string.Equals(warning.Code, ParseWarnings.UnknownEnumValue, StringComparison.Ordinal))
                .ShouldContain(warning => warning.Message.Contains(attribute, StringComparison.Ordinal), attribute);
        }

        // W2010 is the whole deviation record for these: the part is otherwise read as written.
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
        run.Has(ParseWarnings.IndexedColourOutOfPalette).ShouldBeFalse();
        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
        run.Has(ParseWarnings.XfIdOutOfRange).ShouldBeFalse();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Each_record_the_part_declares_is_one_feature_occurrence()
    {
        // FS-09: the compat report answers "what did this file declare". §6.4, §6.6 and §6.8 are
        // model contracts — nothing is approximated by parsing one — so every occurrence is
        // `rendered` and the count is the number of records, which is ColorReader's granularity for
        // the colour elements of the same part.
        Run(StyleFixtures.FontsThemeScheme).Feature(Features.F_STY_Fonts, FeatureStatus.Rendered)
            .Count.ShouldBe(StyleFixtures.FontCases.Count);
        Run(StyleFixtures.BordersAllStyles).Feature(Features.F_STY_Borders, FeatureStatus.Rendered)
            .Count.ShouldBe(StyleFixtures.BorderCases.Count);

        // One xf of the alignment fixture deliberately writes no `alignment` child — the schema
        // default is not an occurrence of anything, so it is not counted.
        int stated = StyleFixtures.AlignmentCases.Count(static one => one.Markup.Length > 0);
        stated.ShouldBe(StyleFixtures.AlignmentCases.Count - 1);
        Run(StyleFixtures.AlignmentModel).Feature(Features.F_STY_Alignment, FeatureStatus.Rendered)
            .Count.ShouldBe(stated);

        // Every dxf slot counts, including the one that claims nothing: unlike a `fills` entry,
        // whose occurrence is a claim about paint (OPEN-29 (k)), this one answers "what does this
        // file declare" — and `<dxf/>` is a differential format the file declared.
        Run(StyleFixtures.DxfRecords).Feature(Features.F_STY_Dxf, FeatureStatus.Rendered)
            .Count.ShouldBe(StyleFixtures.DxfCases.Count);

        // And the dxfs contribute to no other feature's tally, over a fixture whose twenty-two
        // records write ten fonts, five borders and two alignments between them. `ReadFont`,
        // `ReadBorder` and `ReadAlignment` are each called from two places now and only one of
        // them may count — a reuse that filed a dxf's font under F-STY-fonts would publish ten
        // font records for a part declaring one, and nothing else in this suite would notice.
        StyleRunResult dxfs = Run(StyleFixtures.DxfRecords);

        dxfs.Feature(Features.F_STY_Fonts, FeatureStatus.Rendered).Count.ShouldBe(1);
        dxfs.Feature(Features.F_STY_Borders, FeatureStatus.Rendered).Count.ShouldBe(1);
        dxfs.HasFeature(Features.F_STY_Alignment, FeatureStatus.Rendered).ShouldBeFalse();

        // The falsifier: the records really do state that content, so a reader that had filed any
        // of it under a table's feature would have had something to file.
        dxfs.Table.DifferentialFormats.Count(static dxf => dxf.Font is not null).ShouldBe(10);
        dxfs.Table.DifferentialFormats.Count(static dxf => dxf.Border is not null).ShouldBe(5);
        dxfs.Table.DifferentialFormats.Count(static dxf => dxf.Alignment is not null).ShouldBe(2);

        // None of the three is ever approximated: the deviation a W2010 records is the value, not
        // the rendering, and claiming otherwise would put a false sentence in the report.
        Run(StyleFixtures.FontsThemeScheme)
            .HasFeature(Features.F_STY_Fonts, FeatureStatus.Approximated).ShouldBeFalse();
        Run(StyleFixtures.BordersAllStyles)
            .HasFeature(Features.F_STY_Borders, FeatureStatus.Approximated).ShouldBeFalse();
        Run(StyleFixtures.AlignmentModel)
            .HasFeature(Features.F_STY_Alignment, FeatureStatus.Approximated).ShouldBeFalse();
        Run(StyleFixtures.DxfRecords)
            .HasFeature(Features.F_STY_Dxf, FeatureStatus.Approximated).ShouldBeFalse();
    }

    [Fact]
    public void A_font_colour_resolves_against_the_palette_the_part_declares_later()
    {
        // §6.7.1's `colors/indexedColors` override is the LAST child of `styleSheet`, and every
        // font in the part precedes it. A reader that resolved a font colour where it read it would
        // resolve it against the DEFAULT palette in exactly the workbooks that replace it — and
        // silently, because the substitution is a colour rather than an error. STY/indexed-palette
        // is the pair that makes it falsifiable: two workbooks differing only in that element.
        StyleTable plain = StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.IndexedPalette)).Table;
        StyleTable overridden = StyleRun.BuildFile(Path.Combine(
            RepoPaths.Fixture(StyleFixtures.IndexedPalette),
            StyleFixtures.OverrideInput)).Table;

        // Font 0 is the workbook default and carries no colour; font n+1 states `indexed="n"`.
        for (int index = 0; index < StyleFixtures.PaletteOverride.Count; index++)
        {
            Rgba.TryParseArgb(StyleFixtures.PaletteOverride[index], out Rgba expected).ShouldBeTrue();
            overridden.ResolveFont(index + 1).Color
                .ShouldBe(expected, FormattableString.Invariant($"indexed {index} against the override"));
            plain.ResolveFont(index + 1).Color
                .ShouldBe(IndexedPalette.Default.Table[index], FormattableString.Invariant($"indexed {index}"));
        }

        // The tail the override does not reach still comes back as the default palette, so the
        // reading above is the override and not a wholesale substitution.
        int tail = StyleFixtures.PaletteOverride.Count;
        overridden.ResolveFont(tail + 1).Color.ShouldBe(IndexedPalette.Default.Table[tail]);
    }

    [Theory]
    [InlineData(StyleFixtures.FontsThemeScheme)]
    [InlineData(StyleFixtures.BordersAllStyles)]
    [InlineData(StyleFixtures.AlignmentModel)]
    [InlineData(StyleFixtures.DxfRecords)]
    public void Each_record_fixture_reads_the_same_twice(string fixture)
    {
        // FS-00 §3 R4, over the committed bytes. Worth stating for these four in particular:
        // the colours resolve in a second pass over buffered attributes, so a reading that depended
        // on dictionary or hash order would show up here.
        StyleRunResult first = Run(fixture);
        StyleRunResult second = Run(fixture);

        second.Table.Fonts.ShouldBe(first.Table.Fonts);
        second.Table.Borders.ShouldBe(first.Table.Borders);
        second.Table.CellFormats.ShouldBe(first.Table.CellFormats);
        second.Table.DifferentialFormats.ShouldBe(first.Table.DifferentialFormats);
        second.Warnings.Select(static warning => warning.Message)
            .ShouldBe(first.Warnings.Select(static warning => warning.Message));
    }

    [Fact]
    public void The_synthetic_defaults_carry_the_records_section_6_1_describes()
    {
        // §6.1's "xf 0 = General/default font/no fill/no border", now that the font and border
        // slots hold records rather than a count. Read through a workbook with no style part at
        // all, which is the path that produces them.
        StyleTable table = StyleRun.Build(StylePackage.WithoutStyles()).Table;

        table.Fonts.ShouldHaveSingleItem().ShouldBe(FontRecord.Default);
        table.Borders.ShouldHaveSingleItem().ShouldBe(BorderRecord.None);
        table.ResolveFont(0).ShouldBe(FontRecord.Default);
        table.ResolveBorder(0).ShouldBe(BorderRecord.None);

        // "Default font" names no typeface and no size: §6.1 states neither, and inventing one
        // would be guessing at Excel's built-in workbook font.
        FontRecord.Default.Name.ShouldBeNull();
        FontRecord.Default.SizePt.ShouldBeNull();
        BorderRecord.None.IsDrawn.ShouldBeFalse();
    }

    [Theory]
    [InlineData(StyleFixtures.FontsThemeScheme)]
    [InlineData(StyleFixtures.BordersAllStyles)]
    public void The_shared_theme_fills_every_style_matrix_list_to_its_schema_minimum(string fixture)
    {
        // An empty a:fmtScheme style list is one of the causes each fixture's own README records for
        // desktop Excel refusing the package: CT_StyleMatrix (ECMA-376 Part 1 §20.1.4.1.14) gives
        // each of the four lists a minOccurs of three. Rendlio reads nothing out of them, so
        // no other assertion in the tree would notice them going back to empty and only a probe run
        // on a Windows box with Excel would — which is why this guard exists here instead.
        XElement matrix = XDocument.Parse(Part(fixture, "xl/theme/theme1.xml"))
            .Descendants(Drawing + "fmtScheme")
            .ShouldHaveSingleItem();

        foreach (string list in StyleMatrixLists)
        {
            matrix.Elements(Drawing + list)
                .ShouldHaveSingleItem()
                .Elements()
                .Count()
                .ShouldBe(StyleFixtures.StyleMatrixMinimum, list);
        }
    }

    [Fact]
    public void The_records_theme_format_scheme_decoy_is_present_and_never_read()
    {
        // Filling a:fmtScheme to CT_StyleMatrix's minimum put a colour into this theme that was not
        // there before, so it is filled with the same decoy STY/theme-tints uses and carries the
        // same tripwire: a reader that matched a:srgbClr by NAME across the part, rather than by
        // its position inside a:clrScheme, comes back holding it. Live here because this fixture
        // resolves @theme and @theme+@tint font colours, which is exactly the path that would.
        // StyleFixtureTests.The_tint_fixtures_decoy_colours_are_present_and_not_read is the same
        // pin over theme-tints' own copy.
        string theme = Part(StyleFixtures.FontsThemeScheme, "xl/theme/theme1.xml");
        theme.ShouldContain($"""<a:fmtScheme name="RendlioRecordsFixture"><a:fillStyleLst><a:solidFill><a:srgbClr val="{StyleFixtures.FormatSchemeDecoy}"/>""");

        Rgba.TryParseRgb(StyleFixtures.FormatSchemeDecoy, out Rgba decoy).ShouldBeTrue();

        StyleRunResult run = Run(StyleFixtures.FontsThemeScheme);

        run.Table.Fonts.Select(static font => font.Color).ShouldNotContain(decoy);
        run.Theme.ShouldNotBeNull();
        run.Theme.Slots.ShouldNotContain(decoy);
    }

    [Fact]
    public void Every_border_states_its_children_in_CT_Border_s_sequence()
    {
        // The other cause §Provenance records for this package: `vertical, horizontal, left` —
        // three children out of CT_Border's sequence, with nothing else wrong — and reordering them
        // alone made Excel open the workbook. Rendlio resolves a border child by name, so document
        // order is invisible to every other assertion in this class; a reorder would go green here
        // and silently re-break the bytes. Pinned on all the records rather than the one that had
        // it, and against the schema sequence rather than the literal markup.
        XElement borders = XDocument.Parse(Part(StyleFixtures.BordersAllStyles, "xl/styles.xml"))
            .Descendants(Spreadsheet + "borders")
            .ShouldHaveSingleItem();

        borders.Elements(Spreadsheet + "border").Count().ShouldBe(StyleFixtures.BorderCases.Count);

        foreach (XElement border in borders.Elements(Spreadsheet + "border"))
        {
            int[] positions =
            [
                .. border.Elements()
                    .Select(static child => Array.IndexOf(BorderChildSequence, child.Name.LocalName)),
            ];

            positions.ShouldNotContain(-1, border.ToString());
            positions.ShouldBe([.. positions.Order()], border.ToString());
        }
    }

    /// <summary>The attribute paths a fixture's <b>W2010</b>s name, from its own case table.</summary>
    private static IReadOnlyList<string> UnknownEnumAttributes(string fixture) => fixture switch
    {
        StyleFixtures.FontsThemeScheme =>
            [.. StyleFixtures.FontCases.Select(static one => one.UnknownEnumAttribute).OfType<string>()],
        StyleFixtures.BordersAllStyles =>
            [.. StyleFixtures.BorderCases.Select(static one => one.UnknownEnumAttribute).OfType<string>()],
        StyleFixtures.AlignmentModel =>
            [.. StyleFixtures.AlignmentCases.Select(static one => one.UnknownEnumAttribute).OfType<string>()],
        StyleFixtures.DxfRecords =>
            [.. StyleFixtures.DxfCases.Select(static one => one.UnknownEnumAttribute).OfType<string>()],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Not a record fixture."),
    };

    /// <summary>
    /// The record the §6.2 fixture parsed for the one case writing <paramref name="markup"/>,
    /// which is how these tests name a case: by what the file says, not by its position.
    /// </summary>
    private static DxfRecord Claiming(string markup, StyleTable table)
    {
        (int index, StyleFixtures.DxfCase _) = OnlyCase(one =>
            string.Equals(one.Markup, markup, StringComparison.Ordinal));

        return table.DifferentialFormats[index];
    }

    /// <summary>The one §6.2 case matching <paramref name="match"/>, and where it is in the table.</summary>
    private static (int Index, StyleFixtures.DxfCase Case) OnlyCase(Func<StyleFixtures.DxfCase, bool> match) =>
        StyleFixtures.DxfCases
            .Select(static (one, index) => (Index: index, Case: one))
            .Where(pair => match(pair.Case))
            .ToList()
            .ShouldHaveSingleItem();

    private static IReadOnlyList<BorderEdge> Edges(BorderRecord border) =>
        [border.Left, border.Right, border.Top, border.Bottom, border.Diagonal];

    private static TheoryData<int> Indices(int count)
    {
        var data = new TheoryData<int>();
        for (int index = 0; index < count; index++)
        {
            data.Add(index);
        }

        return data;
    }

    private static StyleRunResult Run(string fixture) => StyleRun.BuildFile(RepoPaths.FixtureInput(fixture));

    /// <summary>The §6.2 fixture's second workbook — the shapes the schema forbids.</summary>
    private static StyleRunResult SchemaInvalidRun() => StyleRun.BuildFile(Path.Combine(
        RepoPaths.Fixture(StyleFixtures.DxfRecords),
        StyleFixtures.SchemaInvalidInput));

    private static string Part(string fixture, string partName)
    {
        using ZipArchive archive = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        ZipArchiveEntry entry = archive.GetEntry(partName)
            ?? throw new InvalidOperationException($"{fixture} has no '{partName}'.");
        using Stream stream = entry.Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
