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
    private static readonly PatternType[] Omissions =
    [
        PatternType.Solid,
        PatternType.None,
        PatternType.Gray125,
        PatternType.LightGray,
        PatternType.MediumGray,
        PatternType.DarkGrid,
        PatternType.LightHorizontal,
        PatternType.DarkVertical,
    ];

    /// <summary><see cref="Omissions"/>, one theory case each.</summary>
    public static TheoryData<PatternType> OmissionCases => [.. Omissions];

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
    public void Every_pattern_keeps_the_two_colours_it_states()
    {
        StyleTable table = Read(StyleFixtures.PatternFillsAll).Table;

        for (int fillId = 0; fillId < StyleFixtures.PatternFillCases.Count; fillId++)
        {
            StyleFixtures.PatternFillCase one = StyleFixtures.PatternFillCases[fillId];
            Fill.Pattern fill = table.Fills[fillId].ShouldBeOfType<Fill.Pattern>();

            fill.Foreground.ShouldBe(one.StatesColors ? Parse(StyleFixtures.PatternForeground[2..]) : Rgba.Black, one.Spelling);
            fill.Background.ShouldBe(one.StatesColors ? Parse(StyleFixtures.PatternBackground[2..]) : Rgba.White, one.Spelling);
        }
    }

    [Fact]
    public void The_two_bare_fills_take_section_6_5s_omitted_colour_defaults()
    {
        // Fills 0 and 1 declare no colour element at all, which makes fill 1 this fixture's OPEN-7
        // case: #EFEFEF can only come from opaque black over opaque white at c = 0.0625.
        StyleTable table = Read(StyleFixtures.PatternFillsAll).Table;

        foreach (int fillId in (int[])[0, 1])
        {
            Fill.Pattern bare = table.Fills[fillId].ShouldBeOfType<Fill.Pattern>();
            bare.Foreground.ShouldBe(Rgba.Black);
            bare.Background.ShouldBe(Rgba.White);
        }

        table.Fills[0].Paints.ShouldBeFalse();
        table.Fills[1].Paints.ShouldBeTrue();
    }

    [Fact]
    public void A_solid_fill_keeps_the_background_it_does_not_paint()
    {
        // §6.5 ignores a solid fill's bgColor when painting. Ignoring is not discarding: the model
        // records what the file said.
        Fill.Pattern solid = Read(StyleFixtures.PatternFillsAll).Table.Fills[2].ShouldBeOfType<Fill.Pattern>();

        solid.Type.ShouldBe(PatternType.Solid);
        solid.Foreground.ShouldBe(Parse(StyleFixtures.PatternForeground[2..]));
        solid.Background.ShouldBe(Parse(StyleFixtures.PatternBackground[2..]));
    }

    [Fact]
    public void The_pattern_fixture_reports_seventeen_pictures_of_dots_and_no_warning()
    {
        // 19 records minus `none` and `solid`, each named by a cellXfs entry of its own (OPEN-29 (k)).
        StyleRunResult run = Read(StyleFixtures.PatternFillsAll);

        run.Table.CellFormats.Select(static format => format.FillId)
            .ShouldBe([.. Enumerable.Range(0, StyleFixtures.PatternFillCases.Count)]);

        run.Feature(Features.F_STY_FillsPatternExact, FeatureStatus.Rendered).Count.ShouldBe(17);
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).Count.ShouldBe(2);
        run.HasFeature(Features.F_STY_FillsPatternExact, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_STY_FillsPattern, FeatureStatus.Approximated).ShouldBeFalse();
        run.Report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_STY_FillsGradient, StringComparison.Ordinal));

        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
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

            // Document order, not sorted: which of two stops at one position is met first is a
            // matter of it.
            fill.Stops.Select(static stop => stop.Position)
                .ShouldBe([.. one.Stops.Select(static stop => stop.Position)], one.Label);
            fill.Stops.Select(static stop => stop.Color)
                .ShouldBe([.. one.Stops.Select(static stop => Parse(stop.Rgb[2..]))], one.Label);
        }
    }

    [Fact]
    public void The_gradient_fixture_reports_seven_gradients_and_no_warning()
    {
        StyleRunResult run = Read(StyleFixtures.GradientM1);

        run.Feature(Features.F_STY_FillsGradient, FeatureStatus.Rendered)
            .Count
            .ShouldBe(StyleFixtures.GradientCases.Count);
        run.HasFeature(Features.F_STY_FillsGradient, FeatureStatus.Approximated).ShouldBeFalse();

        // Fill 1 — the bare `gray125` — reports NOTHING: no cellXfs entry and no cellStyleXfs entry
        // names it, so no cell shows it. This fixture is where the two halves of OPEN-29 (k) are
        // visible side by side: fill 0 (`none`) is named by cellStyleXfs[0] and nothing else, and a
        // named-style reference is enough — so it is the only pattern in the report.
        run.Table.Fills[1].ShouldBeOfType<Fill.Pattern>().Type.ShouldBe(PatternType.Gray125);
        run.Table.CellFormats.Select(static format => format.FillId)
            .ShouldBe([.. Enumerable.Range(StyleFixtures.BaseFillCount, StyleFixtures.GradientCases.Count)]);
        run.Table.NamedFormats.Select(static format => format.FillId).ShouldBe([0]);

        run.HasFeature(Features.F_STY_FillsPatternExact, FeatureStatus.Rendered).ShouldBeFalse();
        run.Feature(Features.F_STY_FillsPattern, FeatureStatus.Rendered).Count.ShouldBe(1);

        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    // ------------------------------------------------------------- STY/fill-color-defaults

    [Theory]
    [MemberData(nameof(OmissionCases))]
    public void Every_omission_variant_resolves_the_way_the_oracle_measured(PatternType one)
    {
        // The README's readings: omitted fgColor = FF000000, omitted bgColor = FFFFFFFF, both
        // present = the written colours unswapped.
        StyleTable table = Read(FillDefaults).Table;
        int fillId = FillDefaultsBase + (Array.IndexOf(Omissions, one) * 4);

        Fill.Pattern both = table.Fills[fillId].ShouldBeOfType<Fill.Pattern>();
        Fill.Pattern foregroundOnly = table.Fills[fillId + 1].ShouldBeOfType<Fill.Pattern>();
        Fill.Pattern backgroundOnly = table.Fills[fillId + 2].ShouldBeOfType<Fill.Pattern>();
        Fill.Pattern neither = table.Fills[fillId + 3].ShouldBeOfType<Fill.Pattern>();

        var green = Rgba.FromRgb(0x00, 0xFF, 0x00);
        var red = Rgba.FromRgb(0xFF, 0x00, 0x00);

        both.Type.ShouldBe(one);
        both.Foreground.ShouldBe(green, one.ToString());
        both.Background.ShouldBe(red, one.ToString());
        foregroundOnly.Foreground.ShouldBe(green, one.ToString());
        foregroundOnly.Background.ShouldBe(Rgba.White, one.ToString());
        backgroundOnly.Foreground.ShouldBe(Rgba.Black, one.ToString());
        backgroundOnly.Background.ShouldBe(red, one.ToString());
        neither.Foreground.ShouldBe(Rgba.Black, one.ToString());
        neither.Background.ShouldBe(Rgba.White, one.ToString());
    }

    [Fact]
    public void The_defaults_fixture_reports_one_picture_of_dots_per_cell_that_has_one()
    {
        // Six of the eight patternTypes, four cells each. The bare `gray125` at fillId 1 is a 25th
        // record, and no `xf` names it (OPEN-29 (k)).
        StyleRunResult run = Read(FillDefaults);

        run.Table.Fills.Count.ShouldBe(34);
        run.Table.CellFormats.ShouldNotContain(static format => format.FillId == 1);
        run.Feature(Features.F_STY_FillsPatternExact, FeatureStatus.Rendered).Count.ShouldBe(24);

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

        first.Table.Fills.ShouldBe(second.Table.Fills);
        first.Warnings.Select(static warning => (warning.Code, warning.Message))
            .ShouldBe(second.Warnings.Select(static warning => (warning.Code, warning.Message)));
    }

    private static StyleRunResult Read(string fixture) =>
        StyleRun.BuildFile(RepoPaths.FixtureInput(fixture));

    private static Rgba Parse(string rgb)
    {
        Rgba.TryParseRgb(rgb, out Rgba color).ShouldBeTrue(rgb);
        return color;
    }
}
