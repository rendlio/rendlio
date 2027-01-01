using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>The three sections FS-03 §11.1 rule 1 switches between.</summary>
internal enum HeaderFooterSection
{
    /// <summary><c>&amp;L</c>: left-aligned at the span's start (§11.4).</summary>
    Left,

    /// <summary><c>&amp;C</c>: centered on the span's midpoint (§11.4); the section a string starts in (§11.1 rule 1).</summary>
    Center,

    /// <summary><c>&amp;R</c>: right-aligned at the span's end (§11.4).</summary>
    Right,
}

/// <summary>FS-03 §11.1 rule 5's seven toggles, each of which flips one bit of the run state.</summary>
internal enum HeaderFooterToggle
{
    /// <summary><c>&amp;B</c>.</summary>
    Bold,

    /// <summary><c>&amp;I</c>.</summary>
    Italic,

    /// <summary><c>&amp;U</c>.</summary>
    Underline,

    /// <summary><c>&amp;E</c> — double underline.</summary>
    DoubleUnderline,

    /// <summary><c>&amp;S</c> — strikethrough.</summary>
    Strikethrough,

    /// <summary><c>&amp;X</c> — superscript; enabling it disables <see cref="Subscript"/> (rule 5).</summary>
    Superscript,

    /// <summary><c>&amp;Y</c> — subscript; enabling it disables <see cref="Superscript"/> (rule 5).</summary>
    Subscript,
}

/// <summary>FS-03 §11.2's field codes.</summary>
internal enum HeaderFooterField
{
    /// <summary><c>&amp;P</c>, <c>&amp;P+n</c>, <c>&amp;P-n</c>: the logical page number, plus the token's offset (§11.3).</summary>
    PageNumber,

    /// <summary><c>&amp;N</c>: the physical page count of the whole document.</summary>
    PageCount,

    /// <summary><c>&amp;D</c>: the current date, FS-02 short-date.</summary>
    Date,

    /// <summary><c>&amp;T</c>: the current time.</summary>
    Time,

    /// <summary><c>&amp;F</c>: the input file name (FS-09 <c>input.fileName</c>).</summary>
    FileName,

    /// <summary><c>&amp;A</c>: the sheet tab name.</summary>
    SheetName,

    /// <summary><c>&amp;Z</c>: the file path — M4; expands empty with W3020 until then.</summary>
    Path,

    /// <summary><c>&amp;G</c>: the picture the sheet's VML part holds for this place (FS-03 §11.5).</summary>
    Picture,
}

/// <summary>
/// One token of a tokenised header or footer section (FS-03 §11.1). A closed hierarchy: the eight
/// records below are every kind §11.1's nine rules produce, so a consumer can switch over them
/// exhaustively.
/// </summary>
internal abstract record HeaderFooterToken
{
    private protected HeaderFooterToken()
    {
    }

    /// <summary>Whether the token puts something into its section, a line break included, and not only changes the style of what follows.</summary>
    internal bool Writes => this is HeaderFooterTextToken or HeaderFooterFieldToken or HeaderFooterPictureToken or HeaderFooterLineBreakToken;
}

/// <summary>Literal characters, after §11.1's escapes were resolved. Never empty and never holds a LF.</summary>
/// <param name="Text">The characters.</param>
internal sealed record HeaderFooterTextToken(string Text) : HeaderFooterToken;

/// <summary>§11.1 rule 9: a literal LF or CR inside a section, which is a line break.</summary>
internal sealed record HeaderFooterLineBreakToken : HeaderFooterToken
{
    /// <summary>The one instance: the token carries nothing.</summary>
    internal static HeaderFooterLineBreakToken Instance { get; } = new();
}

/// <summary>§11.1 rule 3: <c>&amp;"Family,Style"</c>.</summary>
/// <param name="Family">
/// The family as the string spells it, or <see langword="null"/> for an empty one, which is the default
/// family, the grid font's (§11.4). <c>-</c> and <c>+</c> stand for the theme's two typefaces until
/// <see cref="HeaderFooterResolution"/> has resolved them.
/// </param>
/// <param name="Bold">Whether the style is <c>Bold</c> or <c>Bold Italic</c>.</param>
/// <param name="Italic">Whether the style is <c>Italic</c> or <c>Bold Italic</c>.</param>
internal sealed record HeaderFooterFontToken(string? Family, bool Bold, bool Italic) : HeaderFooterToken
{
    /// <summary>Whether the string asked for a typeface of the theme and not for one by its name.</summary>
    internal bool OfTheme { get; init; }
}

/// <summary>§11.1 rule 4: <c>&amp;</c> + 1–3 digits, already clamped to 1–409.</summary>
/// <param name="SizePt">The size in points.</param>
internal sealed record HeaderFooterSizeToken(int SizePt) : HeaderFooterToken;

/// <summary>§11.1 rule 5: one toggle, which flips its bit of the run state.</summary>
/// <param name="Toggle">Which bit.</param>
internal sealed record HeaderFooterToggleToken(HeaderFooterToggle Toggle) : HeaderFooterToken;

/// <summary>§11.1 rule 6: <c>&amp;K</c> + six hex digits, an sRGB text colour.</summary>
/// <param name="Color">The colour, opaque.</param>
internal sealed record HeaderFooterColorToken(Rgba Color) : HeaderFooterToken;

/// <summary>§11.1 rule 6: <c>&amp;K</c> + a theme colour's number and tint, <c>&amp;K04-024</c>.</summary>
/// <param name="Theme">The number, as a cell's <c>@theme</c> counts: 0 is the light background, 4 the first accent.</param>
/// <param name="TintPercent">How much lighter, or below zero how much darker, from −100 to 100.</param>
internal sealed record HeaderFooterThemeColorToken(int Theme, int TintPercent) : HeaderFooterToken;

/// <summary>§11.5: a <c>&amp;G</c> whose section has a picture; what <see cref="HeaderFooterResolution"/> makes of the code.</summary>
/// <param name="Picture">The picture.</param>
/// <param name="Plan">What is drawn for it, or <see langword="null"/> when its room stays empty.</param>
internal sealed record HeaderFooterPictureToken(HeaderFooterPicture Picture, PictureFramePlan? Plan) : HeaderFooterToken;

/// <summary>§11.2: one field code.</summary>
/// <param name="Field">Which code.</param>
/// <param name="Offset">
/// For <see cref="HeaderFooterField.PageNumber"/>, the <c>±n</c> of <c>&amp;P+n</c>/<c>&amp;P-n</c>;
/// zero for a bare <c>&amp;P</c> and for every other field.
/// </param>
internal sealed record HeaderFooterFieldToken(HeaderFooterField Field, int Offset = 0) : HeaderFooterToken;

/// <summary>
/// One header or footer string after FS-03 §11.1's tokenizer: three token streams, one per section.
/// </summary>
/// <remarks>
/// <para>
/// §11.1 rule 1 makes the section the unit the tokenizer fills — a marker switches the current
/// section and "later repeats of a marker append to that section" — so a string is three streams
/// and not one stream with markers in it. Everything downstream (§11.4's geometry, and the run state
/// the toggles flip) is therefore per section: a section's stream is the concatenation of every
/// piece the string gave it, in string order, and a toggle in one stream is not in another. That
/// reading is FS-03 <b>OPEN-37</b>'s implemented arm.
/// </para>
/// <para>
/// A stream may be empty. A string with no content at all — the empty string §11.3 calls "no
/// header/footer", or one made only of markers — tokenises to three empty streams, and
/// <see cref="IsEmpty"/> says so.
/// </para>
/// </remarks>
/// <param name="Left">The <c>&amp;L</c> section's tokens, in order.</param>
/// <param name="Center">The <c>&amp;C</c> section's tokens — also the tokens before any marker.</param>
/// <param name="Right">The <c>&amp;R</c> section's tokens.</param>
internal sealed record TokenizedHeaderFooter(
    IReadOnlyList<HeaderFooterToken> Left,
    IReadOnlyList<HeaderFooterToken> Center,
    IReadOnlyList<HeaderFooterToken> Right)
{
    /// <summary>The tokenisation of the empty string: three empty streams.</summary>
    internal static TokenizedHeaderFooter Empty { get; } = new([], [], []);

    /// <summary>
    /// The sections that the string writes something in (<see cref="HeaderFooterToken.Writes"/>), in the order in which it
    /// does: it need not be left, centre, right. A section of codes alone is not among them.
    /// </summary>
    internal IReadOnlyList<HeaderFooterSection> Order { get; init; } = [];

    /// <summary>Whether every section is empty — nothing to lay out.</summary>
    internal bool IsEmpty => Left.Count == 0 && Center.Count == 0 && Right.Count == 0;

    /// <summary>One section's stream.</summary>
    /// <param name="section">The section.</param>
    /// <returns>Its tokens.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="section"/> is not one of the three.</exception>
    internal IReadOnlyList<HeaderFooterToken> Of(HeaderFooterSection section) => section switch
    {
        HeaderFooterSection.Left => Left,
        HeaderFooterSection.Center => Center,
        HeaderFooterSection.Right => Right,
        _ => throw new ArgumentOutOfRangeException(nameof(section), section, "Not one of FS-03 §11.1's three sections."),
    };
}
