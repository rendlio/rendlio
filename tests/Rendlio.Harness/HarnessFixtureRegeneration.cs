namespace Rendlio.Harness;

/// <summary>
/// The regeneration entry point for the FS-13 §Fixtures pairs under
/// <c>spec/fixtures/HARNESS/&lt;id&gt;/</c>. It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c>
/// is set, so an ordinary run can never rewrite a fixture underneath the assertions that read it —
/// a self-updating oracle proves nothing.
/// </summary>
/// <remarks>
/// <para>Same contract and same switch as <c>tests/Rendlio.Ooxml.Tests/FixtureRegeneration.cs</c>
/// and <c>tests/Rendlio.NumberFormats.Tests/NumFixtureRegeneration.cs</c>, so there is one variable
/// to remember across the repo. To rebuild after changing <see cref="HarnessPairs"/>:</para>
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~HarnessFixtureRegeneration</code>
/// <para>Then read the diff and revisit each affected fixture's README: the expected fragments are
/// written from FS-13 and docs/RUBRIC.md, and moving a pair's geometry can invalidate the argument
/// a README makes for its numbers. Unlike the workbook fixtures there is no
/// <c>spec/excel-verdicts.json</c> row to refresh — these are PDFs, and that ledger covers
/// workbooks (<c>tools/fixture-verdicts</c>, DEVELOPMENT §2.2).</para>
/// </remarks>
public sealed class HarnessFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_harness_pairs_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            // The default path still asserts what matters: every pair the generator knows about has
            // a directory on disk with both halves in it.
            foreach (string fixtureId in HarnessPairs.All)
            {
                Directory.Exists(HarnessFixturePaths.Fixture(fixtureId)).ShouldBeTrue(fixtureId);
                File.Exists(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName))
                    .ShouldBeTrue(fixtureId);
                File.Exists(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName))
                    .ShouldBeTrue(fixtureId);
            }

            return;
        }

        foreach (string fixtureId in HarnessPairs.All)
        {
            Directory.CreateDirectory(HarnessFixturePaths.Fixture(fixtureId));
            File.WriteAllBytes(
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
                HarnessPairs.OracleBytes(fixtureId));
            File.WriteAllBytes(
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName),
                HarnessPairs.CandidateBytes(fixtureId));
        }
    }

    /// <summary>
    /// The committed bytes are what the generator produces. Without this the generator could drift
    /// from the fixtures it owns and only the next regeneration run would notice — which is the run
    /// that would overwrite the evidence.
    /// </summary>
    /// <param name="fixtureId">The fixture id.</param>
    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void The_committed_pair_is_what_the_generator_writes(string fixtureId)
    {
        File.ReadAllBytes(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName))
            .ShouldBe(HarnessPairs.OracleBytes(fixtureId), $"{fixtureId}/{HarnessPairs.OracleFileName}");
        File.ReadAllBytes(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName))
            .ShouldBe(HarnessPairs.CandidateBytes(fixtureId), $"{fixtureId}/{HarnessPairs.CandidateFileName}");
    }

    /// <summary>
    /// The same equality under a hostile ambient culture, which the theory above cannot check
    /// because it only ever runs invariant.
    /// </summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <remarks>
    /// A culture-sensitive hole in a generator — a number formatted without its provider, an
    /// interpolation hole that took the ambient culture — writes identical bytes on an invariant
    /// machine and different ones on a German desktop. The committed pairs are the evidence every
    /// HARNESS assertion reads, so the failure would surface as a regeneration diff on somebody
    /// else's machine with no cause anywhere in that machine's diff. <see cref="MinimalPdf"/> writes
    /// coordinates, colour components, stream lengths and cross-reference offsets, all of them
    /// numbers, and a cross-reference table whose rows are ten digits wide by definition.
    /// </remarks>
    [Theory]
    [MemberData(nameof(MinimalPdfTests.Pairs), MemberType = typeof(MinimalPdfTests))]
    public void The_generator_writes_the_same_bytes_under_a_hostile_culture(string fixtureId)
    {
        HostileNumberCulture.Run(() => HarnessPairs.OracleBytes(fixtureId))
            .ShouldBe(HarnessPairs.OracleBytes(fixtureId), $"{fixtureId} oracle");
        HostileNumberCulture.Run(() => HarnessPairs.CandidateBytes(fixtureId))
            .ShouldBe(HarnessPairs.CandidateBytes(fixtureId), $"{fixtureId} candidate");
    }
}
