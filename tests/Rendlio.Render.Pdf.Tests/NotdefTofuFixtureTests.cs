using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/a2b-notdef-tofu</c> — FS-07 §7 row 5, whole: under
/// <see cref="PdfProfile.PdfA2b"/> no glyph code 0 reaches the content stream, the placeholder is
/// drawn as the <c>glyf</c> record's own outline at the glyph's resolved origin, and W7002 carries
/// the count; under <see cref="PdfProfile.Pdf17"/> gid 0 is shown like any other glyph and nothing
/// is reported.
/// </summary>
/// <remarks>
/// <para>
/// <b>The control arm is the point of the class, not a courtesy.</b> Row 5 is conditioned on the
/// profile and the FS says so, so a suite that only ever emitted PdfA2b could not tell "the emitter
/// implements row 5" from "the emitter cannot write a gid-0 code at all". Every claim below that
/// has a Pdf17 counterpart is asserted on both arms, and the two goldens are committed side by side
/// for exactly that reading.
/// </para>
/// <para>
/// <b>What this class does not prove on its own.</b> That the drawn outline is the one the raster
/// back-end fills is a claim across two assemblies this one may not reference (FS-00 §3 R1), so it
/// is made in three links, each in the assembly that can measure it: the subset's gid-0 record is
/// the source face's (<c>tests/Rendlio.Text.Tests/NotdefTofuRecipeTests</c>), that record decoded is
/// what the raster path draws (<c>tests/Rendlio.Render.Png.Tests/TrueTypeFaceTests</c>), and what
/// this stream draws is that same decoding — asserted here, against
/// <see cref="SfntGlyphOutlines"/> over the committed subset bytes.
/// </para>
/// </remarks>
public sealed class NotdefTofuFixtureTests
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    /// <summary>The provenance sentence a test's own read of the subset carries — never a message a user sees.</summary>
    private const string TestProvenance = "Read by NotdefTofuFixtureTests from the committed subset.";

    /// <summary>
    /// The path-construction and path-painting operators ISO 32000-1 §8.2 forbids between
    /// <c>BT</c> and <c>ET</c>, plus the two stroke operators FS-07 §4 can write.
    /// </summary>
    private static readonly string[] PathOperators = ["m", "l", "c", "h", "f", "f*", "re", "S"];

    /// <summary>The text object of a glyph nobody sees (FS-07 §4), with its line end.</summary>
    private static readonly Regex SilentGlyph = new(@"BT\n[^\n]* Tf\n3 Tr\n(?:[^\n]*\n)*?ET\n", RegexOptions.CultureInvariant);

    private static NotdefTofuFixture.Built Built => NotdefTofuFixture.Shared;

    [Fact]
    public void Playing_the_input_reproduces_both_golden_content_streams()
    {
        if (Writing())
        {
            File.WriteAllBytes(
                SpecFixtures.FixturePath(SpecFixtures.A2bNotdefTofuA2bGolden),
                Encoding.UTF8.GetBytes(NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b)));
            File.WriteAllBytes(
                SpecFixtures.FixturePath(SpecFixtures.A2bNotdefTofuPdf17Golden),
                Encoding.UTF8.GetBytes(NotdefTofuFixture.ContentStream(Built, PdfProfile.Pdf17)));

            // FS-07 §8's cross-platform pin, over the Pdf17 emission like every other fixture's —
            // "the produced document" is what `--format pdf` writes, and the PdfA2b emission lives
            // under artifacts/pdf-a2b/ for the validator instead.
            File.WriteAllBytes(
                SpecFixtures.FixturePath(NotdefTofuFixture.Id + "/" + PdfEmission.DigestFileName),
                Encoding.ASCII.GetBytes(
                    PdfEmission.Sha256(PdfEmission.Emit(NotdefTofuFixture.Id, PdfProfile.Pdf17)) + "\n"));
        }

        Assert.Equal(
            Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.A2bNotdefTofuA2bGolden)),
            NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b));
        Assert.Equal(
            Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.A2bNotdefTofuPdf17Golden)),
            NotdefTofuFixture.ContentStream(Built, PdfProfile.Pdf17));
    }

    [Fact]
    public void Under_PdfA2b_no_glyph_code_zero_reaches_the_content_stream()
    {
        // Row 5, stated the way ISO 19005-2 §6.2.11.8 states it: `.notdef` is never *referenced*.
        // With Identity-H the reference is the glyph code, four hex digits, so the needle is the
        // code and not the word — and every `Tj` and `TJ` of the page is read, not only the arrays
        // of the run that carries a placeholder.
        List<string> codes = PdfStreams.GlyphCodes(NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b));

        Assert.NotEmpty(codes);
        Assert.DoesNotContain("0000", codes);
    }

    [Fact]
    public void Under_Pdf17_the_same_glyphs_are_shown_as_ordinary_glyph_codes()
    {
        // The control arm, and the assertion that makes the one above mean something: the same
        // display list, the same font, the other profile — and every one of the placeholders is a
        // `0000` in a glyph string.
        List<string> codes = PdfStreams.GlyphCodes(NotdefTofuFixture.ContentStream(Built, PdfProfile.Pdf17));

        Assert.Equal(
            NotdefTofuFixture.MissingGlyphs,
            codes.Count(code => string.Equals(code, "0000", StringComparison.Ordinal)));
    }

    [Fact]
    public void Under_Pdf17_no_placeholder_is_drawn_and_the_count_is_zero()
    {
        // The other half of the conditioning: not merely that gid 0 is shown, but that the emitter
        // decided nothing — so W7002 has nothing to report (see the report test below).
        Assert.Equal(0, NotdefTofuFixture.Placeholders(Built, PdfProfile.Pdf17, out string stream));

        // And no path is filled at all: a Pdf17 emission of this input is the page's own `re f`
        // background and three text objects, and `re f` is one line rather than an `f` of its own.
        Assert.DoesNotContain(stream.Split('\n'), line => line is "f" or "f*");
    }

    [Fact]
    public void Under_PdfA2b_every_placeholder_is_drawn_and_counted()
    {
        int drawn = NotdefTofuFixture.Placeholders(Built, PdfProfile.PdfA2b, out string stream);
        string[] lines = stream.Split('\n');

        Assert.Equal(NotdefTofuFixture.MissingGlyphs, drawn);

        // One nonzero-winding fill per placeholder — TrueType's own rule, so never `f*`.
        Assert.Equal(NotdefTofuFixture.MissingGlyphs, lines.Count(line => line == "f"));
        Assert.DoesNotContain("f*", lines);
    }

    [Fact]
    public void The_display_list_carries_the_placeholders_the_count_claims()
    {
        // The count is asserted against the input as well as against the emitter's own tally, so
        // the two tests above cannot agree with each other about a wrong number.
        Assert.Equal(
            NotdefTofuFixture.MissingGlyphs,
            Built.Document.Pages[0].Ops
                .OfType<IrTextOp>()
                .SelectMany(static run => run.Glyphs)
                .Count(static glyph => glyph.Gid == 0));
    }

    [Fact]
    public void Each_placeholder_is_the_glyf_records_own_outline_at_the_glyphs_resolved_origin()
    {
        // The geometry half of row 5 — "identical geometry" — measured rather than described. The
        // expected path is the subset's gid-0 record decoded by the reader BOTH back-ends decode
        // with (Rendlio.Ir.SfntGlyphOutlines), translated by GlyphPlacement's resolved origin; the
        // actual path is parsed back out of the operator text. Nothing here re-derives an outline.
        List<string> painted = PaintedPaths(NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b));

        Assert.True(
            SfntGlyphOutlines.TryRead(Built.Payload.SubsetBytes, TestProvenance, out SfntGlyphOutlines? outlines),
            "the committed subset carries no glyf/loca pair");

        List<string> expected = [];
        foreach (IrTextOp run in NotdefTofuFixture.Runs(Built))
        {
            GlyphOrigin[] origins = GlyphPlacement.Resolve(run);
            for (int k = 0; k < run.Glyphs.Count; k++)
            {
                if (run.Glyphs[k].Gid != 0)
                {
                    continue;
                }

                expected.Add(PathText(Assert.IsAssignableFrom<IReadOnlyList<IrPathSeg>>(outlines!.Outline(0, run.SizePt)), origins[k]));
            }
        }

        Assert.Equal(NotdefTofuFixture.MissingGlyphs, expected.Count);
        Assert.Equal(expected, painted);
    }

    [Fact]
    public void The_placeholder_outline_has_contours_so_the_assertion_above_is_not_vacuous()
    {
        // "The emitted path equals the decoded outline" is satisfied trivially by two empty lists,
        // and a face whose gid 0 drew nothing would make every geometry claim in this class true
        // and meaningless. Carlito's `.notdef` is not the hollow box W7002's wording pictures: it is
        // a question mark inside a frame — 4 contours, 43 cubics, 9 lines — measured 2026-11-17 on
        // the committed subset. Pinned as the shape rather than as "not empty", because a decoder
        // that had lost every curve would still be "not empty".
        Assert.True(SfntGlyphOutlines.TryRead(Built.Payload.SubsetBytes, TestProvenance, out SfntGlyphOutlines? outlines));

        IReadOnlyList<IrPathSeg> outline = Assert.IsAssignableFrom<IReadOnlyList<IrPathSeg>>(outlines!.Outline(0, 12.0));

        Assert.Equal(4, outline.Count(static segment => segment.Cmd == 'M'));
        Assert.Equal(4, outline.Count(static segment => segment.Cmd == 'Z'));
        Assert.Equal(43, outline.Count(static segment => segment.Cmd == 'C'));
        Assert.Equal(9, outline.Count(static segment => segment.Cmd == 'L'));
    }

    [Fact]
    public void A_placeholder_in_the_middle_of_a_run_leaves_every_glyph_after_it_where_the_IR_put_it()
    {
        // FS-07 §7 row 5's subtle half. A shown glyph moves a viewer's pen by the font's advance and
        // a path moves it by nothing, so the glyphs after a placeholder can only be right if the
        // emitter restarts its text matrix at an absolute origin. Read off the stream: the run's
        // tail is shown under a `Tm` at the fourth glyph's origin, not under the first glyph's.
        IrTextOp run = NotdefTofuFixture.Runs(Built)[NotdefTofuFixture.MiddleRun];
        GlyphOrigin[] origins = GlyphPlacement.Resolve(run);
        string[] matrices =
        [
            .. NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b)
                .Split('\n')
                .Where(static line => line.EndsWith(" Tm", StringComparison.Ordinal)),
        ];

        Assert.Contains(TextMatrix(origins[0]), matrices);
        Assert.Contains(TextMatrix(origins[3]), matrices);

        // And the pen really does differ: glyph 3 is two advances along from glyph 0, so a stream
        // that had carried the run in one TJ array would have put the tail in the wrong place.
        Assert.True(origins[3].XPt > origins[0].XPt, "the run's fourth glyph is not right of its first");
    }

    [Fact]
    public void The_glyphs_around_a_placeholder_are_shown_in_separate_arrays_and_none_of_them_is_lost()
    {
        // The complement: breaking the run must not drop a glyph. Every non-zero gid of every run,
        // in visual order, appears in the PdfA2b stream's glyph strings in that order. The glyphs
        // nobody sees (FS-07 §4) are none of the run's.
        string[] expected =
        [
            .. NotdefTofuFixture.Runs(Built)
                .SelectMany(static run => run.Glyphs)
                .Where(static glyph => glyph.Gid != 0)
                .Select(static glyph => glyph.Gid.ToString("X4", CultureInfo.InvariantCulture)),
        ];

        Assert.Equal(expected, PdfStreams.GlyphCodes(SilentGlyph.Replace(NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b), "")));
    }

    [Fact]
    public void The_run_that_is_nothing_but_a_placeholder_shows_one_glyph_and_nobody_sees_it()
    {
        // Under PdfA2b a run opens one text object per maximal stretch of shown glyphs — the
        // placeholders break it — so the expected count is derived from the display list rather than
        // typed. Each stretch of placeholders has one more, in render mode 3, for a reader to hang its
        // text on. Under Pdf17 a placeholder is a shown glyph, and a text object ends only where a
        // stretch begins to state its text or stops.
        IReadOnlyList<IrTextOp> runs = NotdefTofuFixture.Runs(Built);
        string stream = NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b);
        string[] a2b = stream.Split('\n');
        string[] pdf17 = NotdefTofuFixture.ContentStream(Built, PdfProfile.Pdf17).Split('\n');
        int shown = runs.Sum(ShownStretches);
        int silent = SilentGlyph.Count(stream);

        Assert.Equal(3, runs.Count);
        Assert.Single(runs[NotdefTofuFixture.LonePlaceholderRun].Glyphs);
        Assert.Equal(0, ShownStretches(runs[NotdefTofuFixture.LonePlaceholderRun]));
        Assert.True(shown > runs.Count, "no run was broken, so nothing here is about a break");

        Assert.Equal(a2b.Count(static line => line.StartsWith("/Span", StringComparison.Ordinal)), silent);
        Assert.Equal(shown + silent, a2b.Count(static line => line == "BT"));
        Assert.Equal(shown + silent, a2b.Count(static line => line == "ET"));

        // The run of one placeholder is a path and a text matrix at its origin, under which nothing is
        // painted.
        string at = TextMatrix(GlyphPlacement.Resolve(runs[NotdefTofuFixture.LonePlaceholderRun])[0]);
        Assert.Contains(at, a2b);
        Assert.DoesNotContain(at, SilentGlyph.Replace(stream, "").Split('\n'));

        // The Pdf17 arm opens one per run, which is what says the count above is the substitution's
        // doing and not a run this emitter drops.
        Assert.Equal(runs.Count, pdf17.Count(static line => line == "BT"));
        Assert.Equal(runs.Count, pdf17.Count(static line => line == "ET"));
    }

    [Theory]
    [InlineData(PdfProfile.Pdf17)]
    [InlineData(PdfProfile.PdfA2b)]
    public void No_path_is_constructed_or_painted_inside_a_text_object(PdfProfile profile)
    {
        // FS-07 §7 row 10's operator hygiene, and the reason the placeholder cannot simply be drawn
        // where the glyph would have been shown: ISO 32000-1 §8.2 admits only text operators between
        // BT and ET, so an `m`/`l`/`c`/`h`/`f` there is a malformed content stream — which is a thing
        // veraPDF reads and a thing a golden alone would not say.
        bool inText = false;
        foreach (string line in NotdefTofuFixture.ContentStream(Built, profile).Split('\n'))
        {
            if (line == "BT")
            {
                Assert.False(inText, "a BT inside a text object");
                inText = true;
                continue;
            }

            if (line == "ET")
            {
                Assert.True(inText, "an ET with no text object open");
                inText = false;
                continue;
            }

            if (inText)
            {
                Assert.DoesNotContain(Operator(line), PathOperators);
            }
        }

        Assert.False(inText, "the page ends inside a text object");
    }

    [Fact]
    public void The_placeholder_is_filled_in_the_runs_own_colour()
    {
        // A placeholder stands in for text, so it is drawn in the ink that text would have used —
        // and the third run's colour differs from the first two's, so a placeholder painted in some
        // fixed colour would show up here rather than only in a golden nobody reads.
        IReadOnlyList<IrTextOp> runs = NotdefTofuFixture.Runs(Built);
        string stream = NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b);
        string[] lines = stream.Split('\n');

        Assert.NotEqual(runs[NotdefTofuFixture.MiddleRun].Rgba, runs[NotdefTofuFixture.LonePlaceholderRun].Rgba);

        // The run whose every glyph is substituted still establishes its own colour, so its ink
        // appears in the stream even though it opens no text object.
        Assert.Contains("0.1216 0.2196 0.3922 rg", lines);

        // And the fill immediately preceding each `f` is the colour of the run that placeholder
        // belongs to — read as pairs rather than as a set, so a stream that painted every
        // placeholder black and merely mentioned the blue somewhere would fail.
        Assert.Equal(
            [
                .. NotdefTofuFixture.Runs(Built)
                    .SelectMany(run => run.Glyphs.Where(static glyph => glyph.Gid == 0).Select(_ => FillColour(run.Rgba))),
            ],
            ColoursOfFilledPaths(lines));
    }

    [Fact]
    public void W7002_is_raised_once_with_the_count_under_PdfA2b_and_not_at_all_under_Pdf17()
    {
        foreach ((PdfProfile profile, int expected) in new[]
        {
            (PdfProfile.PdfA2b, NotdefTofuFixture.MissingGlyphs),
            (PdfProfile.Pdf17, 0),
        })
        {
            var report = new ReportBuilder(PdfWarnings.Messages);

            PdfNotdefPlaceholders.Record(NotdefTofuFixture.Placeholders(Built, profile, out _), report);

            CompatibilityReport built = Seal(report);
            IReadOnlyList<ReportWarning> warnings =
            [
                .. built.Warnings.Where(static warning =>
                    string.Equals(warning.Code, PdfWarnings.NotdefSubstituted, StringComparison.Ordinal)),
            ];

            if (expected == 0)
            {
                Assert.Empty(warnings);
                Assert.DoesNotContain(
                    built.Features,
                    entry => string.Equals(entry.Id, Features.F_PDF_A2b, StringComparison.Ordinal));
                continue;
            }

            ReportWarning warning = Assert.Single(warnings);
            Assert.Equal(WarningSeverity.Info, warning.Severity);
            Assert.Equal(
                expected.ToString(CultureInfo.InvariantCulture)
                + " missing glyph(s) drawn as placeholder boxes to satisfy PDF/A-2b (.notdef forbidden).",
                warning.Message);
            Assert.Contains(
                built.Features,
                entry => string.Equals(entry.Id, Features.F_PDF_A2b, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_shipped_emitter_reports_the_same_count_as_the_content_stream_harness()
    {
        // The two drivers must agree, or the number W7002 carries in a real run is not the number
        // this class's assertions are about.
        using var emitter = new PdfSharpEmitter(Built.Document);
        IrPlayback.Play(Built.Document, emitter, NotdefTofuFixture.Meta(Built), PdfProfile.PdfA2b, Built.Payloads);

        Assert.Equal(NotdefTofuFixture.MissingGlyphs, emitter.NotdefPlaceholders);
    }

    [Fact]
    public void The_shipped_emitter_writes_no_glyph_code_zero_into_the_produced_document()
    {
        // The end-to-end statement of row 5, over the file veraPDF is handed rather than over the
        // operator text: the page's content stream is inflated back out of the produced PDF and
        // read for a reference to gid 0.
        var file = new PdfFile(PdfEmission.Emit(NotdefTofuFixture.Id, PdfProfile.PdfA2b));
        PdfObject content = Assert.Single(PdfStreams.PageContents(file));
        List<string> codes =
            PdfStreams.GlyphCodes(PdfStreams.InflateToText(PdfStreams.StreamBytes(file, content)));

        Assert.NotEmpty(codes);
        Assert.DoesNotContain("0000", codes);
    }

    [Fact]
    public void Two_PdfA2b_emissions_of_this_fixture_are_byte_identical()
    {
        // FS-07 §8's first acceptance clause, taken on the arm this fixture exists for.
        // Fs07DoubleRunGateTests.Two_emissions_are_byte_identical runs it over every discovered
        // fixture, but through PdfEmission.Emit(fixtureId) — which is the Pdf17 overload, so row 5's
        // placeholder route is the one part of this fixture that theory never emits. The route is
        // also the one with per-glyph allocation in it: NotdefPlaceholder builds a fresh IrPathSeg[]
        // for every substituted glyph, and an ordering or identity that leaked into those operands
        // would be a document that differs from itself between runs.
        byte[] first = PdfEmission.Emit(NotdefTofuFixture.Id, PdfProfile.PdfA2b);
        byte[] second = PdfEmission.Emit(NotdefTofuFixture.Id, PdfProfile.PdfA2b);

        Assert.NotEmpty(first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void Emitting_the_PdfA2b_arm_under_a_hostile_number_culture_reproduces_the_golden_and_the_document()
    {
        // The same gap from the other side. Fs07InvarianceTests holds every fixture's emission to its
        // committed digest under a comma-decimal culture, and it too goes through the Pdf17 overload;
        // MinTextFixtureTests carries this arm for the sibling fixture and it is the shape followed
        // here. What is uncovered without it is row 5's own operand route: a placeholder's
        // coordinates are the only numbers in this front built by arithmetic — the outline's own,
        // plus GlyphPlacement's origin, in NotdefPlaceholder — before reaching the path operators.
        // The leaf formatter is PdfOperands.Coordinate and PdfOperandsTests already holds it to
        // FS-07 §8 under this culture, so this row is what keeps that true of the route rather than
        // of the leaf alone: a future spelling that let the host choose the separator would be
        // invisible to the goldens above, which run under the invariant culture and would agree with
        // themselves.
        string goldenStream =
            Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.A2bNotdefTofuA2bGolden));

        // Non-vacuity: the golden really carries fractional operands on the placeholder paths, so a
        // comma-decimal culture has something to break. Without this the identity below would hold
        // just as well over a stream of whole numbers.
        Assert.Contains(
            PaintedPaths(goldenStream).SelectMany(static path => path.Split('\n')),
            static line => line.Contains('.', StringComparison.Ordinal));

        byte[] invariant = PdfEmission.Emit(NotdefTofuFixture.Id, PdfProfile.PdfA2b);

        HostileCulture.Run(() =>
        {
            Assert.Equal(goldenStream, NotdefTofuFixture.ContentStream(Built, PdfProfile.PdfA2b));
            Assert.Equal(invariant, PdfEmission.Emit(NotdefTofuFixture.Id, PdfProfile.PdfA2b));
        });
    }

    /// <summary>
    /// Every filled path of the stream, as its construction lines joined by newline — one entry per
    /// <c>f</c>, in paint order. The page's background is an <c>re f</c>, one line, so it
    /// contributes nothing.
    /// </summary>
    /// <param name="stream">The operator text.</param>
    /// <returns>The paths.</returns>
    private static List<string> PaintedPaths(string stream)
    {
        List<string> paths = [];
        List<string> current = [];
        foreach (string line in stream.Split('\n'))
        {
            // The whole line and not its last token: the page's background is FS-07 §4's FillRect
            // row, `x y w h re f`, whose last token is an `f` too — and it constructs no path, so
            // reading it as one would put an empty path first in every list this returns.
            if (line == "f")
            {
                paths.Add(string.Join("\n", current));
                current.Clear();
                continue;
            }

            if (Operator(line) is "m" or "l" or "c" or "h")
            {
                current.Add(line);
                continue;
            }

            // Anything else — a colour, a Tm, that background `re f` — ends whatever was being
            // built without painting it.
            current.Clear();
        }

        return paths;
    }

    /// <summary>The <c>rg</c> line in force when each <c>f</c> painted, in paint order.</summary>
    /// <param name="lines">The stream's lines.</param>
    /// <returns>One colour line per filled path.</returns>
    private static List<string> ColoursOfFilledPaths(IReadOnlyList<string> lines)
    {
        List<string> colours = [];
        string current = string.Empty;
        foreach (string line in lines)
        {
            if (line.EndsWith(" rg", StringComparison.Ordinal))
            {
                current = line;
                continue;
            }

            if (line == "f")
            {
                colours.Add(current);
            }
        }

        return colours;
    }

    /// <summary>
    /// How many maximal stretches of shown glyphs a run has under <see cref="PdfProfile.PdfA2b"/> —
    /// one text object each, because a placeholder is drawn outside <c>BT … ET</c> and breaks the
    /// one that was open.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>The count; zero for a run whose every glyph is a placeholder.</returns>
    private static int ShownStretches(IrTextOp run)
    {
        int stretches = 0;
        bool open = false;
        foreach (IrGlyph glyph in run.Glyphs)
        {
            if (glyph.Gid == 0)
            {
                open = false;
                continue;
            }

            if (!open)
            {
                stretches++;
                open = true;
            }
        }

        return stretches;
    }

    /// <summary>An operator line's operator — the last whitespace-separated token.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The operator, or the whole line when it carries no operand.</returns>
    private static string Operator(string line)
    {
        int space = line.LastIndexOf(' ');
        return space < 0 ? line : line[(space + 1)..];
    }

    /// <summary>The <c>r g b rg</c> line FS-07 §4 writes for one colour.</summary>
    /// <param name="rgba">The colour, 0xRRGGBBAA.</param>
    /// <returns>The line.</returns>
    private static string FillColour(uint rgba) => string.Join(
        ' ',
        PdfOperands.ColorComponent((byte)((rgba >> 24) & 0xFFu)),
        PdfOperands.ColorComponent((byte)((rgba >> 16) & 0xFFu)),
        PdfOperands.ColorComponent((byte)((rgba >> 8) & 0xFFu)),
        "rg");

    /// <summary>FS-07 §3's text compensation at one resolved glyph origin.</summary>
    /// <param name="origin">The origin.</param>
    /// <returns>The operator line.</returns>
    private static string TextMatrix(GlyphOrigin origin) =>
        "1 0 0 -1 " + PdfOperands.Coordinate(origin.XPt) + " " + PdfOperands.Coordinate(origin.YPt) + " Tm";

    /// <summary>The construction lines FS-07 §4's <c>FillPath</c> row writes for one outline at one origin.</summary>
    /// <param name="outline">The glyph's outline, origin at (0, 0).</param>
    /// <param name="origin">The glyph's resolved origin.</param>
    /// <returns>The lines, joined by newline.</returns>
    private static string PathText(IReadOnlyList<IrPathSeg> outline, GlyphOrigin origin)
    {
        List<string> lines = [];
        foreach (IrPathSeg segment in outline)
        {
            if (segment.Cmd == 'Z')
            {
                lines.Add("h");
                continue;
            }

            string[] operands = new string[segment.Args.Length];
            for (int index = 0; index < operands.Length; index++)
            {
                operands[index] = PdfOperands.Coordinate(
                    segment.Args[index] + ((index % 2) == 0 ? origin.XPt : origin.YPt));
            }

            lines.Add(string.Join(" ", operands) + " " + char.ToLowerInvariant(segment.Cmd));
        }

        return string.Join("\n", lines);
    }

    /// <summary>Seals a report in diagnose mode — FS-09 §3's convert filter drops a <c>rendered</c> entry.</summary>
    /// <param name="builder">The accumulator.</param>
    /// <returns>The report.</returns>
    private static CompatibilityReport Seal(ReportBuilder builder) =>
        builder.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(NotdefTofuFixture.EmptySha256, 0, "input.xlsx"),
            new JsonObject(),
            ReportMode.Diagnose,
            PageCount: 1,
            FormulaReport.None,
            Timings.Zero));

    private static bool Writing() =>
        string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal);
}
