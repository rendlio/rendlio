using System.Globalization;
using System.Text;
using Rendlio.Report;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §10's <c>license info</c> block — the labels, the alignment, and every variant §10 names.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Here and not in <c>Rendlio.Cli.Tests</c>, and it is not a preference.</strong> Four of
/// §10's five variants turn on a licence that verified — the licensee, the affiliates, the trial
/// line, <c>Product: suite</c> — and §3 rule 5 puts the <c>test-0000</c> key behind a hook "visible
/// only to <c>Rendlio.Licensing.Tests</c>". No licence signed by a kid in
/// <see cref="TrustedKeys"/> exists (§4: none has ever been minted), so this assembly is the only
/// one in the repository that can reach a <see cref="LicenseOutcomeKind.Licensed"/> outcome at all.
/// <c>Rendlio.Cli.Tests</c> asserts what the CLI does with a block; this asserts what the block
/// says.
/// </para>
/// <para>
/// <strong>What is pinned against §10 and what is not.</strong> The labels, their order and the
/// column every value starts in are §10's and are read out of the document itself, so a renamed or
/// re-ordered line cannot pass. The <em>values</em> in §10's printed block are illustrative and are
/// deliberately not a golden: its <c>Issued: 2026-05-01</c> does not match the <c>iat</c> of the §2
/// example payload it otherwise copies (1746057600 is 2025-05-01), and its <c>This build: 1.4.0</c>
/// is no build in this tree. Asserting those would be asserting a typo.
/// </para>
/// </remarks>
public sealed class LicenseInfoBlockTests
{
    /// <summary>The document §10 lives in.</summary>
    private const string Fs15 = "docs/FS/FS-15-licensing.md";

    /// <summary>The version the block is measured against — §10's own example.</summary>
    private const string Version = "1.4.0";

    /// <summary>
    /// The lines every block has: the heading, <c>Source:</c>, <c>This build:</c>, <c>Status:</c>.
    /// </summary>
    private const int BaseLines = 4;

    /// <summary>
    /// The lines a claim set adds: <c>Licensee:</c> through <c>Maintenance until:</c>, plus
    /// <c>Affiliates:</c>.
    /// </summary>
    private const int ClaimLines = 7;

    /// <summary>The column every value starts in, measured from §10's longest label.</summary>
    private static int ValueColumn { get; } = 2 + LicenseInfoBlock.MaintenanceUntilLabel.Length + 1;

    /// <summary>The release date the vectors' outcomes are stated against.</summary>
    private static DateOnly ReleaseDate => LicenseVectors.ReleaseDate;

    /// <summary>FS-15 §4 item 5: a probe that reads nothing.</summary>
    private static LicenseProbe Nothing { get; } = new(null, null, null, null);

    [Fact]
    public void The_labels_are_the_ones_fs15_section_10_prints()
    {
        // The FS text is the requirement, so the labels are read out of it rather than compared
        // against themselves. §10's block is the one fenced code block in that section.
        string[] printed = Section10Block();

        Assert.Equal(LicenseInfoBlock.Heading, printed[0]);

        string[] labels =
        [
            .. printed[1..]
                .Select(static line => line.Trim())
                .Select(static line => line[..(line.IndexOf(':', StringComparison.Ordinal) + 1)]),
        ];

        string[] implemented =
        [
            LicenseInfoBlock.SourceLabel,
            LicenseInfoBlock.LicenseeLabel,
            LicenseInfoBlock.TierLabel,
            LicenseInfoBlock.ProductLabel,
            LicenseInfoBlock.LicenceIdLabel,
            LicenseInfoBlock.IssuedLabel,
            LicenseInfoBlock.MaintenanceUntilLabel,
            LicenseInfoBlock.AffiliatesLabel,
            LicenseInfoBlock.ThisBuildLabel,
            LicenseInfoBlock.StatusLabel,
        ];

        Assert.Equal(implemented, labels);
    }

    [Fact]
    public void Every_value_starts_in_the_column_fs15_section_10_aligns_them_in()
    {
        // §10 pads to its own longest label, so the block reads as a table. Measured from the
        // document because that is where the alignment is specified — a hand-written 21 here would
        // be a second copy of it.
        foreach (string line in Section10Block()[1..])
        {
            int value = line.IndexOf(':', StringComparison.Ordinal) + 1;
            while (line[value] == ' ')
            {
                value++;
            }

            Assert.Equal(ValueColumn, value);
        }
    }

    [Fact]
    public void The_happy_path_block_is_section_10s_shape_line_for_line()
    {
        // LIC/valid-professional carries §2's example claims, so every claim-derived line below is
        // the specification's own value. The whole block, so a line added, dropped or re-ordered
        // fails here rather than in one of the variant assertions.
        Assert.Equal(
            [
                "Rendlio Sheets licence",
                "  Source:            "
                    + RepoPaths.LicenceInput(LicenseVectors.ValidProfessional)
                    + " (via --license)",
                "  Licensee:          ACME Industries AG",
                "  Tier:              professional",
                "  Product:           sheets",
                "  Licence id:        7c9e6679-7425-40de-944b-e07fc1f90ae7",
                "  Issued:            2025-05-01",
                "  Maintenance until: 2027-05-01",
                "  Affiliates:        (none)",
                "  This build:        1.4.0 released 2026-08-19 — covered (perpetual for this build)",
                "  Status:            VALID",
            ],
            Lines(LicenseVectors.ValidProfessional));
    }

    [Fact]
    public void A_run_with_no_licence_prints_section_10s_evaluation_status()
    {
        // §10's one stated variant, verbatim: "evaluation mode prints `Status: EVALUATION (no
        // licence found — output will be watermarked)`".
        string[] lines = Block(Nothing);

        Assert.Contains(
            "  Status:            EVALUATION (no licence found — output will be watermarked)",
            lines);
        Assert.Contains("  Source:            " + LicenseInfoBlock.NoSource, lines);

        // And none of the eight claim-derived rows, because there are no claims to derive them
        // from. FS-15 §17 OPEN-11's fallback; printing "(none)" eight times would be inventing
        // claims the licence never made.
        string block = string.Join('\n', lines);
        foreach (string absent in ClaimLabels)
        {
            Assert.DoesNotContain(absent, block, StringComparison.Ordinal);
        }

        // The W9001 line under the status is the whole of what the run owes (§14).
        Assert.EndsWith(
            "W9001  No licence found — evaluation watermark applied.",
            lines[^1],
            StringComparison.Ordinal);
    }

    [Fact]
    public void An_enterprise_licence_lists_each_affiliate_on_its_own_indented_line()
    {
        // §10: "enterprise lists each affiliate on its own indented line". Three of them, in
        // payload order, one of which is not ASCII — the block carries the claim verbatim and does
        // not fold it, because folding is the CLI writer's job and an exact value is what a report
        // beside it keeps.
        string[] lines = Lines(LicenseVectors.EnterpriseAffiliates);

        Assert.Contains("  Affiliates:        Litware Nord AG", lines);
        Assert.Contains("                     Litware Süd AG", lines);
        Assert.Contains("                     Litware Ost AG", lines);

        int first = Array.FindIndex(
            lines,
            static line => line.Contains(LicenseInfoBlock.AffiliatesLabel, StringComparison.Ordinal));

        string indent = new(' ', ValueColumn);
        Assert.StartsWith(indent, lines[first + 1], StringComparison.Ordinal);
        Assert.StartsWith(indent, lines[first + 2], StringComparison.Ordinal);
        Assert.Contains(LicenseInfoBlock.ThisBuildLabel, lines[first + 3], StringComparison.Ordinal);
    }

    [Fact]
    public void A_suite_scoped_licence_prints_product_suite()
    {
        // §10: "a suite-scoped licence prints `Product: suite` (the `Product:` line renders the
        // `aud` claim, §2)". The line renders the claim and is not derived from this engine's own
        // id, which is what a renderer that folded the two would have produced.
        Assert.Contains(
            "  Product:           " + ProductAudience.Suite,
            Lines(LicenseVectors.AudSuite));

        Assert.Contains(
            "  Product:           " + ProductAudience.Sheets,
            Lines(LicenseVectors.ValidProfessional));
    }

    [Fact]
    public void A_trial_prints_the_date_it_expires()
    {
        // §10: "trial prints `Trial expires: <iat+30d>`". LIC/trial-active is issued 2025-05-01, so
        // the line is 2025-05-31 — and the licence is still current at that instant (§5 step 8b),
        // which is why this block's status is VALID.
        string[] lines = Lines(LicenseVectors.TrialActive);

        Assert.Contains("  Trial expires:     2025-05-31", lines);
        Assert.Contains("  Tier:              " + LicenseTiers.Trial, lines);
        Assert.Contains("  Status:            " + LicenseInfoBlock.ValidStatus, lines);

        // The line sits between the other window it bounds and the affiliates, which is FS-15 §17
        // OPEN-11's fallback for a placement §10 does not state.
        int at = Array.FindIndex(
            lines,
            static line => line.Contains(LicenseInfoBlock.TrialExpiresLabel, StringComparison.Ordinal));

        Assert.Contains(LicenseInfoBlock.MaintenanceUntilLabel, lines[at - 1], StringComparison.Ordinal);
        Assert.Contains(LicenseInfoBlock.AffiliatesLabel, lines[at + 1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_licence_that_is_not_a_trial_prints_no_trial_line()
    {
        // The other half, and the one that would silently pass if the line were unconditional:
        // LicenseClaims.TrialExpiresAtUtc is computed for every tier, so iat+30d exists for a
        // professional licence too and means nothing there.
        Assert.DoesNotContain(
            LicenseInfoBlock.TrialExpiresLabel,
            string.Join('\n', Lines(LicenseVectors.ValidProfessional)),
            StringComparison.Ordinal);
    }

    [Fact]
    public void An_expired_trial_prints_the_expiry_beside_the_evaluation_status()
    {
        string[] lines = Lines(LicenseVectors.TrialExpired);

        Assert.Contains("  Trial expires:     2024-05-31", lines);
        Assert.Contains(
            "  Status:            EVALUATION (trial expired — output will be watermarked)",
            lines);
        Assert.EndsWith(
            "W9005  Trial licence expired on 2024-05-31 — evaluation watermark applied",
            lines[^1],
            StringComparison.Ordinal);
    }

    [Fact]
    public void An_out_of_maintenance_licence_prints_the_w9006_explanation()
    {
        // §10's fifth variant, and the one it states least: "out-of-maintenance prints the W9006
        // explanation". The explanation is §14's own message, printed under the status — FS-15 §17
        // OPEN-11's fallback, generalised to every warning an outcome carries.
        string[] lines = Lines(LicenseVectors.ExpiredMaintenance);

        Assert.EndsWith(
            "W9006  Maintenance expired: build released 2026-08-19, maintenance until 2026-01-01 "
            + "— evaluation watermark applied",
            lines[^1],
            StringComparison.Ordinal);

        Assert.Contains(
            "  This build:        1.4.0 released 2026-08-19 — not covered "
            + "(maintenance ended 2026-01-01)",
            lines);

        Assert.Contains(
            "  Status:            EVALUATION (maintenance expired — output will be watermarked)",
            lines);

        // Its claims still print: the licence verified, and who it belongs to is what a reader
        // renewing maintenance needs (LicenseOutcome.Claims' own remarks).
        Assert.Contains("  Licensee:          Fabrikam Systems SA", lines);
    }

    [Fact]
    public void A_community_licence_prints_the_w9007_self_certification_note()
    {
        // The one Licensed outcome that carries a warning at all (§5 step 9), and so the only tier
        // whose block says something beyond its own name. Minted here because §15 names no
        // community vector: §8 grants the tier by web form or by the M4 embedded resource, so there
        // is no committed file to read.
        string[] lines = Block(new LicenseProbe(null, Community(), null, null));

        Assert.Contains("  Tier:              " + LicenseTiers.Community, lines);
        Assert.Contains("  Status:            " + LicenseInfoBlock.ValidStatus, lines);
        Assert.EndsWith(
            "W9007  Community licence in use — self-certified eligibility "
            + "applies",
            lines[^1],
            StringComparison.Ordinal);
    }

    [Fact]
    public void Each_discovery_source_says_how_the_licence_was_found()
    {
        // §10 shows one of FS-15 §4's five and the other four are OPEN-11's. The suffix names the
        // step in the vocabulary the reader would use to change it, and the environment row splits
        // because §4 item 2's value is either a path or the licence itself.
        string licence = File.ReadAllText(
            RepoPaths.LicenceInput(LicenseVectors.ValidProfessional)).Trim();

        using var directory = new TempDirectory();
        string path = directory.WriteLicenceFile(licence);

        Assert.Contains(
            "  Source:            " + LicenseProbe.EnvironmentVariable
                + " (the licence itself, not a path)",
            Block(new LicenseProbe(null, licence, null, null)));

        Assert.Contains(
            "  Source:            " + path + " (via " + LicenseProbe.EnvironmentVariable + ")",
            Block(new LicenseProbe(null, path, null, null)));

        Assert.Contains(
            "  Source:            " + path + " (current directory)",
            Block(new LicenseProbe(null, null, directory.Path, null)));

        // Item 4's probe reads <home>/.rendlio/, so the home directory is the parent of the one the
        // file is in.
        using var home = new TempDirectory();
        string inProfile = Directory.CreateDirectory(
            Path.Combine(home.Path, LicenseProbe.HomeDirectoryName)).FullName;
        File.WriteAllBytes(
            Path.Combine(inProfile, LicenseProbe.FileName),
            Encoding.ASCII.GetBytes(licence + "\n"));

        Assert.Contains(
            "  Source:            " + Path.Combine(inProfile, LicenseProbe.FileName)
                + " (user profile)",
            Block(new LicenseProbe(null, null, null, home.Path)));
    }

    [Fact]
    public void An_explicit_licence_that_failed_verification_prints_its_section_5_reason()
    {
        // §10 shows no INVALID block at all — the command it specifies is informational and the
        // block it prints is a valid licence's. FS-15 §17 OPEN-11's fallback: the status carries §5
        // step 9's own token, which every refusal has (unlike the evaluation reasons, which §14
        // gives no {reason} hole and §10 fills with prose).
        string[] lines = Lines(LicenseVectors.BadSignature);

        Assert.Contains(
            "  Status:            " + LicenseInfoBlock.InvalidStatus + " (bad-signature)",
            lines);

        Assert.EndsWith(
            "W9002  Licence file invalid (bad-signature) — source: "
            + RepoPaths.LicenceInput(LicenseVectors.BadSignature),
            lines[^1],
            StringComparison.Ordinal);

        // No claims: unverified claims are attacker-controlled text and this engine does not quote
        // them (LicenseSignatureResult's own argument).
        Assert.DoesNotContain(
            LicenseInfoBlock.LicenseeLabel,
            string.Join('\n', lines),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_claim_failure_names_the_claim_in_the_status_and_in_w9004()
    {
        string[] lines = Lines(LicenseVectors.AudUnknown);

        Assert.Contains(
            "  Status:            " + LicenseInfoBlock.InvalidStatus
                + " (bad-claims:" + LicenseClaimsReader.Audience + ")",
            lines);

        Assert.EndsWith(
            "W9004  Licence claims invalid (" + LicenseClaimsReader.Audience + ")",
            lines[^1],
            StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LicenseVectors.Fixtures), MemberType = typeof(LicenseVectors))]
    public void Every_vector_renders_a_block_that_names_its_source_and_its_verdict(string fixture)
    {
        // The population sweep behind the cases above: whatever a vector resolves to, the block has
        // a heading, a Source: line naming the file, exactly one This build: line, exactly one
        // Status: line, and no line this file cannot account for. A renderer that threw — or
        // quietly dropped the tail — on some shape of outcome no case above happens to reach is
        // what this catches, and a record's own ToString found exactly that class of defect in this
        // module once already (LicenseOutcome.ReasonToken).
        string[] lines = Lines(fixture);
        string block = string.Join('\n', lines);

        Assert.Equal(LicenseInfoBlock.Heading, lines[0]);
        Assert.Contains(RepoPaths.LicenceInput(fixture), lines[1], StringComparison.Ordinal);
        Assert.Equal(1, Count(lines, LicenseInfoBlock.ThisBuildLabel));
        Assert.Equal(1, Count(lines, LicenseInfoBlock.StatusLabel));

        LicenseOutcome outcome = Resolve(fixture);
        bool refused = LicenseVectors.Of(fixture).Outcome == LicenseOutcomeKind.Invalid;

        Assert.Equal(refused, outcome.Claims is null);
        Assert.Equal(BaseLines + (refused ? 0 : ClaimLines) + Extras(fixture), lines.Length);

        // And each claim row appears exactly when its claim does: only a refusal loses the set (§5
        // step 9 keeps it through both of step 8's time rules), and `Trial expires:` is the one row
        // inside the set that is a tier's rather than every licence's.
        foreach (string label in ClaimLabels)
        {
            bool trialOnly = string.Equals(
                label,
                LicenseInfoBlock.TrialExpiresLabel,
                StringComparison.Ordinal);

            Assert.Equal(
                outcome.Claims is { } claims && (!trialOnly || claims.Tier == LicenseTier.Trial),
                block.Contains(label, StringComparison.Ordinal));
        }
    }

    /// <summary>The eight rows a claim set contributes, <c>Trial expires:</c> included.</summary>
    private static string[] ClaimLabels { get; } =
    [
        LicenseInfoBlock.LicenseeLabel,
        LicenseInfoBlock.TierLabel,
        LicenseInfoBlock.ProductLabel,
        LicenseInfoBlock.LicenceIdLabel,
        LicenseInfoBlock.IssuedLabel,
        LicenseInfoBlock.MaintenanceUntilLabel,
        LicenseInfoBlock.TrialExpiresLabel,
        LicenseInfoBlock.AffiliatesLabel,
    ];

    /// <summary>How many lines carry a label.</summary>
    /// <param name="lines">The block.</param>
    /// <param name="label">The label.</param>
    /// <returns>The count.</returns>
    private static int Count(string[] lines, string label) =>
        lines.Count(line => line.Contains(label, StringComparison.Ordinal));

    /// <summary>
    /// The lines a vector's block has beyond the four every block has and the seven a claim set
    /// adds: its §14 warnings, its trial line, and its affiliates after the first.
    /// </summary>
    /// <param name="fixture">The vector.</param>
    /// <returns>The count.</returns>
    private static int Extras(string fixture)
    {
        LicenseOutcome outcome = Resolve(fixture);

        return outcome.Diagnostics.Count
            + (outcome.Claims?.Tier == LicenseTier.Trial ? 1 : 0)
            + Math.Max(0, (outcome.Claims?.Affiliates.Count ?? 0) - 1);
    }

    /// <summary>FS-15 §10's own block, as the document prints it.</summary>
    /// <returns>The lines inside the section's fenced code block.</returns>
    private static string[] Section10Block()
    {
        string[] all = File.ReadAllLines(Path.Combine(RepoPaths.Root, Fs15), Encoding.UTF8);

        int heading = Array.FindIndex(
            all,
            static line => line.StartsWith("## 10.", StringComparison.Ordinal));
        Assert.True(heading >= 0, $"No '## 10.' heading in {Fs15}.");

        int open = Array.FindIndex(all, heading, Fence);
        Assert.True(open > heading, $"{Fs15} §10 has no fenced block.");

        int close = Array.FindIndex(all, open + 1, Fence);
        Assert.True(close > open + 1, $"{Fs15} §10's fenced block is not closed.");

        return all[(open + 1)..close];
    }

    /// <summary>A bare markdown fence.</summary>
    private static bool Fence(string line) => string.Equals(line, "```", StringComparison.Ordinal);

    /// <summary>The block for a committed vector, resolved as an explicit source.</summary>
    /// <param name="fixture">The vector's fixture id.</param>
    /// <returns>The lines.</returns>
    private static string[] Lines(string fixture) =>
        [.. LicenseInfoBlock.Lines(Resolve(fixture), Version, Iso(ReleaseDate))];

    /// <summary>The block for whatever FS-15 §5 makes of one probe, with the test key trusted.</summary>
    /// <param name="probe">The §4 inputs.</param>
    /// <returns>The lines.</returns>
    private static string[] Block(LicenseProbe probe) => [.. LicenseInfoBlock.Lines(
        LicenseResolver.Resolve(probe, ReleaseDate, LicenseClocks.Forbidden, TestKeys.Trusted),
        Version,
        Iso(ReleaseDate))];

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

    /// <summary>A community licence, minted here.</summary>
    /// <returns>The compact JWS.</returns>
    private static string Community() => LicenseMinter.Mint(
        """{"lic":"c0111111-2222-4333-8444-555566667777","sub":"Coho Vineyard","tier":"community","maintenance_until":"2027-05-01","iat":1746057600,"aud":"sheets"}""");

    /// <summary>A date as FS-15 writes one.</summary>
    /// <param name="date">The date.</param>
    /// <returns>The ISO calendar date.</returns>
    private static string Iso(DateOnly date) =>
        date.ToString(RendlioBuild.ReleaseDateFormat, CultureInfo.InvariantCulture);
}
