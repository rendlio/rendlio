using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §5's <see cref="FontMetrics"/>: the source precedence (<b><c>hhea</c> wins</b>), the
/// <c>OS/2</c> fallback, the cap- and x-height zero-fallbacks, and
/// <c>lineHeightPt(sizePt) = (Ascent + Descent + LineGap) × sizePt</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Ground truth is the font tables, not an observation of any other renderer.</b> Every design
/// unit in <see cref="Vendored"/> was read out of the committed binaries' own <c>hhea</c>,
/// <c>OS/2</c> and <c>post</c> tables, and every expected ratio below is that number over the
/// face's <c>head.unitsPerEm</c>. Nothing here is a float literal somebody fitted: the assertions
/// divide the pinned design units, so a reader can check any row with a calculator and a hex
/// editor.
/// </para>
/// <para>
/// <b>Carlito cannot tell FS-06 §5's two rules apart, and Caladea can.</b> All four Carlito faces
/// state <c>hhea.ascender</c> 1950 against <c>OS/2.usWinAscent</c> 1950 and <c>hhea.descender</c>
/// −550 against <c>usWinDescent</c> 550 — the two branches produce the identical ratio, so an
/// implementation that took the fallback unconditionally would measure every Carlito face
/// correctly. All four Caladea faces state <c>hhea</c> 900/−250 against <c>usWin</c> 1050/250, and
/// there the branches differ by 0.15 em of ascent. That is why
/// <see cref="Ascent_and_descent_come_from_hhea_not_from_the_OS2_window"/> is a Caladea test, and
/// why the fallback's own coverage is synthetic: no bundled face states an unusable <c>hhea</c>,
/// so rule 2 is unreachable from all twenty-six.
/// </para>
/// <para>
/// <b>ADR-018's faces widened two of these claims and left the third alone.</b> Gelasio and Selawik
/// join Caladea in discriminating the two rules — Gelasio states <c>hhea</c> 1900/−700 against
/// <c>usWin</c> 2600/800, a 0.34 em difference in ascent, which is more than twice Caladea's — so
/// the discriminating case is no longer one family's. And <b>Liberation Sans and Serif are the
/// first bundled faces with a non-zero <c>hhea.lineGap</c></b>, 67 and 87 design units: until they
/// arrived, <c>lineHeightPt</c>'s third term was zero for every vendored face and only a synthetic
/// one could show it contributing. <see cref="Vendored"/>'s rows are what make both statements
/// checkable rather than claimed.
/// </para>
/// <para>
/// These nine ratios reach FS-03 §3.2's row heights and FS-06 §8's underline and strike geometry.
/// They are pinned exactly rather than within a tolerance for the reason FS-06 §4 gives for the
/// MDW: an error absorbed here is one nothing downstream can see.
/// </para>
/// </remarks>
public sealed class FontMetricsTests
{
    private const string FontResourcePrefix = "Rendlio.Text.Assets.Fonts.";

    /// <summary>The em square the synthetic faces use, so their arithmetic reads in per-mille.</summary>
    private const ushort SyntheticUnitsPerEm = 1000;

    /// <summary>FS-06 §5's cap-height fallback when <c>OS/2.sCapHeight</c> is zero.</summary>
    private const double FallbackCapHeightEm = 0.7;

    /// <summary>FS-06 §5's x-height fallback when <c>OS/2.sxHeight</c> is zero.</summary>
    private const double FallbackXHeightEm = 0.5;

    /// <summary>
    /// One vendored face's FS-06 §5 source fields, in design units, exactly as its tables state
    /// them.
    /// </summary>
    /// <param name="File">The face's file name under <c>Assets/Fonts</c>.</param>
    /// <param name="UnitsPerEm"><c>head.unitsPerEm</c> — the denominator of every ratio.</param>
    /// <param name="HheaAscender"><c>hhea.ascender</c>.</param>
    /// <param name="HheaDescender"><c>hhea.descender</c>, negative.</param>
    /// <param name="HheaLineGap"><c>hhea.lineGap</c>.</param>
    /// <param name="WindowsAscent"><c>OS/2.usWinAscent</c> — what rule 2 would have taken.</param>
    /// <param name="WindowsDescent"><c>OS/2.usWinDescent</c> — likewise.</param>
    /// <param name="CapHeight"><c>OS/2.sCapHeight</c>.</param>
    /// <param name="XHeight"><c>OS/2.sxHeight</c>.</param>
    /// <param name="UnderlinePosition"><c>post.underlinePosition</c>, negative below the baseline.</param>
    /// <param name="UnderlineThickness"><c>post.underlineThickness</c>.</param>
    /// <param name="StrikeoutPosition"><c>OS/2.yStrikeoutPosition</c>.</param>
    /// <param name="StrikeoutSize"><c>OS/2.yStrikeoutSize</c>.</param>
    public sealed record FaceFields(
        string File,
        int UnitsPerEm,
        int HheaAscender,
        int HheaDescender,
        int HheaLineGap,
        int WindowsAscent,
        int WindowsDescent,
        int CapHeight,
        int XHeight,
        int UnderlinePosition,
        int UnderlineThickness,
        int StrikeoutPosition,
        int StrikeoutSize);

    /// <summary>
    /// The four tables FS-06 §5 sources its nine values from. Three of them — <c>hhea</c>,
    /// <c>OS/2</c>, <c>post</c> — are also three of the tables the OpenType specification requires
    /// every font to carry.
    /// </summary>
    private static readonly string[] TablesFs05Reads = ["head", "hhea", "OS/2", "post"];

    /// <summary>
    /// The twenty-six bundled faces' FS-06 §5 fields. Carlito 1.104 and Caladea 1.001 (ADR-011),
    /// Liberation 2.1.5, Selawik 1.01 and Gelasio 1.008 (ADR-018), as <c>Assets/manifest.json</c>
    /// vendored them.
    /// </summary>
    private static readonly FaceFields[] Vendored =
    [
        new("Carlito-Regular.ttf", 2048, 1950, -550, 0, 1950, 550, 1314, 978, -103, 194, 512, 134),
        new("Carlito-Bold.ttf", 2048, 1950, -550, 0, 1950, 550, 1328, 993, -103, 194, 512, 134),
        new("Carlito-Italic.ttf", 2048, 1950, -550, 0, 1950, 550, 1314, 983, -103, 194, 512, 134),
        new("Carlito-BoldItalic.ttf", 2048, 1950, -550, 0, 1950, 550, 1328, 993, -103, 194, 512, 134),
        new("Caladea-Regular.ttf", 1000, 900, -250, 0, 1050, 250, 667, 467, -75, 50, 280, 50),
        new("Caladea-Bold.ttf", 1000, 900, -250, 0, 1050, 250, 667, 484, -75, 50, 290, 50),
        new("Caladea-Italic.ttf", 1000, 900, -250, 0, 1050, 250, 667, 467, -75, 50, 280, 50),
        new("Caladea-BoldItalic.ttf", 1000, 900, -250, 0, 1050, 250, 667, 484, -75, 50, 290, 50),
        new("LiberationSans-Regular.ttf", 2048, 1854, -434, 67, 1854, 434, 1409, 1082, -67, 150, 530, 102),
        new("LiberationSans-Bold.ttf", 2048, 1854, -434, 67, 1854, 434, 1409, 1082, -2, 215, 530, 102),
        new("LiberationSans-Italic.ttf", 2048, 1854, -434, 67, 1854, 434, 1409, 1082, -67, 150, 530, 102),
        new("LiberationSans-BoldItalic.ttf", 2048, 1854, -434, 67, 1854, 434, 1409, 1082, -2, 215, 530, 102),
        new("LiberationSerif-Regular.ttf", 2048, 1825, -443, 87, 1825, 443, 1341, 940, -123, 100, 420, 100),
        new("LiberationSerif-Bold.ttf", 2048, 1825, -443, 87, 1825, 443, 1341, 940, -28, 195, 530, 102),
        new("LiberationSerif-Italic.ttf", 2048, 1825, -443, 87, 1825, 443, 1341, 940, -123, 100, 530, 102),
        new("LiberationSerif-BoldItalic.ttf", 2048, 1825, -443, 87, 1825, 443, 1341, 940, -28, 195, 530, 102),
        new("LiberationMono-Regular.ttf", 2048, 1705, -615, 0, 1705, 615, 1349, 1082, -393, 84, 530, 102),
        new("LiberationMono-Bold.ttf", 2048, 1705, -615, 0, 1705, 615, 1349, 1082, -272, 205, 530, 102),
        new("LiberationMono-Italic.ttf", 2048, 1705, -615, 0, 1705, 615, 1349, 1082, -393, 84, 530, 102),
        new("LiberationMono-BoldItalic.ttf", 2048, 1705, -615, 0, 1705, 615, 1349, 1082, -272, 205, 530, 102),
        new("Selawik-Regular.ttf", 2048, 2027, -431, 0, 2210, 514, 1434, 1024, -75, 50, 584, 50),
        new("Selawik-Bold.ttf", 2048, 2027, -431, 0, 2210, 514, 1434, 1024, -75, 50, 584, 50),
        new("Gelasio-Regular.ttf", 2048, 1900, -700, 0, 2600, 800, 1419, 986, -190, 106, 592, 106),
        new("Gelasio-Bold.ttf", 2048, 1900, -700, 0, 2600, 800, 1419, 994, -190, 106, 596, 106),
        new("Gelasio-Italic.ttf", 2048, 1900, -700, 0, 2600, 800, 1419, 986, -190, 106, 592, 106),
        new("Gelasio-BoldItalic.ttf", 2048, 1900, -700, 0, 2600, 800, 1419, 994, -190, 106, 596, 106),
    ];

    /// <summary>One row per vendored face.</summary>
    /// <returns>The twenty-six faces' fields.</returns>
    public static TheoryData<FaceFields> VendoredFaces()
    {
        TheoryData<FaceFields> data = new();
        foreach (FaceFields face in Vendored)
        {
            data.Add(face);
        }

        return data;
    }

    /// <summary>
    /// The four <c>hhea</c> shapes FS-06 §5 rule 1 rejects — it requires <c>ascender &gt; 0</c>
    /// <b>and</b> <c>descender &lt; 0</c>, so failing either condition takes rule 2.
    /// </summary>
    /// <returns>One row per rejected shape.</returns>
    public static TheoryData<int, int> HheaShapesThatFailRuleOne() => new()
    {
        { 0, -200 },        // no ascender
        { -800, -200 },     // ascender the wrong way round
        { 800, 0 },         // no descender
        { 800, 200 },       // descender the wrong way round
    };

    [Theory]
    [MemberData(nameof(VendoredFaces))]
    public void The_metrics_of_a_vendored_face_are_what_its_own_tables_yield(FaceFields face)
    {
        ArgumentNullException.ThrowIfNull(face);

        FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(face.File));
        double em = face.UnitsPerEm;

        // Rule 1 applies to all twenty-six: every face states a positive ascender and a negative
        // descender. The descent is negated on the way in, which is the sign convention
        // FontMetrics.Descent documents.
        metrics.Ascent.ShouldBe(face.HheaAscender / em, $"{face.File}: Ascent");
        metrics.Descent.ShouldBe(-face.HheaDescender / em, $"{face.File}: Descent");
        metrics.LineGap.ShouldBe(face.HheaLineGap / em, $"{face.File}: LineGap");

        metrics.CapHeight.ShouldBe(face.CapHeight / em, $"{face.File}: CapHeight");
        metrics.XHeight.ShouldBe(face.XHeight / em, $"{face.File}: XHeight");

        metrics.UnderlinePos.ShouldBe(face.UnderlinePosition / em, $"{face.File}: UnderlinePos");
        metrics.UnderlineThickness.ShouldBe(face.UnderlineThickness / em, $"{face.File}: UnderlineThickness");
        metrics.StrikePos.ShouldBe(face.StrikeoutPosition / em, $"{face.File}: StrikePos");
        metrics.StrikeThickness.ShouldBe(face.StrikeoutSize / em, $"{face.File}: StrikeThickness");
    }

    [Theory]
    [MemberData(nameof(VendoredFaces))]
    public void Every_vendored_face_states_the_two_signs_FS06_relies_on(FaceFields face)
    {
        ArgumentNullException.ThrowIfNull(face);

        FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(face.File));

        // FontMetrics documents both and enforces neither, so they are pinned on the faces the
        // engine actually draws with. Descent positive is what makes Ascent + Descent a height
        // rather than a difference; UnderlinePos negative is what puts FS-06 §8's underline under
        // the text rather than through it.
        metrics.Descent.ShouldBeGreaterThan(0.0, $"{face.File}: Descent must be positive below the baseline.");
        metrics.UnderlinePos.ShouldBeLessThan(0.0, $"{face.File}: UnderlinePos must be negative below the baseline.");
        metrics.LineGap.ShouldBeGreaterThanOrEqualTo(0.0, $"{face.File}: LineGap is never negative.");
    }

    [Fact]
    public void Ascent_and_descent_come_from_hhea_not_from_the_OS2_window()
    {
        // The discriminating face. Caladea Regular states hhea 900/-250 and OS/2 usWin 1050/250, so
        // rule 1 and rule 2 disagree by 0.15 em of ascent — 1.65 pt at 11 pt, more than two whole
        // 96-dpi pixels of row height. Carlito states 1950/-550 against 1950/550 and cannot tell the
        // two apart at all, which is why this assertion is not made on it.
        FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved("Caladea-Regular.ttf"));

        metrics.Ascent.ShouldBe(0.9, "hhea.ascender 900 / upem 1000");
        metrics.Descent.ShouldBe(0.25, "-hhea.descender -250 / upem 1000");

        // The reading this test means to reject, computed rather than asserted as prose — the shape
        // Fs06SubsetContractTests uses for FS-06 §11.5's foreclosed operands.
        (1050 / 1000.0).ShouldBe(1.05, "the OS/2 usWinAscent reading rule 1 forecloses");
        metrics.Ascent.ShouldNotBe(1.05);
    }

    [Theory]
    [MemberData(nameof(HheaShapesThatFailRuleOne))]
    public void The_OS2_window_is_used_when_hhea_states_no_usable_extent(int ascender, int descender)
    {
        // FS-06 §5 rule 1 needs both conditions. A font failing either has no usable vertical extent
        // in hhea — half of one would be worse than the fallback — so rule 2 reads OS/2. Unreachable
        // from the bundled set: all twenty-six state a positive ascender and a negative descender.
        FontMetrics metrics = FontMeasurement.ReadMetrics(
            Synthetic(MetricsFont(hheaAscender: ascender, hheaDescender: descender, hheaLineGap: 400)));

        metrics.Ascent.ShouldBe(0.85, "OS/2.usWinAscent 850 / upem 1000");
        metrics.Descent.ShouldBe(0.3, "OS/2.usWinDescent 300 / upem 1000 — already a magnitude, not negated");

        // "with LineGap = 0" — the OS/2 table states no line gap, so the hhea one is not carried
        // across even though this font declares 400 design units of it.
        metrics.LineGap.ShouldBe(0.0, "FS-06 §5 rule 2 states LineGap = 0.");
    }

    [Fact]
    public void A_negative_hhea_line_gap_is_clamped_to_zero()
    {
        // FS-06 §5 rule 1 writes max(0, lineGap). A negative gap would shorten every line of a
        // wrapped cell, and the clamp is the FS's, not this reader's.
        FontMetrics metrics = FontMeasurement.ReadMetrics(
            Synthetic(MetricsFont(hheaAscender: 800, hheaDescender: -200, hheaLineGap: -300)));

        metrics.LineGap.ShouldBe(0.0);
        metrics.LineHeightPt(10.0).ShouldBe(10.0, "(0.8 + 0.2 + 0) × 10 — the negative gap contributes nothing");
    }

    [Fact]
    public void A_positive_hhea_line_gap_is_part_of_the_line_height()
    {
        // The other half of the clamp: a font that asks for leading gets it, once per line. No
        // vendored face states a non-zero lineGap, so this is the only place the term is exercised
        // as anything but zero — and dropping it would shorten every wrapped cell by that much.
        FontMetrics metrics = FontMeasurement.ReadMetrics(
            Synthetic(MetricsFont(hheaAscender: 800, hheaDescender: -200, hheaLineGap: 250)));

        metrics.LineGap.ShouldBe(0.25);
        metrics.LineHeightPt(10.0).ShouldBe(12.5, "(0.8 + 0.2 + 0.25) × 10");
    }

    [Fact]
    public void Cap_and_x_height_fall_back_to_seven_and_five_tenths_of_an_em_when_the_font_states_zero()
    {
        // FS-06 §5 rule 3's only stated fallback. A font that leaves the fields at zero is common —
        // they carry real values in all twenty-six bundled faces, so this path is synthetic-only.
        FontMetrics metrics = FontMeasurement.ReadMetrics(
            Synthetic(MetricsFont(xHeight: 0, capHeight: 0)));

        metrics.CapHeight.ShouldBe(FallbackCapHeightEm);
        metrics.XHeight.ShouldBe(FallbackXHeightEm);

        // And the other way: a font that states them is believed, so the fallback cannot be an
        // unconditional default hiding behind a coincidence.
        FontMetrics stated = FontMeasurement.ReadMetrics(
            Synthetic(MetricsFont(xHeight: 500, capHeight: 700)));

        stated.CapHeight.ShouldBe(0.7, "700 / 1000 — the same number as the fallback, from the font");
        stated.XHeight.ShouldBe(0.5, "500 / 1000");

        FontMetrics different = FontMeasurement.ReadMetrics(
            Synthetic(MetricsFont(xHeight: 480, capHeight: 660)));

        different.CapHeight.ShouldBe(0.66);
        different.XHeight.ShouldBe(0.48);
    }

    [Fact]
    public void An_OS2_table_older_than_the_two_height_fields_takes_the_same_fallback()
    {
        // sxHeight and sCapHeight were added in OS/2 version 2. A version 1 table is an ordinary
        // valid font whose 86 bytes simply stop before them, so the fields are absent rather than
        // wrong — and FS-06 §5's "fall back to 0.7/0.5 em if zero" is the clause that answers an
        // absent value. Refusing the font instead would make FS-06 §5 unreadable for a whole class
        // of valid fonts over two values the FS itself supplies a default for.
        byte[] font = SyntheticSfnt.MetricsFont(
            SyntheticUnitsPerEm,
            SyntheticSfnt.Hhea(1, 800, -200, 0),
            SyntheticSfnt.Os2(
                SyntheticSfnt.Os2VersionWithoutHeights,
                windowsAscent: 850,
                windowsDescent: 300,
                strikeoutSize: 60,
                strikeoutPosition: 260),
            SyntheticSfnt.Post(-90, 70));

        FontMetrics metrics = FontMeasurement.ReadMetrics(Synthetic(font));

        metrics.CapHeight.ShouldBe(FallbackCapHeightEm);
        metrics.XHeight.ShouldBe(FallbackXHeightEm);

        // Everything the version 1 table does carry is still read, so the fallback is scoped to the
        // two absent fields and nothing else went missing with them.
        metrics.Ascent.ShouldBe(0.8);
        metrics.StrikePos.ShouldBe(0.26);
        metrics.StrikeThickness.ShouldBe(0.06);
    }

    [Fact]
    public void An_OS2_table_claiming_a_version_it_is_too_short_for_is_refused()
    {
        // The other side of the version rule. A table declaring version 2 or above must be 96 bytes;
        // one that is 86 is malformed rather than old, and reading past its end would return
        // whatever the next table starts with as a cap height. Built by patching the version word of
        // a real version 1 table, so the only thing wrong with the font is the claim.
        byte[] valid = SyntheticSfnt.MetricsFont(
            SyntheticUnitsPerEm,
            SyntheticSfnt.Hhea(1, 800, -200, 0),
            SyntheticSfnt.Os2(
                SyntheticSfnt.Os2VersionWithoutHeights,
                windowsAscent: 850,
                windowsDescent: 300,
                strikeoutSize: 60,
                strikeoutPosition: 260),
            SyntheticSfnt.Post(-90, 70));

        byte[] lying = SyntheticSfnt.PatchUInt16(
            valid,
            SyntheticSfnt.TableOffset(valid, "OS/2"),
            SyntheticSfnt.Os2VersionWithHeights);

        Should.Throw<FormatException>(() => FontMeasurement.ReadMetrics(Synthetic(lying)))
            .Message.ShouldContain("OS/2");
    }

    [Fact]
    public void Underline_and_strike_geometry_are_read_from_their_own_four_fields()
    {
        // Four distinct values, none a multiple of another, so no two can be swapped without the
        // assertion failing. post owns the underline and OS/2 owns the strike; FS-06 §8 consumes
        // all four, and a crossed pair there is a line drawn in the wrong place at every size.
        FontMetrics metrics = FontMeasurement.ReadMetrics(
            Synthetic(MetricsFont(underlinePosition: -111, underlineThickness: 73, strikeoutPosition: 259, strikeoutSize: 47)));

        metrics.UnderlinePos.ShouldBe(-0.111, "post.underlinePosition -111 / upem 1000");
        metrics.UnderlineThickness.ShouldBe(0.073, "post.underlineThickness 73 / upem 1000");
        metrics.StrikePos.ShouldBe(0.259, "OS/2.yStrikeoutPosition 259 / upem 1000");
        metrics.StrikeThickness.ShouldBe(0.047, "OS/2.yStrikeoutSize 47 / upem 1000");
    }

    [Fact]
    public void The_underline_and_strike_fields_are_read_whichever_ascent_rule_applied()
    {
        // FS-06 §5's precedence is about the ascent, descent and line gap only. Rule 3's six values
        // come from post and OS/2 either way, so a reader that folded them into the branch would
        // lose them on every font that takes the fallback.
        FontMetrics viaFallback = FontMeasurement.ReadMetrics(
            Synthetic(MetricsFont(hheaAscender: 0, underlinePosition: -111, strikeoutPosition: 259)));

        viaFallback.Ascent.ShouldBe(0.85, "the fallback was taken");
        viaFallback.UnderlinePos.ShouldBe(-0.111);
        viaFallback.StrikePos.ShouldBe(0.259);
    }

    [Fact]
    public void A_font_missing_a_table_FS06_reads_is_refused_as_a_format_error()
    {
        // hhea, OS/2 and post are three of the tables the OpenType specification requires every font
        // to carry, and FS-06 §5 names all three as sources — so a font without one cannot supply
        // §5's values at all. Refused the way FS-06 §4 refuses a font whose tables cannot be read;
        // FS-06 §1 step 1 is the boundary that turns this into W5007 and skips the file.
        foreach (string missing in TablesFs05Reads)
        {
            byte[] font = SyntheticSfnt.Assemble(
                SyntheticSfnt.TrueTypeVersion,
                [.. MetricsTables().Where(table => table.Tag != missing)]);

            Should.Throw<FormatException>(() => FontMeasurement.ReadMetrics(Synthetic(font)))
                .Message.ShouldContain($"no '{missing}' table", customMessage: $"a font without '{missing}'");
        }
    }

    [Fact]
    public void A_table_too_short_to_hold_a_field_FS06_reads_is_refused()
    {
        // SfntDesignMetrics.Read documents this exception and only the OS/2 half of it is exercised
        // above, by the table that lies about its version. The other two matter more, not less:
        // ReadMetrics is public and its bytes come from --fonts-dir, so every field offset in §5 is
        // an offset into a file this engine did not write. SfntTable.Window is what turns a short
        // table into a refusal instead of a read past its end — the checked half of the boundary,
        // which is untested until something truncates a table.
        //
        // Truncated rather than omitted: a font missing a table entirely takes the different path
        // A_font_missing_a_table_FS06_reads_is_refused_as_a_format_error pins.
        foreach ((string table, int keep, byte[] font) in TruncatedTables())
        {
            FormatException failure = Should.Throw<FormatException>(
                () => FontMeasurement.ReadMetrics(Synthetic(font)),
                customMessage: $"a '{table}' table of {keep} bytes");

            // The message names the table and its length, which is what makes a malformed user font
            // diagnosable from FS-06 §1 step 1's W5007 rather than merely refused.
            failure.Message.ShouldContain($"'{table}' table is {keep} bytes", customMessage: table);
        }
    }

    [Fact]
    public void An_OS2_window_of_zero_is_read_as_no_extent_rather_than_refused()
    {
        // FS-06 §5 rule 2 is "otherwise OS/2.usWinAscent/usWinDescent", with no floor under it, so a
        // font that takes the fallback and states zero for both has no vertical extent at all and
        // this reader says so rather than inventing one — inventing one is the "as Excel does"
        // CONTRIBUTING.md bans. Pinned because the consequence is quiet and lands two modules away:
        // lineHeightPt is 0 at every size, and FS-06 §5's derivation then yields ROW_PADDING_PX
        // alone (DefaultRowHeightTests.Metrics_with_no_vertical_extent_derive_the_padding_alone).
        //
        // Rule 1 is unreachable here by construction — the ascender is zero — so the zeros are the
        // OS/2 window's and not hhea's.
        FontMetrics metrics = FontMeasurement.ReadMetrics(
            Synthetic(
                SyntheticSfnt.MetricsFont(
                    SyntheticUnitsPerEm,
                    SyntheticSfnt.Hhea(1, 0, -200, 400),
                    SyntheticSfnt.Os2(
                        SyntheticSfnt.Os2VersionWithHeights,
                        windowsAscent: 0,
                        windowsDescent: 0,
                        strikeoutSize: 60,
                        strikeoutPosition: 260,
                        xHeight: 470,
                        capHeight: 660),
                    SyntheticSfnt.Post(-90, 70))));

        metrics.Ascent.ShouldBe(0.0);
        metrics.Descent.ShouldBe(0.0);
        metrics.LineGap.ShouldBe(0.0, "rule 2 states no line gap, so hhea's 400 is not carried across");
        metrics.LineHeightPt(11.0).ShouldBe(0.0);

        // Rule 3's six values are unaffected — the extent is gone, the geometry is not.
        metrics.CapHeight.ShouldBe(0.66);
        metrics.UnderlinePos.ShouldBe(-0.09);
    }

    [Fact]
    public void A_font_declaring_a_zero_em_square_is_refused()
    {
        // The one value FS-06 §5's ratios cannot divide by. Shared with FS-06 §4's MDW, which is why
        // the check lives on the directory rather than in either reader.
        byte[] font = SyntheticSfnt.MetricsFont(
            SyntheticUnitsPerEm,
            SyntheticSfnt.Hhea(1, 800, -200, 0),
            DefaultOs2(),
            SyntheticSfnt.Post(-90, 70));

        byte[] zeroed = SyntheticSfnt.PatchUInt16(font, SyntheticSfnt.TableOffset(font, "head") + 18, 0);

        Should.Throw<FormatException>(() => FontMeasurement.ReadMetrics(Synthetic(zeroed)))
            .Message.ShouldContain("head.unitsPerEm = 0");
    }

    [Fact]
    public void A_null_font_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => FontMeasurement.ReadMetrics(null!))
            .ParamName.ShouldBe("font");
    }

    [Fact]
    public void A_resolved_font_carrying_no_bytes_is_refused_as_the_callers_error()
    {
        // Same boundary as FS-06 §4's: ResolvedFont validates none of its members, so an absent or
        // empty FontBytes reaches here, and it is the caller's defect rather than the file's.
        Should.Throw<ArgumentException>(() => FontMeasurement.ReadMetrics(Synthetic([])))
            .ParamName.ShouldBe("font");

        Should.Throw<ArgumentException>(() => FontMeasurement.ReadMetrics(Synthetic(null!)))
            .ParamName.ShouldBe("font");
    }

    [Fact]
    public void The_line_height_is_the_sum_of_the_three_vertical_ratios_times_the_size()
    {
        // FS-06 §5: lineHeightPt(sizePt) = (Ascent + Descent + LineGap) × sizePt. Carlito Regular's
        // sum is (1950 + 550 + 0) / 2048 = 1.220703125 em, which is exact in binary — 2500/2048 is
        // 625/512 — so these are exact equalities rather than tolerances.
        FontMetrics carlito = FontMeasurement.ReadMetrics(Resolved("Carlito-Regular.ttf"));

        (carlito.Ascent + carlito.Descent + carlito.LineGap).ShouldBe(1.220703125);
        carlito.LineHeightPt(11.0).ShouldBe(13.427734375);
        carlito.LineHeightPt(22.0).ShouldBe(26.85546875, "the size is a linear factor");

        // Caladea Regular: (900 + 250 + 0) / 1000 = 1.15 em.
        FontMetrics caladea = FontMeasurement.ReadMetrics(Resolved("Caladea-Regular.ttf"));

        caladea.LineHeightPt(11.0).ShouldBe(12.649999999999999, "1.15 × 11 in IEEE 754 doubles");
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
        // alone lets it through and a NaN line height then propagates into every row height derived
        // from it without anything failing. FS-01 §6.4 (OPEN-32 (b)) already drops a `sz` that is not
        // a positive finite number, so a size reaching here is one the workbook stated.
        FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved("Carlito-Regular.ttf"));

        Should.Throw<ArgumentOutOfRangeException>(() => metrics.LineHeightPt(sizePt))
            .ParamName.ShouldBe("sizePt");
    }

    [Fact]
    public void Reading_the_same_face_twice_gives_the_same_metrics()
    {
        // FS-00 §3 R4: the output is a function of the input bytes. Two calls, and two independently
        // read copies of the same face — BundledFontFace.ReadBytes hands out a fresh array each time
        // — so this also says the reader neither consumes nor caches what it was given.
        foreach (FaceFields face in Vendored)
        {
            FontMetrics once = FontMeasurement.ReadMetrics(Resolved(face.File));

            FontMeasurement.ReadMetrics(Resolved(face.File)).ShouldBe(once, face.File);
        }
    }

    [Fact]
    public void Reading_metrics_does_not_modify_the_bytes_it_was_given()
    {
        // SfntFont holds a window onto the caller's array rather than a copy, so nothing in the
        // reader may write. ResolvedFont.FontBytes is later handed to FS-06 §11's subsetter and
        // embedded in the PDF; a reader that normalised a table in place would corrupt the font that
        // ships, far from here.
        byte[] bytes = Resolved("Caladea-Bold.ttf").FontBytes;
        byte[] before = [.. bytes];

        FontMeasurement.ReadMetrics(Synthetic(bytes)).Ascent.ShouldBe(0.9);

        bytes.ShouldBe(before, "reading metrics rewrote the font it was given.");
    }

    [Fact]
    public void The_metrics_do_not_move_with_the_ambient_culture()
    {
        // A library primitive never gets to choose the culture it runs under, and FS-00 §3 R4 makes
        // the output a function of the input bytes and the options — not of the host. Same technique
        // as MaxDigitWidthTests: the repo builds with InvariantGlobalization, so a hostile clone of
        // the invariant culture stands in for de-DE.
        foreach (FaceFields face in Vendored)
        {
            FontMetrics invariant = FontMeasurement.ReadMetrics(Resolved(face.File));
            FontMetrics hostile = InCommaDecimalCulture(() => FontMeasurement.ReadMetrics(Resolved(face.File)));

            hostile.ShouldBe(invariant, $"'{face.File}' measured differently under a comma-decimal culture.");
        }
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

    /// <summary>
    /// A synthetic face carrying every field FS-06 §5 reads, at an em square of 1000 so the design
    /// units read as per-mille. Each parameter defaults to a value the tests can recognise.
    /// </summary>
    /// <param name="hheaAscender"><c>hhea.ascender</c>.</param>
    /// <param name="hheaDescender"><c>hhea.descender</c>.</param>
    /// <param name="hheaLineGap"><c>hhea.lineGap</c>.</param>
    /// <param name="xHeight"><c>OS/2.sxHeight</c>.</param>
    /// <param name="capHeight"><c>OS/2.sCapHeight</c>.</param>
    /// <param name="underlinePosition"><c>post.underlinePosition</c>.</param>
    /// <param name="underlineThickness"><c>post.underlineThickness</c>.</param>
    /// <param name="strikeoutPosition"><c>OS/2.yStrikeoutPosition</c>.</param>
    /// <param name="strikeoutSize"><c>OS/2.yStrikeoutSize</c>.</param>
    /// <returns>The font file.</returns>
    private static byte[] MetricsFont(
        int hheaAscender = 800,
        int hheaDescender = -200,
        int hheaLineGap = 0,
        int xHeight = 470,
        int capHeight = 660,
        int underlinePosition = -90,
        int underlineThickness = 70,
        int strikeoutPosition = 260,
        int strikeoutSize = 60) =>
        SyntheticSfnt.MetricsFont(
            SyntheticUnitsPerEm,
            SyntheticSfnt.Hhea(1, hheaAscender, hheaDescender, hheaLineGap),
            SyntheticSfnt.Os2(
                SyntheticSfnt.Os2VersionWithHeights,
                windowsAscent: 850,
                windowsDescent: 300,
                strikeoutSize: strikeoutSize,
                strikeoutPosition: strikeoutPosition,
                xHeight: xHeight,
                capHeight: capHeight),
            SyntheticSfnt.Post(underlinePosition, underlineThickness));

    /// <summary>The <c>OS/2</c> table the default synthetic face carries.</summary>
    /// <returns>The table bytes.</returns>
    private static byte[] DefaultOs2() =>
        SyntheticSfnt.Os2(
            SyntheticSfnt.Os2VersionWithHeights,
            windowsAscent: 850,
            windowsDescent: 300,
            strikeoutSize: 60,
            strikeoutPosition: 260,
            xHeight: 470,
            capHeight: 660);

    /// <summary>
    /// The default synthetic face with one of its tables cut short of a field FS-06 §5 reads:
    /// <c>hhea</c> before <c>ascender</c> at offset 4, <c>OS/2</c> before <c>usWinAscent</c> at
    /// offset 74, and <c>post</c> before <c>underlinePosition</c> at offset 8. Each length is one
    /// byte-range short of the first §5 field in that table, so the refusal is the reader's bound
    /// check and not an incidental effect of a shorter file.
    /// </summary>
    /// <returns>The table's tag, the length it was cut to, and the font file.</returns>
    private static IEnumerable<(string Table, int Keep, byte[] Font)> TruncatedTables()
    {
        yield return ("hhea", 4, SyntheticSfnt.MetricsFont(
            SyntheticUnitsPerEm,
            SyntheticSfnt.Hhea(1, 800, -200, 0)[..4],
            DefaultOs2(),
            SyntheticSfnt.Post(-90, 70)));

        yield return ("OS/2", 74, SyntheticSfnt.MetricsFont(
            SyntheticUnitsPerEm,
            SyntheticSfnt.Hhea(1, 800, -200, 0),
            DefaultOs2()[..74],
            SyntheticSfnt.Post(-90, 70)));

        yield return ("post", 8, SyntheticSfnt.MetricsFont(
            SyntheticUnitsPerEm,
            SyntheticSfnt.Hhea(1, 800, -200, 0),
            DefaultOs2(),
            SyntheticSfnt.Post(-90, 70)[..8]));
    }

    /// <summary>The six tables of the default synthetic face, so one can be dropped.</summary>
    /// <returns>Tag and bytes, in the directory order the format asks for.</returns>
    private static (string Tag, byte[] Bytes)[] MetricsTables() =>
    [
        ("OS/2", DefaultOs2()),
        ("head", SyntheticSfnt.Head(SyntheticUnitsPerEm)),
        ("hhea", SyntheticSfnt.Hhea(1, 800, -200, 0)),
        ("hmtx", SyntheticSfnt.Hmtx(500)),
        ("maxp", SyntheticSfnt.Maxp(1)),
        ("post", SyntheticSfnt.Post(-90, 70)),
    ];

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
