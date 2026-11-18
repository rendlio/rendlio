using System.Globalization;
using System.Text;

namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §9's DocInfo half — specifically the one entry of it PdfSharp will not let an emitter
/// write, and the census of what a conforming DocInfo dictionary may hold.
/// </summary>
/// <remarks>
/// <para>
/// <b>Four of §9's five rows need nothing here.</b> <c>/Title</c>, <c>/Creator</c>,
/// <c>/CreationDate</c> and <c>/ModDate</c> are set from <see cref="PdfDocMeta"/> in
/// <see cref="PdfSharpEmitter.BeginDoc"/> and land in the file unchanged — ADR-001 Addendum A arm 4
/// measured all four. <c>/Producer</c> is the exception and arm 4 measured that too: "<b>never
/// ours.</b> Set it to <c>Rendlio Sheets 0.0.0</c> and the file carries
/// <c>PDFsharp 6.2.0 (Original: Rendlio Sheets 0.0.0)</c>; leave it unset and it carries
/// <c>PDFsharp 6.2.0</c>." The library reserves the entry and the public API cannot displace it, so
/// §A.5 assigned the repair to this front together with the missing <c>pdfaid</c>, "because both
/// are the same technique on the same objects". <see cref="PdfSharpEmitter.EndDoc"/> does both,
/// after the save, through <see cref="PdfBytes.ReplaceRange"/>.
/// </para>
/// <para>
/// <b>The whole value is replaced, not patched inside PdfSharp's wrapper.</b> §A.7's arm 7 measured
/// a <em>length-preserving</em> spelling — line continuations two bytes at a time and an octal
/// escape for an odd shortfall — and recorded its own limit: "one witness, not two", the value read
/// back only by PdfSharp's own tokenizer. This front's acceptance bar for §7 is a second reader
/// (veraPDF), so the escapes would be shipped to a parser that had never seen them. Writing the
/// literal plainly and moving the xref costs one already-needed mechanism and produces bytes any
/// reader parses without a continuation rule; arm 7's route stays measured and unused.
/// </para>
/// <para>
/// <b>Subject, Keywords and Author are absent because nothing can write them.</b> FS-07 §9's last
/// row makes them never emitted. <see cref="PdfDocMeta"/> has no member that holds one,
/// <see cref="PdfSharpEmitter.BeginDoc"/> sets no such key, and PdfSharp adds none of its own —
/// so the absence is structural rather than maintained. <see cref="NeverEmitted"/> is that list as
/// data, for the assertion that walks a produced file.
/// </para>
/// </remarks>
internal static class PdfDocInfo
{
    /// <summary>The DocInfo key FS-07 §9's Producer row names.</summary>
    internal const string ProducerKey = "/Producer";

    /// <summary>
    /// The three DocInfo keys FS-07 §9's last row makes never emitted, under ISO 32000-1 table
    /// 317's spellings.
    /// </summary>
    /// <remarks>
    /// <c>Author</c> is ISO 32000-1's name for what §9's row calls Author; the other two are
    /// spelled the same in both. Held as data so the assertion over a produced document is the same
    /// list this type documents, rather than a second one written beside it.
    /// </remarks>
    internal static readonly IReadOnlyList<string> NeverEmitted = ["/Subject", "/Keywords", "/Author"];

    /// <summary>
    /// One <c>/Producer</c> value as the bytes of a PDF literal string, parentheses included.
    /// </summary>
    /// <param name="producer">FS-07 §9's Producer — <c>Rendlio Sheets &lt;semver&gt;</c>.</param>
    /// <returns>The literal, e.g. <c>(Rendlio Sheets 1.0.0)</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="producer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="producer"/> carries a character outside printable ASCII — see the remarks.
    /// </exception>
    /// <remarks>
    /// <para>
    /// ISO 32000-1 §7.3.4.2 needs <c>\</c>, <c>(</c> and <c>)</c> escaped inside a literal string
    /// and nothing else; all three are escaped here although FS-07 §9's value contains none, so the
    /// rule is a property of the writer rather than of the one string it is used on today.
    /// </para>
    /// <para>
    /// <b>Anything outside printable ASCII is refused rather than encoded.</b> A PDF text string
    /// carrying a character outside PDFDocEncoding has to be written as UTF-16BE behind a byte-order
    /// mark (ISO 32000-1 §7.9.2.2), which is a second spelling of a string and a second thing to get
    /// wrong. FS-07 §9 fixes this value at <c>Rendlio Sheets &lt;semver&gt;</c> — a product name and
    /// a semantic version, both ASCII by construction — so a Producer that needs the other encoding
    /// is a caller that has stopped following §9, and saying so is more use than encoding it. The
    /// title, which genuinely is arbitrary text, is not written here: PdfSharp writes it and this
    /// front leaves it alone.
    /// </para>
    /// </remarks>
    internal static byte[] ProducerLiteral(string producer)
    {
        ArgumentNullException.ThrowIfNull(producer);

        var literal = new StringBuilder("(");
        foreach (char character in producer)
        {
            if (character is < ' ' or > '~')
            {
                throw new InvalidOperationException(
                    "The Producer string carries U+"
                    + ((int)character).ToString("X4", CultureInfo.InvariantCulture)
                    + ", which is outside printable ASCII. FS-07 §9 fixes Producer at "
                    + "'Rendlio Sheets <semver>', and a value outside that repertoire would have to "
                    + "be written as a UTF-16BE text string (ISO 32000-1 §7.9.2.2) — a second "
                    + "spelling this front does not have and does not need.");
            }

            if (character is '\\' or '(' or ')')
            {
                literal.Append('\\');
            }

            literal.Append(character);
        }

        return Encoding.ASCII.GetBytes(literal.Append(')').ToString());
    }
}
