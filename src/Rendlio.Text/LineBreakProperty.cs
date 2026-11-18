namespace Rendlio.Text;

/// <summary>
/// The Unicode <c>Line_Break</c> property, after UAX&#160;#14 rule LB1 has resolved the six
/// classes the annex leaves to the implementation.
/// </summary>
/// <remarks>
/// The two-letter names are the annex's own (<c>Line_Break</c> long names are in
/// <c>PropertyValueAliases.txt</c>); they are kept because every rule in
/// <see cref="LineBreaker"/> is written in them, and renaming them to prose would make the code
/// unreadable against the specification it implements. The six resolved-away values —
/// <c>AI</c>, <c>CJ</c>, <c>SA</c>, <c>SG</c>, <c>XX</c> and the tailorable half of <c>CB</c> —
/// have no member here on purpose: <see cref="LineBreakProperty"/> applies LB1 when the table is
/// built, so no caller can be handed a class the rules do not answer for.
/// </remarks>
internal enum LineBreakClass : byte
{
    /// <summary>Aksara (AK) — a Brahmic consonant or independent vowel; LB28a.</summary>
    AK,

    /// <summary>Alphabetic (AL) — the default class, and what LB1 resolves AI/SG/XX into.</summary>
    AL,

    /// <summary>Aksara pre-base (AP) — LB28a.</summary>
    AP,

    /// <summary>Aksara start (AS) — LB28a.</summary>
    AS,

    /// <summary>Break opportunity before and after (B2) — the em dash; LB17.</summary>
    B2,

    /// <summary>Break after (BA) — tab, most spaces that are not SP, and the breaking hyphens.</summary>
    BA,

    /// <summary>Break before (BB) — LB21's acute accent and its kin.</summary>
    BB,

    /// <summary>Mandatory break (BK) — U+000B, U+000C, U+2028, U+2029; LB4.</summary>
    BK,

    /// <summary>Contingent break (CB) — the object-replacement character; LB20.</summary>
    CB,

    /// <summary>Close punctuation (CL) — LB13, LB16, LB25.</summary>
    CL,

    /// <summary>Combining mark (CM) — folded into its base by LB9, or AL by LB10.</summary>
    CM,

    /// <summary>Closing parenthesis (CP) — LB13, LB16, LB25, LB30.</summary>
    CP,

    /// <summary>Carriage return (CR) — U+000D; LB5.</summary>
    CR,

    /// <summary>Emoji base (EB) — LB23a, LB30b.</summary>
    EB,

    /// <summary>Emoji modifier (EM) — the skin-tone modifiers; LB23a, LB30b.</summary>
    EM,

    /// <summary>Exclamation/interrogation (EX) — LB13.</summary>
    EX,

    /// <summary>Non-breaking glue (GL) — no-break space and its kin; LB12, LB12a.</summary>
    GL,

    /// <summary>Hangul LV syllable (H2) — LB26, LB27.</summary>
    H2,

    /// <summary>Hangul LVT syllable (H3) — LB26, LB27.</summary>
    H3,

    /// <summary>Hebrew letter (HL) — LB21a, LB21b, LB23, LB24, LB28, LB29, LB30.</summary>
    HL,

    /// <summary>Hyphen (HY) — U+002D alone; LB21, LB25.</summary>
    HY,

    /// <summary>Ideographic (ID) — Han, Kana, and what a Korean syllable block behaves as.</summary>
    ID,

    /// <summary>Inseparable (IN) — the ellipses; LB22.</summary>
    IN,

    /// <summary>Infix numeric separator (IS) — LB13, LB25, LB29.</summary>
    IS,

    /// <summary>Hangul L jamo (JL) — LB26, LB27.</summary>
    JL,

    /// <summary>Hangul T jamo (JT) — LB26, LB27.</summary>
    JT,

    /// <summary>Hangul V jamo (JV) — LB26, LB27.</summary>
    JV,

    /// <summary>Line feed (LF) — U+000A; LB5.</summary>
    LF,

    /// <summary>Next line (NL) — U+0085; LB5.</summary>
    NL,

    /// <summary>Non-starter (NS) — small kana and the other characters LB16/LB21 hold back.</summary>
    NS,

    /// <summary>Numeric (NU) — the decimal digits; LB23, LB25.</summary>
    NU,

    /// <summary>Open punctuation (OP) — LB14, LB25, LB30.</summary>
    OP,

    /// <summary>Postfix numeric (PO) — LB23a, LB24, LB25, LB27.</summary>
    PO,

    /// <summary>Prefix numeric (PR) — the currency signs; LB23a, LB24, LB25, LB27.</summary>
    PR,

    /// <summary>Quotation (QU) — LB15a, LB15b, LB19.</summary>
    QU,

    /// <summary>Regional indicator (RI) — the flag halves; LB30a.</summary>
    RI,

    /// <summary>Space (SP) — U+0020 alone; LB7, LB18.</summary>
    SP,

    /// <summary>Symbols allowing break after (SY) — U+002F alone; LB21b, LB25.</summary>
    SY,

    /// <summary>Virama final (VF) — LB28a.</summary>
    VF,

    /// <summary>Virama (VI) — LB28a.</summary>
    VI,

    /// <summary>Word joiner (WJ) — LB11.</summary>
    WJ,

    /// <summary>Zero width space (ZW) — U+200B; LB7, LB8.</summary>
    ZW,

    /// <summary>Zero width joiner (ZWJ) — LB8a, and folded like CM by LB9.</summary>
    ZWJ,
}

/// <summary>
/// The <c>Line_Break</c> property of every code point, as a committed table — UAX&#160;#14's rule
/// LB1 already applied, and the side conditions its later rules need beside it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the table is here rather than fetched from a framework.</b> Same question
/// <see cref="BidiClass"/> answered for <c>Bidi_Class</c>, same three answers, checked again for
/// this property:
/// </para>
/// <list type="bullet">
/// <item>
/// <b>.NET exposes no <c>Line_Break</c> and no line-break iterator.</b>
/// <see cref="System.Globalization.StringInfo"/> implements UAX&#160;#29 grapheme clusters — which
/// is why <see cref="GraphemeSegmenter"/> may use it — and the BCL has no counterpart for
/// UAX&#160;#14 at all. <c>CharUnicodeInfo</c> answers General_Category, which is not this property
/// and not an approximation of it: U+002D HYPHEN-MINUS and U+2011 NON-BREAKING HYPHEN are both
/// <c>Pd</c> and are <c>HY</c> and <c>GL</c> here, so a category-derived rule would break a line
/// inside a non-breaking hyphen.
/// </item>
/// <item>
/// <b>ICU is host state.</b> <c>ubrk_open(UBRK_LINE, …)</c> would answer it, and every route to ICU
/// from managed code is backed by the machine's own ICU build (docs/DEVELOPMENT.md §6 row 3).
/// FS-00 §3 R4 rules out a row height that depends on which box the container was built on.
/// </item>
/// <item>
/// <b>HarfBuzz does not have it.</b> <see cref="HarfBuzzSharp.UnicodeFunctions"/> — which
/// <see cref="ScriptItemizer"/> takes Script from — exposes combining class, general category,
/// mirroring and script and nothing else. HarfBuzz shapes one already-broken line and expects its
/// caller to have decided where the lines are.
/// </item>
/// </list>
/// <para>
/// <b>Provenance.</b> The tables were derived from the Unicode Character Database for Unicode
/// <see cref="UnicodeVersion"/> — the version <see cref="BidiClass"/> is on and the one HarfBuzz
/// 8.3.1's own tables carry, so §6.2's itemization, §6.3's detection and this front's breaking are
/// answering about one Unicode rather than three. Five files, each pinned by the SHA-256 of the
/// bytes that were actually read: <see cref="SourceUrl"/> for the property itself,
/// <see cref="GeneralCategorySourceUrl"/> for LB1's <c>SA</c> split and for LB30b's <c>Cn</c> half
/// and LB15a/LB15b's <c>Pi</c>/<c>Pf</c>, <see cref="EastAsianWidthSourceUrl"/> for the set LB30
/// excludes, <see cref="EmojiDataSourceUrl"/> for LB30b's <c>Extended_Pictographic</c>, and
/// <see cref="ScriptsSourceUrl"/> for the script name <see cref="DictionaryScript"/> reports.
/// </para>
/// <para>
/// <b>Extraction.</b> UAX&#160;#44 makes <c>Line_Break</c> a total function over U+0000..U+10FFFF,
/// so the listing is laid over the file's own <c>@missing: 0000..10FFFF; XX</c> default, in file
/// order. Then LB1 is applied, once, at derivation time: <c>AI</c>, <c>SG</c> and <c>XX</c> become
/// <c>AL</c>; <c>SA</c> becomes <c>CM</c> where General_Category is <c>Mn</c> or <c>Mc</c> and
/// <c>AL</c> otherwise; <c>CJ</c> becomes <c>NS</c>. That is the annex's own default resolution,
/// stated in LB1's own table, and it is applied here rather than per call because the alternative
/// needs a locale and this engine has none to read (FS-00 §3 R4). <c>CB</c> is the one of the six
/// that survives: LB20 states the treatment of an unresolved <c>CB</c> inside the rules, so nothing
/// is decided early on its behalf. Resolving <c>XX</c> first is also what collapses the table — an
/// unassigned code point becomes <c>AL</c> and merges with the assigned <c>AL</c> around it, which
/// is both the annex's default and the honest behaviour: a reserved code point this release cannot
/// draw is still a character a line may break beside.
/// </para>
/// <para>
/// <b>What LB1 erased is kept beside the table.</b> None of LB1's six resolutions can be read back
/// out of the table's own output, and for one of them that costs something: <see cref="Of"/>
/// answers <c>AL</c> or <c>CM</c> for a Thai letter, and nothing left in that answer says the annex
/// had left the script's breaking to a dictionary this engine does not have. FS-06 §12 owns that
/// deviation and puts the report entry on its consumer — <c>F-TXT-linebreak</c>,
/// <c>approximated</c>, with a detail naming the script — so <see cref="DictionaryScript"/> keeps
/// the pre-LB1 <c>SA</c> extent, and the script each part of it belongs to, beside the resolved
/// table. It is the one table here that no rule consults: LB2–LB31 are answered from the resolved
/// class alone, and this exists for the report.
/// </para>
/// <para>
/// The result is <see cref="RangeCount"/> ranges tiling the whole code space, and
/// <c>LineBreakPropertyTests</c> censuses the range count and the code-point total of every one of
/// the 43 classes — so a mistyped digit moves a number the suite reads rather than silently
/// widening or narrowing a rule. Regenerating is a deliberate maintenance step, reviewed as a data
/// diff, exactly as <see cref="BidiClass"/>'s is: fetch the five files above, check their digests,
/// re-derive, and move <see cref="UnicodeVersion"/> and all five digests in the same commit as the
/// tables.
/// </para>
/// <para>
/// <b>Determinism.</b> Every table is committed bytes and every lookup is a binary search over
/// them, so the answer is a function of this file alone — no network, no clock, no host data, no
/// host locale (FS-00 §3 R4, RENDLIO001/002).
/// </para>
/// </remarks>
internal static class LineBreakProperty
{
    /// <summary>The Unicode version every table below was derived from.</summary>
    internal const string UnicodeVersion = "15.1.0";

    /// <summary>The <c>Line_Break</c> listing.</summary>
    internal const string SourceUrl = "https://www.unicode.org/Public/15.1.0/ucd/LineBreak.txt";

    /// <summary>SHA-256 of <see cref="SourceUrl"/>, so a re-derivation can prove it read the same bytes.</summary>
    internal const string SourceSha256 =
        "a55cdc118493491e0a9c885b48eda953a6258a1e218f6050a11891231c79683f";

    /// <summary>General_Category — LB1's <c>SA</c> split, LB30b's <c>Cn</c>, LB15a/b's <c>Pi</c>/<c>Pf</c>.</summary>
    internal const string GeneralCategorySourceUrl =
        "https://www.unicode.org/Public/15.1.0/ucd/extracted/DerivedGeneralCategory.txt";

    /// <summary>SHA-256 of <see cref="GeneralCategorySourceUrl"/>.</summary>
    internal const string GeneralCategorySourceSha256 =
        "760720ac034f96b630a3055879a744e0907184e8aa811e89ba34583a7a487e85";

    /// <summary>East_Asian_Width — the set LB30 excludes.</summary>
    internal const string EastAsianWidthSourceUrl =
        "https://www.unicode.org/Public/15.1.0/ucd/EastAsianWidth.txt";

    /// <summary>SHA-256 of <see cref="EastAsianWidthSourceUrl"/>.</summary>
    internal const string EastAsianWidthSourceSha256 =
        "b08191401dc125f4e84ef262a95754faae6b737c79538e17ea9664a63434e94e";

    /// <summary>Extended_Pictographic — LB30b's second clause.</summary>
    internal const string EmojiDataSourceUrl =
        "https://www.unicode.org/Public/15.1.0/ucd/emoji/emoji-data.txt";

    /// <summary>SHA-256 of <see cref="EmojiDataSourceUrl"/>.</summary>
    internal const string EmojiDataSourceSha256 =
        "d7aef489c8fe4c14f09ea5695200277c6b93ac82ac60845cdd2161b0d6835cc1";

    /// <summary>Script — the name <see cref="DictionaryScript"/> reports for an <c>SA</c> range.</summary>
    /// <remarks>
    /// The only one of the five that no rule of the annex needs. It is read for FS-06 §12's report
    /// entry, whose <c>detail</c> names the script, and the names are the UCD's own <c>Script</c>
    /// values rather than prose — so Burmese text names <c>Myanmar</c>, which is what the property
    /// is called and what a reader can look up.
    /// </remarks>
    internal const string ScriptsSourceUrl = "https://www.unicode.org/Public/15.1.0/ucd/Scripts.txt";

    /// <summary>SHA-256 of <see cref="ScriptsSourceUrl"/>.</summary>
    internal const string ScriptsSourceSha256 =
        "0eacb65169ae6eb1d399cd70826b3da15fff19f6f586eecf819b70c83b1d9b32";

    /// <summary>
    /// U+25CC DOTTED CIRCLE, which LB28a names as a code point rather than through a class.
    /// </summary>
    /// <remarks>
    /// The annex writes that rule's operand as <c>(AK | ◌ | AS)</c>, and the middle term is this
    /// character literally: it is <c>AL</c> in the table above and is admitted to the Brahmic
    /// syllable rules anyway, because it is the placeholder a dictionary or a keyboard chart puts
    /// under a mark shown in isolation.
    /// </remarks>
    internal const int DottedCircle = 0x25CC;

    /// <summary>The number of ranges the property table tiles U+0000..U+10FFFF with.</summary>
    internal const int RangeCount = 2551;

    /// <summary>The last code point of each range, ascending; the final entry is U+10FFFF.</summary>
    /// <remarks>
    /// A range's first code point is the previous range's last plus one, so the table cannot
    /// express a gap or an overlap — the property is total (UAX&#160;#44) and this shape makes that
    /// structural rather than asserted. Parallel to <see cref="RangeClasses"/>, which
    /// <c>LineBreakPropertyTests</c> holds to the same length.
    /// </remarks>
    private static readonly int[] RangeEnds =
    [
        0x000008, 0x000009, 0x00000A, 0x00000C, 0x00000D, 0x00001F, 0x000020, 0x000021,
        0x000022, 0x000023, 0x000024, 0x000025, 0x000026, 0x000027, 0x000028, 0x000029,
        0x00002A, 0x00002B, 0x00002C, 0x00002D, 0x00002E, 0x00002F, 0x000039, 0x00003B,
        0x00003E, 0x00003F, 0x00005A, 0x00005B, 0x00005C, 0x00005D, 0x00007A, 0x00007B,
        0x00007C, 0x00007D, 0x00007E, 0x000084, 0x000085, 0x00009F, 0x0000A0, 0x0000A1,
        0x0000A2, 0x0000A5, 0x0000AA, 0x0000AB, 0x0000AC, 0x0000AD, 0x0000AF, 0x0000B0,
        0x0000B1, 0x0000B3, 0x0000B4, 0x0000BA, 0x0000BB, 0x0000BE, 0x0000BF, 0x0002C7,
        0x0002C8, 0x0002CB, 0x0002CC, 0x0002DE, 0x0002DF, 0x0002FF, 0x00034E, 0x00034F,
        0x00035B, 0x000362, 0x00036F, 0x00037D, 0x00037E, 0x000482, 0x000489, 0x000588,
        0x000589, 0x00058A, 0x00058E, 0x00058F, 0x000590, 0x0005BD, 0x0005BE, 0x0005BF,
        0x0005C0, 0x0005C2, 0x0005C3, 0x0005C5, 0x0005C6, 0x0005C7, 0x0005CF, 0x0005EA,
        0x0005EE, 0x0005F2, 0x0005FF, 0x000605, 0x000608, 0x00060B, 0x00060D, 0x00060F,
        0x00061A, 0x00061B, 0x00061C, 0x00061F, 0x00064A, 0x00065F, 0x000669, 0x00066A,
        0x00066C, 0x00066F, 0x000670, 0x0006D3, 0x0006D4, 0x0006D5, 0x0006DC, 0x0006DD,
        0x0006DE, 0x0006E4, 0x0006E6, 0x0006E8, 0x0006E9, 0x0006ED, 0x0006EF, 0x0006F9,
        0x000710, 0x000711, 0x00072F, 0x00074A, 0x0007A5, 0x0007B0, 0x0007BF, 0x0007C9,
        0x0007EA, 0x0007F3, 0x0007F7, 0x0007F8, 0x0007F9, 0x0007FC, 0x0007FD, 0x0007FF,
        0x000815, 0x000819, 0x00081A, 0x000823, 0x000824, 0x000827, 0x000828, 0x00082D,
        0x000858, 0x00085B, 0x00088F, 0x000891, 0x000897, 0x00089F, 0x0008C9, 0x0008E1,
        0x0008E2, 0x000903, 0x000939, 0x00093C, 0x00093D, 0x00094F, 0x000950, 0x000957,
        0x000961, 0x000963, 0x000965, 0x00096F, 0x000980, 0x000983, 0x0009BB, 0x0009BC,
        0x0009BD, 0x0009C4, 0x0009C6, 0x0009C8, 0x0009CA, 0x0009CD, 0x0009D6, 0x0009D7,
        0x0009E1, 0x0009E3, 0x0009E5, 0x0009EF, 0x0009F1, 0x0009F3, 0x0009F8, 0x0009F9,
        0x0009FA, 0x0009FB, 0x0009FD, 0x0009FE, 0x000A00, 0x000A03, 0x000A3B, 0x000A3C,
        0x000A3D, 0x000A42, 0x000A46, 0x000A48, 0x000A4A, 0x000A4D, 0x000A50, 0x000A51,
        0x000A65, 0x000A6F, 0x000A71, 0x000A74, 0x000A75, 0x000A80, 0x000A83, 0x000ABB,
        0x000ABC, 0x000ABD, 0x000AC5, 0x000AC6, 0x000AC9, 0x000ACA, 0x000ACD, 0x000AE1,
        0x000AE3, 0x000AE5, 0x000AEF, 0x000AF0, 0x000AF1, 0x000AF9, 0x000AFF, 0x000B00,
        0x000B03, 0x000B3B, 0x000B3C, 0x000B3D, 0x000B44, 0x000B46, 0x000B48, 0x000B4A,
        0x000B4D, 0x000B54, 0x000B57, 0x000B61, 0x000B63, 0x000B65, 0x000B6F, 0x000B81,
        0x000B82, 0x000BBD, 0x000BC2, 0x000BC5, 0x000BC8, 0x000BC9, 0x000BCD, 0x000BD6,
        0x000BD7, 0x000BE5, 0x000BEF, 0x000BF8, 0x000BF9, 0x000BFF, 0x000C04, 0x000C3B,
        0x000C3C, 0x000C3D, 0x000C44, 0x000C45, 0x000C48, 0x000C49, 0x000C4D, 0x000C54,
        0x000C56, 0x000C61, 0x000C63, 0x000C65, 0x000C6F, 0x000C76, 0x000C77, 0x000C80,
        0x000C83, 0x000C84, 0x000CBB, 0x000CBC, 0x000CBD, 0x000CC4, 0x000CC5, 0x000CC8,
        0x000CC9, 0x000CCD, 0x000CD4, 0x000CD6, 0x000CE1, 0x000CE3, 0x000CE5, 0x000CEF,
        0x000CF2, 0x000CF3, 0x000CFF, 0x000D03, 0x000D3A, 0x000D3C, 0x000D3D, 0x000D44,
        0x000D45, 0x000D48, 0x000D49, 0x000D4D, 0x000D56, 0x000D57, 0x000D61, 0x000D63,
        0x000D65, 0x000D6F, 0x000D78, 0x000D79, 0x000D80, 0x000D83, 0x000DC9, 0x000DCA,
        0x000DCE, 0x000DD4, 0x000DD5, 0x000DD6, 0x000DD7, 0x000DDF, 0x000DE5, 0x000DEF,
        0x000DF1, 0x000DF3, 0x000E30, 0x000E31, 0x000E33, 0x000E3A, 0x000E3E, 0x000E3F,
        0x000E46, 0x000E4E, 0x000E4F, 0x000E59, 0x000E5B, 0x000EB0, 0x000EB1, 0x000EB3,
        0x000EBC, 0x000EC7, 0x000ECE, 0x000ECF, 0x000ED9, 0x000F00, 0x000F04, 0x000F05,
        0x000F07, 0x000F08, 0x000F0A, 0x000F0B, 0x000F0C, 0x000F11, 0x000F12, 0x000F13,
        0x000F14, 0x000F17, 0x000F19, 0x000F1F, 0x000F29, 0x000F33, 0x000F34, 0x000F35,
        0x000F36, 0x000F37, 0x000F38, 0x000F39, 0x000F3A, 0x000F3B, 0x000F3C, 0x000F3D,
        0x000F3F, 0x000F70, 0x000F7E, 0x000F7F, 0x000F84, 0x000F85, 0x000F87, 0x000F8C,
        0x000F97, 0x000F98, 0x000FBC, 0x000FBD, 0x000FBF, 0x000FC5, 0x000FC6, 0x000FCF,
        0x000FD1, 0x000FD2, 0x000FD3, 0x000FD8, 0x000FDA, 0x00102A, 0x00103E, 0x00103F,
        0x001049, 0x00104B, 0x001055, 0x001059, 0x00105D, 0x001060, 0x001061, 0x001064,
        0x001066, 0x00106D, 0x001070, 0x001074, 0x001081, 0x00108D, 0x00108E, 0x00108F,
        0x001099, 0x00109D, 0x0010FF, 0x00115F, 0x0011A7, 0x0011FF, 0x00135C, 0x00135F,
        0x001360, 0x001361, 0x0013FF, 0x001400, 0x00167F, 0x001680, 0x00169A, 0x00169B,
        0x00169C, 0x0016EA, 0x0016ED, 0x001711, 0x001715, 0x001731, 0x001734, 0x001736,
        0x001751, 0x001753, 0x001771, 0x001773, 0x0017B3, 0x0017D3, 0x0017D5, 0x0017D6,
        0x0017D7, 0x0017D8, 0x0017D9, 0x0017DA, 0x0017DB, 0x0017DC, 0x0017DD, 0x0017DF,
        0x0017E9, 0x001801, 0x001803, 0x001805, 0x001806, 0x001807, 0x001809, 0x00180A,
        0x00180D, 0x00180E, 0x00180F, 0x001819, 0x001884, 0x001886, 0x0018A8, 0x0018A9,
        0x00191F, 0x00192B, 0x00192F, 0x00193B, 0x001943, 0x001945, 0x00194F, 0x0019CF,
        0x0019D9, 0x001A16, 0x001A1B, 0x001A54, 0x001A5E, 0x001A5F, 0x001A7C, 0x001A7E,
        0x001A7F, 0x001A89, 0x001A8F, 0x001A99, 0x001AAF, 0x001ACE, 0x001AFF, 0x001B04,
        0x001B33, 0x001B43, 0x001B44, 0x001B4C, 0x001B4F, 0x001B59, 0x001B5B, 0x001B5C,
        0x001B60, 0x001B6A, 0x001B73, 0x001B7C, 0x001B7E, 0x001B7F, 0x001B82, 0x001BA0,
        0x001BAD, 0x001BAF, 0x001BB9, 0x001BBF, 0x001BE5, 0x001BF1, 0x001BF3, 0x001C23,
        0x001C37, 0x001C3A, 0x001C3F, 0x001C49, 0x001C4F, 0x001C59, 0x001C7D, 0x001C7F,
        0x001CCF, 0x001CD2, 0x001CD3, 0x001CE8, 0x001CEC, 0x001CED, 0x001CF3, 0x001CF4,
        0x001CF6, 0x001CF9, 0x001DBF, 0x001DCC, 0x001DCD, 0x001DFB, 0x001DFC, 0x001DFF,
        0x001FFC, 0x001FFD, 0x001FFF, 0x002006, 0x002007, 0x00200A, 0x00200B, 0x00200C,
        0x00200D, 0x00200F, 0x002010, 0x002011, 0x002013, 0x002014, 0x002017, 0x002019,
        0x00201A, 0x00201D, 0x00201E, 0x00201F, 0x002023, 0x002026, 0x002027, 0x002029,
        0x00202E, 0x00202F, 0x002037, 0x002038, 0x00203A, 0x00203B, 0x00203D, 0x002043,
        0x002044, 0x002045, 0x002046, 0x002049, 0x002055, 0x002056, 0x002057, 0x00205B,
        0x00205C, 0x00205F, 0x002060, 0x002065, 0x00206F, 0x00207C, 0x00207D, 0x00207E,
        0x00208C, 0x00208D, 0x00208E, 0x00209F, 0x0020A6, 0x0020A7, 0x0020B5, 0x0020B6,
        0x0020BA, 0x0020BB, 0x0020BD, 0x0020BE, 0x0020BF, 0x0020C0, 0x0020CF, 0x0020F0,
        0x002102, 0x002103, 0x002108, 0x002109, 0x002115, 0x002116, 0x002211, 0x002213,
        0x0022EE, 0x0022EF, 0x002307, 0x002308, 0x002309, 0x00230A, 0x00230B, 0x002319,
        0x00231B, 0x002328, 0x002329, 0x00232A, 0x0023EF, 0x0023F3, 0x0025FF, 0x002603,
        0x002613, 0x002615, 0x002617, 0x002618, 0x002619, 0x00261C, 0x00261D, 0x00261F,
        0x002638, 0x00263B, 0x002667, 0x002668, 0x00267E, 0x00267F, 0x0026BC, 0x0026C8,
        0x0026CC, 0x0026CD, 0x0026CE, 0x0026D1, 0x0026D2, 0x0026D4, 0x0026D7, 0x0026D9,
        0x0026DB, 0x0026DC, 0x0026DE, 0x0026E1, 0x0026E9, 0x0026EA, 0x0026F0, 0x0026F5,
        0x0026F6, 0x0026F8, 0x0026F9, 0x0026FA, 0x0026FC, 0x002704, 0x002707, 0x002709,
        0x00270D, 0x00275A, 0x002760, 0x002761, 0x002763, 0x002764, 0x002767, 0x002768,
        0x002769, 0x00276A, 0x00276B, 0x00276C, 0x00276D, 0x00276E, 0x00276F, 0x002770,
        0x002771, 0x002772, 0x002773, 0x002774, 0x002775, 0x0027C4, 0x0027C5, 0x0027C6,
        0x0027E5, 0x0027E6, 0x0027E7, 0x0027E8, 0x0027E9, 0x0027EA, 0x0027EB, 0x0027EC,
        0x0027ED, 0x0027EE, 0x0027EF, 0x002982, 0x002983, 0x002984, 0x002985, 0x002986,
        0x002987, 0x002988, 0x002989, 0x00298A, 0x00298B, 0x00298C, 0x00298D, 0x00298E,
        0x00298F, 0x002990, 0x002991, 0x002992, 0x002993, 0x002994, 0x002995, 0x002996,
        0x002997, 0x002998, 0x0029D7, 0x0029D8, 0x0029D9, 0x0029DA, 0x0029DB, 0x0029FB,
        0x0029FC, 0x0029FD, 0x002CEE, 0x002CF1, 0x002CF8, 0x002CF9, 0x002CFC, 0x002CFD,
        0x002CFE, 0x002CFF, 0x002D6F, 0x002D70, 0x002D7E, 0x002D7F, 0x002DDF, 0x002DFF,
        0x002E0D, 0x002E15, 0x002E16, 0x002E17, 0x002E18, 0x002E19, 0x002E1B, 0x002E1D,
        0x002E1F, 0x002E21, 0x002E22, 0x002E23, 0x002E24, 0x002E25, 0x002E26, 0x002E27,
        0x002E28, 0x002E29, 0x002E2D, 0x002E2E, 0x002E2F, 0x002E31, 0x002E32, 0x002E34,
        0x002E39, 0x002E3B, 0x002E3E, 0x002E3F, 0x002E41, 0x002E42, 0x002E4A, 0x002E4B,
        0x002E4C, 0x002E4D, 0x002E4F, 0x002E52, 0x002E54, 0x002E55, 0x002E56, 0x002E57,
        0x002E58, 0x002E59, 0x002E5A, 0x002E5B, 0x002E5C, 0x002E5D, 0x002E7F, 0x002E99,
        0x002E9A, 0x002EF3, 0x002EFF, 0x002FD5, 0x002FEF, 0x002FFF, 0x003000, 0x003002,
        0x003004, 0x003005, 0x003007, 0x003008, 0x003009, 0x00300A, 0x00300B, 0x00300C,
        0x00300D, 0x00300E, 0x00300F, 0x003010, 0x003011, 0x003013, 0x003014, 0x003015,
        0x003016, 0x003017, 0x003018, 0x003019, 0x00301A, 0x00301B, 0x00301C, 0x00301D,
        0x00301F, 0x003029, 0x00302F, 0x003034, 0x003035, 0x00303A, 0x00303C, 0x00303F,
        0x003040, 0x003041, 0x003042, 0x003043, 0x003044, 0x003045, 0x003046, 0x003047,
        0x003048, 0x003049, 0x003062, 0x003063, 0x003082, 0x003083, 0x003084, 0x003085,
        0x003086, 0x003087, 0x00308D, 0x00308E, 0x003094, 0x003096, 0x003098, 0x00309A,
        0x00309E, 0x00309F, 0x0030A1, 0x0030A2, 0x0030A3, 0x0030A4, 0x0030A5, 0x0030A6,
        0x0030A7, 0x0030A8, 0x0030A9, 0x0030C2, 0x0030C3, 0x0030E2, 0x0030E3, 0x0030E4,
        0x0030E5, 0x0030E6, 0x0030E7, 0x0030ED, 0x0030EE, 0x0030F4, 0x0030F6, 0x0030FA,
        0x0030FE, 0x0030FF, 0x003104, 0x00312F, 0x003130, 0x00318E, 0x00318F, 0x0031E3,
        0x0031EE, 0x0031EF, 0x0031FF, 0x00321E, 0x00321F, 0x003247, 0x00324F, 0x004DBF,
        0x004DFF, 0x00A014, 0x00A015, 0x00A48C, 0x00A48F, 0x00A4C6, 0x00A4FD, 0x00A4FF,
        0x00A60C, 0x00A60D, 0x00A60E, 0x00A60F, 0x00A61F, 0x00A629, 0x00A66E, 0x00A672,
        0x00A673, 0x00A67D, 0x00A69D, 0x00A69F, 0x00A6EF, 0x00A6F1, 0x00A6F2, 0x00A6F7,
        0x00A801, 0x00A802, 0x00A805, 0x00A806, 0x00A80A, 0x00A80B, 0x00A822, 0x00A827,
        0x00A82B, 0x00A82C, 0x00A837, 0x00A838, 0x00A873, 0x00A875, 0x00A877, 0x00A87F,
        0x00A881, 0x00A8B3, 0x00A8C5, 0x00A8CD, 0x00A8CF, 0x00A8D9, 0x00A8DF, 0x00A8F1,
        0x00A8FB, 0x00A8FC, 0x00A8FE, 0x00A8FF, 0x00A909, 0x00A925, 0x00A92D, 0x00A92F,
        0x00A946, 0x00A953, 0x00A95F, 0x00A97C, 0x00A97F, 0x00A983, 0x00A9B2, 0x00A9BF,
        0x00A9C0, 0x00A9C6, 0x00A9C9, 0x00A9CD, 0x00A9CE, 0x00A9CF, 0x00A9D9, 0x00A9DD,
        0x00A9DF, 0x00A9E4, 0x00A9E5, 0x00A9EF, 0x00A9F9, 0x00A9FF, 0x00AA28, 0x00AA36,
        0x00AA3F, 0x00AA42, 0x00AA43, 0x00AA4B, 0x00AA4D, 0x00AA4F, 0x00AA59, 0x00AA5B,
        0x00AA5C, 0x00AA5F, 0x00AA7A, 0x00AA7D, 0x00AAAF, 0x00AAB0, 0x00AAB1, 0x00AAB4,
        0x00AAB6, 0x00AAB8, 0x00AABD, 0x00AABF, 0x00AAC0, 0x00AAC1, 0x00AAEA, 0x00AAEF,
        0x00AAF1, 0x00AAF4, 0x00AAF6, 0x00ABE2, 0x00ABEA, 0x00ABEB, 0x00ABED, 0x00ABEF,
        0x00ABF9, 0x00ABFF, 0x00AC00, 0x00AC1B, 0x00AC1C, 0x00AC37, 0x00AC38, 0x00AC53,
        0x00AC54, 0x00AC6F, 0x00AC70, 0x00AC8B, 0x00AC8C, 0x00ACA7, 0x00ACA8, 0x00ACC3,
        0x00ACC4, 0x00ACDF, 0x00ACE0, 0x00ACFB, 0x00ACFC, 0x00AD17, 0x00AD18, 0x00AD33,
        0x00AD34, 0x00AD4F, 0x00AD50, 0x00AD6B, 0x00AD6C, 0x00AD87, 0x00AD88, 0x00ADA3,
        0x00ADA4, 0x00ADBF, 0x00ADC0, 0x00ADDB, 0x00ADDC, 0x00ADF7, 0x00ADF8, 0x00AE13,
        0x00AE14, 0x00AE2F, 0x00AE30, 0x00AE4B, 0x00AE4C, 0x00AE67, 0x00AE68, 0x00AE83,
        0x00AE84, 0x00AE9F, 0x00AEA0, 0x00AEBB, 0x00AEBC, 0x00AED7, 0x00AED8, 0x00AEF3,
        0x00AEF4, 0x00AF0F, 0x00AF10, 0x00AF2B, 0x00AF2C, 0x00AF47, 0x00AF48, 0x00AF63,
        0x00AF64, 0x00AF7F, 0x00AF80, 0x00AF9B, 0x00AF9C, 0x00AFB7, 0x00AFB8, 0x00AFD3,
        0x00AFD4, 0x00AFEF, 0x00AFF0, 0x00B00B, 0x00B00C, 0x00B027, 0x00B028, 0x00B043,
        0x00B044, 0x00B05F, 0x00B060, 0x00B07B, 0x00B07C, 0x00B097, 0x00B098, 0x00B0B3,
        0x00B0B4, 0x00B0CF, 0x00B0D0, 0x00B0EB, 0x00B0EC, 0x00B107, 0x00B108, 0x00B123,
        0x00B124, 0x00B13F, 0x00B140, 0x00B15B, 0x00B15C, 0x00B177, 0x00B178, 0x00B193,
        0x00B194, 0x00B1AF, 0x00B1B0, 0x00B1CB, 0x00B1CC, 0x00B1E7, 0x00B1E8, 0x00B203,
        0x00B204, 0x00B21F, 0x00B220, 0x00B23B, 0x00B23C, 0x00B257, 0x00B258, 0x00B273,
        0x00B274, 0x00B28F, 0x00B290, 0x00B2AB, 0x00B2AC, 0x00B2C7, 0x00B2C8, 0x00B2E3,
        0x00B2E4, 0x00B2FF, 0x00B300, 0x00B31B, 0x00B31C, 0x00B337, 0x00B338, 0x00B353,
        0x00B354, 0x00B36F, 0x00B370, 0x00B38B, 0x00B38C, 0x00B3A7, 0x00B3A8, 0x00B3C3,
        0x00B3C4, 0x00B3DF, 0x00B3E0, 0x00B3FB, 0x00B3FC, 0x00B417, 0x00B418, 0x00B433,
        0x00B434, 0x00B44F, 0x00B450, 0x00B46B, 0x00B46C, 0x00B487, 0x00B488, 0x00B4A3,
        0x00B4A4, 0x00B4BF, 0x00B4C0, 0x00B4DB, 0x00B4DC, 0x00B4F7, 0x00B4F8, 0x00B513,
        0x00B514, 0x00B52F, 0x00B530, 0x00B54B, 0x00B54C, 0x00B567, 0x00B568, 0x00B583,
        0x00B584, 0x00B59F, 0x00B5A0, 0x00B5BB, 0x00B5BC, 0x00B5D7, 0x00B5D8, 0x00B5F3,
        0x00B5F4, 0x00B60F, 0x00B610, 0x00B62B, 0x00B62C, 0x00B647, 0x00B648, 0x00B663,
        0x00B664, 0x00B67F, 0x00B680, 0x00B69B, 0x00B69C, 0x00B6B7, 0x00B6B8, 0x00B6D3,
        0x00B6D4, 0x00B6EF, 0x00B6F0, 0x00B70B, 0x00B70C, 0x00B727, 0x00B728, 0x00B743,
        0x00B744, 0x00B75F, 0x00B760, 0x00B77B, 0x00B77C, 0x00B797, 0x00B798, 0x00B7B3,
        0x00B7B4, 0x00B7CF, 0x00B7D0, 0x00B7EB, 0x00B7EC, 0x00B807, 0x00B808, 0x00B823,
        0x00B824, 0x00B83F, 0x00B840, 0x00B85B, 0x00B85C, 0x00B877, 0x00B878, 0x00B893,
        0x00B894, 0x00B8AF, 0x00B8B0, 0x00B8CB, 0x00B8CC, 0x00B8E7, 0x00B8E8, 0x00B903,
        0x00B904, 0x00B91F, 0x00B920, 0x00B93B, 0x00B93C, 0x00B957, 0x00B958, 0x00B973,
        0x00B974, 0x00B98F, 0x00B990, 0x00B9AB, 0x00B9AC, 0x00B9C7, 0x00B9C8, 0x00B9E3,
        0x00B9E4, 0x00B9FF, 0x00BA00, 0x00BA1B, 0x00BA1C, 0x00BA37, 0x00BA38, 0x00BA53,
        0x00BA54, 0x00BA6F, 0x00BA70, 0x00BA8B, 0x00BA8C, 0x00BAA7, 0x00BAA8, 0x00BAC3,
        0x00BAC4, 0x00BADF, 0x00BAE0, 0x00BAFB, 0x00BAFC, 0x00BB17, 0x00BB18, 0x00BB33,
        0x00BB34, 0x00BB4F, 0x00BB50, 0x00BB6B, 0x00BB6C, 0x00BB87, 0x00BB88, 0x00BBA3,
        0x00BBA4, 0x00BBBF, 0x00BBC0, 0x00BBDB, 0x00BBDC, 0x00BBF7, 0x00BBF8, 0x00BC13,
        0x00BC14, 0x00BC2F, 0x00BC30, 0x00BC4B, 0x00BC4C, 0x00BC67, 0x00BC68, 0x00BC83,
        0x00BC84, 0x00BC9F, 0x00BCA0, 0x00BCBB, 0x00BCBC, 0x00BCD7, 0x00BCD8, 0x00BCF3,
        0x00BCF4, 0x00BD0F, 0x00BD10, 0x00BD2B, 0x00BD2C, 0x00BD47, 0x00BD48, 0x00BD63,
        0x00BD64, 0x00BD7F, 0x00BD80, 0x00BD9B, 0x00BD9C, 0x00BDB7, 0x00BDB8, 0x00BDD3,
        0x00BDD4, 0x00BDEF, 0x00BDF0, 0x00BE0B, 0x00BE0C, 0x00BE27, 0x00BE28, 0x00BE43,
        0x00BE44, 0x00BE5F, 0x00BE60, 0x00BE7B, 0x00BE7C, 0x00BE97, 0x00BE98, 0x00BEB3,
        0x00BEB4, 0x00BECF, 0x00BED0, 0x00BEEB, 0x00BEEC, 0x00BF07, 0x00BF08, 0x00BF23,
        0x00BF24, 0x00BF3F, 0x00BF40, 0x00BF5B, 0x00BF5C, 0x00BF77, 0x00BF78, 0x00BF93,
        0x00BF94, 0x00BFAF, 0x00BFB0, 0x00BFCB, 0x00BFCC, 0x00BFE7, 0x00BFE8, 0x00C003,
        0x00C004, 0x00C01F, 0x00C020, 0x00C03B, 0x00C03C, 0x00C057, 0x00C058, 0x00C073,
        0x00C074, 0x00C08F, 0x00C090, 0x00C0AB, 0x00C0AC, 0x00C0C7, 0x00C0C8, 0x00C0E3,
        0x00C0E4, 0x00C0FF, 0x00C100, 0x00C11B, 0x00C11C, 0x00C137, 0x00C138, 0x00C153,
        0x00C154, 0x00C16F, 0x00C170, 0x00C18B, 0x00C18C, 0x00C1A7, 0x00C1A8, 0x00C1C3,
        0x00C1C4, 0x00C1DF, 0x00C1E0, 0x00C1FB, 0x00C1FC, 0x00C217, 0x00C218, 0x00C233,
        0x00C234, 0x00C24F, 0x00C250, 0x00C26B, 0x00C26C, 0x00C287, 0x00C288, 0x00C2A3,
        0x00C2A4, 0x00C2BF, 0x00C2C0, 0x00C2DB, 0x00C2DC, 0x00C2F7, 0x00C2F8, 0x00C313,
        0x00C314, 0x00C32F, 0x00C330, 0x00C34B, 0x00C34C, 0x00C367, 0x00C368, 0x00C383,
        0x00C384, 0x00C39F, 0x00C3A0, 0x00C3BB, 0x00C3BC, 0x00C3D7, 0x00C3D8, 0x00C3F3,
        0x00C3F4, 0x00C40F, 0x00C410, 0x00C42B, 0x00C42C, 0x00C447, 0x00C448, 0x00C463,
        0x00C464, 0x00C47F, 0x00C480, 0x00C49B, 0x00C49C, 0x00C4B7, 0x00C4B8, 0x00C4D3,
        0x00C4D4, 0x00C4EF, 0x00C4F0, 0x00C50B, 0x00C50C, 0x00C527, 0x00C528, 0x00C543,
        0x00C544, 0x00C55F, 0x00C560, 0x00C57B, 0x00C57C, 0x00C597, 0x00C598, 0x00C5B3,
        0x00C5B4, 0x00C5CF, 0x00C5D0, 0x00C5EB, 0x00C5EC, 0x00C607, 0x00C608, 0x00C623,
        0x00C624, 0x00C63F, 0x00C640, 0x00C65B, 0x00C65C, 0x00C677, 0x00C678, 0x00C693,
        0x00C694, 0x00C6AF, 0x00C6B0, 0x00C6CB, 0x00C6CC, 0x00C6E7, 0x00C6E8, 0x00C703,
        0x00C704, 0x00C71F, 0x00C720, 0x00C73B, 0x00C73C, 0x00C757, 0x00C758, 0x00C773,
        0x00C774, 0x00C78F, 0x00C790, 0x00C7AB, 0x00C7AC, 0x00C7C7, 0x00C7C8, 0x00C7E3,
        0x00C7E4, 0x00C7FF, 0x00C800, 0x00C81B, 0x00C81C, 0x00C837, 0x00C838, 0x00C853,
        0x00C854, 0x00C86F, 0x00C870, 0x00C88B, 0x00C88C, 0x00C8A7, 0x00C8A8, 0x00C8C3,
        0x00C8C4, 0x00C8DF, 0x00C8E0, 0x00C8FB, 0x00C8FC, 0x00C917, 0x00C918, 0x00C933,
        0x00C934, 0x00C94F, 0x00C950, 0x00C96B, 0x00C96C, 0x00C987, 0x00C988, 0x00C9A3,
        0x00C9A4, 0x00C9BF, 0x00C9C0, 0x00C9DB, 0x00C9DC, 0x00C9F7, 0x00C9F8, 0x00CA13,
        0x00CA14, 0x00CA2F, 0x00CA30, 0x00CA4B, 0x00CA4C, 0x00CA67, 0x00CA68, 0x00CA83,
        0x00CA84, 0x00CA9F, 0x00CAA0, 0x00CABB, 0x00CABC, 0x00CAD7, 0x00CAD8, 0x00CAF3,
        0x00CAF4, 0x00CB0F, 0x00CB10, 0x00CB2B, 0x00CB2C, 0x00CB47, 0x00CB48, 0x00CB63,
        0x00CB64, 0x00CB7F, 0x00CB80, 0x00CB9B, 0x00CB9C, 0x00CBB7, 0x00CBB8, 0x00CBD3,
        0x00CBD4, 0x00CBEF, 0x00CBF0, 0x00CC0B, 0x00CC0C, 0x00CC27, 0x00CC28, 0x00CC43,
        0x00CC44, 0x00CC5F, 0x00CC60, 0x00CC7B, 0x00CC7C, 0x00CC97, 0x00CC98, 0x00CCB3,
        0x00CCB4, 0x00CCCF, 0x00CCD0, 0x00CCEB, 0x00CCEC, 0x00CD07, 0x00CD08, 0x00CD23,
        0x00CD24, 0x00CD3F, 0x00CD40, 0x00CD5B, 0x00CD5C, 0x00CD77, 0x00CD78, 0x00CD93,
        0x00CD94, 0x00CDAF, 0x00CDB0, 0x00CDCB, 0x00CDCC, 0x00CDE7, 0x00CDE8, 0x00CE03,
        0x00CE04, 0x00CE1F, 0x00CE20, 0x00CE3B, 0x00CE3C, 0x00CE57, 0x00CE58, 0x00CE73,
        0x00CE74, 0x00CE8F, 0x00CE90, 0x00CEAB, 0x00CEAC, 0x00CEC7, 0x00CEC8, 0x00CEE3,
        0x00CEE4, 0x00CEFF, 0x00CF00, 0x00CF1B, 0x00CF1C, 0x00CF37, 0x00CF38, 0x00CF53,
        0x00CF54, 0x00CF6F, 0x00CF70, 0x00CF8B, 0x00CF8C, 0x00CFA7, 0x00CFA8, 0x00CFC3,
        0x00CFC4, 0x00CFDF, 0x00CFE0, 0x00CFFB, 0x00CFFC, 0x00D017, 0x00D018, 0x00D033,
        0x00D034, 0x00D04F, 0x00D050, 0x00D06B, 0x00D06C, 0x00D087, 0x00D088, 0x00D0A3,
        0x00D0A4, 0x00D0BF, 0x00D0C0, 0x00D0DB, 0x00D0DC, 0x00D0F7, 0x00D0F8, 0x00D113,
        0x00D114, 0x00D12F, 0x00D130, 0x00D14B, 0x00D14C, 0x00D167, 0x00D168, 0x00D183,
        0x00D184, 0x00D19F, 0x00D1A0, 0x00D1BB, 0x00D1BC, 0x00D1D7, 0x00D1D8, 0x00D1F3,
        0x00D1F4, 0x00D20F, 0x00D210, 0x00D22B, 0x00D22C, 0x00D247, 0x00D248, 0x00D263,
        0x00D264, 0x00D27F, 0x00D280, 0x00D29B, 0x00D29C, 0x00D2B7, 0x00D2B8, 0x00D2D3,
        0x00D2D4, 0x00D2EF, 0x00D2F0, 0x00D30B, 0x00D30C, 0x00D327, 0x00D328, 0x00D343,
        0x00D344, 0x00D35F, 0x00D360, 0x00D37B, 0x00D37C, 0x00D397, 0x00D398, 0x00D3B3,
        0x00D3B4, 0x00D3CF, 0x00D3D0, 0x00D3EB, 0x00D3EC, 0x00D407, 0x00D408, 0x00D423,
        0x00D424, 0x00D43F, 0x00D440, 0x00D45B, 0x00D45C, 0x00D477, 0x00D478, 0x00D493,
        0x00D494, 0x00D4AF, 0x00D4B0, 0x00D4CB, 0x00D4CC, 0x00D4E7, 0x00D4E8, 0x00D503,
        0x00D504, 0x00D51F, 0x00D520, 0x00D53B, 0x00D53C, 0x00D557, 0x00D558, 0x00D573,
        0x00D574, 0x00D58F, 0x00D590, 0x00D5AB, 0x00D5AC, 0x00D5C7, 0x00D5C8, 0x00D5E3,
        0x00D5E4, 0x00D5FF, 0x00D600, 0x00D61B, 0x00D61C, 0x00D637, 0x00D638, 0x00D653,
        0x00D654, 0x00D66F, 0x00D670, 0x00D68B, 0x00D68C, 0x00D6A7, 0x00D6A8, 0x00D6C3,
        0x00D6C4, 0x00D6DF, 0x00D6E0, 0x00D6FB, 0x00D6FC, 0x00D717, 0x00D718, 0x00D733,
        0x00D734, 0x00D74F, 0x00D750, 0x00D76B, 0x00D76C, 0x00D787, 0x00D788, 0x00D7A3,
        0x00D7AF, 0x00D7C6, 0x00D7CA, 0x00D7FB, 0x00F8FF, 0x00FAFF, 0x00FB1C, 0x00FB1D,
        0x00FB1E, 0x00FB28, 0x00FB29, 0x00FB36, 0x00FB37, 0x00FB3C, 0x00FB3D, 0x00FB3E,
        0x00FB3F, 0x00FB41, 0x00FB42, 0x00FB44, 0x00FB45, 0x00FB4F, 0x00FD3D, 0x00FD3E,
        0x00FD3F, 0x00FDFB, 0x00FDFC, 0x00FDFF, 0x00FE0F, 0x00FE10, 0x00FE12, 0x00FE14,
        0x00FE16, 0x00FE17, 0x00FE18, 0x00FE19, 0x00FE1F, 0x00FE2F, 0x00FE34, 0x00FE35,
        0x00FE36, 0x00FE37, 0x00FE38, 0x00FE39, 0x00FE3A, 0x00FE3B, 0x00FE3C, 0x00FE3D,
        0x00FE3E, 0x00FE3F, 0x00FE40, 0x00FE41, 0x00FE42, 0x00FE43, 0x00FE44, 0x00FE46,
        0x00FE47, 0x00FE48, 0x00FE4F, 0x00FE50, 0x00FE51, 0x00FE52, 0x00FE53, 0x00FE55,
        0x00FE57, 0x00FE58, 0x00FE59, 0x00FE5A, 0x00FE5B, 0x00FE5C, 0x00FE5D, 0x00FE5E,
        0x00FE66, 0x00FE67, 0x00FE68, 0x00FE69, 0x00FE6A, 0x00FE6B, 0x00FEFE, 0x00FEFF,
        0x00FF00, 0x00FF01, 0x00FF03, 0x00FF04, 0x00FF05, 0x00FF07, 0x00FF08, 0x00FF09,
        0x00FF0B, 0x00FF0C, 0x00FF0D, 0x00FF0E, 0x00FF19, 0x00FF1B, 0x00FF1E, 0x00FF1F,
        0x00FF3A, 0x00FF3B, 0x00FF3C, 0x00FF3D, 0x00FF5A, 0x00FF5B, 0x00FF5C, 0x00FF5D,
        0x00FF5E, 0x00FF5F, 0x00FF61, 0x00FF62, 0x00FF64, 0x00FF65, 0x00FF66, 0x00FF70,
        0x00FF9D, 0x00FF9F, 0x00FFBE, 0x00FFC1, 0x00FFC7, 0x00FFC9, 0x00FFCF, 0x00FFD1,
        0x00FFD7, 0x00FFD9, 0x00FFDC, 0x00FFDF, 0x00FFE0, 0x00FFE1, 0x00FFE4, 0x00FFE6,
        0x00FFF8, 0x00FFFB, 0x00FFFC, 0x0100FF, 0x010102, 0x0101FC, 0x0101FD, 0x0102DF,
        0x0102E0, 0x010375, 0x01037A, 0x01039E, 0x01039F, 0x0103CF, 0x0103D0, 0x01049F,
        0x0104A9, 0x010856, 0x010857, 0x01091E, 0x01091F, 0x010A00, 0x010A03, 0x010A04,
        0x010A06, 0x010A0B, 0x010A0F, 0x010A37, 0x010A3A, 0x010A3E, 0x010A3F, 0x010A4F,
        0x010A57, 0x010AE4, 0x010AE6, 0x010AEF, 0x010AF5, 0x010AF6, 0x010B38, 0x010B3F,
        0x010D23, 0x010D27, 0x010D2F, 0x010D39, 0x010EAA, 0x010EAC, 0x010EAD, 0x010EFC,
        0x010EFF, 0x010F45, 0x010F50, 0x010F81, 0x010F85, 0x010FFF, 0x011002, 0x011004,
        0x011037, 0x011045, 0x011046, 0x011048, 0x01104D, 0x011051, 0x011065, 0x01106F,
        0x011070, 0x011072, 0x011074, 0x011075, 0x01107E, 0x01107F, 0x011082, 0x0110AF,
        0x0110BA, 0x0110BC, 0x0110BD, 0x0110C1, 0x0110C2, 0x0110CC, 0x0110CD, 0x0110EF,
        0x0110F9, 0x0110FF, 0x011102, 0x011126, 0x011134, 0x011135, 0x01113F, 0x011143,
        0x011144, 0x011146, 0x011172, 0x011173, 0x011174, 0x011175, 0x01117F, 0x011182,
        0x0111B2, 0x0111C0, 0x0111C4, 0x0111C6, 0x0111C7, 0x0111C8, 0x0111CC, 0x0111CD,
        0x0111CF, 0x0111D9, 0x0111DA, 0x0111DB, 0x0111DC, 0x0111DF, 0x01122B, 0x011237,
        0x011239, 0x01123A, 0x01123C, 0x01123D, 0x01123E, 0x011240, 0x011241, 0x0112A8,
        0x0112A9, 0x0112DE, 0x0112EA, 0x0112EF, 0x0112F9, 0x0112FF, 0x011303, 0x011304,
        0x01130C, 0x01130E, 0x011310, 0x011312, 0x011328, 0x011329, 0x011330, 0x011331,
        0x011333, 0x011334, 0x011339, 0x01133A, 0x01133C, 0x01133D, 0x011344, 0x011346,
        0x011348, 0x01134A, 0x01134C, 0x01134D, 0x01134F, 0x011350, 0x011356, 0x011357,
        0x01135C, 0x01135D, 0x01135F, 0x011361, 0x011363, 0x011365, 0x01136C, 0x01136F,
        0x011374, 0x011434, 0x011446, 0x01144A, 0x01144E, 0x01144F, 0x011459, 0x01145B,
        0x01145D, 0x01145E, 0x0114AF, 0x0114C3, 0x0114CF, 0x0114D9, 0x0115AE, 0x0115B5,
        0x0115B7, 0x0115C0, 0x0115C1, 0x0115C3, 0x0115C5, 0x0115C8, 0x0115D7, 0x0115DB,
        0x0115DD, 0x01162F, 0x011640, 0x011642, 0x01164F, 0x011659, 0x01165F, 0x01166C,
        0x0116AA, 0x0116B7, 0x0116BF, 0x0116C9, 0x01171C, 0x01172B, 0x01172F, 0x011739,
        0x01173B, 0x01173E, 0x01182B, 0x01183A, 0x0118DF, 0x0118E9, 0x0118FF, 0x011906,
        0x011908, 0x011909, 0x01190B, 0x011913, 0x011914, 0x011916, 0x011917, 0x01192F,
        0x011935, 0x011936, 0x011938, 0x01193A, 0x01193D, 0x01193E, 0x01193F, 0x011940,
        0x011941, 0x011943, 0x011946, 0x01194F, 0x011959, 0x0119D0, 0x0119D7, 0x0119D9,
        0x0119E0, 0x0119E1, 0x0119E2, 0x0119E3, 0x0119E4, 0x011A00, 0x011A0A, 0x011A32,
        0x011A39, 0x011A3A, 0x011A3E, 0x011A3F, 0x011A40, 0x011A44, 0x011A45, 0x011A46,
        0x011A47, 0x011A50, 0x011A5B, 0x011A89, 0x011A99, 0x011A9C, 0x011A9D, 0x011AA0,
        0x011AA2, 0x011AFF, 0x011B09, 0x011C2E, 0x011C36, 0x011C37, 0x011C3F, 0x011C40,
        0x011C45, 0x011C4F, 0x011C59, 0x011C6F, 0x011C70, 0x011C71, 0x011C91, 0x011CA7,
        0x011CA8, 0x011CB6, 0x011D30, 0x011D36, 0x011D39, 0x011D3A, 0x011D3B, 0x011D3D,
        0x011D3E, 0x011D45, 0x011D46, 0x011D47, 0x011D4F, 0x011D59, 0x011D89, 0x011D8E,
        0x011D8F, 0x011D91, 0x011D92, 0x011D97, 0x011D9F, 0x011DA9, 0x011EDF, 0x011EF1,
        0x011EF2, 0x011EF6, 0x011EF8, 0x011EFF, 0x011F01, 0x011F02, 0x011F03, 0x011F10,
        0x011F11, 0x011F33, 0x011F3A, 0x011F3D, 0x011F41, 0x011F42, 0x011F44, 0x011F4F,
        0x011F59, 0x011FDC, 0x011FE0, 0x011FFE, 0x011FFF, 0x01246F, 0x012474, 0x013257,
        0x01325A, 0x01325D, 0x013281, 0x013282, 0x013285, 0x013286, 0x013287, 0x013288,
        0x013289, 0x013378, 0x013379, 0x01337B, 0x01342E, 0x01342F, 0x013436, 0x013437,
        0x013438, 0x01343B, 0x01343C, 0x01343D, 0x01343E, 0x01343F, 0x013440, 0x013446,
        0x013455, 0x0145CD, 0x0145CE, 0x0145CF, 0x016A5F, 0x016A69, 0x016A6D, 0x016A6F,
        0x016ABF, 0x016AC9, 0x016AEF, 0x016AF4, 0x016AF5, 0x016B2F, 0x016B36, 0x016B39,
        0x016B43, 0x016B44, 0x016B4F, 0x016B59, 0x016E96, 0x016E98, 0x016F4E, 0x016F4F,
        0x016F50, 0x016F87, 0x016F8E, 0x016F92, 0x016FDF, 0x016FE3, 0x016FE4, 0x016FEF,
        0x016FF1, 0x016FFF, 0x0187F7, 0x0187FF, 0x018AFF, 0x018CFF, 0x018D08, 0x01AFFF,
        0x01B122, 0x01B131, 0x01B132, 0x01B14F, 0x01B152, 0x01B154, 0x01B155, 0x01B163,
        0x01B167, 0x01B16F, 0x01B2FB, 0x01BC9C, 0x01BC9E, 0x01BC9F, 0x01BCA3, 0x01CEFF,
        0x01CF2D, 0x01CF2F, 0x01CF46, 0x01D164, 0x01D169, 0x01D16C, 0x01D182, 0x01D184,
        0x01D18B, 0x01D1A9, 0x01D1AD, 0x01D241, 0x01D244, 0x01D7CD, 0x01D7FF, 0x01D9FF,
        0x01DA36, 0x01DA3A, 0x01DA6C, 0x01DA74, 0x01DA75, 0x01DA83, 0x01DA84, 0x01DA86,
        0x01DA8A, 0x01DA9A, 0x01DA9F, 0x01DAA0, 0x01DAAF, 0x01DFFF, 0x01E006, 0x01E007,
        0x01E018, 0x01E01A, 0x01E021, 0x01E022, 0x01E024, 0x01E025, 0x01E02A, 0x01E08E,
        0x01E08F, 0x01E12F, 0x01E136, 0x01E13F, 0x01E149, 0x01E2AD, 0x01E2AE, 0x01E2EB,
        0x01E2EF, 0x01E2F9, 0x01E2FE, 0x01E2FF, 0x01E4EB, 0x01E4EF, 0x01E4F9, 0x01E8CF,
        0x01E8D6, 0x01E943, 0x01E94A, 0x01E94F, 0x01E959, 0x01E95D, 0x01E95F, 0x01ECAB,
        0x01ECAC, 0x01ECAF, 0x01ECB0, 0x01EFFF, 0x01F0FF, 0x01F10C, 0x01F10F, 0x01F16C,
        0x01F16F, 0x01F1AC, 0x01F1E5, 0x01F1FF, 0x01F384, 0x01F385, 0x01F39B, 0x01F39D,
        0x01F3B4, 0x01F3B6, 0x01F3BB, 0x01F3BC, 0x01F3C1, 0x01F3C4, 0x01F3C6, 0x01F3C7,
        0x01F3C9, 0x01F3CC, 0x01F3FA, 0x01F3FF, 0x01F441, 0x01F443, 0x01F445, 0x01F450,
        0x01F465, 0x01F478, 0x01F47B, 0x01F47C, 0x01F480, 0x01F483, 0x01F484, 0x01F487,
        0x01F48E, 0x01F48F, 0x01F490, 0x01F491, 0x01F49F, 0x01F4A0, 0x01F4A1, 0x01F4A2,
        0x01F4A3, 0x01F4A4, 0x01F4A9, 0x01F4AA, 0x01F4AE, 0x01F4AF, 0x01F4B0, 0x01F4B2,
        0x01F4FF, 0x01F506, 0x01F516, 0x01F524, 0x01F531, 0x01F549, 0x01F573, 0x01F575,
        0x01F579, 0x01F57A, 0x01F58F, 0x01F590, 0x01F594, 0x01F596, 0x01F5D3, 0x01F5DB,
        0x01F5F3, 0x01F5F9, 0x01F644, 0x01F647, 0x01F64A, 0x01F64F, 0x01F675, 0x01F678,
        0x01F67B, 0x01F67F, 0x01F6A2, 0x01F6A3, 0x01F6B3, 0x01F6B6, 0x01F6BF, 0x01F6C0,
        0x01F6CB, 0x01F6CC, 0x01F6FF, 0x01F773, 0x01F77F, 0x01F7D4, 0x01F7FF, 0x01F80B,
        0x01F80F, 0x01F847, 0x01F84F, 0x01F859, 0x01F85F, 0x01F887, 0x01F88F, 0x01F8AD,
        0x01F8FF, 0x01F90B, 0x01F90C, 0x01F90E, 0x01F90F, 0x01F917, 0x01F91F, 0x01F925,
        0x01F926, 0x01F92F, 0x01F939, 0x01F93B, 0x01F93E, 0x01F976, 0x01F977, 0x01F9B4,
        0x01F9B6, 0x01F9B7, 0x01F9B9, 0x01F9BA, 0x01F9BB, 0x01F9CC, 0x01F9CF, 0x01F9D0,
        0x01F9DD, 0x01F9FF, 0x01FA53, 0x01FAC2, 0x01FAC5, 0x01FAEF, 0x01FAF8, 0x01FAFF,
        0x01FBEF, 0x01FBF9, 0x01FBFF, 0x01FFFD, 0x01FFFF, 0x02FFFD, 0x02FFFF, 0x03FFFD,
        0x0E0000, 0x0E0001, 0x0E001F, 0x0E007F, 0x0E00FF, 0x0E01EF, 0x10FFFF,
    ];

    /// <summary>The class of each range of <see cref="RangeEnds"/>, in the same order.</summary>
    private static readonly LineBreakClass[] RangeClasses =
    [
        LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.LF, LineBreakClass.BK, LineBreakClass.CR, LineBreakClass.CM,
        LineBreakClass.SP, LineBreakClass.EX, LineBreakClass.QU, LineBreakClass.AL, LineBreakClass.PR, LineBreakClass.PO,
        LineBreakClass.AL, LineBreakClass.QU, LineBreakClass.OP, LineBreakClass.CP, LineBreakClass.AL, LineBreakClass.PR,
        LineBreakClass.IS, LineBreakClass.HY, LineBreakClass.IS, LineBreakClass.SY, LineBreakClass.NU, LineBreakClass.IS,
        LineBreakClass.AL, LineBreakClass.EX, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.PR, LineBreakClass.CP,
        LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.BA, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.NL, LineBreakClass.CM, LineBreakClass.GL, LineBreakClass.OP, LineBreakClass.PO, LineBreakClass.PR,
        LineBreakClass.AL, LineBreakClass.QU, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.PO,
        LineBreakClass.PR, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.QU, LineBreakClass.AL,
        LineBreakClass.OP, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL,
        LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.GL, LineBreakClass.CM, LineBreakClass.GL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.IS, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.IS, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.PR, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.BA, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.EX, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.HL, LineBreakClass.AL, LineBreakClass.HL,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.IS, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.EX, LineBreakClass.CM, LineBreakClass.EX, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.NU, LineBreakClass.PO, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.EX, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.IS,
        LineBreakClass.EX, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.PR, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.NU, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.BA, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.PR,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.PR, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.PR, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.PR, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.GL, LineBreakClass.BB, LineBreakClass.BA,
        LineBreakClass.GL, LineBreakClass.EX, LineBreakClass.GL, LineBreakClass.AL, LineBreakClass.EX, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA,
        LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.BB, LineBreakClass.BA, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.GL, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.NU, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.JL, LineBreakClass.JV, LineBreakClass.JT,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL,
        LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.BA, LineBreakClass.NS, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.PR, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.EX, LineBreakClass.BA, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.EX, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.GL, LineBreakClass.CM, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.EX, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AK, LineBreakClass.CM, LineBreakClass.VI, LineBreakClass.AK,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.BA, LineBreakClass.ID, LineBreakClass.BA, LineBreakClass.ID,
        LineBreakClass.CM, LineBreakClass.ID, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.AS, LineBreakClass.CM,
        LineBreakClass.VF, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.GL, LineBreakClass.CM,
        LineBreakClass.GL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.GL, LineBreakClass.BA, LineBreakClass.ZW, LineBreakClass.CM, LineBreakClass.ZWJ, LineBreakClass.CM,
        LineBreakClass.BA, LineBreakClass.GL, LineBreakClass.BA, LineBreakClass.B2, LineBreakClass.AL, LineBreakClass.QU,
        LineBreakClass.OP, LineBreakClass.QU, LineBreakClass.OP, LineBreakClass.QU, LineBreakClass.AL, LineBreakClass.IN,
        LineBreakClass.BA, LineBreakClass.BK, LineBreakClass.CM, LineBreakClass.GL, LineBreakClass.PO, LineBreakClass.AL,
        LineBreakClass.QU, LineBreakClass.AL, LineBreakClass.NS, LineBreakClass.AL, LineBreakClass.IS, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.NS, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.PO, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.WJ, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL,
        LineBreakClass.PR, LineBreakClass.PO, LineBreakClass.PR, LineBreakClass.PO, LineBreakClass.PR, LineBreakClass.PO,
        LineBreakClass.PR, LineBreakClass.PO, LineBreakClass.PR, LineBreakClass.PO, LineBreakClass.PR, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.PR,
        LineBreakClass.AL, LineBreakClass.PR, LineBreakClass.AL, LineBreakClass.IN, LineBreakClass.AL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.AL,
        LineBreakClass.QU, LineBreakClass.AL, LineBreakClass.EX, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.EX, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.EX, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.QU, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.OP, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.QU, LineBreakClass.AL, LineBreakClass.QU, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.BA, LineBreakClass.EX, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.B2, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.OP,
        LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL,
        LineBreakClass.EX, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.BA, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.NS, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.CM, LineBreakClass.ID,
        LineBreakClass.CM, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.NS,
        LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS,
        LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS,
        LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS,
        LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.NS, LineBreakClass.ID,
        LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID,
        LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID,
        LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID,
        LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.EX, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.EX, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.JL, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AK, LineBreakClass.CM,
        LineBreakClass.VI, LineBreakClass.ID, LineBreakClass.BA, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.AS, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.H2, LineBreakClass.H3,
        LineBreakClass.H2, LineBreakClass.H3, LineBreakClass.AL, LineBreakClass.JV, LineBreakClass.AL, LineBreakClass.JT,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.HL, LineBreakClass.CM, LineBreakClass.HL,
        LineBreakClass.AL, LineBreakClass.HL, LineBreakClass.AL, LineBreakClass.HL, LineBreakClass.AL, LineBreakClass.HL,
        LineBreakClass.AL, LineBreakClass.HL, LineBreakClass.AL, LineBreakClass.HL, LineBreakClass.AL, LineBreakClass.HL,
        LineBreakClass.AL, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.IS, LineBreakClass.CL, LineBreakClass.IS, LineBreakClass.EX, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.IN, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.ID, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.ID, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.NS,
        LineBreakClass.EX, LineBreakClass.ID, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.PR,
        LineBreakClass.PO, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.WJ, LineBreakClass.AL, LineBreakClass.EX,
        LineBreakClass.ID, LineBreakClass.PR, LineBreakClass.PO, LineBreakClass.ID, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.ID, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.NS,
        LineBreakClass.ID, LineBreakClass.EX, LineBreakClass.ID, LineBreakClass.OP, LineBreakClass.ID, LineBreakClass.CL,
        LineBreakClass.ID, LineBreakClass.OP, LineBreakClass.ID, LineBreakClass.CL, LineBreakClass.ID, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.NS,
        LineBreakClass.ID, LineBreakClass.NS, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.PO, LineBreakClass.PR, LineBreakClass.ID, LineBreakClass.PR, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.CB, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL,
        LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL,
        LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.IN,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AP,
        LineBreakClass.AK, LineBreakClass.CM, LineBreakClass.VI, LineBreakClass.BA, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AS, LineBreakClass.CM, LineBreakClass.AK, LineBreakClass.CM, LineBreakClass.AK,
        LineBreakClass.AL, LineBreakClass.GL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.NU, LineBreakClass.BA, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.NU, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.AK, LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.AL,
        LineBreakClass.AK, LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.VI, LineBreakClass.AL, LineBreakClass.AS, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AS, LineBreakClass.AK, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BB, LineBreakClass.BA, LineBreakClass.EX, LineBreakClass.AL,
        LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.AL, LineBreakClass.AK,
        LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.VI, LineBreakClass.AP, LineBreakClass.CM,
        LineBreakClass.AP, LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.BB, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.BB, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL,
        LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.BB, LineBreakClass.EX, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.AS,
        LineBreakClass.BA, LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AP,
        LineBreakClass.CM, LineBreakClass.AK, LineBreakClass.AL, LineBreakClass.AK, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.VI, LineBreakClass.BA, LineBreakClass.ID, LineBreakClass.AS, LineBreakClass.AL,
        LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.OP,
        LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.CL,
        LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.GL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.GL,
        LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.CL, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.BA,
        LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NS,
        LineBreakClass.GL, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.NS, LineBreakClass.AL, LineBreakClass.NS, LineBreakClass.AL, LineBreakClass.NS, LineBreakClass.AL,
        LineBreakClass.NS, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.BA,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.BA, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.PR,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL,
        LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.NU, LineBreakClass.AL, LineBreakClass.OP, LineBreakClass.AL,
        LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.PO, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.RI,
        LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB,
        LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EM, LineBreakClass.ID, LineBreakClass.EB,
        LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB,
        LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB,
        LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB,
        LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB,
        LineBreakClass.AL, LineBreakClass.QU, LineBreakClass.NS, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.EB,
        LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL,
        LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.EB, LineBreakClass.ID,
        LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID,
        LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID,
        LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID,
        LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.EB, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.NU,
        LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID, LineBreakClass.AL, LineBreakClass.ID,
        LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM, LineBreakClass.AL, LineBreakClass.CM,
        LineBreakClass.AL,
    ];

    /// <summary>
    /// The <c>OP</c> and <c>CP</c> code points LB30 excludes — those whose East_Asian_Width is
    /// Fullwidth, Wide or Halfwidth.
    /// </summary>
    /// <remarks>
    /// Ascending, disjoint and non-adjoining, over code points only: the class is already known to
    /// the caller, which is why this table does not repeat it.
    /// </remarks>
    private static readonly (int First, int Last)[] EastAsianOpenCloseRanges =
    [
        (0x2329, 0x2329), (0x3008, 0x3008), (0x300A, 0x300A), (0x300C, 0x300C),
        (0x300E, 0x300E), (0x3010, 0x3010), (0x3014, 0x3014), (0x3016, 0x3016),
        (0x3018, 0x3018), (0x301A, 0x301A), (0x301D, 0x301D), (0xFE17, 0xFE17),
        (0xFE35, 0xFE35), (0xFE37, 0xFE37), (0xFE39, 0xFE39), (0xFE3B, 0xFE3B),
        (0xFE3D, 0xFE3D), (0xFE3F, 0xFE3F), (0xFE41, 0xFE41), (0xFE43, 0xFE43),
        (0xFE47, 0xFE47), (0xFE59, 0xFE59), (0xFE5B, 0xFE5B), (0xFE5D, 0xFE5D),
        (0xFF08, 0xFF08), (0xFF3B, 0xFF3B), (0xFF5B, 0xFF5B), (0xFF5F, 0xFF5F),
        (0xFF62, 0xFF62),
    ];

    /// <summary>
    /// LB30b's second operand: code points that are <c>Extended_Pictographic</c> and unassigned
    /// (General_Category <c>Cn</c>) — the reserved slots inside the emoji blocks, which a future
    /// Unicode version is expected to fill with emoji bases.
    /// </summary>
    private static readonly (int First, int Last)[] UnassignedPictographicRanges =
    [
        (0x1F02C, 0x1F02F), (0x1F094, 0x1F09F), (0x1F0AF, 0x1F0B0), (0x1F0C0, 0x1F0C0),
        (0x1F0D0, 0x1F0D0), (0x1F0F6, 0x1F0FF), (0x1F1AE, 0x1F1E5), (0x1F203, 0x1F20F),
        (0x1F23C, 0x1F23F), (0x1F249, 0x1F24F), (0x1F252, 0x1F25F), (0x1F266, 0x1F2FF),
        (0x1F6D8, 0x1F6DB), (0x1F6ED, 0x1F6EF), (0x1F6FD, 0x1F6FF), (0x1F777, 0x1F77A),
        (0x1F7DA, 0x1F7DF), (0x1F7EC, 0x1F7EF), (0x1F7F1, 0x1F7FF), (0x1F80C, 0x1F80F),
        (0x1F848, 0x1F84F), (0x1F85A, 0x1F85F), (0x1F888, 0x1F88F), (0x1F8AE, 0x1F8AF),
        (0x1F8B2, 0x1F8FF), (0x1FA54, 0x1FA5F), (0x1FA6E, 0x1FA6F), (0x1FA7D, 0x1FA7F),
        (0x1FA89, 0x1FA8F), (0x1FABE, 0x1FABE), (0x1FAC6, 0x1FACD), (0x1FADC, 0x1FADF),
        (0x1FAE9, 0x1FAEF), (0x1FAF9, 0x1FAFF), (0x1FC00, 0x1FFFD),
    ];

    /// <summary>LB15a's operand: the <c>QU</c> code points whose General_Category is <c>Pi</c>.</summary>
    private static readonly int[] InitialQuotationMarks =
    [
        0x00AB, 0x2018, 0x201B, 0x201C, 0x201F, 0x2039,
        0x2E02, 0x2E04, 0x2E09, 0x2E0C, 0x2E1C, 0x2E20,
    ];

    /// <summary>LB15b's operand: the <c>QU</c> code points whose General_Category is <c>Pf</c>.</summary>
    private static readonly int[] FinalQuotationMarks =
    [
        0x00BB, 0x2019, 0x201D, 0x203A, 0x2E03, 0x2E05,
        0x2E0A, 0x2E0D, 0x2E1D, 0x2E21,
    ];

    /// <summary>
    /// The code points whose <c>Line_Break</c> was <c>SA</c> before LB1, each with the UCD
    /// <c>Script</c> value of the range it falls in — 758 code points, 36 ranges, nine scripts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two files rather than one: the extent is <c>LineBreak.txt</c>'s own <c>SA</c> listing, and
    /// the name beside it is <c>Scripts.txt</c>'s. Cutting the ranges at every script change is
    /// what lets the lookup answer with a name at all, and it is why two of them adjoin —
    /// U+AA60..U+AA7F is Myanmar Extended-A and U+AA80 begins Tai Viet, so the pair is one run of
    /// <c>SA</c> and two rows here.
    /// </para>
    /// <para>
    /// Ascending and disjoint, over code points and a name: unlike the three tables above, this one
    /// does not refine a class the caller already has — <see cref="Of"/> has already resolved these
    /// code points to <c>AL</c> or <c>CM</c>, which is the whole reason the table exists.
    /// </para>
    /// </remarks>
    private static readonly (int First, int Last, string Script)[] DictionaryScriptRanges =
    [
        (0xE01, 0xE3A, "Thai"),
        (0xE40, 0xE4E, "Thai"),
        (0xE81, 0xE82, "Lao"),
        (0xE84, 0xE84, "Lao"),
        (0xE86, 0xE8A, "Lao"),
        (0xE8C, 0xEA3, "Lao"),
        (0xEA5, 0xEA5, "Lao"),
        (0xEA7, 0xEBD, "Lao"),
        (0xEC0, 0xEC4, "Lao"),
        (0xEC6, 0xEC6, "Lao"),
        (0xEC8, 0xECE, "Lao"),
        (0xEDC, 0xEDF, "Lao"),
        (0x1000, 0x103F, "Myanmar"),
        (0x1050, 0x108F, "Myanmar"),
        (0x109A, 0x109F, "Myanmar"),
        (0x1780, 0x17D3, "Khmer"),
        (0x17D7, 0x17D7, "Khmer"),
        (0x17DC, 0x17DD, "Khmer"),
        (0x1950, 0x196D, "Tai_Le"),
        (0x1970, 0x1974, "Tai_Le"),
        (0x1980, 0x19AB, "New_Tai_Lue"),
        (0x19B0, 0x19C9, "New_Tai_Lue"),
        (0x19DA, 0x19DA, "New_Tai_Lue"),
        (0x19DE, 0x19DF, "New_Tai_Lue"),
        (0x1A20, 0x1A5E, "Tai_Tham"),
        (0x1A60, 0x1A7C, "Tai_Tham"),
        (0x1AA0, 0x1AAD, "Tai_Tham"),
        (0xA9E0, 0xA9EF, "Myanmar"),
        (0xA9FA, 0xA9FE, "Myanmar"),
        (0xAA60, 0xAA7F, "Myanmar"),
        (0xAA80, 0xAAC2, "Tai_Viet"),
        (0xAADB, 0xAADF, "Tai_Viet"),
        (0x11700, 0x1171A, "Ahom"),
        (0x1171D, 0x1172B, "Ahom"),
        (0x1173A, 0x1173B, "Ahom"),
        (0x1173F, 0x11746, "Ahom"),
    ];

    /// <summary>
    /// The resolved <c>Line_Break</c> class of one code point.
    /// </summary>
    /// <param name="codePoint">
    /// A Unicode scalar value, or the value of an unpaired surrogate — the table covers the
    /// surrogate range too, as <c>AL</c>, because LB1 resolves <c>SG</c> there and a cell holding a
    /// lone surrogate still has to be laid out (FS-06 §6.1 filters no such thing).
    /// </param>
    /// <returns>The class; never one of the six LB1 resolves away, except <c>CB</c>.</returns>
    internal static LineBreakClass Of(int codePoint)
    {
        int index = Array.BinarySearch(RangeEnds, codePoint);
        return RangeClasses[index >= 0 ? index : ~index];
    }

    /// <summary>Whether LB30 excludes this <c>OP</c>/<c>CP</c> code point from its rule.</summary>
    /// <param name="codePoint">The code point, whose class the caller has already found to be OP or CP.</param>
    /// <returns><c>true</c> when its East_Asian_Width is Fullwidth, Wide or Halfwidth.</returns>
    internal static bool IsEastAsianOpenOrClose(int codePoint) =>
        Contains(EastAsianOpenCloseRanges, codePoint);

    /// <summary>Whether LB30b's second clause matches this code point.</summary>
    /// <param name="codePoint">Any code point.</param>
    /// <returns><c>true</c> when it is Extended_Pictographic and unassigned.</returns>
    internal static bool IsUnassignedPictographic(int codePoint) =>
        Contains(UnassignedPictographicRanges, codePoint);

    /// <summary>Whether LB15a's <c>[\p{Pi}&amp;QU]</c> matches this code point.</summary>
    /// <param name="codePoint">The code point, whose class the caller has already found to be QU.</param>
    /// <returns><c>true</c> for an initial quotation mark.</returns>
    internal static bool IsInitialQuotation(int codePoint) =>
        Array.BinarySearch(InitialQuotationMarks, codePoint) >= 0;

    /// <summary>Whether LB15b's <c>[\p{Pf}&amp;QU]</c> matches this code point.</summary>
    /// <param name="codePoint">The code point, whose class the caller has already found to be QU.</param>
    /// <returns><c>true</c> for a final quotation mark.</returns>
    internal static bool IsFinalQuotation(int codePoint) =>
        Array.BinarySearch(FinalQuotationMarks, codePoint) >= 0;

    /// <summary>
    /// The script whose dictionary UAX&#160;#14 leaves this code point's breaking to, if any.
    /// </summary>
    /// <param name="codePoint">Any code point.</param>
    /// <returns>
    /// The UCD <c>Script</c> value — <c>Thai</c>, <c>Myanmar</c>, <c>Tai_Tham</c> and their six
    /// neighbours — when the code point's <c>Line_Break</c> was <c>SA</c> before LB1 resolved it;
    /// <c>null</c> otherwise, which is every code point whose breaking this engine gets right.
    /// </returns>
    /// <remarks>
    /// Asked of the character, not of the class: <see cref="Of"/> has already answered <c>AL</c> or
    /// <c>CM</c> for exactly these code points, so a caller holding the class alone cannot tell
    /// them from a letter. That is what FS-06 §12's <c>approximated</c> entry is about.
    /// </remarks>
    internal static string? DictionaryScript(int codePoint)
    {
        int low = 0;
        int high = DictionaryScriptRanges.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            (int first, int last, string script) = DictionaryScriptRanges[middle];
            if (codePoint < first)
            {
                high = middle - 1;
            }
            else if (codePoint > last)
            {
                low = middle + 1;
            }
            else
            {
                return script;
            }
        }

        return null;
    }

    private static bool Contains((int First, int Last)[] ranges, int codePoint)
    {
        int low = 0;
        int high = ranges.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            (int first, int last) = ranges[middle];
            if (codePoint < first)
            {
                high = middle - 1;
            }
            else if (codePoint > last)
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
