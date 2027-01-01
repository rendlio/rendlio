using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §5 under a hostile ambient culture — the one input a library never gets to choose.
/// </summary>
/// <remarks>
/// <para>
/// §5 has exactly one text-to-number path, <see cref="UniversalMeasure"/>, and §5.1 states its
/// lexical space in the format's terms rather than the host's:
/// <c>[0-9]+(\.[0-9]+)?(mm|cm|in|pt|pc|pi)</c>. Both halves of that are claims about culture. A
/// decimal point is a decimal point in <c>8.5in</c> whatever the machine separates fractions with,
/// and a comma is <b>not</b> one in <c>2,10mm</c> even on a machine that would read it as one.
/// Neither half survives a parse that takes the ambient culture, and neither failure announces
/// itself: the page comes out a different size, in range, with no warning, because nothing about
/// the value was ever outside §5.1's contract.
/// </para>
/// <para>
/// Two hostile cultures, because they catch different things. The <b>real</b> ones — the same
/// <c>tr-TR</c>/<c>de-DE</c>/<c>el-GR</c> trio <c>CfTextFoldTests</c> forces, available here
/// because this project opts out of the repo-wide <c>InvariantGlobalization</c> for that test —
/// are the ICU build the Linux runner has and this box does not, which is row 3 of
/// <c>docs/DEVELOPMENT.md</c> §6's platform checklist. The <b>synthetic</b> one is a clone of
/// the invariant culture carrying a comma decimal separator, a dot group separator and a negative
/// sign of <c>!</c>: no real locale spells a minus that way, which is exactly what makes a leaked
/// sign visible in a warning message rather than merely plausible. The shape, and the self-check
/// that stops it decaying into a no-op, are <c>Rendlio.Ir.Tests.IrCultureInvarianceTests</c>'.
/// </para>
/// </remarks>
public sealed class PageSetupCultureInvarianceTests
{
    [Theory]
    [InlineData("210mm")]
    [InlineData("21cm")]
    [InlineData("8.5in")]
    [InlineData("612pt")]
    [InlineData("51pc")]
    [InlineData("51pi")]
    public void Every_unit_section_5_1_names_reads_to_the_same_points_under_a_comma_decimal_culture(string measure)
    {
        UniversalMeasure.TryReadPoints(measure, out double invariant).ShouldBeTrue(measure);

        (bool Read, double Points) hostile = InCommaDecimalCulture(() =>
        {
            bool read = UniversalMeasure.TryReadPoints(measure, out double points);
            return (read, points);
        });

        hostile.Read.ShouldBeTrue(measure);

        // To the bit, not within EPS: it is the same input through the same arithmetic, and a
        // tolerance here would let a re-parse through a different route hide inside it.
        hostile.Points.ShouldBe(invariant, measure);
    }

    [Fact]
    public void A_fractional_inch_is_not_read_as_a_grouped_integer()
    {
        // The regression this pins is one argument wide: `double.TryParse(number, out magnitude)`
        // in place of the invariant overload. That overload's styles include AllowThousands, so on
        // a machine whose GROUP separator is '.', "8.5" reads as eighty-five and Letter becomes an
        // 85 × 11 inch page. The stated @paperSize is A4, so the OTHER way the same regression can
        // land — a parse that simply fails, leaving §5.1's code column in charge — is a failure
        // here too rather than a coincidence that agrees with the right answer.
        ResolvedPageSetup setup = InCommaDecimalCulture(() => Resolve(PageSetupRun.EmptyPageSetup with
        {
            PaperSize = 9,
            PaperWidth = "8.5in",
            PaperHeight = "11in",
        }).Setup);

        setup.PaperWPt.ShouldBe(612.0);
        setup.PaperHPt.ShouldBe(792.0);
    }

    [Theory]
    [InlineData("2,10mm")]
    [InlineData("8,5in")]
    [InlineData("210")]
    [InlineData(".5in")]
    public void A_measure_outside_the_lexical_space_stays_refused_on_a_machine_that_would_read_it(string measure)
    {
        // The comma rows are the half a stricter NumberStyles cannot fix: under this culture a
        // culture-sensitive parse READS "2,10mm", and reads it as two millimetres. §5.1's lexical
        // space is the format's, so the answer has to be the same refusal it is everywhere else —
        // which hands the decision back to @paperSize, OPEN-16's stated fallback.
        UniversalMeasure.TryReadPoints(measure, out double invariant).ShouldBeFalse(measure);
        invariant.ShouldBe(0.0);

        bool hostile = InCommaDecimalCulture(() => UniversalMeasure.TryReadPoints(measure, out _));

        hostile.ShouldBeFalse(measure);
    }

    [Fact]
    public void The_whole_of_section_5_resolves_the_same_under_a_comma_decimal_culture()
    {
        // Every §5 path a single sheet can take at once: the paper table, an explicit dimension
        // pair, the landscape swap, a clamped scale, stated margins, and all three reporting rows.
        PrintSettings print = new(
            FitToPage: null,
            PageSetup: PageSetupRun.EmptyPageSetup with
            {
                PaperSize = 9,
                PaperWidth = "8.5in",
                PaperHeight = "11in",
                Orientation = "landscape",
                Scale = 500,
                BlackAndWhite = true,
                Draft = true,
                CellComments = "somethingElse",
                Errors = "dash",
                FirstPageNumber = 7,
                UseFirstPageNumber = true,
                PageOrder = "overThenDown",
            },
            PrintOptions: new PrintOptions(true, false, true, false),
            PageMargins: new PageMargins(0.25, 0.5, 1.0, 1.25, 0.125, 0.375),
            HeaderFooter: PageSetupRun.EmptyHeaderFooter with { OddFooter = "&CPage &P" },
            RowBreaks: [],
            ColumnBreaks: []);

        PageSetupRunResult invariant = PageSetupRun.Resolve(print);
        PageSetupRunResult hostile = InCommaDecimalCulture(() => PageSetupRun.Resolve(print));

        hostile.Setup.ShouldBe(invariant.Setup);
        ReportShape.Of(hostile.Report).ShouldBe(ReportShape.Of(invariant.Report));

        // Not vacuous: this sheet really does exercise the paths whose invariance is being pinned.
        invariant.Setup.PaperWPt.ShouldBe(792.0);
        invariant.Setup.ScalePercent.ShouldBe(400);
        invariant.Report.Warnings.Count.ShouldBe(2);
    }

    [Fact]
    public void A_clamped_scale_reports_the_number_the_file_stated_with_the_invariant_sign()
    {
        // W3002's holes are filled by WarningMessageTable.Format, which is invariant "always: a
        // warning that reads differently on two machines is not a contract". This is what makes
        // that sentence load-bearing: the hostile culture's negative sign is '!', so a message
        // built through the ambient culture reads "scale !5" and no consumer grepping the code's
        // own wording would find it. @scale is carried as int? — the carrier can state a negative
        // whatever the schema's type says — so §5.3's clamp has to answer for one.
        ReportWarning warning = InCommaDecimalCulture(() =>
            Resolve(PageSetupRun.EmptyPageSetup with { Scale = -5 }).Warning(LayoutWarnings.ScaleClamped));

        warning.Message.ShouldBe("scale -5 outside 10–400; clamped to 10");
        warning.Message.ShouldNotContain("!");
    }

    [Fact]
    public void A_fixture_reads_and_resolves_the_same_under_a_comma_decimal_culture()
    {
        // The composition, not the parts: LAY/paper-orientation states `paperWidth="210mm"` and
        // six inch-valued pageMargins attributes, so this run crosses FS-01's own attribute parse
        // as well as §5's — the two places a decimal point has to survive between the bytes on
        // disk and a page size in points.
        const string Fixture = "LAY/paper-orientation";

        LayoutFixtureRunResult invariant = LayoutFixtureRun.Read(Fixture);
        LayoutFixtureRunResult hostile = InCommaDecimalCulture(() => LayoutFixtureRun.Read(Fixture));

        hostile.Sheets.Select(static sheet => sheet.Setup)
            .ShouldBe(invariant.Sheets.Select(static sheet => sheet.Setup));

        foreach ((PageSetupRunResult left, PageSetupRunResult right) in
            hostile.Sheets.Zip(invariant.Sheets))
        {
            ReportShape.Of(left.Report).ShouldBe(ReportShape.Of(right.Report));
        }

        ReportShape.Of(hostile.ParseReport).ShouldBe(ReportShape.Of(invariant.ParseReport));

        // Not vacuous: the fixture's explicit-dimension sheet really is A4-by-millimetres, which
        // is the value a culture-sensitive parse would move.
        invariant.Sheet("ExplicitDimensions").Setup.PaperWPt
            .ShouldBe(210.0 * (72.0 / 25.4), tolerance: LayoutConstants.Eps);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Section_5_resolves_the_same_under_a_real_foreign_culture(string culture)
    {
        // Real ICU rather than a hand-built NumberFormatInfo, because the ICU build on the Linux
        // runner is not the one on this box — row 3 of §6's platform checklist — and because every
        // value set §5 reads is compared with StringComparison.Ordinal. The sheet below states each
        // of those in a spelling that is OUTSIDE its set by one letter's case, so a comparison that
        // went culture-sensitive would land on a different member: `Landscape` would swap the page,
        // `na` would blank an error cell, `OverThenDown` would reverse the emission order. tr-TR is
        // where that is sharpest, its dotless ı parting i from I.
        PrintSettings print = new(
            FitToPage: null,
            PageSetup: PageSetupRun.EmptyPageSetup with
            {
                PaperSize = 9,
                PaperWidth = "8.5in",
                PaperHeight = "11in",
                Orientation = "Landscape",
                Scale = 500,
                Errors = "na",
                PageOrder = "OverThenDown",
                CellComments = "asDisplayed",
            },
            PrintOptions: null,
            PageMargins: new PageMargins(0.25, 0.5, 1.0, 1.25, 0.125, 0.375),
            HeaderFooter: null,
            RowBreaks: [],
            ColumnBreaks: []);

        PageSetupRunResult invariant = PageSetupRun.Resolve(print);
        PageSetupRunResult foreign = InCulture(culture, () => PageSetupRun.Resolve(print));

        foreign.Setup.ShouldBe(invariant.Setup);
        ReportShape.Of(foreign.Report).ShouldBe(ReportShape.Of(invariant.Report));

        // Not vacuous: each spelling really is the out-of-set one, so each really did fall to the
        // schema default OPEN-17 names rather than to the member it nearly spells.
        invariant.Setup.Landscape.ShouldBeFalse();
        invariant.Setup.Errors.ShouldBe(ErrorDisplay.Displayed);
        invariant.Setup.Order.ShouldBe(PageOrder.DownThenOver);
        invariant.Setup.PaperWPt.ShouldBe(612.0);
    }

    /// <summary>Resolves a sheet whose only markup is one <c>pageSetup</c>.</summary>
    /// <param name="setup">The <c>pageSetup</c> element's attributes.</param>
    /// <returns>The outcome.</returns>
    private static PageSetupRunResult Resolve(PageSetup setup) =>
        PageSetupRun.Resolve(PageSetupRun.Print(setup));

    /// <summary>Runs <paramref name="body"/> under a real named culture, then restores it.</summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="culture">The culture name.</param>
    /// <param name="body">The work to run under it.</param>
    /// <returns>What the body produced.</returns>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The control CfTextFoldTests needs for the same reason: under InvariantGlobalization
            // setting the culture does nothing at all, and a test that then compares two identical
            // runs passes forever. All three of these locales separate fractions with a comma.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5", customMessage: culture);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run under the hostile culture.</param>
    /// <returns>What the body produced.</returns>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimalCulture();

            // Self-check: if the culture ever stops being hostile these tests become no-ops, and a
            // no-op that asserts equality between two identical runs passes forever.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            (-2.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!2,5");
            double.Parse("8.5", CultureInfo.CurrentCulture).ShouldBe(85.0);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>The hostile culture: comma fractions, dot groups, and foreign signs.</summary>
    /// <returns>The culture.</returns>
    private static CultureInfo CommaDecimalCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
