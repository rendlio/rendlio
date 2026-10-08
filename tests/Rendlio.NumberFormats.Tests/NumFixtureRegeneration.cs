namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/NUM/*/input.xlsx</c>. It writes nothing unless
/// <c>RENDLIO_WRITE_FIXTURES=1</c> is set, so an ordinary test run can never rewrite a fixture
/// underneath the assertions that read it — a self-updating oracle proves nothing.
/// </summary>
/// <remarks>
/// <para>Same contract and same switch as <c>tests/Rendlio.Ooxml.Tests/FixtureRegeneration.cs</c>,
/// so there is one variable to remember across the repo. To rebuild after changing
/// <see cref="NumFixtures"/>:</para>
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration</code>
/// <para>Then review the diff, re-probe the workbooks and refresh
/// <c>spec/excel-verdicts.json</c> — its rows are pinned to the bytes by SHA-256, so a regenerated
/// fixture reds the verdict gate until somebody re-declares it.</para>
/// </remarks>
public sealed class NumFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_NUM_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            // The default path still asserts the thing that matters: every fixture the generator
            // knows about has a directory, an input workbook and a README to be read from.
            foreach (string fixture in NumFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
                File.Exists(RepoPaths.FixtureInput(fixture)).ShouldBeTrue(fixture);
                File.Exists(Path.Combine(RepoPaths.Fixture(fixture), "README.md")).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in NumFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureInput(fixture), NumFixtures.Build(fixture));
        }
    }

    /// <summary>
    /// The committed bytes are what the generator produces. Without this, the generator could drift
    /// from the fixture it is supposed to own and only the next regeneration run would notice —
    /// which is the run that would overwrite the evidence.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    [Theory]
    [InlineData(NumFixtures.InvalidFormats)]
    [InlineData(NumFixtures.CacheDeterminism)]
    [InlineData(NumFixtures.General11Char)]
    public void The_committed_workbook_is_what_the_generator_writes(string fixture) =>
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(NumFixtures.Build(fixture));
}
