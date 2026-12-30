using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The one synthetic embedded face this assembly's <see cref="PdfContentWriter"/> suites draw with:
/// a 1000-unit em, so a <c>/W</c> value is the advance itself and every nominal advance is readable
/// by eye — gid 1 is 500 (5 pt at 10 pt), gid 2 is 600, gid 3 is 250.
/// </summary>
/// <remarks>
/// <para>
/// <b>One face, two suites.</b> <c>PdfContentWriterTextRunTests</c> drives FS-07 §4's <c>TextRun</c>
/// row against it, and <c>PdfContentWriterTests</c> needs the same row to satisfy §5's shared
/// <c>[gs]</c> bracket over <em>all four</em> paint rows — so the face lives here rather than in
/// either class. Declared once because the advances are load-bearing in the first suite: a second
/// copy that drifted by a unit would move that suite's <c>TJ</c> numbers and nothing would say why.
/// </para>
/// <para>
/// Not a real face. The four "font file" bytes are a TrueType version tag and nothing more — no
/// suite here parses them, because FS-06 owns the bytes and FS-07 embeds them verbatim
/// (ADR-001 Addendum A §A.6 instruction 2). The real face's real subset is
/// <c>spec/fixtures/PDF/min-text</c>'s, read through <c>MinTextFixture</c>.
/// </para>
/// </remarks>
internal static class SyntheticFont
{
    /// <summary>The <c>fonts[]</c> record — id 0, so a run naming font 0 resolves to it.</summary>
    internal static IrFont Record { get; } = new(0, "Synthetic", 400, false, new string('b', 64));

    /// <summary>
    /// What the stand-in program says of itself: no two numbers alike, so that one written under
    /// another's key shows.
    /// </summary>
    internal static FontDescriptorFacts Facts { get; } = new(
        IsCff: false, XMin: -120, YMin: -230, XMax: 1090, YMax: 940, ItalicAngle: -9.5, Ascent: 810, Descent: -190, CapHeight: 710, StemV: 85);

    /// <summary>What FS-07 §4 derives from a handoff over <see cref="Record"/>.</summary>
    internal static PdfEmbeddedFont Embedded { get; } = new(
        Record,
        new byte[] { 0x00, 0x01, 0x00, 0x00 },
        "ABCDEF",
        [0, 1, 2, 3],
        new SortedDictionary<ushort, string> { [1] = "a", [2] = "b", [3] = "c" },
        new Dictionary<ushort, ushort> { [0] = 500, [1] = 500, [2] = 600, [3] = 250 },
        1000,

        // maxp.numGlyphs of the stand-in "program": the four gids above and nothing more, so the
        // CIDSet a suite reads off this face is four bits rather than a real face's thousands.
        4,
        SyntheticStyle.None,
        Facts);

    /// <summary>The text the codes of these glyphs spell, so that a run over them states none.</summary>
    /// <param name="glyphs">A run's glyphs.</param>
    /// <returns>The text.</returns>
    internal static string Spelled(IEnumerable<IrGlyph> glyphs) =>
        string.Concat(glyphs.Select(static glyph => Embedded.GidToUnicode.GetValueOrDefault(glyph.Gid)));

    /// <summary>
    /// The same face under FS-06 §14's two flags, for the rows that measure what §4's text row
    /// writes for a synthetic style.
    /// </summary>
    /// <param name="synthetic">What the back-end is to synthesise.</param>
    /// <returns>The embedded font.</returns>
    internal static PdfEmbeddedFont EmbeddedWith(SyntheticStyle synthetic) => new(
        Record,
        new byte[] { 0x00, 0x01, 0x00, 0x00 },
        "ABCDEF",
        [0, 1, 2, 3],
        new SortedDictionary<ushort, string> { [1] = "a", [2] = "b", [3] = "c" },
        new Dictionary<ushort, ushort> { [0] = 500, [1] = 500, [2] = 600, [3] = 250 },
        1000,
        4,
        synthetic,
        Facts);
}
