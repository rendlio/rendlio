namespace Rendlio.Harness;

/// <summary>
/// The rubric-signature gate of M1-WORK-PLAN §1.2, and the version parse FS-13 §3.1's
/// <c>RubricVersion</c> is read with.
/// </summary>
/// <remarks>
/// Producing or circulating a corpus scoring result before RUBRIC §12 is signed is forbidden.
/// Everything below is about making that mechanical rather than remembered — a rule of this shape
/// is broken by the run nobody recalled it applied to.
///
/// <para>§12 was signed on 2026-11-27 (RE-1144) and not one row here changed, which is the property
/// they were written for: every arm passes its own <c>signedDate</c>, so the suite states what the
/// gate does in BOTH states rather than what the repository happens to be in. The committed value is
/// <c>ConfigTests</c>' subject, and what a verb does with it is <c>ScoreVerbTests</c>'.</para>
/// </remarks>
public sealed class RubricSignatureGateTests
{
    private static readonly DateOnly Signed = new(2026, 9, 1);

    private static string Root => HarnessFixturePaths.Root;

    [Fact]
    public void The_committed_rubric_states_its_version_in_its_header()
    {
        RubricDocument.Result read = RubricDocument.Version(Root);

        read.Failure.ShouldBeNull();
        string version = read.Version.ShouldNotBeNull();
        version.ShouldBe("1.0.0", "docs/RUBRIC.md's header today; the parse, not a constant");

        // The document states its version twice — the header and the closing line — and a score.json
        // records one of them. Two copies with nothing comparing them is one copy too many.
        File.ReadAllText(HarnessFixturePaths.Rubric)
            .ShouldContain("Rubric version: **" + version + "**");
    }

    [Fact]
    public void A_document_with_no_version_line_is_a_failure_and_never_a_guess()
    {
        RubricDocument.Result read = RubricDocument.Read("# Rubric\n\nNo header here.\n");

        read.Version.ShouldBeNull();
        read.Failure.ShouldNotBeNull().ShouldContain("**Version:**");
    }

    [Fact]
    public void A_version_that_is_not_a_dotted_run_of_digits_is_refused()
    {
        RubricDocument.Result read = RubricDocument.Read("**Version:** draft-2 · **Status:** x\n");

        read.Version.ShouldBeNull();
        read.Failure.ShouldNotBeNull().ShouldContain("draft-2");

        RubricDocument.IsVersion("1.0.0").ShouldBeTrue();
        RubricDocument.IsVersion("1.0").ShouldBeTrue();
        RubricDocument.IsVersion("1").ShouldBeFalse("a bare integer is not a rubric version");
        RubricDocument.IsVersion("1.0.").ShouldBeFalse();
        RubricDocument.IsVersion("v1.0.0").ShouldBeFalse();
        RubricDocument.IsVersion(null).ShouldBeFalse();
    }

    [Fact]
    public void A_header_with_no_separator_still_yields_its_version()
    {
        RubricDocument.Read("**Version:** 2.1.0\n").Version.ShouldBe("2.1.0");
    }

    [Fact]
    public void A_prepared_pair_under_the_fixture_tree_may_be_scored_even_with_no_signature()
    {
        // The exemption FS-13 §Fixtures earns: a HARNESS pair is two committed PDFs with no corpus
        // file and no Excel oracle behind it, so scoring one produces no fidelity result about
        // anything. This is the arm every self-test in this suite takes.
        RubricSignatureGate.Result gate = Check(null, Fixture(HarnessPairs.IdenticalPair));

        gate.Refusal.ShouldBeNull();
        ScoringAuthority authority = gate.Authority.ShouldNotBeNull();
        authority.FixtureOnly.ShouldBeTrue();
        authority.RubricVersion.ShouldBe(Version);
    }

    [Fact]
    public void A_corpus_document_is_refused_while_the_rubric_is_unsigned()
    {
        RubricSignatureGate.Result gate = Check(null, "/corpus/public/PUB-0001");

        gate.Authority.ShouldBeNull("there must be no value a corpus score could be composed with");

        string refusal = gate.Refusal.ShouldNotBeNull();
        refusal.ShouldContain("RUBRIC §12");
        refusal.ShouldContain("rubric.signedDate");

        // The refusal names what it refused: an operator reading a nightly log has to know which
        // files were held back, not only that some were.
        refusal.ShouldContain("PUB-0001");
    }

    [Fact]
    public void A_corpus_document_is_allowed_once_the_signature_date_is_recorded()
    {
        RubricSignatureGate.Result gate = Check(Signed, "/corpus/public/PUB-0001");

        gate.Refusal.ShouldBeNull();
        ScoringAuthority authority = gate.Authority.ShouldNotBeNull();
        authority.FixtureOnly.ShouldBeFalse();
        authority.RubricVersion.ShouldBe(Version);
    }

    [Fact]
    public void One_corpus_document_among_fixtures_takes_the_corpus_rule()
    {
        // The exemption is a property of the whole input list, not of each entry: a run that scored
        // nine fixtures and one corpus file has produced a corpus scoring result.
        RubricSignatureGate.Result gate = Check(
            null,
            Fixture(HarnessPairs.IdenticalPair),
            Fixture(HarnessPairs.NumberTypo),
            "/corpus/public/PUB-0002");

        gate.Authority.ShouldBeNull();
        gate.Refusal.ShouldNotBeNull().ShouldContain("PUB-0002");
    }

    [Fact]
    public void An_attestation_for_another_version_is_refused_even_over_fixtures()
    {
        // The signature says WHETHER a corpus may be scored; the version says WHICH document the
        // verdict is computed under. A fixture verdict under a rubric that has moved is as wrong as
        // a corpus one, so this arm has no exemption.
        RubricSignatureGate.Result gate = RubricSignatureGate.Check(
            Root,
            attestedVersion: "1.0.0",
            Signed,
            documentVersion: "1.1.0",
            [Fixture(HarnessPairs.IdenticalPair)]);

        gate.Authority.ShouldBeNull();
        string refusal = gate.Refusal.ShouldNotBeNull();
        refusal.ShouldContain("1.0.0");
        refusal.ShouldContain("1.1.0");
        refusal.ShouldContain("docs/RUBRIC.md");
    }

    [Fact]
    public void A_run_that_names_no_document_is_refused_rather_than_exempt()
    {
        // An empty list satisfies "every input is a fixture" vacuously, which would hand a caller
        // who computed its work list wrongly the very authority the gate exists to withhold.
        RubricSignatureGate.Result gate = Check(null);

        gate.Authority.ShouldBeNull();
        gate.Refusal.ShouldNotBeNull().ShouldContain("nothing to score");
    }

    [Fact]
    public void The_exemption_is_rooted_at_the_repo_and_stops_at_a_path_segment()
    {
        string tree = Path.Combine(Root, "spec", "fixtures", "HARNESS");

        RubricSignatureGate.IsFixtureInput(Root, Path.Combine(tree, "harness-identical-pair", "oracle.pdf"))
            .ShouldBeTrue();

        // A sibling whose name merely starts the same way is not inside it. Without the separator
        // the prefix test is a string comparison that does not know where a segment ends.
        RubricSignatureGate.IsFixtureInput(Root, Path.Combine(Root, "spec", "fixtures", "HARNESSED", "x.pdf"))
            .ShouldBeFalse();

        // And a corpus mirror that happens to hold a directory of that name cannot buy the
        // exemption: the tree is resolved against the repo root the run itself resolved.
        RubricSignatureGate.IsFixtureInput(
            Root,
            Path.Combine(Path.GetTempPath(), "mirror", "spec", "fixtures", "HARNESS", "PUB-0001.pdf"))
            .ShouldBeFalse();

        // The two spellings of one file are one input.
        RubricSignatureGate.IsFixtureInput(
            Root,
            Path.Combine(tree, "harness-identical-pair", "..", "harness-number-typo", "oracle.pdf"))
            .ShouldBeTrue();
    }

    [Fact]
    public void The_gate_refuses_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(
            () => RubricSignatureGate.Check(null!, "1.0.0", null, "1.0.0", []));
        Should.Throw<ArgumentNullException>(
            () => RubricSignatureGate.Check(Root, null!, null, "1.0.0", []));
        Should.Throw<ArgumentNullException>(
            () => RubricSignatureGate.Check(Root, "1.0.0", null, null!, []));
        Should.Throw<ArgumentNullException>(
            () => RubricSignatureGate.Check(Root, "1.0.0", null, "1.0.0", null!));
        Should.Throw<ArgumentNullException>(() => RubricSignatureGate.IsFixtureInput(Root, null!));
        Should.Throw<ArgumentNullException>(() => RubricDocument.Version(null!));
        Should.Throw<ArgumentNullException>(() => RubricDocument.Read(null!));
    }

    /// <summary>The version the committed rubric states — read, never restated.</summary>
    private static string Version { get; } = RubricDocument.Version(HarnessFixturePaths.Root).Version!;

    /// <summary>The gate over an attestation that agrees with the document.</summary>
    /// <param name="signedDate">The attested signature date, or null.</param>
    /// <param name="inputs">The documents the run would read.</param>
    /// <returns>The outcome.</returns>
    private static RubricSignatureGate.Result Check(DateOnly? signedDate, params string[] inputs) =>
        RubricSignatureGate.Check(Root, Version, signedDate, Version, inputs);

    /// <summary>One committed pair's oracle, as an absolute path.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The path.</returns>
    private static string Fixture(string fixtureId) =>
        HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName);
}
