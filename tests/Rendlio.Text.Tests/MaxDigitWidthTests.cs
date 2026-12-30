using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §4's <c>MeasureMaxDigitWidthPx</c>:
/// <c>ceil(max over d in '0'..'9' of hmtx.advance(gid(d)) / head.unitsPerEm * sizePt * 96 / 72)</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Ground truth is the font tables, not an observation of any other renderer.</b> Every pinned
/// pixel count below was computed from the vendored binaries' own <c>head.unitsPerEm</c> and widest
/// digit <c>hmtx</c> advance — the pair <c>SfntFontTests</c> pins independently — put through the
/// formula as FS-06 §4 writes it. Two numbers per face is all it takes, so each row can be checked
/// by hand:
/// </para>
/// <list type="table">
/// <item><description>Carlito, all four faces: unitsPerEm 2048, widest digit 1038 design units. 1038 / 2048 × pt × 96 / 72 → 8 pt 5.40625, 10 pt 6.7578125, 11 pt 7.43359375, 12 pt 8.109375.</description></item>
/// <item><description>Caladea Regular: unitsPerEm 1000, widest digit 517 → 5.5147, 6.8933, 7.5827, 8.272.</description></item>
/// <item><description>Caladea Bold: 556 → 5.9307, 7.4133, 8.1547, 8.896.</description></item>
/// <item><description>Caladea Italic: 490 → 5.2267, 6.5333, 7.1867, 7.84.</description></item>
/// <item><description>Caladea BoldItalic: 558 → 5.952, 7.44, 8.184, 8.928.</description></item>
/// <item><description>Liberation Sans, all four faces: unitsPerEm 2048, widest digit 1139 → 5.932292, 7.415365, 8.156901, 8.898438.</description></item>
/// <item><description>Liberation Serif, all four: 1024 → 5.333333, 6.666667, 7.333333, 8.0 — half the em exactly, so the 12 pt reading lands on an integer and the ceiling is the identity.</description></item>
/// <item><description>Liberation Mono, all four: 1229 → 6.401042, 8.001302, 8.801432, 9.601562.</description></item>
/// <item><description>Selawik Regular: 1104 → 5.75, 7.1875, 7.90625, 8.625. Bold: 1178 → 6.135417, 7.669271, 8.436198, 9.203125.</description></item>
/// <item><description>Gelasio Regular and Italic: 1257 → 6.546875, 8.183594, 9.001953, 9.820312. Bold and BoldItalic: 1436 → 7.479167, 9.348958, 10.283854, 11.21875.</description></item>
/// </list>
/// <para>
/// Carlito's ten digits share one advance — tabular figures, as a Calibri metric substitute must
/// have — so its widest digit is every digit. Caladea's are proportional and differ, and in the Bold
/// and BoldItalic faces the widest is '8', not '0' or '9', which is what makes FS-06 §4's maximum
/// observable on a real face rather than only on a synthetic one.
/// </para>
/// <para>
/// <b>ADR-018's five families put a monospaced face and a whole-fraction em in the census.</b>
/// Liberation Mono is the first bundled face whose digits are fixed-pitch <em>by design</em> rather
/// than by tabular figures, and its 1229/2048 is the widest MDW of any bundled face — which is the
/// whole reason FS-06 §3 has a Courier New row at all, since resolving a figure column to a
/// proportional sans moves every column width FS-03 §2 derives from it. Liberation Serif's 1024 is
/// exactly half its em, so its 12 pt reading is the integer 8 and the ceiling does nothing; a
/// formula that rounded instead of ceiling would agree with this row and with no other.
/// </para>
/// <para>
/// The MDW is the seed of FS-03 §2's column widths, and everything after this integer — the pixel
/// math and the ×0.75 px→pt conversion — is FS-03's. A ±1 px error here shifts every column and can
/// move a page break, which is why these are pinned integers rather than tolerances.
/// </para>
/// </remarks>
public sealed class MaxDigitWidthTests
{
    private const string FontResourcePrefix = "Rendlio.Text.Assets.Fonts.";

    /// <summary>The em square the synthetic faces use, so their arithmetic reads in per-mille.</summary>
    private const ushort SyntheticUnitsPerEm = 1000;

    /// <summary>The sizes each pinned row is stated at.</summary>
    private static readonly double[] PinnedSizesPt = [8.0, 10.0, 11.0, 12.0];

    /// <summary>The MDW of each vendored face at each of <see cref="PinnedSizesPt"/>.</summary>
    private static readonly (string File, int[] ExpectedPx)[] Pinned =
    [
        ("Carlito-Regular.ttf", [6, 7, 8, 9]),
        ("Carlito-Bold.ttf", [6, 7, 8, 9]),
        ("Carlito-Italic.ttf", [6, 7, 8, 9]),
        ("Carlito-BoldItalic.ttf", [6, 7, 8, 9]),
        ("Caladea-Regular.ttf", [6, 7, 8, 9]),
        ("Caladea-Bold.ttf", [6, 8, 9, 9]),
        ("Caladea-Italic.ttf", [6, 7, 8, 8]),
        ("Caladea-BoldItalic.ttf", [6, 8, 9, 9]),
        ("LiberationSans-Regular.ttf", [6, 8, 9, 9]),
        ("LiberationSans-Bold.ttf", [6, 8, 9, 9]),
        ("LiberationSans-Italic.ttf", [6, 8, 9, 9]),
        ("LiberationSans-BoldItalic.ttf", [6, 8, 9, 9]),
        ("LiberationSerif-Regular.ttf", [6, 7, 8, 8]),
        ("LiberationSerif-Bold.ttf", [6, 7, 8, 8]),
        ("LiberationSerif-Italic.ttf", [6, 7, 8, 8]),
        ("LiberationSerif-BoldItalic.ttf", [6, 7, 8, 8]),
        ("LiberationMono-Regular.ttf", [7, 9, 9, 10]),
        ("LiberationMono-Bold.ttf", [7, 9, 9, 10]),
        ("LiberationMono-Italic.ttf", [7, 9, 9, 10]),
        ("LiberationMono-BoldItalic.ttf", [7, 9, 9, 10]),
        ("Selawik-Regular.ttf", [6, 8, 8, 9]),
        ("Selawik-Bold.ttf", [7, 8, 9, 10]),
        ("Gelasio-Regular.ttf", [7, 9, 10, 10]),
        ("Gelasio-Bold.ttf", [8, 10, 11, 12]),
        ("Gelasio-Italic.ttf", [7, 9, 10, 10]),
        ("Gelasio-BoldItalic.ttf", [8, 10, 11, 12]),
    ];

    /// <summary>One row per (face, size) pair.</summary>
    /// <returns>The hundred and four pinned measurements.</returns>
    public static TheoryData<string, double, int> PinnedMeasurements()
    {
        TheoryData<string, double, int> data = new();
        foreach ((string file, int[] expected) in Pinned)
        {
            for (int index = 0; index < PinnedSizesPt.Length; index++)
            {
                data.Add(file, PinnedSizesPt[index], expected[index]);
            }
        }

        return data;
    }

    /// <summary>The twenty-six faces, by file name.</summary>
    /// <returns>One row per face.</returns>
    public static TheoryData<string> VendoredFaces()
    {
        TheoryData<string> data = new();
        foreach ((string file, _) in Pinned)
        {
            data.Add(file);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(PinnedMeasurements))]
    public void The_MDW_of_a_vendored_face_is_what_its_own_tables_yield(string file, double sizePt, int expectedPx)
    {
        FontMeasurement.MeasureMaxDigitWidthPx(Resolved(file), sizePt).ShouldBe(
            expectedPx,
            customMessage:
                $"MDW of '{file}' at {sizePt} pt. Derived from this face's head.unitsPerEm and its "
                + "widest digit hmtx advance through FS-06 §4's formula; FS-03 §2 turns it into "
                + "every column width in the sheet.");
    }

    [Fact]
    public void The_maximum_is_taken_over_all_ten_digits()
    {
        // Caladea Bold's widest digit is '8' at 556 design units, while '0' is 533 and '9' is 534.
        // At 30 pt those three land either side of a pixel boundary, so a formula that measured only
        // the first digit, or only the last, is one pixel narrow — and every column in the sheet with
        // it. The two rejected readings are computed here rather than asserted as prose, in the shape
        // Fs06SubsetContractTests uses for FS-06 §11.5's foreclosed operands.
        FontMeasurement.MeasureMaxDigitWidthPx(Resolved("Caladea-Bold.ttf"), 30.0).ShouldBe(23);

        FormulaPx(533, 1000, 30.0).ShouldBe(22, "the '0'-only reading");
        FormulaPx(534, 1000, 30.0).ShouldBe(22, "the '9'-only reading");
        FormulaPx(556, 1000, 30.0).ShouldBe(23, "the maximum, at '8'");
    }

    [Theory]
    [MemberData(nameof(VendoredFaces))]
    public void Measuring_the_same_face_twice_gives_the_same_pixel_count(string file)
    {
        // FS-00 §3 R4: the output is a function of the input bytes and the options. Two calls, and
        // two independently read copies of the same face — BundledFontFace.ReadBytes hands out a
        // fresh array each time, so this also says the reader does not consume or mutate what it
        // was given.
        ResolvedFont first = Resolved(file);
        ResolvedFont second = Resolved(file);

        int once = FontMeasurement.MeasureMaxDigitWidthPx(first, 11.0);

        FontMeasurement.MeasureMaxDigitWidthPx(first, 11.0).ShouldBe(once);
        FontMeasurement.MeasureMaxDigitWidthPx(second, 11.0).ShouldBe(once);
    }

    [Fact]
    public void The_ceiling_is_the_only_rounding()
    {
        // Two cases the FS's wording turns on. 750 / 1000 × 10 × 96 / 72 is exactly 10.0, and the
        // ceiling of an integer is that integer — a formula that added a pixel "for the partial one"
        // would say 11. Carlito at 11 pt is 7.43359375, which rounds to 7 and ceils to 8 — a formula
        // that rounded would be a pixel narrow on the most common cell font size in the corpus.
        int exact = FontMeasurement.MeasureMaxDigitWidthPx(
            Synthetic(SyntheticSfnt.Font(SyntheticUnitsPerEm, 16, Advances(16, 750), DigitCmap(1))),
            10.0);
        exact.ShouldBe(10);

        FontMeasurement.MeasureMaxDigitWidthPx(Resolved("Carlito-Regular.ttf"), 11.0).ShouldBe(8);
    }

    [Fact]
    public void A_digit_with_no_cmap_entry_measures_the_notdef_advance()
    {
        // FS-06 §4 states the formula over `gid(d)`, and an unmapped code point's gid is 0.
        // `hmtx.advance(0)` is a defined advance, so the formula applies to it literally rather than
        // the method having to invent a rule for a font that maps no digits. Glyph 0 is given 901
        // design units and every other glyph 100, so the two answers are four pixels apart and
        // cannot be confused.
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('A', 'A', 1))));
        ushort[] advances = [901, 100, 100, 100];

        FontMeasurement.MeasureMaxDigitWidthPx(
                Synthetic(SyntheticSfnt.Font(SyntheticUnitsPerEm, 4, advances, cmap)), 10.0)
            .ShouldBe(13, "901 / 1000 × 10 × 96 / 72 = 12.0133…");

        FormulaPx(100, SyntheticUnitsPerEm, 10.0).ShouldBe(2, "what a mapped glyph of this font measures");
    }

    [Fact]
    public void A_digit_in_the_trailing_advance_run_measures_the_last_advance()
    {
        // numberOfHMetrics is 2 against 16 glyphs, and the digits map to glyphs 5..14 — all inside
        // the run that repeats the last longHorMetric. Reading hmtx as a flat array of advances would
        // return glyph 5's left side bearing, zero here, and an MDW of 0 px.
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("cmap", DigitCmap(5)),
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(2)),
            ("hmtx", SyntheticSfnt.Hmtx(100, 700)),
            ("maxp", SyntheticSfnt.Maxp(16)));

        FontMeasurement.MeasureMaxDigitWidthPx(Synthetic(font), 10.0)
            .ShouldBe(10, "700 / 1000 × 10 × 96 / 72 = 9.333…");
    }

    [Fact]
    public void A_font_whose_only_Unicode_cmap_is_format_12_measures_through_it()
    {
        // No bundled face carries one, and FS-06 §11.2 keeps a format 12 subtable in a subset when
        // one is used, so the path has to work before §11 relies on it.
        byte[] cmap = SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding,
                SyntheticSfnt.CoverageSubtable((0x30, 0x39, 1))));
        ushort[] advances = [100, 400, 400, 400, 400, 400, 400, 400, 400, 400, 640, 100];

        FontMeasurement.MeasureMaxDigitWidthPx(
                Synthetic(SyntheticSfnt.Font(SyntheticUnitsPerEm, 12, advances, cmap)), 10.0)
            .ShouldBe(9, "'9' is glyph 10 at 640 design units: 640 / 1000 × 10 × 96 / 72 = 8.533…");
    }

    [Fact]
    public void A_null_font_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => FontMeasurement.MeasureMaxDigitWidthPx(null!, 11.0))
            .ParamName.ShouldBe("font");
    }

    [Theory]
    [InlineData(1e10)]
    [InlineData(1e30)]
    public void A_digit_wider_than_an_int_counts_is_refused_rather_than_narrowed(double sizePt)
    {
        // The conversion makes int.MaxValue of 1e30: a column width nobody stated, and no failure.
        Should.Throw<ArgumentOutOfRangeException>(
                () => FontMeasurement.MeasureMaxDigitWidthPx(Resolved("Carlito-Regular.ttf"), sizePt))
            .ParamName.ShouldBe("sizePt");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0.0)]
    [InlineData(-11.0)]
    public void A_size_that_is_not_a_positive_finite_number_is_refused(double sizePt)
    {
        // NaN is the one that needs saying: it is neither negative nor zero, so a positivity check
        // alone lets it through, and ceil(NaN) cast to int is 0 on this runtime — a column of no
        // width, and nothing anywhere reporting why.
        Should.Throw<ArgumentOutOfRangeException>(
                () => FontMeasurement.MeasureMaxDigitWidthPx(Resolved("Carlito-Regular.ttf"), sizePt))
            .ParamName.ShouldBe("sizePt");
    }

    [Fact]
    public void A_resolved_font_carrying_no_bytes_is_refused_as_the_callers_error()
    {
        // ResolvedFont validates none of its members by design, so an empty or absent FontBytes
        // reaches here. Distinguished from a malformed font: there is nothing to parse, so naming
        // the parameter is the honest answer.
        Should.Throw<ArgumentException>(() => FontMeasurement.MeasureMaxDigitWidthPx(Synthetic([]), 11.0))
            .ParamName.ShouldBe("font");

        Should.Throw<ArgumentException>(() => FontMeasurement.MeasureMaxDigitWidthPx(Synthetic(null!), 11.0))
            .ParamName.ShouldBe("font");
    }

    [Fact]
    public void A_malformed_font_is_refused_as_a_format_error()
    {
        // The type FS-03 can catch from another assembly. FS-06 §1 step 1 is the boundary that turns
        // this into W5007 and skips the file; nothing is reported from here, because a measurement
        // primitive would report once per call and §1's contract is once per file.
        Should.Throw<FormatException>(
            () => FontMeasurement.MeasureMaxDigitWidthPx(Synthetic(new byte[8]), 11.0));

        byte[] noCmap = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(16)),
            ("hmtx", SyntheticSfnt.Hmtx(Advances(16, 500))),
            ("maxp", SyntheticSfnt.Maxp(16)));

        Should.Throw<FormatException>(() => FontMeasurement.MeasureMaxDigitWidthPx(Synthetic(noCmap), 11.0))
            .Message.ShouldContain("no 'cmap' table");
    }

    [Fact]
    public void A_font_offering_no_Unicode_cmap_subtable_still_has_an_MDW()
    {
        // FS-06 §4: "as does a font offering no eligible subtable at all. So every font that can be
        // read has an MDW." Reachable only through the public method — the reader half of it is
        // pinned in SfntFontTests, but the sentence is about what MeasureMaxDigitWidthPx returns.
        // Both shapes: a cmap holding only a Macintosh format 6 subtable, and a cmap holding none.
        // Glyph 0 is 901 design units against 100 for every other glyph, so measuring .notdef and
        // measuring a mapped glyph are four pixels apart.
        ushort[] advances = [901, 100, 100, 100];

        byte[] macintoshOnly = SyntheticSfnt.Cmap(
            (SyntheticSfnt.MacintoshPlatform, 0, SyntheticSfnt.TrimmedSubtable('0', 1, 2, 3)));

        FontMeasurement.MeasureMaxDigitWidthPx(
                Synthetic(SyntheticSfnt.Font(SyntheticUnitsPerEm, 4, advances, macintoshOnly)), 10.0)
            .ShouldBe(13, "901 / 1000 × 10 × 96 / 72 = 12.0133…, the .notdef advance");

        FontMeasurement.MeasureMaxDigitWidthPx(
                Synthetic(SyntheticSfnt.Font(SyntheticUnitsPerEm, 4, advances, SyntheticSfnt.Cmap())), 10.0)
            .ShouldBe(13, "a cmap with no encoding records at all");
    }

    [Fact]
    public void The_MDW_does_not_move_with_the_ambient_culture()
    {
        // A library primitive never gets to choose the culture it runs under, and FS-00 §3 R4 makes
        // the output a function of the input bytes and the options — not of the host. The formula is
        // double arithmetic with no parse and no format, so this is a guard on the whole chain
        // rather than a trap any one line springs today: the shape a later `sizePt.ToString()` or a
        // culture-sensitive comparison would break. Same technique as
        // Rendlio.Engine.Tests.OutputCultureInvarianceTests — the repo builds with
        // InvariantGlobalization, so a hostile clone of the invariant culture stands in for de-DE.
        foreach ((string file, _) in Pinned)
        {
            int invariant = FontMeasurement.MeasureMaxDigitWidthPx(Resolved(file), 11.0);
            int hostile = InCommaDecimalCulture(
                () => FontMeasurement.MeasureMaxDigitWidthPx(Resolved(file), 11.0));

            hostile.ShouldBe(invariant, $"'{file}' measured differently under a comma-decimal culture.");
        }
    }

    [Fact]
    public void Measuring_does_not_modify_the_bytes_it_was_given()
    {
        // SfntFont holds a window onto the caller's array rather than a copy — that is what makes
        // the reader allocation-conscious — so nothing in it may write. ResolvedFont.FontBytes is
        // the workbook's resolved face, measured once per column-width derivation and then handed
        // to FS-06 §11's subsetter and FS-10's embedder; a reader that normalised a table in place
        // would corrupt the font that gets embedded, far from here.
        byte[] bytes = Resolved("Caladea-Bold.ttf").FontBytes;
        byte[] before = [.. bytes];

        FontMeasurement.MeasureMaxDigitWidthPx(Synthetic(bytes), 30.0).ShouldBe(23);

        bytes.ShouldBe(before, "measuring rewrote the font it was given.");
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run under the hostile culture.</param>
    /// <returns>The body's result.</returns>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            CultureInfo.CurrentCulture = culture;

            // Self-check: if the culture ever stops being hostile this test becomes a no-op.
            0.75.ToString(CultureInfo.CurrentCulture).ShouldBe("0,75");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>FS-06 §4's formula for one advance, for the readings a test means to reject.</summary>
    /// <param name="advance">The advance in design units.</param>
    /// <param name="unitsPerEm">The em square.</param>
    /// <param name="sizePt">The size in points.</param>
    /// <returns>The ceiled pixel count.</returns>
    private static int FormulaPx(int advance, int unitsPerEm, double sizePt) =>
        (int)Math.Ceiling(advance / (double)unitsPerEm * sizePt * 96.0 / 72.0);

    /// <summary>A Windows BMP format 4 <c>cmap</c> mapping U+0030..U+0039 onto ten glyphs.</summary>
    /// <param name="startGlyph">The glyph U+0030 maps to.</param>
    /// <returns>The <c>cmap</c> table bytes.</returns>
    private static byte[] DigitCmap(int startGlyph) =>
        SyntheticSfnt.Cmap(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('0', '9', startGlyph))));

    private static ushort[] Advances(int count, ushort advance) => [.. Enumerable.Repeat(advance, count)];

    /// <summary>One of the twenty-six bundled faces, as FS-06 §1 would have resolved it.</summary>
    /// <param name="file">The face's file name under <c>Assets/Fonts</c>.</param>
    /// <returns>The resolved font.</returns>
    private static ResolvedFont Resolved(string file)
    {
        BundledFontFace face = BundledFonts.Faces.Single(
            candidate => candidate.ResourceName == FontResourcePrefix + file);

        return new ResolvedFont(
            IrFontId: 0,
            Requested: new FontKey(face.Family, face.Bold, face.Italic),
            UsedFamily: face.Family,
            UsedBold: face.Bold,
            UsedItalic: face.Italic,
            Source: FontSource.Bundled,
            SubstitutionReason: null,
            FontBytes: face.ReadBytes(),
            SourceSha256: face.Sha256,
            Synthetic: SyntheticStyle.None);
    }

    /// <summary>A resolved font over arbitrary bytes, for the faces the bundled set does not contain.</summary>
    /// <param name="fontBytes">The font file.</param>
    /// <returns>The resolved font.</returns>
    private static ResolvedFont Synthetic(byte[] fontBytes) =>
        new(
            IrFontId: 0,
            Requested: new FontKey("Synthetic", false, false),
            UsedFamily: "Synthetic",
            UsedBold: false,
            UsedItalic: false,
            Source: FontSource.UserDir,
            SubstitutionReason: null,
            FontBytes: fontBytes,
            SourceSha256: new string('0', 64),
            Synthetic: SyntheticStyle.None);
}
