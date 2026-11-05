using System.Globalization;
using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §12's <c>options.licenseMode</c>: <c>licensed:&lt;tier&gt;</c> or <c>evaluation</c>, and
/// what an <c>Invalid</c> outcome gets instead of a third value.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Here because this is the only assembly that can mint.</strong> The
/// <c>licensed:&lt;tier&gt;</c> arm needs a <see cref="LicenseOutcomeKind.Licensed"/> outcome; FS-15
/// §3 rule 5 fences the test key to this project and §4 records that no licence has ever been
/// minted, so no other suite in the repository can reach one. <see cref="LicenseModes"/> was written
/// in <c>Rendlio.Engine</c> beside the echo that consumes it, where that arm — the one every paying
/// customer's report carries — was exercised by nothing at all. That is why the type moved.
/// </para>
/// <para>
/// <strong>The expected values are typed out, not composed.</strong> Every literal below is FS-15
/// §12's and §2's, written by hand: a test that built its expectation from
/// <see cref="LicenseModes.LicensedPrefix"/> and <see cref="LicenseTiers.Token"/> would agree with
/// any edit to either and assert nothing. <see cref="The_two_shapes_are_the_ones_fs15_section_12_publishes"/>
/// closes the loop against the document itself.
/// </para>
/// </remarks>
public sealed class LicenseModesTests
{
    /// <summary>The document §12 lives in.</summary>
    private const string Fs15 = "docs/FS/FS-15-licensing.md";

    /// <summary>The release date the outcomes below are measured against.</summary>
    private static DateOnly ReleaseDate => LicenseVectors.ReleaseDate;

    /// <summary>Every tier, with the FS-15 §12 value a licence at that tier echoes.</summary>
    /// <returns>One row per tier — the enum itself, not a hand-kept subset of it.</returns>
    public static TheoryData<LicenseTier, string> Tiers()
    {
        var expected = new Dictionary<LicenseTier, string>
        {
            [LicenseTier.Community] = "licensed:community",
            [LicenseTier.Trial] = "licensed:trial",
            [LicenseTier.Founding] = "licensed:founding",
            [LicenseTier.EarlyAccess] = "licensed:early_access",
            [LicenseTier.Professional] = "licensed:professional",
            [LicenseTier.Enterprise] = "licensed:enterprise",
        };

        // Driven off the enum so a seventh tier is a red row here rather than a silent omission,
        // and the dictionary is the hand-written half it has to be matched against.
        TheoryData<LicenseTier, string> data = [];
        foreach (LicenseTier tier in Enum.GetValues<LicenseTier>())
        {
            data.Add(tier, expected[tier]);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void Each_tier_spells_its_licensed_mode(LicenseTier tier, string mode)
    {
        // The spelling on its own, with no licence involved: this is the assertion that fails if
        // `LicensedPrefix` loses its colon, gains a word, or the concatenation is swapped.
        Assert.Equal(mode, LicenseModes.Licensed(tier));
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_licence_at_each_tier_resolves_to_that_mode(LicenseTier tier, string mode)
    {
        // And the mapping, on a real minted licence per tier — so the arm that reads
        // `Claims.Tier` off a verified outcome is exercised rather than reasoned about. Community
        // is the tier that also records W9007 and enterprise the one that may carry affiliates;
        // neither changes the mode, which is the point of asserting all six.
        LicenseOutcome outcome = Resolve(Mint(tier), ClockFor(tier));

        Assert.Equal(LicenseOutcomeKind.Licensed, outcome.Kind);
        Assert.Equal(tier, outcome.Claims!.Tier);
        Assert.Equal(mode, LicenseModes.For(outcome));
    }

    [Fact]
    public void An_unlicensed_run_resolves_to_evaluation()
    {
        LicenseOutcome outcome = LicenseResolver.Resolve(
            new LicenseProbe(null, null, null, null),
            ReleaseDate,
            LicenseClocks.Forbidden,
            TestKeys.Trusted);

        Assert.Equal(LicenseOutcomeKind.Evaluation, outcome.Kind);
        Assert.Equal("evaluation", LicenseModes.For(outcome));
    }

    [Theory]
    [InlineData(LicenseVectors.ExpiredMaintenance)]
    [InlineData(LicenseVectors.TrialExpired)]
    public void A_licence_whose_window_closed_resolves_to_evaluation_and_not_to_its_tier(string fixture)
    {
        // The pair FS-15 §5 step 8 sends to evaluation mode with their claims intact. The claims are
        // what makes this worth asserting: `For` reads `Kind` first, so a version that keyed off
        // `Claims is not null` would echo `licensed:professional` for a licence that watermarks
        // every page — and FS-15 §12 makes the mode the field a pipeline reads to know that.
        LicenseVector vector = LicenseVectors.Of(fixture);

        LicenseOutcome outcome = LicenseResolver.Resolve(
            new LicenseProbe(RepoPaths.LicenceInput(fixture), null, null, null),
            ReleaseDate,
            vector.At is { } instant ? LicenseClocks.Fixed(instant) : LicenseClocks.Forbidden,
            TestKeys.Trusted);

        Assert.Equal(LicenseOutcomeKind.Evaluation, outcome.Kind);
        Assert.NotNull(outcome.Claims);
        Assert.Equal("evaluation", LicenseModes.For(outcome));
    }

    [Fact]
    public void An_invalid_licence_has_no_mode_at_all()
    {
        // FS-15 §5 step 9 makes an Invalid explicit source a hard error and §12 completes no run
        // under one, so there is no options echo for it. A third value here — or `evaluation`
        // quietly reused — would be a report claiming a watermarked run that never happened.
        LicenseOutcome outcome = LicenseResolver.Resolve(
            new LicenseProbe(RepoPaths.LicenceInput(LicenseVectors.BadSignature), null, null, null),
            ReleaseDate,
            LicenseClocks.Forbidden,
            TestKeys.Trusted);

        Assert.Equal(LicenseOutcomeKind.Invalid, outcome.Kind);

        ArgumentOutOfRangeException refused =
            Assert.Throws<ArgumentOutOfRangeException>(() => LicenseModes.For(outcome));

        Assert.Equal("outcome", refused.ParamName);
    }

    [Fact]
    public void A_null_outcome_is_refused_rather_than_defaulted()
    {
        Assert.Throws<ArgumentNullException>(() => LicenseModes.For(null!));
    }

    [Fact]
    public void An_undeclared_tier_has_no_mode()
    {
        // The guard behind `Licensed`, which delegates to LicenseTiers.Token: a cast integer is not
        // a tier FS-15 §2 declares, and inventing `licensed:7` for it would put a value in a
        // customer's report that §12 does not admit.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => LicenseModes.Licensed((LicenseTier)int.MaxValue));
    }

    [Fact]
    public void The_two_shapes_are_the_ones_fs15_section_12_publishes()
    {
        // The FS text is the requirement, so the two values are read out of §12 rather than
        // compared against themselves. Its line is:
        //   the report `options` echo includes `licenseMode: "licensed:<tier>" | "evaluation"`
        string section = Section12();

        Assert.Contains(
            "`licenseMode: \"" + LicenseModes.LicensedPrefix + "<tier>\" | \""
                + LicenseModes.Evaluation + "\"`",
            section,
            StringComparison.Ordinal);

        // And the tier that fills <tier> is §2's token, which is what LicenseTiers owns and what
        // `license info`'s Tier: line renders (§10) — one spelling, three readers.
        Assert.Equal(
            LicenseModes.LicensedPrefix + LicenseTiers.Token(LicenseTier.Professional),
            LicenseModes.Licensed(LicenseTier.Professional));
    }

    [Fact]
    public void Nothing_but_the_tier_reaches_the_mode()
    {
        // FS-15 §11: "The compat report never contains the licensee identity", and §12 closes with
        // "no other licence data appears in the report". Two licences of one tier differing in every
        // other claim produce one value, and that is the promise rather than a coincidence.
        LicenseOutcome first = Resolve(Mint(
            LicenseTier.Professional,
            id: "aaaaaaaa-1111-4111-8111-111111111111",
            subject: "Contoso Pharmaceuticals AG"));

        LicenseOutcome second = Resolve(Mint(
            LicenseTier.Professional,
            id: "bbbbbbbb-2222-4222-8222-222222222222",
            subject: "Northwind Traders Ltd"));

        Assert.NotEqual(first.Claims!.Subject, second.Claims!.Subject);
        Assert.NotEqual(first.Claims.Id, second.Claims.Id);
        Assert.Equal(LicenseModes.For(second), LicenseModes.For(first));

        // Stated the other way as well, so the assertion is not satisfiable by a mode that is
        // constant across tiers too.
        Assert.NotEqual(
            LicenseModes.For(first),
            LicenseModes.For(Resolve(Mint(LicenseTier.Enterprise))));
    }

    /// <summary>
    /// The <c>iat</c> every licence minted here carries — FS-15 §2's example instant, 2025-05-01.
    /// </summary>
    private static DateTimeOffset IssuedAt { get; } = DateTimeOffset.FromUnixTimeSeconds(1746057600);

    /// <summary>FS-15 §5 over a licence text handed in through the environment, test key trusted.</summary>
    /// <param name="licence">The compact JWS.</param>
    /// <param name="clock">The §5 step 8b clock, or null for one that must not be read.</param>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// §4 item 2's raw-JWS form, so nothing touches the filesystem. The clock defaults to
    /// <see cref="LicenseClocks.Forbidden"/>, which is what says the resolver did not read one — and
    /// step 8b <em>does</em> read one for <see cref="LicenseTier.Trial"/> whatever the window says,
    /// because the tier is the guard and not the expiry. That is the rule
    /// <c>LicenseResolverTests.No_vector_but_a_trial_reads_the_clock</c> owns as a population; the
    /// trial row below supplies a clock for it rather than restating it.
    /// </remarks>
    private static LicenseOutcome Resolve(string licence, TimeProvider? clock = null) =>
        LicenseResolver.Resolve(
            new LicenseProbe(null, licence, null, null),
            ReleaseDate,
            clock ?? LicenseClocks.Forbidden,
            TestKeys.Trusted);

    /// <summary>
    /// The clock a tier's resolution needs: an instant inside the trial window for
    /// <see cref="LicenseTier.Trial"/>, and one that must not be read for every other tier.
    /// </summary>
    /// <param name="tier">The tier being resolved.</param>
    /// <returns>The clock.</returns>
    /// <remarks>
    /// The <em>tier</em> decides, not the outcome, which is FS-15 §5 step 8b's own shape: "if
    /// <c>tier == trial</c>: if <c>DateTime.UtcNow &gt; iat + 30 days</c>". <see cref="IssuedAt"/>
    /// itself is 30 days inside the window, so the trial licences below are current — an expired one
    /// is <c>LIC/trial-expired</c>'s job and is asserted through the vector, above.
    /// </remarks>
    private static TimeProvider ClockFor(LicenseTier tier) => tier == LicenseTier.Trial
        ? LicenseClocks.Fixed(IssuedAt)
        : LicenseClocks.Forbidden;

    /// <summary>
    /// A licence at one tier, minted here. §15 names a vector for four of the six tiers and none for
    /// founding, early access or community, so the set is minted rather than read.
    /// </summary>
    /// <param name="tier">The <c>tier</c> claim.</param>
    /// <param name="id">The <c>lic</c> claim.</param>
    /// <param name="subject">The <c>sub</c> claim.</param>
    /// <returns>The compact JWS.</returns>
    /// <remarks>
    /// <c>maintenance_until</c> is well past <see cref="ReleaseDate"/>, so §5 step 8a passes for
    /// every tier; <c>iat</c> is FS-15 §2's example instant, so step 8b's window is open at
    /// <see cref="IssuedAt"/> for the one tier that consults it.
    /// </remarks>
    private static string Mint(
        LicenseTier tier,
        string id = "7c9e6679-7425-40de-944b-e07fc1f90ae7",
        string subject = "ACME Industries AG") =>
        LicenseMinter.Mint(string.Format(
            CultureInfo.InvariantCulture,
            """{{"lic":"{0}","sub":"{1}","tier":"{2}","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets"}}""",
            id,
            subject,
            LicenseTiers.Token(tier)));

    /// <summary>The body of FS-15 §12.</summary>
    /// <returns>The section's text, LF-joined.</returns>
    private static string Section12()
    {
        string[] lines = File.ReadAllLines(Path.Combine(RepoPaths.Root, Fs15), Encoding.UTF8);

        int start = Array.FindIndex(
            lines,
            static line => line.StartsWith("## 12.", StringComparison.Ordinal));
        Assert.True(start >= 0, $"No '## 12.' heading in {Fs15}.");

        int end = Array.FindIndex(
            lines,
            start + 1,
            static line => line.StartsWith("## ", StringComparison.Ordinal));
        Assert.True(end > start, $"{Fs15} §12 is not followed by another section.");

        return string.Join('\n', lines[(start + 1)..end]);
    }
}
