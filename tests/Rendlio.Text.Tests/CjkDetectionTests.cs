using HarfBuzzSharp;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §10's M1–M4 rule at the seams <c>spec/fixtures/TXT/cjk-detect</c> does not reach: which
/// five scripts the rule names, what "once per sheet" does to a workbook shaped cell by cell, and
/// what happens where there is no sheet to count.
/// </summary>
/// <remarks>
/// Separate from <see cref="CjkDetectFixtureTests"/> for the reason
/// <see cref="ShapingCoverageTests"/> is separate from <see cref="TextShaperTests"/>: these are the
/// sentences of the rule rather than the fixture's two states, and each is one that would still
/// read true if the code did the opposite.
/// </remarks>
public sealed class CjkDetectionTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";

    /// <summary>The ISO 15924 tag of each script FS-06 §10 names in English.</summary>
    /// <remarks>
    /// The bridge between the FS's prose and the tags HarfBuzz answers with, and the only place in
    /// this project that has to spell both. ISO 15924 is the register both sides key on, so this
    /// map is a fact about the standard rather than a restatement of either side.
    /// </remarks>
    private static readonly (string Name, string Tag)[] Iso15924 =
    [
        ("Han", "Hani"),
        ("Hiragana", "Hira"),
        ("Katakana", "Kana"),
        ("Hangul", "Hang"),
        ("Bopomofo", "Bopo"),
    ];

    [Fact]
    public void The_five_scripts_are_the_ones_FS_06_10_names_and_no_others()
    {
        // Read out of §10's own sentence rather than restated here: "Han/Hiragana/Katakana/Hangul/
        // Bopomofo script runs that no resolved font covers…". A sixth script added to the code
        // would be a detection rule no document states, which is what the first hard rule forbids;
        // a sixth added to the FS would land here as a name with no tag.
        IReadOnlyList<string> named = NamedScripts();

        named.ShouldBe([.. Iso15924.Select(static row => row.Name)]);
        CjkScripts.All.Select(static script => script.ToString()).Order(StringComparer.Ordinal)
            .ShouldBe([.. Iso15924.Select(static row => row.Tag).Order(StringComparer.Ordinal)]);
    }

    [Theory]
    [InlineData("中")]      // Han
    [InlineData("あ")]      // Hiragana
    [InlineData("ア")]      // Katakana
    [InlineData("가")]      // Hangul
    [InlineData("ㄅ")]      // Bopomofo
    public void Each_of_the_five_scripts_is_detected_on_its_own(string text)
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.Shape([ShapedRuns.Of(text)], TestLocations.Cell);

        run.Warnings(TextWarnings.CjkTextDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("A")]           // Latin
    [InlineData("д")]      // Cyrillic
    [InlineData("ก")]      // Thai — uncovered by the bundled set, so W5004 fires and W5006 does not
    [InlineData("\U0001F600")]  // Common, above the BMP
    public void A_script_outside_the_five_is_not_detected_however_little_of_it_is_drawn(string text)
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Shaper.Shape([ShapedRuns.Of(text)], TestLocations.Cell);

        // The Thai and emoji cases are the ones that matter: both end as .notdef, so §6.7 reports
        // them — and §10 must not, because it detects a script and not a missing glyph.
        run.Warnings(TextWarnings.CjkTextDetected).ShouldBeEmpty();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldBeNull();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void Many_cells_of_one_sheet_are_one_warning_and_many_occurrences()
    {
        using var run = new ShaperRun(TestOptions.Default);

        foreach (string reference in (string[])["A1", "A2", "A3"])
        {
            run.Shaper.Shape(
                [ShapedRuns.Of("中")],
                ReportLocation.ForCell(TextFixtures.CjkSheet, reference));
        }

        // The two cadences pulling in different directions on one sheet: one W5006, three
        // occurrences of the feature, three locations a reader can act on.
        run.Warnings(TextWarnings.CjkTextDetected)
            .ShouldHaveSingleItem()
            .Location.ShouldBe(ReportLocation.ForSheet(TextFixtures.CjkSheet));

        FeatureEntry entry = run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull();
        entry.Count.ShouldBe(3);
        entry.Locations.Count.ShouldBe(3);
    }

    [Fact]
    public void One_cell_with_two_uncovered_CJK_runs_is_one_occurrence()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Han then Hiragana: §6.2 cuts two script runs, and §10's entry still counts the cell once
        // — FS-09 §6's count says how many places were affected, and this is one place.
        run.Shaper.Shape([ShapedRuns.Of("中あ")], TestLocations.Cell);

        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_cell_wrapped_over_segments_is_still_one_occurrence()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // ShapeCell is the unit FS-06 §6.7 counts on, and §10's entry rides it: CJK in the second
        // visual line of a wrapped cell is the same cell's finding, not a second one.
        ShapedCell cell = run.Shaper.ShapeCell(
            [[ShapedRuns.Of("A")], [ShapedRuns.Of("中")]],
            TestLocations.Cell);

        cell.Lines.Count.ShouldBe(2);
        run.Warnings(TextWarnings.CjkTextDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_finding_with_no_sheet_keeps_its_own_location_and_is_counted_once()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // ReportLocation needs only one of its three components, so a caller may hand over a place
        // with no sheet in it. "Once per sheet" has to mean something there too: the findings share
        // one subject, so the conversion gets one W5006, and the warning keeps the location it was
        // given because no sheet location can be built from nothing.
        var first = new ReportLocation(null, "A1", null);
        var second = new ReportLocation(null, "A2", null);
        run.Shaper.Shape([ShapedRuns.Of("中")], first);
        run.Shaper.Shape([ShapedRuns.Of("中")], second);

        ReportWarning warning = run.Warnings(TextWarnings.CjkTextDetected).ShouldHaveSingleItem();
        warning.Location.ShouldBe(first);
        warning.Message.ShouldBe(
            "CJK text detected in A1 with no covering font; supply one via --fonts-dir (e.g. Noto "
            + "Sans CJK).");
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(2);
    }

    [Fact]
    public void A_sheet_named_like_the_no_sheet_subject_still_gets_its_own_warning()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The sentinel behind the case above is prefixed with U+0000, which no sheet name can
        // contain — so a sheet cannot collide with it and swallow the unsheeted findings' warning,
        // or be swallowed by them.
        run.Shaper.Shape([ShapedRuns.Of("中")], new ReportLocation(null, "A1", null));
        run.Shaper.Shape([ShapedRuns.Of("中")], ReportLocation.ForCell("no-sheet", "A1"));

        run.Warnings(TextWarnings.CjkTextDetected).Count.ShouldBe(2);
    }

    [Fact]
    public void Two_shapers_over_one_report_each_keep_their_own_cadence()
    {
        // The ledger's lifetime is the shaper's, which is one conversion's — so this is what a
        // second conversion writing into the same accumulator would look like, and it must not
        // inherit the first's suppression. Not a shape the engine produces today; asserted because
        // the alternative (a static or report-scoped ledger) would pass every other case here.
        var resolver = new ResolverRun(TestOptions.Default);
        using (var first = new TextShaper(resolver.Resolver, resolver.Builder))
        {
            first.Shape([ShapedRuns.Of("中")], TestLocations.Cell);
        }

        using (var second = new TextShaper(resolver.Resolver, resolver.Builder))
        {
            second.Shape([ShapedRuns.Of("中")], TestLocations.Cell);
        }

        resolver.Warnings(TextWarnings.CjkTextDetected).Count.ShouldBe(2);
    }

    [Fact]
    public void The_detection_reads_the_script_from_HarfBuzz_whatever_the_ambient_culture_is()
    {
        // FS-00 §3 R4: the same input and options give the same output on every machine, and the
        // Script property is the one input here that a framework route would have taken from the
        // host's ICU build. Same shape, and the same reason, as ShapingCultureTests.
        string invariant = Detect();
        TestCultures.In(TestCultures.CommaDecimal, () => Detect().ShouldBe(invariant));
        TestCultures.In(TestCultures.TurkishI, () => Detect().ShouldBe(invariant));

        static string Detect()
        {
            using var run = new ShaperRun(TestOptions.Default);
            run.Shaper.Shape([ShapedRuns.Of("中あア가ㄅ")], TestLocations.Cell);
            return string.Join(
                "|",
                run.Warnings(TextWarnings.CjkTextDetected).Select(static warning => warning.Message));
        }
    }

    /// <summary>The script names FS-06 §10's M1–M4 bullet lists, in the order it lists them.</summary>
    private static IReadOnlyList<string> NamedScripts()
    {
        string markdown = TextRepoPaths.Doc(Fs06);
        int start = markdown.IndexOf("## 10. CJK", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "FS-06 §10");

        int end = markdown.IndexOf("\n## ", start, StringComparison.Ordinal);
        string section = end < 0 ? markdown[start..] : markdown[start..end];

        string bullet = section
            .Split('\n')
            .Single(static line => line.StartsWith("- **M1", StringComparison.Ordinal));
        string list = bullet[..bullet.IndexOf(" script runs", StringComparison.Ordinal)];
        return [.. list[(list.LastIndexOf(' ') + 1)..].Split('/')];
    }

    /// <summary>Guards the assumption the tag comparison rests on: HarfBuzz spells scripts as tags.</summary>
    [Fact]
    public void The_scripts_this_project_names_are_HarfBuzzs_own_values() =>
        CjkScripts.All.ShouldBe(
            [Script.Bopomofo, Script.Hangul, Script.Han, Script.Hiragana, Script.Katakana]);
}
