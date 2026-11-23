using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// Determinism is a product feature (FS-00 §3 R4) and the harness holds itself to it even though the
/// <c>RENDLIO001</c>–<c>005</c> analyzers do not reach this tree: two runs over one corpus write
/// identical bytes, and neither the entry order nor any count in a diagnostic reads the current
/// culture.
/// </summary>
/// <remarks>
/// This project sets <c>InvariantGlobalization=false</c> so the cultures below are real ones. Under
/// the repo-wide default both would collapse to the invariant culture and the assertions would pass
/// over nothing — the same reason <c>tools/test-gate.Tests</c> opts out.
/// </remarks>
public sealed class DeterminismTests
{
    private static readonly byte[] Workbook = Encoding.UTF8.GetBytes("synthetic workbook bytes");

    [Fact]
    public void Two_runs_over_one_corpus_write_identical_bytes()
    {
        using TestCorpus corpus = BrokenCorpus();

        ToolRun first = corpus.Validate();
        ToolRun second = corpus.Validate();

        second.ExitCode.ShouldBe(first.ExitCode);
        second.Stdout.ShouldBe(first.Stdout);
        second.Stderr.ShouldBe(first.Stderr);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_output_is_the_same_under_any_culture(string culture)
    {
        // tr-TR is the one that matters: it maps `i` to `İ`, so any comparison or casing that is not
        // ordinal diverges there and nowhere else. de-DE swaps the decimal separator, which is what
        // a count formatted without an invariant culture would show.
        using TestCorpus corpus = BrokenCorpus();

        ToolRun invariant = WithCulture(CultureInfo.InvariantCulture, corpus.Validate);
        ToolRun localised = WithCulture(CultureInfo.GetCultureInfo(culture), corpus.Validate);

        localised.ExitCode.ShouldBe(invariant.ExitCode);
        localised.Stdout.ShouldBe(invariant.Stdout);
        localised.Stderr.ShouldBe(invariant.Stderr);
    }

    [Fact]
    public void Entries_are_reported_in_ordinal_order_within_a_tier_and_public_tier_first()
    {
        // Directory enumeration order is unspecified, and the two operating systems this repo gates
        // on do not agree on it. A diagnostic list that reordered between runs would make every CI
        // log undiffable.
        using var corpus = new TestCorpus();
        foreach (string id in new[] { "PUB-0003", "PUB-0001", "PUB-0002" })
        {
            corpus.Write(CorpusScanner.PublicTierDirectory, id, sidecar: null, Workbook);
        }

        corpus.Write(CorpusScanner.ConfidentialTierDirectory, "CNF-0001", sidecar: null, Workbook);

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.StderrLines.Select(EntryOf).ShouldBe(
            ["public/PUB-0001", "public/PUB-0002", "public/PUB-0003", "confidential/CNF-0001"],
            ignoreOrder: false);
    }

    [Fact]
    public void A_count_in_a_verdict_is_formatted_invariantly()
    {
        HarnessDiagnostic diagnostic = Hrn.Coverage("F-CHT-bar-clustered", 1234);

        diagnostic.Line.ShouldContain("tagged in 1234 corpus files");
        diagnostic.Line.ShouldNotContain("1,234");
        diagnostic.Line.ShouldNotContain("1.234");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void An_intake_run_is_the_same_under_any_culture(string culture)
    {
        // `validate` was the only verb when the theory above was written. Each of the three surfaces
        // FS-13 §1.5 and §1.7 added formats counts of its own into a verdict and into an artefact
        // another gate consumes, so each needs its own answer to the same question rather than
        // inheriting one.
        using TestCorpus corpus = BrokenCorpus();

        SameUnder(culture, () => corpus.Intake("--report", corpus.ReportPath), corpus);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void A_coverage_run_is_the_same_under_any_culture(string culture)
    {
        using TestCorpus corpus = BrokenCorpus();

        SameUnder(culture, () => corpus.Coverage("--report", corpus.ReportPath), corpus);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void A_staging_sweep_is_the_same_under_any_culture(string culture)
    {
        // The sweep is the one that reads a file's name back out of the filesystem and compares it,
        // so tr-TR is not a formality here — and the tree below is built so that it bites. The
        // staged `Invoice-I.xlsx` and the heading `## invoice-i.xlsx` differ only in the case of two
        // `i`s, which is the one letter the Turkish rules move: under an ordinal match the two never
        // meet, under a case-insensitive linguistic one they meet everywhere except tr-TR. So a
        // comparison that stopped being ordinal would make this staging tree admit a file here and
        // refuse it on a Turkish runner, and that is what the two arms below would show.
        using var corpus = new TestCorpus();
        corpus.Stage("quarterly-invoice-fr.xlsx", HostileFileFactory.BuildBenign());
        corpus.Stage("Invoice-I.xlsx", Workbook);
        corpus.StageNotes(
            "## quarterly-invoice-fr.xlsx\norigin: the operator's own copy\npermissionRef:"
                + " legal/permissions/README.md\npublishable: yes\nlocale: fr-FR\n"
                + "\n## invoice-i.xlsx\norigin: the operator's own copy\npermissionRef:"
                + " legal/permissions/README.md\npublishable: yes\nlocale: en-GB\n");

        SameUnder(culture, () => corpus.Sweep("--report", corpus.ReportPath), corpus);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void A_competitors_run_is_the_same_under_any_culture(string culture)
    {
        // The sixth verb surface, answering for itself like the four above. What it answers over the
        // committed tree is FS-13 §6.4's refusal — `tools/competitors.lock.json` pins nothing while
        // OPEN-6 is open — and that refusal names a file, a competitor and an FS row, so it is the
        // output every machine has. Over a corpus it would also write a score.json; that half is
        // `CompetitorVerbTests.A_competitor_leg_is_the_same_under_any_culture`, which needs a
        // synthetic tree and a fake adapter and so cannot be driven from here.
        ToolRun invariant = WithCulture(CultureInfo.InvariantCulture, Competitors);
        ToolRun localised = WithCulture(CultureInfo.GetCultureInfo(culture), Competitors);

        localised.ExitCode.ShouldBe(invariant.ExitCode);
        localised.Stdout.ShouldBe(invariant.Stdout);
        localised.Stderr.ShouldBe(invariant.Stderr);
    }

    /// <summary>The committed tree's <c>harness competitors</c>, which has no corpus to be given.</summary>
    private static ToolRun Competitors() =>
        TestCorpus.Run("competitors", "--repo-root", TestCorpus.RepoRoot);

    /// <summary>
    /// Runs one invocation twice — invariant, then localised — and requires every byte of both
    /// channels, the exit code and the written artefact to agree.
    /// </summary>
    private static void SameUnder(string culture, Func<ToolRun> invocation, TestCorpus corpus)
    {
        ToolRun invariant = WithCulture(CultureInfo.InvariantCulture, invocation);
        string invariantReport = corpus.Report();

        ToolRun localised = WithCulture(CultureInfo.GetCultureInfo(culture), invocation);

        localised.ExitCode.ShouldBe(invariant.ExitCode);
        localised.Stdout.ShouldBe(invariant.Stdout);
        localised.Stderr.ShouldBe(invariant.Stderr);

        // The artefact as well as the console: FS-13 §7 makes the report another gate's input, and a
        // gate that read a different document on a German runner would be a gate nobody could diff.
        corpus.Report().ShouldBe(invariantReport);
    }

    private static TestCorpus BrokenCorpus()
    {
        var corpus = new TestCorpus();
        corpus.WriteValidPublicEntry("PUB-0001");
        corpus.Write(CorpusScanner.PublicTierDirectory, "PUB-0002", sidecar: null, Workbook);
        corpus.Write(
            CorpusScanner.PublicTierDirectory,
            "PUB-0003",
            TestCorpus.ValidSidecar("PUB-0003", "not-a-hash"),
            Workbook);

        return corpus;
    }

    private static ToolRun WithCulture(CultureInfo culture, Func<ToolRun> run)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo previousUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            return run();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }

    /// <summary>The <c>&lt;tier&gt;/&lt;id&gt;</c> an HRN005 line names.</summary>
    private static string EntryOf(string line)
    {
        const string Marker = "invalid for ";
        int at = line.IndexOf(Marker, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(-1, line);

        string rest = line[(at + Marker.Length)..];
        return rest[..rest.IndexOf(':', StringComparison.Ordinal)];
    }
}
