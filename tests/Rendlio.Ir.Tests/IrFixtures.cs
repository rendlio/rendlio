namespace Rendlio.Ir.Tests;

/// <summary>
/// The IR documents behind <c>spec/fixtures/IR/*</c>, built the way a layout producer would build
/// them: raw, unrounded doubles. The goldens hold the canonical form, so every difference between
/// these numbers and the golden text is a canonicalization rule of FS-08 §6 doing its job.
/// </summary>
internal static class IrFixtures
{
    /// <summary>SHA-256 of the empty byte string — this fixture has no workbook (see its README).</summary>
    internal const string EmptyInputSha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>SHA-256 of the ASCII text "Carlito-Regular" — a stand-in for a font file (see the README).</summary>
    internal const string CarlitoRegularSha256 = "ad3748e5c14c5dcf988bcba2b28f406dad8ad84d848699b6848d74fee02f3702";

    /// <summary>SHA-256 of the ASCII text "Carlito-Bold" — a stand-in for a font file (see the README).</summary>
    internal const string CarlitoBoldSha256 = "df294f6fb9c9ecc77d155738d906876989ed3e1d27a6b5a4cfeae95e9b1ac4b9";

    /// <summary>SHA-256 of <see cref="OnePixelPngBase64"/> decoded — the real digest of those 69 bytes.</summary>
    internal const string OnePixelPngSha256 = "be82c36a6dd76c6ed5ae06589c17f2ce8f50e24dcac22ea4e0cc9ab396374203";

    /// <summary>A valid 69-byte 1x1 truecolor PNG (mid-grey), so the fixture image is a real image.</summary>
    internal const string OnePixelPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR42mNoaGgAAAMEAYF1LgG8AAAAAElFTkSuQmCC";

    // A4 in points: 210mm x 297mm at 72 dpi. Deliberately unrounded — the canonical form keeps 1e-4.
    private const double A4WidthPt = 595.2755905511811;
    private const double A4HeightPt = 841.8897637795275;

    /// <summary>
    /// IR/roundtrip-minimal — one page, one fill, one text run. Exercises the canonical number
    /// rules: 1e-4 rounding, negative zero normalized to zero, and integral doubles written bare.
    /// </summary>
    internal static DocumentIr RoundtripMinimal() => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", EmptyInputSha256, Deterministic: true, Title: null),
        [new IrFont(0, "Carlito", 400, Italic: false, EmptyInputSha256)],
        [],
        [
            new IrPage(
                200.0,
                100.0,
                [
                    new IrFillRectOp(new IrRect(0.0, 0.0, 200.0, 100.0), 0xFFFFFFFFu),
                    new IrTextOp(
                        FontId: 0,
                        SizePt: 11.0,
                        Rgba: 0x000000FFu,

                        // 24.499999999999996 canonicalizes to 24.5.
                        XPt: 12.0,
                        YBaselinePt: 24.499999999999996,
                        Dir: IrTextDirection.Ltr,
                        Unicode: "Rendlio",
                        Glyphs:
                        [
                            new IrGlyph(53, 6.41723456, 0.0, 0.0),
                            new IrGlyph(72, 5.5814, 0.0, 0.0),
                            new IrGlyph(81, 6.1094, 0.0, 0.0),
                            new IrGlyph(71, 6.1094, 0.0, 0.0),
                            new IrGlyph(79, 2.6455, 0.0, 0.0),
                            new IrGlyph(76, 2.6455, 0.0, 0.0),

                            // A kern that survives rounding, and a sub-1e-4 dy that becomes 0, not -0.
                            new IrGlyph(82, 6.0006, -0.09999999999999999, -0.00001),
                        ]),
                ]),
        ]);

    /// <summary>
    /// IR/zorder-standard — one page whose ops walk the FS-08 §5 z-order (background, gridlines,
    /// cell fills, CF, borders, content text and CF icon, clipped image, chart, footer). It is also
    /// the coverage fixture for the op table: all nine IR 1.0 ops appear exactly once or more.
    /// </summary>
    internal static DocumentIr ZOrderStandard() => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", EmptyInputSha256, Deterministic: true, Title: "Z-order standard"),
        [
            new IrFont(0, "Carlito", 400, Italic: false, CarlitoRegularSha256),
            new IrFont(1, "Carlito", 700, Italic: false, CarlitoBoldSha256),
        ],
        [new IrImage(0, "png", OnePixelPngSha256, Convert.FromBase64String(OnePixelPngBase64))],
        [
            new IrPage(
                A4WidthPt,
                A4HeightPt,
                [
                    // 1. page background — explicit, never assumed (FS-08 §5).
                    new IrFillRectOp(new IrRect(0.0, 0.0, A4WidthPt, A4HeightPt), 0xFFFFFFFFu),

                    // 2. printed gridlines.
                    new IrLineOp(56.7, 42.5, 56.7, 800.0, 0xD0D7DEFFu, 0.5),
                    new IrLineOp(42.5, 56.7, 552.7, 56.7, 0xD0D7DEFFu, 0.5),

                    // 3. cell fills, row-major.
                    new IrFillRectOp(new IrRect(42.5, 42.5, 80.0, 15.0), 0xFFF2CCFFu),
                    new IrFillRectOp(new IrRect(122.5, 42.5, 80.0, 15.0), 0xFFF2CCFFu),

                    // 4. CF data bar over the cell fill.
                    new IrFillRectOp(new IrRect(122.5, 57.5, 48.32, 13.0), 0x638EC6FFu),

                    // 5. borders, deduplicated shared edges.
                    new IrLineOp(42.5, 42.5, 202.5, 42.5, 0x000000FFu, 1.0),
                    new IrLineOp(42.5, 42.5, 42.5, 57.5, 0x000000FFu, 1.0),

                    // 6. cell content text, then the CF icon.
                    new IrTextOp(
                        FontId: 0,
                        SizePt: 11.0,
                        Rgba: 0x000000FFu,
                        XPt: 45.0,
                        YBaselinePt: 54.0,
                        Dir: IrTextDirection.Ltr,
                        Unicode: "Total",
                        Glyphs:
                        [
                            new IrGlyph(55, 6.0006, 0.0, 0.0),
                            new IrGlyph(82, 6.0006, 0.0, 0.0),
                            new IrGlyph(87, 5.5814, 0.0, 0.0),
                            new IrGlyph(68, 2.6455, 0.0, 0.0),
                            new IrGlyph(79, 2.6455, 0.0, 0.0),
                        ]),
                    new IrFillPathOp(
                        [
                            new IrPathSeg('M', [186.5, 46.0]),
                            new IrPathSeg('L', [194.5, 46.0]),
                            new IrPathSeg('L', [190.5, 53.0]),
                            new IrPathSeg('Z', []),
                        ],
                        0x63BE7BFFu,
                        IrFillRule.Nonzero),

                    // 7. images, clipped to their anchor range, then charts.
                    new IrSaveOp(),
                    new IrClipRectOp(new IrRect(220.0, 42.5, 160.0, 120.0)),
                    new IrImageOp(0, new IrRect(220.0, 42.5, 160.0, 120.0)),
                    new IrRestoreOp(),
                    new IrStrokePathOp(
                        [
                            new IrPathSeg('M', [240.0, 150.0]),
                            new IrPathSeg('C', [280.0, 90.0, 320.0, 130.0, 360.0, 70.0]),
                        ],
                        0x4472C4FFu,
                        1.5,
                        [3.0, 1.5],
                        IrLineCap.Round,
                        IrLineJoin.Bevel),

                    // 8. footer text.
                    new IrTextOp(
                        FontId: 1,
                        SizePt: 8.0,
                        Rgba: 0x595959FFu,
                        XPt: 280.0,
                        YBaselinePt: 810.0,
                        Dir: IrTextDirection.Ltr,
                        Unicode: "Page 1",
                        Glyphs:
                        [
                            new IrGlyph(51, 4.4448, 0.0, 0.0),
                            new IrGlyph(68, 4.0384, 0.0, 0.0),
                            new IrGlyph(74, 4.4448, 0.0, 0.0),
                            new IrGlyph(72, 4.0384, 0.0, 0.0),
                            new IrGlyph(3, 2.0192, 0.0, 0.0),
                            new IrGlyph(20, 4.0384, 0.0, 0.0),
                        ]),
                ]),
        ]);
}
