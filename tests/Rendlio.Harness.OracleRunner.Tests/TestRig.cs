using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>One scripted answer from the fake rig.</summary>
/// <param name="Outcome">What the attempt reports.</param>
/// <param name="Detail">The <c>{comError}</c> text, when it failed.</param>
/// <param name="WritesPdf">
/// Whether the attempt writes the destination file. Separated from <see cref="Outcome"/> on purpose:
/// Excel can return without throwing and without having written anything, and the runner has to
/// notice.
/// </param>
internal sealed record ScriptedAttempt(ExportOutcome Outcome, string Detail, bool WritesPdf)
{
    /// <summary>An attempt that produces the PDF.</summary>
    internal static ScriptedAttempt Exported { get; } = new(ExportOutcome.Exported, "", true);

    /// <summary>An attempt that hangs — FS-13 §2.2 rule 1's retry trigger.</summary>
    internal static ScriptedAttempt TimedOut { get; } = new(ExportOutcome.TimedOut, "hung", false);

    /// <summary>An attempt Excel refused.</summary>
    /// <param name="detail">What Excel said.</param>
    /// <returns>The scripted answer.</returns>
    internal static ScriptedAttempt Failed(string detail) => new(ExportOutcome.Failed, detail, false);

    /// <summary>No PDF, and nothing Excel said about the workbook.</summary>
    /// <param name="detail">What failed.</param>
    /// <returns>The attempt.</returns>
    internal static ScriptedAttempt NoAnswer(string detail) => new(ExportOutcome.NoAnswer, detail, false);

    /// <summary>
    /// An attempt that found the Excel behind it gone — the outcome RE-1278 measured 607 times
    /// against one death.
    /// </summary>
    /// <remarks>
    /// The default detail is the message the registered rig actually produced, so an assertion over
    /// what a run recorded reads as the log an operator would see rather than as a placeholder.
    /// </remarks>
    internal static ScriptedAttempt RigLost { get; } = new(
        ExportOutcome.RigLost,
        "The RPC server is unavailable. (0x800706BA)",
        false);
}

/// <summary>
/// An <see cref="IOracleRig"/> that answers from a script, so FS-13 §2.2 rule 1's retry policy can be
/// driven on any machine.
/// </summary>
/// <remarks>
/// It records every call in order, which is what the retry assertions actually check: that a hang
/// costs a restart and exactly one more attempt, that a refusal costs neither, and that the run moves
/// on to the next file either way.
/// </remarks>
internal sealed class FakeRig : IOracleRig
{
    private readonly Queue<ScriptedAttempt> _script;
    private bool _disposed;

    internal FakeRig(RigState state, params ScriptedAttempt[] script)
    {
        State = state;
        _script = new Queue<ScriptedAttempt>(script);
    }

    /// <inheritdoc/>
    public RigState State { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// Whatever <see cref="SheetPages"/> was set to, and only for an attempt that wrote a PDF —
    /// the production edge clears it on every other outcome, and a fake that kept answering would
    /// let a sidecar assertion pass over a reading the rig never took.
    /// </remarks>
    public IReadOnlyList<OracleSheetPages>? LastSheetPages { get; private set; }

    /// <summary>What the next successful export reports for its worksheets, or null for a v1.</summary>
    internal IReadOnlyList<OracleSheetPages>? SheetPages { get; set; }

    /// <summary>Every call, in order: <c>export &lt;id&gt;</c>, <c>restart</c>, <c>dispose</c>.</summary>
    internal List<string> Calls { get; } = [];

    /// <summary>What each attempt was told about its workbook, in order.</summary>
    internal List<ExportConditions> Conditions { get; } = [];

    /// <summary>How many restarts succeed before every later one fails; -1 for unlimited.</summary>
    internal int RestartsBeforeFailure { get; set; } = -1;

    /// <inheritdoc/>
    public ExportAttempt Export(
        string workbookPath,
        string pdfPath,
        ExportConditions conditions,
        TimeSpan timeout)
    {
        Calls.Add("export " + Path.GetFileNameWithoutExtension(pdfPath));
        Conditions.Add(conditions);

        // An exhausted script is a test that scripted fewer attempts than the runner made — the very
        // thing these assertions are about — so it fails loudly rather than defaulting to success.
        ScriptedAttempt scripted = _script.Count > 0
            ? _script.Dequeue()
            : ScriptedAttempt.Failed("the script ran out of attempts");

        LastSheetPages = null;

        if (scripted.WritesPdf)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(pdfPath)!);
            File.WriteAllBytes(pdfPath, Encoding.UTF8.GetBytes("%PDF-1.7 " + Path.GetFileName(workbookPath)));
        }

        if (scripted.Outcome == ExportOutcome.Exported)
        {
            LastSheetPages = SheetPages;
        }

        return new ExportAttempt(scripted.Outcome, scripted.Detail);
    }

    /// <inheritdoc/>
    public string? Restart()
    {
        Calls.Add("restart");

        if (RestartsBeforeFailure < 0)
        {
            return null;
        }

        // Held at zero once reached rather than counted past it, where -1 would read as unlimited
        // and every restart after the first failure would quietly succeed: this count is a rig
        // that stays down once it has gone down.
        if (RestartsBeforeFailure == 0)
        {
            return "Excel would not start";
        }

        RestartsBeforeFailure--;
        return null;
    }

    /// <summary>
    /// Records the reap, once. Idempotent because the tool disposes the rig it was handed AND the
    /// test holds it in a <c>using</c>, and a doubled entry would make the call log — which is what
    /// the retry assertions read — a fact about the test rather than about the runner.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Calls.Add("dispose");
    }
}

/// <summary>A <see cref="TimeProvider"/> that answers one instant, so a sidecar's timestamp is data.</summary>
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>
/// A throwaway repo and corpus in the FS-13 §1.2 shape, plus the invocation that runs over them.
/// </summary>
/// <remarks>
/// A temp repo rather than the real one because the real tree has no corpus and no oracle tree to
/// export into (FS-13 §1.1: both are fetched, not committed), and every export assertion needs
/// both. The committed <c>spec/harness-config.yaml</c> has pinned a build since RE-1143 registered
/// the rig on 2026-11-27, so the pin is no longer what stands in the way. The
/// directory name carries a GUID because <c>/tmp</c> is shared between several runs and several
/// test hosts at once, and a predictable path is a path another process truncates mid-assertion.
/// </remarks>
internal sealed class TestRepo : IDisposable
{
    /// <summary>The build the temp config pins — FS-13 §2.3's own worked example.</summary>
    internal const string PinnedBuild = "16.0.19029.20144";

    /// <summary>The channel the temp config pins.</summary>
    internal const string PinnedChannel = "MEC";

    /// <summary>The <c>docs/ops/rebaseline-log.md</c> entry the temp config's pin cites.</summary>
    /// <remarks>
    /// FS-13 §2.4 step 5: a pinned build names the review that authorised it, and
    /// <c>HarnessConfigReader</c> resolves the citation on every run — including the runner's, which
    /// reads the same configuration. A temp repo that pins a build therefore writes a log too.
    /// </remarks>
    private const string ReviewEntry = "RB-0001";

    private const string LogTemplate = """
        # Oracle re-baseline log — synthetic

        ## Entries

        | Entry | Date | From build | To build | Files reviewed | Outcome | Reviewers | Tracker |
        |---|---|---|---|---|---|---|---|
        | RB-0001 | 2026-03-01 | — | {BUILD}-{CHANNEL} | 0 | accepted | a synthetic reviewer | RE-646 |
        """;

    private const string ConfigTemplate = """
        version: 1
        oracle:
          build: {BUILD}
          channel: {CHANNEL}
          reviewRef: {REVIEWREF}
        fontProfiles:
          - ms-fonts
          - ofl-only
        paths:
          corpus: corpus
          oracle: oracle
          runs: runs
          fonts: fonts
        referenceDate: 2000-01-01
        release: M1
        rubric:
          version: 1.0.0
          signedDate: null
        """;

    /// <param name="build">The build the config pins, or null for an unpinned rig.</param>
    /// <param name="channel">The channel beside it.</param>
    /// <param name="confidentialMachine">
    /// The machine this repo's <c>confidentialRunner</c> block registers as FS-13 §1.6's store, or
    /// null for a repo that declares none — which is every caller but
    /// <c>ConfidentialStorePlanTests</c>. The store itself is created as a SIBLING of the repo root,
    /// because §1.6's store lives outside every checkout.
    /// </param>
    internal TestRepo(
        string? build = PinnedBuild,
        string? channel = PinnedChannel,
        string? confidentialMachine = null)
    {
        string stem = "or-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        Root = Path.Combine(Path.GetTempPath(), stem);
        Directory.CreateDirectory(Path.Combine(Root, "spec"));
        Write(Path.Combine(Root, "rendlio.sln"), "Microsoft Visual Studio Solution File\n");

        if (confidentialMachine is not null)
        {
            Store = new ConfidentialStore(Path.Combine(Path.GetTempPath(), stem + "-store"));
            Directory.CreateDirectory(Store.Corpus);
        }

        bool pinned = build is not null && channel is not null;
        if (pinned)
        {
            Write(
                Path.Combine(Root, "docs", "ops", "rebaseline-log.md"),
                LogTemplate
                        .Replace("{BUILD}", build!, StringComparison.Ordinal)
                        .Replace("{CHANNEL}", channel!, StringComparison.Ordinal)
                    + "\n");
        }

        Write(
            Path.Combine(Root, "spec", "harness-config.yaml"),
            ConfigTemplate
                    .Replace("{BUILD}", build ?? "null", StringComparison.Ordinal)
                    .Replace("{CHANNEL}", channel ?? "null", StringComparison.Ordinal)
                    .Replace("{REVIEWREF}", pinned ? ReviewEntry : "null", StringComparison.Ordinal)
                + "\n"

                // Quoted, because a %TEMP% path on Windows carries backslashes and YAML's plain
                // style would read a `\t` in one as an escape nobody wrote.
                + (Store is null || confidentialMachine is null
                    ? string.Empty
                    : "confidentialRunner:\n"
                        + "  machine: " + confidentialMachine + "\n"
                        + "  store: \"" + Store.Root.Replace('\\', '/') + "\"\n"));
    }

    /// <summary>
    /// A repo carrying the COMMITTED configuration instead of a synthetic one: this checkout's
    /// <c>spec/harness-config.yaml</c> and the <c>docs/ops/rebaseline-log.md</c> its pin cites,
    /// copied into a temp root that has no corpus.
    /// </summary>
    /// <returns>The repo, for the caller to dispose.</returns>
    /// <remarks>
    /// <para>For the one row whose subject is the committed pin rather than a rule about pins. The
    /// synthetic config above cannot serve it — a pin this suite wrote is a pin this suite would
    /// still resolve after the committed one was dropped — and this checkout's own root cannot
    /// either, because the row's other half is that there is no corpus, and nothing guarantees that:
    /// the rig fetches one (FS-13 §1.1) and the <c>tools/oracle-probe</c> drivers that write at
    /// §1.2's probe tier leave one behind — <c>fs02-probe-inputs.ps1</c> and
    /// <c>fs19-open-rows.ps1</c> today. A copy holds both halves at once.</para>
    /// <para>Only those two files, because <c>HarnessConfigReader.Load</c> is the whole of what the
    /// runner reads from a repo root. A runner that came to read more would stop with a different
    /// message, which is a visible failure rather than a quiet one.</para>
    /// </remarks>
    internal static TestRepo WithCommittedConfig()
    {
        // Unpinned, so the synthetic constructor writes no re-baseline log to be overwritten; both
        // committed files then arrive together and neither is a blend of the two sources.
        var repo = new TestRepo(build: null, channel: null);

        string committed = File.ReadAllText(
            Path.Combine(CommittedRepoRoot, "spec", "harness-config.yaml"));

        // Self-check, the twin of CommittedConfigRepo's. This copies the config unchanged, so the
        // temp root means "no corpus" only while paths.corpus stays relative: an absolute value
        // would resolve back out at whatever this box has, and the half of the row that says there
        // is no corpus would stop being this repo's to hold — the very coupling the row was moved
        // off the live root to break.
        committed.ShouldContain(
            "  corpus: corpus",
            customMessage: "spec/harness-config.yaml no longer sets paths.corpus to a relative "
                + "path, so a temp root no longer guarantees the absence this row asserts.");

        File.WriteAllText(Path.Combine(repo.Root, "spec", "harness-config.yaml"), committed);

        // The log travels with the config: the committed pin cites the entry that reviewed it and
        // the reader resolves that citation on every run (FS-13 §2.4 step 5), so a repo carrying the
        // pin without the register would stop at a missing entry instead of at the corpus.
        Directory.CreateDirectory(Path.Combine(repo.Root, "docs", "ops"));
        File.Copy(
            Path.Combine(CommittedRepoRoot, "docs", "ops", "rebaseline-log.md"),
            Path.Combine(repo.Root, "docs", "ops", "rebaseline-log.md"));

        return repo;
    }

    /// <summary>The temp repo root.</summary>
    internal string Root { get; }

    /// <summary>
    /// This checkout's root, walked up from the test assembly rather than taken from a compile-time
    /// source path, which CI's deterministic-path rewriting erases.
    /// </summary>
    internal static string CommittedRepoRoot { get; } = LocateRepoRoot();

    /// <summary>The registered store, or null for a repo that declares none.</summary>
    internal ConfidentialStore? Store { get; }

    /// <summary>The corpus root inside it.</summary>
    internal string CorpusRoot => Path.Combine(Root, "corpus");

    /// <summary>The oracle root inside it.</summary>
    internal string OracleRoot => Path.Combine(Root, "oracle");

    /// <summary>The pinned baseline's tree.</summary>
    internal string Tree => Path.Combine(OracleRoot, PinnedBuild + "-" + PinnedChannel);

    /// <summary>The pinned baseline.</summary>
    internal static OracleBaseline Baseline { get; } = new(PinnedBuild, PinnedChannel);

    /// <summary>
    /// A registered rig's regional settings (FS-13 §2.1), in the shape <c>rig-state</c> reads them.
    /// </summary>
    /// <remarks>
    /// The operator's own machine prints <c>9-11-26</c> where an invariant engine prints
    /// <c>9/11/26</c>, which is the divergence the block exists to record — so the literal here is a
    /// hyphen-separated short date rather than the one a test author would reach for, and a sidecar
    /// assertion that passed under either would not be asserting anything.
    /// </remarks>
    internal static OracleRegionalSettings Regional { get; } = new(
        "M-d-yy",
        "dddd, MMMM d, yyyy",
        "h:mm tt",
        "-",
        ":",
        ",",
        "$",
        ".",
        ",",
        "00000409");

    /// <summary>
    /// The machine facts a fake rig reports.
    /// </summary>
    /// <remarks>
    /// The palette hash is computed, because this project owns that form. The font-list hash is a
    /// literal: its form is <c>tools/font-profiles</c>' and is taken over a DIRECTORY of font files,
    /// which a fake rig has no business creating — <c>OracleHashesTests</c> pins the delegation and
    /// <c>font-profiles.Tests</c> pins the form itself. What the sidecar assertions here need is a
    /// well-formed digest, and that is what this is.
    /// </remarks>
    internal static RigState State { get; } = new(new RigMachineState(
        "RIG-01",
        @"C:\Windows\Fonts",
        "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
        OracleHashes.ResolvedPalette(LightThemePalette()),
        Regional));


    /// <summary>FS-01 §6.7.2's 14 pinned constants, which are the Windows 11 light-theme palette.</summary>
    /// <returns>Every name of <see cref="OracleHashes.PalettePins"/> mapped to its sRGB.</returns>
    internal static Dictionary<string, string> LightThemePalette() => new(StringComparer.Ordinal)
    {
        ["window"] = "FFFFFF",
        ["windowText"] = "000000",
        ["btnFace"] = "F0F0F0",
        ["btnShadow"] = "A0A0A0",
        ["highlight"] = "0078D4",
        ["grayText"] = "6D6D6D",
        ["infoBk"] = "FFFFE1",
        ["infoText"] = "000000",
        ["menuText"] = "000000",
        ["3dDkShadow"] = "696969",
        ["hotLight"] = "0066CC",
        ["captionText"] = "000000",
        ["menuHighlight"] = "0078D4",
        ["appWorkspace"] = "ABABAB",
    };

    /// <summary>Writes one corpus entry with a workbook in it.</summary>
    /// <param name="tier"><c>public</c> or <c>confidential</c>.</param>
    /// <param name="id">The corpus id, which is also the directory name.</param>
    /// <param name="workbookName">
    /// Which of FS-13's two workbook spellings to write — <c>workbook.xlsx</c> (§1.2's layout block)
    /// or <c>workbook.xlsm</c> (§2.2 rule 2). Defaults to the former.
    /// </param>
    /// <returns>This, so calls chain.</returns>
    internal TestRepo WithEntry(string tier, string id, string? workbookName = null)
    {
        string directory = Path.Combine(CorpusRoot, tier, id);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(
            Path.Combine(directory, workbookName ?? CorpusScanner.WorkbookFileName),
            Encoding.UTF8.GetBytes("not a real workbook, and nothing here parses one: " + id));
        return this;
    }

    /// <summary>
    /// Writes an entry into the registered store's confidential tier — the one place a <c>CNF-</c>
    /// entry can be and still be queued (FS-13 §1.2's store layout).
    /// </summary>
    /// <param name="id">The corpus id.</param>
    /// <returns>This, so calls chain.</returns>
    /// <exception cref="InvalidOperationException">This repo registered no store.</exception>
    internal TestRepo WithStoreEntry(string id)
    {
        if (Store is null)
        {
            throw new InvalidOperationException(
                "this repo declares no confidentialRunner block — pass a machine name.");
        }

        string directory = Path.Combine(Store.Corpus, CorpusScanner.ConfidentialTierDirectory, id);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(
            Path.Combine(directory, CorpusScanner.WorkbookFileName),
            Encoding.UTF8.GetBytes("not a real workbook, and nothing here parses one: " + id));
        return this;
    }

    /// <summary>Writes an already-exported oracle for an id, so the backlog leaves it alone.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="baseline">Which tree to write it into; the pinned one by default.</param>
    /// <returns>This, so calls chain.</returns>
    internal TestRepo WithOracle(string id, OracleBaseline? baseline = null)
    {
        OracleBaseline target = baseline ?? Baseline;
        string tree = Path.Combine(OracleRoot, target.Directory);
        Directory.CreateDirectory(tree);

        byte[] pdf = Encoding.UTF8.GetBytes("%PDF-1.7 " + id);
        File.WriteAllBytes(Path.Combine(tree, id + ".pdf"), pdf);

        var record = new OracleRecord(
            id,
            Sha256(Encoding.UTF8.GetBytes("input " + id)),
            target.Build,
            target.Channel,
            new DateTimeOffset(2026, 8, 29, 10, 0, 0, TimeSpan.Zero),
            State.MachineName,
            Sha256(pdf),
            State.FontListHash,
            State.ResolvedPaletteHash);

        Write(Path.Combine(tree, id + ".oracle.json"), record.ToJson());
        return this;
    }

    /// <summary>Lower-case hex SHA-256 of some bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The 64-character digest.</returns>
    internal static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Runs the tool in-process over this repo.</summary>
    /// <param name="rig">The fake rig factory, or null to take the real Windows path.</param>
    /// <param name="clock">The clock, or null for a fixed one.</param>
    /// <param name="args">Arguments after the verb-and-repo-root pair this adds.</param>
    /// <returns>The exit code and the bytes.</returns>
    internal RunnerRun Run(RigFactory? rig, TimeProvider? clock, params string[] args) =>
        RunOn(machineName: null, rig, clock, args);

    /// <summary>Runs the tool in-process over this repo, on a named machine.</summary>
    /// <param name="machineName">
    /// The machine the run is told it is on, for FS-13 §1.6's mode decision, or null for a public
    /// run on every box — which is what <see cref="Run"/> passes, and why every other row in this
    /// suite is machine-independent.
    /// </param>
    /// <param name="rig">The fake rig factory, or null to take the real Windows path.</param>
    /// <param name="clock">The clock, or null for a fixed one.</param>
    /// <param name="args">Arguments after the verb-and-repo-root pair this adds.</param>
    /// <returns>The exit code and the bytes.</returns>
    /// <remarks>
    /// A name of its own rather than an overload of <see cref="Run"/> with the machine in the
    /// middle: with a <c>params</c> tail, <c>Run(rig, null, "plan")</c> binds the verb to the
    /// machine-name parameter and passes no arguments at all — which is not a compile error and not
    /// a run that does anything either.
    /// </remarks>
    internal RunnerRun RunOn(
        string? machineName,
        RigFactory? rig,
        TimeProvider? clock,
        params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(
            [.. args, "--repo-root", Root],
            stdout,
            stderr,
            Root,
            rig,
            clock ?? new FixedClock(new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero)),
            machineState: null,
            machineName);

        return new RunnerRun(exit, Normalise(stdout), Normalise(stderr));
    }

    public void Dispose()
    {
        // The store first: it is a sibling of the root rather than a child, so deleting the root
        // alone would leave it behind.
        foreach (string tree in Store is null ? new[] { Root } : [Store.Root, Root])
        {
            try
            {
                Directory.Delete(tree, recursive: true);
            }
            catch (IOException)
            {
                // A leaked handle on a temp tree is not worth failing a suite over; the OS reclaims it.
            }
            catch (UnauthorizedAccessException)
            {
            }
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

    private static string Normalise(StringWriter writer) =>
        writer.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string LocateRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}

/// <summary>One in-process run of the tool, and everything it wrote.</summary>
/// <param name="ExitCode">The code <see cref="Program.Run"/> returned.</param>
/// <param name="Stdout">Everything written to stdout, LF-normalised.</param>
/// <param name="Stderr">Everything written to stderr, LF-normalised.</param>
internal sealed record RunnerRun(int ExitCode, string Stdout, string Stderr)
{
    /// <summary>The stderr lines, empties dropped.</summary>
    internal string[] StderrLines =>
        [.. Stderr.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];

    /// <summary>The HRN codes on stderr, in the order they were written.</summary>
    internal string[] Codes =>
        [.. StderrLines
            .Where(line => line.StartsWith("HRN", StringComparison.Ordinal) && line.Length > 6)
            .Select(line => line[..6])];
}
