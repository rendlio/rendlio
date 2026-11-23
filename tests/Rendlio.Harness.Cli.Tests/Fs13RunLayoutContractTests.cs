namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// Holds the artefact names FS-13 §1.2 gives a run directory to the constants the harness writes
/// them under, so neither side can be renamed alone.
/// </summary>
/// <remarks>
/// <para>Same shape as <see cref="Fs13OpenRowTests"/> and <see cref="HrnTableTests"/>, and the same
/// reason this project's csproj gives for them: a table that IS the contract has to be asserted
/// against the document that states it, or the code quietly becomes the source of truth. Here the
/// table is one line — §1.2 writes a run as
/// <c>&lt;engineVersion&gt;/&lt;profile&gt;/&lt;id&gt;/candidate.pdf, report.json, score.json</c>.</para>
/// <para><strong>Why that line needs a gate of its own (RE-1084).</strong> The compat report's path
/// was derived from the render's, which spelled it <c>candidate.report.json</c> — a name §1.2 does
/// not use — and a suite this size passed over it for as long as the file existed. It could: the
/// adapter parses the report inside the same call that writes it, so the only reader in the tree
/// agreed with the writer, and nothing compared either of them to the FS. The readers that would
/// have disagreed are the ones which do not exist yet — §5's export over the run tree, §6's
/// competitor adapters — and each of them will spell §1.2's name, find nothing, and be right.</para>
/// <para>It fails in both directions on purpose. Renaming a constant without amending §1.2 fails,
/// and amending §1.2 without moving the constants fails too. RE-1084 offered exactly those two
/// settlements — write the FS's name, or amend the FS to the code's — and said whichever is taken,
/// the other side moves in the same change. This is the gate that makes that true rather than
/// remembered.</para>
/// <para><c>candidate.pdf</c> is checked as §1.2's own first name rather than against a constant,
/// because <c>ScoreRun</c>'s is private. <see cref="ScoreVerbTests"/> pins that one behaviourally,
/// by reading the file back out of a run directory the verb has written.</para>
/// </remarks>
public sealed class Fs13RunLayoutContractTests
{
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";
    private const string LayoutHeading = "### 1.2 Directory layout";
    private const string NextHeading = "### 1.3";

    /// <summary>The run entry inside §1.2's tree, whose tail is the artefact list under test.</summary>
    private const string RunEntry = "<engineVersion>/<profile>/<id>/";

    [Fact]
    public void Section_1_2_names_a_run_directorys_three_artefacts()
    {
        // The order is part of the line and is asserted with it: §1.2 reads left to right as the
        // render, the report the engine wrote beside it, and the score computed from the two.
        RunArtefacts().ShouldBe(
            ["candidate.pdf", "report.json", "score.json"],
            "FS-13 §1.2's run entry no longer names the three artefacts this harness writes. "
            + "Amending the layout is a real option, but the constants below move with it — see "
            + nameof(Fs13RunLayoutContractTests) + "'s remarks.");
    }

    [Fact]
    public void The_compat_reports_name_is_the_one_section_1_2_spells()
    {
        // The RE-1084 regression, held at the document rather than at a temp directory:
        // RendlioSheetsCliTests proves the adapter writes THIS constant beside the render, and this
        // proves the constant is what §1.2 asked for. Neither row alone is the contract.
        ICandidateAdapter.ReportFileName.ShouldBe(
            Artefact(1),
            "ICandidateAdapter.ReportFileName and FS-13 §1.2 disagree about the compat report's "
            + "name in a run directory. FS-13 §5's export and §6's competitor adapters read that "
            + "directory by §1.2's spelling.");
    }

    [Fact]
    public void The_score_documents_name_is_the_one_section_1_2_spells()
    {
        ScoreDocument.FileName.ShouldBe(
            Artefact(2),
            "ScoreDocument.FileName and FS-13 §1.2 disagree about the score document's name.");
    }

    /// <summary>
    /// §1.2's artefact list for one run directory: the tail of the <see cref="RunEntry"/> line,
    /// split on the commas the document separates the names with.
    /// </summary>
    private static IReadOnlyList<string> RunArtefacts()
    {
        string layout = Section();

        int at = layout.IndexOf(RunEntry, StringComparison.Ordinal);
        Assert.True(
            at >= 0,
            $"FS-13 §1.2 no longer holds a `{RunEntry}` entry, so nothing in it says where a run's "
            + "artefacts go. A layout this suite cannot find is a layout it cannot hold the code to.");

        string line = layout[(at + RunEntry.Length)..];
        // Ordinal on a char overload too: this project turns InvariantGlobalization off (its csproj
        // says why), which is what puts CA1307 in force here and nowhere else in the harness.
        int end = line.IndexOf('\n', StringComparison.Ordinal);
        if (end >= 0)
        {
            line = line[..end];
        }

        return
        [
            .. line.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        ];
    }

    /// <summary>One name off §1.2's list, refusing rather than throwing when the list is short.</summary>
    private static string Artefact(int index)
    {
        IReadOnlyList<string> artefacts = RunArtefacts();
        Assert.True(
            index < artefacts.Count,
            $"FS-13 §1.2's run entry names {artefacts.Count} artefact(s), so it has no name at "
            + $"index {index} to hold a constant to: {string.Join(" | ", artefacts)}.");

        return artefacts[index];
    }

    /// <summary>
    /// §1.2's own text, so a name that appears somewhere else in FS-13 cannot satisfy this class.
    /// Read as text rather than through a markdown parser, for the reason
    /// <see cref="HrnTableTests"/> gives.
    /// </summary>
    private static string Section()
    {
        string document = File
            .ReadAllText(Path.Combine(TestCorpus.RepoRoot, Fs13.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        int start = document.IndexOf(LayoutHeading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"FS-13 no longer has a `{LayoutHeading}` section.");

        int end = document.IndexOf(NextHeading, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
