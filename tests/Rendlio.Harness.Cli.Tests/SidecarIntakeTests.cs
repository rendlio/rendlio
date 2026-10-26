using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The sidecar as its bytes actually arrive — not as this repo would have written them.
/// </summary>
/// <remarks>
/// <para>A <c>meta.yaml</c> is not a repo file. It is authored by whoever contributed the workbook,
/// on whichever operating system and in whichever editor, and reaches a run through a blob container
/// (FS-13 §1.1) where nothing normalises it. So the three things this repo's own encoding gate
/// forbids in its own tree — CRLF endings, a UTF-8 BOM — are ordinary in a sidecar, and a reader that
/// rejected them would fail a whole class of legitimate intake under HRN005.</para>
/// <para><c>TestCorpus.Write</c> deliberately normalises what it is given to LF without a BOM, which
/// is right for the rest of the suite and leaves exactly this case unexercised. These tests write the
/// bytes themselves rather than loosening that helper.</para>
/// </remarks>
public sealed class SidecarIntakeTests
{
    private static readonly byte[] Workbook = Encoding.UTF8.GetBytes("synthetic workbook bytes");

    [Fact]
    public void A_sidecar_authored_with_crlf_endings_is_accepted_like_one_authored_with_lf()
    {
        using var corpus = new TestCorpus();
        WriteSidecar(corpus, "PUB-0001", Lf(Valid("PUB-0001")));
        string windows = WriteSidecar(corpus, "PUB-0002", Crlf(Valid("PUB-0002")));

        // Self-check: the whole point of writing these bytes by hand is that one of the two files
        // really carries CR on disk. Normalised away, this test would pass having compared LF to LF.
        File.ReadAllBytes(windows).ShouldContain((byte)'\r');

        ToolRun run = corpus.Validate();

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stdout.ShouldContain("2 corpus entries");
    }

    [Fact]
    public void A_broken_sidecar_reports_the_same_reason_whichever_line_ending_it_carries()
    {
        // The half that matters more than acceptance: a reason carries the line it was found on, and
        // a reader that counted CRLF as two lines would name a different line on a Windows-authored
        // sidecar than on a Linux-authored one. Two operators would then be looking at two files.
        using var corpus = new TestCorpus();
        WriteSidecar(corpus, "PUB-0001", Lf(Broken("PUB-0001")));
        WriteSidecar(corpus, "PUB-0002", Crlf(Broken("PUB-0002")));

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005", "HRN005"]);

        string[] lines = run.StderrLines;
        lines.Length.ShouldBe(2);
        lines[1]
            .Replace("PUB-0002", "PUB-0000", StringComparison.Ordinal)
            .ShouldBe(lines[0].Replace("PUB-0001", "PUB-0000", StringComparison.Ordinal));
    }

    [Fact]
    public void A_sidecar_carrying_a_utf8_bom_is_read_rather_than_rejected()
    {
        // Every Windows editor that offers "UTF-8" writes one. The repo's own tree forbids it
        // (RepoEncodingHygieneTests) and a sidecar is not in the repo's tree.
        using var corpus = new TestCorpus();
        string sidecar = WriteSidecar(corpus, "PUB-0001", Lf(Valid("PUB-0001")), bom: true);

        // Self-check, and the one this file's helper gets wrong most easily: GetBytes never emits a
        // preamble, so a BOM that was asked for and not written leaves this test asserting that an
        // ordinary sidecar validates — which four other tests already say.
        File.ReadAllBytes(sidecar).Take(3).ShouldBe(Encoding.UTF8.GetPreamble());

        ToolRun run = corpus.Validate();

        run.Stderr.ShouldBeEmpty();
        run.ExitCode.ShouldBe(Program.ExitPass);
    }

    [Theory]
    [InlineData("id: PUB-0001\n", "id: PUB-0001\nid: PUB-0002\n", "id")]
    [InlineData("  kind: synthetic\n", "  kind: synthetic\n  kind: contributed\n", "kind")]
    public void A_duplicate_key_is_a_gate_failure_and_not_an_infrastructure_error(
        string original,
        string duplicated,
        string key)
    {
        // The exit-code class is the whole point. A duplicate key is a sidecar problem — HRN005,
        // exit 1, the corpus said no — and it only lands there because YamlDotNet chooses to wrap it
        // in a YamlException. Wrapped in anything else it would escape CorpusMetaReader, reach
        // Program.Run's catch-all, and come back as exit 2 with a stack trace: a nightly job would
        // then read a mislabelled sidecar as "the harness is broken" and a real infrastructure
        // failure as indistinguishable from it. That is a property of a pinned dependency, so it is
        // pinned rather than assumed.
        //
        // It also matters that a duplicate is caught at all: `kind: synthetic` followed by
        // `kind: contributed` is a file claiming two provenances, and a last-one-wins reader would
        // silently apply rule 4 or not apply it depending on the order of two lines.
        using var corpus = new TestCorpus();
        WriteSidecar(
            corpus,
            "PUB-0001",
            Lf(Valid("PUB-0001").Replace(original, duplicated, StringComparison.Ordinal)));

        ToolRun run = corpus.Validate();

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldBe(["HRN005"]);
        run.Stderr.ShouldContain("Duplicate key " + key);
        run.Stdout.ShouldBeEmpty();
    }

    /// <summary>A sidecar that satisfies every rule against <see cref="Workbook"/>.</summary>
    private static string Valid(string id) => TestCorpus.ValidSidecar(id, TestCorpus.Hash(Workbook));

    /// <summary>
    /// The same sidecar with one field wrong, so that a reason — and the line it names — exists to
    /// compare. <c>sizeClass</c> is the field: it sits mid-document, so its line number is not 1.
    /// </summary>
    private static string Broken(string id) =>
        Valid(id).Replace("sizeClass: S", "sizeClass: Small", StringComparison.Ordinal);

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Crlf(string text) =>
        Lf(text).Replace("\n", "\r\n", StringComparison.Ordinal);

    /// <summary>
    /// Writes an entry whose sidecar bytes are exactly the ones given, past the LF-and-no-BOM
    /// normalisation <see cref="TestCorpus.Write"/> applies.
    /// </summary>
    /// <param name="corpus">The tree to write into.</param>
    /// <param name="id">The entry directory's name, which is also the id.</param>
    /// <param name="sidecar">The sidecar text, line endings included.</param>
    /// <param name="bom">Whether to prefix a UTF-8 byte-order mark.</param>
    /// <returns>The path the sidecar was written to.</returns>
    private static string WriteSidecar(TestCorpus corpus, string id, string sidecar, bool bom = false)
    {
        corpus.Write(CorpusScanner.PublicTierDirectory, id, sidecar: null, Workbook);

        // GetBytes never emits the preamble, whatever the encoding was constructed with, so a BOM
        // has to be prepended by hand — writing `new UTF8Encoding(true).GetBytes(…)` and believing
        // it produces a BOM is how this test would pass without testing anything.
        byte[] body = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(sidecar);
        byte[] bytes = bom ? [.. Encoding.UTF8.GetPreamble(), .. body] : body;

        string path = Path.Combine(
            corpus.Root,
            CorpusScanner.PublicTierDirectory,
            id,
            CorpusScanner.SidecarFileName);
        File.WriteAllBytes(path, bytes);

        return path;
    }
}
