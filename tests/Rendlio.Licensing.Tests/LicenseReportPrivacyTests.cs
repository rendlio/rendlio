using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §11's promise, measured on a whole report instead of on one message: nothing that
/// identifies the licensee reaches a compatibility report, whichever outcome §5 reached.
/// </summary>
/// <remarks>
/// <para>
/// §11 makes "the compat report never contains the licensee identity" a contractual promise, and
/// §12 closes its report integration with "no other licence data appears in the report". What that
/// asks for is a negative over the finished document, and nothing in the repository states it as
/// one. The pieces that exist state it obliquely and each covers a different slice:
/// <c>LicenseWarningsTests</c> pins §14's message table verbatim, and <c>LicenseResolverTests</c>
/// pins the arguments each rule hands it. Neither can see a route that does not go through a
/// template already in that table — a new code, a <c>ReportBuilder.Add</c> feature entry,
/// a second warning appended beside an existing one — and
/// <see cref="LicenseOutcome.RecordInto"/>'s own remarks name that last class of change as the one
/// it declines to make. So this class reads what a customer reads,
/// <see cref="CompatibilityReportSerializer.ToJson"/>'s canonical text, and looks in it for the
/// claims.
/// </para>
/// <para>
/// <strong>What is hunted is the outcome's own claim set, not a hand-kept list</strong>, so a
/// vector whose licensee is re-minted changes what is looked for with it. Every row that has a
/// claim set first asserts that §10's <c>license info</c> block — the one place those values are
/// meant to appear — really prints them. That is what makes "absent from the report" a measurement
/// rather than a tautology about strings that were never in play.
/// </para>
/// <para>
/// <strong>The envelope carries no <c>options</c>.</strong> That block belongs to whoever runs the
/// conversion, and FS-15 §12 admits exactly one licence-derived key into it —
/// <see cref="LicenseModes.For"/>'s value, which is asserted here against the same strings. What
/// this class owns is everything <see cref="LicenseOutcome.RecordInto"/> contributes.
/// </para>
/// <para>
/// A refused explicit licence is the one shape whose report carries a path, because §14's W9002
/// renders <c>source: {path}</c> — and a path the operator typed is not a claim the licence made.
/// It is also the one shape no real report holds: §5 step 9 and §12 make an invalid explicit
/// licence exit 3 with no conversion attempted, so there is no run to carry it.
/// </para>
/// </remarks>
public sealed class LicenseReportPrivacyTests
{
    /// <summary>The version §10's block is rendered against — <c>LicenseInfoBlockTests</c>' own.</summary>
    private const string Version = "1.4.0";

    /// <summary>The <c>sub</c> claim of the minted licence: a licensee no other test names.</summary>
    private const string Licensee = "Northwind Confidential Holdings AG";

    /// <summary>Its <c>lic</c> claim.</summary>
    private const string LicenceId = "b7c8d9e0-1f2a-4b3c-8d4e-5f6071829304";

    /// <summary>Its <c>email</c> claim — §2's one claim that is never validated, and never printed.</summary>
    private const string Email = "billing@northwind-confidential.example";

    /// <summary>Its one <c>affiliates</c> entry, which §2 admits for <c>enterprise</c> alone.</summary>
    private const string Affiliate = "Northwind Confidential Nord AG";

    /// <summary>The release date the committed vectors state their outcomes against.</summary>
    private static DateOnly ReleaseDate => LicenseVectors.ReleaseDate;

    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void No_vectors_report_carries_anything_that_identifies_its_licensee(string fixture)
    {
        LicenseOutcome outcome = Resolve(fixture);

        // §5 step 9 builds Invalid with no claims at all and every other shape with the set it
        // validated, so this equivalence is what says the branch below took the right side rather
        // than a side that happened to be empty.
        Assert.Equal(outcome.Kind == LicenseOutcomeKind.Invalid, outcome.Claims is null);

        string report = CompatibilityReportSerializer.ToJson(Build(outcome));

        if (outcome.Claims is not { } claims)
        {
            // Nothing this vector could leak, and a row that ended here silently would measure
            // nothing at all. What it can still say is that a report really was built and that
            // §14's refusal really is in it.
            Assert.Contains(LicenseWarnings.ExplicitLicenceInvalid, report, StringComparison.Ordinal);
            return;
        }

        string block = Block(outcome);

        Assert.All(Printed(claims), value =>
        {
            Assert.NotEmpty(value);
            Assert.Contains(value, block, StringComparison.Ordinal);
        });

        Assert.All(
            Hidden(claims),
            value => Assert.DoesNotContain(value, report, StringComparison.Ordinal));

        // §12's one licence-derived key. Two runs on two licences of one tier produce the same
        // string, which is the property being asserted rather than a happy accident.
        Assert.All(
            Hidden(claims),
            value => Assert.DoesNotContain(value, LicenseModes.For(outcome), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_licence_carrying_every_identity_claim_puts_none_of_them_in_a_report(bool outOfMaintenance)
    {
        // The committed vectors between them carry a licensee, a licence id and affiliates, but
        // none carries an `email`: §2 admits the claim, §5 step 7 never validates it and §10 never
        // prints it, so it is the one identity claim no other row here can speak for. Both halves
        // of §7's window are run because a report that holds no warning at all is a weak place to
        // assert an absence from — the out-of-maintenance row's report carries W9006.
        using var root = new TempDirectory();
        string path = root.Write(LicenseProbe.FileName, LicenseMinter.Mint(Payload(outOfMaintenance)));

        LicenseOutcome outcome = LicenseResolver.Resolve(
            new LicenseProbe(path, null, null, null),
            ReleaseDate,
            LicenseClocks.Forbidden,
            TestKeys.Trusted);

        Assert.NotNull(outcome.Claims);
        Assert.Equal(Email, outcome.Claims.Email);

        string block = Block(outcome);
        Assert.All(
            Printed(outcome.Claims),
            value => Assert.Contains(value, block, StringComparison.Ordinal));

        CompatibilityReport built = Build(outcome);
        string[] expected = outOfMaintenance ? [LicenseWarnings.MaintenanceExpired] : [];
        Assert.Equal(expected, built.Warnings.Select(static warning => warning.Code));

        string report = CompatibilityReportSerializer.ToJson(built);
        Assert.All(
            Hidden(outcome.Claims),
            value => Assert.DoesNotContain(value, report, StringComparison.Ordinal));

        Assert.Equal(
            outOfMaintenance ? LicenseModes.Evaluation : LicenseModes.Licensed(LicenseTier.Enterprise),
            LicenseModes.For(outcome));
    }

    /// <summary>
    /// The identity claims §10's block prints: the licensee, the licence id and each affiliate.
    /// </summary>
    /// <param name="claims">The validated claim set.</param>
    /// <returns>The values, in §10's own order.</returns>
    private static string[] Printed(LicenseClaims claims) =>
    [
        claims.Subject,
        claims.Id.ToString("D", CultureInfo.InvariantCulture),
        .. claims.Affiliates,
    ];

    /// <summary>
    /// Everything FS-15 §11 keeps out of a report: what §10 prints, plus the <c>email</c> claim,
    /// which §10 does not print and §11 covers all the same.
    /// </summary>
    /// <param name="claims">The validated claim set.</param>
    /// <returns>The values to look for.</returns>
    private static string[] Hidden(LicenseClaims claims)
    {
        List<string> values = [.. Printed(claims)];
        if (claims.Email is { } email)
        {
            values.Add(email);
        }

        return [.. values];
    }

    /// <summary>An enterprise licence carrying every identity claim §2 admits.</summary>
    /// <param name="outOfMaintenance">Whether §7's window closes before this build's release date.</param>
    /// <returns>The claims, as compact JSON.</returns>
    private static string Payload(bool outOfMaintenance) =>
        $$"""{"lic":"{{LicenceId}}","sub":"{{Licensee}}","tier":"enterprise","maintenance_until":"{{(outOfMaintenance ? "2026-01-01" : "2027-05-01")}}","iat":1746057600,"aud":"sheets","affiliates":["{{Affiliate}}"],"email":"{{Email}}"}""";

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

    /// <summary>The report an outcome's own warnings make, and nothing else.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The built report.</returns>
    private static CompatibilityReport Build(LicenseOutcome outcome)
    {
        var report = new ReportBuilder(LicenseWarnings.Messages);

        outcome.RecordInto(report);

        return report.Build(Envelope());
    }

    /// <summary>§10's block for an outcome, as one string.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The block.</returns>
    private static string Block(LicenseOutcome outcome) =>
        string.Join('\n', LicenseInfoBlock.Lines(outcome, Version, Iso(ReleaseDate)));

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

    /// <summary>A date as FS-15 writes one.</summary>
    /// <param name="date">The date.</param>
    /// <returns>The ISO calendar date.</returns>
    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
