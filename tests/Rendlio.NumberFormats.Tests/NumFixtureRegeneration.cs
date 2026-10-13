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
    [MemberData(nameof(ExpectedStringsFixtureTests.Workbooks), MemberType = typeof(ExpectedStringsFixtureTests))]
    public void The_committed_workbook_is_what_the_generator_writes(string fixture) =>
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(NumFixtures.Build(fixture));

    /// <summary>
    /// The same equality under a hostile ambient culture, which the theory above cannot check
    /// because it only ever runs invariant.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <remarks>
    /// <para><b>What this catches that nothing else does.</b> A culture-sensitive hole in a
    /// generator — an interpolation that forgot its provider, a <c>ToString</c> without one, a
    /// casing comparison — writes identical bytes on an invariant machine and different ones on a
    /// German or Turkish desktop. The committed fixture is the evidence every NUM assertion reads,
    /// so the failure surfaces as a regeneration diff on somebody else's machine with no cause
    /// anywhere in that machine's diff. <c>ParseFixtureTests</c> and <c>ImageFixtureTests</c> both
    /// carry this sweep over their own generators; <see cref="NumFixtures"/> had none, and §16's
    /// workbook is the third writer family in it — <c>BuiltinStyles</c> and <c>BuiltinSheet</c>
    /// format an id, a count and a row number into XML on every one of their sixty-one rows.</para>
    /// <para><b>Both leak classes, and the culture states its own hostility</b> —
    /// <see cref="HostileCultures"/>'s self-checks run before each body, so a project that lost its
    /// globalization opt-out fails here rather than passing vacuously. One case per fixture, over
    /// the same member data as the invariant theory above, so the two report the same list and a
    /// fixture cannot be swept by one and missed by the other.</para>
    /// <para><b>What it does not claim.</b> Static initialisers run once per assembly, so a
    /// culture-sensitive <em>static</em> initialiser is only caught here if this test touches
    /// <see cref="NumFixtures"/> first. The per-build formatting this sweep is aimed at is checked
    /// on every run regardless.</para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(ExpectedStringsFixtureTests.Workbooks), MemberType = typeof(ExpectedStringsFixtureTests))]
    public void The_generator_writes_the_same_bytes_under_a_hostile_culture(string fixture)
    {
        byte[] committed = File.ReadAllBytes(RepoPaths.FixtureInput(fixture));

        HostileCultures.InCommaDecimalCulture(() => NumFixtures.Build(fixture))
            .ShouldBe(committed, $"{fixture} under a comma-decimal culture");
        HostileCultures.InTurkishCulture(() => NumFixtures.Build(fixture))
            .ShouldBe(committed, $"{fixture} under tr-TR");
    }
}
