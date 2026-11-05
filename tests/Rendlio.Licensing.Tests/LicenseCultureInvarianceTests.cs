using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §5 and §10 under a hostile ambient culture — the one input a library never gets to choose.
/// </summary>
/// <remarks>
/// <para>
/// This module puts a calendar date through three paths, and each of them is a claim about culture.
/// §2's <c>maintenance_until</c> is read as <c>yyyy-mm-dd</c>; §10's block prints <c>Issued:</c>,
/// <c>Maintenance until:</c> and a trial's <c>Trial expires:</c>; and §14's W9005 and W9006
/// templates carry a date in a hole. A <c>yyyy-MM-dd</c> format string takes its year from the
/// culture's <em>calendar</em>, so on a machine whose calendar is not Gregorian a formatter that
/// lost its <see cref="CultureInfo.InvariantCulture"/> argument prints <c>2569-05-01</c> for a
/// licence issued in 2026, and a parser that lost it reads <c>2027-05-01</c> as the year 1484 —
/// which either moves a maintenance window by half a millennium or fails verification outright, in
/// both cases silently and only on someone else's box. FS-00 §3 R4 makes determinism a product
/// feature, and FS-10 §7.1 rule 5 states the rule for the value this front feeds: "culture-free
/// throughout … two runs of identical bytes and options on hosts with different
/// <c>CurrentCulture</c> produce identical bytes".
/// </para>
/// <para>
/// <strong>Real cultures, and this project opts out of <c>InvariantGlobalization</c> to get
/// them.</strong> The hostility that matters here is a non-Gregorian <em>calendar</em>, and a
/// synthetic <see cref="CultureInfo"/> cannot carry one: <see cref="DateTimeFormatInfo.Calendar"/>
/// refuses any calendar outside the culture's own <see cref="CultureInfo.OptionalCalendars"/>, and
/// the invariant culture's list is Gregorian alone — so a cloned-and-mutated culture, which is what
/// <c>Rendlio.Ir.Tests</c> uses for the numeric half of the same rule, would make every assertion
/// below vacuous. The two cultures are therefore ICU's, this assembly's csproj switches the
/// repo-wide setting off for that reason, and <see cref="InCulture{T}"/> self-checks on every call
/// that the culture really arrived: under <c>InvariantGlobalization</c> a named culture collapses to
/// the invariant one, setting it does nothing at all, and an equality between two identical runs
/// passes forever.
/// </para>
/// <para>
/// The whole of §5 runs inside the hostile culture rather than only the renderer, because the parse
/// is the half whose failure is not cosmetic: <see cref="LicenseClaimsReader"/> reading
/// <c>maintenance_until</c> through the ambient calendar would change which build a licence covers
/// (§7), and that is a verdict rather than a line of text.
/// </para>
/// </remarks>
public sealed class LicenseCultureInvarianceTests
{
    /// <summary>The build the blocks are measured against — FS-15 §10's own example.</summary>
    private const string Version = "1.4.0";

    /// <summary>A date whose Gregorian rendering every culture below disagrees with.</summary>
    private static DateOnly Probe { get; } = new(2026, 5, 1);

    /// <summary>The release date the vectors' outcomes are stated against.</summary>
    private static DateOnly ReleaseDate => LicenseVectors.ReleaseDate;

    /// <summary>
    /// The vectors that carry a date down all three paths: the two claim rows every licence has,
    /// the trial row, and the two §14 templates with a date in a hole.
    /// </summary>
    private static string[] Dated { get; } =
    [
        LicenseVectors.ValidProfessional,
        LicenseVectors.TrialActive,
        LicenseVectors.TrialExpired,
        LicenseVectors.ExpiredMaintenance,
    ];

    [Theory]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    public void Section_5_and_section_10_reach_the_same_block_under_a_foreign_calendar(string culture)
    {
        foreach (string fixture in Dated)
        {
            string[] invariant = Block(fixture);
            string[] foreign = InCulture(culture, () => Block(fixture));

            Assert.Equal(invariant, foreign);
        }
    }

    [Theory]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    public void A_licence_covers_the_same_build_under_a_foreign_calendar(string culture)
    {
        // The verdict half, stated separately from the text: a claims reader that took the ambient
        // calendar would not merely misprint `Maintenance until:` — §5 step 8a compares that date
        // with this build's release stamp, so the licence would stop covering the build it covers
        // (or start covering one it does not), which is an exit code rather than a line.
        foreach (string fixture in Dated)
        {
            LicenseOutcome invariant = Resolve(fixture);
            LicenseOutcome foreign = InCulture(culture, () => Resolve(fixture));

            Assert.Equal(invariant.Kind, foreign.Kind);
            Assert.Equal(invariant.Reason, foreign.Reason);
            Assert.Equal(invariant.Claims?.MaintenanceUntil, foreign.Claims?.MaintenanceUntil);
            Assert.Equal(invariant.Claims?.IssuedAtUtc, foreign.Claims?.IssuedAtUtc);
        }
    }

    [Fact]
    public void The_dates_the_rows_above_pin_are_really_in_the_blocks()
    {
        // Not vacuous: each of the three paths really does put a Gregorian year in the text under
        // comparison, so the equalities above are statements about calendars rather than about two
        // renderings that happen to carry no date at all.
        string professional = Text(LicenseVectors.ValidProfessional);
        Assert.Contains("  Issued:            2025-05-01", professional, StringComparison.Ordinal);
        Assert.Contains("  Maintenance until: 2027-05-01", professional, StringComparison.Ordinal);

        Assert.Contains(
            "  Trial expires:     2025-05-31",
            Text(LicenseVectors.TrialActive),
            StringComparison.Ordinal);

        // The §14 half, whose dates are LicenseResolver's rather than LicenseInfoBlock's: they
        // reach the block as message arguments and are formatted where the outcome is built.
        Assert.Contains(
            "maintenance until 2026-01-01",
            Text(LicenseVectors.ExpiredMaintenance),
            StringComparison.Ordinal);

        Assert.Contains(
            "expired on 2024-05-31",
            Text(LicenseVectors.TrialExpired),
            StringComparison.Ordinal);

        // And the two verdicts the row above compares are the two §5 step 8 reaches, so an equality
        // there is not two copies of one answer.
        Assert.Equal(LicenseOutcomeKind.Licensed, Resolve(LicenseVectors.ValidProfessional).Kind);
        Assert.Equal(
            LicenseOutcomeKind.Evaluation,
            Resolve(LicenseVectors.ExpiredMaintenance).Kind);
    }

    /// <summary>FS-15 §10's block for a committed vector, resolved as an explicit source.</summary>
    /// <param name="fixture">The vector's fixture id.</param>
    /// <returns>The lines.</returns>
    private static string[] Block(string fixture) =>
        [.. LicenseInfoBlock.Lines(Resolve(fixture), Version, Iso(ReleaseDate))];

    /// <summary>The same block as one string, for a substring assertion.</summary>
    /// <param name="fixture">The vector's fixture id.</param>
    /// <returns>The block, newline-joined.</returns>
    private static string Text(string fixture) => string.Join('\n', Block(fixture));

    /// <summary>FS-15 §5 over a committed vector, as an explicit source, at its own instant.</summary>
    /// <param name="fixture">The vector's fixture id.</param>
    /// <returns>The outcome.</returns>
    private static LicenseOutcome Resolve(string fixture)
    {
        LicenseVector vector = LicenseVectors.Of(fixture);

        return LicenseResolver.Resolve(
            new LicenseProbe(RepoPaths.LicenceInput(fixture), null, null, null),
            ReleaseDate,
            vector.At is { } instant ? LicenseClocks.Fixed(instant) : LicenseClocks.Forbidden,
            TestKeys.Trusted);
    }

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

            // The self-check the repo's other culture suites carry, and the one this file cannot do
            // without: it is simultaneously the proof that the csproj opt-out is still in force and
            // the proof that this culture's calendar is the hostile input the class claims.
            Assert.NotEqual(
                Iso(Probe),
                Probe.ToString(RendlioBuild.ReleaseDateFormat, CultureInfo.CurrentCulture));

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>A date as FS-15 writes one.</summary>
    /// <param name="date">The date.</param>
    /// <returns>The ISO calendar date.</returns>
    private static string Iso(DateOnly date) =>
        date.ToString(RendlioBuild.ReleaseDateFormat, CultureInfo.InvariantCulture);
}
