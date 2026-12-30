namespace Rendlio.Ir.Tests;

/// <summary>
/// One test per row of the FS-08 §7 check table. The validator is a producer-bug detector, so each
/// test mutates a valid fixture into exactly one violation and expects exactly that finding.
/// </summary>
public class IrValidatorTests
{
    [Fact]
    public void Validate_RoundtripMinimalFixture_IsValid()
    {
        IrValidationResult result = IrValidator.Validate(IrFixtures.RoundtripMinimal());

        Assert.True(result.IsValid, Render(result));
    }

    [Fact]
    public void Validate_ZOrderStandardFixture_IsValid()
    {
        IrValidationResult result = IrValidator.Validate(IrFixtures.ZOrderStandard());

        Assert.True(result.IsValid, Render(result));
    }

    [Fact]
    public void Validate_NullDocument_Throws() =>
        Assert.Throws<ArgumentNullException>(() => IrValidator.Validate(null!));

    [Fact]
    public void Validate_ForeignIrVersion_IsReported()
    {
        DocumentIr document = IrFixtures.RoundtripMinimal() with { IrVersion = "2.0" };

        AssertSingle(document, IrValidationErrorCode.UnsupportedIrVersion, "irVersion");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855")]
    [InlineData("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b85")]
    public void Validate_MalformedSourceHash_IsReported(string hash)
    {
        DocumentIr minimal = IrFixtures.RoundtripMinimal();
        DocumentIr document = minimal with { Meta = minimal.Meta with { SourceSha256 = hash } };

        AssertSingle(document, IrValidationErrorCode.InvalidSha256, "meta.sourceSha256");
    }

    [Fact]
    public void Validate_UnexpectedFontWeight_IsReported()
    {
        DocumentIr document = WithFont(new IrFont(0, "Carlito", 500, Italic: false, IrFixtures.EmptyInputSha256));

        AssertSingle(document, IrValidationErrorCode.InvalidFontWeight, "fonts[0].weight");
    }

    [Fact]
    public void Validate_NonDenseFontId_IsReported()
    {
        DocumentIr document = WithFont(new IrFont(7, "Carlito", 400, Italic: false, IrFixtures.EmptyInputSha256));

        AssertSingle(document, IrValidationErrorCode.NonDenseResourceId, "fonts[0].id");
    }

    [Fact]
    public void Validate_UnsupportedImageCodec_IsReported()
    {
        DocumentIr zorder = IrFixtures.ZOrderStandard();
        DocumentIr document = zorder with { Images = [zorder.Images[0] with { Codec = "webp" }] };

        AssertSingle(document, IrValidationErrorCode.UnsupportedImageCodec, "images[0].codec");
    }

    [Fact]
    public void Validate_NonDenseImageId_IsReported()
    {
        DocumentIr zorder = IrFixtures.ZOrderStandard();
        DocumentIr document = zorder with { Images = [zorder.Images[0] with { Id = 3 }] };

        AssertSingle(document, IrValidationErrorCode.NonDenseResourceId, "images[0].id");
    }

    [Fact]
    public void Validate_UnknownFontId_IsReported()
    {
        DocumentIr document = WithOps([
            new IrTextOp(4, 11.0, 0x000000FFu, 0.0, 10.0, IrTextDirection.Ltr, "x", [new IrGlyph(1, 5.0, 0.0, 0.0)]),
        ]);

        AssertSingle(document, IrValidationErrorCode.UnknownFontId, "pages[0].ops[0].fontId");
    }

    [Fact]
    public void Validate_UnknownImageId_IsReported()
    {
        DocumentIr document = WithOps([new IrImageOp(0, new IrRect(0.0, 0.0, 10.0, 10.0))]);

        AssertSingle(document, IrValidationErrorCode.UnknownImageId, "pages[0].ops[0].imageId");
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.0)]
    [InlineData(14400.5)]
    public void Validate_PageSideOutsideThePdfRange_IsReported(double widthPt)
    {
        DocumentIr minimal = IrFixtures.RoundtripMinimal();
        DocumentIr document = minimal with { Pages = [minimal.Pages[0] with { WidthPt = widthPt, Ops = [] }] };

        AssertSingle(document, IrValidationErrorCode.PageSizeOutOfRange, "pages[0].widthPt");
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(14400.0)]
    public void Validate_PageSideAtTheLimit_IsAccepted(double widthPt)
    {
        DocumentIr minimal = IrFixtures.RoundtripMinimal();
        DocumentIr document = minimal with { Pages = [minimal.Pages[0] with { WidthPt = widthPt, Ops = [] }] };

        Assert.True(IrValidator.Validate(document).IsValid);
    }

    [Theory]
    [InlineData(1e39)]
    [InlineData(-1e300)]
    [InlineData(double.MaxValue)]
    public void Validate_ACoordinateNoPdfCanHold_IsReported(double x)
    {
        DocumentIr document = WithOps([new IrFillRectOp(new IrRect(x, 0.0, 1.0, 1.0), 0x000000FFu)]);

        AssertSingle(document, IrValidationErrorCode.MagnitudeOutOfRange, "pages[0].ops[0].rect.x");
    }

    [Theory]
    [InlineData(IrValidator.MaxMagnitudePt)]
    [InlineData(-IrValidator.MaxMagnitudePt)]
    public void Validate_TheFarthestCoordinate_IsAdmitted(double x) =>
        Assert.True(IrValidator.Validate(
            WithOps([new IrFillRectOp(new IrRect(x, 0.0, 1.0, 1.0), 0x000000FFu)])).IsValid);

    [Fact]
    public void Validate_NonFiniteGeometry_IsReported()
    {
        DocumentIr document = WithOps([new IrFillRectOp(new IrRect(double.NaN, 0.0, 1.0, 1.0), 0x000000FFu)]);

        AssertSingle(document, IrValidationErrorCode.NonFiniteValue, "pages[0].ops[0].rect.x");
    }

    [Fact]
    public void Validate_NegativeRectangleSize_IsReported()
    {
        DocumentIr document = WithOps([new IrFillRectOp(new IrRect(0.0, 0.0, -1.0, 1.0), 0x000000FFu)]);

        AssertSingle(document, IrValidationErrorCode.NegativeLength, "pages[0].ops[0].rect.w");
    }

    [Fact]
    public void Validate_NegativeStrokeWidth_IsReported()
    {
        DocumentIr document = WithOps([new IrLineOp(0.0, 0.0, 1.0, 1.0, 0x000000FFu, -0.5)]);

        AssertSingle(document, IrValidationErrorCode.NegativeLength, "pages[0].ops[0].widthPt");
    }

    [Fact]
    public void Validate_UnclosedSave_IsReported()
    {
        DocumentIr document = WithOps([new IrSaveOp(), new IrClipRectOp(new IrRect(0.0, 0.0, 1.0, 1.0))]);

        AssertSingle(document, IrValidationErrorCode.UnbalancedSave, "pages[0].ops");
    }

    [Fact]
    public void Validate_RestoreWithoutSave_IsReported()
    {
        DocumentIr document = WithOps([new IrSaveOp(), new IrRestoreOp(), new IrRestoreOp()]);

        AssertSingle(document, IrValidationErrorCode.UnbalancedRestore, "pages[0].ops[2]");
    }

    [Fact]
    public void Validate_ClipOutsideSave_IsReported()
    {
        DocumentIr document = WithOps([new IrClipRectOp(new IrRect(0.0, 0.0, 1.0, 1.0))]);

        AssertSingle(document, IrValidationErrorCode.ClipOutsideSave, "pages[0].ops[0]");
    }

    [Fact]
    public void Validate_NestedSaveRestore_IsAccepted()
    {
        DocumentIr document = WithOps([
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(0.0, 0.0, 10.0, 10.0)),
            new IrSaveOp(),
            new IrClipRectOp(new IrRect(1.0, 1.0, 5.0, 5.0)),
            new IrRestoreOp(),
            new IrRestoreOp(),
        ]);

        Assert.True(IrValidator.Validate(document).IsValid);
    }

    [Fact]
    public void Validate_GlyphsWithoutUnicode_IsReported()
    {
        DocumentIr document = WithOps([
            new IrTextOp(0, 11.0, 0x000000FFu, 0.0, 10.0, IrTextDirection.Ltr, string.Empty, [new IrGlyph(1, 5.0, 0.0, 0.0)]),
        ]);

        AssertSingle(document, IrValidationErrorCode.MissingUnicode, "pages[0].ops[0].unicode");
    }

    [Fact]
    public void Validate_EmptyRunWithoutGlyphs_IsAccepted()
    {
        DocumentIr document = WithOps([
            new IrTextOp(0, 11.0, 0x000000FFu, 0.0, 10.0, IrTextDirection.Ltr, string.Empty, []),
        ]);

        Assert.True(IrValidator.Validate(document).IsValid);
    }

    [Fact]
    public void Validate_EmptyPath_IsReported()
    {
        DocumentIr document = WithOps([new IrFillPathOp([], 0x000000FFu, IrFillRule.Nonzero)]);

        AssertSingle(document, IrValidationErrorCode.EmptyPath, "pages[0].ops[0].path");
    }

    [Fact]
    public void Validate_PathNotStartingWithMoveTo_IsReported()
    {
        DocumentIr document = WithOps([
            new IrFillPathOp([new IrPathSeg('L', [1.0, 1.0])], 0x000000FFu, IrFillRule.Nonzero),
        ]);

        AssertSingle(document, IrValidationErrorCode.PathMustStartWithMoveTo, "pages[0].ops[0].path[0].cmd");
    }

    [Fact]
    public void Validate_UnknownPathCommand_IsReported()
    {
        DocumentIr document = WithOps([
            new IrFillPathOp([new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('Q', [1.0, 1.0, 2.0, 2.0])], 0x000000FFu, IrFillRule.Nonzero),
        ]);

        AssertSingle(document, IrValidationErrorCode.InvalidPathCommand, "pages[0].ops[0].path[1].cmd");
    }

    [Theory]
    [InlineData('M', 1)]
    [InlineData('L', 3)]
    [InlineData('C', 4)]
    [InlineData('Z', 2)]
    public void Validate_WrongPathArgumentCount_IsReported(char command, int argumentCount)
    {
        double[] args = new double[argumentCount];
        IrPathSeg segment = new(command, args);
        IReadOnlyList<IrPathSeg> path = command == 'M' ? [segment] : [new IrPathSeg('M', [0.0, 0.0]), segment];
        DocumentIr document = WithOps([new IrFillPathOp(path, 0x000000FFu, IrFillRule.Nonzero)]);

        Assert.Contains(
            IrValidator.Validate(document).Errors,
            error => error.Code == IrValidationErrorCode.InvalidPathArgumentCount);
    }

    [Fact]
    public void Validate_EmptyDashArray_IsReported()
    {
        DocumentIr document = WithOps([new IrLineOp(0.0, 0.0, 1.0, 1.0, 0x000000FFu, 1.0, [])]);

        AssertSingle(document, IrValidationErrorCode.EmptyDash, "pages[0].ops[0].dash");
    }

    [Fact]
    public void Validate_NegativeDashLength_IsReported()
    {
        DocumentIr document = WithOps([new IrLineOp(0.0, 0.0, 1.0, 1.0, 0x000000FFu, 1.0, [2.0, -1.0])]);

        AssertSingle(document, IrValidationErrorCode.NegativeLength, "pages[0].ops[0].dash[1]");
    }

    [Fact]
    public void Validate_UndefinedEnumValue_IsReported()
    {
        DocumentIr document = WithOps([
            new IrFillPathOp([new IrPathSeg('M', [0.0, 0.0])], 0x000000FFu, (IrFillRule)42),
        ]);

        AssertSingle(document, IrValidationErrorCode.UndefinedEnumValue, "pages[0].ops[0].fillRule");
    }

    [Fact]
    public void Validate_ReportsEveryFindingNotJustTheFirst()
    {
        DocumentIr document = WithOps([
            new IrFillRectOp(new IrRect(double.NaN, 0.0, -1.0, 1.0), 0x000000FFu),
            new IrRestoreOp(),
        ]);

        IrValidationResult result = IrValidator.Validate(document);

        Assert.False(result.IsValid);
        Assert.Equal(3, result.Errors.Count);
    }

    [Fact]
    public void ValidationError_RendersPathAndMessage()
    {
        IrValidationError error = new(IrValidationErrorCode.EmptyPath, "pages[0].ops[0].path", "a path needs at least one segment.");

        Assert.Equal("pages[0].ops[0].path: a path needs at least one segment.", error.ToString());
    }

    [Fact]
    public void Validate_SaveAndRestore_BalanceWithinEachPage_NotAcrossPages()
    {
        // FS-08 §7 says "within the page": a page may not borrow the save depth of its neighbour,
        // because emitters reset graphics state per page. Both halves must be reported.
        DocumentIr minimal = IrFixtures.RoundtripMinimal();
        DocumentIr document = minimal with
        {
            Pages =
            [
                minimal.Pages[0] with { Ops = [new IrSaveOp()] },
                minimal.Pages[0] with { Ops = [new IrRestoreOp()] },
            ],
        };

        IrValidationResult result = IrValidator.Validate(document);

        Assert.Equal(2, result.Errors.Count);
        Assert.Equal(IrValidationErrorCode.UnbalancedSave, result.Errors[0].Code);
        Assert.Equal("pages[0].ops", result.Errors[0].Path);
        Assert.Equal(IrValidationErrorCode.UnbalancedRestore, result.Errors[1].Code);
        Assert.Equal("pages[1].ops[0]", result.Errors[1].Path);
    }

    private static DocumentIr WithOps(IReadOnlyList<IrOp> ops)
    {
        DocumentIr minimal = IrFixtures.RoundtripMinimal();
        return minimal with { Pages = [minimal.Pages[0] with { Ops = ops }] };
    }

    private static DocumentIr WithFont(IrFont font)
    {
        DocumentIr minimal = IrFixtures.RoundtripMinimal();
        return minimal with { Fonts = [font], Pages = [minimal.Pages[0] with { Ops = [] }] };
    }

    private static void AssertSingle(DocumentIr document, IrValidationErrorCode code, string path)
    {
        IrValidationResult result = IrValidator.Validate(document);

        IrValidationError error = Assert.Single(result.Errors);
        Assert.Equal(code, error.Code);
        Assert.Equal(path, error.Path);
    }

    private static string Render(IrValidationResult result) => string.Join('\n', result.Errors);
}
