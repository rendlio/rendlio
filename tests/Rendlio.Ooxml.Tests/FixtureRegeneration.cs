namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/SEC/*/input.xlsx</c>. It writes nothing
/// unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set, so an ordinary test run can never rewrite a
/// fixture underneath the assertions that read it — a self-updating oracle proves nothing.
/// </summary>
/// <remarks>
/// To rebuild the fixtures after changing <see cref="HostileFileFactory"/>:
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration</code>
/// then review the diff and commit the bytes.
/// </remarks>
public sealed class FixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_SEC_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            // The default path still asserts the thing that matters: every fixture the
            // generator knows about has a directory to be written into.
            foreach (string fixture in HostileFileFactory.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        // Only the committed kind. A generated fixture's directory holds README.md + gen.json
        // and its input is produced into the build output at test run (FS-12 §Fixtures), so
        // writing one here would commit the megabytes that kind exists to keep out of the tree.
        foreach (string fixture in HostileFileFactory.CommittedFixtures)
        {
            HostileFileFactory.Write(RepoPaths.Fixture(fixture), fixture);
        }
    }
}
