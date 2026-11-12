namespace Rendlio.Ir.Tests;

/// <summary>
/// The input contract of the *emitter* fixtures — the fixture kind whose input is a committed,
/// hand-authored display list rather than a workbook, because FS-07 §1 states the PDF emitter's
/// contract over a <see cref="DocumentIr"/> and §10 rasterises PNG from the same one
/// (<c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.5, REG004's <c>input.ir.json</c> slot).
/// <para>
/// The emitters did not exist when these were written, so the input itself was what could be
/// checked, and it is still worth checking: an <c>input.ir.json</c> that had drifted out of
/// canonical form, or that no longer carried the geometry its README describes, would still be a
/// valid fixture directory to <c>gen-features</c> — REG004 asks only that the file is there — and
/// the drift would surface as a puzzling rasteriser failure months later. These tests are the half
/// of the contract the registry validator deliberately does not own.
/// </para>
/// <para>
/// The kind-wide checks run over the inputs <em>discovered</em> under <c>spec/fixtures/</c> rather
/// than over a list. FS-07's Fixtures table names rows that have not landed in this tree yet —
/// every one of them but <c>PDF/size-budget</c> an emitter fixture, that row being the generated
/// exception that lands with <c>gen.json</c> and no <c>input.ir.json</c> — and each of those has
/// to inherit this contract without its author remembering to add itself here: the kind is keyed
/// on the filename, so the filename is what finds them.
/// <see cref="Inputs_AreDiscovered_AndIncludeTheWorkedExample"/> is what stops that discovery from
/// quietly finding nothing.
/// </para>
/// </summary>
public sealed class EmitterFixtureInputTests
{
    /// <summary>The filename that declares the emitter kind and fills its REG004 slot (§6.5).</summary>
    private const string EmitterInputFileName = "input.ir.json";

    /// <summary>The worked example FS-07's other rows are copied from.</summary>
    private const string DpiScaling = "PNG/dpi-scaling";

    private const string DpiScalingInput = DpiScaling + "/" + EmitterInputFileName;

    /// <summary>FS-07 §4's row: the run whose per-glyph positions the shared placement resolves.</summary>
    private const string TextPlacement = "PNG/text-placement";

    private const string TextPlacementInput = TextPlacement + "/" + EmitterInputFileName;

    /// <summary>The page whose sides are whole inches, so FS-07 §10.1's ceil never fires.</summary>
    private const int ExactPage = 0;

    /// <summary>The page whose sides are not, so at these dpi values both sides round up.</summary>
    private const int CeilPage = 1;

    /// <summary>Every emitter fixture input under <c>spec/fixtures/</c>, forward-slashed and ordinal.</summary>
    public static TheoryData<string> Inputs
    {
        get
        {
            TheoryData<string> data = [];
            foreach (string input in Discover())
            {
                data.Add(input);
            }

            return data;
        }
    }

    [Fact]
    public void Inputs_AreDiscovered_AndIncludeTheWorkedExample()
    {
        // The self-check the theories below depend on: a moved fixtures root or a renamed input
        // slot would leave every one of them running over an empty set and reporting a clean pass.
        string[] discovered = Discover();

        Assert.NotEmpty(discovered);
        Assert.Contains(DpiScalingInput, discovered);
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Input_IsAValidIrDocument(string relativePath)
    {
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(relativePath));

        IrValidationResult result = IrValidator.Validate(document);

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Input_IsItsOwnCanonicalForm(string relativePath)
    {
        // FS-08 §6 is what makes a committed display list reviewable: one document, one form. A
        // hand-edited input that no longer round-trips is the first sign it was edited by hand
        // into something the producers could never emit.
        byte[] committed = Goldens.ReadAllBytes(relativePath);

        byte[] rewritten = IrJson.WriteUtf8(IrJson.ReadUtf8(committed));

        Goldens.AssertBytesEqual(committed, rewritten, relativePath);
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Input_IsCommittedWithLfEndingsAndNoBom(string relativePath)
    {
        byte[] bytes = Goldens.ReadAllBytes(relativePath);

        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.DoesNotContain<byte>((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void Input_CarriesPagesThatCarryOps(string relativePath)
    {
        // What an emitter fixture is *for* is what the emitter does with a known display list, so
        // an input with no pages, or with a page holding no ops, has lost its subject while
        // staying a perfectly valid fixture directory: an empty page is valid IR (IrValidator has
        // nothing to object to) and is trivially its own canonical form, so neither check above
        // would notice. This is the one that does.
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(relativePath));

        Assert.NotEmpty(document.Pages);
        Assert.All(document.Pages, page => Assert.NotEmpty(page.Ops));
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

    [Fact]
    public void Input_CarriesTheGeometryItsReadmeDescribes()
    {
        // The README's "Inside the page": an opaque white background (PNG has no intrinsic one —
        // FS-07 §10.2), one filled rectangle, and one 1 pt rule across the middle, so that a raster
        // can be compared on something other than its pixel dimensions. Those ops are the half of
        // the fixture the dpi theory above does not describe, and the rasteriser's own assertions
        // will be written against them, so they are pinned before it exists rather than after.
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(DpiScalingInput));

        // Page 1's inset is half an inch on both axes; page 2's is fractional at 96 dpi.
        AssertPageGeometry(document.Pages[ExactPage], new IrRect(36.0, 36.0, 144.0, 72.0));
        AssertPageGeometry(document.Pages[CeilPage], new IrRect(30.0, 25.0, 140.0, 50.0));
    }

    [Fact]
    public void Input_CarriesThePinnedProvenanceItsReadmeClaims()
    {
        // The README's "Provenance". `engineVersion` matters most: it is pinned to 0.0.0 so the
        // committed input does not churn on every release (FS-08 OPEN-4), and a regeneration that
        // stamped a real version would put this fixture — and the FS-07 rows copied from it — into
        // the diff of every release from then on.
        DocumentIr document = IrJson.ReadUtf8(Goldens.ReadAllBytes(DpiScalingInput));

        Assert.Equal("0.0.0", document.Meta.EngineVersion);
        Assert.Equal(IrFixtures.EmptyInputSha256, document.Meta.SourceSha256);
        Assert.True(document.Meta.Deterministic);
        Assert.Empty(document.Fonts);
        Assert.Empty(document.Images);
    }

    [Fact]
    public void TextPlacement_CarriesTheRunItsReadmeTabulates()
    {
        // spec/fixtures/PNG/text-placement/README.md, "The run": seven glyphs of Carlito Regular at
        // 32 pt, with the gids and advances read out of the face's own cmap and hmtx and the
        // offsets chosen for the arithmetic. Transcribed here so that numbers edited in the file
        // cannot leave the README describing a run that is no longer in it — the rasteriser's own
        // assertions and GlyphPlacementTests are both written against this table.
        IrTextOp run = Runs()[0];

        Assert.Equal(0, run.FontId);
        Assert.Equal(32.0, run.SizePt);
        Assert.Equal(24.0, run.XPt);
        Assert.Equal(54.0, run.YBaselinePt);
        Assert.Equal(IrTextDirection.Ltr, run.Dir);
        Assert.Equal("Rendlio", run.Unicode);

        Assert.Equal(
            [
                new IrGlyph(33, 17.375, 0.0, 0.0),
                new IrGlyph(59, 15.9219, -2.0, -3.0),
                new IrGlyph(109, 16.8125, 0.0, -6.0),
                new IrGlyph(55, 16.8125, 2.5, -8.0),
                new IrGlyph(1140, 7.3438, 0.0, -6.0),
                new IrGlyph(98, 7.3438, 0.0, -3.0),
                new IrGlyph(111, 16.875, 0.0, 0.0),
            ],
            run.Glyphs);

        // The face the README's Provenance names, by its real digest rather than a stand-in: the
        // rasteriser's assertions hand the bytes behind this digest to FS-07 §11's seam, so a
        // fixture naming some other face would be asserting about a font nothing renders.
        IrFont font = Assert.Single(Document(TextPlacementInput).Fonts);
        Assert.Equal(new IrFont(0, "Carlito", 400, Italic: false, CarlitoRegularSha256), font);
    }

    [Fact]
    public void TextPlacement_CarriesBothDirectionsOverIdenticalGlyphs()
    {
        // The rtl control, and the whole of what makes it one: FS-08 §3.1 puts glyphs in visual
        // order, so `dir` changes nothing, and the page proves it by carrying the same seven glyphs
        // twice — once ltr, once rtl — at the same x, 54 pt apart. Two runs that had drifted apart
        // would still rasterise to two lines of text and would compare nothing.
        IrTextOp[] runs = Runs();

        Assert.Equal(2, runs.Length);
        Assert.Equal(IrTextDirection.Ltr, runs[0].Dir);
        Assert.Equal(IrTextDirection.Rtl, runs[1].Dir);

        Assert.Equal(runs[0].Glyphs, runs[1].Glyphs);
        Assert.Equal(runs[0].XPt, runs[1].XPt);
        Assert.Equal(runs[0].SizePt, runs[1].SizePt);
        Assert.Equal(runs[0].FontId, runs[1].FontId);
        Assert.Equal(runs[0].Rgba, runs[1].Rgba);
        Assert.Equal(54.0, runs[1].YBaselinePt - runs[0].YBaselinePt);
    }

    [Fact]
    public void TextPlacement_CarriesAGlyphWithBothOffsetsNonZero()
    {
        // The firing control for this fixture's whole subject. A run whose every dx and dy is 0
        // is valid IR, is its own canonical form, carries pages that carry ops — so every check
        // above passes — and leaves FS-07 §4's formula indistinguishable from a naive pen walk,
        // which is the one reading this directory exists to exclude. At least one glyph has to
        // carry both, because the PDF path branches on dy alone (§4: a run whose dy are all 0 is
        // one TJ array) and the x half would then never be exercised on the branch that matters.
        foreach (IrTextOp run in Runs())
        {
            Assert.Contains(run.Glyphs, glyph => glyph.DxPt != 0.0 && glyph.DyPt != 0.0);
            Assert.Contains(run.Glyphs, glyph => glyph.DxPt < 0.0);
            Assert.Contains(run.Glyphs, glyph => glyph.DxPt > 0.0);

            // And the advances are not all equal either: a run of one repeated advance cannot tell
            // Σ_{i<k} from k × adv.
            Assert.True(
                run.Glyphs.Select(static glyph => glyph.AdvPt).Distinct().Count() >= 3,
                "the run's advances no longer separate a running sum from a constant step");
        }
    }

    /// <summary>The digest of the vendored <c>Carlito-Regular.ttf</c> its manifest records.</summary>
    private const string CarlitoRegularSha256 =
        "f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595";

    /// <summary>The text runs of <c>PNG/text-placement</c>'s single page, in op order.</summary>
    /// <returns>The two runs.</returns>
    private static IrTextOp[] Runs() =>
        [.. Assert.Single(Document(TextPlacementInput).Pages).Ops.OfType<IrTextOp>()];

    /// <summary>Reads one committed emitter input.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>.</param>
    /// <returns>The document.</returns>
    private static DocumentIr Document(string relativePath) =>
        IrJson.ReadUtf8(Goldens.ReadAllBytes(relativePath));

    /// <summary>Asserts the three ops the README describes, against the page's own dimensions.</summary>
    /// <param name="page">The page to check.</param>
    /// <param name="inset">The filled rectangle the README places inside it.</param>
    private static void AssertPageGeometry(IrPage page, IrRect inset)
    {
        Assert.Equal(3, page.Ops.Count);

        IrFillRectOp background = Assert.IsType<IrFillRectOp>(page.Ops[0]);
        Assert.Equal(new IrRect(0.0, 0.0, page.WidthPt, page.HeightPt), background.Rect);
        Assert.Equal(0xFFFFFFFFu, background.Rgba);

        IrFillRectOp rectangle = Assert.IsType<IrFillRectOp>(page.Ops[1]);
        Assert.Equal(inset, rectangle.Rect);
        Assert.Equal(0x4472C4FFu, rectangle.Rgba);

        IrLineOp rule = Assert.IsType<IrLineOp>(page.Ops[2]);
        double middle = page.HeightPt / 2.0;
        Assert.Equal(new IrLineOp(0.0, middle, page.WidthPt, middle, 0x000000FFu, 1.0), rule);
    }

    /// <summary>Every emitter fixture input in the tree, so a new one inherits the checks above.</summary>
    /// <returns>Paths under <c>spec/fixtures/</c>, forward-slashed, in ordinal order.</returns>
    private static string[] Discover()
    {
        string root = Goldens.ResolveRepositoryPath("spec/fixtures");

        return
        [
            .. Directory.EnumerateFiles(root, EmitterInputFileName, SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'))
                .OrderBy(path => path, StringComparer.Ordinal),
        ];
    }

    /// <summary>FS-07 §10.1's formula, written here only to describe the fixture — the rasteriser owns its own.</summary>
    private static int Pixels(double sidePt, int dpi) => (int)Math.Ceiling(sidePt * dpi / 72.0);

    private static bool IsWholePixels(double sidePt, int dpi) => sidePt * dpi % 72.0 == 0.0;
}
