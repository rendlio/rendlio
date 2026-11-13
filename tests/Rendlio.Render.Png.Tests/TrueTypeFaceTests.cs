using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §11's outline source — <see cref="TrueTypeFace"/> — pinned directly: the format's decoding
/// rules on records written by hand, and then every glyph of every vendored face held against the
/// platform scaler's reading of the same bytes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two oracles, neither of them the code under test.</b> The synthetic records below are written
/// point by point by <see cref="SyntheticGlyf"/>, so each expected outline is a transcription of the
/// record — the coordinates are chosen to be exact in single precision at a 1024-unit em and 32 pt,
/// one design unit being 1/32 pt, so a transcribed value and a decoded one either agree to the bit
/// or differ. The vendored faces are then decoded whole and compared with what
/// <see cref="SKFont.GetGlyphPath(ushort)"/> — DirectWrite here, FreeType on the Linux leg —
/// decodes from the same bytes: an independent implementation of the same format, agreeing on
/// 11 016 Carlito glyphs to the pixel and on every Caladea glyph within the scaler's own rounding.
/// </para>
/// <para>
/// <b>Why every glyph and not the fixture's seven.</b> RE-937's first round measured the seven
/// glyphs of <c>PNG/text-placement</c> and found them fine through the scaler with a snap; walking
/// the faces found the 150 Carlito glyphs DirectWrite hands over as unfolded cubics and the
/// Caladea glyphs FreeType's 26.6 fixed point puts off any grid — the two facts that made the row
/// read <c>glyf</c> for itself (FS-07 OPEN-13). A sample of a face is how both stayed hidden.
/// </para>
/// </remarks>
public sealed class TrueTypeFaceTests
{
    /// <summary>The synthetic faces' em: 1024, so that at 32 pt one design unit is exactly 1/32 pt.</summary>
    private const ushort Upem = 1024;

    private const double SizePt = 32.0;

    /// <summary>
    /// The glyph canvas the vendored comparisons draw on: 144 dpi as <c>PNG/text-placement</c>
    /// uses, the glyph origin at (32, 56) pt, so a glyph two ems wide and 1.75 ems tall fits.
    /// </summary>
    private const int CanvasWidthPx = 192;

    private const int CanvasHeightPx = 160;

    private const float OriginXPt = 32f;

    private const float OriginYPt = 56f;

    /// <summary>
    /// The most any coordinate of a glyph may differ, in design units, between the <c>glyf</c>
    /// reading and the scaler's outline with its numbers as reported and only its spelling
    /// normalised, per family. Not a tolerance the row takes — the row's numbers are exact, and
    /// <see cref="FaceDigests"/> pins them — but the measured size of what the scalers themselves
    /// do to a coordinate on the way. DirectWrite lands within a few binary32 ulps of the design
    /// value on either em: 2.44e-4 units on Carlito, 2.38e-4 on Caladea. FreeType works in 26.6
    /// fixed point at Skia's 64 px path size: exact for Carlito's 2048-unit em, where a design unit
    /// is two 26.6 units — every Carlito coordinate agrees to the bit — and not for Caladea's 1000,
    /// where it is 4.096: a scaled coordinate rounds by up to half a 26.6 unit, an implied
    /// midpoint's truncation adds up to half of one more, and a composite's offset or matched
    /// point, rounded on its own, up to one more — 0.371 units, 1.52 of those, is the most any
    /// Caladea coordinate reaches (Caladea-BoldItalic gid 164). Measured 2026-11-12 on win-x64 and
    /// linux-x64 and asserted on both as the larger of the two, rounded up in its last place; a
    /// coordinate beyond the bound, or a verb the two spell differently, is a decoding defect in
    /// one of the two, not scaler noise.
    /// </summary>
    private const double CarlitoScalerRoundingUnits = 0.00025;

    private const double CaladeaScalerRoundingUnits = 0.3711;

    /// <summary>
    /// SHA-256 of every glyph of each vendored face as decoded at 32 pt — verbs and the single
    /// precision coordinates that reach Skia — measured on win-x64 and asserted on linux-x64 against
    /// the same table. Platform independence is by construction here (integer decoding and IEEE
    /// binary64 scaling); the table is the change detector for the decoding itself.
    /// </summary>
    private static readonly Dictionary<string, string> FaceDigests = new(StringComparer.Ordinal)
    {
        ["Carlito-Regular"] = "3d4e3793ee7441bf24a6bd727ce07a972d3842b19d3b04339819fc5558612ff5",
        ["Carlito-Bold"] = "541735b93feed224e44a4be0598829491fe2dff1f80bd87c8725d3f0cedacaf3",
        ["Carlito-Italic"] = "657969afb76179d436f024e5931d6aeed7df92b280754679a2ad7b33106bc0ae",
        ["Carlito-BoldItalic"] = "6d806093eed9009cbab52581736144eb157b657c120ba770b9621dafb1a10f63",
        ["Caladea-Regular"] = "57bca4bdee9c2dbf7e597f4e81f8e9196e43ff2fe839628f6ccf36cd36687e6a",
        ["Caladea-Bold"] = "9b4636d2d2799a14ab20f3648c26cde8f1b79cb376cd3918554393e095c48655",
        ["Caladea-Italic"] = "bc691a615b22553591b38ff4d86e5dfee08a5cbe97512720335c4ee38aa649d4",
        ["Caladea-BoldItalic"] = "bbc047d622594b077f092a04b1e1a825e22b2dd7cfbce2d91968e80660de9f60",
    };

    /// <summary>A 100-unit square, on-curve, counter-clockwise in the format's y-up frame.</summary>
    private static readonly SyntheticGlyf.Point[] Square =
    [
        new SyntheticGlyf.Point(0, 0, true), new SyntheticGlyf.Point(100, 0, true), new SyntheticGlyf.Point(100, 100, true), new SyntheticGlyf.Point(0, 100, true),
    ];

    [Fact]
    public void A_square_decodes_to_four_lines_at_the_size_asked_with_y_down()
    {
        // The whole scale in one glyph: 500 units at 32 pt over a 1024-unit em is 15.625 pt, and
        // the format's y grows upward while the IR's and Skia's grow downward (FS-00 §6), so every
        // y comes out negated. Non-zero winding is TrueType's own fill rule.
        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Simple(
            [new SyntheticGlyf.Point(0, 0, true), new SyntheticGlyf.Point(500, 0, true), new SyntheticGlyf.Point(500, 500, true), new SyntheticGlyf.Point(0, 500, true)])));

        Assert.Equal(Upem, face.UnitsPerEm);
        Assert.Equal(1, face.GlyphCount);

        using SKPath? outline = face.Outline(0, SizePt);

        Assert.NotNull(outline);
        Assert.Equal(SKPathFillType.Winding, outline.FillType);
        Assert.Equal("M 0 0 L 15.625 0 L 15.625 -15.625 L 0 -15.625 Z", Render(outline));
    }

    [Fact]
    public void Consecutive_off_curve_points_imply_an_on_curve_midpoint_between_them()
    {
        // TrueType's one non-obvious rule: two off-curve points in a row are two quadratics
        // meeting at their midpoint, which the record never stores. (100,200) and (300,200) meet at
        // (200,200), and each quadratic's control point is the off-curve point itself.
        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Simple(
            [new SyntheticGlyf.Point(0, 0, true), new SyntheticGlyf.Point(100, 200, false), new SyntheticGlyf.Point(300, 200, false), new SyntheticGlyf.Point(400, 0, true)])));

        using SKPath? outline = face.Outline(0, SizePt);

        Assert.NotNull(outline);
        Assert.Equal("M 0 0 Q 3.125 -6.25 6.25 -6.25 Q 9.375 -6.25 12.5 0 Z", Render(outline));
    }

    [Fact]
    public void A_contour_starting_off_curve_begins_at_its_last_on_curve_point()
    {
        // The record may start anywhere on the contour, including on a control point. Every
        // decomposer — FreeType's, DirectWrite's — then begins at the last point when that one is
        // on-curve, and walks the rest from the first; the close draws the line back to it.
        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Simple(
            [new SyntheticGlyf.Point(50, 100, false), new SyntheticGlyf.Point(100, 0, true), new SyntheticGlyf.Point(0, 0, true)])));

        using SKPath? outline = face.Outline(0, SizePt);

        Assert.NotNull(outline);
        Assert.Equal("M 0 0 Q 1.5625 -3.125 3.125 0 Z", Render(outline));
    }

    [Fact]
    public void A_contour_of_only_off_curve_points_begins_midway_between_its_last_and_first()
    {
        // A circle drawn as four control points and no on-curve point at all — a shape real faces
        // use for dots and rings. The start is the implied point between the last and the first,
        // (0,100), and the contour is four quadratics through the four implied midpoints.
        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Simple(
            [new SyntheticGlyf.Point(0, 0, false), new SyntheticGlyf.Point(200, 0, false), new SyntheticGlyf.Point(200, 200, false), new SyntheticGlyf.Point(0, 200, false)])));

        using SKPath? outline = face.Outline(0, SizePt);

        Assert.NotNull(outline);
        Assert.Equal(
            "M 0 -3.125 Q 0 0 3.125 0 Q 6.25 0 6.25 -3.125 Q 6.25 -6.25 3.125 -6.25 Q 0 -6.25 0 -3.125 Z",
            Render(outline));
    }

    [Fact]
    public void Short_vectors_repeat_flags_and_a_hinting_program_decode_to_the_outline_the_long_form_does()
    {
        // The same points three ways: every delta a signed word; the way a real face writes them —
        // a zero as "same as before", a small delta as a byte with a sign flag, runs of equal flags
        // folded into a repeat count; and with a hinting program the reader has to step over and
        // must not interpret (FS-06 §11.2: the unhinted outline is the one both fronts draw). The
        // deltas are chosen to reach every branch: zero, positive byte, negative byte, positive and
        // negative words.
        SyntheticGlyf.Point[] contour =
        [
            new SyntheticGlyf.Point(0, 0, true), new SyntheticGlyf.Point(100, 0, true), new SyntheticGlyf.Point(100, -50, false), new SyntheticGlyf.Point(400, -50, true),
            new SyntheticGlyf.Point(400, 300, true), new SyntheticGlyf.Point(0, 300, false), new SyntheticGlyf.Point(0, 300, true),
        ];
        SyntheticGlyf.Point[] ring = [new SyntheticGlyf.Point(600, 0, false), new SyntheticGlyf.Point(700, 0, false), new SyntheticGlyf.Point(700, 100, false), new SyntheticGlyf.Point(600, 100, false)];

        byte[] longForm = SyntheticGlyf.Simple(contour, ring);
        byte[] compact = SyntheticGlyf.Compact(contour, ring);
        byte[] hinted = SyntheticGlyf.Hinted([0xB0, 0x01, 0x00, 0x2C], contour, ring);

        // Firing control: the three records are three different byte strings.
        Assert.True(compact.Length < longForm.Length, "the compact spelling should be shorter than the long form.");
        Assert.True(hinted.Length > longForm.Length, "the hinted record should carry its program.");

        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: false, longForm, compact, hinted));

        using SKPath? fromLong = face.Outline(0, SizePt);
        using SKPath? fromCompact = face.Outline(1, SizePt);
        using SKPath? fromHinted = face.Outline(2, SizePt);

        Assert.NotNull(fromLong);
        Assert.NotNull(fromCompact);
        Assert.NotNull(fromHinted);
        string expected = Render(fromLong);
        Assert.Contains("Q", expected, StringComparison.Ordinal);
        Assert.Equal(expected, Render(fromCompact));
        Assert.Equal(expected, Render(fromHinted));
    }

    [Fact]
    public void A_glyph_that_draws_nothing_is_no_outline()
    {
        // Four spellings of nothing: an empty record (a space), a record declaring zero contours,
        // a composite whose only component is empty, and a contour of two coincident points — a
        // start repeated, with no edge between. Each is null, which the row draws as nothing while
        // the glyph's advance still carries (Fs07TextRunTests).
        TrueTypeFace face = Read(SyntheticGlyf.Face(
            Upem,
            longLoca: true,
            [],
            SyntheticGlyf.Simple(),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 0, 0)),
            SyntheticGlyf.Simple([new SyntheticGlyf.Point(50, 50, true), new SyntheticGlyf.Point(50, 50, true)]),
            SyntheticGlyf.Simple(Square)));

        Assert.Null(face.Outline(0, SizePt));
        Assert.Null(face.Outline(1, SizePt));
        Assert.Null(face.Outline(2, SizePt));
        Assert.Null(face.Outline(3, SizePt));

        // Firing control: the face is not one that answers null for everything.
        using SKPath? square = face.Outline(4, SizePt);
        Assert.NotNull(square);
    }

    [Fact]
    public void A_last_point_repeating_the_first_is_the_closing_edge_and_not_a_line()
    {
        // A record may spell its closing edge as a point: the square with its first point written
        // again at the end. Close draws that edge, so the outline is the four-line square and not a
        // five-line one whose last line runs back to the start — the spelling the reader promises,
        // and the segment list both scalers hand Skia: DirectWrite adds no closing line of its own,
        // and Skia's FreeType sink drops the zero-length one FreeType's decomposer adds after the
        // repeated point. The same points off-curve at the end are a quadratic back to the start
        // and are kept, as every decomposer keeps them.
        TrueTypeFace face = Read(SyntheticGlyf.Face(
            Upem,
            longLoca: true,
            SyntheticGlyf.Simple([.. Square, new SyntheticGlyf.Point(0, 0, true)]),
            SyntheticGlyf.Simple([.. Square, new SyntheticGlyf.Point(0, 0, true), new SyntheticGlyf.Point(0, 0, true)]),
            SyntheticGlyf.Simple([.. Square, new SyntheticGlyf.Point(0, 0, false)])));

        using SKPath? repeated = face.Outline(0, SizePt);
        using SKPath? twice = face.Outline(1, SizePt);
        using SKPath? offCurve = face.Outline(2, SizePt);

        Assert.NotNull(repeated);
        Assert.NotNull(twice);
        Assert.NotNull(offCurve);
        Assert.Equal("M 0 0 L 3.125 0 L 3.125 -3.125 L 0 -3.125 Z", Render(repeated));
        Assert.Equal(Render(repeated), Render(twice));
        Assert.Equal("M 0 0 L 3.125 0 L 3.125 -3.125 L 0 -3.125 Q 0 0 0 0 Z", Render(offCurve));
    }

    [Fact]
    public void A_composite_places_its_component_by_its_offset_in_bytes_or_in_words()
    {
        // ARG_1_AND_2_ARE_WORDS clear: the offset is two signed bytes, so it reaches from -128 to
        // 127 and no further. Set: two signed words, which is how a negative or a large offset is
        // spelled — and the sign is the branch a reader that read the words as unsigned would get
        // wrong.
        TrueTypeFace face = Read(SyntheticGlyf.Face(
            Upem,
            longLoca: true,
            SyntheticGlyf.Simple(Square),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 100, -120)),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, -300, 1000, WordArguments: true))));

        using SKPath? bytes = face.Outline(1, SizePt);
        using SKPath? words = face.Outline(2, SizePt);

        Assert.NotNull(bytes);
        Assert.NotNull(words);
        Assert.Equal("M 3.125 3.75 L 6.25 3.75 L 6.25 0.625 L 3.125 0.625 Z", Render(bytes));
        Assert.Equal("M -9.375 -31.25 L -6.25 -31.25 L -6.25 -34.375 L -9.375 -34.375 Z", Render(words));
    }

    [Fact]
    public void A_component_is_transformed_in_design_units_before_it_is_placed()
    {
        // The three transform spellings, applied where the format defines them — to the component's
        // design units, before the offset and before the scale to points. The 2×2 is read in record
        // order (xscale, scale01, scale10, yscale) so that x' = a·x + c·y and y' = b·x + d·y: with
        // scale01 = 0.5 the square's right edge shears upward by half its x.
        TrueTypeFace face = Read(SyntheticGlyf.Face(
            Upem,
            longLoca: true,
            SyntheticGlyf.Simple(Square),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 200, 0, WordArguments: true, Transform: [0.5])),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 0, 0, Transform: [1.5, 0.5])),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 0, 0, Transform: [1.0, 0.5, 0.0, 1.0]))));

        using SKPath? scaled = face.Outline(1, SizePt);
        using SKPath? stretched = face.Outline(2, SizePt);
        using SKPath? sheared = face.Outline(3, SizePt);

        Assert.NotNull(scaled);
        Assert.NotNull(stretched);
        Assert.NotNull(sheared);
        Assert.Equal("M 6.25 0 L 7.8125 0 L 7.8125 -1.5625 L 6.25 -1.5625 Z", Render(scaled));
        Assert.Equal("M 0 0 L 4.6875 0 L 4.6875 -1.5625 L 0 -1.5625 Z", Render(stretched));
        Assert.Equal("M 0 0 L 3.125 -1.5625 L 3.125 -4.6875 L 0 -3.125 Z", Render(sheared));
    }

    [Fact]
    public void A_component_offset_is_scaled_only_when_the_record_asks_for_it()
    {
        // The format's default is the offset as written; SCALED_COMPONENT_OFFSET asks for it to go
        // through the component's transform too, and UNSCALED_COMPONENT_OFFSET beside it cancels
        // that. Half scale, offset (200, 400): scaled it lands at (100, 200).
        TrueTypeFace face = Read(SyntheticGlyf.Face(
            Upem,
            longLoca: true,
            SyntheticGlyf.Simple(Square),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 200, 400, WordArguments: true, Transform: [0.5], ScaledOffset: true)),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 200, 400, WordArguments: true, Transform: [0.5])),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 200, 400, WordArguments: true, Transform: [0.5], ScaledOffset: true, UnscaledOffset: true))));

        using SKPath? scaled = face.Outline(1, SizePt);
        using SKPath? asWritten = face.Outline(2, SizePt);
        using SKPath? contradicted = face.Outline(3, SizePt);

        Assert.NotNull(scaled);
        Assert.NotNull(asWritten);
        Assert.NotNull(contradicted);
        Assert.Equal("M 3.125 -6.25 L 4.6875 -6.25 L 4.6875 -7.8125 L 3.125 -7.8125 Z", Render(scaled));
        Assert.Equal("M 6.25 -12.5 L 7.8125 -12.5 L 7.8125 -14.0625 L 6.25 -14.0625 Z", Render(asWritten));
        Assert.Equal(Render(asWritten), Render(contradicted));
    }

    [Fact]
    public void A_composite_can_place_a_component_by_matching_one_of_its_points_to_the_parents()
    {
        // ARGS_ARE_XY_VALUES clear: the arguments are point indices. Point 2 of what has been placed
        // so far — the first square's (100,100) — is made to coincide with point 0 of the new
        // component — its (0,0) — so the second square sits corner to corner with the first.
        TrueTypeFace face = Read(SyntheticGlyf.Face(
            Upem,
            longLoca: true,
            SyntheticGlyf.Simple(Square),
            SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 0, 0), new SyntheticGlyf.Component(0, 2, 0, XyValues: false))));

        using SKPath? outline = face.Outline(1, SizePt);

        Assert.NotNull(outline);
        Assert.Equal(
            "M 0 0 L 3.125 0 L 3.125 -3.125 L 0 -3.125 Z M 3.125 -3.125 L 6.25 -3.125 L 6.25 -6.25 L 3.125 -6.25 Z",
            Render(outline));
    }

    [Fact]
    public void A_nested_composite_numbers_its_matched_point_from_its_own_first_point()
    {
        // A composite used as a component of another: its point numbers begin at its own first
        // point, not at the outer glyph's — the format numbers every glyph's points from zero, and
        // FreeType's TT_Process_Composite_Component reads a matched point k as k + start_point.
        // Gid 1 places a square at (1000, 1000) and a second one corner to corner with it (its
        // point 2 matched to the new square's point 0); gid 2 places the square at the origin and
        // then gid 1. Numbered from the accumulator instead, gid 1's "point 2" would be the origin
        // square's corner and the third square would land at (100, 100).
        TrueTypeFace face = Read(SyntheticGlyf.Face(
            Upem,
            longLoca: true,
            SyntheticGlyf.Simple(Square),
            SyntheticGlyf.Composite(
                new SyntheticGlyf.Component(0, 1000, 1000, WordArguments: true),
                new SyntheticGlyf.Component(0, 2, 0, XyValues: false)),
            SyntheticGlyf.Composite(
                new SyntheticGlyf.Component(0, 0, 0),
                new SyntheticGlyf.Component(1, 0, 0))));

        using SKPath? nested = face.Outline(2, SizePt);

        Assert.NotNull(nested);
        Assert.Equal(
            "M 0 0 L 3.125 0 L 3.125 -3.125 L 0 -3.125 Z "
            + "M 31.25 -31.25 L 34.375 -31.25 L 34.375 -34.375 L 31.25 -34.375 Z "
            + "M 34.375 -34.375 L 37.5 -34.375 L 37.5 -37.5 L 34.375 -37.5 Z",
            Render(nested));
    }

    [Fact]
    public void A_composite_that_nests_without_end_is_refused()
    {
        // A glyph composed of itself is a cycle, and a cycle is a hostile or corrupt record; the
        // walk stops at MaxCompositeDepth and says so rather than overflowing the stack.
        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 0, 0))));

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => face.Outline(0, SizePt));

        Assert.Contains("nested more than", failure.Message, StringComparison.Ordinal);
        Assert.Contains(TrueTypeFace.MaxCompositeDepth.ToString(CultureInfo.InvariantCulture), failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_record_that_ends_inside_its_coordinates_is_refused()
    {
        // The square's record is 34 bytes; cut to 32 it is still four-byte aligned, so the writer
        // pads nothing back, and the last y delta is missing. Refused with the glyph and the field
        // named — FS-00 §10's rule for a face that is not what FS-06 §11 promised.
        byte[] record = SyntheticGlyf.Simple(Square);
        Assert.Equal(34, record.Length);

        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, record[..32]));

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => face.Outline(0, SizePt));

        Assert.Contains("Glyph 0's record is 32 bytes and ends inside its y coordinate", failure.Message, StringComparison.Ordinal);
        Assert.Contains("FS-00 §10", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_component_the_face_does_not_define_is_refused()
    {
        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Composite(new SyntheticGlyf.Component(7, 0, 0))));

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => face.Outline(0, SizePt));

        Assert.Contains("glyph 7, which a face of 1 glyphs does not define", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_glyph_id_past_the_face_is_refused_rather_than_drawn_as_nothing()
    {
        // The IR's glyph ids come from a shaper over the face the fontId names, so an id the face
        // does not have is a wiring fault; the PDF side's reader refuses it too, and a page quietly
        // missing a glyph is the deviation FS-00 §10 forbids.
        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Simple(Square)));

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => face.Outline(1, SizePt));

        Assert.Contains("Glyph 1 was asked of a face whose loca covers 1 glyphs", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_size_that_is_not_positive_and_finite_is_refused(double sizePt)
    {
        TrueTypeFace face = Read(SyntheticGlyf.Face(Upem, longLoca: true, SyntheticGlyf.Simple(Square)));

        ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => face.Outline(0, sizePt));

        Assert.Equal("sizePt", failure.ParamName);
    }

    [Fact]
    public void Bytes_without_glyf_and_loca_are_not_this_readers()
    {
        // Each of these is handed on to SkiaSharp by the rasteriser: bytes that are not an sfnt at
        // all, a 'ttcf' collection (FS-06 OPEN-7 has the resolver refuse those first), an 'OTTO'
        // face whose outlines are charstrings — FS-07 OPEN-13's open half — and a TrueType face with
        // no outline tables. None is refused here, because SkiaSharp's own refusal is the one whose
        // message a caller already knows.
        Assert.False(TrueTypeFace.TryRead("not an sfnt"u8.ToArray(), out _));
        Assert.False(TrueTypeFace.TryRead(new byte[5], out _));
        Assert.False(TrueTypeFace.TryRead(
            SyntheticGlyf.Assemble(0x74746366, ("head", SyntheticGlyf.Head(1000, 0))), out _));
        Assert.False(TrueTypeFace.TryRead(
            SyntheticGlyf.Assemble(0x4F54544F, ("head", SyntheticGlyf.Head(1000, 0)), ("maxp", SyntheticGlyf.Maxp(1)), ("CFF ", [1, 0, 4, 1])), out _));
        Assert.False(TrueTypeFace.TryRead(
            SyntheticGlyf.Assemble(0x00010000, ("head", SyntheticGlyf.Head(1000, 0)), ("maxp", SyntheticGlyf.Maxp(1))), out _));
    }

    [Fact]
    public void A_face_with_one_of_glyf_and_loca_is_malformed_rather_than_CFF_flavoured()
    {
        // The two tables mean nothing apart, so a face with one is not "a face without outlines"
        // to hand on: it is refused, with the missing one named.
        (byte[] glyf, byte[] loca) = SyntheticGlyf.Outlines(longLoca: true, [SyntheticGlyf.Simple(Square)]);

        InvalidOperationException noLoca = Assert.Throws<InvalidOperationException>(() => TrueTypeFace.TryRead(
            SyntheticGlyf.Assemble(0x00010000, ("head", SyntheticGlyf.Head(Upem, 1)), ("maxp", SyntheticGlyf.Maxp(1)), ("glyf", glyf)), out _));
        InvalidOperationException noGlyf = Assert.Throws<InvalidOperationException>(() => TrueTypeFace.TryRead(
            SyntheticGlyf.Assemble(0x00010000, ("head", SyntheticGlyf.Head(Upem, 1)), ("maxp", SyntheticGlyf.Maxp(1)), ("loca", loca)), out _));

        Assert.Contains("'glyf' without 'loca'", noLoca.Message, StringComparison.Ordinal);
        Assert.Contains("'loca' without 'glyf'", noGlyf.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_loca_that_runs_backwards_or_past_glyf_is_refused()
    {
        // Two squares, short loca: entries 0, 18 and 36 (half-offsets of 0, 36 and 72). Entry 1
        // raised above entry 2 is a record of negative length; entry 2 raised past the 72-byte glyf
        // is a record outside the table. Both are read out of the font, and both are refused at the
        // read rather than at the first glyph that reaches them.
        byte[] font = SyntheticGlyf.Face(Upem, longLoca: false, SyntheticGlyf.Simple(Square), SyntheticGlyf.Simple(Square));
        int loca = TableOffset(font, "loca");

        byte[] backwards = [.. font];
        BinaryPrimitives.WriteUInt16BigEndian(backwards.AsSpan(loca + 2), 40);
        InvalidOperationException decreasing = Assert.Throws<InvalidOperationException>(() => TrueTypeFace.TryRead(backwards, out _));
        Assert.Contains("loca offset for glyph 2 is 72, below the 80", decreasing.Message, StringComparison.Ordinal);

        byte[] overrun = [.. font];
        BinaryPrimitives.WriteUInt16BigEndian(overrun.AsSpan(loca + 4), 100);
        InvalidOperationException past = Assert.Throws<InvalidOperationException>(() => TrueTypeFace.TryRead(overrun, out _));
        Assert.Contains("loca ends at 200, past its 72-byte glyf", past.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_and_short_loca_read_the_same_outlines()
    {
        // The vendored Carlito is long-loca and Caladea short-loca, so both widths are read in
        // anger below; here the same records under each format decode to the same outlines, so
        // that the width is shown to be an index detail and nothing about the glyphs.
        byte[][] glyphs = [SyntheticGlyf.Simple(Square), [], SyntheticGlyf.Composite(new SyntheticGlyf.Component(0, 200, 300, WordArguments: true))];
        TrueTypeFace longForm = Read(SyntheticGlyf.Face(Upem, longLoca: true, glyphs));
        TrueTypeFace shortForm = Read(SyntheticGlyf.Face(Upem, longLoca: false, glyphs));

        for (ushort gid = 0; gid < glyphs.Length; gid++)
        {
            using SKPath? fromLong = longForm.Outline(gid, SizePt);
            using SKPath? fromShort = shortForm.Outline(gid, SizePt);
            Assert.Equal(fromLong is null, fromShort is null);
            if (fromLong is not null && fromShort is not null)
            {
                Assert.Equal(Render(fromLong), Render(fromShort));
            }
        }
    }

    [Theory]
    [MemberData(nameof(VendoredFaces.AllRows), MemberType = typeof(VendoredFaces))]
    public void Every_glyph_of_the_face_decodes_at_the_em_the_face_declares(string name)
    {
        // The whole face, not a sample: every record — simple, composite, empty — decodes without a
        // refusal, and the em the reader took from head is the one transcribed for the face. The
        // floor on outlines is a firing control against a reader that answers null for everything.
        VendoredFaces.Face face = VendoredFaces.Named(name);
        TrueTypeFace read = Read(face.Bytes);

        Assert.Equal(face.UnitsPerEm, read.UnitsPerEm);
        Assert.True(read.GlyphCount > 0);

        int outlines = 0;
        for (int gid = 0; gid < read.GlyphCount; gid++)
        {
            using SKPath? outline = read.Outline((ushort)gid, SizePt);
            if (outline is not null)
            {
                outlines++;
            }
        }

        Assert.InRange(outlines, read.GlyphCount / 2, read.GlyphCount);
    }

    [Theory]
    [MemberData(nameof(VendoredFaces.AllRows), MemberType = typeof(VendoredFaces))]
    public void Every_glyph_of_the_face_reaches_Skia_as_the_same_numbers_on_both_platforms(string name)
    {
        // FS-07 §8's cross-platform claim at the coordinate level: the verbs and the single
        // precision coordinates every glyph is handed to Skia's scan converter with, hashed over
        // the whole face, as one constant the win-x64 run and the linux-x64 run each assert against.
        // A move on both platforms is a change to the decoding and is re-blessed with the reason; a
        // move on one platform only cannot happen by construction, and would be a finding against
        // the runtime rather than this reader.
        VendoredFaces.Face face = VendoredFaces.Named(name);
        TrueTypeFace read = Read(face.Bytes);

        StringBuilder text = new();
        for (int gid = 0; gid < read.GlyphCount; gid++)
        {
            using SKPath? outline = read.Outline((ushort)gid, SizePt);
            if (outline is null)
            {
                continue;
            }

            text.Append('g').Append(gid.ToString(CultureInfo.InvariantCulture)).Append(';');
            foreach ((SKPathVerb verb, SKPoint[] points) in Segments(outline))
            {
                text.Append(Letter(verb));
                foreach (SKPoint point in NewPoints(verb, points))
                {
                    text.Append(BitConverter.SingleToInt32Bits(point.X).ToString("X8", CultureInfo.InvariantCulture))
                        .Append(',')
                        .Append(BitConverter.SingleToInt32Bits(point.Y).ToString("X8", CultureInfo.InvariantCulture))
                        .Append(',');
                }
            }

            text.Append('\n');
        }

        string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));

        Assert.True(
            string.Equals(digest, FaceDigests[name], StringComparison.Ordinal),
            $"{name} decodes to outlines hashing to {digest}, not the pinned {FaceDigests[name]}. A move on BOTH "
            + "platforms is a change to TrueTypeFace's decoding: re-bless the constant with the reason in the "
            + "commit. A move on ONE platform only is the runtime computing different numbers from the same "
            + "integers, which nothing in this tree can cause — report both digests, do not re-bless.");
    }

    [Theory]
    [MemberData(nameof(VendoredFaces.CarlitoRows), MemberType = typeof(VendoredFaces))]
    public void Every_glyph_of_the_face_rasterises_to_the_pixels_the_scalers_snapped_outline_does(string name)
    {
        // The strongest oracle available: the platform scaler is an independent decoder of the same
        // glyf records, and on a 2048-unit em its outline — snapped back onto the design grid, with
        // DirectWrite's unfolded cubics read as the quadratics they spell, and with FreeType's
        // closing lines and one-point contours dropped, because Skia picks its anti-aliaser by the
        // path's point count (ScalerOracle) — is the design geometry in the reader's own spelling.
        // So every one of the face's glyphs, drawn both ways through the same fill paint at the
        // same scale, is the same pixels; one that is not is a decoding defect in one of the two,
        // and the gid names it.
        VendoredFaces.Face face = VendoredFaces.Named(name);
        TrueTypeFace read = Read(face.Bytes);

        using var data = SKData.CreateCopy(face.Bytes);
        using var typeface = SKTypeface.FromData(data, 0);
        using SKFont font = new(typeface, (float)SizePt);
        using GlyphRaster raster = new();
        using SKPath snapped = new();

        List<string> differing = [];
        int compared = 0;
        int inked = 0;
        for (int gid = 0; gid < read.GlyphCount; gid++)
        {
            using SKPath? decoded = read.Outline((ushort)gid, SizePt);
            using SKPath? raw = font.GetGlyphPath((ushort)gid);
            bool scalerHasOutline = raw is not null && !raw.IsEmpty;
            if (decoded is null || !scalerHasOutline)
            {
                Assert.True(
                    decoded is null == !scalerHasOutline,
                    $"{name} gid {gid}: the glyf reader {(decoded is null ? "found no outline" : "found an outline")} where the scaler {(scalerHasOutline ? "found one" : "found none")}.");
                continue;
            }

            ScalerOracle.Normalise(raw!, snapped, face.UnitsPerEm, SizePt, snap: true);

            compared++;
            (int max, int bytes, bool anyInk) = raster.Compare(decoded, snapped);
            if (anyInk)
            {
                inked++;
            }

            if (max != 0 && differing.Count < 12)
            {
                differing.Add(FormattableString.Invariant($"gid {gid}: {bytes} bytes differ, by up to {max}"));
            }
        }

        Assert.True(compared >= read.GlyphCount / 2, $"{name}: only {compared} of {read.GlyphCount} glyphs were compared.");
        Assert.True(inked >= compared / 2, $"{name}: only {inked} of {compared} compared glyphs put ink on the canvas.");
        Assert.True(
            differing.Count == 0,
            $"{name}: the glyf reading and the scaler's snapped outline rasterise differently for these glyphs (first twelve):\n"
            + string.Join("\n", differing));
    }

    [Theory]
    [MemberData(nameof(VendoredFaces.AllRows), MemberType = typeof(VendoredFaces))]
    public void Every_glyph_of_the_face_decodes_to_the_scalers_outline_within_the_scalers_own_rounding(string name)
    {
        // The comparison at the coordinates rather than the pixels, over every face including the
        // 1000-unit-em Caladea that no snap brings back onto the grid: the scaler's outline with its
        // numbers as reported and only its spelling normalised, walked verb for verb beside the
        // reader's, every coordinate's distance taken in design units. What separates the two is
        // then exactly what the scaler did to the coordinates on the way — measured per family and
        // pinned as the bound, on both platforms — and not what Skia's anti-aliaser made of that
        // afterwards, which a pixel comparison amplifies past any bound that would still pin
        // something: a 26.6 rounding that moves a small glyph's bounds by a pixel flips Skia from
        // its analytic anti-aliaser to its supersampling one, and a thin serif then differs by a
        // hundred levels (Caladea-Regular gid 413, measured 2026-11-12 on linux-x64: 123 of 255).
        // A decoding defect is a different shape: a verb the two spell differently, or a coordinate
        // off by whole design units.
        VendoredFaces.Face face = VendoredFaces.Named(name);
        TrueTypeFace read = Read(face.Bytes);
        double bound = face.UnitsPerEm == 2048 ? CarlitoScalerRoundingUnits : CaladeaScalerRoundingUnits;
        double unitsPerPt = face.UnitsPerEm / SizePt;

        using var data = SKData.CreateCopy(face.Bytes);
        using var typeface = SKTypeface.FromData(data, 0);
        using SKFont font = new(typeface, (float)SizePt);
        using SKPath normalised = new();

        List<string> misspelled = [];
        double worst = 0.0;
        int worstGid = -1;
        int compared = 0;
        int coordinates = 0;
        for (int gid = 0; gid < read.GlyphCount; gid++)
        {
            using SKPath? decoded = read.Outline((ushort)gid, SizePt);
            using SKPath? scaler = font.GetGlyphPath((ushort)gid);
            if (decoded is null || scaler is null || scaler.IsEmpty)
            {
                continue;
            }

            compared++;
            ScalerOracle.Normalise(scaler, normalised, face.UnitsPerEm, SizePt, snap: false);
            List<(SKPathVerb Verb, SKPoint[] Points)> mine = Segments(decoded);
            List<(SKPathVerb Verb, SKPoint[] Points)> theirs = Segments(normalised);
            if (!mine.Select(static segment => segment.Verb).SequenceEqual(theirs.Select(static segment => segment.Verb)))
            {
                if (misspelled.Count < 12)
                {
                    misspelled.Add(FormattableString.Invariant($"gid {gid}: {Verbs(mine)} against the scaler's {Verbs(theirs)}"));
                }

                continue;
            }

            for (int segment = 0; segment < mine.Count; segment++)
            {
                SKPoint[] ours = NewPoints(mine[segment].Verb, mine[segment].Points);
                SKPoint[] scalers = NewPoints(theirs[segment].Verb, theirs[segment].Points);
                for (int point = 0; point < ours.Length; point++)
                {
                    coordinates++;
                    double distance = Math.Max(
                        Math.Abs((double)ours[point].X - scalers[point].X),
                        Math.Abs((double)ours[point].Y - scalers[point].Y)) * unitsPerPt;
                    if (distance > worst)
                    {
                        worst = distance;
                        worstGid = gid;
                    }
                }
            }
        }

        Assert.True(compared >= read.GlyphCount / 2, $"{name}: only {compared} of {read.GlyphCount} glyphs were compared.");
        Assert.True(
            misspelled.Count == 0,
            $"{name}: the glyf reading and the scaler's outline spell these glyphs differently (first twelve):\n"
            + string.Join("\n", misspelled));
        Assert.True(
            worst <= bound,
            FormattableString.Invariant(
                $"{name}: over {coordinates} coordinates of {compared} glyphs, the glyf reading and the scaler's outline differ by up to {worst:0.000000} design units (gid {worstGid}), above the family's measured bound of {bound}."));
    }

    /// <summary>Reads a face this reader must accept.</summary>
    private static TrueTypeFace Read(byte[] face)
    {
        Assert.True(TrueTypeFace.TryRead(face, out TrueTypeFace? read), "the bytes were not read as a TrueType-flavoured face.");
        return read;
    }

    /// <summary>The offset of one table in an assembled font, read from its directory.</summary>
    private static int TableOffset(byte[] font, string tag)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int index = 0; index < count; index++)
        {
            int record = 12 + (16 * index);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            }
        }

        throw new InvalidOperationException("no '" + tag + "' table in the assembled font.");
    }

    /// <summary>
    /// A path as text: verb letters and the coordinates each introduces, shortest round-trip,
    /// invariant — so an expected outline can be written down and read.
    /// </summary>
    private static string Render(SKPath path)
    {
        StringBuilder text = new();
        foreach ((SKPathVerb verb, SKPoint[] points) in Segments(path))
        {
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(Letter(verb));
            foreach (SKPoint point in NewPoints(verb, points))
            {
                text.Append(' ').Append(point.X.ToString("R", CultureInfo.InvariantCulture))
                    .Append(' ').Append(point.Y.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        return text.ToString();
    }

    /// <summary>A path's verbs as one string of letters, for a message that names a spelling.</summary>
    private static string Verbs(List<(SKPathVerb Verb, SKPoint[] Points)> segments) =>
        string.Concat(segments.Select(static segment => Letter(segment.Verb)));

    private static char Letter(SKPathVerb verb) => verb switch
    {
        SKPathVerb.Move => 'M',
        SKPathVerb.Line => 'L',
        SKPathVerb.Quad => 'Q',
        SKPathVerb.Conic => 'K',
        SKPathVerb.Cubic => 'C',
        SKPathVerb.Close => 'Z',
        _ => '?',
    };

    /// <summary>The points a verb introduces — every point Skia hands over except the one carried from the verb before.</summary>
    private static SKPoint[] NewPoints(SKPathVerb verb, SKPoint[] points) => verb switch
    {
        SKPathVerb.Move => [points[0]],
        SKPathVerb.Line => [points[1]],
        SKPathVerb.Quad or SKPathVerb.Conic => [points[1], points[2]],
        SKPathVerb.Cubic => [points[1], points[2], points[3]],
        _ => [],
    };

    /// <summary>Walks a path's verbs, with the points Skia hands over for each.</summary>
    private static List<(SKPathVerb Verb, SKPoint[] Points)> Segments(SKPath path)
    {
        List<(SKPathVerb, SKPoint[])> segments = [];
        Span<SKPoint> points = stackalloc SKPoint[4];
        using SKPath.RawIterator iterator = path.CreateRawIterator();
        while (true)
        {
            SKPathVerb verb = iterator.Next(points);
            if (verb == SKPathVerb.Done)
            {
                return segments;
            }

            segments.Add((verb, points.ToArray()));
        }
    }

    /// <summary>
    /// Two glyph canvases drawn the way FS-07 §11 draws a glyph — the outline translated in the
    /// path to its origin, the canvas scaled to 144 dpi, the page's antialiased fill — and compared
    /// byte for byte.
    /// </summary>
    private sealed class GlyphRaster : IDisposable
    {
        private static readonly SKImageInfo Info = new(CanvasWidthPx, CanvasHeightPx, SKColorType.Rgba8888, SKAlphaType.Premul);

        private readonly SKBitmap _left = new(Info);
        private readonly SKBitmap _right = new(Info);
        private readonly SKPath _moved = new();
        private readonly SKPaint _fill = new() { Style = SKPaintStyle.Fill, IsAntialias = true, Color = SKColors.Black };

        /// <summary>Draws both outlines and compares the rasters.</summary>
        /// <returns>The largest byte difference, how many bytes differ, and whether either raster has ink at all.</returns>
        internal (int MaxDifference, int DifferingBytes, bool AnyInk) Compare(SKPath left, SKPath right)
        {
            Draw(_left, left);
            Draw(_right, right);

            ReadOnlySpan<byte> a = _left.GetPixelSpan();
            ReadOnlySpan<byte> b = _right.GetPixelSpan();
            Assert.Equal(a.Length, b.Length);

            int max = 0;
            int differing = 0;
            bool anyInk = false;
            for (int index = 0; index < a.Length; index++)
            {
                if (a[index] != 0 || b[index] != 0)
                {
                    anyInk = true;
                }

                int difference = Math.Abs(a[index] - b[index]);
                if (difference != 0)
                {
                    differing++;
                    if (difference > max)
                    {
                        max = difference;
                    }
                }
            }

            return (max, differing, anyInk);
        }

        public void Dispose()
        {
            _fill.Dispose();
            _moved.Dispose();
            _left.Dispose();
            _right.Dispose();
        }

        private void Draw(SKBitmap bitmap, SKPath outline)
        {
            using SKCanvas canvas = new(bitmap);
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(2f);
            outline.Transform(SKMatrix.CreateTranslation(OriginXPt, OriginYPt), _moved);
            canvas.DrawPath(_moved, _fill);
        }
    }
}
