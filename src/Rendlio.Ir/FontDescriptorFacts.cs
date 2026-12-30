namespace Rendlio.Ir;

/// <summary>
/// What a PDF font descriptor states about the font program beside it (ISO 32000-1 §9.8, table 122),
/// as the face itself states it: in design units, over the <c>unitsPerEm</c> that travels with it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Who fills it and who reads it.</b> FS-06 §11.6 reads the numbers out of the font and hands them to
/// FS-07 §4, which writes them. It lives here because <c>Rendlio.Render.Pdf</c> may not reference
/// <c>Rendlio.Text</c> (FS-07 §1) and may not read a font table of its own: the same home, for the same
/// reason, as <see cref="SyntheticStyle"/>.
/// </para>
/// <para>
/// <b>It is not in the IR.</b> FS-08 §2 rule 4 freezes the §3 type set, and none of this changes what a
/// page looks like. A viewer reads it to place a selection, to order lines of text that is copied, and
/// to choose a stand-in when it cannot use the program itself.
/// </para>
/// </remarks>
/// <param name="IsCff">
/// Whether the program's outlines are charstrings in a <c>CFF&#160;</c> table rather than <c>glyf</c>
/// records. It decides which kind of CIDFont the PDF declares and under which key the program stands.
/// </param>
/// <param name="XMin">The left edge of the box around all glyphs, <c>head.xMin</c>.</param>
/// <param name="YMin">Its lower edge, <c>head.yMin</c>.</param>
/// <param name="XMax">Its right edge, <c>head.xMax</c>.</param>
/// <param name="YMax">Its upper edge, <c>head.yMax</c>.</param>
/// <param name="ItalicAngle">
/// <c>post.italicAngle</c>, in degrees counter-clockwise from the vertical: negative for a face that
/// leans to the right.
/// </param>
/// <param name="Ascent">The height above the baseline by FS-06 §5's rule.</param>
/// <param name="Descent">The depth below it by the same rule, <b>negative</b>, as PDF counts it.</param>
/// <param name="CapHeight">
/// The height of the capitals, or <see langword="null"/> for a face without Latin ones, which is a face
/// PDF asks no cap height of.
/// </param>
/// <param name="StemV">
/// The thickness of the upright stems, measured horizontally. 0 is ISO 32000-2's own spelling of "not
/// known", and a face without an upright letter to measure has it.
/// </param>
public sealed record FontDescriptorFacts(
    bool IsCff,
    int XMin,
    int YMin,
    int XMax,
    int YMax,
    double ItalicAngle,
    int Ascent,
    int Descent,
    int? CapHeight,
    int StemV);
