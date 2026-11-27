using System.Globalization;
using Rendlio.Tools.TestGate;

namespace TestGate.Tests;

/// <summary>
/// The verdict must be a property of the run being read, not of the machine reading it.
/// </summary>
/// <remarks>
/// <para>This gate is merge-blocking, it runs on CI and on developer machines, and the artifact it
/// decides against — <c>spec/test-assemblies.json</c> — is committed and diffed. A verdict that
/// moved with <see cref="CultureInfo.CurrentCulture"/> would therefore fail in the worst possible
/// shape: the same commit answering differently on CI and on the machine of whoever is checking
/// CI, over a file whose diff shows nothing.</para>
/// <para>The row order is the sharp edge, and it is not hypothetical. The manifest is sorted
/// <em>ordinal</em>, which puts every <c>Rendlio.*</c> row before every lower-cased tool row; a
/// linguistic comparer interleaves them instead. So a sort that read the current culture would
/// make the committed file "unsorted" (<c>TRN010</c>) on a German machine and sorted on an
/// English one, and each would rewrite it into an order the other rejects. Numbers are the
/// quieter half: they are integers today, and integer formatting ignores the culture's group
/// separator, so these assertions guard the message layer against the first count that is not.
/// </para>
/// <para><c>InvariantGlobalization</c> is switched off for this project so the cultures below are
/// real ones — the same opt-out, for the same reason, that <c>gen-features.Tests</c> and
/// <c>sec-status.Tests</c> carry. <see cref="ShouldBeARealCulture"/> fails loudly if that ever
/// stops being true, rather than letting every test here quietly pass against the invariant
/// culture.</para>
/// <para><strong>There is exactly one input that is a property of the machine</strong>, and the
/// title above is written as a rule so that it stays exactly one: free space on the volume holding
/// the results directory (<c>TRN012</c>, RE-1150). It is injected through <c>Program.Run</c> rather
/// than read, so no test whose verdict could move with it touches a real volume, and it is
/// one-directional — it can only add a finding. Three tests in <c>FreeSpaceTests</c> do read this
/// box, deliberately: the probe and the wiring to it are the one thing no injection can cover, and
/// each of the three asserts only that a volume resolved at all, with the floor switched off. The
/// last two tests here hold the messages to the same culture rule as every other, because a number
/// that came from outside the run is still a number this tool formats.</para>
/// </remarks>
public class DeterminismTests
{
    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void An_ordinal_sorted_manifest_is_still_sorted_under_another_current_culture(string culture)
    {
        // `Rendlio.Ooxml.Tests` sorts before `gen-features.Tests` ordinal ('R' is 0x52, 'g' is
        // 0x67) and after it linguistically. All three names are real rows of the committed
        // manifest, so this is the file the repo actually ships, not a shape invented to break
        // the sort — and it is written verbatim rather than through Render, so what the reader
        // has to accept is the committed byte order rather than whatever the writer just produced.
        using var repo = TestRepo.Create();
        repo.WriteManifestText(
            """
            {
              "schemaVersion": 1,
              "assemblies": [
                { "assembly": "Rendlio.Ooxml.Tests", "framework": "net10.0", "minimumExecuted": 1830 },
                { "assembly": "gen-features.Tests", "framework": "net10.0", "minimumExecuted": 101 },
                { "assembly": "licence-gate.Tests", "framework": "net10.0", "minimumExecuted": 124 }
              ]
            }

            """);
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1830);
        repo.WriteTrx("gen-features.Tests", "net10.0", executed: 101);
        repo.WriteTrx("licence-gate.Tests", "net10.0", executed: 124);

        ToolRun invariant = repo.Run("check");
        invariant.ExitCode.ShouldBe(0, invariant.Stderr);

        ToolRun localised = InCulture(culture, () => repo.Run("check"));

        localised.ExitCode.ShouldBe(0, localised.Stderr);
        localised.Stdout.ShouldBe(invariant.Stdout);
        localised.Stderr.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Update_writes_the_same_bytes_under_any_current_culture(string culture)
    {
        // Also the idempotency check: the second `update` runs against the same results, so the
        // file it writes must be the one already there. A manifest that churned on every run
        // would put a diff in every commit and stop being read.
        using var repo = TestRepo.Create();
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1830);
        repo.WriteTrx("gen-features.Tests", "net10.0", executed: 101);
        repo.WriteTrx("licence-gate.Tests", "net10.0", executed: 124);

        ToolRun first = repo.Run("update");
        first.ExitCode.ShouldBe(0, first.Stderr);
        string invariant = repo.Read(TestAssemblyManifest.RelativePath);

        // States the contract the byte comparison below is worth anything against.
        invariant.IndexOf("Rendlio.Ooxml.Tests", StringComparison.Ordinal).ShouldBeLessThan(
            invariant.IndexOf("gen-features.Tests", StringComparison.Ordinal),
            "the rows are ordinal-sorted, so the upper-cased assembly comes first: " + invariant);

        ToolRun localised = InCulture(culture, () => repo.Run("update"));

        localised.ExitCode.ShouldBe(0, localised.Stderr);
        repo.Read(TestAssemblyManifest.RelativePath).ShouldBe(invariant);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Findings_read_the_same_under_any_current_culture(string culture)
    {
        // The failure path is the one a reader trusts least and the one that formats most: every
        // code interpolates an assembly name, an outcome or a count back into its message. It is
        // also the path CI shows, so it is the one that must not read differently per machine.
        using var repo = TestRepo.Create();
        repo.WriteManifest(
            ("Rendlio.Ooxml.Tests", "net10.0", 1830),
            ("Rendlio.Harness", "net10.0", 93));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net10.0", executed: 1674, outcome: "Failed");

        ToolRun invariant = repo.Run("check");
        invariant.ExitCode.ShouldBe(1, invariant.Stdout);
        invariant.Codes.ShouldBe(["TRN003", "TRN005", "TRN006"]);

        ToolRun localised = InCulture(culture, () => repo.Run("check"));

        localised.ExitCode.ShouldBe(invariant.ExitCode);
        localised.Stderr.ShouldBe(invariant.Stderr);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_one_machine_dependent_finding_still_reads_the_same_under_any_culture(string culture)
    {
        // TRN012 is the exception this class's title admits to: free space is a property of the
        // box, not of the run. Which is exactly why its message has to be held here — it is the
        // one finding whose numbers come from outside, and the numbers it prints are large enough
        // that a culture's group separator would show. The probe is injected, so what varies
        // between the two runs below is the culture and nothing else.
        using var repo = TestRepo.Create();
        repo.WriteManifest(("Rendlio.Ooxml.Tests", "net8.0", 2301));
        repo.WriteTrx("Rendlio.Ooxml.Tests", "net8.0", executed: 2301);

        ToolRun invariant = repo.RunOnVolume(TestRepo.Full, "check");
        invariant.ExitCode.ShouldBe(1, invariant.Stdout);
        invariant.Codes.ShouldBe(["TRN012"]);

        ToolRun localised = InCulture(culture, () => repo.RunOnVolume(TestRepo.Full, "check"));

        localised.ExitCode.ShouldBe(invariant.ExitCode);
        localised.Stderr.ShouldBe(invariant.Stderr);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_space_verdict_line_reads_the_same_under_any_culture(string culture)
    {
        // The green half, for the same reason: 65536 formatted under de-DE would be "65.536" if
        // anything here ever read the current culture.
        using var repo = TestRepo.Create();

        ToolRun invariant = repo.Run("space");
        invariant.ExitCode.ShouldBe(0, invariant.Stderr);

        ToolRun localised = InCulture(culture, () => repo.Run("space"));

        localised.ExitCode.ShouldBe(invariant.ExitCode);
        localised.Stdout.ShouldBe(invariant.Stdout);
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a real, hostile current culture, then restores it.
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="culture">The culture name.</param>
    /// <param name="body">The work to run under it.</param>
    /// <returns>Whatever the body returned.</returns>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            ShouldBeARealCulture(CultureInfo.CurrentCulture);
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static void ShouldBeARealCulture(CultureInfo culture) =>
        1.5.ToString(culture).ShouldBe(
            "1,5",
            "'" + culture.Name + "' carries invariant data — InvariantGlobalization is not "
                + "switched off for this project, so every culture assertion here would be vacuous.");
}
