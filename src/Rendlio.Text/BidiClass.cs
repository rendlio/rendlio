using System.Buffers;
using System.Text;

namespace Rendlio.Text;

/// <summary>
/// The Unicode <c>Bidi_Class</c> property, restricted to the two values FS-06 §6.3 names: <c>R</c>
/// (Right_To_Left) and <c>AL</c> (Arabic_Letter).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the table is here rather than fetched from a framework.</b> §6.3's M1 rule turns on
/// "any character in the cell has Bidi_Class R or AL", and no API this engine may call answers that
/// question:
/// </para>
/// <list type="bullet">
/// <item>
/// <b>.NET exposes no Bidi_Class at all.</b> <c>CharUnicodeInfo</c> answers General_Category, which
/// is a different property and not an approximation of this one: a Hebrew letter and a Han
/// ideograph are both <c>Lo</c>, and U+0660 ARABIC-INDIC DIGIT ZERO is <c>Nd</c> with bidi class AN
/// rather than AL. Substituting one for the other would over-flag CJK and under-flag the RTL
/// punctuation and marks that carry R without being letters — and §6.3 is a detection rule, where a
/// miss is the failure that matters.
/// </item>
/// <item>
/// <b>ICU is host state.</b> Every <c>System.Globalization</c> route to Unicode data is backed by
/// the machine's ICU build, which differs between a developer's box and the CI runner
/// (docs/DEVELOPMENT.md §6 row 3), and FS-00 §3 R4 rules out an answer that can depend on the
/// machine.
/// </item>
/// <item>
/// <b>HarfBuzz does not have it.</b> <see cref="HarfBuzzSharp.UnicodeFunctions"/> — which
/// <see cref="ScriptItemizer"/> takes the Script property from — exposes combining class, general
/// category, mirroring and script, and nothing else; HarfBuzz does not implement bidi and expects
/// its caller to have run a bidi algorithm already. Checked against the pinned HarfBuzzSharp
/// 8.3.1.1 assembly rather than assumed.
/// </item>
/// </list>
/// <para>
/// <b>Provenance.</b> The ranges below were derived from the Unicode Character Database's own
/// <c>extracted/DerivedBidiClass.txt</c> for Unicode <see cref="UnicodeVersion"/>
/// (<see cref="SourceUrl"/>, SHA-256 <see cref="SourceSha256"/>). That version is not arbitrary: it
/// is the Unicode version HarfBuzz 8.3.1's own tables carry (<c>src/hb-ucd-table.hh</c>, "on file
/// with this description: Unicode 15.1.0"), so §6.2's script itemization and §6.3's detection are
/// answering about the same Unicode rather than about two.
/// </para>
/// <para>
/// <b>Extraction.</b> UAX#44 makes Bidi_Class a total function over U+0000..U+10FFFF, so the file's
/// explicit listing is laid over the file's own <c>@missing</c> defaults, in file order: start every
/// code point at <c>L</c>, apply each <c>@missing</c> range, then apply every listed line. That
/// two-pass reading is what the file's header asks for and is why the table is smaller than the
/// listing — an unassigned code point inside a right-to-left block <em>has</em> Bidi_Class R or AL
/// (the header's "unassigned code points in blocks reserved for right-to-left scripts are given
/// either values R or AL"), so it merges with the assigned ranges around it. Including those is the
/// literal property and also the honest behaviour: a cell holding a code point Unicode has reserved
/// for Hebrew is a cell this release will draw left to right, and saying so costs nothing.
/// The noncharacters and default-ignorables that default to <c>BN</c> need no special case, because
/// the file lists them explicitly and pass two therefore overrides pass one for them.
/// </para>
/// <para>
/// The result is 40 R ranges over 3,647 code points and 29 AL ranges over 1,769.
/// <c>BidiClassTests</c> censuses both totals, and both range counts, over the whole code space —
/// so a mistyped digit moves a number the suite reads rather than silently widening or narrowing
/// the rule. Regenerating is a deliberate maintenance step, reviewed as a data diff, the way
/// <c>tools/gen-cultures</c>' snapshot is: fetch the file above, check the digest, re-derive, and
/// move <see cref="UnicodeVersion"/>, <see cref="SourceUrl"/> and <see cref="SourceSha256"/> in the
/// same commit as the ranges.
/// </para>
/// <para>
/// <b>Determinism.</b> The table is committed bytes and the lookup is a binary search over them, so
/// the answer is a function of this file alone — no network, no clock, no host data (FS-00 §3 R4,
/// RENDLIO001/002).
/// </para>
/// </remarks>
internal static class BidiClass
{
    /// <summary>The Unicode version the ranges were derived from.</summary>
    internal const string UnicodeVersion = "15.1.0";

    /// <summary>The file they were derived from.</summary>
    internal const string SourceUrl =
        "https://www.unicode.org/Public/15.1.0/ucd/extracted/DerivedBidiClass.txt";

    /// <summary>SHA-256 of that file, so a re-derivation can prove it read the same bytes.</summary>
    internal const string SourceSha256 =
        "b57884c59a3a5348d86faed39965bbddb4e4493d3c16c1ec378ec26bfb5821be";

    /// <summary>
    /// The lowest code point of either table — U+0590, the first code point of the Hebrew block.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It doubles as a UTF-16 <em>code unit</em> floor, which is what makes
    /// <see cref="ContainsStrongRightToLeft"/> free for text that has no strong right-to-left
    /// character in it: a strong code point in the BMP is its own code unit and is at least this
    /// value, and one above the BMP is written as a surrogate pair whose halves are both at least
    /// U+D800. So a code unit below this cannot be part of the encoding of any strong code point,
    /// and a run of Latin text is scanned without decoding a single scalar.
    /// </para>
    /// <para>
    /// <c>BidiClassTests</c> holds the floor to the table by walking every code point below it, so
    /// a future Unicode version that assigned a strong code point underneath would fail there
    /// rather than be skipped here.
    /// </para>
    /// </remarks>
    internal const int LowestStrongCodePoint = 0x0590;

    /// <summary>
    /// Bidi_Class <c>R</c> (Right_To_Left) — Hebrew, NKo, Samaritan, Mandaic, the right-to-left
    /// marks, and the historic right-to-left scripts of the Supplementary Multilingual Plane.
    /// </summary>
    /// <remarks>Ascending, disjoint and non-adjoining; <see cref="Contains"/> binary-searches it.</remarks>
    private static readonly (int First, int Last)[] RightToLeftRanges =
    [
        (0x0590, 0x0590),
        (0x05BE, 0x05BE),
        (0x05C0, 0x05C0),
        (0x05C3, 0x05C3),
        (0x05C6, 0x05C6),
        (0x05C8, 0x05FF),
        (0x07C0, 0x07EA),
        (0x07F4, 0x07F5),
        (0x07FA, 0x07FC),
        (0x07FE, 0x0815),
        (0x081A, 0x081A),
        (0x0824, 0x0824),
        (0x0828, 0x0828),
        (0x082E, 0x0858),
        (0x085C, 0x085F),
        (0x200F, 0x200F),
        (0xFB1D, 0xFB1D),
        (0xFB1F, 0xFB28),
        (0xFB2A, 0xFB4F),
        (0x10800, 0x1091E),
        (0x10920, 0x10A00),
        (0x10A04, 0x10A04),
        (0x10A07, 0x10A0B),
        (0x10A10, 0x10A37),
        (0x10A3B, 0x10A3E),
        (0x10A40, 0x10AE4),
        (0x10AE7, 0x10B38),
        (0x10B40, 0x10CFF),
        (0x10D40, 0x10E5F),
        (0x10E7F, 0x10EAA),
        (0x10EAD, 0x10EBF),
        (0x10F00, 0x10F2F),
        (0x10F70, 0x10F81),
        (0x10F86, 0x10FFF),
        (0x1E800, 0x1E8CF),
        (0x1E8D7, 0x1E943),
        (0x1E94B, 0x1EC6F),
        (0x1ECC0, 0x1ECFF),
        (0x1ED50, 0x1EDFF),
        (0x1EF00, 0x1EFFF),
    ];

    /// <summary>
    /// Bidi_Class <c>AL</c> (Arabic_Letter) — Arabic, Syriac, Thaana, their supplements and
    /// presentation forms, and the Arabic mathematical alphabets.
    /// </summary>
    /// <remarks>Ascending, disjoint and non-adjoining; <see cref="Contains"/> binary-searches it.</remarks>
    private static readonly (int First, int Last)[] ArabicLetterRanges =
    [
        (0x0608, 0x0608),
        (0x060B, 0x060B),
        (0x060D, 0x060D),
        (0x061B, 0x064A),
        (0x066D, 0x066F),
        (0x0671, 0x06D5),
        (0x06E5, 0x06E6),
        (0x06EE, 0x06EF),
        (0x06FA, 0x0710),
        (0x0712, 0x072F),
        (0x074B, 0x07A5),
        (0x07B1, 0x07BF),
        (0x0860, 0x088F),
        (0x0892, 0x0897),
        (0x08A0, 0x08C9),
        (0xFB50, 0xFD3D),
        (0xFD50, 0xFDCE),
        (0xFDF0, 0xFDFC),
        (0xFE70, 0xFEFE),
        (0x10D00, 0x10D23),
        (0x10D28, 0x10D2F),
        (0x10D3A, 0x10D3F),
        (0x10EC0, 0x10EFC),
        (0x10F30, 0x10F45),
        (0x10F51, 0x10F6F),
        (0x1EC70, 0x1ECBF),
        (0x1ED00, 0x1ED4F),
        (0x1EE00, 0x1EEEF),
        (0x1EEF2, 0x1EEFF),
    ];

    /// <summary>Whether a code point's Bidi_Class is <c>R</c>.</summary>
    /// <param name="scalar">The Unicode scalar value.</param>
    /// <returns><see langword="true"/> when its Bidi_Class is Right_To_Left.</returns>
    internal static bool IsRightToLeft(int scalar) => Contains(RightToLeftRanges, scalar);

    /// <summary>Whether a code point's Bidi_Class is <c>AL</c>.</summary>
    /// <param name="scalar">The Unicode scalar value.</param>
    /// <returns><see langword="true"/> when its Bidi_Class is Arabic_Letter.</returns>
    internal static bool IsArabicLetter(int scalar) => Contains(ArabicLetterRanges, scalar);

    /// <summary>
    /// FS-06 §6.3's predicate for one character: Bidi_Class <c>R</c> <em>or</em> <c>AL</c>.
    /// </summary>
    /// <remarks>
    /// The two halves are named separately above rather than merged into one table because the FS
    /// states the rule over two Unicode property values and the source file is listed per value —
    /// so each half stays comparable, line for line, with what the UCD says. Merging them would
    /// also coalesce across the boundary at U+07BF/U+07C0, where an AL range and an R range abut,
    /// and the resulting range would trace to neither.
    /// </remarks>
    /// <param name="scalar">The Unicode scalar value.</param>
    /// <returns><see langword="true"/> when the character is a strong right-to-left one.</returns>
    internal static bool IsStrongRightToLeft(int scalar) =>
        IsRightToLeft(scalar) || IsArabicLetter(scalar);

    /// <summary>
    /// FS-06 §6.3's M1 detection over one run of text: does it hold any character with Bidi_Class
    /// <c>R</c> or <c>AL</c>?
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Scalars, not code units.</b> Every strong right-to-left code point above the BMP —
    /// Cypriot, Phoenician, Adlam, the Arabic mathematical alphabets — is written as a surrogate
    /// pair, and neither half of a pair is in either table. A <see cref="char"/>-wise test would
    /// therefore answer "no right-to-left text here" for a cell written entirely in one of them,
    /// which is the miss §6.3 exists to prevent.
    /// </para>
    /// <para>
    /// <b>It decodes rather than calling <c>ScriptItemizer.Scalars</c>,</b> which is the module's
    /// shared reading of a run's characters. Two reasons, and both are about this being the one
    /// question asked of every cell of every workbook: that method materialises a list, where this
    /// needs no offsets and stops at the first hit; and the code-unit floor above skips the decode
    /// entirely for text that has nothing strong in it. It reads unpaired surrogates the same way
    /// <c>ScriptItemizer</c> does — <see cref="Rune.DecodeFromUtf16"/> answers U+FFFD with a status
    /// rather than throwing — and U+FFFD is Bidi_Class ON, so malformed UTF-16 is not right-to-left
    /// text either way.
    /// </para>
    /// <para>
    /// The text is the run's <em>filtered</em> text (FS-06 §6.1). Filtering only drops C0 controls
    /// and turns U+0009 into a space, none of which is R or AL, so the two readings cannot disagree
    /// — but the filtered string is the one every other stage of §6 indexes, and a stage that read
    /// the stored one would be naming characters the shaper never saw.
    /// </para>
    /// </remarks>
    /// <param name="text">One styled run's filtered text.</param>
    /// <returns><see langword="true"/> when at least one character is strong right-to-left.</returns>
    internal static bool ContainsStrongRightToLeft(string text)
    {
        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] < LowestStrongCodePoint)
            {
                continue;
            }

            OperationStatus status = Rune.DecodeFromUtf16(text.AsSpan(index), out Rune rune, out int consumed);
            if (status == OperationStatus.Done && IsStrongRightToLeft(rune.Value))
            {
                return true;
            }

            // consumed is 1 for an unpaired surrogate and 2 for a pair, so this lands the loop's
            // own increment on the next character rather than inside the one just read.
            index += consumed - 1;
        }

        return false;
    }

    /// <summary>Binary search over an ascending, disjoint range table.</summary>
    /// <param name="ranges">The table.</param>
    /// <param name="scalar">The code point to look up.</param>
    /// <returns><see langword="true"/> when some range covers it.</returns>
    private static bool Contains((int First, int Last)[] ranges, int scalar)
    {
        int low = 0;
        int high = ranges.Length - 1;

        while (low <= high)
        {
            int middle = (low + high) / 2;
            (int first, int last) = ranges[middle];

            if (scalar < first)
            {
                high = middle - 1;
            }
            else if (scalar > last)
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }
}
