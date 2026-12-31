namespace Rendlio.Text.Tests;

/// <summary>
/// The numbers FS-06 §6's and §7's assertions are held to, read out of the vendored
/// <c>Carlito-Regular.ttf</c>'s own binary tables.
/// </summary>
/// <remarks>
/// <para>
/// <b>Ground truth, not a capture.</b> Every value below was read from the font file with a
/// throwaway table reader — <c>cmap</c> for the glyph ids, <c>hmtx</c> for the advances,
/// <c>GSUB</c>'s <c>liga</c> lookup for the ligature and <c>GPOS</c>'s <c>kern</c> lookup for the
/// pair adjustment — and not from anything this repository shapes. That is the whole point: an
/// oracle taken from the code under test proves only that the code agrees with itself.
/// <c>spec/fixtures/TXT/shape-kern-liga/README.md</c> and
/// <c>spec/fixtures/TXT/vertalign-super-sub/README.md</c> record where each number came from, down
/// to the lookup index.
/// </para>
/// <para>
/// They are pinned to <c>Assets/manifest.json</c>'s Carlito 1.104, whose digest
/// <c>BundledAssetsTests</c> holds to the committed bytes. A re-vendoring that changed the font
/// would move these, and that is a change a human has to make deliberately.
/// </para>
/// </remarks>
internal static class CarlitoTables
{
    /// <summary>The face itself, for a test that asks it what no cell's text does (FS-06 §6.5).</summary>
    /// <returns>The opened face, which the caller closes.</returns>
    internal static ShapingFont Open() => ShapingFont.Open(BundledFonts.Faces
        .Single(static face => face is { Family: ShapedRuns.BundledFamily, Bold: false, Italic: false }).ReadBytes());

    /// <summary><c>head.unitsPerEm</c>.</summary>
    internal const int UnitsPerEm = 2048;

    /// <summary><c>cmap</c>: U+0041 LATIN CAPITAL LETTER A.</summary>
    internal const ushort CapitalA = 3;

    /// <summary><c>cmap</c>: U+0056 LATIN CAPITAL LETTER V.</summary>
    internal const ushort CapitalV = 40;

    /// <summary><c>cmap</c>: U+0020 SPACE.</summary>
    internal const ushort Space = 2;

    /// <summary><c>cmap</c>: U+0066 LATIN SMALL LETTER F.</summary>
    internal const ushort SmallF = 61;

    /// <summary><c>cmap</c>: U+0069 LATIN SMALL LETTER I.</summary>
    internal const ushort SmallI = 98;

    /// <summary><c>cmap</c>: U+0078 LATIN SMALL LETTER X — the base of FS-06 §7's x².</summary>
    internal const ushort SmallX = 138;

    /// <summary>
    /// <c>cmap</c>: U+0032 DIGIT TWO — the character FS-06 §7's fixture raises and lowers.
    /// </summary>
    /// <remarks>
    /// FS-06 §6.5's feature set carries no <c>sups</c> or <c>subs</c>, and §7 states a scale and a
    /// shift rather than a substitution, so a superscript <c>2</c> draws <b>this</b> glyph at
    /// two-thirds size — not U+00B2 and not a <c>sups</c> variant of it.
    /// </remarks>
    internal const ushort DigitTwo = 401;

    /// <summary><c>cmap</c>: U+0048 LATIN CAPITAL LETTER H — the base of FS-06 §7's H₂O.</summary>
    internal const ushort CapitalH = 15;

    /// <summary><c>cmap</c>: U+004F LATIN CAPITAL LETTER O.</summary>
    internal const ushort CapitalO = 27;

    /// <summary>
    /// <c>GSUB</c> lookup 37 (type 4, LigatureSubst) under <c>latn/dflt</c>: <c>f</c> + <c>i</c>
    /// substituted by one glyph. The <c>liga</c> feature FS-06 §6.5 switches on is what reaches it.
    /// </summary>
    internal const ushort FiLigature = 67;

    /// <summary><c>.notdef</c> — the placeholder FS-06 §6.7 counts.</summary>
    internal const ushort Notdef = 0;

    /// <summary><c>cmap</c>: U+00E9 LATIN SMALL LETTER E WITH ACUTE.</summary>
    /// <remarks>
    /// Also what <c>e</c> + U+0301 shapes to — the face composes the pair into this one glyph, which
    /// is the case FS-06 §6.4 uses to explain why its coverage test is over shaped clusters rather
    /// than characters, and the case FS-06 OPEN-14's tiebreak exists for.
    /// </remarks>
    internal const ushort SmallEAcute = 2007;

    /// <summary>The code point <see cref="SmallEAcute"/> is mapped from — its only one.</summary>
    internal const int SmallEAcuteCodePoint = 0x00E9;

    /// <summary>
    /// The code point <see cref="FiLigature"/> is mapped from: U+FB01 LATIN SMALL LIGATURE FI, its
    /// only one.
    /// </summary>
    /// <remarks>
    /// Worth naming because it is what makes FS-06 §11.4 and §11.6 complementary rather than
    /// redundant: the retained <c>cmap</c> lets the glyph extract as U+FB01, and the §11.6
    /// <c>gid → unicode</c> map is what makes it extract as <c>f</c> + <c>i</c>.
    /// </remarks>
    internal const int FiLigatureCodePoint = 0xFB01;

    /// <summary><c>maxp.numGlyphs</c> — the count FS-06 §11.3's kept ids are indices into.</summary>
    internal const int GlyphCount = 2783;

    /// <summary>
    /// The glyphs <see cref="FiLigature"/> is a composite of, read out of its <c>glyf</c> record's
    /// component list.
    /// </summary>
    /// <remarks>
    /// No <c>cmap</c> maps any of the three and no shaped run ever names one, so they are exactly
    /// the glyphs a subset that skipped FS-06 §11.3's composite closure would empty — leaving the
    /// ligature's id and record in place and painting nothing.
    /// </remarks>
    internal static IReadOnlyList<ushort> FiLigatureComponents { get; } = [75, 193, 2781];

    /// <summary>
    /// The bytes of hinting program six of the glyphs FS-06 §11's fixture retains carry in the
    /// vendored file: gid 0, the <c>fi</c> ligature, the accented letter, and the three components
    /// the ligature's closure adds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read out of the face's own <c>glyf</c> records, in the stance this whole class takes. Every
    /// one of them is non-zero, which is what makes FS-06 §11.2's instruction rule falsifiable on
    /// this face rather than vacuously satisfied — and together they are roughly half the bytes of
    /// the outlines the fixture's subset keeps. The space (gid 2) is absent rather than zero: its
    /// <c>glyf</c> entry is empty in the source, so it has no record to carry a program in.
    /// </para>
    /// <para>
    /// Six of the eight programs the closure keeps, not all eight: the accented letter is itself
    /// composite, and the two components <em>its</em> closure adds — gid 59 at 72 bytes and gid 172
    /// at 24 — are not named here, so this dictionary sums to 383 where the closure's nine records
    /// carry 479. Nothing above depends on the total; what the omission costs is that those two are
    /// the only retained programs no case asserts are dropped, on the path the ligature's own three
    /// components already pin.
    /// </para>
    /// </remarks>
    internal static IReadOnlyDictionary<ushort, int> HintingProgramBytes { get; } =
        new Dictionary<ushort, int>
        {
            [Notdef] = 136,
            [75] = 56,      // the fi ligature's first component
            [FiLigature] = 72,
            [193] = 18,     // its second
            [SmallEAcute] = 94,
            [2781] = 7,     // its third
        };

    /// <summary><c>hmtx</c> advance of <see cref="SmallEAcute"/>.</summary>
    internal const int AdvanceSmallEAcute = 1019;

    /// <summary><c>hmtx</c> advance of <see cref="CapitalA"/>, before kerning.</summary>
    internal const int AdvanceA = 1185;

    /// <summary><c>hmtx</c> advance of <see cref="CapitalV"/>.</summary>
    internal const int AdvanceV = 1162;

    /// <summary><c>hmtx</c> advance of <see cref="Space"/>.</summary>
    internal const int AdvanceSpace = 463;

    /// <summary><c>hmtx</c> advance of <see cref="SmallF"/>.</summary>
    internal const int AdvanceF = 625;

    /// <summary><c>hmtx</c> advance of <see cref="SmallI"/>.</summary>
    internal const int AdvanceI = 470;

    /// <summary><c>hmtx</c> advance of <see cref="FiLigature"/>.</summary>
    internal const int AdvanceFiLigature = 1084;

    /// <summary><c>hmtx</c> advance of <see cref="SmallX"/>.</summary>
    internal const int AdvanceX = 887;

    /// <summary><c>hmtx</c> advance of <see cref="DigitTwo"/>.</summary>
    /// <remarks>
    /// The same number as <see cref="AdvanceNotdef"/>, which is coincidence and not an alias — the
    /// two are different glyphs and the assertions that use this one check the gid as well, because
    /// the advance alone could not tell a raised <c>2</c> from a raised placeholder.
    /// </remarks>
    internal const int AdvanceTwo = 1038;

    /// <summary><c>hmtx</c> advance of <see cref="CapitalH"/>.</summary>
    internal const int AdvanceH = 1276;

    /// <summary><c>hmtx</c> advance of <see cref="CapitalO"/>.</summary>
    internal const int AdvanceO = 1356;

    /// <summary><c>hmtx</c> advance of <see cref="Notdef"/>.</summary>
    internal const int AdvanceNotdef = 1038;

    /// <summary>
    /// <c>GPOS</c> lookup 1 (type 9 Extension → type 2 PairPos, format 2, <c>valueFormat1</c>
    /// <c>0x0004</c> = XAdvance) under <c>latn/dflt</c>: <see cref="CapitalA"/> in class 101
    /// followed by <see cref="CapitalV"/> in class 24. The <c>kern</c> feature FS-06 §6.5 switches
    /// on is what reaches it.
    /// </summary>
    internal const int KernAV = -89;

    /// <summary>
    /// <c>post.underlinePosition</c> — negative below the baseline, which is where an underline goes.
    /// FS-06 §8 takes its magnitude: <c>pos = |UnderlinePos| × sizePt</c>.
    /// </summary>
    /// <remarks>
    /// Read out of the vendored file's own <c>post</c> table (version 3.0, so the two fields sit at
    /// offsets 8 and 10), in the stance this whole class takes. <c>FontMetricsTests.Vendored</c>
    /// records the same four numbers for all twenty-six bundled faces and holds
    /// <c>FontMeasurement.ReadMetrics</c> to them; these four are here because FS-06 §8's fixture
    /// needs Carlito Regular's in an expression rather than in a theory row.
    /// </remarks>
    internal const int UnderlinePosition = -103;

    /// <summary><c>post.underlineThickness</c> — FS-06 §8's <c>t</c> before the 0.5 pt floor.</summary>
    /// <remarks>
    /// 194 over an em of 2048 is 0.0947265625 em, so the floor engages below
    /// <c>0.5 × 2048 / 194</c> = 5.278… pt. That threshold is what
    /// <c>TextFixtures.UnderlineFlooredSizePt</c> sits under.
    /// </remarks>
    internal const int UnderlineThickness = 194;

    /// <summary>
    /// <c>OS/2.yStrikeoutPosition</c> — above the baseline, which FS-06 §8 subtracts in a y-down
    /// system: <c>y = yB − StrikePos × sizePt</c>.
    /// </summary>
    /// <remarks>
    /// Exactly a quarter of the em (512 / 2048), which is worth naming: it makes the strike offset an
    /// exact binary64 quarter of the size at every size the fixture uses, so half of that half of the
    /// golden can be read without arithmetic.
    /// </remarks>
    internal const int StrikeoutPosition = 512;

    /// <summary>
    /// <c>OS/2.yStrikeoutSize</c> — the strikethrough's height, which FS-06 §8 states with no floor
    /// beside it.
    /// </summary>
    internal const int StrikeoutSize = 134;

    /// <summary>
    /// FS-06 §6.6's conversion, written in the FS's own order:
    /// <c>advPt = hb_advance / upem × sizePt</c>.
    /// </summary>
    /// <param name="designUnits">The advance or offset in the font's design units.</param>
    /// <param name="sizePt">The em size in points.</param>
    /// <returns>The value in points.</returns>
    internal static double Pt(int designUnits, double sizePt = ShapedRuns.SizePt) =>
        designUnits / (double)UnitsPerEm * sizePt;
}
