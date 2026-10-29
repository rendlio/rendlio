namespace Rendlio.Ir.Tests;

/// <summary>
/// The input contract of the *emitter* fixtures — the fixture kind whose input is a committed,
/// hand-authored display list rather than a workbook, because FS-07 §1 states the PDF emitter's
/// contract over a <see cref="DocumentIr"/> and §10 rasterises PNG from the same one
/// (<c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.5, REG004's <c>input.ir.json</c> slot).
/// <para>
/// The emitters do not exist yet, so what is checkable today is the input itself, and it is worth
/// checking: an <c>input.ir.json</c> that had drifted out of canonical form, or that no longer
/// carried the geometry its README describes, would still be a valid fixture directory to
/// <c>gen-features</c> — REG004 asks only that the file is there — and the drift would surface as
/// a puzzling rasteriser failure months later. These tests are the half of the contract the
/// registry validator deliberately does not own.
/// </para>
/// </summary>
public sealed class EmitterFixtureInputTests
{
    private const string DpiScalingInput = "PNG/dpi-scaling/input.ir.json";

    /// <summary>The page whose sides are whole inches, so FS-07 §10.1's ceil never fires.</summary>
    private const int ExactPage = 0;

    /// <summary>The page whose sides are not, so at these dpi values both sides round up.</summary>
    private const int CeilPage = 1;

    [Fact]
    public void Input_IsAValidIrDocument()
    {
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(DpiScalingInput));

        IrValidationResult result = IrValidator.Validate(document);

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    [Fact]
    public void Input_IsItsOwnCanonicalForm()
    {
        // FS-08 §6 is what makes a committed display list reviewable: one document, one form. A
        // hand-edited input that no longer round-trips is the first sign it was edited by hand
        // into something the producers could never emit.
        byte[] committed = Goldens.ReadAllBytes(DpiScalingInput);

        byte[] rewritten = IrJson.WriteUtf8(IrJson.ReadUtf8(committed));

        Goldens.AssertBytesEqual(committed, rewritten, DpiScalingInput);
    }

    [Fact]
    public void Input_IsCommittedWithLfEndingsAndNoBom()
    {
        byte[] bytes = Goldens.ReadAllBytes(DpiScalingInput);

        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.DoesNotContain<byte>((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
    }

    [Theory]
    [InlineData(96, 288, 192, 267, 134)]
    [InlineData(150, 450, 300, 417, 209)]
    [InlineData(300, 900, 600, 834, 417)]
    [InlineData(600, 1800, 1200, 1667, 834)]
    public void Input_CarriesOneExactPageAndOneThatRoundsUp(
        int dpi,
        int exactWidthPx,
        int exactHeightPx,
        int ceilWidthPx,
        int ceilHeightPx)
    {
        // The fixture's subject is FS-07 §10.1's `ceil`, and one page cannot show it: a rasteriser
        // that truncated, or rounded to nearest, would agree with the 3in x 2in page at every dpi.
        // So the pair is the fixture, and this pins the pair — page sizes edited to two exact ones
        // would keep the fixture's name while losing what it separates.
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(DpiScalingInput));

        Assert.Equal(2, document.Pages.Count);

        IrPage exact = document.Pages[ExactPage];
        Assert.True(IsWholePixels(exact.WidthPt, dpi), $"page 1 width is fractional at {dpi} dpi");
        Assert.True(IsWholePixels(exact.HeightPt, dpi), $"page 1 height is fractional at {dpi} dpi");
        Assert.Equal(exactWidthPx, Pixels(exact.WidthPt, dpi));
        Assert.Equal(exactHeightPx, Pixels(exact.HeightPt, dpi));

        IrPage rounded = document.Pages[CeilPage];
        Assert.False(IsWholePixels(rounded.WidthPt, dpi), $"page 2 width is whole at {dpi} dpi");
        Assert.False(IsWholePixels(rounded.HeightPt, dpi), $"page 2 height is whole at {dpi} dpi");
        Assert.Equal(ceilWidthPx, Pixels(rounded.WidthPt, dpi));
        Assert.Equal(ceilHeightPx, Pixels(rounded.HeightPt, dpi));
    }

    /// <summary>FS-07 §10.1's formula, written here only to describe the fixture — the rasteriser owns its own.</summary>
    private static int Pixels(double sidePt, int dpi) => (int)Math.Ceiling(sidePt * dpi / 72.0);

    private static bool IsWholePixels(double sidePt, int dpi) => sidePt * dpi % 72.0 == 0.0;
}
