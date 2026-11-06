using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §6.5's three fill fixtures, read end to end through the real container guards, the real
/// part graph and the real <see cref="StyleTableReader"/>: <c>STY/pattern-fills-all</c>,
/// <c>STY/gradient-m1</c> and <c>STY/fill-color-defaults</c>.
/// </summary>
/// <remarks>
/// <para>Every expected colour below is a literal, computed from §6.5's blend and interpolation
/// rules independently of Rendlio and tabulated in each fixture's <c>README.md</c>. That is what
/// makes these tests double entry rather than a restatement of the implementation.</para>
/// <para><c>STY/fill-color-defaults</c> is the fixture that resolved <b>OPEN-7</b>, and its README's
/// assertions 1–7 have been "the contract rather than running tests" since it was committed,
/// because nothing read <c>styles.xml</c>'s fills. They run now. The package-integrity half stays
/// where it is, in <see cref="Fs01ProbeFixturePackageTests"/>: it is what keeps the truth table the
/// FS cites honest about the bytes, and an end-to-end assertion cannot do that job.</para>
/// </remarks>
public sealed class FillFixtureTests
{
    /// <summary>FS-01 §6.5 — the eight patternTypes the OPEN-7 probe measured.</summary>
    private const string FillDefaults = "STY/fill-color-defaults";

    /// <summary>How many <c>fill</c> records precede the omission matrix in <see cref="FillDefaults"/>.</summary>
    private const int FillDefaultsBase = 2;

    /// <summary>
    /// <see cref="FillDefaults"/>'s matrix, in the order its <c>fills</c> table writes it: eight
    /// patternTypes × the four colour-omission variants, `fgColor` green and `bgColor` red.
    /// </summary>
    /// <remarks>
    /// Row 1 is the headline OPEN-7 case: <c>solid</c> with only a <c>bgColor</c> paints
    /// <b>black</b>, not red and not white. Row 2 is <c>none</c>, which paints nothing whatever the
    /// colours say.
    /// </remarks>
    public static TheoryData<OmissionCase> OmissionCases
    {
        get
        {
            var data = new TheoryData<OmissionCase>();
            foreach (OmissionCase one in Omissions)
            {
                data.Add(one);
            }

            return data;
        }
    }

    private static OmissionCase[] Omissions { get; } =
    [
        new("solid", "00FF00", "00FF00", "000000", "000000"),
        new("none", null, null, null, null),
        new("gray125", "DF2000", "DFFFDF", "DF0000", "DFDFDF"),
        new("lightGray", "BF4000", "BFFFBF", "BF0000", "BFBFBF"),
        new("mediumGray", "808000", "80FF80", "800000", "808080"),
        new("darkGrid", "40BF00", "40FF40", "400000", "404040"),
        new("lightHorizontal", "BF4000", "BFFFBF", "BF0000", "BFBFBF"),
        new("darkVertical", "808000", "80FF80", "800000", "808080"),
    ];

    // ------------------------------------------------------------- STY/pattern-fills-all

    [Fact]
    public void The_pattern_fixture_declares_all_nineteen_patternTypes_once_each()
    {
        StyleTable table = Read(StyleFixtures.PatternFillsAll).Table;

        table.Fills.Count.ShouldBe(19);
        table.FillCount.ShouldBe(19);

        PatternType[] parsed = [.. table.Fills.Select(fill => fill.ShouldBeOfType<Fill.Pattern>().Type)];
        parsed.ShouldBe([.. StyleFixtures.PatternFillCases.Select(one => one.Pattern)]);
        parsed.Distinct().Count().ShouldBe(19);
        parsed.ShouldBe(Enum.GetValues<PatternType>(), ignoreOrder: true);
    }

    [Fact]
    public void Every_pattern_blends_to_the_bytes_its_README_tabulates()
    {
        StyleTable table = Read(StyleFixtures.PatternFillsAll).Table;

        for (int fillId = 0; fillId < StyleFixtures.PatternFillCases.Count; fillId++)
        {
            StyleFixtures.PatternFillCase one = StyleFixtures.PatternFillCases[fillId];
            Fill.Pattern fill = table.Fills[fillId].ShouldBeOfType<Fill.Pattern>();

            // The coverage the blend used, from the FS table, and then the blend itself.
            PatternFills.Coverage(one.Pattern).ShouldBe(one.Coverage, one.Spelling);
            fill.M1Solid.ShouldBe(Expected(one.ExpectedRgb), one.Spelling);
        }
    }

    [Fact]
    public void The_two_bare_fills_take_section_6_5s_omitted_colour_defaults()
    {
        // Fills 0 and 1 declare no colour element at all, which makes fill 1 this fixture's OPEN-7
        // case: #DFDFDF can only come from opaque black over opaque white at c = 0.125.
        StyleTable table = Read(StyleFixtures.PatternFillsAll).Table;

        foreach (int fillId in (int[])[0, 1])
        {
            Fill.Pattern bare = table.Fills[fillId].ShouldBeOfType<Fill.Pattern>();
            bare.Foreground.ShouldBe(Rgba.Black);
            bare.Background.ShouldBe(Rgba.White);
        }

        table.Fills[1].M1Solid.ShouldBe(Rgba.FromRgb(0xDF, 0xDF, 0xDF));
    }

    [Fact]
    public void A_solid_fill_keeps_the_background_it_does_not_paint()
    {
        // §6.5 ignores a solid fill's bgColor when painting. Ignoring is not discarding: the model
        // records what the file said, so the compat report and M4 both still see it.
        Fill.Pattern solid = Read(StyleFixtures.PatternFillsAll).Table.Fills[2].ShouldBeOfType<Fill.Pattern>();

        solid.Type.ShouldBe(PatternType.Solid);
        solid.Foreground.ShouldBe(Parse(StyleFixtures.PatternForeground[2..]));
        solid.Background.ShouldBe(Parse(StyleFixtures.PatternBackground[2..]));
        solid.M1Solid.ShouldBe(solid.Foreground);
    }

    [Fact]
    public void The_pattern_fixture_raises_exactly_seventeen_W2003()
    {
        // The count the fixture exists for: 19 records minus the two §6.5 renders faithfully. It is
        // 17 under OPEN-29 (k) too, because the fixture gives all 19 fills a cellXfs entry of their
        // own and cells A1:A19 to name them — asserted below, since the count would silently drop
        // if that ever stopped being true.
        StyleRunResult run = Read(StyleFixtures.PatternFillsAll);

        run.Table.CellFormats.Select(static format => format.FillId)
            .ShouldBe([.. Enumerable.Range(0, StyleFixtures.PatternFillCases.Count)]);

        run.Count(ParseWarnings.PatternFillApproximated).ShouldBe(17);
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).Count.ShouldBe(17);
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).Count.ShouldBe(2);

        // Every W2003 quotes its own patternType, in the order the part wrote the fills — FS-09 §6's
        // warning sort is stable, so ties keep the order the pipeline recorded them in.
        run.Warnings.Where(warning =>
                string.Equals(warning.Code, ParseWarnings.PatternFillApproximated, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([
                .. StyleFixtures.PatternFillCases
                    .Where(one => PatternFills.IsApproximated(one.Pattern))
                    .Select(one => $"Pattern fill '{one.Spelling}' approximated as coverage blend."),
            ]);

        // No colour and no enum deviation: every colour is a literal @rgb and every spelling is
        // one of §6.5's nineteen.
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
        run.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
    }

    [Fact]
    public void The_pattern_fixture_claims_neither_the_exact_tiling_nor_a_gradient()
    {
        // F-STY-fills-pattern-exact is M4 (OPEN-2's bitmaps) and this WI must not claim it; the
        // workbook declares no gradientFill either.
        CompatibilityReport report = Read(StyleFixtures.PatternFillsAll).Report;

        report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_STY_FillsPatternExact, StringComparison.Ordinal));
        report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_STY_FillsGradient, StringComparison.Ordinal));
    }

    // ------------------------------------------------------------- STY/gradient-m1

    [Fact]
    public void Every_gradient_keeps_the_geometry_and_the_stops_its_README_tabulates()
    {
        StyleTable table = Read(StyleFixtures.GradientM1).Table;

        table.Fills.Count.ShouldBe(StyleFixtures.GradientCases.Count + StyleFixtures.BaseFillCount);

        for (int index = 0; index < StyleFixtures.GradientCases.Count; index++)
        {
            StyleFixtures.GradientCase one = StyleFixtures.GradientCases[index];
            Fill.Gradient fill = table.Fills[index + StyleFixtures.BaseFillCount]
                .ShouldBeOfType<Fill.Gradient>();

            fill.Type.ShouldBe(one.ExpectedType, one.Label);
            fill.Degree.ShouldBe(one.ExpectedDegree, one.Label);
            fill.Left.ShouldBe(one.ExpectedLeft, one.Label);
            fill.Right.ShouldBe(one.ExpectedRight, one.Label);
            fill.Top.ShouldBe(one.ExpectedTop, one.Label);
            fill.Bottom.ShouldBe(one.ExpectedBottom, one.Label);

            // Document order, not sorted: §6.5's M4 bands read the file's own stops, and the
            // midpoint rule does its own ordering.
            fill.Stops.Select(static stop => stop.Position)
                .ShouldBe([.. one.Stops.Select(static stop => stop.Position)], one.Label);
            fill.Stops.Select(static stop => stop.Color)
                .ShouldBe([.. one.Stops.Select(static stop => Parse(stop.Rgb[2..]))], one.Label);
        }
    }

    [Fact]
    public void Every_gradient_paints_the_midpoint_solid_its_README_tabulates()
    {
        StyleTable table = Read(StyleFixtures.GradientM1).Table;

        for (int index = 0; index < StyleFixtures.GradientCases.Count; index++)
        {
            StyleFixtures.GradientCase one = StyleFixtures.GradientCases[index];
            Fill fill = table.Fills[index + StyleFixtures.BaseFillCount];

            fill.M1Solid.ShouldBe(Expected(one.ExpectedMidpointRgb), one.Label);
            if (fill.M1Solid is Rgba painted)
            {
                painted.IsOpaque.ShouldBeTrue(one.Label);
            }
        }
    }

    [Fact]
    public void The_gradient_fixture_raises_one_W2004_per_record_and_nothing_faithful()
    {
        StyleRunResult run = Read(StyleFixtures.GradientM1);

        run.Count(ParseWarnings.GradientFillApproximated).ShouldBe(StyleFixtures.GradientCases.Count);
        run.Feature(Features.F_STY_FillsGradient, FeatureStatus.Approximated)
            .Count
            .ShouldBe(StyleFixtures.GradientCases.Count);
        run.HasFeature(Features.F_STY_FillsGradient, FeatureStatus.Rendered).ShouldBeFalse();

        // Including the record with no stops: the file asked for a gradient and M1 renders none
        // either way, so it is an occurrence like the rest (OPEN-29 (f)).
        StyleFixtures.GradientCases.Count(static one => one.ExpectedMidpointRgb is null).ShouldBe(1);

        // Fill 1 — the bare `gray125` §6.5 approximates — reports NOTHING: no cellXfs entry and no
        // cellStyleXfs entry names it, so it paints nothing and OPEN-29 (k) has no deviation to
        // record. This fixture is where that rule is pinned end to end, and where the two halves of
        // (k) are visible side by side: fill 0 (`none`) is named by cellStyleXfs[0] and nothing
        // else, and a named-style reference is enough to make it selectable — so it reports
        // `rendered`, which is the only F-STY-fills-pattern entry in the whole part.
        run.Table.Fills[1].ShouldBeOfType<Fill.Pattern>().Type.ShouldBe(PatternType.Gray125);
        run.Table.CellFormats.Select(static format => format.FillId)
            .ShouldBe([.. Enumerable.Range(StyleFixtures.BaseFillCount, StyleFixtures.GradientCases.Count)]);
        run.Table.NamedFormats.Select(static format => format.FillId).ShouldBe([0]);

        run.Has(ParseWarnings.PatternFillApproximated).ShouldBeFalse();
        run.HasFeature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).ShouldBeFalse();
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).Count.ShouldBe(1);

        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
        run.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();

        // §7's status policy: everything here is "rendered inexactly", which is exit 1 — a gradient
        // must not escalate to the exit 2 an `unsupported` occurrence would produce.
        run.ExitCode.ShouldBe(1);
        run.Status.ShouldBe(ReportStatus.Warnings);
    }

    // ------------------------------------------------------------- STY/fill-color-defaults

    [Theory]
    [MemberData(nameof(OmissionCases))]
    public void Every_omission_variant_resolves_the_way_the_oracle_measured(OmissionCase one)
    {
        // README assertions 1-6, now executable: omitted fgColor = FF000000, omitted bgColor =
        // FFFFFFFF, both present = the written colours unswapped, `solid` = fgColor with bgColor
        // ignored, `solid` with only a bgColor = BLACK, `none` = nothing.
        StyleTable table = Read(FillDefaults).Table;
        int fillId = FillDefaultsBase + (Array.IndexOf(Omissions, one) * 4);

        Fill.Pattern both = table.Fills[fillId].ShouldBeOfType<Fill.Pattern>();
        Fill.Pattern foregroundOnly = table.Fills[fillId + 1].ShouldBeOfType<Fill.Pattern>();
        Fill.Pattern backgroundOnly = table.Fills[fillId + 2].ShouldBeOfType<Fill.Pattern>();
        Fill.Pattern neither = table.Fills[fillId + 3].ShouldBeOfType<Fill.Pattern>();

        var green = Rgba.FromRgb(0x00, 0xFF, 0x00);
        var red = Rgba.FromRgb(0xFF, 0x00, 0x00);

        // The resolved pair, before §6.5 decides what to do with it.
        both.Foreground.ShouldBe(green, one.PatternType);
        both.Background.ShouldBe(red, one.PatternType);
        foregroundOnly.Foreground.ShouldBe(green, one.PatternType);
        foregroundOnly.Background.ShouldBe(Rgba.White, one.PatternType);
        backgroundOnly.Foreground.ShouldBe(Rgba.Black, one.PatternType);
        backgroundOnly.Background.ShouldBe(red, one.PatternType);
        neither.Foreground.ShouldBe(Rgba.Black, one.PatternType);
        neither.Background.ShouldBe(Rgba.White, one.PatternType);

        // And what it paints.
        both.M1Solid.ShouldBe(Expected(one.Both), one.PatternType);
        foregroundOnly.M1Solid.ShouldBe(Expected(one.ForegroundOnly), one.PatternType);
        backgroundOnly.M1Solid.ShouldBe(Expected(one.BackgroundOnly), one.PatternType);
        neither.M1Solid.ShouldBe(Expected(one.Neither), one.PatternType);
    }

    [Fact]
    public void The_solid_fill_carrying_only_a_bgColor_prints_black()
    {
        // The one assertion its README calls out as worth a regression test on its own: D2 must not
        // render red and must not render white. Located by markup rather than by index, so the
        // claim survives a renumbering of the fixture.
        StyleTable table = Read(FillDefaults).Table;

        Fill.Pattern[] solids =
        [
            .. table.Fills.OfType<Fill.Pattern>().Where(static fill => fill.Type == PatternType.Solid),
        ];

        solids.Length.ShouldBe(4);
        solids.Count(static fill => fill.M1Solid == Rgba.Black).ShouldBe(2);
        solids.Where(static fill => fill.M1Solid == Rgba.Black)
            .ShouldAllBe(fill => fill.Foreground == Rgba.Black);
    }

    [Fact]
    public void The_defaults_fixture_raises_one_W2003_per_approximated_cell()
    {
        // README assertion 7's own number: **24**, one per non-solid cell. The part holds 25 records
        // §6.5 approximates, but the 25th is the bare `gray125` at fillId 1 that no `xf` names — it
        // paints nothing, so OPEN-29 (k) leaves it silent and the README's count is the right one.
        StyleRunResult run = Read(FillDefaults);

        int approximatedRecords = run.Table.Fills.Count(static fill =>
            fill is Fill.Pattern pattern && PatternFills.IsApproximated(pattern.Type));

        run.Table.Fills.Count.ShouldBe(34);
        approximatedRecords.ShouldBe(25);
        run.Table.CellFormats.ShouldNotContain(static format => format.FillId == 1);

        run.Count(ParseWarnings.PatternFillApproximated).ShouldBe(24);
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).Count.ShouldBe(24);

        // The other nine selectable records: fill 0 `none` plus the four `solid` and four `none`
        // variants of the matrix.
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).Count.ShouldBe(9);
    }

    // ------------------------------------------------------------- fixture integrity

    [Theory]
    [InlineData("STY/pattern-fills-all", "51cdf124317f7e68ea59cbd5699ec2ffd3f4b920596bfb5a1f5633fe02895f9d")]
    [InlineData("STY/gradient-m1", "cbcab17daf545df5ccdedfe9d05989ee2bb7f5268bca56bef07b82456c827eac")]
    public void The_committed_bytes_are_the_generators_own_and_hash_to_what_the_README_quotes(
        string fixture,
        string sha256)
    {
        // Two claims, and both are needed. Byte-identity keeps StyleFixtures and the committed
        // workbook from drifting apart silently; the hash is what forces the README to be updated
        // when the generator deliberately changes, since a stale hash in prose has nothing else
        // watching it.
        byte[] committed = File.ReadAllBytes(RepoPaths.FixtureInput(fixture));

        committed.ShouldBe(StyleFixtures.Files(fixture).Single().Bytes);
        Convert.ToHexString(SHA256.HashData(committed)).ToLowerInvariant().ShouldBe(sha256);
    }

    [Theory]
    [InlineData("STY/pattern-fills-all")]
    [InlineData("STY/gradient-m1")]
    [InlineData(FillDefaults)]
    public void Every_fill_fixture_reads_the_same_twice(string fixture)
    {
        // FS-00 §3 R4 over the committed bytes. A fill read is where the deferred resolution meets
        // the palette and the report, so a hash-ordered iteration anywhere in that path would show
        // up here as a colour list or a warning list that reorders between runs.
        StyleRunResult first = Read(fixture);
        StyleRunResult second = Read(fixture);

        first.Table.Fills.Select(static fill => fill.M1Solid)
            .ShouldBe(second.Table.Fills.Select(static fill => fill.M1Solid));
        first.Warnings.Select(static warning => (warning.Code, warning.Message))
            .ShouldBe(second.Warnings.Select(static warning => (warning.Code, warning.Message)));
    }

    private static StyleRunResult Read(string fixture) =>
        StyleRun.BuildFile(RepoPaths.FixtureInput(fixture));

    /// <summary>A six-hex-digit expectation as the colour it names, or null for "paints nothing".</summary>
    private static Rgba? Expected(string? rgb) => rgb is null ? null : Parse(rgb);

    private static Rgba Parse(string rgb)
    {
        Rgba.TryParseRgb(rgb, out Rgba color).ShouldBeTrue(rgb);
        return color;
    }

    /// <summary>One row of <see cref="OmissionCases"/> — one patternType's four variants.</summary>
    /// <param name="PatternType">The <c>@patternType</c> the row's four fills declare.</param>
    /// <param name="Both">
    /// The colour §6.5 paints when both colour elements are present, or <see langword="null"/> for
    /// <c>none</c>, which paints nothing whatever they say.
    /// </param>
    /// <param name="ForegroundOnly">The same with <c>bgColor</c> omitted.</param>
    /// <param name="BackgroundOnly">The same with <c>fgColor</c> omitted.</param>
    /// <param name="Neither">The same with both omitted.</param>
    public sealed record OmissionCase(
        string PatternType,
        string? Both,
        string? ForegroundOnly,
        string? BackgroundOnly,
        string? Neither)
    {
        /// <summary>The row's patternType, so a theory case reads as its own subject.</summary>
        /// <returns>The <c>@patternType</c>.</returns>
        public override string ToString() =>
            string.Create(CultureInfo.InvariantCulture, $"{PatternType}");
    }
}
