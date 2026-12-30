using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Tools.FontProfiles;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>One in-process run of the tool, and everything it wrote.</summary>
/// <param name="ExitCode">The code <see cref="Program.Run"/> returned.</param>
/// <param name="Stdout">Everything written to stdout, LF-normalised.</param>
/// <param name="Stderr">Everything written to stderr, LF-normalised.</param>
internal sealed record ToolRun(int ExitCode, string Stdout, string Stderr)
{
    /// <summary>The stderr lines, empties dropped — one per diagnostic.</summary>
    internal string[] StderrLines =>
        [.. Stderr.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];

    /// <summary>The HRN codes on stderr, in the order they were written.</summary>
    internal string[] Codes =>
        [.. StderrLines
            .Where(line => line.StartsWith("HRN", StringComparison.Ordinal) && line.Length > 6)
            .Select(line => line[..6])];
}

/// <summary>
/// A temporary corpus tree in the FS-13 §1.2 shape, plus the invocation that validates it.
/// </summary>
/// <remarks>
/// <para>Temp trees rather than committed ones for everything except the one committed fixture: the
/// corpus is not in this repo and never will be (FS-13 §1.1), so a suite that needed real corpus
/// files could not run at all. What a temp tree buys beyond that is rule 2 — the recorded hash has
/// to match bytes that exist, and only a test that writes the bytes can vary one against the
/// other.</para>
/// <para>The directory name carries a GUID because <c>/tmp</c> is shared: several runs and several
/// test hosts run this repo's suites at once, and a predictable path is a path another process
/// truncates halfway through an assertion.</para>
/// </remarks>
internal sealed class TestCorpus : IDisposable
{
    private const string ValidSidecarTemplate = """
        id: {ID}
        title: quarterly-invoice-fr
        source:
          kind: synthetic
          origin: authored for this test
        sha256: {SHA256}
        sizeClass: {SIZECLASS}
        locale: fr-FR
        features:
        {FEATURES}
        smoke: false
        addedDate: 2026-03-14
        notes: null
        """;

    internal TestCorpus()
    {
        Root = Path.Combine(Path.GetTempPath(), "rh-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(Root);
    }

    /// <summary>The corpus root — the directory holding <c>public/</c> and <c>confidential/</c>.</summary>
    internal string Root { get; }

    /// <summary>
    /// The real repo root. The tool reads <c>spec/harness-config.yaml</c> and
    /// <c>spec/features.yaml</c> from it, so these tests exercise the committed pins rather than
    /// stand-ins for them.
    /// </summary>
    internal static string RepoRoot { get; } = LocateRepoRoot();

    /// <summary>
    /// The committed files the harness reads before it needs a font, in a folder without the fonts.
    /// </summary>
    /// <remarks>
    /// <c>fonts/</c> is git-ignored, and a machine that has bound a profile passes the gate at which a
    /// fresh clone stops. A row about what the committed files answer asks here, where the answer is the
    /// same on every machine.
    /// </remarks>
    /// <returns>The folder, inside this corpus' own.</returns>
    internal string CheckoutWithoutFonts()
    {
        string checkout = Path.Combine(Root, "checkout");
        foreach (string file in (string[])
        [
            "spec/harness-config.yaml", "spec/features.yaml", "docs/RUBRIC.md", "docs/ops/rebaseline-log.md",
            .. FontProfile.All.Select(FontProfile.LockPath),
        ])
        {
            string target = Path.Combine(checkout, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(RepoRoot, file), target);
        }

        return checkout;
    }

    /// <summary>A sidecar that satisfies every rule of §1.3, for the caller to break one field of.</summary>
    /// <param name="id">The corpus id, which must equal the entry directory's name.</param>
    /// <param name="sha256">The recorded hash.</param>
    /// <param name="sizeClass">The declared §1.4 band.</param>
    /// <param name="features">Feature ids; all must be in <c>spec/features.yaml</c>.</param>
    /// <returns>The sidecar text.</returns>
    internal static string ValidSidecar(
        string id,
        string sha256,
        string sizeClass = "S",
        params string[] features)
    {
        string[] tags = features.Length > 0 ? features : ["F-NUM-locale"];
        return ValidSidecarTemplate
                .Replace("{ID}", id, StringComparison.Ordinal)
                .Replace("{SHA256}", sha256, StringComparison.Ordinal)
                .Replace("{SIZECLASS}", sizeClass, StringComparison.Ordinal)
                .Replace(
                    "{FEATURES}",
                    string.Join("\n", tags.Select(tag => "  - " + tag)),
                    StringComparison.Ordinal)
            + "\n";
    }

    /// <summary>Lower-case hex SHA-256 of some bytes — what rule 2 compares against.</summary>
    /// <param name="bytes">The workbook bytes.</param>
    /// <returns>The 64-character hash.</returns>
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The entry id a synthetic repository's pin cites by default.</summary>
    internal const string ReviewEntry = "RB-0001";

    /// <summary>
    /// A <c>docs/ops/rebaseline-log.md</c> authorising one build — what a synthetic repository must
    /// write before it may pin one (FS-13 §2.4 step 5).
    /// </summary>
    /// <param name="toBuild">The <c>&lt;build&gt;-&lt;channelCode&gt;</c> the entry reviewed.</param>
    /// <param name="entryId">The entry id, which the config cites.</param>
    /// <param name="fromBuild">The build the pin left, or the commissioning row's <c>—</c>.</param>
    /// <param name="outcome">
    /// <c>accepted</c> or <c>rejected</c>. A rejected review is a completed record that does not
    /// authorise its build (§2.4 step 4 (b)), which is what the negative rows drive.
    /// </param>
    /// <returns>The document's text.</returns>
    /// <remarks>
    /// The commissioning shape by default: one entry, no previous build, accepted — the shape the
    /// committed log's own first row, <c>RB-0001</c>, was written in when RE-1143 registered the rig
    /// on 2026-11-27. A suite still writes its own log rather than reading that one: these tests pin
    /// the resolution rules, and a rule pinned against whatever the repository happens to carry
    /// moves with it.
    /// </remarks>
    internal static string RebaselineLogText(
        string toBuild,
        string entryId = ReviewEntry,
        string fromBuild = RebaselineLog.NoPreviousBuild,
        string outcome = RebaselineLog.Accepted) =>
        "# Oracle re-baseline log — synthetic\n"
            + "\n"
            + "## Entries\n"
            + "\n"
            + "| Entry | Date | From build | To build | Files reviewed | Outcome | Reviewers | Tracker |\n"
            + "|---|---|---|---|---|---|---|---|\n"
            + "| " + entryId + " | 2026-03-01 | " + fromBuild + " | " + toBuild
            + " | 0 | " + outcome + " | a synthetic reviewer | RE-646 |\n";

    /// <summary>
    /// Writes one entry. Either file may be omitted, because an incomplete entry is a case
    /// <c>validate</c> has to report rather than a case a test cannot construct.
    /// </summary>
    /// <param name="tier">The tier directory, <c>public</c> or <c>confidential</c>.</param>
    /// <param name="directoryName">The entry directory's name — normally the id.</param>
    /// <param name="sidecar">The <c>meta.yaml</c> text, or null to write none.</param>
    /// <param name="workbook">The workbook bytes, or null to write none.</param>
    /// <param name="workbookName">
    /// Which of FS-13's two workbook spellings to write it as — <c>workbook.xlsx</c> (§1.2's layout
    /// block) or <c>workbook.xlsm</c> (§2.2 rule 2). Defaults to the former.
    /// </param>
    /// <returns>This, so calls chain.</returns>
    internal TestCorpus Write(
        string tier,
        string directoryName,
        string? sidecar,
        byte[]? workbook,
        string? workbookName = null)
    {
        string directory = Path.Combine(Root, tier, directoryName);
        Directory.CreateDirectory(directory);

        if (sidecar is not null)
        {
            // LF and no BOM, the way the repo's own yaml is written; a CRLF sidecar would hide a
            // reader that only handles one of the two.
            File.WriteAllBytes(
                Path.Combine(directory, "meta.yaml"),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                    .GetBytes(sidecar.Replace("\r\n", "\n", StringComparison.Ordinal)));
        }

        if (workbook is not null)
        {
            File.WriteAllBytes(
                Path.Combine(directory, workbookName ?? CorpusScanner.WorkbookFileName),
                workbook);
        }

        return this;
    }

    /// <summary>
    /// Writes a file directly into a tier directory — the shape §1.2's layout does not admit, since
    /// a tier holds <c>&lt;id&gt;/</c> directories and nothing else.
    /// </summary>
    /// <param name="tier">The tier directory, <c>public</c> or <c>confidential</c>.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">Its text.</param>
    /// <returns>This, so calls chain.</returns>
    internal TestCorpus WriteTierFile(string tier, string fileName, string content)
    {
        string directory = Path.Combine(Root, tier);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(
            Path.Combine(directory, fileName),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content));

        return this;
    }

    /// <summary>
    /// Writes a <c>public/</c> entry whose sidecar satisfies every rule against the bytes it is
    /// given.
    /// </summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="workbook">The workbook bytes; a short synthetic blob by default.</param>
    /// <returns>This, so calls chain.</returns>
    internal TestCorpus WriteValidPublicEntry(string id, byte[]? workbook = null)
    {
        byte[] bytes = workbook ?? Encoding.UTF8.GetBytes("not a real workbook, and rule 2 does not care");
        return Write(
            CorpusScanner.PublicTierDirectory,
            id,
            ValidSidecar(id, Hash(bytes)),
            bytes);
    }

    /// <summary>The staging tree a sweep reads — a sibling of the tiers, never one of them.</summary>
    internal string StagingRoot => Path.Combine(Root, "staging");

    /// <summary>A path inside this tree for a report, so the artefact dies with the fixture.</summary>
    internal string ReportPath => Path.Combine(Root, "report.json");

    /// <summary>Runs <c>harness validate</c> over this tree.</summary>
    /// <returns>The exit code and the bytes.</returns>
    internal ToolRun Validate() => Run("validate", "--corpus", Root, "--repo-root", RepoRoot);

    /// <summary>Runs <c>harness intake</c> over this tree.</summary>
    /// <param name="extra">Further arguments, e.g. <c>--report</c>.</param>
    /// <returns>The exit code and the bytes.</returns>
    internal ToolRun Intake(params string[] extra) =>
        Run(["intake", "--corpus", Root, "--repo-root", RepoRoot, .. extra]);

    /// <summary>Runs <c>harness coverage</c> over this tree.</summary>
    /// <param name="extra">Further arguments, e.g. <c>--report</c>.</param>
    /// <returns>The exit code and the bytes.</returns>
    internal ToolRun Coverage(params string[] extra) =>
        Run(["coverage", "--corpus", Root, "--repo-root", RepoRoot, .. extra]);

    /// <summary>Runs <c>harness intake --staging</c> over this tree's staging directory.</summary>
    /// <param name="extra">Further arguments, e.g. <c>--report</c>.</param>
    /// <returns>The exit code and the bytes.</returns>
    internal ToolRun Sweep(params string[] extra) =>
        Run(["intake", "--staging", StagingRoot, "--repo-root", RepoRoot, .. extra]);

    /// <summary>Writes a file into the staging tree.</summary>
    /// <param name="name">Its name, relative to the staging root and forward-slashed.</param>
    /// <param name="content">Its bytes.</param>
    /// <returns>This, so calls chain.</returns>
    internal TestCorpus Stage(string name, byte[] content)
    {
        string absolute = Path.Combine(StagingRoot, name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllBytes(absolute, content);
        return this;
    }

    /// <summary>Writes the staging tree's triage file.</summary>
    /// <param name="markdown">Its text; LF-normalised the way the repo's own markdown is written.</param>
    /// <returns>This, so calls chain.</returns>
    internal TestCorpus StageNotes(string markdown)
    {
        Directory.CreateDirectory(StagingRoot);
        File.WriteAllBytes(
            Path.Combine(StagingRoot, "NOTES.md"),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(markdown.Replace("\r\n", "\n", StringComparison.Ordinal)));

        return this;
    }

    /// <summary>The report a run wrote, LF-normalised.</summary>
    /// <returns>The document's text.</returns>
    internal string Report() => File.ReadAllText(ReportPath).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Runs the tool in-process with the given command line.</summary>
    /// <param name="args">The arguments, verb first.</param>
    /// <returns>The exit code and the bytes.</returns>
    internal static ToolRun Run(params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exit = Program.Run(args, stdout, stderr, RepoRoot);

        return new ToolRun(exit, Normalise(stdout), Normalise(stderr));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A leaked handle on a temp tree is not worth failing a suite over; the OS reclaims it.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string Normalise(StringWriter writer) =>
        writer.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// The repo root, walked up from the test assembly rather than taken from a compile-time source
    /// path, which CI's deterministic-path rewriting erases.
    /// </summary>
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
