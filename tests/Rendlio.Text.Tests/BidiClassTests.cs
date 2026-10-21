using System.Globalization;

namespace Rendlio.Text.Tests;

/// <summary>
/// <see cref="BidiClass"/> — the committed Bidi_Class table FS-06 §6.3 asks its question of.
/// </summary>
/// <remarks>
/// <para>
/// The table is data, so it is checked the two ways data can be: a <b>census</b> over the whole code
/// space against the totals the derivation produced, and <b>spot values</b> taken from the Unicode
/// Character Database by hand. The census is what catches a mistyped digit — every edit to a bound
/// moves at least one of the four numbers — and the spot values are what make the census mean
/// something, because a table of the right size in the wrong place would still pass it.
/// </para>
/// <para>
/// Every spot value below is named with its Unicode character name and its Bidi_Class as
/// <c>DerivedBidiClass-15.1.0.txt</c> states it. None of them was read out of
/// <see cref="BidiClass"/>: an oracle taken from the code under test would prove only that the code
/// agrees with itself — the rule <c>CarlitoTables</c> exists for, pointed at Unicode instead of at
/// a font.
/// </para>
/// </remarks>
public sealed class BidiClassTests
{
    /// <summary>How many code points the derivation found with Bidi_Class <c>R</c>.</summary>
    private const int RightToLeftCodePoints = 3647;

    /// <summary>In how many maximal runs.</summary>
    private const int RightToLeftRuns = 40;

    /// <summary>How many code points the derivation found with Bidi_Class <c>AL</c>.</summary>
    private const int ArabicLetterCodePoints = 1769;

    /// <summary>In how many maximal runs.</summary>
    private const int ArabicLetterRuns = 29;

    /// <summary>One past the last code point, so the census can close its final run.</summary>
    private const int PastLastCodePoint = 0x110000;

    [Theory]

    // Hebrew, the block §6.3's rule is most often met in.
    [InlineData(0x05D0)] // HEBREW LETTER ALEF
    [InlineData(0x05EA)] // HEBREW LETTER TAV

    // Not a letter, and that is the point: a General_Category guess would call this punctuation and
    // miss it. Bidi_Class is its own property.
    [InlineData(0x05BE)] // HEBREW PUNCTUATION MAQAF (Pd)
    [InlineData(0x05C6)] // HEBREW PUNCTUATION NUN HAFUKHA (Po)

    // Unassigned inside the Hebrew block. Bidi_Class is a total function and the file's @missing
    // line gives this range R, so a cell holding one is right-to-left text by the property's own
    // definition — which is also the only honest answer, since Unicode has reserved it for a
    // right-to-left script.
    [InlineData(0x05EB)]
    [InlineData(0x05FF)]

    // A formatting character with no glyph at all, and still Bidi_Class R.
    [InlineData(0x200F)] // RIGHT-TO-LEFT MARK

    // The other R scripts of the BMP.
    [InlineData(0x07CA)] // NKO LETTER A
    [InlineData(0x0800)] // SAMARITAN LETTER ALAF
    [InlineData(0x0840)] // MANDAIC LETTER HALQA

    // Presentation forms.
    [InlineData(0xFB1D)] // HEBREW LETTER YOD WITH HIRIQ
    [InlineData(0xFB4F)] // HEBREW LIGATURE ALEF LAMED

    // Above the BMP — two UTF-16 code units, one character, and the case a code-unit walk misses.
    [InlineData(0x10800)] // CYPRIOT SYLLABLE A
    [InlineData(0x10900)] // PHOENICIAN LETTER ALF
    [InlineData(0x1E900)] // ADLAM CAPITAL LETTER ALIF
    public void Bidi_Class_R_is_R(int scalar)
    {
        BidiClass.IsRightToLeft(scalar).ShouldBeTrue();
        BidiClass.IsArabicLetter(scalar).ShouldBeFalse();
        BidiClass.IsStrongRightToLeft(scalar).ShouldBeTrue();
    }

    [Theory]

    // Arabic.
    [InlineData(0x0628)] // ARABIC LETTER BEH
    [InlineData(0x0627)] // ARABIC LETTER ALEF
    [InlineData(0x0640)] // ARABIC TATWEEL (Lm, and still AL)

    // A default-ignorable formatting character that is nonetheless Bidi_Class AL.
    [InlineData(0x061C)] // ARABIC LETTER MARK

    // The other AL scripts.
    [InlineData(0x0710)] // SYRIAC LETTER ALAPH
    [InlineData(0x07B1)] // THAANA LETTER NAA

    // Supplements and presentation forms.
    [InlineData(0x0860)] // SYRIAC LETTER MALAYALAM NGA
    [InlineData(0xFB50)] // ARABIC LETTER ALEF WASLA ISOLATED FORM
    [InlineData(0xFE70)] // ARABIC FATHATAN ISOLATED FORM

    // Above the BMP.
    [InlineData(0x1EE00)] // ARABIC MATHEMATICAL ALEF
    [InlineData(0x1EEBB)] // ARABIC MATHEMATICAL DOUBLE-STRUCK GHAIN

    // Unassigned inside the Arabic Mathematical Alphabetic Symbols block, between two assigned
    // letters: AL by the @missing default, which is why the derived table is one range here and
    // not thirty-odd.
    [InlineData(0x1EE04)]
    public void Bidi_Class_AL_is_AL(int scalar)
    {
        BidiClass.IsArabicLetter(scalar).ShouldBeTrue();
        BidiClass.IsRightToLeft(scalar).ShouldBeFalse();
        BidiClass.IsStrongRightToLeft(scalar).ShouldBeTrue();
    }

    [Theory]

    // Ordinary left-to-right text.
    [InlineData(0x0041)] // LATIN CAPITAL LETTER A — L
    [InlineData(0x0301)] // COMBINING ACUTE ACCENT — NSM
    [InlineData(0x4E2D)] // CJK UNIFIED IDEOGRAPH-4E2D — L

    // Inside the Hebrew block and NOT R: the vowel points are NSM. A rule that took the block as
    // the answer would flag a cell of bare Hebrew points as right-to-left text.
    [InlineData(0x05B0)] // HEBREW POINT SHEVA — NSM
    [InlineData(0x05BF)] // HEBREW POINT RAFE — NSM

    // Inside the Arabic block and NOT AL. These are the ones a General_Category approximation gets
    // wrong in the other direction: Nd digits that are AN, and the number-prefix signs.
    [InlineData(0x0600)] // ARABIC NUMBER SIGN — AN
    [InlineData(0x0660)] // ARABIC-INDIC DIGIT ZERO — AN
    [InlineData(0x064B)] // ARABIC FATHATAN — NSM
    [InlineData(0x060C)] // ARABIC COMMA — CS

    // The other direction of the same trap, above the BMP: the two Arabic mathematical OPERATORS
    // sit inside a block whose @missing default is AL, and the file lists them as ON. A derivation
    // that applied the defaults without letting the listing override them would call these
    // right-to-left text.
    [InlineData(0x1EEF0)] // ARABIC MATHEMATICAL OPERATOR MEEM WITH HAH WITH TATWEEL — ON
    [InlineData(0x1EEF1)] // ARABIC MATHEMATICAL OPERATOR HAH WITH DAL — ON

    // Right-to-left *controls* are not strong characters: RLE/RLO/RLI carry their own Bidi_Class
    // values, which UAX#9 treats as explicit formatting rather than as text with a direction.
    [InlineData(0x202B)] // RIGHT-TO-LEFT EMBEDDING — RLE
    [InlineData(0x202E)] // RIGHT-TO-LEFT OVERRIDE — RLO
    [InlineData(0x2067)] // RIGHT-TO-LEFT ISOLATE — RLI

    // Noncharacters and unassigned code points outside every right-to-left block.
    [InlineData(0xFDD0)] // <noncharacter-FDD0> — BN
    [InlineData(0x10FFFF)] // <noncharacter-10FFFF> — BN
    public void Everything_else_is_neither(int scalar)
    {
        BidiClass.IsRightToLeft(scalar).ShouldBeFalse();
        BidiClass.IsArabicLetter(scalar).ShouldBeFalse();
        BidiClass.IsStrongRightToLeft(scalar).ShouldBeFalse();
    }

    [Fact]
    public void An_AL_range_and_an_R_range_abut_at_the_Thaana_NKo_boundary()
    {
        // U+07BF THAANA (unassigned, AL by the @missing default) is immediately followed by U+07C0
        // NKO DIGIT ZERO, which is R. This is why BidiClass keeps two tables rather than one merged
        // one: a single "strong right-to-left" table would coalesce these into a range that traces
        // to neither of the UCD's two listings.
        BidiClass.IsArabicLetter(0x07BF).ShouldBeTrue();
        BidiClass.IsRightToLeft(0x07BF).ShouldBeFalse();

        BidiClass.IsRightToLeft(0x07C0).ShouldBeTrue();
        BidiClass.IsArabicLetter(0x07C0).ShouldBeFalse();
    }

    [Fact]
    public void The_two_classes_never_overlap_and_total_what_the_derivation_found()
    {
        // The census: every code point, both predicates, counted as code points and as maximal
        // runs. All four numbers came out of the derivation from DerivedBidiClass-15.1.0.txt, so
        // any edit to a bound in the table moves one of them.
        int rightToLeft = 0;
        int arabicLetter = 0;
        int rightToLeftRuns = 0;
        int arabicLetterRuns = 0;
        bool inRightToLeft = false;
        bool inArabicLetter = false;

        // Collected rather than asserted inside the loop: a million-and-a-bit iterations is no
        // place to build an assertion message that is almost never read, and naming every offender
        // is a better failure than naming the first.
        List<string> inBoth = [];
        List<string> disagreed = [];

        for (int scalar = 0; scalar < PastLastCodePoint; scalar++)
        {
            bool isRightToLeft = BidiClass.IsRightToLeft(scalar);
            bool isArabicLetter = BidiClass.IsArabicLetter(scalar);

            // A code point has ONE Bidi_Class, so the two tables are disjoint by construction.
            if (isRightToLeft && isArabicLetter)
            {
                inBoth.Add(Name(scalar));
            }

            // And the union is exactly what §6.3 asks about.
            if (BidiClass.IsStrongRightToLeft(scalar) != (isRightToLeft || isArabicLetter))
            {
                disagreed.Add(Name(scalar));
            }

            if (isRightToLeft)
            {
                rightToLeft++;
            }

            if (isArabicLetter)
            {
                arabicLetter++;
            }

            if (isRightToLeft && !inRightToLeft)
            {
                rightToLeftRuns++;
            }

            if (isArabicLetter && !inArabicLetter)
            {
                arabicLetterRuns++;
            }

            inRightToLeft = isRightToLeft;
            inArabicLetter = isArabicLetter;
        }

        inBoth.ShouldBeEmpty();
        disagreed.ShouldBeEmpty();
        rightToLeft.ShouldBe(RightToLeftCodePoints);
        arabicLetter.ShouldBe(ArabicLetterCodePoints);
        rightToLeftRuns.ShouldBe(RightToLeftRuns);
        arabicLetterRuns.ShouldBe(ArabicLetterRuns);
    }

    /// <summary>One code point, spelled the way the UCD spells it.</summary>
    /// <param name="scalar">The code point.</param>
    /// <returns>Its <c>U+XXXX</c> name.</returns>
    private static string Name(int scalar) =>
        string.Create(CultureInfo.InvariantCulture, $"U+{scalar:X4}");

    [Fact]
    public void Nothing_below_the_fast_path_floor_is_strong()
    {
        // ContainsStrongRightToLeft skips a UTF-16 code unit below this without decoding it, so the
        // floor is load-bearing: one strong code point underneath it would be invisible to the
        // detector while still being in the table. Walked rather than reasoned about, because the
        // reasoning is exactly what a later Unicode version could invalidate.
        List<string> strong = [];
        for (int scalar = 0; scalar < BidiClass.LowestStrongCodePoint; scalar++)
        {
            if (BidiClass.IsStrongRightToLeft(scalar))
            {
                strong.Add(Name(scalar));
            }
        }

        strong.ShouldBeEmpty();

        BidiClass.IsStrongRightToLeft(BidiClass.LowestStrongCodePoint).ShouldBeTrue();
    }

    [Fact]
    public void The_provenance_constants_name_one_file_and_one_version()
    {
        // The three are a set: the URL contains the version, and the digest pins the bytes that URL
        // served. A version bumped in one of them alone is a table nobody can re-derive.
        BidiClass.SourceUrl.ShouldContain(BidiClass.UnicodeVersion);
        BidiClass.SourceUrl.ShouldEndWith("/ucd/extracted/DerivedBidiClass.txt");
        BidiClass.SourceSha256.Length.ShouldBe(64);
        BidiClass.SourceSha256.ShouldBe(BidiClass.SourceSha256.ToLowerInvariant());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Control")]
    [InlineData("AV fi")]

    // Above the floor and still not strong — so the fast path is a filter and not the answer.
    [InlineData("中文")]
    [InlineData("́")]

    // Arabic-Indic digits are AN. A cell of them is not a cell of right-to-left text.
    [InlineData("\u0660\u0661\u0662")]
    public void Text_with_no_strong_right_to_left_character_is_not_detected(string text) =>
        BidiClass.ContainsStrongRightToLeft(text).ShouldBeFalse();

    [Theory]
    [InlineData(TextFixtures.HebrewText)]
    [InlineData(TextFixtures.ArabicText)]
    [InlineData(TextFixtures.MixedText)]

    // One character, at either end of the run.
    [InlineData("\u05D0Latin")]
    [InlineData("Latin\u05D0")]

    // The mark alone: no glyph, no width, and still right-to-left text by the property.
    [InlineData("\u200F")]
    public void Text_with_one_is(string text) =>
        BidiClass.ContainsStrongRightToLeft(text).ShouldBeTrue();

    [Fact]
    public void A_character_above_the_BMP_is_read_as_one_character()
    {
        // U+10800 CYPRIOT SYLLABLE A is D802 DC00 in UTF-16, and neither half is in either table —
        // so a detector that walked code units would answer "no right-to-left text" for a cell
        // written entirely in it. This is the assertion that makes the decode load-bearing.
        const string Cypriot = "\U00010800";

        Cypriot.Length.ShouldBe(2);
        BidiClass.IsStrongRightToLeft(Cypriot[0]).ShouldBeFalse();
        BidiClass.IsStrongRightToLeft(Cypriot[1]).ShouldBeFalse();

        BidiClass.ContainsStrongRightToLeft(Cypriot).ShouldBeTrue();
        BidiClass.ContainsStrongRightToLeft("A" + Cypriot + "B").ShouldBeTrue();
        BidiClass.ContainsStrongRightToLeft("A" + "\U0001EE00" + "B").ShouldBeTrue();
    }

    [Fact]
    public void Malformed_UTF16_is_read_rather_than_refused()
    {
        // A workbook can carry an unpaired surrogate, and the shaper keeps shaping when it does
        // (ScriptItemizer's own contract). Rune.DecodeFromUtf16 answers U+FFFD with a status
        // instead of throwing, and U+FFFD is Bidi_Class ON — so a lone surrogate is not
        // right-to-left text, and a strong character beside one is still found.
        BidiClass.ContainsStrongRightToLeft("\uD802").ShouldBeFalse();
        BidiClass.ContainsStrongRightToLeft("\uDC00").ShouldBeFalse();
        BidiClass.ContainsStrongRightToLeft("\uD802\uD802").ShouldBeFalse();
        BidiClass.ContainsStrongRightToLeft("\uD802\u05D0").ShouldBeTrue();
        BidiClass.ContainsStrongRightToLeft("\u05D0\uDC00").ShouldBeTrue();
    }
}
