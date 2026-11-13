using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/size-budget</c> — FS-07 §12 over a document the emitter really wrote.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this adds to <c>PdfSizeBudgetTests</c>.</b> That file drives the rule with spans of
/// zeroes, which is the right way to state a threshold and says nothing at all about whether an
/// emitter can reach it. This one plays 824,000 <c>fillRect</c> ops through
/// <see cref="IrPlayback.Play"/> into <see cref="PdfContentWriter"/> and measures the bytes
/// <c>EndDoc</c> handed back — §12's own words for what is measured — so the fixture answers "does
/// this engine produce a document past the budget, and does it then say so exactly once".
/// </para>
/// <para>
/// <b>What it costs, measured</b> (Release, net10.0, four runs each way): 51 MB of output and a
/// testhost peak of <b>291 MB</b> for this class, against 88–104 MB for the assembly without these
/// tests — paid once per framework, and this assembly multi-targets two. The wall clock is the part
/// that is free: 11.5–22.9 s for the assembly with these tests against 15.0–19.0 s without them,
/// a difference inside the spread, because the classes run in parallel with the rest. Those two runs
/// were 245 tests and 211; the pair is the measurement's own, not the assembly's size today, which
/// moves whenever any change adds a test here. Nearly all of the memory is inherent:
/// 53 MB accumulating, 53 MB again because
/// <see cref="IPdfEmitter.EndDoc"/> returns a <c>byte[]</c>, and 46 MB of op records. It stays in the
/// ordinary lane deliberately: a fixture in a lane of its own is a fixture that stops being run. The
/// op count is the cheapest honest route to the byte count and not a tuning choice — see
/// <see cref="SizeBudgetDocument"/> for why a padded stream would not do.
/// </para>
/// <para>
/// <b>Why the document is a class fixture.</b> xUnit drops the reference when the class finishes, so
/// the 51 MB leaves the heap there rather than at the end of the assembly's run, and the five tests
/// that measure it pay for one emission between them. Serialising these two classes against the rest
/// of the assembly was tried and dropped: measured, it moved the peak from 348 MB to 337 MB, which is
/// noise next to the emission itself.
/// </para>
/// <para>
/// <b>The boundary is driven on these bytes too.</b> Truncating the emitted document to exactly
/// <see cref="PdfSizeBudget.BudgetBytes"/> costs nothing — it is a span over the same buffer — and
/// it is the negative arm the positive one is worth nothing without: over real emitted bytes, one
/// byte decides.
/// </para>
/// </remarks>
public sealed class SizeBudgetFixtureTests : IClassFixture<EmittedSizeBudgetDocument>
{
    /// <summary>SHA-256 of the empty byte string: this fixture has no workbook.</summary>
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>
    /// Every key <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.5 documents for a <c>gen.json</c>,
    /// minus <c>limit</c>: §6.5 says <c>limit</c> and <c>warning</c> are "the FS-12 §5 registry row
    /// the input is built to cross and the code its breach raises, which for a non-limit fixture are
    /// simply absent" — and FS-07 §12 is not a registry row. The warning is present because a breach
    /// does raise one; the limit is absent because there is no <c>RENDLIO_MAX_*</c> variable to name,
    /// and inventing one would put a second spelling of the budget outside FS-07.
    /// </summary>
    private static readonly string[] ExpectedGenKeys = ["generator", "fixture", "warning", "parameters"];

    private readonly EmittedSizeBudgetDocument _document;

    /// <summary>Takes the class fixture xUnit built for this class.</summary>
    /// <param name="document">The emitted document, built once for the class.</param>
    public SizeBudgetFixtureTests(EmittedSizeBudgetDocument document)
    {
        _document = document;
    }

    /// <summary>The bytes <c>EndDoc</c> handed back for the fixture-scale document.</summary>
    private byte[] Emitted => _document.Bytes;

    [Fact]
    public void The_fixture_carries_the_generated_shape_and_no_committed_input()
    {
        // REG004's generated-fixture slot (FEATURE-REGISTRY-TOOLING §6.5, FS-12 §Fixtures).
        // Satisfying it by committing a 51 MB input.ir.json instead is what this catches, and it
        // would pass every other test in this file.
        string[] present =
        [
            .. new DirectoryInfo(SpecFixtures.ResolveRepositoryPath("spec/fixtures/" + SizeBudgetDocument.Fixture))
                .EnumerateFileSystemInfos()
                .Select(static entry => entry.Name)
                .Order(StringComparer.Ordinal),
        ];

        Assert.Equal(["README.md", "gen.json"], present);
    }

    [Fact]
    public void The_gen_json_declares_what_the_generator_builds()
    {
        // gen.json is the directory's whole input, so it has to say what this type does — not
        // approximately. Pinned against the generator's own constants and against FS-07's warning
        // code, so a number cannot move on one side alone.
        using var document = JsonDocument.Parse(SpecFixtures.ReadAllBytes(SizeBudgetDocument.GenFile));
        JsonElement root = document.RootElement;

        Assert.Equal(
            ExpectedGenKeys.Order(StringComparer.Ordinal),
            root.EnumerateObject().Select(static property => property.Name).Order(StringComparer.Ordinal));

        Assert.Equal(SizeBudgetDocument.GeneratorType, root.GetProperty("generator").GetString());
        Assert.Equal(SizeBudgetDocument.Fixture, root.GetProperty("fixture").GetString());
        Assert.Equal(PdfWarnings.OutputSizeBudgetExceeded, root.GetProperty("warning").GetString());

        JsonElement parameters = root.GetProperty("parameters");
        Assert.Equal(SizeBudgetDocument.Pages, parameters.GetProperty("pages").GetInt32());
        Assert.Equal(
            SizeBudgetDocument.FillRectsPerPage,
            parameters.GetProperty("fillRectsPerPage").GetInt32());
        Assert.Equal(SizeBudgetDocument.PageWidthPt, parameters.GetProperty("pageWidthPt").GetDouble());
        Assert.Equal(SizeBudgetDocument.PageHeightPt, parameters.GetProperty("pageHeightPt").GetDouble());
    }

    [Fact]
    public void The_generated_document_is_valid_IR()
    {
        // The generator writes a display list by hand, so nothing else has checked it. Run at a
        // legible scale: FS-08 §7's rules are all about a document's shape — version, hashes,
        // resource density, save balance, finite geometry — and none of them changes with the op
        // count, while validating 824,000 ops would walk the whole document a second time for the
        // same answer.
        IrValidationResult result = IrValidator.Validate(SizeBudgetDocument.Build(2, 64));

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    [Fact]
    public void Every_generated_op_is_an_opaque_fillRect_on_the_page()
    {
        // At a legible scale, and about the properties the arithmetic in ExpectedByteLength rests
        // on: one op kind (so the per-op byte width is one number), opaque (so PdfContentWriter does
        // not refuse it), and inside the page (so the fixture is not quietly claiming that off-page
        // painting is what it exercises).
        IrPage page = Assert.Single(SizeBudgetDocument.Build(1, 512).Pages);

        Assert.All(page.Ops, op =>
        {
            IrFillRectOp fill = Assert.IsType<IrFillRectOp>(op);

            Assert.Equal(0xFFu, fill.Rgba & 0xFFu);
            Assert.InRange(fill.Rect.X, 0, page.WidthPt);
            Assert.InRange(fill.Rect.Y, 0, page.HeightPt);
            Assert.InRange(fill.Rect.X + fill.Rect.W, 0, page.WidthPt);
            Assert.InRange(fill.Rect.Y + fill.Rect.H, 0, page.HeightPt);
        });

        // Distinct, which is what makes the byte count come from 512 paint operations rather than
        // from one repeated: the emitter would produce the same length either way, and a fixture
        // whose ops were all identical would be a padded stream wearing an op's clothes.
        Assert.Equal(page.Ops.Count, page.Ops.Cast<IrFillRectOp>().Select(static fill => fill.Rect).Distinct().Count());
    }

    [Fact]
    public void The_emitted_document_is_exactly_the_length_the_generators_arithmetic_predicts()
    {
        // The self-check the rest of the file rests on. ExpectedByteLength is arithmetic over two
        // operand widths; this is the measurement. They agree only if every coordinate really is
        // eight characters and every colour component six — so a change to PdfOperands' form, or a
        // fifth decimal creeping into a generated coordinate, reddens here with both numbers named
        // rather than by making the document quietly too small to cross the budget.
        Assert.Equal(
            SizeBudgetDocument.ExpectedByteLength(
                SizeBudgetDocument.Pages,
                SizeBudgetDocument.FillRectsPerPage),
            Emitted.Length);

        Assert.Equal(53_560_144, Emitted.Length);
    }

    [Fact]
    public void The_emitted_document_crosses_the_budget_and_is_the_51_MB_FS_07_states_for_this_row()
    {
        // FS-07's Fixtures table calls this row a "51 MB synthetic output", so the size is a
        // property of the fixture rather than an accident of the op count — and the margin over the
        // budget is stated, because a fixture that had drifted to 49 MB would pass nothing below and
        // one that had drifted to 500 MB would pass everything slowly.
        Assert.True(
            Emitted.Length > PdfSizeBudget.BudgetBytes,
            $"the fixture emitted {Emitted.Length} bytes, inside the budget");

        Assert.Equal("51.1", PdfSizeBudget.Megabytes(Emitted.Length));
        Assert.InRange(Emitted.Length, 51 * PdfSizeBudget.BytesPerMegabyte, 52 * PdfSizeBudget.BytesPerMegabyte);
    }

    [Fact]
    public void The_emitted_document_raises_W7001_once_over_eight_pages_and_824_000_ops()
    {
        // §12's "once", stated where it can fail: the document has eight pages and 824,000 paint
        // ops, so a check that had crept inside the page loop would raise eight warnings and one
        // inside the op loop would raise 824,000. One warning and one occurrence is the whole
        // assertion.
        Assert.Equal(8, SizeBudgetDocument.Pages);
        Assert.Equal(824_000, SizeBudgetDocument.TotalOps);

        CompatibilityReport report = Record(Emitted);

        ReportWarning warning = Assert.Single(report.Warnings);
        Assert.Equal(PdfWarnings.OutputSizeBudgetExceeded, warning.Code);
        Assert.Equal(
            PdfWarnings.Messages.Format(PdfWarnings.OutputSizeBudgetExceeded, ["51.1"]),
            warning.Message);

        FeatureEntry entry = Assert.Single(report.Features);
        Assert.Equal(Features.F_PDF_SizeBudget, entry.Id);
        Assert.Equal(1, entry.Count);
    }

    [Fact]
    public void Truncated_to_exactly_the_budget_the_same_bytes_say_nothing()
    {
        // The negative arm, over the same emitted bytes: one byte decides, and it decides the same
        // way on a document the emitter produced as it does on an array of zeroes. Spans over the
        // one buffer, so neither arm costs a second document.
        var inside = new ReportBuilder(PdfWarnings.Messages);
        PdfSizeBudget.Record(Emitted.AsSpan(0, PdfSizeBudget.BudgetBytes), inside);

        var over = new ReportBuilder(PdfWarnings.Messages);
        PdfSizeBudget.Record(Emitted.AsSpan(0, PdfSizeBudget.BudgetBytes + 1), over);

        Assert.Empty(Seal(inside).Warnings);
        Assert.Empty(Seal(inside).Features);
        Assert.Single(Seal(over).Warnings);
    }

    [Fact]
    public void The_same_generator_at_a_legible_scale_stays_silent()
    {
        // The control case, and the reason the arm above is worth reading: the same code path over a
        // document a human can hold trips nothing, so the warning at fixture scale came from the
        // size and not from having played this generator at all.
        DocumentIr document = SizeBudgetDocument.Build(2, 32);
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));
        byte[] small = IrPlayback.Play(
            document,
            emitter,
            Meta(),
            PdfProfile.Pdf17,
            new Dictionary<int, PdfFontPayload>());

        Assert.Equal(SizeBudgetDocument.ExpectedByteLength(2, 32), small.Length);
        Assert.Empty(Record(small).Warnings);

        // And it really is the same operator text the big one is made of, read at a size that can
        // be checked by eye against FS-07 §4's fillRect row.
        string[] lines = emitter.Pages[0].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("1 0 0 -1 0 792 cm", lines[0]);
        Assert.Equal("0.0000 0.0000 0.0000 rg", lines[1]);
        Assert.Equal("100.0001 200.0001 300.0004 400.0006 re f", lines[2]);

        // Every line of a kind is the width ExpectedByteLength's constants claim for it — the
        // property the whole arithmetic rests on, checked here where a human can see the operands
        // rather than only through the 53 MB total. `+ 1` is the LF the constants include.
        Assert.All(
            lines.Where(static line => line.EndsWith(" rg", StringComparison.Ordinal)),
            line => Assert.Equal(SizeBudgetDocument.BytesPerColorLine, line.Length + 1));
        Assert.All(
            lines.Where(static line => line.EndsWith(" re f", StringComparison.Ordinal)),
            line => Assert.Equal(SizeBudgetDocument.BytesPerRectLine, line.Length + 1));
        Assert.Equal(SizeBudgetDocument.BytesPerPagePrefix, lines[0].Length + 1);
    }

    /// <summary>Records one document's size and seals the report in diagnose mode.</summary>
    /// <param name="pdf">The bytes to measure.</param>
    /// <returns>The report.</returns>
    private static CompatibilityReport Record(byte[] pdf)
    {
        var builder = new ReportBuilder(PdfWarnings.Messages);
        PdfSizeBudget.Record(pdf, builder);

        return Seal(builder);
    }

    /// <summary>Seals a report in diagnose mode, so the <c>rendered</c> occurrence is visible.</summary>
    /// <param name="builder">The accumulator.</param>
    /// <returns>The report.</returns>
    private static CompatibilityReport Seal(ReportBuilder builder) => builder.Build(new ReportEnvelope(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(EmptySha256, 0, "input.xlsx"),
        new JsonObject(),
        ReportMode.Diagnose,
        SizeBudgetDocument.Pages,
        FormulaReport.None,
        Timings.Zero));

    /// <summary>
    /// Metadata for the play. Every field is a constant: this fixture asserts nothing about §8 or
    /// §9, and a value derived from a clock or a digest would make it non-deterministic for no gain.
    /// </summary>
    /// <returns>The metadata.</returns>
    internal static PdfDocMeta Meta() => new(
        Title: null,
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: new byte[PdfDocMeta.DocumentIdLength]);
}

/// <summary>
/// The emitted fixture-scale document, played once for <see cref="SizeBudgetFixtureTests"/>.
/// </summary>
/// <remarks>
/// A class fixture rather than a static field: xUnit constructs one per test class and drops the
/// reference when the class finishes, so the 51 MB leaves the heap at that point instead of staying
/// resident for the rest of the assembly's run. Five of the tests measure this one document, so
/// building it per test would pay the emission five times over for the same bytes.
/// </remarks>
public sealed class EmittedSizeBudgetDocument
{
    /// <summary>Plays <see cref="SizeBudgetDocument"/> through the real seam.</summary>
    public EmittedSizeBudgetDocument()
    {
        int expected = SizeBudgetDocument.ExpectedByteLength(
            SizeBudgetDocument.Pages,
            SizeBudgetDocument.FillRectsPerPage);

        // retainPages: false — a page's operator text is 13 MB of UTF-16 and nothing reads it here;
        // the capacity is what stops the accumulating stream doubling into a second 53 MB buffer.
        DocumentIr document = SizeBudgetDocument.Build();
        using var emitter = new ContentStreamEmitter(
            PdfExtGStateTable.Collect(document),
            retainPages: false,
            capacity: expected);

        Bytes = IrPlayback.Play(
            document,
            emitter,
            SizeBudgetFixtureTests.Meta(),
            PdfProfile.Pdf17,
            new Dictionary<int, PdfFontPayload>());
    }

    /// <summary>The bytes <see cref="IPdfEmitter.EndDoc"/> handed back.</summary>
    public byte[] Bytes { get; }
}
