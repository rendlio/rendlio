using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The two FS-01 §6.7 colour fixtures, <c>STY/theme-tints</c> and <c>STY/indexed-palette</c>.
/// </summary>
/// <remarks>
/// <para><c>STY/theme-tints</c> runs end to end: the committed workbook goes through the real
/// container guards, the real part graph and the real <see cref="ThemeReader"/>, and every
/// <c>(@theme, @tint)</c> pair its <c>styles.xml</c> declares is resolved against the theme that
/// came out. The expected bytes are §6.7.2's, computed independently of Rendlio (see
/// <see cref="StyleFixtures"/>).</para>
/// <para><c>STY/indexed-palette</c> is asserted at the resolver level plus package integrity —
/// nothing yet reads <c>styles.xml</c>, so the end-to-end half lands with the styles-core child,
/// which extends this same directory. The integrity assertions read the constructs out of the
/// committed bytes so the fixture cannot drift away from its README while the tests stay green.</para>
/// </remarks>
public sealed class StyleFixtureTests
{
    /// <summary>The counts a README may spell in words rather than digits, indexed by their value.</summary>
    private static readonly string[] NumberWords =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"];

    /// <summary>The four <c>a:fmtScheme</c> style lists ECMA-376 <c>CT_StyleMatrix</c> governs.</summary>
    private static readonly string[] StyleMatrixLists =
        ["fillStyleLst", "lnStyleLst", "effectStyleLst", "bgFillStyleLst"];

    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>Children <c>CT_StyleMatrix</c> requires in each of its four lists.</summary>
    private const int StyleMatrixMinimum = 3;

    /// <summary>Every <c>(@theme, @tint)</c> pair the fixture declares, with its expected colour.</summary>
    public static TheoryData<int, string?, string> TintCases
    {
        get
        {
            var data = new TheoryData<int, string?, string>();
            foreach (StyleFixtures.TintCase one in StyleFixtures.ThemeTintCases)
            {
                data.Add(one.ThemeIndex, Tint(one), one.ExpectedRgb);
            }

            return data;
        }
    }

    [Fact]
    public void The_tint_fixture_parses_its_theme_through_the_real_part_graph()
    {
        ThemeRunResult run = Run();

        run.Fault.ShouldBeNull();
        run.Has(ParseWarnings.MalformedOptionalPart).ShouldBeFalse();
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
        run.Theme.ShouldNotBeNull();

        // Every slot the fixture declares, by name, against the theme part's own bytes.
        foreach ((string slot, string rgb) in StyleFixtures.ThemeTintSlots)
        {
            Rgba.TryParseRgb(rgb, out Rgba expected).ShouldBeTrue(rgb);
            run.Theme.Color(ThemeSlotNames.Of(slot)).ShouldBe(expected, slot);
        }

        run.Theme.MajorLatinTypeface.ShouldBe(StyleFixtures.MajorLatinTypeface);
        run.Theme.MinorLatinTypeface.ShouldBe(StyleFixtures.MinorLatinTypeface);
        run.Feature(Features.F_STY_ColorsTheme, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void The_tint_fixtures_decoy_colours_are_present_and_not_read()
    {
        // The tripwires are what make every reading above falsifiable: an a:srgbClr inside
        // a:fmtScheme and a whole spare a:clrScheme inside a:extraClrSchemeLst. First that the
        // committed bytes still carry them, then that no slot came back holding one.
        string theme = Part(StyleFixtures.ThemeTints, StyleFixtures.PrimaryInput, "xl/theme/theme1.xml");

        theme.ShouldContain($"""<a:fillStyleLst><a:solidFill><a:srgbClr val="{StyleFixtures.FormatSchemeDecoy}"/>""");
        theme.ShouldContain("<a:extraClrSchemeLst>");
        Regex.Count(theme, Regex.Escape($"val=\"{StyleFixtures.ExtraSchemeDecoy}\""))
            .ShouldBe(ResolvedTheme.SlotCount);

        ThemeRunResult run = Run();

        run.Theme.ShouldNotBeNull();
        Rgba.TryParseRgb(StyleFixtures.FormatSchemeDecoy, out Rgba formatDecoy).ShouldBeTrue();
        Rgba.TryParseRgb(StyleFixtures.ExtraSchemeDecoy, out Rgba extraDecoy).ShouldBeTrue();
        run.Theme.Slots.ShouldNotContain(formatDecoy);
        run.Theme.Slots.ShouldNotContain(extraDecoy);
    }

    [Theory]
    [MemberData(nameof(TintCases))]
    public void Every_theme_and_tint_pair_resolves_to_the_bytes_section_6_7_2_computes(
        int themeIndex,
        string? tint,
        string expectedRgb)
    {
        ThemeRunResult run = Run();
        run.Theme.ShouldNotBeNull();

        ResolvedColor resolved = ColorResolver.Resolve(
            new ColorAttributes(null, null, themeIndex.ToString(CultureInfo.InvariantCulture), tint, null),
            ColorContext.TextOrBorder,
            run.Theme,
            IndexedPalette.Default);

        Rgba.TryParseRgb(expectedRgb, out Rgba expected).ShouldBeTrue(expectedRgb);
        resolved.ShouldBe(new ResolvedColor(expected, ColorRule.Theme, ColorDeviations.None));
        resolved.Color.IsOpaque.ShouldBeTrue();
    }

    [Fact]
    public void The_tint_fixtures_styles_declare_exactly_the_pairs_its_README_tabulates()
    {
        // Package integrity. The README's ground-truth table was computed for these pairs; a
        // regeneration that changed them would leave the FS and the README citing a table that no
        // longer describes the file, and every assertion above would still pass.
        string styles = Part(StyleFixtures.ThemeTints, StyleFixtures.PrimaryInput, "xl/styles.xml");

        foreach (StyleFixtures.TintCase one in StyleFixtures.ThemeTintCases)
        {
            string attributes = Tint(one) is string tint
                ? FormattableString.Invariant($" theme=\"{one.ThemeIndex}\" tint=\"{tint}\"")
                : FormattableString.Invariant($" theme=\"{one.ThemeIndex}\"");

            styles.ShouldContain($"<color{attributes}/>");
            styles.ShouldContain($"<fgColor{attributes}/>");
        }

        // Once as a font colour and once as a fill foreground, so the styles-core child can assert
        // that the two paths agree.
        Regex.Count(styles, "<color ").ShouldBe(StyleFixtures.ThemeTintCases.Count);
        Regex.Count(styles, "<fgColor ").ShouldBe(StyleFixtures.ThemeTintCases.Count);
    }

    [Fact]
    public void The_tint_fixture_reads_the_same_twice()
    {
        // FS-00 §3 R4, over the committed bytes rather than over a synthetic package.
        ThemeRunResult first = Run();
        ThemeRunResult second = Run();

        first.Theme.ShouldNotBeNull();
        second.Theme.ShouldNotBeNull();
        second.Theme.Slots.ShouldBe(first.Theme.Slots);
        second.Report.Warnings.Select(static warning => warning.Message)
            .ShouldBe(first.Report.Warnings.Select(static warning => warning.Message));
    }

    [Fact]
    public void The_palette_fixture_declares_every_index_section_6_7_1_addresses_and_one_it_does_not()
    {
        string styles = Part(StyleFixtures.IndexedPalette, StyleFixtures.PrimaryInput, "xl/styles.xml");

        foreach (int index in StyleFixtures.IndexedFontCases)
        {
            styles.ShouldContain(FormattableString.Invariant($"<color indexed=\"{index}\"/>"));
        }

        // The out-of-palette index is the W2005 drive, and it must be exactly one past the range.
        StyleFixtures.OutOfPaletteIndex.ShouldBe(IndexedPalette.MaxIndex + 1);
        styles.ShouldContain(
            FormattableString.Invariant($"<color indexed=\"{StyleFixtures.OutOfPaletteIndex}\"/>"));

        // And the two bgColor cases, on a non-solid pattern so bgColor is not ignored (§6.5).
        foreach (int index in StyleFixtures.IndexedBackgroundCases)
        {
            styles.ShouldContain(FormattableString.Invariant($"<bgColor indexed=\"{index}\"/>"));
        }

        styles.ShouldContain("patternType=\"lightGray\"");
    }

    [Fact]
    public void Every_index_the_palette_fixture_declares_resolves_as_section_6_7_1_states()
    {
        // Resolver-level, which is this child's half of the fixture: the workbook is created here
        // and the end-to-end reading lands with the styles-core child.
        foreach (int index in StyleFixtures.IndexedFontCases)
        {
            ResolvedColor resolved = Resolve(index, ColorContext.TextOrBorder, IndexedPalette.Default);

            if (index <= IndexedPalette.MaxIndex)
            {
                resolved.Deviations.ShouldBe(
                    ColorDeviations.None,
                    FormattableString.Invariant($"index {index}"));
                resolved.Color.IsOpaque.ShouldBeTrue(FormattableString.Invariant($"index {index}"));
            }
            else
            {
                resolved.ShouldBe(
                    new ResolvedColor(Rgba.Black, ColorRule.Indexed, ColorDeviations.IndexedOutOfPalette));
            }
        }
    }

    [Fact]
    public void The_palette_fixtures_override_workbook_declares_a_partial_list()
    {
        // "replaces the palette from index 0 upward in file order with missing tail keeping
        // defaults" — the rule is only falsifiable if the list is genuinely partial.
        string styles = Part(StyleFixtures.IndexedPalette, StyleFixtures.OverrideInput, "xl/styles.xml");
        string plain = Part(StyleFixtures.IndexedPalette, StyleFixtures.PrimaryInput, "xl/styles.xml");

        StyleFixtures.PaletteOverride.Count.ShouldBeLessThan(IndexedPalette.TableSize);
        styles.ShouldContain("<colors><indexedColors>");
        foreach (string rgb in StyleFixtures.PaletteOverride)
        {
            styles.ShouldContain(FormattableString.Invariant($"<rgbColor rgb=\"{rgb}\"/>"));
        }

        Regex.Count(styles, "<rgbColor ").ShouldBe(StyleFixtures.PaletteOverride.Count);

        // The two workbooks differ only in the colors element, so any reading that changes between
        // them is the override and nothing else. `colors` is the last child of styleSheet in
        // CT_Stylesheet's sequence, which is what makes the substitution below exact.
        plain.ShouldNotContain("<colors>");
        string declared = "<colors><indexedColors>"
            + string.Concat(StyleFixtures.PaletteOverride.Select(static rgb =>
                FormattableString.Invariant($"<rgbColor rgb=\"{rgb}\"/>")))
            + "</indexedColors></colors>";
        styles.ShouldBe(plain.Replace("</styleSheet>", declared + "</styleSheet>", StringComparison.Ordinal));
    }

    [Fact]
    public void The_override_replaces_the_head_of_the_palette_and_leaves_the_tail()
    {
        IndexedPalette palette = FixtureOverride();

        for (int index = 0; index < StyleFixtures.PaletteOverride.Count; index++)
        {
            // rgbColor/@rgb is 8-hex-digit ARGB and §6.7 ignores the alpha nibble pair.
            Rgba.TryParseArgb(StyleFixtures.PaletteOverride[index], out Rgba expected).ShouldBeTrue();
            Resolve(index, ColorContext.TextOrBorder, palette).Color
                .ShouldBe(expected, FormattableString.Invariant($"index {index}"));
        }

        for (int index = StyleFixtures.PaletteOverride.Count; index < IndexedPalette.TableSize; index++)
        {
            Resolve(index, ColorContext.TextOrBorder, palette).Color
                .ShouldBe(IndexedPalette.Default.Table[index], FormattableString.Invariant($"index {index}"));
        }
    }

    [Fact]
    public void The_override_reaches_the_FS_02_hand_off()
    {
        // FS-01 §6.7.1's last paragraph: the 56-entry legacy palette FS-02 §1's Compile takes
        // carries the override, so a [ColorN] modifier resolves against the workbook's palette
        // rather than the default one.
        IndexedPalette palette = FixtureOverride();

        palette.Legacy.Count.ShouldBe(IndexedPalette.LegacyHandoffSize);
        palette.LegacyValues.Count.ShouldBe(IndexedPalette.LegacyHandoffSize);
        Rgba.TryParseArgb(StyleFixtures.PaletteOverride[0], out Rgba first).ShouldBeTrue();
        palette.Legacy[0].ShouldBe(first);
        palette.LegacyValues[0].ShouldBe(first.Value);
        palette.Legacy[StyleFixtures.PaletteOverride.Count].ShouldBe(
            IndexedPalette.Default.Table[StyleFixtures.PaletteOverride.Count]);
    }

    [Fact]
    public void The_override_reaches_the_palette_through_the_real_styles_parse()
    {
        // The end-to-end half the README promised the styles-core child: the `colors/indexedColors`
        // element is read out of the committed bytes by the real StyleTableReader, not handed to
        // IndexedPalette.WithOverride by the test.
        StyleRunResult overridden = StyleRun.BuildFile(
            Path.Combine(RepoPaths.Fixture(StyleFixtures.IndexedPalette), StyleFixtures.OverrideInput));

        overridden.Fault.ShouldBeNull();
        overridden.Has(ParseWarnings.InvalidColour).ShouldBeFalse();

        IndexedPalette parsed = overridden.Table.Palette;
        for (int index = 0; index < StyleFixtures.PaletteOverride.Count; index++)
        {
            Rgba.TryParseArgb(StyleFixtures.PaletteOverride[index], out Rgba expected).ShouldBeTrue();
            parsed.Table[index].ShouldBe(expected, FormattableString.Invariant($"index {index}"));
        }

        // Index 8 is the falsifier the README singles out: the default palette repeats 0–7 at
        // 8–15, so an override applied by value rather than by position would move both.
        parsed.Table[StyleFixtures.PaletteOverride.Count]
            .ShouldBe(IndexedPalette.Default.Table[StyleFixtures.PaletteOverride.Count]);
        parsed.Table[8].ShouldBe(IndexedPalette.Default.Table[8]);

        // And the FS-02 §1 hand-off carries it, out of the real parse this time.
        Rgba.TryParseArgb(StyleFixtures.PaletteOverride[0], out Rgba first).ShouldBeTrue();
        parsed.LegacyValues.Count.ShouldBe(IndexedPalette.LegacyHandoffSize);
        parsed.LegacyValues[0].ShouldBe(first.Value);
        parsed.LegacyValues[8].ShouldBe(IndexedPalette.Default.Table[8].Value);
    }

    [Fact]
    public void The_palette_fixture_without_the_colors_element_parses_to_the_default_palette()
    {
        // The other half of the pair: the two workbooks differ by exactly the `colors` element, so
        // this is what makes the override above attributable to it and to nothing else.
        StyleRunResult plain = StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.IndexedPalette));

        plain.Fault.ShouldBeNull();
        plain.Table.Palette.ShouldBeSameAs(IndexedPalette.Default);

        // The fixture's 67 fonts are parsed records now (§6.4) and FontCount is derived from them;
        // its 69 fills are still counted slots, which is what gives an xf's fillId a range to be
        // checked against while §6.5 owns what is inside one.
        plain.Table.FontCount.ShouldBe(StyleFixtures.IndexedFontCases.Count + 1);
        plain.Table.FillCount.ShouldBe(
            StyleFixtures.IndexedFontCases.Count + StyleFixtures.IndexedBackgroundCases.Count + 2);
    }

    [Fact]
    public void Both_fixtures_are_well_under_the_committed_size_limit()
    {
        // CONTRIBUTING.md's fixture rule. Generated packages grow quietly, and 66 style records is the
        // kind of fixture that could.
        foreach (string fixture in StyleFixtures.All)
        {
            foreach ((string fileName, byte[] _) in StyleFixtures.Files(fixture))
            {
                var file = new FileInfo(Path.Combine(RepoPaths.Fixture(fixture), fileName));

                file.Exists.ShouldBeTrue(file.FullName);
                file.Length.ShouldBeLessThan(200 * 1024, file.FullName);
            }
        }
    }

    [Fact]
    public void The_committed_parts_are_what_the_generator_produces()
    {
        // The generator and the tree must not drift: a change to StyleFixtures that was never
        // regenerated would otherwise leave the tests reading one workbook and the README
        // describing another. Regenerate with
        // RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FixtureRegeneration
        //
        // Compared part by part rather than byte by byte: the parts are the contract, while the
        // container bytes also carry whatever the runtime's deflate happens to emit, and pinning
        // that would fail on a host whose compressor differs without anything being wrong.
        foreach (string fixture in StyleFixtures.All)
        {
            foreach ((string fileName, byte[] bytes) in StyleFixtures.Files(fixture))
            {
                string path = Path.Combine(RepoPaths.Fixture(fixture), fileName);
                Dictionary<string, string> committed = Parts(File.ReadAllBytes(path));
                Dictionary<string, string> generated = Parts(bytes);

                committed.Keys.Order(StringComparer.Ordinal)
                    .ShouldBe(generated.Keys.Order(StringComparer.Ordinal), path);
                foreach ((string part, string content) in generated)
                {
                    committed[part].ShouldBe(content, $"{path}!{part}");
                }
            }
        }
    }

    [Fact]
    public void The_tint_fixtures_theme_keeps_the_style_matrix_entries_desktop_Excel_requires()
    {
        // RE-141's root cause for this fixture, kept as an invariant rather than only as a hash.
        // These four lists held one fill and three empties; CT_StyleMatrix requires three children
        // in each, and desktop Excel enforces all four independently — shortening any single one
        // brings the refusal back, bisected per list in
        // the unpublished oracle-probe record RE-141-fixture-refusals §2.
        //
        // spec/excel-verdicts.json's sha256 already notices if these bytes move, but all it can say
        // is "the hash differs". On a checkout with no desktop Excel — CI, and everything that is
        // not Windows — the plausible answer to that is to refresh the hash, which would quietly
        // re-ship a workbook Excel cannot open. This names the construct instead.
        var theme = new XmlDocument();
        theme.LoadXml(Part(StyleFixtures.ThemeTints, StyleFixtures.PrimaryInput, "xl/theme/theme1.xml"));

        var namespaces = new XmlNamespaceManager(theme.NameTable);
        namespaces.AddNamespace("a", DrawingMl);

        foreach (string list in StyleMatrixLists)
        {
            XmlNodeList? entries = theme.SelectNodes($"//a:fmtScheme/a:{list}/*", namespaces);

            entries.ShouldNotBeNull(list);
            entries.Count.ShouldBeGreaterThanOrEqualTo(
                StyleMatrixMinimum,
                $"a:{list} is short — desktop Excel refuses the whole workbook for it (RE-141 §2)");
        }
    }

    [Fact]
    public void The_tint_fixtures_README_counts_the_pairs_its_styles_part_actually_declares()
    {
        // The README's own assertion 5 says styles.xml "still declares exactly those N pairs", but
        // the test that enforces it counts against StyleFixtures.ThemeTintCases — a transcription
        // compared to itself. Nothing was reading the README's number, so the prose could disagree
        // with the bytes and with the generator and stay green. This closes that: every count the
        // README states about the pairs is compared to the committed styles part.
        //
        // A fixture README is the provenance document CONTRIBUTING.md requires beside every input.xlsx.
        // A number in it that the fixture contradicts is a defect in the fixture, the same way a
        // wrong row in spec/fuzz-seeds/README.md is (FuzzSeedProvenanceTests sets the precedent).
        string styles = Part(StyleFixtures.ThemeTints, StyleFixtures.PrimaryInput, "xl/styles.xml");
        int colors = Regex.Count(styles, "<color ");
        int fills = Regex.Count(styles, "<fgColor ");

        colors.ShouldBe(fills, "each pair is declared once as text and once as a fill");
        colors.ShouldBe(StyleFixtures.ThemeTintCases.Count, "the generator and the committed bytes");

        IReadOnlyList<int> claimed = ClaimedCounts(
            Readme(StyleFixtures.ThemeTints),
            @"\b(\d+)\b(?=\s+(?:`[^`\n]*`\s+)*pairs?\b)");

        claimed.ShouldNotBeEmpty($"{StyleFixtures.ThemeTints}/README.md states no pair count to check");
        foreach (int one in claimed)
        {
            one.ShouldBe(colors, $"{StyleFixtures.ThemeTints}/README.md's stated pair count");
        }
    }

    [Fact]
    public void Each_fixtures_README_counts_the_parts_its_workbooks_actually_hold()
    {
        // The same drift, one level up: both READMEs describe the package shape in prose ("N parts:
        // the five of a minimal workbook plus ..."), and a part added to or dropped from the
        // generator would leave that sentence describing a workbook that no longer exists.
        foreach (string fixture in StyleFixtures.All)
        {
            IReadOnlyList<int> claimed = ClaimedCounts(
                Readme(fixture),
                @"\b(One|Two|Three|Four|Five|Six|Seven|Eight|Nine|Ten|\d+)\s+parts\b");

            claimed.ShouldNotBeEmpty($"{fixture}/README.md states no part count to check");
            foreach ((string fileName, byte[] _) in StyleFixtures.Files(fixture))
            {
                int parts = Parts(File.ReadAllBytes(Path.Combine(RepoPaths.Fixture(fixture), fileName))).Count;
                foreach (int one in claimed)
                {
                    one.ShouldBe(parts, $"{fixture}/README.md's stated part count vs {fileName}");
                }
            }
        }
    }

    private static string Readme(string fixture) =>
        File.ReadAllText(Path.Combine(RepoPaths.Fixture(fixture), "README.md"));

    /// <summary>
    /// Every count a README states, read as a number whether it is spelled in digits or in words.
    /// </summary>
    private static IReadOnlyList<int> ClaimedCounts(string readme, string pattern) =>
    [
        .. Regex.Matches(readme, pattern, RegexOptions.IgnoreCase)
            .Select(static match => match.Groups[1].Value)
            .Select(static text => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                ? value
                : Array.IndexOf(NumberWords, text.ToLowerInvariant())),
    ];

    private static ThemeRunResult Run() =>
        ThemeRun.BuildFile(Path.Combine(
            RepoPaths.Fixture(StyleFixtures.ThemeTints),
            StyleFixtures.PrimaryInput));

    private static IndexedPalette FixtureOverride() => IndexedPalette.WithOverride(
    [
        .. StyleFixtures.PaletteOverride.Select(static rgb =>
        {
            Rgba.TryParseArgb(rgb, out Rgba color).ShouldBeTrue(rgb);
            return color;
        }),
    ]);

    private static ResolvedColor Resolve(int index, ColorContext context, IndexedPalette palette) =>
        ColorResolver.Resolve(
            new ColorAttributes(null, null, null, null, index.ToString(CultureInfo.InvariantCulture)),
            context,
            theme: null,
            palette);

    private static string? Tint(StyleFixtures.TintCase one) => one.Tint is double value
        ? value.ToString("0.#####", CultureInfo.InvariantCulture)
        : null;

    private static string Part(string fixture, string workbook, string partName)
    {
        using ZipArchive archive = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(fixture), workbook));
        ZipArchiveEntry entry = archive.GetEntry(partName)
            ?? throw new InvalidOperationException($"{fixture}/{workbook} has no '{partName}'.");
        using Stream stream = entry.Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static Dictionary<string, string> Parts(byte[] container)
    {
        using var stream = new MemoryStream(container, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream content = entry.Open();
            using var reader = new StreamReader(content);
            parts.Add(entry.FullName, reader.ReadToEnd());
        }

        return parts;
    }
}
