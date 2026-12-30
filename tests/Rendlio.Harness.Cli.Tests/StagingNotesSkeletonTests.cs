using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>tools/corpus-mirror/new-staging-notes.ps1</c> — the typing aid RE-1276 committed so an
/// operator staging a hundred gallery templates writes four constant keys once rather than four
/// hundred times.
/// </summary>
/// <remarks>
/// <para><b>Why a test, for a script nothing runs.</b> The helper is no member of
/// <c>rendlio.sln</c>, no workflow hands it to <c>pwsh</c>, and no gate calls it — so the row-8
/// wildcard gate in <c>Rendlio.Cli.Tests.PlatformSensitivityGateTests</c> does not see it either:
/// that gate discovers its scripts from <c>.github/workflows/</c>, and a green there says nothing
/// about this file. What the helper produces, though, is an input to shipped code. It restates the
/// reader's own constants in its own source — the <c>NOTES.md</c> name, the two workbook
/// extensions, the five keys, the ordinal order — and a restatement that drifts writes a skeleton
/// the sweep reports instead of reads, after the operator has hand-written a hundred
/// <c>visual</c> lines against it. These facts are what a build can see.</para>
/// <para><b>The claim each fact holds.</b> The first runs the shipped script over a synthetic
/// staging tree and hands what it wrote to <see cref="StagingNotes"/>: the parse is the acceptance
/// <c>docs/CORPUS-INTAKE.md</c> §8.5 names, and it also pins which files get a block — the
/// <c>.xls</c> and <c>.xlsb</c> FS-13 §Scope excludes get none. The second drives a real
/// <c>harness intake --staging</c> off a skeleton no hand touched. The rest hold the three
/// refusals, and the last reads the script as text so that a drift in the two constants it restates
/// is caught on a box with no PowerShell at all.</para>
/// <para><b>What none of them reaches.</b> <c>-Publishable no</c> — the acquisition's own
/// setting — resolves its <c>-PermissionRef</c> inside the confidential legal store when the run is
/// on the machine <c>spec/harness-config.yaml</c> registers, and inside the repository everywhere
/// else. That branch is therefore machine-dependent by design and has no override hook, so a test
/// asserting either outcome would pass on one box and fail on the other. Every run below passes
/// <c>-Publishable yes</c>, whose evidence root is the repository on every machine. The
/// <c>no</c> branch's consequence — the tier — is held by
/// <see cref="StagingSweepTests"/> against the reader, which is where it is decided.</para>
/// </remarks>
public sealed class StagingNotesSkeletonTests
{
    /// <summary>The helper, repo-relative and forward-slashed as the documentation spells it.</summary>
    private const string Script = "tools/corpus-mirror/new-staging-notes.ps1";

    /// <summary>A committed file every checkout has, standing in for the operator's own record.</summary>
    private const string EvidenceOnRecord = "legal/permissions/README.md";

    /// <summary>The origin line a gallery batch carries, per <c>docs/CORPUS-INTAKE.md</c> §8.5.</summary>
    private const string Origin =
        "Microsoft Excel template gallery, saved through the New pane by the operator";

    /// <summary>
    /// How long the child gets. It enumerates a handful of files and writes one small document, so
    /// this is a diagnosis and not a measurement of anything. One minute was too short for it once, with
    /// the computer at work.
    /// </summary>
    private const int PatienceMilliseconds = 600_000;

    /// <summary>
    /// The skeleton the helper writes is one the sweep's reader reads without a finding — and it
    /// names every workbook in the tree, in the reader's own order, and nothing else.
    /// </summary>
    /// <remarks>
    /// Ordinal order is the load-bearing half: <c>Budget.xlsx</c> sorts before <c>apple.xlsx</c>
    /// because <c>B</c> is 0x42 and <c>a</c> is 0x61, and a helper that ordered its blocks the way
    /// the host's culture would give one staging tree two skeletons
    /// (<c>docs/DEVELOPMENT.md</c> §6 checklist row 2). The <c>.xls</c> and <c>.xlsb</c> are
    /// there because FS-13 §Scope excludes both: a block naming one would be a note about a file
    /// the sweep never screens.
    /// </remarks>
    [Fact]
    public void The_skeleton_the_helper_writes_is_one_the_sweep_reads_without_a_finding()
    {
        using var corpus = new TestCorpus();
        corpus.Stage("Budget.xlsx", []);
        corpus.Stage("Zebra.XLSX", []);
        corpus.Stage("apple.xlsx", []);
        corpus.Stage("sub/nested.xlsm", []);
        corpus.Stage("legacy.xls", []);
        corpus.Stage("legacy.xlsb", []);
        corpus.Stage("PROVENANCE.md", []);

        Run(corpus.StagingRoot, EvidenceOnRecord).ShouldContain("4 blocks written");

        StagingNotes.Result read = StagingNotes.Load(corpus.StagingRoot);

        read.Findings.ShouldBeEmpty();
        IReadOnlyList<StagingNote> notes = read.Notes.ShouldNotBeNull();

        // Ordinal, forward-slashed, and only the two extensions the reader calls a workbook.
        notes.Select(note => note.File).ShouldBe(
            ["Budget.xlsx", "Zebra.XLSX", "apple.xlsx", "sub/nested.xlsm"]);

        foreach (StagingNote note in notes)
        {
            note.Origin.ShouldBe(Origin);
            note.PermissionRef.ShouldBe(EvidenceOnRecord);
            note.Publishable.ShouldBeTrue();
            note.Locale.ShouldBe("fr-FR");

            // The one key the helper leaves for a person. An empty `visual` reads back as null
            // rather than as a finding, which is what makes the skeleton a legal document to sweep
            // and a useless one to sweep before the operator has been through it.
            note.Visual.ShouldBeNull();
        }
    }

    /// <summary>
    /// A skeleton no hand has touched drives a real <c>harness intake --staging</c> to a clean
    /// pass — every staged workbook screened, none un-triaged, no heading naming nothing.
    /// </summary>
    /// <remarks>
    /// The exit code carries both failures §8.5 warns about: a staged workbook with no note is
    /// refused at step 1, and a note naming a file that is not there adds a refuse row of its own,
    /// so either one moves the run off <see cref="Program.ExitPass"/>. The string assertion names
    /// the second explicitly, because that is the one a rename between writing the notes and
    /// running the sweep produces.
    /// </remarks>
    [Fact]
    public void A_skeleton_no_hand_touched_drives_a_real_sweep_to_a_clean_pass()
    {
        using var corpus = new TestCorpus();
        corpus.Stage("Simple invoice1.xlsx", HostileFileFactory.BuildBenign());
        corpus.Stage("Household budget1.xlsx", HostileFileFactory.BuildBenign());

        Run(corpus.StagingRoot, EvidenceOnRecord).ShouldContain("2 blocks written");

        ToolRun run = corpus.Sweep("--report", corpus.ReportPath);

        run.ExitCode.ShouldBe(
            Program.ExitPass,
            $"the helper's own skeleton did not sweep clean.\nstdout:\n{run.Stdout}\n"
                + $"stderr:\n{run.Stderr}");

        run.Stdout.ShouldContain("admit Household budget1.xlsx");
        run.Stdout.ShouldContain("admit Simple invoice1.xlsx");
        run.Stdout.ShouldNotContain("is not in the staging tree");
    }

    /// <summary>
    /// A <c>NOTES.md</c> that is already there is never overwritten — its <c>visual</c> lines are
    /// hand-written and exist in one copy.
    /// </summary>
    [Fact]
    public void The_helper_refuses_to_overwrite_a_notes_file_that_is_already_there()
    {
        using var corpus = new TestCorpus();
        corpus.Stage("Budget.xlsx", []);

        const string Hand = "## Budget.xlsx\norigin: a\npermissionRef: b\npublishable: no\n"
            + "locale: en-US\nvisual: the one line no tool can write again\n";
        corpus.StageNotes(Hand);

        Failure(corpus.StagingRoot, EvidenceOnRecord).ShouldContain("already exists");

        File.ReadAllText(Path.Combine(corpus.StagingRoot, StagingNotes.FileName))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .ShouldBe(Hand);
    }

    /// <summary>
    /// A <c>-PermissionRef</c> naming nothing is refused before a block is written. The script
    /// authors no evidence, and <c>docs/CORPUS-INTAKE.md</c> §1 is flat about it.
    /// </summary>
    /// <remarks>
    /// Both arms are the same refusal: a reference to a record nobody wrote, and one that escapes
    /// the evidence root to point at a real file somewhere else. The second is the reason the check
    /// is a containment test rather than a <c>File.Exists</c>.
    /// </remarks>
    [Theory]
    [InlineData("legal/permissions/no-such-record.md")]
    [InlineData("../legal/permissions/README.md")]
    public void The_helper_refuses_a_permission_reference_that_names_nothing(string reference)
    {
        using var corpus = new TestCorpus();
        corpus.Stage("Budget.xlsx", []);

        Failure(corpus.StagingRoot, reference).ShouldContain("names no file");

        File.Exists(Path.Combine(corpus.StagingRoot, StagingNotes.FileName)).ShouldBeFalse();
    }

    /// <summary>
    /// A staging tree with no workbook gets no file at all: a <c>NOTES.md</c> holding no block is
    /// one the sweep reports as holding nothing triaged, so writing one would turn a staging
    /// mistake into a triage finding.
    /// </summary>
    [Fact]
    public void The_helper_refuses_a_staging_tree_with_no_workbook()
    {
        using var corpus = new TestCorpus();
        corpus.Stage("PROVENANCE.md", []);

        Failure(corpus.StagingRoot, EvidenceOnRecord).ShouldContain("No .xlsx or .xlsm");

        File.Exists(Path.Combine(corpus.StagingRoot, StagingNotes.FileName)).ShouldBeFalse();
    }

    /// <summary>
    /// The two constants the helper restates in its own source are the reader's own — read as text,
    /// so this holds on a box with no PowerShell and catches the drift the runs above would only
    /// catch where they can run.
    /// </summary>
    [Fact]
    public void The_helpers_restated_constants_are_the_readers_own()
    {
        string source = File.ReadAllText(
            Path.Combine(TestCorpus.RepoRoot, Script.Replace('/', Path.DirectorySeparatorChar)));

        Match name = Regex.Match(source, """\$NotesFileName\s*=\s*'(?<name>[^']+)'""");
        name.Success.ShouldBeTrue($"{Script} no longer declares a $NotesFileName to compare.");
        name.Groups["name"].Value.ShouldBe(StagingNotes.FileName);

        // Every `key: value` line the skeleton writes, in the order it writes them. The heading and
        // the prose of the preamble match nothing here: a key is letters hard against the quote and
        // a colon hard against the key.
        string[] keys = [.. Regex
            .Matches(source, """\$lines\.Add\(['"](?<key>[A-Za-z]+):""")
            .Select(match => match.Groups["key"].Value)];

        keys.ShouldBe(StagingNotes.Keys);
    }

    /// <summary>Runs the helper and returns its stdout, failing the test if it refuses.</summary>
    /// <param name="stagingRoot">The tree to enumerate.</param>
    /// <param name="permissionRef">The evidence reference to write onto every block.</param>
    /// <returns>Everything the child wrote to stdout.</returns>
    private static string Run(string stagingRoot, string permissionRef)
    {
        (int exitCode, string stdout, string stderr) = Invoke(stagingRoot, permissionRef);

        exitCode.ShouldBe(0, $"{Script} refused.\nstdout:\n{stdout}\nstderr:\n{stderr}");
        return stdout;
    }

    /// <summary>Runs the helper expecting a refusal, and returns what it refused with.</summary>
    /// <param name="stagingRoot">The tree to enumerate.</param>
    /// <param name="permissionRef">The evidence reference to write onto every block.</param>
    /// <returns>Everything the child wrote to stderr.</returns>
    private static string Failure(string stagingRoot, string permissionRef)
    {
        (int exitCode, string stdout, string stderr) = Invoke(stagingRoot, permissionRef);

        exitCode.ShouldNotBe(0, $"{Script} wrote a skeleton it should have refused.\n{stdout}");
        return stderr;
    }

    /// <summary>
    /// Runs the shipped helper as a <c>pwsh</c> child. A box without PowerShell 7 cannot run the
    /// instrument the procedure tells the operator to run either, so this fails rather than
    /// skipping — the precedent is <c>Rendlio.Layout.Tests.ColumnFitToolTests</c>.
    /// </summary>
    /// <param name="stagingRoot">The tree to enumerate.</param>
    /// <param name="permissionRef">The evidence reference to write onto every block.</param>
    /// <returns>The exit code and both pipes.</returns>
    private static (int ExitCode, string Stdout, string Stderr) Invoke(
        string stagingRoot,
        string permissionRef)
    {
        var startInfo = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = TestCorpus.RepoRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(
            Path.Combine(TestCorpus.RepoRoot, Script.Replace('/', Path.DirectorySeparatorChar)));
        startInfo.ArgumentList.Add("-Staging");
        startInfo.ArgumentList.Add(stagingRoot);
        startInfo.ArgumentList.Add("-Origin");
        startInfo.ArgumentList.Add(Origin);
        startInfo.ArgumentList.Add("-PermissionRef");
        startInfo.ArgumentList.Add(permissionRef);
        startInfo.ArgumentList.Add("-Locale");
        startInfo.ArgumentList.Add("fr-FR");
        startInfo.ArgumentList.Add("-Publishable");
        startInfo.ArgumentList.Add("yes");

        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start 'pwsh'.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                $"pwsh is not on PATH, so {Script} cannot be run here — and neither can the "
                    + "operator run it, which is what docs/CORPUS-INTAKE.md §8.5 tells them to do. "
                    + "Install PowerShell 7 rather than deleting this test.",
                exception);
        }

        using (process)
        {
            // Both pipes are handed to a reader BEFORE the wait: draining them in turn is the
            // redirect-deadlock shape, and a child that hangs hangs the TEST HOST.
            Task<string> outDrain = process.StandardOutput.ReadToEndAsync();
            Task<string> errDrain = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(PatienceMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail(
                    $"{Script} did not exit within {PatienceMilliseconds} ms and was killed. It "
                        + "enumerates a handful of files and writes one document, so the ceiling is "
                        + "a diagnosis rather than a measurement.");
            }

            return (
                process.ExitCode,
                outDrain.GetAwaiter().GetResult(),
                errDrain.GetAwaiter().GetResult());
        }
    }
}
