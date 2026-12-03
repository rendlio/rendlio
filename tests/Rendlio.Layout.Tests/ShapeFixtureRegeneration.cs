namespace Rendlio.Layout.Tests;

/// <summary>
/// The regeneration entry point for FS-19's five <c>spec/fixtures/LAY/</c> workbooks, and the checks
/// that keep the committed bytes and <see cref="ShapeFixtures"/> in step.
/// </summary>
/// <remarks>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set, so an ordinary test run can
/// never rewrite a fixture underneath the assertions that read it — a self-updating oracle proves
/// nothing. Same switch, and the same reason, as <see cref="LayoutFixtureRegeneration"/>; one
/// variable rebuilds every generated fixture in the tree.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~ShapeFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> and commit the bytes.
/// <b><c>-f net10.0</c> is not optional</b>: this project multi-targets, and without it two test
/// hosts write one file concurrently.
/// </remarks>
public sealed class ShapeFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_shape_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in ShapeFixtures.All)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in ShapeFixtures.All)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            File.WriteAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"), ShapeFixtures.Workbook(fixture));
        }
    }

    /// <summary>The committed bytes are the generator's, byte for byte.</summary>
    /// <remarks>
    /// Without this the generator is a comment: each fixture is declared in
    /// <see cref="ShapeCatalogue"/> and the workbook is written from that declaration, so a change to
    /// the declaration nobody regenerated would leave the committed package describing a different
    /// fixture with every test still green. It is also what makes the <c>spec/excel-verdicts.json</c>
    /// hash-pin reachable from here — that ledger says what desktop Excel does with these exact
    /// bytes, and only these.
    /// </remarks>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in ShapeFixtures.All)
        {
            string path = RepoPaths.FixtureFile(fixture, "input.xlsx");
            File.Exists(path).ShouldBeTrue(path);
            File.ReadAllBytes(path).ShouldBe(ShapeFixtures.Workbook(fixture), fixture);
        }
    }

    /// <summary>Every fixture directory carries the two files <c>gen-features</c> REG004 requires.</summary>
    [Fact]
    public void Every_fixture_directory_is_complete()
    {
        foreach (string fixture in ShapeFixtures.All)
        {
            File.Exists(RepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            File.Exists(RepoPaths.FixtureFile(fixture, "README.md")).ShouldBeTrue(fixture);
        }
    }

    /// <summary>
    /// The generator is a pure function of the declaration: two calls produce identical bytes.
    /// </summary>
    /// <remarks>
    /// FS-00 §3 R4 is about the engine, not about a test generator — but a generator that was not a
    /// function would make <see cref="The_committed_bytes_are_what_the_generator_produces"/> flaky
    /// rather than false, which is the harder failure to read. The zip entries are written in a
    /// fixed order with every entry timestamped 1980-01-01 (<c>ZipBuilder.BuildStored</c>), so this
    /// is a claim about the markup writers above it.
    /// </remarks>
    [Fact]
    public void The_generator_is_a_function_of_the_declaration()
    {
        foreach (string fixture in ShapeFixtures.All)
        {
            ShapeFixtures.Workbook(fixture).ShouldBe(ShapeFixtures.Workbook(fixture), fixture);
        }
    }
}
