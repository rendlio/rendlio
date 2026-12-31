namespace Rendlio.Text;

/// <summary>
/// The <c>hhea</c>, <c>OS/2</c> and <c>post</c> fields FS-06 §5 builds <see cref="FontMetrics"/>
/// from, in font design units, exactly as the tables state them.
/// </summary>
/// <remarks>
/// <para>
/// This half does no arithmetic and applies none of §5's precedence: it reads the numbers and
/// says which of them the font actually declared. The precedence — "hhea wins", the
/// <c>usWinAscent</c>/<c>usWinDescent</c> fallback, the 0.7/0.5 em cap- and x-height defaults — is
/// FS-06 §5's rule and lives in <see cref="FontMeasurement.ReadMetrics"/>, where it can be read
/// against the FS sentence by sentence. Two readers of the same tables would eventually disagree
/// about them; a reader and a rule cannot.
/// </para>
/// <para>
/// All three tables are required. That is not this reader's rule: <c>hhea</c>, <c>OS/2</c> and
/// <c>post</c> are three of the nine tables the OpenType specification requires every font to
/// carry, and FS-06 §5 names all three as sources. A font missing one cannot supply §5's values at
/// all, so it is refused the way FS-06 §4 refuses a font whose tables cannot be read — and FS-06 §1
/// step 1 is the boundary that turns that into W5007 and skips the file.
/// </para>
/// <para>
/// <b><c>sCapHeight</c> and <c>sxHeight</c> are the one exception, and deliberately.</b> They were
/// added in <c>OS/2</c> version 2, so a version 0 or 1 table does not have them — the fields are
/// absent rather than wrong, and a version 1 table is an ordinary, valid font. Refusing those fonts
/// would make §5 unreadable for a whole class of them over two values §5 itself supplies a fallback
/// for. So an absent field is reported as zero, which routes it into §5's stated "fall back to
/// 0.7/0.5 em if zero" clause. A table that <em>claims</em> version 2 or above and is then too short
/// to hold them is malformed rather than old, and is refused.
/// </para>
/// </remarks>
internal readonly struct SfntDesignMetrics
{
    /// <summary>Offset of <c>ascender</c> within <c>hhea</c>.</summary>
    private const int HheaAscenderOffset = 4;

    /// <summary>Offset of <c>descender</c> within <c>hhea</c>.</summary>
    private const int HheaDescenderOffset = 6;

    /// <summary>Offset of <c>lineGap</c> within <c>hhea</c>.</summary>
    private const int HheaLineGapOffset = 8;

    /// <summary>Offset of <c>version</c> within <c>OS/2</c> — its first field.</summary>
    private const int Os2VersionOffset = 0;

    /// <summary>Offset of <c>yStrikeoutSize</c> within <c>OS/2</c>.</summary>
    private const int Os2StrikeoutSizeOffset = 26;

    /// <summary>Offset of <c>yStrikeoutPosition</c> within <c>OS/2</c>.</summary>
    private const int Os2StrikeoutPositionOffset = 28;

    /// <summary>Offset of <c>fsSelection</c> within <c>OS/2</c>.</summary>
    private const int Os2SelectionOffset = 62;

    /// <summary><c>fsSelection</c> bit 7, <c>USE_TYPO_METRICS</c>.</summary>
    private const int SelectionUsesTypographic = 0x0080;

    /// <summary>Offset of <c>sTypoAscender</c> within <c>OS/2</c>.</summary>
    private const int Os2TypographicAscenderOffset = 68;

    /// <summary>Offset of <c>sTypoDescender</c> within <c>OS/2</c>.</summary>
    private const int Os2TypographicDescenderOffset = 70;

    /// <summary>Offset of <c>sTypoLineGap</c> within <c>OS/2</c>.</summary>
    private const int Os2TypographicLineGapOffset = 72;

    /// <summary>Offset of <c>usWinAscent</c> within <c>OS/2</c>.</summary>
    private const int Os2WindowsAscentOffset = 74;

    /// <summary>Offset of <c>usWinDescent</c> within <c>OS/2</c>.</summary>
    private const int Os2WindowsDescentOffset = 76;

    /// <summary>Offset of <c>ulCodePageRange1</c> within <c>OS/2</c>. Present from version 1.</summary>
    private const int Os2CodePagesOffset = 78;

    /// <summary>Bits 17 to 20 of <c>ulCodePageRange1</c>: Japanese, simplified Chinese, Korean and traditional Chinese.</summary>
    private const uint EastAsianCodePages = 0x001E0000;

    /// <summary>Offset of <c>sxHeight</c> within <c>OS/2</c>. Present from version 2.</summary>
    private const int Os2XHeightOffset = 86;

    /// <summary>Offset of <c>sCapHeight</c> within <c>OS/2</c>. Present from version 2.</summary>
    private const int Os2CapHeightOffset = 88;

    /// <summary>The first <c>OS/2</c> version that declares <c>sxHeight</c> and <c>sCapHeight</c>.</summary>
    private const int Os2FirstVersionWithHeights = 2;

    /// <summary>Offset of <c>underlinePosition</c> within <c>post</c>.</summary>
    private const int PostUnderlinePositionOffset = 8;

    /// <summary>Offset of <c>underlineThickness</c> within <c>post</c>.</summary>
    private const int PostUnderlineThicknessOffset = 10;

    private SfntDesignMetrics(
        ushort unitsPerEm,
        short hheaAscender,
        short hheaDescender,
        short hheaLineGap,
        ushort windowsAscent,
        ushort windowsDescent,
        bool usesTypographic,
        short typographicAscender,
        short typographicDescender,
        short typographicLineGap,
        bool isEastAsian,
        short capHeight,
        short xHeight,
        short underlinePosition,
        short underlineThickness,
        short strikeoutPosition,
        short strikeoutSize)
    {
        UnitsPerEm = unitsPerEm;
        HheaAscender = hheaAscender;
        HheaDescender = hheaDescender;
        HheaLineGap = hheaLineGap;
        WindowsAscent = windowsAscent;
        WindowsDescent = windowsDescent;
        UsesTypographic = usesTypographic;
        TypographicAscender = typographicAscender;
        TypographicDescender = typographicDescender;
        TypographicLineGap = typographicLineGap;
        IsEastAsian = isEastAsian;
        CapHeight = capHeight;
        XHeight = xHeight;
        UnderlinePosition = underlinePosition;
        UnderlineThickness = underlineThickness;
        StrikeoutPosition = strikeoutPosition;
        StrikeoutSize = strikeoutSize;
    }

    /// <summary><c>head.unitsPerEm</c> — the denominator of every ratio in FS-06 §5.</summary>
    internal ushort UnitsPerEm { get; }

    /// <summary><c>hhea.ascender</c>, design units above the baseline.</summary>
    internal short HheaAscender { get; }

    /// <summary><c>hhea.descender</c>, design units below the baseline — negative in a sane font.</summary>
    internal short HheaDescender { get; }

    /// <summary><c>hhea.lineGap</c>, the leading the font asks for between lines.</summary>
    internal short HheaLineGap { get; }

    /// <summary><c>OS/2.usWinAscent</c>, FS-06 §5 rule 2's ascent. Unsigned, so never negative.</summary>
    internal ushort WindowsAscent { get; }

    /// <summary>
    /// <c>OS/2.usWinDescent</c>, FS-06 §5 rule 2's descent. Unsigned and stated as a magnitude, which
    /// is already the sign convention <see cref="FontMetrics.Descent"/> wants.
    /// </summary>
    internal ushort WindowsDescent { get; }

    /// <summary>Whether <c>OS/2.fsSelection</c> asks for the typographic three below in place of the Windows pair.</summary>
    internal bool UsesTypographic { get; }

    /// <summary><c>OS/2.sTypoAscender</c>.</summary>
    internal short TypographicAscender { get; }

    /// <summary><c>OS/2.sTypoDescender</c> — negative in a sane font.</summary>
    internal short TypographicDescender { get; }

    /// <summary><c>OS/2.sTypoLineGap</c>.</summary>
    internal short TypographicLineGap { get; }

    /// <summary>
    /// Whether <c>OS/2.ulCodePageRange1</c> names Japanese, Chinese or Korean. False for a table that is too old, or too
    /// short, to have the field.
    /// </summary>
    internal bool IsEastAsian { get; }

    /// <summary><c>OS/2.sCapHeight</c>, or zero when the table's version predates the field.</summary>
    internal short CapHeight { get; }

    /// <summary><c>OS/2.sxHeight</c>, or zero when the table's version predates the field.</summary>
    internal short XHeight { get; }

    /// <summary><c>post.underlinePosition</c> — negative is below the baseline.</summary>
    internal short UnderlinePosition { get; }

    /// <summary><c>post.underlineThickness</c>.</summary>
    internal short UnderlineThickness { get; }

    /// <summary><c>OS/2.yStrikeoutPosition</c> — positive is above the baseline.</summary>
    internal short StrikeoutPosition { get; }

    /// <summary><c>OS/2.yStrikeoutSize</c>.</summary>
    internal short StrikeoutSize { get; }

    /// <summary>
    /// Reads the design-unit fields of one font.
    /// </summary>
    /// <param name="font">The font to read.</param>
    /// <returns>The fields, as the tables state them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="SfntFormatException">
    /// The font carries no <c>head</c>, <c>hhea</c>, <c>OS/2</c> or <c>post</c> table, declares
    /// <c>head.unitsPerEm</c> as zero, or one of those tables is too short to hold a field FS-06 §5
    /// reads from it.
    /// </exception>
    internal static SfntDesignMetrics Read(SfntFont font)
    {
        ArgumentNullException.ThrowIfNull(font);

        ushort unitsPerEm = font.ReadUnitsPerEm();

        SfntTable hhea = font.GetTable(SfntFont.HheaTag);
        SfntTable os2 = font.GetTable(SfntFont.Os2Tag);
        SfntTable post = font.GetTable(SfntFont.PostTag);

        // Version first: it decides whether the last two reads are fields or past the end of an
        // older table. Read as the unsigned word the format declares, so a hostile 0xFFFF does not
        // arrive here as a negative number that compares below the threshold.
        ushort os2Version = os2.ReadUInt16(Os2VersionOffset);
        bool hasHeights = os2Version >= Os2FirstVersionWithHeights;
        bool hasCodePages = os2Version >= 1 && os2.Length >= Os2CodePagesOffset + sizeof(uint);

        return new SfntDesignMetrics(
            unitsPerEm,
            hhea.ReadInt16(HheaAscenderOffset),
            hhea.ReadInt16(HheaDescenderOffset),
            hhea.ReadInt16(HheaLineGapOffset),
            os2.ReadUInt16(Os2WindowsAscentOffset),
            os2.ReadUInt16(Os2WindowsDescentOffset),
            (os2.ReadUInt16(Os2SelectionOffset) & SelectionUsesTypographic) != 0,
            os2.ReadInt16(Os2TypographicAscenderOffset),
            os2.ReadInt16(Os2TypographicDescenderOffset),
            os2.ReadInt16(Os2TypographicLineGapOffset),
            hasCodePages && (os2.ReadUInt32(Os2CodePagesOffset) & EastAsianCodePages) != 0,
            hasHeights ? os2.ReadInt16(Os2CapHeightOffset) : (short)0,
            hasHeights ? os2.ReadInt16(Os2XHeightOffset) : (short)0,
            post.ReadInt16(PostUnderlinePositionOffset),
            post.ReadInt16(PostUnderlineThicknessOffset),
            os2.ReadInt16(Os2StrikeoutPositionOffset),
            os2.ReadInt16(Os2StrikeoutSizeOffset));
    }
}
