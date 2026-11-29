using System.IO.Compression;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/drawing-extent</c> through <see cref="ConversionEngine.Convert"/> —
/// FS-03 §4.2(e) and §14 taken on the <b>product's</b> path, with the face and the size a
/// conversion resolves for itself.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a second home for a claim the layout suite already makes.</b> Those assertions run
/// through that suite's own engine runner, which closes over a Normal face the layout tests
/// calibrate; a conversion closes over the face the FS-06 §1 resolver produced and over
/// <c>NormalFont.SizePtOf</c> of the workbook's own styles. Every §14 rectangle is resolved
/// against grid metrics built from that face — so the two runs do not share an input, and a
/// rectangle certified under one of them is not certified under the other. Nothing else in the
/// tree drives a LAY fixture through the conversion protocol, which is what let a harness-face
/// claim stand unchecked against the product.
/// </para>
/// <para>
/// <b>The A/B is over the model, not over a seam.</b> The layout suite can swap
/// <c>NoDrawingFacets</c> for the real one because it constructs them; a conversion constructs
/// neither, and asking it to would be asserting the stages again rather than the command. So the
/// control arm is the same workbook <em>with its drawing part removed</em> — the one input change
/// that can turn clause (e) off from outside the engine.
/// </para>
/// </remarks>
public sealed class DrawingExtentConversionTests
{
    /// <summary>The fixture this file converts.</summary>
    private const string Fixture = "LAY/drawing-extent";

    /// <summary>The sheet part, whose <c>xdr</c> reference the control arm removes.</summary>
    private const string SheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>Its relationship part, which declares the drawing and nothing else.</summary>
    private const string SheetRelsPart = "xl/worksheets/_rels/sheet1.xml.rels";

    /// <summary>The element that puts the drawing on the sheet.</summary>
    private const string DrawingElement = "<drawing r:id=\"rId1\"/>";

    /// <summary>
    /// Columns <c>A</c> and <c>B</c>, which §4.2(e) puts in front of the first stated cell:
    /// two of the fixture's 56.25 pt columns. The whole of the difference between the two arms.
    /// </summary>
    private const double TwoColumnsPt = 112.5;

    /// <summary>
    /// Two pages, through the protocol — the claim the work item exists to deliver, and the one
    /// the layout suite's own end-to-end test cannot make about a conversion.
    /// </summary>
    /// <remarks>
    /// <c>A2:M16</c> is thirteen 56.25 pt columns — 731.25 pt against a US Letter portrait body of
    /// 511.2 — so §6.3 cuts it into two column strips and the second carries no cell. Both halves
    /// are asserted: a run that emitted two pages for some other reason would have text on the
    /// second one, and a run that dropped clause (e) has one page of two cells.
    /// </remarks>
    [Fact]
    public void The_anchored_frames_put_a_conversion_of_the_fixture_on_a_second_page()
    {
        using ConversionRunResult run = Convert(InputPath);

        run.Report.PageCount.ShouldBe(2);

        DocumentIr ir = EmittedIr(run);
        ir.Pages.Count.ShouldBe(run.Report.PageCount);
        Text(ir, 0).Count.ShouldBe(2, "the fixture states two cells and both are on the first strip.");
        Text(ir, 1).ShouldBeEmpty("the second strip is columns the anchors reach and no cell does.");
    }

    /// <summary>
    /// Where the text lands, which is what makes the page count a statement about the rectangle
    /// rather than about the page size: printing starts at column <c>A</c>, two columns left of
    /// the first cell the sheet states.
    /// </summary>
    /// <remarks>
    /// The two values are the committed <c>expected.ir.json</c>'s, and they are arithmetic:
    /// <c>Alpha</c> is left-aligned in <c>C4</c> at 50.4 (the body's left edge) + 2 × 56.25 +
    /// 1.5 (§8's cell padding), and <c>7</c> is right-aligned in <c>D5</c>. A run whose used range
    /// began at <c>C</c> — the two cells alone, which is what clause (e) removed produces — puts
    /// both of them <see cref="TwoColumnsPt"/> to the left.
    /// </remarks>
    [Fact]
    public void The_printed_rectangle_starts_two_columns_left_of_the_first_stated_cell()
    {
        using ConversionRunResult run = Convert(InputPath);

        Text(EmittedIr(run), 0)
            .Select(static text => (text.Unicode, text.XPt))
            .ShouldBe([("Alpha", 164.4), ("7", 268.3248)]);
    }

    /// <summary>
    /// The control arm: the same workbook with no drawing part is one page, and every text op on
    /// it sits exactly two columns left of where the frames put it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is what attributes the second page to the anchors. Without it the test above says only
    /// that this workbook paginates to two pages, which a wider column or a smaller body would say
    /// too; with it, the only difference between the two runs is whether
    /// <c>xl/drawings/drawing1.xml</c> is in the package, and the difference in the answer is the
    /// whole of §4.2(e)'s contribution.
    /// </para>
    /// <para>
    /// The offset is asserted per op rather than as a page count alone because a page count is one
    /// bit: the geometry is what says the rectangle moved from <c>C4:D5</c> to <c>A2:M16</c> and
    /// not merely that something about the run changed.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_same_workbook_with_its_drawing_part_removed_is_one_page_two_columns_to_the_left()
    {
        using var scratch = new OutputDirectory();

        using ConversionRunResult anchored = Convert(InputPath);
        using ConversionRunResult bare = Convert(WithoutTheDrawingPart(scratch.FullPath));

        bare.Report.PageCount.ShouldBe(1);
        anchored.Report.PageCount.ShouldBe(2);

        IReadOnlyList<IrTextOp> before = Text(EmittedIr(anchored), 0);
        IReadOnlyList<IrTextOp> after = Text(EmittedIr(bare), 0);

        after.Select(static text => text.Unicode)
            .ShouldBe(before.Select(static text => text.Unicode));

        for (int at = 0; at < before.Count; at++)
        {
            after[at].XPt.ShouldBe(before[at].XPt - TwoColumnsPt, 1e-9);
        }
    }

    /// <summary>The fixture's committed input.</summary>
    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    /// <summary>One conversion of one workbook, with the IR written beside the document.</summary>
    private static ConversionRunResult Convert(string path) =>
        ConversionRun.Run(emitIr: true, path: path);

    /// <summary>The IR the run emitted.</summary>
    private static DocumentIr EmittedIr(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));

    /// <summary>
    /// The text ops of one page, in emission order: the cells and only the cells.
    /// </summary>
    private static IReadOnlyList<IrTextOp> Text(DocumentIr ir, int page) =>
        [.. ir.Pages[page].Ops.OfType<IrTextOp>()];

    /// <summary>
    /// The fixture's package with its drawing removed: the two <c>xl/drawings/</c> parts, the
    /// sheet's relationship part — which declares the drawing and nothing else — and the
    /// <c>xdr</c> reference in the sheet itself.
    /// </summary>
    /// <param name="directory">A scratch directory to write into.</param>
    /// <returns>The path of the rewritten workbook.</returns>
    /// <remarks>
    /// All three, and not just the part: leaving the reference behind would point the parse at a
    /// target that is not there, which is a different code path and would confound the arm with a
    /// missing-part warning. What this produces is an ordinary workbook that never had a drawing.
    /// </remarks>
    private static string WithoutTheDrawingPart(string directory)
    {
        string path = Path.Combine(directory, "no-drawing.xlsx");

        using ZipArchive source = ZipFile.OpenRead(InputPath);
        using FileStream file = File.Create(path);
        using var target = new ZipArchive(file, ZipArchiveMode.Create);

        foreach (ZipArchiveEntry entry in source.Entries)
        {
            if (entry.FullName.StartsWith("xl/drawings/", StringComparison.Ordinal)
                || string.Equals(entry.FullName, SheetRelsPart, StringComparison.Ordinal))
            {
                continue;
            }

            using Stream reading = entry.Open();
            using Stream writing = target.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();

            if (!string.Equals(entry.FullName, SheetPart, StringComparison.Ordinal))
            {
                reading.CopyTo(writing);
                continue;
            }

            using var text = new StreamReader(reading, Encoding.UTF8);
            string sheet = text.ReadToEnd();

            // The arm is only a control if the element was there to remove: a fixture edit that
            // renamed the relationship id would otherwise leave both runs identical and green.
            sheet.Contains(DrawingElement, StringComparison.Ordinal)
                .ShouldBeTrue($"{SheetPart} of {Fixture} no longer states {DrawingElement}.");

            using var rewritten = new StreamWriter(writing, new UTF8Encoding(false));
            rewritten.Write(sheet.Replace(DrawingElement, string.Empty, StringComparison.Ordinal));
        }

        return path;
    }
}
