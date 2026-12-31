using System.Runtime.InteropServices;
using HarfBuzzSharp;
using HbBuffer = HarfBuzzSharp.Buffer;

namespace Rendlio.Text;

/// <summary>
/// One resolved face, opened for shaping: the HarfBuzz <c>blob</c>/<c>face</c>/<c>font</c> triple
/// FS-06 §6 step 5 hands each run to, built once per <c>IrFontId</c> per conversion.
/// </summary>
/// <remarks>
/// <para>
/// <b>Once per font, not once per run.</b> Opening a face copies the whole file into HarfBuzz's own
/// memory, and a sheet shapes thousands of runs against a handful of faces — so the triple is
/// cached by the shaper and this type owns its lifetime. It is the only place in
/// <c>Rendlio.Text</c> that holds unmanaged memory, which is why <see cref="TextShaper"/> is
/// disposable at all.
/// </para>
/// <para>
/// <b>The scale is the em square.</b> <c>hb_font_set_scale</c> is set to the face's own
/// <c>unitsPerEm</c>, so HarfBuzz reports advances and offsets in font design units and FS-06 §6.6's
/// <c>advPt = hb_advance / upem × sizePt</c> is applied here in exactly those terms. Scaling inside
/// HarfBuzz instead would round to its 16.16 fixed point first and put a second rounding in a
/// formula the FS states once.
/// </para>
/// </remarks>
internal sealed class ShapingFont : IDisposable
{
    /// <summary>
    /// The face index inside the file. Always 0: a face of a collection is a file of its own by the time it
    /// gets here (<see cref="SfntCollection"/>).
    /// </summary>
    private const int SingleFaceIndex = 0;

    private readonly Blob _blob;
    private readonly Face _face;
    private readonly Font _font;
    private readonly ushort _glyphCount;

    private ShapingFont(Blob blob, Face face, Font font, int unitsPerEm, ushort glyphCount)
    {
        _blob = blob;
        _face = face;
        _font = font;
        _glyphCount = glyphCount;
        UnitsPerEm = unitsPerEm;
    }

    /// <summary>
    /// The em square the advances below are expressed in — the divisor of FS-06 §6.6's formula.
    /// </summary>
    internal int UnitsPerEm { get; }

    /// <summary>
    /// Opens one font file for shaping.
    /// </summary>
    /// <param name="fontBytes">The complete font file, as <c>ResolvedFont.FontBytes</c> carries it.</param>
    /// <returns>The opened face.</returns>
    /// <exception cref="SfntFormatException">The font declares no <c>maxp</c> table.</exception>
    internal static ShapingFont Open(byte[] fontBytes)
    {
        ushort glyphCount = SfntFont.Read(fontBytes).ReadGlyphCount();
        Blob? blob = null;
        Face? face = null;
        Font? font = null;
        try
        {
            blob = CopyToBlob(fontBytes);
            face = new Face(blob, SingleFaceIndex);
            font = new Font(face);

            // The OpenType implementations of hb_font_funcs. Without them a font created from a
            // face carries the empty functions and every glyph lookup answers nothing, so a run
            // would shape to .notdef whatever the font holds.
            font.SetFunctionsOpenType();

            int unitsPerEm = face.UnitsPerEm;
            font.SetScale(unitsPerEm, unitsPerEm);

            var opened = new ShapingFont(blob, face, font, unitsPerEm, glyphCount);

            // Ownership has moved into `opened`; the finally block below must not close what it
            // now holds.
            blob = null;
            face = null;
            font = null;
            return opened;
        }
        finally
        {
            font?.Dispose();
            face?.Dispose();
            blob?.Dispose();
        }
    }

    /// <summary>
    /// Shapes one (script, font, style) run with the FS-06 §6.5 feature set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Direction is LTR, unconditionally.</b> FS-06 §6.5 fixes it at M1, and §6.3's M1 rule is
    /// "no reordering … render in logical order, <c>dir = ltr</c>" even for a run whose script reads
    /// right to left. Detecting that case and warning about it is W5005's job, which belongs to
    /// §6.3 and is <see cref="TextShaper"/>'s: nothing here reads Bidi_Class or emits that code, and
    /// the buffer is handed the same direction whatever the detector found. That is the rule, not a
    /// gap in it — the deviation is on the record, and reordering is M4's.
    /// </para>
    /// <para>
    /// <b>No language is guessed, and FS-06 sets none.</b> HarfBuzz's default language comes from
    /// <c>hb_language_get_default</c>, which reads the process locale — machine state, which FS-00
    /// §3 R4 keeps out of the output. FS-06 §6.5 says "script and language from itemization" and
    /// §6.2's itemization produces a script and no language, so a §6 run leaves
    /// <paramref name="language"/> null and HarfBuzz selects each script's default language system.
    /// <c>GuessSegmentProperties</c> is never called for the same reason: it is the one API here
    /// that would read the locale. A caller with a language the spec <em>pins</em> passes it, which
    /// is a constant of that spec and not machine state.
    /// </para>
    /// <para>
    /// <b>Clusters are at character level.</b> <c>MonotoneCharacters</c> keeps a combining mark in
    /// its own cluster while still merging the components a ligature consumed, which is the
    /// granularity FS-06 §11.6's gid→unicode map wants: a ligature must carry the whole string it
    /// replaced, and a mark must not be swallowed into its base's entry.
    /// </para>
    /// <para>
    /// <b>A glyph the font does not have is glyph 0</b> (FS-06 §1). HarfBuzz hands on whatever id
    /// <c>cmap</c> or a <c>GSUB</c> lookup names, also one past <c>maxp.numGlyphs</c>, and nothing after
    /// it can draw, measure or embed that. As glyph 0 it is a character this font does not cover, and
    /// §6.4 looks for a font that does.
    /// </para>
    /// </remarks>
    /// <param name="text">The run's text — exactly the characters to shape.</param>
    /// <param name="script">The script §6.2 itemized this run to.</param>
    /// <param name="language">
    /// The language tag a spec pins for this run, or <see langword="null"/> to leave the buffer
    /// without one. Never the host's.
    /// </param>
    /// <param name="kerned">Which of <see cref="ShapingFeatures"/>' sets the run takes.</param>
    /// <returns>The shaped glyphs, in visual order, with their positions in design units.</returns>
    internal ShapedGlyphs Shape(string text, Script script, Language? language = null, bool? kerned = null)
    {
        using var buffer = new HbBuffer
        {
            Direction = Direction.LeftToRight,
            Script = script,
            ClusterLevel = ClusterLevel.MonotoneCharacters,
        };

        if (language is not null)
        {
            buffer.Language = language;
        }

        buffer.AddUtf16(text);
        _font.Shape(buffer, ShapingFeatures.Of(kerned));

        GlyphInfo[] infos = buffer.GlyphInfos;
        GlyphPosition[] positions = buffer.GlyphPositions;
        for (int index = 0; index < infos.Length; index++)
        {
            if (infos[index].Codepoint >= _glyphCount)
            {
                infos[index].Codepoint = 0;
                positions[index].XAdvance = _font.GetHorizontalGlyphAdvance(0);
            }
        }

        return new ShapedGlyphs(infos, positions);
    }

    /// <summary>Whether the face has a glyph for a character.</summary>
    /// <param name="character">The character, of the basic plane.</param>
    /// <returns><see langword="false"/> when <c>cmap</c> names none, or one the face does not have.</returns>
    internal bool Holds(char character) => _font.TryGetNominalGlyph(character, out uint glyph) && glyph < _glyphCount;

    /// <inheritdoc/>
    public void Dispose()
    {
        _font.Dispose();
        _face.Dispose();
        _blob.Dispose();
    }

    /// <summary>
    /// Copies the font file into HarfBuzz-owned memory.
    /// </summary>
    /// <remarks>
    /// <see cref="MemoryMode.Duplicate"/> rather than a mode that borrows the managed array: the
    /// array belongs to a <c>ResolvedFont</c> the caller may keep, the GC may move it, and a blob
    /// pointing at moved memory is a use-after-free with no exception to catch. The pin below lasts
    /// only for the copy.
    /// </remarks>
    private static Blob CopyToBlob(byte[] fontBytes)
    {
        var pin = GCHandle.Alloc(fontBytes, GCHandleType.Pinned);
        try
        {
            return new Blob(pin.AddrOfPinnedObject(), fontBytes.Length, MemoryMode.Duplicate);
        }
        finally
        {
            pin.Free();
        }
    }
}

/// <summary>
/// What HarfBuzz returned for one shaped run: the glyphs in visual order, and their positions in
/// the face's design units.
/// </summary>
/// <param name="Infos">One entry per glyph: the glyph id and the cluster it belongs to.</param>
/// <param name="Positions">One entry per glyph, index-aligned with <paramref name="Infos"/>.</param>
internal readonly record struct ShapedGlyphs(GlyphInfo[] Infos, GlyphPosition[] Positions)
{
    /// <summary>How many glyphs the run shaped to.</summary>
    internal int Count => Infos.Length;
}
