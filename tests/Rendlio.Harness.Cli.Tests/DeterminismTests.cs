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
