using System.IO.Compression;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The three FS-01 §6 record fixtures: <c>STY/fonts-theme-scheme</c> (§6.4),
/// <c>STY/borders-all-styles</c> (§6.6) and <c>STY/alignment-model</c> (§6.8).
/// </summary>
/// <remarks>
/// <para>All three run end to end: the committed workbook goes through the real container guards,
/// the real part graph, the real <see cref="ThemeReader"/> and the real
/// <see cref="StyleTableReader"/>, and every record its <c>styles.xml</c> declares is compared to
/// the record the FS makes of it. The expectations are hand-authored in
/// <see cref="StyleFixtures"/> from the section text, never read back from Rendlio, so the
/// comparison is double entry.</para>
/// <para>Fixture hygiene — size, README part counts, and the committed bytes matching the
/// generator — is <see cref="StyleFixtureTests"/>'s, which loops over
/// <see cref="StyleFixtures.All"/> and therefore covers these three the moment they are listed
/// there.</para>
/// </remarks>
public sealed class StyleRecordFixtureTests
{
    /// <summary>Every <c>fonts/font</c> the §6.4 fixture declares, by index.</summary>
    public static TheoryData<int> FontCases => Indices(StyleFixtures.FontCases.Count);

    /// <summary>Every <c>borders/border</c> the §6.6 fixture declares, by index.</summary>
    public static TheoryData<int> BorderCases => Indices(StyleFixtures.BorderCases.Count);

    /// <summary>Every <c>xf</c> the §6.8 fixture declares, by index.</summary>
    public static TheoryData<int> AlignmentCases => Indices(StyleFixtures.AlignmentCases.Count);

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

        // None of the three is ever approximated: the deviation a W2010 records is the value, not
        // the rendering, and claiming otherwise would put a false sentence in the report.
        Run(StyleFixtures.FontsThemeScheme)
            .HasFeature(Features.F_STY_Fonts, FeatureStatus.Approximated).ShouldBeFalse();
        Run(StyleFixtures.BordersAllStyles)
            .HasFeature(Features.F_STY_Borders, FeatureStatus.Approximated).ShouldBeFalse();
        Run(StyleFixtures.AlignmentModel)
            .HasFeature(Features.F_STY_Alignment, FeatureStatus.Approximated).ShouldBeFalse();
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
    public void Each_record_fixture_reads_the_same_twice(string fixture)
    {
        // FS-00 §3 R4, over the committed bytes. Worth stating for these three in particular:
        // the colours resolve in a second pass over buffered attributes, so a reading that depended
        // on dictionary or hash order would show up here.
        StyleRunResult first = Run(fixture);
        StyleRunResult second = Run(fixture);

        second.Table.Fonts.ShouldBe(first.Table.Fonts);
        second.Table.Borders.ShouldBe(first.Table.Borders);
        second.Table.CellFormats.ShouldBe(first.Table.CellFormats);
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

    /// <summary>The attribute paths a fixture's <b>W2010</b>s name, from its own case table.</summary>
    private static IReadOnlyList<string> UnknownEnumAttributes(string fixture) => fixture switch
    {
        StyleFixtures.FontsThemeScheme =>
            [.. StyleFixtures.FontCases.Select(static one => one.UnknownEnumAttribute).OfType<string>()],
        StyleFixtures.BordersAllStyles =>
            [.. StyleFixtures.BorderCases.Select(static one => one.UnknownEnumAttribute).OfType<string>()],
        StyleFixtures.AlignmentModel =>
            [.. StyleFixtures.AlignmentCases.Select(static one => one.UnknownEnumAttribute).OfType<string>()],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Not a record fixture."),
    };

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
