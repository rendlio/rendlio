using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// A repository in the FS-13 §1.2 shape holding oracle trees and nothing else a re-baseline reads.
/// </summary>
/// <remarks>
/// <para>Everything <c>harness rebaseline</c> touches and no more: the repo marker, a
/// <c>spec/harness-config.yaml</c>, a <c>docs/RUBRIC.md</c> stating the version the committed one
/// states, and whichever <c>oracle/&lt;build&gt;-&lt;channelCode&gt;/</c> trees a row asks for. No
/// corpus — §2.4 compares baselines, not workbooks — and no font profile, because nothing here
/// renders.</para>
/// <para><strong>The PDFs are the committed HARNESS pairs.</strong> A tree's file is one half of one
/// pair, copied; two trees whose files are the same half are byte-identical baselines, and swapping
/// one for <c>harness-drift-5pt</c>'s candidate is a re-baseline that moved a column. That is the
/// whole vocabulary these rows need, and it borrows every derivation those fixtures' READMEs already
/// make.</para>
/// <para><strong>The attestation it writes is true of this directory and of nothing else.</strong>
/// RUBRIC §12 was signed on 2026-11-27 (RE-1144), so a run over a real corpus tree is no longer
/// refused at the signature — and this verb has no gate behind it, because it compares two exported
/// oracle trees and renders nothing, so it never refuses at the oracle pin or at FS-13 §2.5's
/// font-profile lock the way <c>score</c> does. What it needs is two of those trees. The <c>signed</c> parameter
/// below is what keeps the signature arm reachable at all.</para>
/// </remarks>
internal sealed class RebaselineRepo : IDisposable
{
    /// <summary>The oracle root a row gets unless it asks for the fixture tree.</summary>
    internal const string DefaultOraclePath = "oracle";

    /// <summary>The retiring baseline these rows use.</summary>
    internal const string OldBuild = "16.0.19029.20144-MEC";

    /// <summary>The proposed baseline.</summary>
    internal const string NewBuild = "16.0.20228.20190-MEC";

    private const string FixtureArea = "HARNESS";

    private readonly string oraclePath;

    /// <summary>Creates the repository.</summary>
    /// <param name="signed">
    /// Whether <c>rubric.signedDate</c> is set. False refuses any run whose inputs are not prepared
    /// fixtures; the committed config has been signed since RE-1144, so false is now this class's
    /// own arrangement rather than a copy of it.
    /// </param>
    /// <param name="pinned">The <c>&lt;build&gt;-&lt;channelCode&gt;</c> to pin, or null for none.</param>
    /// <param name="oraclePath">
    /// <c>paths.oracle</c>. The default is a plain <c>oracle/</c>; the fixture rows point it inside
    /// <c>spec/fixtures/HARNESS/</c>, which is where the signature gate's exemption lives.
    /// </param>
    internal RebaselineRepo(bool signed = true, string? pinned = null, string oraclePath = DefaultOraclePath)
    {
        this.oraclePath = oraclePath;

        Root = Path.Combine(
            Path.GetTempPath(),
            "rh-rb-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        RubricVersion = RubricDocument.Version(TestCorpus.RepoRoot).Version!;

        Write(Path.Combine(Root, "rendlio.sln"), "Microsoft Visual Studio Solution File\n");
        Write(
            Path.Combine(Root, "docs", "RUBRIC.md"),
            "# Rendlio Acceptance Rubric (RUBRIC)\n\n**Version:** " + RubricVersion
                + " · **Status:** synthetic copy for a harness self-test\n");

        if (pinned is not null)
        {
            Write(
                Path.Combine(Root, RebaselineLog.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
                TestCorpus.RebaselineLogText(pinned));
        }

        Write(
            Path.Combine(Root, "spec", "harness-config.yaml"),
            "version: 1\n"
                + "oracle:\n"
                + "  build: " + (pinned is null ? "null" : pinned[..pinned.LastIndexOf('-')]) + "\n"
                + "  channel: " + (pinned is null ? "null" : pinned[(pinned.LastIndexOf('-') + 1)..]) + "\n"
                + "  reviewRef: " + (pinned is null ? "null" : TestCorpus.ReviewEntry) + "\n"
                + "fontProfiles:\n"
                + "  - ofl-only\n"
                + "paths:\n"
                + "  corpus: corpus\n"
                + "  oracle: " + oraclePath + "\n"
                + "  runs: runs\n"
                + "  fonts: fonts\n"
                + "referenceDate: 2000-01-01\n"
                // Required since RE-640, and inert here: `rebaseline` runs no RUBRIC §8
                // test, but the config it shares with `score` will not load without a pin.
                + "release: M1\n"
                + "rubric:\n"
                + "  version: " + RubricVersion + "\n"
                + "  signedDate: " + (signed ? "2026-09-01" : "null") + "\n");
    }

    /// <summary>The repository root.</summary>
    internal string Root { get; }

    /// <summary>The version its <c>docs/RUBRIC.md</c> states.</summary>
    internal string RubricVersion { get; }

    /// <summary>The oracle root, absolute.</summary>
    internal string OracleRoot =>
        Path.Combine(Root, oraclePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// Writes one exported file into one tree: a PDF copied from a committed pair, and the FS-13
    /// §2.2 rule 3 sidecar that ties it to the build.
    /// </summary>
    /// <param name="build">The <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</param>
    /// <param name="id">The corpus id.</param>
    /// <param name="fixtureId">The committed pair to take the bytes from.</param>
    /// <param name="candidateHalf">True for the pair's candidate half, false for its oracle half.</param>
    /// <param name="sidecar">Whether to write the sidecar. False makes the PDF not an id of the tree.</param>
    /// <param name="pdfBytes">
    /// Bytes to write instead of the pair's half, for the rows that need a document the rasteriser
    /// refuses. The sidecar records the SHA-256 of whatever is written, so the entry is a §2.2 rule 3
    /// export either way and the only thing wrong with it is the document itself.
    /// </param>
    /// <returns>This, so calls chain.</returns>
    internal RebaselineRepo WithFile(
        string build,
        string id,
        string fixtureId = "harness-identical-pair",
        bool candidateHalf = false,
        bool sidecar = true,
        byte[]? pdfBytes = null)
    {
        string tree = Path.Combine(OracleRoot, build);
        Directory.CreateDirectory(tree);

        byte[] pdf = pdfBytes ?? File.ReadAllBytes(Path.Combine(
            TestCorpus.RepoRoot,
            "spec",
            "fixtures",
            FixtureArea,
            fixtureId,
            candidateHalf ? "candidate.pdf" : "oracle.pdf"));

        File.WriteAllBytes(Path.Combine(tree, id + OracleRecord.PdfSuffix), pdf);

        if (!sidecar)
        {
            return this;
        }

        int separator = build.LastIndexOf('-');
        Write(
            Path.Combine(tree, id + OracleRecord.FileSuffix),
            new OracleRecord(
                id,
                TestCorpus.Hash(Encoding.UTF8.GetBytes("synthetic workbook for " + id)),
                build[..separator],
                build[(separator + 1)..],
                new DateTimeOffset(2026, 3, 14, 9, 0, 0, TimeSpan.Zero),
                "synthetic-rig",
                TestCorpus.Hash(pdf),
                TestCorpus.Hash([1]),
                TestCorpus.Hash([2])).ToJson());

        return this;
    }

    /// <summary>Writes the same id into both trees, unchanged.</summary>
    /// <param name="id">The corpus id.</param>
    /// <returns>This, so calls chain.</returns>
    internal RebaselineRepo WithUnchanged(string id) =>
        WithFile(OldBuild, id).WithFile(NewBuild, id);

    /// <summary>
    /// Writes an id whose new build lays it out 5.0 pt to the right — <c>harness-drift-5pt</c>'s
    /// difference, and therefore its band and its code.
    /// </summary>
    /// <param name="id">The corpus id.</param>
    /// <returns>This, so calls chain.</returns>
    internal RebaselineRepo WithDrifted(string id) =>
        WithFile(OldBuild, id, "harness-drift-5pt")
            .WithFile(NewBuild, id, "harness-drift-5pt", candidateHalf: true);

    /// <summary>Runs <c>harness rebaseline</c> over this repository.</summary>
    /// <param name="oldBuild">The <c>--old</c> value.</param>
    /// <param name="newBuild">The <c>--new</c> value.</param>
    /// <returns>The exit code and both streams.</returns>
    internal ToolRun Rebaseline(string oldBuild = OldBuild, string newBuild = NewBuild) =>
        TestCorpus.Run("rebaseline", "--old", oldBuild, "--new", newBuild, "--repo-root", Root);

    /// <summary>The directory the review report goes in.</summary>
    /// <param name="oldBuild">The retiring baseline.</param>
    /// <param name="newBuild">The proposed baseline.</param>
    /// <returns>The absolute directory.</returns>
    internal string ReportDirectory(string oldBuild = OldBuild, string newBuild = NewBuild) =>
        Path.Combine(Root, "runs", RebaselineReports.DirectoryName, oldBuild + "__" + newBuild);

    /// <summary>One written report, LF-normalised.</summary>
    /// <param name="fileName">
    /// <see cref="RebaselineReports.JsonFileName"/> or <see cref="RebaselineReports.MarkdownFileName"/>.
    /// </param>
    /// <param name="oldBuild">The retiring baseline the run compared.</param>
    /// <param name="newBuild">The proposed baseline it compared.</param>
    /// <returns>Its text.</returns>
    internal string Report(string fileName, string oldBuild = OldBuild, string newBuild = NewBuild) =>
        File.ReadAllText(Path.Combine(ReportDirectory(oldBuild, newBuild), fileName))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>This repository's configuration, as a verb loads it.</summary>
    /// <returns>The configuration.</returns>
    /// <remarks>
    /// For the rows that call <see cref="RebaselineRun.ExecuteAsync"/> directly: a null argument and
    /// an already-cancelled token are contracts of that method, and no command line expresses either.
    /// </remarks>
    internal HarnessConfig Config() =>
        HarnessConfigReader.Load(Root).Config
            ?? throw new InvalidOperationException(
                "the synthetic configuration under " + Root + " does not load");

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

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(
            path,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal)));
    }
}
