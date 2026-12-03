namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The battery reads no clock, no network and no random number — a census over its own sources.
/// </summary>
/// <remarks>
/// <para><strong>Why a source census and not a behavioural row.</strong> <c>DeterminismTests</c>
/// asserts that two runs over one corpus write identical bytes, which is the property that matters
/// and is asserted for the battery too (<c>BatteryVerbTests</c>'s two-plans and two-aggregates
/// rows). What a behavioural row cannot see is a clock that has not yet changed an output: a
/// <c>DateTime.UtcNow</c> written into a field nobody diffs would pass every one of them and would
/// make the first artefact anybody did diff irreproducible. FS-13 §1.8's whole claim about a second
/// plan is a claim about bytes, and this is what keeps it structural.</para>
/// <para>This project's ONE carve-out is <c>harness run</c>'s clock (the csproj records its extent),
/// and the battery is deliberately not part of it: nothing in §1.8 is a function of wall-clock time
/// — the run id is a population digest precisely so that it is not.</para>
/// </remarks>
public sealed class BatteryDeterminismTests
{
    /// <summary>The files FS-13 §1.8 landed in <c>tests/Rendlio.Harness.Cli</c>.</summary>
    /// <remarks>
    /// Listed rather than discovered by a name prefix, so a battery file that did not begin with
    /// <c>Battery</c> could not slip past the census by being called something else — the failure a
    /// scan keyed on a naming convention fails in silently. A new file is a row here in the change
    /// that adds it, which <see cref="The_census_covers_every_battery_source"/> enforces from the
    /// other side.
    /// </remarks>
    private static readonly string[] Sources =
    [
        "BatteryAggregate.cs",
        "BatteryDocuments.cs",
        "BatteryLeakGuard.cs",
        "BatteryLedger.cs",
        "BatteryPopulation.cs",
        "BatteryRun.cs",
    ];

    /// <summary>What none of them may name.</summary>
    /// <remarks>
    /// <c>TimeProvider</c> is on the list as well as the two static clocks: the export runner takes
    /// one, and a battery file that acquired one would be reading a clock through a seam rather than
    /// directly, which is the same defect wearing a parameter.
    /// </remarks>
    private static readonly string[] Forbidden =
    [
        "DateTime.Now",
        "DateTime.UtcNow",
        "DateTimeOffset.Now",
        "DateTimeOffset.UtcNow",
        "Environment.TickCount",
        "Stopwatch",
        "TimeProvider",
        "new Random",
        "Random.Shared",
        "RandomNumberGenerator",
        "Guid.NewGuid",
        "Process.Start",
        "HttpClient",
    ];

    [Theory]
    [MemberData(nameof(BatterySources))]
    public void No_battery_source_reads_a_clock_a_process_or_a_random_number(string fileName)
    {
        string text = File.ReadAllText(Path.Combine(
            TestCorpus.RepoRoot,
            "tests",
            "Rendlio.Harness.Cli",
            fileName));

        // Control: a file that had been renamed or emptied would pass every assertion below.
        text.Length.ShouldBeGreaterThan(500, fileName + " is not the source this census meant to read");

        foreach (string api in Forbidden)
        {
            text.Contains(api, StringComparison.Ordinal).ShouldBeFalse(
                fileName + " names " + api + ". FS-13 §1.8 is a pure function of a directory, a seed"
                    + " and a count — two plans over one unchanged population have to write identical"
                    + " ledgers, and there is no committed record to check a battery run against"
                    + " except that property.");
        }
    }

    [Fact]
    public void The_census_covers_every_battery_source()
    {
        // The other half: the list above is a copy, and a copy nobody compares is a copy that
        // drifts. Every file in the project whose name begins with `Battery` has to be on it — which
        // is not how the census finds its files, but is how a file added under that name is caught.
        string[] present =
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(TestCorpus.RepoRoot, "tests", "Rendlio.Harness.Cli"),
                    "Battery*.cs")
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal),
        ];

        present.ShouldBe(Sources, ignoreOrder: false);
    }

    /// <summary>The sources, one per theory case.</summary>
    /// <returns>One row per file.</returns>
    public static TheoryData<string> BatterySources()
    {
        TheoryData<string> data = [];
        foreach (string source in Sources)
        {
            data.Add(source);
        }

        return data;
    }
}
