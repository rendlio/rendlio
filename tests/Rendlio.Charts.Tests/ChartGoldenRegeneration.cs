namespace Rendlio.Charts.Tests;

/// <summary>
/// Rewrites the <c>CHT/</c> render goldens, and only when asked.
/// </summary>
/// <remarks>
/// The same opt-in every other golden family in this tree uses —
/// <c>RENDLIO_WRITE_FIXTURES=1</c> — so one environment variable re-baselines the whole repository
/// and a run that forgets it asserts the directories exist instead. A golden is re-baselined
/// <em>after</em> the change that moved it has been shown to be the one intended, never as the way
/// of finding out what it did.
/// </remarks>
public sealed class ChartGoldenRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_every_CHT_render_golden_only_when_asked()
    {
        var rows = (IEnumerable<object[]>)ChartRenderFixtureTests.Fixtures;
        List<string> fixtures = [.. rows.Select(static row => (string)row[0])];
        fixtures.ShouldNotBeEmpty();

        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in fixtures)
            {
                File.Exists(RepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in fixtures)
        {
            File.WriteAllBytes(
                ChartConversionRun.GoldenPath(fixture),
                ChartConversionRun.Convert(fixture).Canonical);
        }
    }
}
