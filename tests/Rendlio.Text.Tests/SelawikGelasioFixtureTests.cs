using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/resolve-selawik-gelasio</c> — FS-06 §3's Segoe UI and Georgia rows, and the
/// case the bundled set could not produce before ADR-018: a §3 row whose substitute family does not
/// ship the requested face.
/// </summary>
/// <remarks>
/// <para>
/// Every substitute family §3 named until now shipped all four styles, so §1's style-preference
/// order — "Regular → Bold → Italic → BoldItalic (first available)", W5009, and the
/// <c>F-TXT-synthetic-style</c> entry FS-09 §3 owes — was unreachable from step 4 and could only be
/// exercised through a hand-written face. Selawik ships an upright weight pair and no italic
/// (FS-06 §2, ADR-018), so the italic Segoe UI cells reach it for real, and the report says so
/// against <b>Selawik</b> rather than against Segoe UI: the family was matched, and it was the
/// substitute's face that was missing.
/// </para>
/// <para>
/// Georgia is beside it as the control arm. It is the same kind of row — one family, one metric
/// clone, four styles — with a substitute that ships all four, so the two halves of the workbook
/// differ in exactly one thing and the W5009s can be attributed to it.
/// </para>
/// </remarks>
public sealed class ResolveSelawikGelasioFixtureTests
{
    /// <summary>The requests the fixture's eight cells make.</summary>
    private static IReadOnlyList<FixtureRun> Runs =>
        TextFixtures.Runs(TextFixtures.ResolveSelawikGelasio);

    /// <summary>FS-06 §2's Segoe UI substitute.</summary>
    private const string Selawik = "Selawik";

    /// <summary>FS-06 §2's Georgia substitute.</summary>
    private const string Gelasio = "Gelasio";

    [Fact]
    public void The_workbook_asks_for_both_families_in_all_four_styles()
    {
        Runs.Count.ShouldBe(8);
        Runs.Select(static run => run.Family).Distinct(StringComparer.Ordinal)
            .ShouldBe([TextFixtures.SegoeUiFamily, TextFixtures.GeorgiaFamily]);
        Runs.Select(static run => (run.Bold, run.Italic)).Distinct().Count().ShouldBe(4);
    }

    [Fact]
    public void Georgia_takes_the_Gelasio_face_of_the_style_it_asked_for()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs.Where(static run =>
            string.Equals(run.Family, TextFixtures.GeorgiaFamily, StringComparison.Ordinal)))
        {
            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            resolved.Source.ShouldBe(FontSource.MetricSubstitute);
            resolved.UsedFamily.ShouldBe(Gelasio);
            resolved.SubstitutionReason.ShouldBe("metric-substitute");
            resolved.UsedBold.ShouldBe(requested.Bold);
            resolved.UsedItalic.ShouldBe(requested.Italic);
            resolved.SourceSha256.ShouldBe(
                ResolveMetricSubstFixtureTests.BundledSha256(Gelasio, requested.Bold, requested.Italic));
        }

        // The control arm's whole point: four styles, four faces, and the preference order never
        // ran — so a W5009 in the other arm is Selawik's and not something this pipeline does to
        // every §3 row.
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Fact]
    public void The_two_italic_Segoe_UI_cells_take_Selawik_Regular_and_say_so()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs.Where(static run =>
            string.Equals(run.Family, TextFixtures.SegoeUiFamily, StringComparison.Ordinal)))
        {
            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            // The family is honoured by the row whatever the style: §3 names a family and §1 owns
            // the face within it.
            resolved.Source.ShouldBe(FontSource.MetricSubstitute);
            resolved.UsedFamily.ShouldBe(Selawik);
            resolved.SubstitutionReason.ShouldBe("metric-substitute");

            if (!requested.Italic)
            {
                resolved.UsedBold.ShouldBe(requested.Bold);
                resolved.UsedItalic.ShouldBeFalse();
                continue;
            }

            // FS-06 §1: "Regular → Bold → Italic → BoldItalic (first available)". Regular is first,
            // so BOTH italic cells take it — including the BoldItalic one, whose bold is dropped
            // too. That is the preference order as the FS writes it and not a nearest-match search.
            resolved.UsedBold.ShouldBeFalse($"Segoe UI italic={requested.Italic} bold={requested.Bold}");
            resolved.UsedItalic.ShouldBeFalse();
            resolved.SourceSha256.ShouldBe(
                ResolveMetricSubstFixtureTests.BundledSha256(Selawik, bold: false, italic: false));
        }

        // W5009 once per (family, requested style) pair — two pairs asked for an italic — and the
        // family it names is the SUBSTITUTE's. A reader told "Style italic of 'Segoe UI' not
        // available" would go looking for a Segoe UI this engine never had; the face that was
        // missing is Selawik's.
        IReadOnlyList<ReportWarning> downgrades = run.Warnings(TextWarnings.StyleFaceMissing);
        downgrades.Count.ShouldBe(2);
        downgrades.ShouldAllBe(warning => warning.Severity == WarningSeverity.Info);
        downgrades.Select(static warning => warning.Message).ShouldBe(
        [
            "Style italic of 'Selawik' not available; used 'regular'.",
            "Style bold italic of 'Selawik' not available; used 'regular'.",
        ]);

        // And the `F-TXT-synthetic-style` entry FS-09 §3 owes, one per italic Segoe UI cell: FS-06
        // §14.2 shears the upright Regular both of them were given — and §14.1 emboldens the
        // bold-italic one as well — so the text IS drawn, with a synthesised slant rather than a
        // designed italic. That is the documented deviation `approximated` names.
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated)
            .ShouldNotBeNull().Count.ShouldBe(2);
    }

    [Fact]
    public void The_whole_workbook_is_two_substitution_rows_and_two_W5002s()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs)
        {
            run.Resolve(requested.Family, requested.Bold, requested.Italic);
        }

        run.Report.Fonts.Substitutions.ShouldBe(
        [
            new FontSubstitution(
                TextFixtures.GeorgiaFamily, Gelasio, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution(
                TextFixtures.SegoeUiFamily, Selawik, FontSubstitutionReason.MetricSubstitute),
        ]);

        run.Warnings(TextWarnings.MetricCompatibleSubstitution)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Font 'Segoe UI' substituted by metric-compatible 'Selawik'.",
                "Font 'Georgia' substituted by metric-compatible 'Gelasio'.",
            ]);

        // The style downgrade is not a substitution: the family was honoured by the row, so the
        // reason stays `metric-substitute` and fonts.missing[] stays empty. Two claims that could
        // easily have been folded into one and mean different things.
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Report.Fonts.Substitutions.ShouldAllBe(
            row => row.Reason == FontSubstitutionReason.MetricSubstitute);

        // EIGHT faces for eight cells. Gelasio's four are four real faces; Selawik's four are its
        // Regular, its Bold, and its Regular twice more — once sheared for the italic cell, once
        // emboldened and sheared for the bold-italic one. FS-06 §1 assigns an id per way a face is
        // drawn and §14's flags are part of that identity (RE-1150), so the two italic cells no
        // longer fold onto the Regular the preference order gave them: they carry different ink,
        // and the flags are a per-font handoff on both FS-07 seams, so one id could not have said
        // both. It costs this workbook two more fonts[] rows and two more embedded subsets of one
        // face, which is the honest count of what the page draws.
        run.Resolver.ToIrFonts().Select(static font => (font.Family, font.Weight, font.Italic)).ShouldBe(
        [
            (Selawik, 400, false),
            (Selawik, 700, false),
            (Selawik, 400, false),
            (Selawik, 400, false),
            (Gelasio, 400, false),
            (Gelasio, 700, false),
            (Gelasio, 400, true),
            (Gelasio, 700, true),
        ]);

        // The IR row is (family, weight, italic) and three of those four Selawik rows are the same
        // three values — what FS-07 draws differently with them rides beside the bytes, on the face
        // source both back-ends reach the font through — so the rows are told apart here, where the
        // resolutions are.
        run.Resolver.Faces.Select(static font => font.Synthetic).ShouldBe(
        [
            SyntheticStyle.None,
            SyntheticStyle.None,
            SyntheticStyle.Oblique,
            SyntheticStyle.Bold | SyntheticStyle.Oblique,
            SyntheticStyle.None,
            SyntheticStyle.None,
            SyntheticStyle.None,
            SyntheticStyle.None,
        ]);
    }
}
