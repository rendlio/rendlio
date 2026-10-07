namespace Rendlio.Model;

/// <summary>
/// One <c>fonts/font</c> record (FS-01 §6.4) — the font <em>request</em> a workbook states, with
/// its colour already resolved through §6.7's ladder and nothing else added.
/// </summary>
/// <remarks>
/// <para><b>A request, not a resolved font.</b> §6.4 is explicit that "font resolution to physical
/// fonts is owned by <c>Rendlio.Text</c> (W5xxx codes there); FS-01 stores the request verbatim
/// plus resolved colour". So <see cref="Name"/> is the typeface the file asked for — no
/// substitution, no fallback chain, no metrics — and <see cref="Family"/> and <see cref="Charset"/>
/// are carried unread because §6.4 keeps them "for fallback hints" that the text module spends at
/// its own stage.</para>
/// <para><b>Nullable means "the file states none".</b> <see cref="Name"/>, <see cref="SizePt"/>,
/// <see cref="Color"/>, <see cref="Family"/>, <see cref="Charset"/> and <see cref="Scheme"/> are
/// nullable for that reason and no other — unlike <see cref="RunProperties"/>, where null means
/// "inherit", a font record inherits from nothing. §6.2 removed every inheritance path when
/// OPEN-1 was resolved, so a font record is the whole answer for the cells that name it. The
/// toggles are not nullable: an absent <c>b</c> is not bold, an absent <c>u</c> is
/// <see cref="UnderlineKind.None"/>, an absent <c>vertAlign</c> is
/// <see cref="VertAlignKind.Baseline"/>, and the record states so.</para>
/// <para>A missing <see cref="Color"/> is <b>not</b> §6.7's context default. Rule 5 substitutes
/// <c>FF000000</c> for a <c>color</c> <em>element</em> that resolves to nothing; a font that writes
/// no <c>color</c> element at all had nothing to resolve, and the distinction is what lets the
/// compat report say whether the file stated a colour. The text default is the same
/// <c>FF000000</c>, so a consumer loses nothing by applying it (§6.7 rule 1).</para>
/// </remarks>
/// <param name="Name">
/// <c>name/@val</c> — or the theme typeface <see cref="Scheme"/> selected. §6.4: "a
/// <c>scheme</c> value replaces the typeface with the theme <c>fontScheme</c> major/minor
/// <b>latin</b> typeface at model build", so a font carrying both keeps the scheme's face here and
/// records which scheme it came from in <see cref="Scheme"/>. East-asian and complex-script theme
/// faces are the text module's at M5 and are never selected here.
/// </param>
/// <param name="SizePt"><c>sz/@val</c>, in points (FS-00 §6's unit everywhere).</param>
/// <param name="Bold"><c>b</c>.</param>
/// <param name="Italic"><c>i</c>.</param>
/// <param name="Underline"><c>u</c> — <see cref="UnderlineKind.None"/> when the element is absent.</param>
/// <param name="Strike"><c>strike</c>.</param>
/// <param name="VertAlign">
/// <c>vertAlign/@val</c> — <see cref="VertAlignKind.Baseline"/> when the element is absent.
/// </param>
/// <param name="Color">
/// <c>color</c>, already resolved to opaque sRGB through §6.7's ladder, or <see langword="null"/>
/// when the record states no <c>color</c> element. The model never holds an unresolved reference.
/// </param>
/// <param name="Family">
/// <c>family/@val</c>. §6.4 keeps it "for fallback hints" and FS-01 reads nothing into it; the
/// number is the file's own.
/// </param>
/// <param name="Charset">
/// <c>charset/@val</c>, kept for the same reason and equally uninterpreted here.
/// </param>
/// <param name="Scheme">
/// <c>scheme/@val</c>, kept alongside the typeface it produced. Reporting and the text module's
/// fallback hints both need to know a face came from the theme rather than from the file, and a
/// <c>scheme</c> whose theme declares no face for the slot leaves <see cref="Name"/> as written
/// while still recording the request (FS-01 OPEN-30).
/// </param>
public sealed record FontRecord(
    string? Name,
    double? SizePt,
    bool Bold,
    bool Italic,
    UnderlineKind Underline,
    bool Strike,
    VertAlignKind VertAlign,
    Rgba? Color,
    int? Family,
    int? Charset,
    FontScheme? Scheme)
{
    /// <summary>
    /// The record a <c>font</c> element stating nothing is, and the font slot of FS-01 §6.1's
    /// synthetic defaults: no typeface, no size, no colour, every toggle off.
    /// </summary>
    /// <remarks>
    /// <b>No typeface and no size are invented.</b> §6.1 gives a workbook with no
    /// <c>styles.xml</c> "xf 0 = General/default font/no fill/no border" and names neither a face
    /// nor a size for that default font; picking one would be guessing at Excel's built-in
    /// workbook font, which CONTRIBUTING.md's first hard rule forbids. What a font request with no face
    /// resolves to physically is <c>Rendlio.Text</c>'s question, under its own W5xxx codes (§6.4).
    /// </remarks>
    public static FontRecord Default { get; } = new(
        Name: null,
        SizePt: null,
        Bold: false,
        Italic: false,
        UnderlineKind.None,
        Strike: false,
        VertAlignKind.Baseline,
        Color: null,
        Family: null,
        Charset: null,
        Scheme: null);
}
