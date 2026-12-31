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
    public void Rewrites_the_SEC_fixtures_only_when_asked() =>
        Rewrite(
            HostileFileFactory.All,
            // Only the committed kind is rewritten. A generated fixture's directory holds
            // README.md + gen.json and its input is produced into the build output at test run
            // (FS-12 §Fixtures), so writing one here would commit the megabytes that kind exists
            // to keep out of the tree. The directory still has to exist — hence All above.
            HostileFileFactory.CommittedFixtures,
            static fixture => HostileFileFactory.Write(RepoPaths.Fixture(fixture), fixture));

    /// <summary>
    /// The same opt-in for the FS-01 §1.1 and §2.3 fixtures. One entry point for both
    /// generators, so there is no second regeneration switch to remember.
    /// </summary>
    [Fact]
    public void Rewrites_the_PARSE_fixtures_only_when_asked() =>
        Rewrite(
            ParseFixtures.All,
            ParseFixtures.All,
            static fixture => File.WriteAllBytes(RepoPaths.FixtureInput(fixture), ParseFixtures.Build(fixture)));

    /// <summary>
    /// The same opt-in for the FS-01 §6.7 colour fixtures. These hold more than one workbook per
    /// directory, so the writer walks the generator's file list rather than assuming
    /// <c>input.xlsx</c>.
    /// </summary>
    [Fact]
    public void Rewrites_the_STY_fixtures_only_when_asked() =>
        Rewrite(
            StyleFixtures.All,
            StyleFixtures.All,
            static fixture =>
            {
                foreach ((string fileName, byte[] bytes) in StyleFixtures.Files(fixture))
                {
                    File.WriteAllBytes(Path.Combine(RepoPaths.Fixture(fixture), fileName), bytes);
                }
            });

    /// <summary>
    /// The same opt-in for the FS-01 §4.3–§4.5 and FS-11 §2.2–§2.3 fixtures. Like the STY ones,
    /// a directory here may hold more than one workbook — the calc-chain fixture needs a
    /// consistent and an absent control beside the inconsistent case — so the writer walks the
    /// generator's file list.
    /// </summary>
    [Fact]
    public void Rewrites_the_value_fixtures_only_when_asked() =>
        Rewrite(
            ValueFixtures.All,
            ValueFixtures.All,
            static fixture =>
            {
                foreach ((string fileName, byte[] bytes) in ValueFixtures.Files(fixture))
                {
                    File.WriteAllBytes(Path.Combine(RepoPaths.Fixture(fixture), fileName), bytes);
                }
            });

    /// <summary>
    /// The same opt-in for the FS-01 §2.1 image fixtures — the four one-sheet packages and
    /// FS-03 §14.1's two-sheet one. One workbook per directory, like the PARSE generator.
    /// </summary>
    [Fact]
    public void Rewrites_the_IMG_fixtures_only_when_asked() =>
        Rewrite(
            ImageFixtures.Generated,
            ImageFixtures.Generated,
            static fixture => File.WriteAllBytes(RepoPaths.FixtureInput(fixture), ImageFixtures.Build(fixture)));

    /// <summary>
    /// The same opt-in for the FS-04 CF fixtures. Like the STY ones, a directory here may hold more
    /// than one workbook — <c>CF/cellis-cellref</c> needs a second for the row wrap, which
    /// would print tens of millions of pages in one sheet with the column wrap — so the writer walks the
    /// generator's file list.
    /// </summary>
    [Fact]
    public void Rewrites_the_CF_fixtures_only_when_asked() =>
        Rewrite(
            CfFixtures.All,
            CfFixtures.All,
            static fixture =>
            {
                foreach ((string fileName, byte[] bytes) in CfFixtures.Files(fixture))
                {
                    File.WriteAllBytes(Path.Combine(RepoPaths.Fixture(fixture), fileName), bytes);
                }
            });

    /// <summary>Every committed CF workbook is its generator's output, byte for byte.</summary>
    /// <remarks>
    /// <para>Without this the generator is a comment. The CF fixtures are declared as XML in
    /// <see cref="CfFixtures"/> — priorities, <c>dxfs</c> content, cached values — and asserted
    /// against the committed <em>bytes</em> in <c>Rendlio.Layout.Tests</c>, so a declaration edited
    /// without a regeneration leaves the workbook describing a different fixture with every
    /// assertion still green and the generator's own comments describing neither.</para>
    /// <para>It is also what makes the <c>spec/excel-verdicts.json</c> hash-pin reachable from
    /// here: that ledger says what desktop Excel did with these exact bytes, and
    /// <c>fixture-verdicts check</c> only sees the half where the bytes move. The other half — the
    /// generator moving and the bytes not — is this. Same test, same reason, as
    /// <c>LayoutFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces</c> and
    /// <c>DataBarClassicDefaultsFixtureTests.The_committed_fixture_still_matches_its_generator</c>,
    /// which this generalises to the whole CF set.</para>
    /// </remarks>
    [Fact]
    public void The_committed_CF_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in CfFixtures.All)
        {
            foreach ((string fileName, byte[] bytes) in CfFixtures.Files(fixture))
            {
                string path = Path.Combine(RepoPaths.Fixture(fixture), fileName);
                File.Exists(path).ShouldBeTrue(path);
                File.ReadAllBytes(path).ShouldBe(bytes, $"{fixture}/{fileName}");
            }
        }
    }

    /// <summary>
    /// The same opt-in for the FS-04 open-decision probe inputs. A second CF entry point rather
    /// than more ids on <see cref="CfFixtures"/>: those workbooks answer open decisions and are
    /// never render fixtures, and keeping the two generators apart is what stops a probe input
    /// drifting into the parse suite's expectations.
    /// </summary>
    [Fact]
    public void Rewrites_the_CF_probe_inputs_only_when_asked() =>
        Rewrite(
            CfProbeFixtures.All,
            CfProbeFixtures.All,
            static fixture => File.WriteAllBytes(RepoPaths.FixtureInput(fixture), CfProbeFixtures.Build(fixture)));

    /// <summary>
    /// The same opt-in for the FS-06 TXT fixtures. One workbook per directory, like the PARSE
    /// generator. Their expectations live in <c>tests/Rendlio.Text.Tests</c> — FS-06 owns what the
    /// workbooks are for; this project owns only how a package is put together.
    /// </summary>
    [Fact]
    public void Rewrites_the_TXT_fixtures_only_when_asked() =>
        Rewrite(
            TextFixtures.All,
            TextFixtures.All,
            static fixture => File.WriteAllBytes(RepoPaths.FixtureInput(fixture), TextFixtures.Build(fixture)));

    /// <summary>
    /// The same opt-in for the FS-05 §12 CHT fixture. Three workbooks in the one directory — a
    /// malformed chart part and a chart part in a dialect this engine does not read are both things
    /// desktop Excel may refuse, and the eight well-formed parts must not be refused with them — so
    /// the writer walks the generator's file list, like the STY, CF and value ones. Their
    /// expectations live in <c>tests/Rendlio.Charts.Tests</c>: FS-05 owns what the workbooks are
    /// for; this project owns only how a package is put together.
    /// </summary>
    [Fact]
    public void Rewrites_the_CHT_fixtures_only_when_asked() =>
        Rewrite(
            ChartFixtures.All,
            ChartFixtures.All,
            static fixture =>
            {
                foreach ((string fileName, byte[] bytes) in ChartFixtures.Files(fixture))
                {
                    File.WriteAllBytes(Path.Combine(RepoPaths.Fixture(fixture), fileName), bytes);
                }
            });

    /// <summary>Every committed CHT workbook is its generator's output, byte for byte.</summary>
    /// <remarks>
    /// The same claim, and the same reason, as
    /// <see cref="The_committed_CF_bytes_are_what_the_generator_produces"/>: without it the
    /// generator is a comment, and the <c>spec/excel-verdicts.json</c> hash pin only catches the
    /// half where the bytes move. The half where the generator moves and the bytes do not is this.
    /// </remarks>
    [Fact]
    public void The_committed_CHT_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in ChartFixtures.All)
        {
            foreach ((string fileName, byte[] bytes) in ChartFixtures.Files(fixture))
            {
                string path = Path.Combine(RepoPaths.Fixture(fixture), fileName);
                File.Exists(path).ShouldBeTrue(path);
                File.ReadAllBytes(path).ShouldBe(bytes, $"{fixture}/{fileName}");
            }
        }
    }

    /// <summary>
    /// The same opt-in for the FS-03 LAY fixtures. One workbook per directory, like the PARSE
    /// generator. Their expectations live in <c>tests/Rendlio.Layout.Tests</c> — FS-03 owns what the
    /// workbooks are for; this project owns only how a package is put together.
    /// </summary>
    [Fact]
    public void Rewrites_the_LAY_fixtures_only_when_asked() =>
        Rewrite(
            LayoutFixtures.All,
            LayoutFixtures.All,
            static fixture => File.WriteAllBytes(RepoPaths.FixtureInput(fixture), LayoutFixtures.Build(fixture)));

    /// <summary>
    /// The same opt-in for FS-03 §14's three drawing-flagging fixtures. A separate entry point from
    /// the LAY one above even though the ids share that area: these packages assert what
    /// <c>features[]</c> says about a construct nothing paints, and
    /// <see cref="LayoutFixtures"/>' assert grid metrics — one generator per subject, which is what
    /// lets either be regenerated without touching the other's committed bytes.
    /// </summary>
    [Fact]
    public void Rewrites_the_drawing_flagging_fixtures_only_when_asked() =>
        Rewrite(
            DrawingFlaggingFixtures.All,
            DrawingFlaggingFixtures.All,
            static fixture => File.WriteAllBytes(
                RepoPaths.FixtureInput(fixture),
                DrawingFlaggingFixtures.Build(fixture)));

    /// <summary>
    /// Asserts a directory for every fixture in <c>present</c>, and under the opt-in rewrites the
    /// bytes of those in <c>writable</c> — the subset whose input belongs in the tree.
    /// </summary>
    private static void Rewrite(
        IReadOnlyList<string> present,
        IReadOnlyList<string> writable,
        Action<string> write)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            // The default path still asserts the thing that matters: every fixture the
            // generator knows about has a directory to be written into.
            foreach (string fixture in present)
            {
                Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in writable)
        {
            Directory.CreateDirectory(RepoPaths.Fixture(fixture));
            write(fixture);
        }
    }
}
