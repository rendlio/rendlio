using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §Fixtures row 12 — <c>harness-rebaseline-drift</c>: the committed pair of oracle trees, run
/// through <c>harness rebaseline</c> and held against its own <c>expected.review.json</c>.
/// </summary>
/// <remarks>
/// <para><see cref="RebaselineTests"/>' temp trees cover each rule of the verb in isolation. What no
/// temp tree can pin is that a <em>committed</em> pair of trees produces the answer the fixture says
/// it does: a fragment written from the FS and the RUBRIC is an oracle only while something answers
/// it, and until it is answered the tree below is eleven files nobody reads.</para>
/// <para><strong>The fixture is copied into a temp repository, and the copy is the point.</strong>
/// The verb reads <c>paths.oracle</c> from a configuration, and the committed one points at the
/// git-ignored <c>oracle/</c> of a real checkout. So the run is given a repository whose
/// <c>paths.oracle</c> is the fixture's own <c>oracle/</c> directory — at its real repo-relative
/// path, which is what makes every input of the run a document under
/// <c>spec/fixtures/HARNESS/</c> and the rubric-signature gate's exemption apply. The attestation is
/// left unsigned on purpose: this run needs none, and a signed one would prove the exemption is
/// never reached.</para>
/// </remarks>
public sealed class RebaselineFixtureTests
{
    /// <summary>The fixture, as the repo names it.</summary>
    private const string Fixture = "spec/fixtures/HARNESS/harness-rebaseline-drift";

    private const string OldBuild = "16.0.19029.20144-MEC";
    private const string NewBuild = "16.0.20228.20190-MEC";

    [Fact]
    public void The_fixture_is_committed_in_the_shape_its_readme_documents()
    {
        // Self-check for everything below: a moved or renamed tree would make the run fail as "no
        // oracle tree", which is also non-zero and would read as the verb working.
        Directory.Exists(Absolute(Fixture)).ShouldBeTrue(Fixture);
        File.Exists(Absolute(Fixture + "/README.md")).ShouldBeTrue();
        File.Exists(Absolute(Fixture + "/expected.review.json")).ShouldBeTrue();

        foreach (string build in (string[])[OldBuild, NewBuild])
        {
            Directory.Exists(Absolute(Fixture + "/oracle/" + build)).ShouldBeTrue(build);
        }
    }

    [Fact]
    public void Every_committed_sidecar_reads_as_a_record_naming_its_own_id_and_build()
    {
        // The fixture's sidecars are written by tests/Rendlio.Harness's generator and not by
        // OracleRecord.ToJson — a fixture whose bytes follow the code that reads them cannot falsify
        // it. This is the other half of that arrangement: the reader accepts what the generator
        // writes, field for field, or the two have drifted.
        foreach (string build in (string[])[OldBuild, NewBuild])
        {
            int separator = build.LastIndexOf('-');

            foreach (string path in Directory.EnumerateFiles(
                Absolute(Fixture + "/oracle/" + build),
                "*" + OracleRecord.FileSuffix))
            {
                string id = Path.GetFileName(path)[..^OracleRecord.FileSuffix.Length];

                OracleRecord.TryRead(File.ReadAllText(path), out OracleRecord? record, out string? reason)
                    .ShouldBeTrue($"{build}/{id}: {reason}");

                record.ShouldNotBeNull();
                record.CorpusId.ShouldBe(id);
                record.ExcelBuild.ShouldBe(build[..separator]);
                record.Channel.ShouldBe(build[(separator + 1)..]);
                record.Baseline.Directory.ShouldBe(build);

                // The one digest that is a measurement rather than a stated value.
                record.Sha256OfPdf.ShouldBe(
                    TestCorpus.Hash(File.ReadAllBytes(
                        Path.Combine(Path.GetDirectoryName(path)!, id + OracleRecord.PdfSuffix))),
                    $"{build}/{id}.oracle.json records sha256OfPdf of the file beside it.");
            }
        }
    }

    [Fact]
    public void The_run_over_the_committed_trees_is_what_the_fragment_expects()
    {
        using var repo = new FixtureRepo();

        ToolRun run = repo.Rebaseline();
        JsonElement expected = Expected;

        run.ExitCode.ShouldBe(Program.ExitPass, run.Stderr);

        // HRN011, whole. The count and the review list are two statements of one fact, and a run
        // that got them to disagree would satisfy a test that checked only that an HRN011 appeared.
        run.StderrLines.ShouldContain(expected.GetProperty("hrn011").GetString()!);

        using var report = JsonDocument.Parse(repo.Report(RebaselineReports.JsonFileName));
        JsonElement actual = report.RootElement;

        actual.GetProperty("oldBuild").GetString().ShouldBe(expected.GetProperty("oldBuild").GetString());
        actual.GetProperty("newBuild").GetString().ShouldBe(expected.GetProperty("newBuild").GetString());

        foreach (string count in (string[])["filesCompared", "reviewRequired", "unchanged"])
        {
            actual.GetProperty(count).GetInt32()
                .ShouldBe(expected.GetProperty(count).GetInt32(), count);
        }

        actual.GetProperty("unpaired").GetArrayLength()
            .ShouldBe(expected.GetProperty("unpaired").GetArrayLength());

        // The review list is exactly the fragment's, id for id and band for band.
        JsonElement[] rows = [.. actual.GetProperty("review").EnumerateArray()];
        JsonElement[] wanted = [.. expected.GetProperty("review").EnumerateArray()];

        rows.Select(row => row.GetProperty("id").GetString())
            .ShouldBe(wanted.Select(row => row.GetProperty("id").GetString()), ignoreOrder: false);

        for (int index = 0; index < wanted.Length; index++)
        {
            string id = wanted[index].GetProperty("id").GetString()!;
            string[] codes = [.. rows[index].GetProperty("worstFindings")
                .EnumerateArray()
                .Select(finding => finding.GetProperty("code").GetString()!)];

            rows[index].GetProperty("band").GetString()
                .ShouldBe(wanted[index].GetProperty("band").GetString(), id);

            // Exhaustive at CRITICAL and MAJOR, the rule the tree README's §3 fixes: those two
            // severities are what RUBRIC §6 computes a band from, so they are stated whole.
            Codes(rows[index], FindingSeverity.Critical)
                .ShouldBe(Strings(wanted[index], "criticalCodes"), ignoreOrder: true, customMessage: id);
            Codes(rows[index], FindingSeverity.Major)
                .ShouldBe(Strings(wanted[index], "majorCodes"), ignoreOrder: true, customMessage: id);

            foreach (string forbidden in Strings(wanted[index], "forbiddenCodes"))
            {
                codes.ShouldNotContain(forbidden, $"{id}: {forbidden} is a misclassification of this "
                    + "row's one observation.");
            }
        }

        // And the ids the fragment says are unremarkable really are absent from the list, which is
        // what "the review list contains exactly the worsened file" means.
        foreach (string quiet in Strings(expected, "unreviewed"))
        {
            rows.Select(row => row.GetProperty("id").GetString()).ShouldNotContain(quiet);
        }
    }

    [Fact]
    public void The_run_needs_no_signature_because_every_input_is_under_the_fixture_tree()
    {
        // FS-13 §Fixtures' prepared inputs have no corpus file and no Excel oracle behind them, so
        // scoring one produces no fidelity result about anything. The exemption is decided by where
        // the documents are, under the repo the run resolved — and this repository's attestation is
        // null, which is the harder case: the exemption has to carry the run on its own, with no
        // signature standing behind it. (The committed config has recorded one since RE-1144, so
        // this arrangement is now deliberately unlike it rather than a copy of it.)
        using var repo = new FixtureRepo();

        File.ReadAllText(Path.Combine(repo.Root, "spec", "harness-config.yaml"))
            .ShouldContain("signedDate: null");

        repo.Rebaseline().ExitCode.ShouldBe(Program.ExitPass);
    }

    [Fact]
    public void Moving_the_trees_outside_the_fixture_tree_costs_the_exemption()
    {
        // The control for the row above: the same bytes under a plain oracle/ root are refused,
        // because the exemption is about where the documents are and not about what they contain. A
        // fixture-shaped tree an operator copied into a real checkout is a corpus run.
        using var repo = new FixtureRepo(oraclePath: "oracle");

        ToolRun run = repo.Rebaseline();

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("RUBRIC §12");
    }

    /// <summary>The committed fragment's root element.</summary>
    private static JsonElement Expected =>
        JsonDocument.Parse(File.ReadAllText(Absolute(Fixture + "/expected.review.json")))
            .RootElement.Clone();

    private static string[] Codes(JsonElement row, FindingSeverity severity) =>
        [.. row.GetProperty("worstFindings")
            .EnumerateArray()
            .Where(finding => string.Equals(
                finding.GetProperty("severity").GetString(),
                severity.ToString(),
                StringComparison.Ordinal))
            .Select(finding => finding.GetProperty("code").GetString()!)
            .Distinct(StringComparer.Ordinal)];

    private static string[] Strings(JsonElement element, string property) =>
        [.. element.GetProperty(property).EnumerateArray().Select(value => value.GetString()!)];

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// A temp repository whose <c>paths.oracle</c> is the committed fixture's own oracle root,
    /// copied in at its real repo-relative path.
    /// </summary>
    private sealed class FixtureRepo : IDisposable
    {
        internal FixtureRepo(string oraclePath = Fixture + "/oracle")
        {
            Root = Path.Combine(
                Path.GetTempPath(),
                "rh-rbf-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

            Write(Path.Combine(Root, "rendlio.sln"), "Microsoft Visual Studio Solution File\n");

            string version = RubricDocument.Version(TestCorpus.RepoRoot).Version!;
            Write(
                Path.Combine(Root, "docs", "RUBRIC.md"),
                "# Rendlio Acceptance Rubric (RUBRIC)\n\n**Version:** " + version
                    + " · **Status:** synthetic copy for a harness self-test\n");

            Copy(
                Absolute(Fixture + "/oracle"),
                Path.Combine(Root, oraclePath.Replace('/', Path.DirectorySeparatorChar)));

            Write(
                Path.Combine(Root, "spec", "harness-config.yaml"),
                "version: 1\n"
                    + "oracle:\n"
                    + "  build: null\n"
                    + "  channel: null\n"
                    + "  reviewRef: null\n"
                    + "fontProfiles:\n"
                    + "  - ofl-only\n"
                    + "paths:\n"
                    + "  corpus: corpus\n"
                    + "  oracle: " + oraclePath + "\n"
                    + "  runs: runs\n"
                    + "  fonts: fonts\n"
                    + "referenceDate: 2000-01-01\n"
                    // Required since RE-640; inert here, as `rebaseline` runs no RUBRIC §8 test.
                    + "release: M1\n"
                    + "rubric:\n"
                    + "  version: " + version + "\n"
                    + "  signedDate: null\n");
        }

        internal string Root { get; }

        internal ToolRun Rebaseline() =>
            TestCorpus.Run("rebaseline", "--old", OldBuild, "--new", NewBuild, "--repo-root", Root);

        internal string Report(string fileName) =>
            File.ReadAllText(Path.Combine(
                    Root,
                    "runs",
                    RebaselineReports.DirectoryName,
                    OldBuild + "__" + NewBuild,
                    fileName))
                .Replace("\r\n", "\n", StringComparison.Ordinal);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static void Copy(string source, string destination)
        {
            Directory.CreateDirectory(destination);

            foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(
                    Path.Combine(destination, Path.GetRelativePath(source, directory)));
            }

            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)));
            }
        }

        private static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(
                path,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                    .GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal)));
        }
    }
}
