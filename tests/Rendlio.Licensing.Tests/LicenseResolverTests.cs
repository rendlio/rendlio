using System.Reflection;
using Rendlio.Report;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §5 run whole — discovery, signature, claims, the two time rules, the outcome and the §14
/// warnings — over the committed <c>spec/fixtures/LIC/</c> vectors and the cases around them.
/// </summary>
/// <remarks>
/// <para>
/// <c>LicenseVectorTests</c> pins each vector to its steps 1–6 verdict; this pins the rest. The two
/// halves are separate because a verdict and an outcome fail differently: a vector that stopped
/// verifying would still reach an outcome, and one whose outcome regressed would still reach its
/// verdict.
/// </para>
/// <para>
/// <strong>Every case states its own release date and instant.</strong> §7 item 4 stamps every
/// build in this repository <c>1970-01-01</c> so licences validate during development, which makes
/// §5 step 8a unreachable through the public entry point here — the internal overload takes the
/// date for the same reason the verifier's takes a key table. The clock is
/// <see cref="LicenseClocks.Forbidden"/> unless a case is about a trial, so a resolver that started
/// reading <c>UtcNow</c> on some other path fails rather than quietly becoming non-deterministic.
/// </para>
/// </remarks>
public sealed class LicenseResolverTests
{
    /// <summary>
    /// The properties a record's synthesized <c>PrintMembers</c> reads: the public instance ones the
    /// type itself declares.
    /// </summary>
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    /// <summary>
    /// The date §7's rule is measured against here — FS-15 §7 item 1's own example, and the one
    /// <see cref="LicenseVectors.ReleaseDate"/> states for the vector table.
    /// </summary>
    private static DateOnly ReleaseDate => LicenseVectors.ReleaseDate;

    /// <summary>Every reason FS-15 §5 step 9 can put in an outcome.</summary>
    /// <returns>The theory rows — the enum itself, not a hand-kept list of it.</returns>
    public static TheoryData<LicenseReason> Reasons()
    {
        TheoryData<LicenseReason> data = [];
        foreach (LicenseReason reason in Enum.GetValues<LicenseReason>())
        {
            data.Add(reason);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void Each_vector_reaches_its_declared_outcome(string fixture)
    {
        LicenseVector vector = LicenseVectors.Of(fixture);

        LicenseOutcome outcome = Explicit(fixture, vector);

        Assert.True(
            outcome.Kind == vector.Outcome && outcome.Reason == vector.Reason,
            $"{fixture} ({vector.Intent}) resolved to {outcome.Kind}/{outcome.Reason}, expected "
            + $"{vector.Outcome}/{vector.Reason}.");

        Assert.Equal(vector.Claim, outcome.Claim);
    }

    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void No_vector_but_a_trial_reads_the_clock(string fixture)
    {
        // §6 makes trial expiry the only rule with a clock in it, and a front that read UtcNow on
        // every path would satisfy every outcome assertion in this file while making the whole
        // thing non-deterministic. LicenseClocks.Forbidden throws when read, so this is the only
        // shape that says "this did not happen".
        LicenseVector vector = LicenseVectors.Of(fixture);
        if (vector.At is not null)
        {
            return;
        }

        LicenseOutcome outcome = Resolve(Named(fixture), ReleaseDate, LicenseClocks.Forbidden);

        Assert.Equal(vector.Outcome, outcome.Kind);
    }

    [Fact]
    public void A_trial_is_current_at_the_boundary_and_expired_one_second_later()
    {
        // §5 step 8b expires a trial when UtcNow > iat + 30 days, so the boundary instant itself is
        // still current. Both sides on one licence, because a resolver written with >= would pass
        // every other case in this file and cut every trial a second short.
        LicenseVector active = LicenseVectors.Of(LicenseVectors.TrialActive);
        DateTimeOffset boundary = active.At!.Value;

        Assert.Equal(
            LicenseOutcomeKind.Licensed,
            Resolve(Named(active.Fixture), ReleaseDate, LicenseClocks.Fixed(boundary)).Kind);

        Assert.Equal(
            LicenseOutcomeKind.Licensed,
            Resolve(Named(active.Fixture), ReleaseDate, LicenseClocks.Fixed(boundary.AddSeconds(-1))).Kind);

        LicenseOutcome expired = Resolve(
            Named(active.Fixture),
            ReleaseDate,
            LicenseClocks.Fixed(boundary.AddSeconds(1)));

        Assert.Equal(LicenseOutcomeKind.Evaluation, expired.Kind);
        Assert.Equal(LicenseReason.TrialExpired, expired.Reason);
    }

    [Fact]
    public void An_expired_trial_records_W9005_with_the_date_it_expired()
    {
        LicenseVector vector = LicenseVectors.Of(LicenseVectors.TrialExpired);

        LicenseOutcome outcome = Explicit(vector.Fixture, vector);

        LicenseDiagnostic warning = Assert.Single(outcome.Diagnostics);
        Assert.Equal(LicenseWarnings.TrialExpired, warning.Code);
        Assert.Equal(WarningSeverity.Warn, warning.Severity);
        Assert.Equal(
            "Trial licence expired on 2024-05-31 — evaluation watermark applied",
            Format(outcome));

        // Every other outcome is unchanged: an expired trial is not an invalid licence (§8), and
        // its claims are what §10's "Trial expires:" line renders.
        Assert.NotNull(outcome.Claims);
        Assert.Equal(LicenseTier.Trial, outcome.Claims.Tier);
        Assert.True(outcome.IsWatermarked);
    }

    [Fact]
    public void A_licence_covers_every_build_released_within_its_window()
    {
        // §7 item 3's promise, on the same file the out-of-maintenance case uses: maintenance
        // expiry never disables a build a customer already has. A rule tested only where it refuses
        // is a rule whose acceptance side has never run.
        LicenseVector vector = LicenseVectors.Of(LicenseVectors.ExpiredMaintenance);
        var window = new DateOnly(2026, 1, 1);

        foreach (DateOnly released in new[] { window, window.AddDays(-1), new DateOnly(1970, 1, 1) })
        {
            LicenseOutcome outcome = Resolve(Named(vector.Fixture), released, LicenseClocks.Forbidden);

            Assert.True(
                outcome.Kind == LicenseOutcomeKind.Licensed,
                $"a build released {released} is inside a window ending {window} and got {outcome.Kind}.");
        }

        Assert.Equal(
            LicenseOutcomeKind.Evaluation,
            Resolve(Named(vector.Fixture), window.AddDays(1), LicenseClocks.Forbidden).Kind);
    }

    [Fact]
    public void An_out_of_maintenance_licence_records_W9006_with_both_dates()
    {
        LicenseVector vector = LicenseVectors.Of(LicenseVectors.ExpiredMaintenance);

        LicenseOutcome outcome = Explicit(vector.Fixture, vector);

        LicenseDiagnostic warning = Assert.Single(outcome.Diagnostics);
        Assert.Equal(LicenseWarnings.MaintenanceExpired, warning.Code);
        Assert.Equal(WarningSeverity.Warn, warning.Severity);
        Assert.Equal(
            "Maintenance expired: build released 2026-08-19, maintenance until 2026-01-01 — "
            + "evaluation watermark applied",
            Format(outcome));
    }

    [Fact]
    public void An_out_of_maintenance_licence_still_carries_its_claims()
    {
        // §10 prints the licensee, the tier and the dates beside the W9006 explanation, so the
        // claims have to survive a rule that only says which builds they cover.
        LicenseVector vector = LicenseVectors.Of(LicenseVectors.ExpiredMaintenance);

        LicenseOutcome outcome = Explicit(vector.Fixture, vector);

        Assert.NotNull(outcome.Claims);
        Assert.Equal("Fabrikam Systems SA", outcome.Claims.Subject);
        Assert.Equal(new DateOnly(2026, 1, 1), outcome.Claims.MaintenanceUntil);
    }

    [Fact]
    public void A_suite_licence_is_licensed_and_keeps_its_audience()
    {
        LicenseOutcome outcome = Explicit(LicenseVectors.AudSuite);

        Assert.Equal(LicenseOutcomeKind.Licensed, outcome.Kind);
        Assert.NotNull(outcome.Claims);
        Assert.Equal(ProductAudience.Suite, outcome.Claims.Audience);
        Assert.False(outcome.IsWatermarked);
    }

    [Fact]
    public void An_enterprise_licence_carries_its_affiliates_verbatim_and_in_order()
    {
        // §10 lists each affiliate on its own indented line, verbatim, so the claim is a list
        // rather than a set. One of the three is not ASCII on purpose — see the fixture's README.
        LicenseOutcome outcome = Explicit(LicenseVectors.EnterpriseAffiliates);

        Assert.Equal(LicenseOutcomeKind.Licensed, outcome.Kind);
        Assert.NotNull(outcome.Claims);

        string[] expected = ["Litware Nord AG", "Litware Süd AG", "Litware Ost AG"];
        Assert.Equal(expected, outcome.Claims.Affiliates);
    }

    [Theory]
    [InlineData(LicenseVectors.AudUnknown, LicenseClaimsReader.Audience, "bad-claims:aud")]
    [InlineData(LicenseVectors.AffiliatesOnProfessional, LicenseClaimsReader.Affiliates, "bad-claims:affiliates")]
    public void A_claim_failure_names_the_claim_in_W9004(string fixture, string claim, string reason)
    {
        // §14: W9004 is the claim-validation detail and it "accompanies W9002/W9003" — so two
        // warnings, in the order §5 reaches them, and the reason W9002 renders carries the claim too.
        LicenseOutcome outcome = Explicit(fixture);

        Assert.Equal(LicenseOutcomeKind.Invalid, outcome.Kind);
        Assert.Equal(claim, outcome.Claim);
        Assert.Equal(reason, outcome.ReasonToken);

        string[] codes = [LicenseWarnings.ExplicitLicenceInvalid, LicenseWarnings.ClaimsInvalid];
        Assert.Equal(codes, outcome.Diagnostics.Select(static diagnostic => diagnostic.Code));

        WarningSeverity[] severities = [WarningSeverity.Error, WarningSeverity.Error];
        Assert.Equal(severities, outcome.Diagnostics.Select(static diagnostic => diagnostic.Severity));

        string[] messages =
        [
            $"Licence file invalid ({reason}) — source: {RepoPaths.LicenceInput(fixture)}",
            $"Licence claims invalid ({claim})",
        ];
        Assert.Equal(messages, Messages(outcome));
    }

    [Fact]
    public void A_verification_failure_that_names_no_claim_records_W9002_alone()
    {
        // W9004 rides beside W9002 only when step 7 got far enough to name a claim. A bad signature
        // never reaches step 7 at all, so a second warning here would be a claim detail invented for
        // a payload nothing looked at.
        LicenseOutcome outcome = Explicit(LicenseVectors.BadSignature);

        LicenseDiagnostic warning = Assert.Single(outcome.Diagnostics);
        Assert.Equal(LicenseWarnings.ExplicitLicenceInvalid, warning.Code);
        Assert.Null(outcome.Claim);
        Assert.Equal("bad-signature", outcome.ReasonToken);
    }

    [Fact]
    public void A_broken_discovered_file_degrades_to_evaluation_with_W9003()
    {
        // The §15 row: a broken Rendlio.Sheets.license in the working directory continues the run.
        using var working = new TempDirectory();
        working.WriteLicenceFile(Text(LicenseVectors.DiscoveredInvalidFile));

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, null, working.Path, null),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Evaluation, outcome.Kind);
        Assert.Equal(LicenseReason.BadHeader, outcome.Reason);
        Assert.True(outcome.IsWatermarked);

        LicenseDiagnostic warning = Assert.Single(outcome.Diagnostics);
        Assert.Equal(LicenseWarnings.DiscoveredLicenceInvalid, warning.Code);
        Assert.Equal(WarningSeverity.Warn, warning.Severity);
        Assert.Equal(
            "Discovered licence file invalid (bad-header) — continuing in evaluation mode",
            Format(outcome));
    }

    [Fact]
    public void The_same_bytes_are_a_hard_error_from_an_explicit_source()
    {
        // The other half of §5 step 9's asymmetry, on one file: the reason is identical and only the
        // consequence differs. Neither half can be satisfied by a front that has stopped telling the
        // two sources apart.
        LicenseOutcome explicitly = Explicit(LicenseVectors.DiscoveredInvalidFile);

        Assert.Equal(LicenseOutcomeKind.Invalid, explicitly.Kind);
        Assert.Equal(LicenseReason.BadHeader, explicitly.Reason);
        Assert.False(explicitly.IsWatermarked);
        Assert.Equal(LicenseWarnings.ExplicitLicenceInvalid, Assert.Single(explicitly.Diagnostics).Code);
    }

    [Fact]
    public void A_broken_file_in_the_home_directory_degrades_the_same_way()
    {
        // §5 step 9 puts discovery items 3 and 4 on one side of the line, so the home directory has
        // to behave as the working directory does — the two probes differ in where they look and in
        // nothing else.
        using var home = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(home.Path, LicenseProbe.HomeDirectoryName));
        File.WriteAllText(
            Path.Combine(home.Path, LicenseProbe.HomeDirectoryName, LicenseProbe.FileName),
            Text(LicenseVectors.DiscoveredInvalidFile));

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, null, null, home.Path),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Evaluation, outcome.Kind);
        Assert.Equal(LicenseSourceKind.HomeDirectory, outcome.Source.Kind);
        Assert.Equal(LicenseWarnings.DiscoveredLicenceInvalid, Assert.Single(outcome.Diagnostics).Code);
    }

    [Fact]
    public void A_broken_licence_in_the_environment_is_a_hard_error()
    {
        // §5 step 9 groups discovery items 1 and 2: a licence named by the environment fails as hard
        // as one named by --license. The variable is how a container is licensed, so a broken value
        // there is a misconfiguration rather than a stray file.
        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, Text(LicenseVectors.DiscoveredInvalidFile), null, null),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Invalid, outcome.Kind);
        Assert.Equal(LicenseSourceKind.Environment, outcome.Source.Kind);
        Assert.Equal(
            $"Licence file invalid (bad-header) — source: {LicenseProbe.EnvironmentVariable}",
            Format(outcome));
    }

    [Fact]
    public void Nothing_found_is_evaluation_and_W9001()
    {
        // §4 item 5 and §5 step 1. W9001 is `warn` because §12 turns on its being one: a watermarked
        // conversion exits 1 at best, never 0, so a pipeline notices it is unlicensed.
        using var working = new TempDirectory();
        using var home = new TempDirectory();

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, null, working.Path, home.Path),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Evaluation, outcome.Kind);
        Assert.Equal(LicenseReason.NoLicenceFound, outcome.Reason);
        Assert.Equal(LicenseSourceKind.None, outcome.Source.Kind);
        Assert.True(outcome.IsWatermarked);

        LicenseDiagnostic warning = Assert.Single(outcome.Diagnostics);
        Assert.Equal(LicenseWarnings.NoLicenceFound, warning.Code);
        Assert.Equal(WarningSeverity.Warn, warning.Severity);
        Assert.Equal(
            "No licence found — evaluation watermark applied.",
            Format(outcome));
    }

    [Fact]
    public void W9001_reaches_a_report_once_per_conversion_and_never_once_per_page()
    {
        // FS-15 §9 step 7: "Emit W9001 once per conversion (not per page)". Two facts make that
        // true here and neither is obvious on its own.
        //
        // The first is that the verdict is reached once: §5 runs over the run's inputs — a flag, an
        // environment variable, two directories — and nothing on a page, so a conversion has one
        // outcome carrying one W9001 whatever it goes on to paint.
        //
        // The second is that the count is EARNED rather than collected: ReportBuilder.Warn appends,
        // it does not fold duplicates by code, so a per-page emitter would leave one row per page
        // in the report and this assertion would see them. That is measured below rather than
        // assumed, because a builder that deduped would make the "once" here vacuous.
        //
        // The remaining half of the rule is that FS-15 §9's per-page composer has no report at all
        // to warn into, which Rendlio.Text.Tests measures on the composer itself.
        using var working = new TempDirectory();
        using var home = new TempDirectory();

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, null, working.Path, home.Path),
            ReleaseDate,
            LicenseClocks.Forbidden);

        var report = new ReportBuilder(LicenseWarnings.Messages);
        outcome.RecordInto(report);

        CompatibilityReport built = report.Build(Envelope());

        ReportWarning warning = Assert.Single(built.Warnings);
        Assert.Equal(LicenseWarnings.NoLicenceFound, warning.Code);
        Assert.Equal(WarningSeverity.Warn, warning.Severity);

        // And the consequence that severity brings, which is the half of step 7 a count cannot show:
        // one W9001 is enough to move FS-00 §8's ladder off Success, so an unlicensed conversion
        // reports `warnings` and exits 1 rather than 0. That is what makes an evaluation build
        // visible to a CI job that reads nothing but the exit code, and it is asserted here because
        // no watermarked run exists end to end yet to demonstrate it.
        Assert.Equal(ReportStatus.Warnings, built.Result.Status);
        Assert.Equal(1, built.Result.ExitCode);

        // Non-vacuity for the ladder: the same envelope with nothing recorded is a clean 0, so the
        // 1 above is W9001's doing and not this envelope's.
        CompatibilityReport clean = new ReportBuilder(LicenseWarnings.Messages).Build(Envelope());

        Assert.Equal(ReportStatus.Success, clean.Result.Status);
        Assert.Equal(0, clean.Result.ExitCode);

        // The non-vacuity control: the same outcome recorded a second time, as a stage running once
        // per page would, is two rows and not one.
        var perPage = new ReportBuilder(LicenseWarnings.Messages);
        outcome.RecordInto(perPage);
        outcome.RecordInto(perPage);

        Assert.Equal(2, perPage.Build(Envelope()).Warnings.Count);
    }

    [Fact]
    public void An_explicit_path_that_is_not_there_is_a_hard_error()
    {
        // FS-15 §17 OPEN-9's documented fallback. Reporting W9001 here would make --license
        // /nowhere a silent evaluation run — the CLI ignoring the flag it was given.
        using var root = new TempDirectory();
        using var working = new TempDirectory();
        working.WriteLicenceFile(Text(LicenseVectors.ValidProfessional));

        string absent = Path.Combine(root.Path, "absent.license");
        LicenseOutcome outcome = Resolve(
            new LicenseProbe(absent, null, working.Path, null),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Invalid, outcome.Kind);
        Assert.Equal(LicenseReason.Unreadable, outcome.Reason);
        Assert.Equal("unreadable", outcome.ReasonToken);
        Assert.Equal($"Licence file invalid (unreadable) — source: {absent}", Format(outcome));
    }

    [Fact]
    public void An_unreadable_discovered_file_degrades_to_evaluation()
    {
        // FS-15 §17 OPEN-9's other side. A directory where a licence file should be is present and
        // unreadable — the same state a locked or unpermitted file reaches — and it degrades exactly
        // as a broken one does rather than being skipped as absent.
        using var working = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(working.Path, LicenseProbe.FileName));

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, null, working.Path, null),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Evaluation, outcome.Kind);
        Assert.Equal(LicenseReason.Unreadable, outcome.Reason);
        Assert.Equal(LicenseWarnings.DiscoveredLicenceInvalid, Assert.Single(outcome.Diagnostics).Code);
    }

    [Fact]
    public void A_licence_carried_in_the_variable_itself_is_licensed()
    {
        // §15's LIC/env-raw-jws row promises an outcome — "Licensed; source Environment, described
        // as RENDLIO_LICENSE" — and LicenseDiscoveryTests pins only the candidate §4 item 2 picked
        // up. Each_vector_reaches_its_declared_outcome reaches this vector as an *explicit path*,
        // so until this case the one thing the fixture exists for was the one thing no assertion
        // ran it through. The working and home directories are real and empty, so a resolver that
        // fell through to them would answer W9001 rather than this.
        using var working = new TempDirectory();
        using var home = new TempDirectory();

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, Text(LicenseVectors.EnvRawJws), working.Path, home.Path),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Licensed, outcome.Kind);
        Assert.Equal(LicenseSourceKind.Environment, outcome.Source.Kind);
        Assert.Equal(LicenseProbe.EnvironmentVariable, outcome.Source.Description);
        Assert.Empty(outcome.Diagnostics);

        // This vector's claims and not another's: the set holds fifteen licences, and an outcome
        // assertion on its own would not notice which of them was read.
        Assert.NotNull(outcome.Claims);
        Assert.Equal("Wingtip Toys Inc", outcome.Claims.Subject);
        Assert.Equal(LicenseTier.Founding, outcome.Claims.Tier);
    }

    [Fact]
    public void A_licence_the_variable_names_by_path_is_licensed()
    {
        // §15's LIC/env-path row, at the same end. The filename is the test's own because §4 item 2
        // puts no constraint on it, and it carries two dots on purpose: this is the value shape the
        // heuristic has to decline before it reads anything off disk.
        using var root = new TempDirectory();
        string path = root.Write("acme.v1.license", Text(LicenseVectors.EnvPath));

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, path, null, null),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Licensed, outcome.Kind);
        Assert.Equal(LicenseSourceKind.Environment, outcome.Source.Kind);
        Assert.Equal(path, outcome.Source.Description);
        Assert.Empty(outcome.Diagnostics);

        Assert.NotNull(outcome.Claims);
        Assert.Equal("Woodgrove Bank NV", outcome.Claims.Subject);
        Assert.Equal(LicenseTier.EarlyAccess, outcome.Claims.Tier);
    }

    [Fact]
    public void A_variable_naming_a_file_that_is_not_there_is_a_hard_error()
    {
        // §17 OPEN-9's fallback on discovery item 2. An_explicit_path_that_is_not_there_is_a_hard_error
        // states it for item 1 only, and §5 step 9 groups the two: a variable pointing at a deleted
        // file is the way a container is mislicensed, so it must fail as hard as --license does and
        // must not be answered by whatever licence happens to sit in the working directory.
        using var root = new TempDirectory();
        using var working = new TempDirectory();
        working.WriteLicenceFile(Text(LicenseVectors.ValidProfessional));

        string absent = Path.Combine(root.Path, "absent.license");
        LicenseOutcome outcome = Resolve(
            new LicenseProbe(null, absent, working.Path, null),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Invalid, outcome.Kind);
        Assert.Equal(LicenseReason.Unreadable, outcome.Reason);
        Assert.Equal(LicenseSourceKind.Environment, outcome.Source.Kind);
        Assert.Equal($"Licence file invalid (unreadable) — source: {absent}", Format(outcome));
    }

    [Theory]
    [InlineData(LicenseReason.Unreadable, "unreadable")]
    [InlineData(LicenseReason.TooLarge, "too-large")]
    [InlineData(LicenseReason.Malformed, "malformed")]
    [InlineData(LicenseReason.BadHeader, "bad-header")]
    [InlineData(LicenseReason.UnknownKid, "unknown-kid")]
    [InlineData(LicenseReason.BadSignature, "bad-signature")]
    [InlineData(LicenseReason.BadClaims, "bad-claims")]
    public void Every_reason_W9002_can_render_spells_its_own_section_5_token(LicenseReason reason, string token)
    {
        Assert.Equal(token, LicenseReasons.Token(reason));

        // Both readings of the same table, so a future edit cannot make one of them disagree: the
        // throwing overload is written in terms of this one, and this asserts it stayed that way.
        Assert.True(LicenseReasons.TryGetToken(reason, claim: null, out string? total));
        Assert.Equal(token, total);
    }

    [Theory]
    [InlineData(LicenseReason.None)]
    [InlineData(LicenseReason.NoLicenceFound)]
    [InlineData(LicenseReason.TrialExpired)]
    [InlineData(LicenseReason.MaintenanceExpired)]
    public void A_reason_whose_warning_has_no_reason_hole_has_no_token(LicenseReason reason)
    {
        // §14 interpolates a {reason} into W9002 and W9003 only. W9001, W9005 and W9006 each state
        // their whole situation in their own wording, so there is no token for these four — and a
        // Token that answered one anyway would hand FS-10's `license info` a word §5 does not have.
        Assert.Throws<ArgumentOutOfRangeException>(() => LicenseReasons.Token(reason));

        // Who is asking decides whether that is a refusal. A caller naming a reason asserts a token
        // exists; a caller merely holding an outcome asserts nothing, so the outcome's own property
        // answers null instead — and must, because it is not the only one reading it. The sweep
        // below is why.
        Assert.False(LicenseReasons.TryGetToken(reason, claim: null, out string? token));
        Assert.Null(token);
        Assert.Null(Shape(reason).ReasonToken);
    }

    [Fact]
    public void Section_14_gives_every_reason_this_type_declares_to_one_of_its_two_lists()
    {
        // The two theories above are hand-kept lists that between them happen to name all eleven
        // reasons — and nothing said so, so a twelfth joined neither and nothing noticed. Measured
        // by declaring one: this assembly stays green, the sweep below included, because that sweep
        // asks whether a reason can be PRINTED and not whether §14 gives it a word to print.
        //
        // The gap is narrower than it looks and it opened in this round. Verdict used to throw for a
        // reason it did not know; it answers null now, because the property behind ToString() cannot
        // be allowed to throw. The refusal did not go away — Token still raises it — but it moved
        // downstream to whoever asks for a token by name, which in this module is LicenseResolver
        // composing a W9002 for a licence it has just refused. So an unclassified reason stopped
        // being a throw on the first call and became a throw at the moment a customer's licence is
        // rejected, on a path that only runs once §5 has already decided against them. This is the
        // assertion that keeps a reason from reaching either state: both lists are read off the enum
        // rather than kept beside it, so a new member lands in one of them and reds it by name.
        //
        // Enum order is the comparison's order on purpose. Renumbering a public enum is a breaking
        // change on its own, so a red for that is a red worth having.
        Assert.Equal(
            [
                nameof(LicenseReason.Unreadable),
                nameof(LicenseReason.TooLarge),
                nameof(LicenseReason.Malformed),
                nameof(LicenseReason.BadHeader),
                nameof(LicenseReason.UnknownKid),
                nameof(LicenseReason.BadSignature),
                nameof(LicenseReason.BadClaims),
            ],
            Classified(hasToken: true));

        Assert.Equal(
            [
                nameof(LicenseReason.None),
                nameof(LicenseReason.NoLicenceFound),
                nameof(LicenseReason.MaintenanceExpired),
                nameof(LicenseReason.TrialExpired),
            ],
            Classified(hasToken: false));
    }

    [Fact]
    public void A_value_the_reason_enum_never_declared_has_no_token_and_is_refused_by_name()
    {
        // TryGetToken is new public surface over an enum, so a caller can hand it a value C# will
        // cast without complaint and this type never declared. §14 has no word for that either, so
        // false and a null token is the answer rather than a throw — and Token, written in terms of
        // it, refuses exactly where it answers false. The parameter name is asserted because it is
        // the only part of the refusal a caller can branch on, and because nothing else here reads
        // it: the four-reason theory above asserts the exception's type and stops there.
        const LicenseReason undeclared = (LicenseReason)9999;

        Assert.False(LicenseReasons.TryGetToken(undeclared, claim: null, out string? token));
        Assert.Null(token);

        ArgumentOutOfRangeException refusal =
            Assert.Throws<ArgumentOutOfRangeException>(() => LicenseReasons.Token(undeclared));

        Assert.Equal("reason", refusal.ParamName);
    }

    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void Every_vector_s_outcome_can_be_printed(string fixture)
    {
        // A LicenseOutcome is a record, so its ToString() is the synthesized PrintMembers, so it
        // reads every public property the type declares — the computed ones nothing else calls
        // included. The shapes at risk are exactly the ones no other assertion here stringifies:
        // the licensed ones, and both of step 8's. It is not only a customer's log that pays for a
        // throw — an assertion failing while it holds an outcome formats that outcome to build its
        // own message, so the first reader to lose is whoever is debugging the next front.
        LicenseVector vector = LicenseVectors.Of(fixture);

        string printed = Explicit(fixture, vector).ToString();

        Assert.Contains(vector.Outcome.ToString(), printed, StringComparison.Ordinal);
        Assert.Contains(vector.Reason.ToString(), printed, StringComparison.Ordinal);
    }

    [Fact]
    public void The_outcome_with_no_licence_at_all_can_be_printed()
    {
        // §4 item 5 has no vector — there is no file to commit for it — and it is the state every
        // unlicensed install and every CI runner is in, so it is the shape a caller outside this
        // assembly meets first.
        LicenseOutcome outcome = Resolve(Empty(), ReleaseDate, LicenseClocks.Forbidden);

        string printed = outcome.ToString();

        Assert.Equal(LicenseReason.NoLicenceFound, outcome.Reason);
        Assert.Contains(nameof(LicenseOutcomeKind.Evaluation), printed, StringComparison.Ordinal);
        Assert.Contains(nameof(LicenseReason.NoLicenceFound), printed, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Reasons))]
    public void Every_reason_an_outcome_can_carry_reads_and_prints(LicenseReason reason)
    {
        // The class guard behind the two cases above, swept over the enum rather than over today's
        // five shapes so that a reason added later is inside the guarantee without anyone
        // remembering to widen this. Reading every declared property is the same reach PrintMembers
        // has, which is how one property that refused four reasons became a ToString() that refused
        // four outcomes.
        LicenseOutcome outcome = Shape(reason);

        foreach (PropertyInfo property in typeof(LicenseOutcome).GetProperties(Declared))
        {
            try
            {
                property.GetValue(outcome);
            }
            catch (TargetInvocationException failure)
            {
                Assert.Fail($"LicenseOutcome.{property.Name} threw for {reason}: {failure.InnerException}");
            }
        }

        Assert.Contains(reason.ToString(), outcome.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_licensed_outcome_records_no_warning_but_communitys()
    {
        // §5 step 9: "Licensed(claims) (emit W9007 info for community, else nothing)". §12 makes the
        // difference visible — a licensed run is the only one that can exit 0, so a warning recorded
        // for a paying customer would cost them their clean exit.
        foreach (LicenseVector vector in LicenseVectors.All.Where(static v => v.Outcome == LicenseOutcomeKind.Licensed))
        {
            LicenseOutcome outcome = Explicit(vector.Fixture, vector);

            Assert.True(
                outcome.Diagnostics.Count == 0,
                $"{vector.Fixture} is Licensed and recorded "
                + string.Join(", ", outcome.Diagnostics.Select(static d => d.Code)));
        }
    }

    [Fact]
    public void A_community_licence_records_W9007_and_is_still_licensed()
    {
        // The one tier that warns while licensed. There is no §15 vector for it — §8's community
        // row is granted by a web form or the embedded resource, both of which are later
        // milestones — so it is minted here, which is the same signing path every vector uses.
        using var root = new TempDirectory();
        string path = root.Write(
            "community.license",
            LicenseMinter.Mint(Payload(LicenseTiers.Community)));

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(path, null, null, null),
            ReleaseDate,
            LicenseClocks.Forbidden);

        Assert.Equal(LicenseOutcomeKind.Licensed, outcome.Kind);
        Assert.False(outcome.IsWatermarked);

        LicenseDiagnostic warning = Assert.Single(outcome.Diagnostics);
        Assert.Equal(LicenseWarnings.CommunitySelfCertified, warning.Code);
        Assert.Equal(WarningSeverity.Info, warning.Severity);
        Assert.Equal(
            "Community licence in use — self-certified eligibility applies",
            Format(outcome));
    }

    [Theory]
    [InlineData(LicenseTiers.Trial)]
    [InlineData(LicenseTiers.Founding)]
    [InlineData(LicenseTiers.EarlyAccess)]
    [InlineData(LicenseTiers.Professional)]
    [InlineData(LicenseTiers.Enterprise)]
    public void No_other_tier_records_anything_while_licensed(string tier)
    {
        using var root = new TempDirectory();
        string path = root.Write("tier.license", LicenseMinter.Mint(Payload(tier)));

        // A day after issuance, so the one row that reads the clock at all — the trial — is inside
        // its window and the tier under test is the only thing varying between rows.
        LicenseOutcome outcome = Resolve(
            new LicenseProbe(path, null, null, null),
            ReleaseDate,
            LicenseClocks.Fixed(new DateTimeOffset(2025, 8, 20, 0, 0, 0, TimeSpan.Zero)));

        Assert.Equal(LicenseOutcomeKind.Licensed, outcome.Kind);
        Assert.Empty(outcome.Diagnostics);
    }

    [Fact]
    public void The_release_date_rule_runs_before_the_trial_rule()
    {
        // §5 numbers 8a before 8b and step 9 speaks of "the warning from step 8" in the singular, so
        // a licence that has run out of both windows gets one explanation — and 8a's is the one the
        // reader needs, because renewing maintenance covers this build again while an expired trial
        // never will.
        using var root = new TempDirectory();
        string path = root.Write(
            "both.license",
            LicenseMinter.Mint(
                """{"lic":"c4b6c7d8-e2f4-4a5b-9718-93a4b5c6d7e8","sub":"Both Windows Ltd","tier":"trial","maintenance_until":"2026-01-01","iat":1672531200,"aud":"sheets"}"""));

        LicenseOutcome outcome = Resolve(
            new LicenseProbe(path, null, null, null),
            ReleaseDate,
            LicenseClocks.Forbidden);

        // Forbidden, and that is the assertion: step 8a returns before step 8b's clock is reached.
        Assert.Equal(LicenseReason.MaintenanceExpired, outcome.Reason);
        Assert.Equal(LicenseWarnings.MaintenanceExpired, Assert.Single(outcome.Diagnostics).Code);
    }

    [Fact]
    public void Recording_an_outcome_puts_its_warnings_in_a_report()
    {
        // FS-15 §12's report integration, through the accumulator FS-09 §6 defines. The wording
        // comes from the table and never from the call site, so what a report holds is what
        // LicenseWarnings.Messages spells.
        var report = new ReportBuilder(LicenseWarnings.Messages);

        Explicit(LicenseVectors.AudUnknown).RecordInto(report);

        CompatibilityReport built = report.Build(Envelope());

        // In the report's own order — FS-09 §6's severity-then-code — rather than re-sorted here,
        // so what is pinned is what a consumer reads.
        string[] codes = [LicenseWarnings.ExplicitLicenceInvalid, LicenseWarnings.ClaimsInvalid];
        Assert.Equal(codes, built.Warnings.Select(static warning => warning.Code));

        Assert.All(built.Warnings, static warning => Assert.Null(warning.Location));
    }

    [Fact]
    public void A_licensed_outcome_records_nothing_in_a_report()
    {
        var report = new ReportBuilder(LicenseWarnings.Messages);

        Explicit(LicenseVectors.ValidProfessional).RecordInto(report);

        Assert.Empty(report.Build(Envelope()).Warnings);
    }

    [Fact]
    public void The_public_entry_point_reads_this_builds_own_release_stamp()
    {
        // The overload the CLI will call. Every build here is stamped 1970-01-01 (§7 item 4), so the
        // one thing it can be shown to do is validate a licence no development build should ever
        // refuse — which is exactly what item 4 exists for.
        using var root = new TempDirectory();
        string path = root.Write("dev.license", LicenseMinter.Mint(Payload(LicenseTiers.Professional)));

        LicenseOutcome outcome = LicenseResolver.Resolve(new LicenseProbe(path, null, null, null));

        // The production table does not carry test-0000, so a shipped build refuses it at §5 step 5
        // — which is §3 rule 5 from the outcome's side rather than the verdict's, and is why this
        // case can run without knowing the date. The stamp is not asserted to be the development
        // one: CI exports SOURCE_DATE_EPOCH and may legitimately give another, which is exactly the
        // reason ReleaseDateStampTests reads it the same way.
        Assert.Equal(LicenseOutcomeKind.Invalid, outcome.Kind);
        Assert.Equal(LicenseReason.UnknownKid, outcome.Reason);
        Assert.Equal(path, outcome.Source.Description);
    }

    [Fact]
    public void A_null_probe_clock_or_key_table_is_refused()
    {
        Assert.Throws<ArgumentNullException>(static () => LicenseResolver.Resolve(null!));
        Assert.Throws<ArgumentNullException>(
            static () => LicenseResolver.Resolve(Empty(), ReleaseDate, null!, TestKeys.Trusted));
        Assert.Throws<ArgumentNullException>(
            static () => LicenseResolver.Resolve(Empty(), ReleaseDate, LicenseClocks.Forbidden, null!));
    }

    /// <summary>FS-15 §2's example claims at a given tier.</summary>
    /// <param name="tier">The tier token.</param>
    /// <returns>The payload JSON.</returns>
    /// <remarks>
    /// <c>iat</c> is 2025-08-19, and each caller states an instant inside the 30-day window that
    /// opens there, so the tier is the only thing that varies between rows.
    /// </remarks>
    private static string Payload(string tier) =>
        $$"""{"lic":"b3a5b6c7-d1e3-4f5a-8607-8293a4b5c6d7","sub":"Tier Sweep Ltd","tier":"{{tier}}","maintenance_until":"2027-05-01","iat":1755561600,"aud":"sheets"}""";

    /// <summary>An empty probe — no source anywhere.</summary>
    /// <returns>The probe.</returns>
    private static LicenseProbe Empty() => new(null, null, null, null);

    /// <summary>One side of §14's split, read off <see cref="LicenseReason"/> itself.</summary>
    /// <param name="hasToken">Whether to take the reasons §14 renders, or the ones it does not.</param>
    /// <returns>Their names, in the order the enum declares them.</returns>
    /// <remarks>
    /// Swept rather than listed, which is the whole point: a list would need widening by hand for a
    /// reason added later, and a reason nobody widened it for is the case this measures.
    /// </remarks>
    private static string[] Classified(bool hasToken) =>
    [
        .. Enum.GetValues<LicenseReason>()
            .Where(reason => LicenseReasons.TryGetToken(reason, claim: null, out _) == hasToken)
            .Select(static reason => reason.ToString()),
    ];

    /// <summary>An outcome carrying a given reason, in the shape FS-15 §5 step 9 gives that reason.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// Composed through step 9's own three factories rather than resolved, because the point is to
    /// cover the enum: <see cref="LicenseReason.None"/> is the absence of a failure and has no
    /// vector to reach it with, and neither does §4 item 5. Claims and source are what a resolved
    /// one of each shape carries — including the two that keep their claims past a failed time
    /// rule — so what prints here is what prints there.
    /// </remarks>
    private static LicenseOutcome Shape(LicenseReason reason) => reason switch
    {
        LicenseReason.None => LicenseOutcome.Licensed(SweepClaims(), SweepSource(), []),
        LicenseReason.NoLicenceFound =>
            LicenseOutcome.Evaluation(reason, claim: null, claims: null, LicenseSource.NotFound, []),
        LicenseReason.MaintenanceExpired or LicenseReason.TrialExpired =>
            LicenseOutcome.Evaluation(reason, claim: null, SweepClaims(), SweepSource(), []),
        LicenseReason.BadClaims =>
            LicenseOutcome.Invalid(reason, LicenseClaimsReader.Audience, SweepSource(), []),
        _ => LicenseOutcome.Invalid(reason, claim: null, SweepSource(), []),
    };

    /// <summary>A validated claim set, for the shapes of <see cref="Shape"/> that carry one.</summary>
    /// <returns>The claims.</returns>
    private static LicenseClaims SweepClaims() => new(
        Guid.Parse("b3a5b6c7-d1e3-4f5a-8607-8293a4b5c6d7"),
        "Tier Sweep Ltd",
        LicenseTier.Professional,
        new DateOnly(2027, 5, 1),
        1755561600,
        ProductAudience.Sheets,
        [],
        null);

    /// <summary>An explicit source, for the shapes of <see cref="Shape"/> that had one.</summary>
    /// <returns>The source.</returns>
    private static LicenseSource SweepSource() =>
        LicenseSource.Found(LicenseSourceKind.Explicit, "sweep.license");

    /// <summary>A probe naming a committed vector's own file as FS-15 §4 item 1's explicit path.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The probe.</returns>
    /// <remarks>
    /// The committed artifact, read from where it is committed, rather than a copy: the file the
    /// review looked at is the file the algorithm runs on.
    /// </remarks>
    private static LicenseProbe Named(string fixture) =>
        new(RepoPaths.LicenceInput(fixture), null, null, null);

    /// <summary>The committed licence text of a vector, without its trailing newline.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The compact JWS.</returns>
    private static string Text(string fixture) => File.ReadAllText(RepoPaths.LicenceInput(fixture)).Trim();

    /// <summary>Runs FS-15 §5 over a vector as an explicit source, at that vector's own instant.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The outcome.</returns>
    private static LicenseOutcome Explicit(string fixture) => Explicit(fixture, LicenseVectors.Of(fixture));

    /// <summary>Runs FS-15 §5 over a vector as an explicit source, at that vector's own instant.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <param name="vector">The vector, already resolved.</param>
    /// <returns>The outcome.</returns>
    private static LicenseOutcome Explicit(string fixture, LicenseVector vector) => Resolve(
        Named(fixture),
        ReleaseDate,
        vector.At is { } instant ? LicenseClocks.Fixed(instant) : LicenseClocks.Forbidden);

    /// <summary>Runs FS-15 §5 with the §3 rule 5 test key in the table.</summary>
    /// <param name="probe">The §4 inputs.</param>
    /// <param name="releaseDate">The §7 stamp to measure against.</param>
    /// <param name="clock">The §5 step 8b clock.</param>
    /// <returns>The outcome.</returns>
    private static LicenseOutcome Resolve(LicenseProbe probe, DateOnly releaseDate, TimeProvider clock) =>
        LicenseResolver.Resolve(probe, releaseDate, clock, TestKeys.Trusted);

    /// <summary>An outcome's first warning, formatted by the FS-15 §14 table.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The message a report would carry.</returns>
    private static string Format(LicenseOutcome outcome) => Messages(outcome)[0];

    /// <summary>Every warning of an outcome, formatted by the FS-15 §14 table, in order.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The messages.</returns>
    private static string[] Messages(LicenseOutcome outcome) =>
    [
        .. outcome.Diagnostics.Select(static diagnostic =>
            LicenseWarnings.Messages.Format(diagnostic.Code, diagnostic.MessageArgs)),
    ];

    /// <summary>The minimum FS-09 §2 envelope a report needs to be built.</summary>
    /// <returns>The envelope.</returns>
    private static ReportEnvelope Envelope() => new(
        RendlioBuild.Engine,
        new InputInfo(Sha256: "0", SizeBytes: 0, FileName: "licence.xlsx"),
        [],
        ReportMode.Convert,
        PageCount: 0,
        FormulaReport.None,
        Timings.Zero);
}
