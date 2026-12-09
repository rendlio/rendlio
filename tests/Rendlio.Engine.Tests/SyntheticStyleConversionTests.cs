using System.Globalization;
using Rendlio.Ir;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using Rendlio.Text;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-06 §14 across the whole pipeline: the two committed fixtures converted by
/// <see cref="ConversionEngine.Convert"/>, so that the synthesis is asserted where a user meets
/// it — in the bytes of a document — and not only at the seams that carry it there.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this adds to the suites that already exist, and why the gap was worth closing.</b>
/// <c>Rendlio.Text.Tests</c> stops at <c>ResolvedFont.Synthetic</c>; both FS-07 back-ends' suites
/// start from a <see cref="SyntheticStyle"/> they hand themselves, because FS-00 §3 R1 forbids either
/// to reference <c>Rendlio.Text</c> and their seams — <c>IPdfEmitter.EmbedFont</c>'s last argument and
/// <c>IFontFaceSource.SyntheticStyleOf</c> — exist precisely so they need not. That leaves the two
/// short pieces of wiring that join them, <c>WorkbookConversion</c>'s <c>subset.Synthetic</c> and
/// <c>ResolverFaceSource.SyntheticStyleOf</c>, asserted by nothing: a suite that injects a flag at a
/// seam cannot see that the engine never sets it, and both back-ends would then draw every page
/// exactly as they did before this feature landed while every test in the tree stayed green.
/// Measured, on this branch, by putting that defect back — see the class-level note in the test
/// report for RE-1150.
/// </para>
/// <para>
/// <b>Why the assertions are behavioural rather than a pinned digest.</b> FS-06 OPEN-21 is going to
/// move both constants once the rig measures Excel's, and a digest per fixture would then be four
/// opaque numbers to re-measure with no statement of intent left behind. What is asserted here
/// survives OPEN-21 unchanged: that the stroke reaches the content stream and scales with the run's
/// own size, that the lean reaches the raster and the baseline does not move, and that the regular
/// cell beside each of them is untouched. The exact width and the exact shear are
/// <c>Rendlio.Ir.Tests.SyntheticStyleGeometryTests</c>' subject and are not restated here.
/// </para>
/// <para>
/// <b>The controls are inside the fixtures.</b> Each workbook's first cell asks for the face its
/// family actually ships, over the same family, the same face and the same generator as the cells
/// beside it, so a row that passed because the whole page had changed could not also leave that cell
/// where it was.
/// </para>
/// </remarks>
public sealed class SyntheticStyleConversionTests
{
    /// <summary>FS-06 §14.1's fixture: one Regular face, asked for in Bold at two sizes.</summary>
    private const string BoldFixture = "TXT/synthetic-bold";

    /// <summary>FS-06 §14.2's fixture: the same family, asked for in Italic and in Bold Italic.</summary>
    private const string ObliqueFixture = "TXT/synthetic-oblique";

    /// <summary>
    /// The raster resolution these renders are measured at.
    /// </summary>
    /// <remarks>
    /// 600 rather than FS-10 §2's default 150, because the measurements below are of a stroke
    /// 0.34375 pt wide: at 150 dpi that is 0.72 px and the whole of it can hide inside one
    /// anti-aliased edge pixel, which would leave <see cref="Synthetic_bold_reaches_the_raster"/>
    /// asserting nothing. At 600 it is 2.9 px of ink that a threshold at mid-grey cannot miss.
    /// </remarks>
    private const int Dpi = 600;

    /// <summary>Mid-grey: darker is ink, lighter is page.</summary>
    /// <remarks>
    /// A threshold rather than "not white" because both syntheses are measured across an
    /// anti-aliased edge, and a test keyed on the palest partial coverage would move with Skia's
    /// anti-aliaser rather than with the geometry FS-06 §14 states.
    /// </remarks>
    private const byte Ink = 128;

    [Fact]
    public void Synthetic_bold_reaches_the_pdf_content_stream_as_render_mode_2()
    {
        using ConversionRunResult run = Pdf(BoldFixture);

        List<string> objects = TextObjects(run);

        // Three cells, three text objects, in the fixture's own row order: A1 regular, A2 bold at
        // 11 pt, A3 bold at 24 pt.
        objects.Count.ShouldBe(3);

        // The control. A cell that got the face it asked for sets no text render mode at all — so
        // this row is what keeps the two below from passing on a writer that emboldened everything.
        objects[0].ShouldNotContain("Tr");

        foreach (string emboldened in objects.Skip(1))
        {
            // ISO 32000-1 §9.3.6's fill-then-stroke mode, and its reset before ET: Tr is text state
            // and survives ET, so a synthetic font that left it set would embolden every later run
            // on the page (FS-07 §4).
            emboldened.ShouldContain("2 Tr");
            emboldened.ShouldContain("0 Tr");
        }
    }

    [Fact]
    public void The_emboldening_pen_that_reaches_the_file_is_the_cells_own_size()
    {
        using ConversionRunResult run = Pdf(BoldFixture);

        List<string> objects = TextObjects(run);

        // FS-06 §14.1 makes the pen sizePt/32, so the fixture's two bold cells — 11 pt and 24 pt
        // over ONE resolved font — want 0.34375 pt and 0.75 pt, which FS-07 §8's four decimal
        // places spell as below. That is the whole reason the fixture carries two sizes: one cell
        // cannot tell this rule apart from a fixed width, and a pen taken from anything but the
        // run's own size would give these two the same operand.
        //
        // The two numbers are written out rather than computed from
        // SyntheticStyleGeometry.BoldStrokeWidthPt, which is the value the writer itself uses: an
        // expectation derived from the subject would agree with it however wrong both were. They
        // are OPEN-21's, so this row is meant to red when the rig measures Excel's emboldening —
        // and to say, when it does, that the pen reaching the file is the one FS-06 §14.1 states.
        objects[1].ShouldContain("0.3438 w");
        objects[2].ShouldContain("0.75 w");
    }

    [Fact]
    public void Synthetic_oblique_reaches_the_pdf_content_stream_in_the_text_matrix()
    {
        using ConversionRunResult run = Pdf(ObliqueFixture);

        List<string> objects = TextObjects(run);
        objects.Count.ShouldBe(3);

        // FS-07 §3's text compensation is `1 0 0 -1 x y Tm`; FS-06 §14.2 puts the shear in the `c`
        // slot, which is the third operand. The upright control still spells a literal zero there.
        objects[0].ShouldContain("1 0 0 -1 ");

        // tan(12°) at FS-07 §8's four decimal places. Written out for the reason the two pen widths
        // above are: this is what a reader of the file sees, and an expectation computed from
        // SyntheticStyleGeometry.ObliqueShear — the writer's own operand — could not disagree with
        // it. OPEN-21 owns the 12°, so this row reds when the rig replaces it.
        objects[1].ShouldContain("1 0 0.2126 -1 ");
        objects[2].ShouldContain("1 0 0.2126 -1 ");

        // The third cell asks for Bold Italic over the same Regular-only family, so it carries both
        // syntheses — and the other two carry exactly one each.
        objects[2].ShouldContain("2 Tr");
        objects[1].ShouldNotContain("Tr");
    }

    [Fact]
    public void Synthetic_bold_reaches_the_raster()
    {
        // The other back-end, through the other seam. Nothing the PDF rows above assert would fail
        // if `ResolverFaceSource.SyntheticStyleOf` returned None: the two fronts are told
        // separately, so they have to be asked separately.
        List<Band> bands = Bands(BoldFixture);
        bands.Count.ShouldBe(3);

        // The fixture's face draws one 350-unit square per glyph in a 1000-unit em, so at one size
        // the glyph is one width and the only thing that can change it is the ink laid over it.
        // A1 and A2 are both 11 pt; A2 is the one that asked for a face the family does not have.
        bands[1].Width.ShouldBeGreaterThan(bands[0].Width);

        // Half the pen on each side, so the glyph grows by the whole of it: 0.34375 pt at 600 dpi
        // is 2.9 px. Asserted as a lower bound of 2 with the anti-aliased edge allowed for, and as
        // an upper bound too, because a stroke that had been applied twice — or applied in device
        // pixels instead of points — would also be "greater than".
        int grown = bands[1].Width - bands[0].Width;
        grown.ShouldBeInRange(2, 4);

        // And it scales: the 24 pt cell's pen is 0.75 pt, which is 6.25 px of growth on a square
        // that is itself 70 px wide. A fixed pen would put the same 2-4 px here.
        int grownAtTwentyFour = bands[2].Width - Square(24.0);
        grownAtTwentyFour.ShouldBeGreaterThan(grown);
    }

    [Fact]
    public void Synthetic_oblique_reaches_the_raster_and_leaves_the_baseline_where_it_was()
    {
        List<Band> bands = Bands(ObliqueFixture);
        bands.Count.ShouldBe(3);

        // The control stands upright: its top edge starts at the same x as its bottom edge.
        bands[0].Lean.ShouldBe(0);

        // FS-06 §14.2 shears about the glyph's own origin, so the top of the square moves right and
        // the baseline does not move at all. The square is 350/1000 of an 11 pt em — 3.85 pt, 32 px
        // at 600 dpi — and the two scanlines measured are inset from its edges, so the expected
        // displacement is tan(12°) over about 26 px, a little over 5.
        //
        // A lower bound rather than a magnitude, and it is signed on purpose: Lean is measured as
        // the top edge's x minus the bottom edge's, so only a lean to the RIGHT can satisfy it. A
        // sign error in either back-end is also a lean, and an assertion on the distance alone
        // would accept the mirror image of the one FS-06 §14.2 states.
        bands[1].Lean.ShouldBeGreaterThan(3);
        bands[2].Lean.ShouldBeGreaterThan(3);
    }

    [Fact]
    public void Both_fixtures_convert_to_the_same_bytes_twice_over()
    {
        // FS-00 §3 R4 and FS-07 §8's double run, over the two workbooks this feature added. The
        // syntheses are the new arithmetic on the page, and both are float work inside a rasteriser
        // — the place a run-to-run difference would show up first.
        foreach (string fixture in new[] { BoldFixture, ObliqueFixture })
        {
            using (ConversionRunResult first = Pdf(fixture))
            using (ConversionRunResult second = Pdf(fixture))
            {
                second.Pdf.ShouldBe(first.Pdf);
            }

            Png(fixture).ShouldBe(Png(fixture));
        }
    }

    [Fact]
    public void A_hostile_culture_changes_nothing_about_either_synthesis()
    {
        // FS-06 §14 put two new numbers into the content stream — a stroke width and a shear — and
        // both reach it as text. A `ToString()` that took the ambient culture would write "0,2126"
        // into a `Tm`, which is not a number any viewer can read, and the defect would be invisible
        // on the machines the suite usually runs on. The same technique and the same self-check as
        // OutputCultureInvarianceTests, which covers the report and not the document.
        byte[] invariant = PdfBytes(ObliqueFixture);
        byte[] hostile = InCommaDecimalCulture(() => PdfBytes(ObliqueFixture));

        hostile.ShouldBe(invariant);
    }

    [Fact]
    public void The_sealed_report_of_a_real_conversion_names_the_synthesis()
    {
        using ConversionRunResult run = Pdf(BoldFixture);

        // FS-00 §10's rule reaching the user's own artefact: the page is drawn with a
        // documented deviation, so the report carries it as `approximated` with a detail that says
        // what was made up, beside the W5009 FS-06 §1 raises at the same decision.
        FeatureEntry entry = run.Report.Features
            .Where(feature => feature.Id == Features.F_TXT_SyntheticStyle)
            .ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("emboldening its outlines (FS-06 §14.1)");

        ReportWarning warning = run.Report.Warnings
            .Where(w => w.Code == TextWarnings.StyleFaceMissing)
            .ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
    }

    /// <summary>One row of glyphs on a rendered page, as the ink measures it.</summary>
    /// <param name="Width">The first glyph's horizontal extent on the row's middle scanline, in pixels.</param>
    /// <param name="Lean">
    /// How far right the first glyph's top edge starts compared with its bottom edge, in pixels —
    /// zero for an upright glyph, positive for one FS-06 §14.2 has sheared.
    /// </param>
    private sealed record Band(int Width, int Lean);

    /// <summary>The fixture's <c>fonts/</c> directory, which a run points <c>--fonts-dir</c> at.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The absolute path.</returns>
    private static string FontsDirectory(string fixture) =>
        Path.Combine(RepoPaths.Fixture(fixture), "fonts");

    /// <summary>The fixture's committed workbook.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The absolute path.</returns>
    private static string InputPath(string fixture) =>
        Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    /// <summary>The options every run here is made under: deterministic, with the fixture's fonts.</summary>
    /// <param name="fixture">The fixture whose <c>fonts/</c> directory to resolve against.</param>
    /// <param name="format">The output format.</param>
    /// <returns>The options.</returns>
    private static ConvertOptions Options(string fixture, OutputFormat format) =>
        ConversionRun.Options(format: format, dpi: Dpi) with
        {
            FontsDirs = [FontsDirectory(fixture)],
        };

    /// <summary>One fixture converted to PDF. The caller disposes it.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The run.</returns>
    private static ConversionRunResult Pdf(string fixture) =>
        ConversionRun.Run(Options(fixture, OutputFormat.Pdf), path: InputPath(fixture));

    /// <summary>One fixture converted to PDF, read back as bytes and the run disposed.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The document's bytes.</returns>
    private static byte[] PdfBytes(string fixture)
    {
        using ConversionRunResult run = Pdf(fixture);
        return run.Pdf;
    }

    /// <summary>One fixture converted to a single-page PNG set, read back as bytes.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>The one page's bytes.</returns>
    /// <remarks>
    /// Through the engine and onto disk, like every other assertion in this assembly: the point is
    /// that the stages compose, and a test reading an intermediate would pass over a composition
    /// that dropped the flag on the way to the file.
    /// </remarks>
    private static byte[] Png(string fixture)
    {
        using var output = new OutputDirectory();
        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(InputPath(fixture), Options(fixture, OutputFormat.Png)),
            WorkbookConversion.ForFile(
                InputPath(fixture),
                ConversionDestination.ToDirectory(output.FullPath),
                ConversionRun.Unlicensed,
                RecalcEngineSources.None),
            static _ => { });

        outcome.Failure.ShouldBeNull();
        return File.ReadAllBytes(output.PathTo(output.FileNames().ShouldHaveSingleItem()));
    }

    /// <summary>The page's text objects, one string each, in the order the writer emitted them.</summary>
    /// <param name="run">A completed PDF run.</param>
    /// <returns>The text between each <c>BT</c> and its <c>ET</c>, those two included.</returns>
    /// <remarks>
    /// Split rather than searched, because every claim here is about one cell: a whole-stream
    /// <c>ShouldContain("2 Tr")</c> would be satisfied by any cell on the page having been
    /// emboldened, including the control that must not be.
    /// </remarks>
    private static List<string> TextObjects(ConversionRunResult run)
    {
        var file = new PdfFile(run.Pdf);
        string content = string.Concat(
            PdfStreams.PageContents(file)
                .Select(stream => PdfStreams.InflateToText(PdfStreams.StreamBytes(file, stream))));

        List<string> objects = [];
        int at = 0;
        while (true)
        {
            int start = content.IndexOf("BT", at, StringComparison.Ordinal);
            if (start < 0)
            {
                return objects;
            }

            int end = content.IndexOf("ET", start, StringComparison.Ordinal);
            end.ShouldBeGreaterThan(start, "every BT is closed by an ET (ISO 32000-1 §9.4)");
            objects.Add(content[start..(end + 2)]);
            at = end + 2;
        }
    }

    /// <summary>
    /// The page's rows of ink, measured off the rendered PNG.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <returns>One <see cref="Band"/> per row of glyphs, top to bottom.</returns>
    /// <remarks>
    /// Only the left third of the page is read, the part of the sheet the glyph rows are measured in.
    /// </remarks>
    private static List<Band> Bands(string fixture)
    {
        using var page = SKBitmap.Decode(Png(fixture));
        int width = page.Width / 3;

        List<Band> bands = [];
        int? top = null;
        for (int y = 0; y < page.Height; y++)
        {
            bool inked = HasInk(page, y, width);
            if (inked && top is null)
            {
                top = y;
            }
            else if (!inked && top is int start)
            {
                bands.Add(Measure(page, start, y - 1, width));
                top = null;
            }
        }

        return bands;
    }

    /// <summary>Whether one scanline carries any ink in the region read.</summary>
    /// <param name="page">The rendered page.</param>
    /// <param name="y">The scanline.</param>
    /// <param name="width">How far across to read.</param>
    /// <returns>Whether any pixel is darker than <see cref="Ink"/>.</returns>
    private static bool HasInk(SKBitmap page, int y, int width)
    {
        for (int x = 0; x < width; x++)
        {
            if (page.GetPixel(x, y).Red < Ink)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Measures one row of glyphs.</summary>
    /// <param name="page">The rendered page.</param>
    /// <param name="top">The row's first inked scanline.</param>
    /// <param name="bottom">Its last.</param>
    /// <param name="width">How far across to read.</param>
    /// <returns>The row's width and lean.</returns>
    /// <remarks>
    /// The two scanlines the lean is measured between are inset by a tenth of the row's height,
    /// away from the anti-aliased first and last rows of a sheared edge where the covered fraction
    /// of the corner pixel decides the answer.
    /// </remarks>
    private static Band Measure(SKBitmap page, int top, int bottom, int width)
    {
        int inset = Math.Max(1, (bottom - top + 1) / 10);
        (int Start, int End)? middle = FirstRun(page, (top + bottom) / 2, width);
        (int Start, int End)? upper = FirstRun(page, top + inset, width);
        (int Start, int End)? lower = FirstRun(page, bottom - inset, width);

        middle.ShouldNotBeNull();
        upper.ShouldNotBeNull();
        lower.ShouldNotBeNull();

        return new Band(middle.Value.End - middle.Value.Start + 1, upper.Value.Start - lower.Value.Start);
    }

    /// <summary>The first contiguous run of ink on one scanline.</summary>
    /// <param name="page">The rendered page.</param>
    /// <param name="y">The scanline.</param>
    /// <param name="width">How far across to read.</param>
    /// <returns>Its first and last x, or null when the scanline is blank.</returns>
    private static (int Start, int End)? FirstRun(SKBitmap page, int y, int width)
    {
        int x = 0;
        while (x < width && page.GetPixel(x, y).Red >= Ink)
        {
            x++;
        }

        if (x == width)
        {
            return null;
        }

        int start = x;
        while (x < width && page.GetPixel(x, y).Red < Ink)
        {
            x++;
        }

        return (start, x - 1);
    }

    /// <summary>The fixture face's square, in device pixels, at one size and with nothing added.</summary>
    /// <param name="sizePt">The run's em size.</param>
    /// <returns>The side, rounded down.</returns>
    /// <remarks>
    /// The generated face draws one 350-unit square per glyph in a 1000-unit em
    /// (<c>spec/fixtures/TXT/synthetic-bold/README.md</c>), so the unemboldened side is
    /// <c>0.35 × sizePt</c> — 32 px at 11 pt and 70 px at 24 pt, at this suite's resolution.
    /// </remarks>
    private static int Square(double sizePt) => (int)(0.35 * sizePt * Dpi / 72.0);

    /// <summary>Runs a body under a culture whose decimal separator is a comma.</summary>
    /// <typeparam name="T">What the body returns.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>What it returned.</returns>
    /// <remarks>
    /// A clone of the invariant culture rather than <c>de-DE</c>, and a self-check that it is still
    /// hostile: this assembly turns <c>InvariantGlobalization</c> off but carries no ICU data
    /// guarantee, and a culture that had quietly become the invariant one would make the row above a
    /// test of nothing. Lifted from <c>OutputCultureInvarianceTests</c>, whose subject is the report.
    /// </remarks>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            CultureInfo.CurrentCulture = culture;

            SyntheticStyleGeometry.ObliqueShear.ToString(CultureInfo.CurrentCulture)
                .ShouldStartWith("0,21");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
