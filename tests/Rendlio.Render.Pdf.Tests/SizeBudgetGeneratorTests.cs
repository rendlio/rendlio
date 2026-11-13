using System.Globalization;
using System.Text;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The claims `spec/fixtures/PDF/size-budget` rests on that neither <see cref="PdfSizeBudgetTests"/>
/// nor <see cref="SizeBudgetFixtureTests"/> states: that the uncommitted input is reproducible, that
/// the emitter mode this fixture introduced writes the same bytes as the mode every golden in this
/// assembly reads and still refuses a malformed page in that mode, that
/// <c>spec/features.yaml</c> lists the fixture at all, and that FS-07's own Fixtures table still
/// states the row the two files beside this one quote it for.
/// </summary>
/// <remarks>
/// <para>
/// <b>Its own class, so the two files beside it stay exactly as measured.</b>
/// <c>SizeBudgetFixtureTests</c> carries a class fixture that emits 51 MB and a cost section
/// measured over the nine tests that share it; <c>PdfSizeBudgetTests</c> carries a 51 MB buffer and
/// a remark that counts the measurements taken over it. Both would have been silently falsified by
/// tests appended to them, and none of the claims below needs what they hold — every one runs at a
/// scale a human can read and this class allocates nothing large.
/// </para>
/// <para>
/// <b>Legible scale is the right scale for every one of them.</b> Reproducibility and mode-equality
/// are properties of arithmetic and of an accumulation order — neither changes with the op count —
/// so running them at 824,000 ops would pay the fixture's memory a second time for the same answer.
/// The one place the op count is load-bearing is the byte total crossing the budget, and
/// <c>SizeBudgetFixtureTests</c> is where that is measured.
/// </para>
/// </remarks>
public sealed class SizeBudgetGeneratorTests
{
    /// <summary>Pages the legible-scale document carries — more than one, so page order is visible.</summary>
    private const int SmallPages = 2;

    /// <summary>Ops per page at legible scale: enough to cycle the operand generators, small enough to read.</summary>
    private const int SmallOpsPerPage = 64;

    /// <summary>The module FS, read for the Fixtures row this fixture is listed on.</summary>
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    [Fact]
    public void The_generator_reproduces_the_same_display_list_and_the_same_bytes_twice()
    {
        // The fixture commits no input, so what a later reader measures is whatever this generator
        // produces on the day — FS-00 §3 R4's determinism applied to the one FS-07 fixture whose
        // input is not in the tree. Nothing else asserts it: ExpectedByteLength is fixed by the two
        // operand widths alone, so a generator that had drifted to a different display list — a
        // reordered page, a different colour sequence, a coordinate seeded from anything but the op
        // index — would still emit exactly 53,560,144 bytes and would still cross the budget, and
        // every other test in this file and its two siblings would stay green.
        DocumentIr first = SizeBudgetDocument.Build(SmallPages, SmallOpsPerPage);
        DocumentIr second = SizeBudgetDocument.Build(SmallPages, SmallOpsPerPage);

        // Op by op rather than document by document: DocumentIr is a record whose members are
        // lists, so its own equality is reference equality over them and would pass for any two
        // documents at all.
        Assert.Equal(Ops(first), Ops(second));

        // Page geometry too, since the arithmetic in ExpectedByteLength reads the height.
        Assert.Equal(
            first.Pages.Select(static page => (page.WidthPt, page.HeightPt)),
            second.Pages.Select(static page => (page.WidthPt, page.HeightPt)));

        // And the bytes the seam makes of them, which is what §12 measures.
        Assert.Equal(Emit(first, retainPages: true), Emit(second, retainPages: true));
    }

    [Fact]
    public void The_generator_lays_the_ops_out_in_one_global_sequence_across_the_pages()
    {
        // The property the reproducibility above is worth reading with: the op at a given index is
        // the same op whatever the page split, because the generator seeds each from its index in
        // the whole document rather than in its page. A per-page seed would repeat page one's
        // operands on page two — which no length test could see, and which would make the fixture
        // 824,000 copies of 103,000 ops.
        List<IrOp> split = [.. Ops(SizeBudgetDocument.Build(4, SmallOpsPerPage))];
        List<IrOp> flat = [.. Ops(SizeBudgetDocument.Build(1, 4 * SmallOpsPerPage))];

        Assert.Equal(flat, split);

        // Distinct across the page boundary, not merely within a page — the claim
        // Every_generated_op_is_an_opaque_fillRect_on_the_page makes for one page, taken over four.
        Assert.Equal(split.Count, split.Distinct().Count());
    }

    [Fact]
    public void Dropping_the_page_text_does_not_change_the_bytes_the_emitter_hands_back()
    {
        // The fixture-scale document is emitted with `retainPages: false` and every golden in this
        // assembly reads a retained page, so the two modes have to be one emitter. Unstated, this
        // fixture would be measuring bytes no golden has ever looked at.
        DocumentIr document = SizeBudgetDocument.Build(SmallPages, SmallOpsPerPage);

        using var retaining = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));
        byte[] retained = Play(document, retaining);

        using var dropping = new ContentStreamEmitter(
            PdfExtGStateTable.Collect(document),
            retainPages: false,
            capacity: retained.Length);
        byte[] dropped = Play(document, dropping);

        Assert.Equal(retained, dropped);

        // And both are still the concatenation of the page text this emitter used to build EndDoc
        // from, which is what makes the equality above evidence of one spelling rather than of two
        // paths that happen to agree today. The pre-change formula, verbatim.
        Assert.Equal(retained, Encoding.UTF8.GetBytes(string.Concat(retaining.Pages)));

        // The capacity argument is a pre-sizing hint and nothing else: a stream that had been
        // pre-sized wrongly would hand back trailing zeroes, so the length is asserted against the
        // generator's arithmetic on the dropping side too.
        Assert.Equal(SizeBudgetDocument.ExpectedByteLength(SmallPages, SmallOpsPerPage), dropped.Length);
    }

    [Fact]
    public void An_emitter_built_without_page_retention_refuses_to_hand_back_page_text()
    {
        // Why it refuses rather than returning an empty list: a golden that read `Pages` on a
        // dropping emitter would compare against nothing and pass, which is the one failure mode a
        // content-stream golden has. Both accessors go through the same refusal, and the message
        // names the constructor argument that caused it.
        DocumentIr document = SizeBudgetDocument.Build(1, 4);
        using var emitter = new ContentStreamEmitter(
            PdfExtGStateTable.Collect(document),
            retainPages: false,
            capacity: 0);
        byte[] pdf = Play(document, emitter);

        Assert.Contains(
            "retainPages: false",
            Assert.Throws<InvalidOperationException>(() => emitter.Pages).Message,
            StringComparison.Ordinal);

        Assert.Throws<InvalidOperationException>(() => emitter.SinglePage());

        // The bytes are there all the same — the mode drops the UTF-16 copy, not the document.
        Assert.Equal(SizeBudgetDocument.ExpectedByteLength(1, 4), pdf.Length);
    }

    [Fact]
    public void The_registry_row_for_this_feature_lists_the_fixture()
    {
        // `spec/features.yaml` gaining this fixture is one of the change's deliverables and nothing
        // in this assembly reads it: the id, its FS and the directory's contents are each pinned
        // separately, so all three could hold with the row still listing no fixture at all. The
        // instrument that would notice — gen-features' REG002 — is the informational backlog gate
        // (`spec/gate.current` is `none`), so it does not block either.
        string row = Assert.Single(
            SpecFixtures.ReadRepositoryText("spec/features.yaml").Split('\n'),
            line => line.Contains("id: " + Features.F_PDF_SizeBudget + ",", StringComparison.Ordinal));

        Assert.Contains("fixtures: [", row, StringComparison.Ordinal);

        // The list, not the line: a row that grows a second fixture is a legitimate change and must
        // not redden here.
        string[] listed = row
            .Split("fixtures: [", StringSplitOptions.None)[1]
            .Split(']', StringSplitOptions.None)[0]
            .Split(',', StringSplitOptions.TrimEntries);

        Assert.Contains(SizeBudgetDocument.Fixture, listed, StringComparer.Ordinal);
    }

    [Fact]
    public void FS_07s_fixtures_table_states_this_rows_section_its_code_and_the_size_it_emits()
    {
        // Link one of a chain the two files beside this one only quote. They pin "51.1", they
        // bracket the length between 51 and 52 MB, and each carries the words "the 51 MB FS-07
        // states for this row" in a comment — and not one of them reads FS-07. A Fixtures row
        // retyped to a different size, or dropped in an edit to the section above it, leaves every
        // assertion in this directory green with the FS and the fixture disagreeing.
        string[] cells = FixturesRow().Split('|');

        Assert.Equal("§12", cells[2].Trim());
        Assert.Contains(PdfWarnings.OutputSizeBudgetExceeded, cells[3], StringComparison.Ordinal);

        // The size derived from the generator rather than transcribed here: whole megabytes of what
        // ExpectedByteLength predicts, which is the figure the row has to agree with. Arithmetic
        // over two constants, so this holds the FS to the generator without emitting the 51 MB.
        int megabytes = SizeBudgetDocument.ExpectedByteLength(
            SizeBudgetDocument.Pages,
            SizeBudgetDocument.FillRectsPerPage) / PdfSizeBudget.BytesPerMegabyte;

        // Non-circular: what makes the figure worth stating in the FS at all is that it is past the
        // budget, and the budget's own spelling in megabytes is the comparison.
        Assert.True(
            megabytes > PdfSizeBudget.BudgetBytes / PdfSizeBudget.BytesPerMegabyte,
            $"the generator predicts {megabytes} MB, which is not past the budget");

        Assert.Contains(
            megabytes.ToString(CultureInfo.InvariantCulture) + " MB",
            cells[3],
            StringComparison.Ordinal);
    }

    [Fact]
    public void FS_07_names_this_row_as_the_one_fixture_of_its_own_that_is_generated()
    {
        // The other half of the row, and the statement
        // SizeBudgetFixtureTests.The_fixture_carries_the_generated_shape_and_no_committed_input is
        // measured against: FS-07's Fixtures note is where "every row except PDF/size-budget
        // carries a hand-authored display list as input.ir.json" is written down. Unread, that test
        // pins a directory shape the FS could have stopped asking for — and it is the assertion that
        // decides whether committing a 51 MB input would be a defect or a fix.
        string note = Assert.Single(
            SpecFixtures.ReadRepositoryText(Fs07)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Split("\n\n"),
            paragraph => paragraph.Contains("input.ir.json", StringComparison.Ordinal)
                && paragraph.Contains(
                    "except `" + SizeBudgetDocument.Fixture + "`",
                    StringComparison.Ordinal));

        // The kind, not the wording: what has to hold is that the FS excepts this row from
        // input.ir.json and names the file the directory does carry instead.
        Assert.Contains("gen.json", note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_emitter_still_refuses_an_unbalanced_page_when_it_is_not_keeping_the_text(
        bool retainPages)
    {
        // ContentStreamEmitter.EndPage's own comment says ToStreamText "runs in both modes", and
        // ToStreamText is the only thing in this harness that refuses an unmatched `q` (FS-08 §7).
        // The fixture is the sole caller of the dropping mode, so an EndPage that grew a
        // `_pages is null` shortcut would stop validating exactly the document §12 is measured over
        // — and, because a size assertion reads a length and nothing else, would stop silently.
        // Nothing is painted, so the document's ExtGState table is the empty one.
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Empty, retainPages, capacity: 0);
        emitter.BeginDoc(SizeBudgetFixtureTests.Meta(), PdfProfile.Pdf17, deterministic: true);
        emitter.BeginPage(SizeBudgetDocument.PageWidthPt, SizeBudgetDocument.PageHeightPt);
        emitter.Save();

        // "unmatched" is what makes this PdfContentWriter's refusal rather than `Current`'s "No page
        // is open." — the other InvalidOperationException the same call can raise, and the one an
        // emitter driven in the wrong order would give.
        Assert.Contains(
            "unmatched",
            Assert.Throws<InvalidOperationException>(emitter.EndPage).Message,
            StringComparison.Ordinal);
    }

    /// <summary>FS-07's Fixtures row for this fixture, as one markdown line.</summary>
    /// <returns>The row.</returns>
    private static string FixturesRow() => Assert.Single(
        SpecFixtures.ReadRepositoryText(Fs07).Split('\n'),
        line => line.StartsWith("| " + SizeBudgetDocument.Fixture + " |", StringComparison.Ordinal));

    /// <summary>Every op of a document, in page order then op order.</summary>
    /// <param name="document">The display list.</param>
    /// <returns>The ops.</returns>
    private static IEnumerable<IrOp> Ops(DocumentIr document) =>
        document.Pages.SelectMany(static page => page.Ops);

    /// <summary>Plays a document into an emitter and returns what <c>EndDoc</c> handed back.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="emitter">The emitter.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Play(DocumentIr document, IPdfEmitter emitter) => IrPlayback.Play(
        document,
        emitter,
        SizeBudgetFixtureTests.Meta(),
        PdfProfile.Pdf17,
        new Dictionary<int, PdfFontPayload>());

    /// <summary>Plays a document into a fresh emitter of the given mode.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="retainPages">Whether the emitter keeps its page text.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Emit(DocumentIr document, bool retainPages)
    {
        using var emitter = new ContentStreamEmitter(
            PdfExtGStateTable.Collect(document),
            retainPages,
            capacity: 0);

        return Play(document, emitter);
    }
}
