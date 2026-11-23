using System.Text;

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
    /// The same switch over FS-13 §Fixtures row 12, whose fixture is two oracle trees rather than a
    /// pair.
    /// </summary>
    /// <remarks>
    /// A second method rather than a branch inside the loop above: the two shapes share the opt-in
    /// and nothing else — one writes two files per directory, the other writes an
    /// <c>oracle/&lt;build&gt;-&lt;channelCode&gt;/</c> tree of PDFs and their FS-13 §2.2 rule 3
    /// sidecars — and a loop that tested the id on every iteration would read as though the shapes
    /// were variants of one thing.
    /// </remarks>
    [Fact]
    public void Rewrites_the_rebaseline_trees_only_when_asked()
    {
        bool write = string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal);

        foreach (string build in (string[])[HarnessPairs.RebaselineOldBuild, HarnessPairs.RebaselineNewBuild])
        {
            string tree = RebaselineTree(build);
            if (write)
            {
                Directory.CreateDirectory(tree);
            }

            foreach (string id in HarnessPairs.RebaselineIds)
            {
                string pdf = Path.Combine(tree, id + ".pdf");
                string sidecar = Path.Combine(tree, id + ".oracle.json");

                if (!write)
                {
                    File.Exists(pdf).ShouldBeTrue(pdf);
                    File.Exists(sidecar).ShouldBeTrue(sidecar);
                    continue;
                }

                File.WriteAllBytes(pdf, HarnessPairs.RebaselinePdfBytes(build, id));
                File.WriteAllBytes(
                    sidecar,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                        .GetBytes(HarnessPairs.RebaselineSidecar(build, id)));
            }
        }
    }

    /// <summary>
    /// The committed trees are what the generator produces — <c>The_committed_pair_is_what_the_generator_writes</c>
    /// for row 12, and for the same reason: without it the generator could drift from the fixture it
    /// owns, and the run that noticed would be the run that overwrote the evidence.
    /// </summary>
    [Fact]
    public void The_committed_rebaseline_trees_are_what_the_generator_writes()
    {
        foreach (string build in (string[])[HarnessPairs.RebaselineOldBuild, HarnessPairs.RebaselineNewBuild])
        {
            foreach (string id in HarnessPairs.RebaselineIds)
            {
                File.ReadAllBytes(Path.Combine(RebaselineTree(build), id + ".pdf"))
                    .ShouldBe(HarnessPairs.RebaselinePdfBytes(build, id), $"{build}/{id}.pdf");

                Read(Path.Combine(RebaselineTree(build), id + ".oracle.json"))
                    .ShouldBe(HarnessPairs.RebaselineSidecar(build, id), $"{build}/{id}.oracle.json");
            }
        }
    }

    /// <summary>
    /// And the same bytes under a hostile ambient culture, for the reason the pair theory below
    /// gives: the sidecar writer formats nothing, and a change that made it format something would
    /// write different bytes on a German desktop and identical ones here.
    /// </summary>
    [Fact]
    public void The_generator_writes_the_same_rebaseline_trees_under_a_hostile_culture()
    {
        foreach (string build in (string[])[HarnessPairs.RebaselineOldBuild, HarnessPairs.RebaselineNewBuild])
        {
            foreach (string id in HarnessPairs.RebaselineIds)
            {
                HostileNumberCulture.Run(() => HarnessPairs.RebaselinePdfBytes(build, id))
                    .ShouldBe(HarnessPairs.RebaselinePdfBytes(build, id), $"{build}/{id}.pdf");
                HostileNumberCulture.Run(() => HarnessPairs.RebaselineSidecar(build, id))
                    .ShouldBe(HarnessPairs.RebaselineSidecar(build, id), $"{build}/{id}.oracle.json");
            }
        }
    }

    /// <summary>One of row 12's two baseline trees, inside the fixture's own oracle root.</summary>
    /// <param name="build">The <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</param>
    /// <returns>The absolute directory.</returns>
    private static string RebaselineTree(string build) => Path.Combine(
        HarnessFixturePaths.Fixture(HarnessPairs.RebaselineDrift),
        HarnessPairs.RebaselineOracleDirectory,
        build);

    /// <summary>One committed sidecar's text, LF-normalised so a checkout's line endings cannot decide.</summary>
    private static string Read(string path) =>
        File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);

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
