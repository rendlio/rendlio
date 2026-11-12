using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/PDF/size-budget</c>: a display list whose emitted content
/// streams cross FS-07 §12's 50 MB budget, built at test run rather than committed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paint ops, not padding.</b> §12 measures the bytes an emitter produced, so the input has to be
/// something the emitter really wrote: a synthetic 51 MB stream with a padded object in it would
/// cross the budget without a single operand having gone through <see cref="PdfContentWriter"/>, and
/// would still cross it after the operator table changed underneath. <c>fillRect</c> is the densest
/// op FS-07 §4's implemented rows offer — two operator sequences per op, a paint state and a path —
/// so it is the cheapest honest route to the byte count.
/// </para>
/// <para>
/// <b>Generated, not committed</b> (<c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.5, FS-12 §Fixtures).
/// The <c>input.ir.json</c> an emitter fixture would normally carry is 824,000 ops of canonical
/// JSON — well past "too large to commit" — so the directory holds <c>gen.json</c> and this type
/// reproduces the document from it. <c>SizeBudgetFixtureTests</c> pins every number below against
/// that file, so neither side can move alone.
/// </para>
/// <para>
/// <b>Every operand is the same width, by construction, and that is what makes
/// <see cref="ExpectedByteLength"/> exact.</b> <see cref="PdfOperands.Coordinate"/> writes the
/// shortest round-trip digits, so a coordinate's width depends on its value: <c>100.001</c> is seven
/// characters and <c>100.0001</c> is eight. Every coordinate here is a three-digit integer part plus
/// four decimals whose last digit is never zero, so each is exactly eight characters; every colour
/// component is <see cref="PdfOperands.ColorComponent"/>'s fixed four places, so each is exactly
/// six. The byte count is therefore arithmetic rather than a measurement — and the fixture test
/// compares the arithmetic with the real bytes, which is what catches a formatter whose width moved.
/// </para>
/// </remarks>
internal static class SizeBudgetDocument
{
    /// <summary>The <c>PDF/size-budget</c> fixture, as <c>spec/features.yaml</c> lists it.</summary>
    internal const string Fixture = "PDF/size-budget";

    /// <summary>Its parameters file (REG004's <c>gen.json</c> slot).</summary>
    internal const string GenFile = Fixture + "/gen.json";

    /// <summary>The type <c>gen.json</c> names as the generator.</summary>
    internal const string GeneratorType = "Rendlio.Render.Pdf.Tests.SizeBudgetDocument";

    /// <summary>
    /// Pages the document carries. More than one because §12's "once" is a claim about pages as much
    /// as about ops: a check that had crept inside the page loop would raise eight. Eight rather
    /// than the four that would say the same thing because a page's operator text is held twice
    /// while it is converted — a <see cref="System.Text.StringBuilder"/> and the string it produces
    /// — so halving a page halves the largest transient in the run.
    /// </summary>
    internal const int Pages = 8;

    /// <summary>
    /// <c>fillRect</c> ops per page — the smallest multiple of a thousand that puts
    /// <see cref="Pages"/> pages past the 51 MB FS-07's Fixtures table states for this row
    /// (102,000 lands at 50.58 MB, past the budget but inside the row's stated size; this lands at
    /// 51.08).
    /// </summary>
    internal const int FillRectsPerPage = 103_000;

    /// <summary>US Letter width in points — the geometry below fits inside it.</summary>
    internal const double PageWidthPt = 612;

    /// <summary>
    /// US Letter height in points. Load bearing for <see cref="BytesPerPagePrefix"/>: it is the
    /// <c>H</c> of FS-07 §3's <c>1 0 0 -1 0 H cm</c>, and three digits is what makes that line 18
    /// bytes.
    /// </summary>
    internal const double PageHeightPt = 792;

    /// <summary>
    /// Bytes in a <c>fillRect</c>'s paint-state line: <c>r g b rg</c> at six characters a component,
    /// 6 + 1 + 6 + 1 + 6 + 1 + 2 + LF.
    /// </summary>
    internal const int BytesPerColorLine = 24;

    /// <summary>
    /// Bytes in a <c>fillRect</c>'s path line: <c>x y w h re f</c> at eight characters a coordinate,
    /// 8 × 4 + 3 + 5 + LF.
    /// </summary>
    internal const int BytesPerRectLine = 41;

    /// <summary>Bytes one <c>fillRect</c> contributes — FS-07 §4 writes the row as two lines.</summary>
    internal const int BytesPerFillRect = BytesPerColorLine + BytesPerRectLine;

    /// <summary>Bytes in FS-07 §3's flip prefix for a three-digit page height, LF included.</summary>
    internal const int BytesPerPagePrefix = 18;

    /// <summary>SHA-256 of the empty byte string: this document came from no workbook.</summary>
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>Decimal fractions the coordinate generator draws from, and the divisor for them.</summary>
    private const int FractionUnits = 10_000;

    /// <summary>
    /// How many four-decimal fractions have a non-zero last digit: 999 choices for the leading three
    /// digits, nine for the last.
    /// </summary>
    private const int FractionChoices = 9_000;

    /// <summary>Every op the fixture-scale document carries.</summary>
    internal static int TotalOps => Pages * FillRectsPerPage;

    /// <summary>
    /// The exact byte length <see cref="Build()"/>'s document emits to, from the widths above.
    /// </summary>
    /// <param name="pages">Page count.</param>
    /// <param name="fillRectsPerPage">Ops per page.</param>
    /// <returns>The length in bytes.</returns>
    internal static int ExpectedByteLength(int pages, int fillRectsPerPage) =>
        pages * (BytesPerPagePrefix + (fillRectsPerPage * BytesPerFillRect));

    /// <summary>The fixture-scale document: <see cref="Pages"/> × <see cref="FillRectsPerPage"/>.</summary>
    /// <returns>The display list.</returns>
    internal static DocumentIr Build() => Build(Pages, FillRectsPerPage);

    /// <summary>
    /// The same document at any scale, so the shape can be read at a size a human can hold.
    /// </summary>
    /// <param name="pages">Page count.</param>
    /// <param name="fillRectsPerPage">Ops per page.</param>
    /// <returns>The display list.</returns>
    internal static DocumentIr Build(int pages, int fillRectsPerPage)
    {
        List<IrPage> irPages = new(pages);
        for (int page = 0; page < pages; page++)
        {
            List<IrOp> ops = new(fillRectsPerPage);
            for (int index = 0; index < fillRectsPerPage; index++)
            {
                // Global rather than per-page, so (x, y) is unique across the whole document while
                // the op count — pages × fillRectsPerPage, not either of them alone — stays under
                // FractionChoices squared. x cycles every FractionChoices ops and y advances once
                // per cycle, so the pair repeats only after 9,000² = 81,000,000 ops; the fixture
                // scale is 824,000.
                long op = ((long)page * fillRectsPerPage) + index;
                ops.Add(new IrFillRectOp(Rect(op), Rgba(op)));
            }

            irPages.Add(new IrPage(PageWidthPt, PageHeightPt, ops));
        }

        return new DocumentIr(
            "1.0",
            new IrMeta("0.0.0", EmptySha256, Deterministic: true, Title: null),
            [],
            [],
            irPages);
    }

    /// <summary>
    /// One op's rectangle. The four integer parts differ so a reader can tell the operands apart in
    /// a stream, and they sum to less than the page in both axes so every rectangle is on the page —
    /// FS-07 §1 plays an off-page op anyway, but a fixture that painted off the page would be
    /// claiming something it does not mean to.
    /// </summary>
    /// <param name="op">The op's index in the document.</param>
    /// <returns>The rectangle.</returns>
    private static IrRect Rect(long op) => new(
        Coordinate(100, op),
        Coordinate(200, op / FractionChoices),
        Coordinate(300, (op * 7) + 3),
        Coordinate(400, (op * 13) + 5));

    /// <summary>
    /// A three-digit integer part plus a four-decimal fraction whose last digit is never zero, which
    /// is what pins the operand at eight characters: a trailing zero would be dropped by the
    /// shortest-round-trip form and cost the arithmetic in <see cref="ExpectedByteLength"/> a byte.
    /// </summary>
    /// <param name="wholePt">The integer part, 100–999.</param>
    /// <param name="seed">Any non-negative number; only its value modulo <see cref="FractionChoices"/> matters.</param>
    /// <returns>The coordinate in points.</returns>
    private static double Coordinate(int wholePt, long seed)
    {
        long choice = seed % FractionChoices;
        long fraction = ((choice / 9) * 10) + 1 + (choice % 9);

        // One division of an exact integer, rather than an addition of two doubles: the quotient is
        // the nearest double to the four-decimal value, which is the value PdfOperands.Coordinate
        // rounds to and writes.
        return (((long)wholePt * FractionUnits) + fraction) / (double)FractionUnits;
    }

    /// <summary>
    /// One op's colour, opaque. FS-07 §4 prefixes a translucent fill with a <c>gs</c> and
    /// <see cref="PdfContentWriter"/> refuses one outright, so alpha is fixed at 255 — that row is
    /// <c>F-PDF-alpha</c>'s, not this fixture's.
    /// </summary>
    /// <param name="op">The op's index in the document.</param>
    /// <returns>The colour as 0xRRGGBBAA.</returns>
    private static uint Rgba(long op) =>
        ((uint)(op & 0xFF) << 24)
        | ((uint)((op >> 8) & 0xFF) << 16)
        | ((uint)((op >> 16) & 0xFF) << 8)
        | 0xFFu;
}
