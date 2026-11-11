using System.Globalization;

namespace Rendlio.Ir;

/// <summary>
/// One glyph's absolute position on the page, in points from the top-left origin (FS-00 §6).
/// </summary>
/// <param name="XPt">The glyph's absolute x, pt.</param>
/// <param name="YPt">
/// The glyph's absolute y, pt — on the <b>baseline</b> the run's origin sits on, not on its
/// ascender (FS-08 §3.1's <c>yBaselinePt</c>).
/// </param>
/// <remarks>
/// <para>
/// A <see langword="struct"/>, and a <see langword="readonly"/> one: a run of ten thousand glyphs
/// resolves to ten thousand of these, and a record class would make that ten thousand allocations
/// and ten thousand pointer chases for two numbers. <see langword="double"/> for the same reason
/// <see cref="EmitterStrokeState.MiterLimit"/> is one — FS-00 §6 makes points the unit and
/// binary64 this assembly's numeric type — and each back-end narrows at its own boundary.
/// </para>
/// <para>
/// <b>Not <c>GlyphPosition</c>, and the reason is measured rather than stylistic.</b> HarfBuzz
/// ships a type of that name — <c>HarfBuzzSharp.GlyphPosition</c>, a shaper's advances and offsets
/// rather than an absolute point — and <c>Rendlio.Text</c> has both namespaces in scope, so a
/// <c>Rendlio.Ir.GlyphPosition</c> makes every file that shapes text stop compiling on CS0104.
/// <c>Rendlio.Ir</c> is a family-shared contract (FS-00 §14): a name in it that collides with a
/// shipping dependency's is this front's defect and not the dependency's, so the answer is this
/// name. <em>Origin</em> is also the more accurate word for what the value is — the point a glyph
/// is drawn from, which is what FS-07 §4 resolves.
/// </para>
/// </remarks>
public readonly record struct GlyphOrigin(double XPt, double YPt);

/// <summary>
/// FS-07 §4's <c>GlyphPlacement.Resolve(TextRun) → (xAbs, yAbs)[]</c>: the one function that turns
/// a run's origin, advances and per-glyph offsets into absolute glyph positions.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why one function and not two.</b> FS-07 §4 states the arithmetic once and says it is "used
/// identically by the PDF and PNG paths so vector and raster agree exactly". Written twice, the
/// two back-ends would still compile, still pass their own suites, and disagree — and the
/// disagreement would not surface as one bug in one emitter but as <c>C-TEXT-*</c> findings spread
/// across the corpus, because <c>PNG/pdf-raster-agreement</c> fails the moment the two paths
/// compute their own. So it is written once and both paths call it.
/// </para>
/// <para>
/// <b>Why it lives here.</b> FS-07 §4 settles the home: the two stage-7 projects are siblings that
/// must not reference each other (FS-00 §4), so anything shared has to sit below both, and of the
/// two libraries that are, <c>Rendlio.Text</c> references <c>Rendlio.Ooxml</c> and
/// <c>Rendlio.Model</c> — siting it there would put stages 1 and 2 into an emitter's closure and
/// break FS-00 §3 R1. <c>Rendlio.Ir</c> is a leaf and the arithmetic is pure
/// <see cref="IrTextOp"/>/<see cref="IrGlyph"/>. §4's own note for review applies unchanged, and
/// <see cref="EmitterStrokeState"/> reached the same place by the same argument:
/// <c>Rendlio.Ir</c> is a family-shared contract (FS-00 §14), but a non-serialized static helper
/// is outside the FS-08 §2 rule 4 freeze, which covers the §3 type set, the §3.1 op table and the
/// §6 canonical form. If that reading is wrong the answer is an IR change-control RFC, not a
/// refactor.
/// </para>
/// <para>
/// <b>The shape of the formula, which is the part that is easy to get wrong.</b> Glyph <em>k</em>'s
/// own advance is applied <em>after</em> it, never before: FS-08 §3.1 has a glyph draw "at
/// <c>pen + (dxPt, dyPt)</c>" and the pen advance by <see cref="IrGlyph.AdvPt"/> only then. An
/// implementation that added the advance first draws every glyph one advance too far right and
/// still produces a plausible-looking line of text. The offsets are the other half: <c>dx</c> and
/// <c>dy</c> displace <em>this</em> glyph and never move the pen, so a run whose middle glyph
/// carries a <c>dx</c> has every later glyph in exactly the place it would have had without it.
/// <c>spec/fixtures/PNG/text-placement</c> is the case that separates both readings from the
/// right one.
/// </para>
/// <para>
/// <b>Pure, and deliberately dull.</b> No culture, no I/O, no clock, no allocation beyond the one
/// array <see cref="Resolve(IrTextOp)"/> returns — the <see cref="Span{T}"/> overload has none at
/// all. The running sum is accumulated in index order and in binary64, which is a determinism
/// commitment and not an implementation detail: FS-00 §3 R4 makes the same display list produce
/// the same page on every host, and a summation reassociated for speed would move a glyph by an
/// ulp on one platform and not another.
/// </para>
/// </remarks>
public static class GlyphPlacement
{
    /// <summary>
    /// Resolves every glyph of a run to its absolute position: FS-07 §4's
    /// <c>xAbs_k = x + Σ_{i&lt;k} adv_i + dx_k</c>, <c>yAbs_k = y + dy_k</c>.
    /// </summary>
    /// <param name="run">The run, whose <see cref="IrTextOp.Glyphs"/> are already in visual order.</param>
    /// <returns>
    /// One position per glyph, in <see cref="IrTextOp.Glyphs"/> order. Empty for a run with no
    /// glyphs.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <example>
    /// <code>
    /// GlyphOrigin[] positions = GlyphPlacement.Resolve(run);
    /// for (int k = 0; k &lt; positions.Length; k++)
    /// {
    ///     Draw(run.Glyphs[k].Gid, positions[k].XPt, positions[k].YPt);
    /// }
    /// </code>
    /// </example>
    public static GlyphOrigin[] Resolve(IrTextOp run)
    {
        ArgumentNullException.ThrowIfNull(run);

        int count = run.Glyphs.Count;
        if (count == 0)
        {
            // A distinct empty array rather than [] so nothing can alias a shared instance; the JIT
            // hands back the same singleton for Array.Empty either way, and this costs nothing.
            return [];
        }

        var positions = new GlyphOrigin[count];
        Fill(run, positions);
        return positions;
    }

    /// <summary>
    /// The allocation-free form of <see cref="Resolve(IrTextOp)"/>: the same positions, written
    /// into a buffer the caller owns.
    /// </summary>
    /// <param name="run">The run, whose <see cref="IrTextOp.Glyphs"/> are already in visual order.</param>
    /// <param name="destination">
    /// The buffer to write into. Must hold at least <see cref="IrTextOp.Glyphs"/>'s count; anything
    /// beyond that is left untouched.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is too short.</exception>
    /// <remarks>
    /// This is the overload an emitter draws through: a page of text resolves one run at a time and
    /// a per-run array would be one allocation per run on documents FS-12 §5 caps in the millions
    /// of ops. Refuses a short buffer rather than writing what fits — a truncated run is a line of
    /// text silently missing its tail, which is the deviation FS-00 §10 forbids and the one an
    /// emitter would never see.
    /// </remarks>
    public static void Resolve(IrTextOp run, Span<GlyphOrigin> destination)
    {
        ArgumentNullException.ThrowIfNull(run);

        int count = run.Glyphs.Count;
        if (destination.Length < count)
        {
            // Invariant rather than interpolated: FS-00 §3 R4 makes a sentence this library
            // produces the same one on every host, and a count printed through the ambient culture
            // is the smallest possible way to break that.
            throw new ArgumentException(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "A run of {0} glyph(s) needs a destination of at least that many positions, "
                    + "and this one holds {1}.",
                    count,
                    destination.Length),
                nameof(destination));
        }

        Fill(run, destination);
    }

    /// <summary>FS-07 §4's two expressions, over a buffer already known to be long enough.</summary>
    /// <param name="run">The run.</param>
    /// <param name="destination">The buffer; only its first <c>run.Glyphs.Count</c> slots are written.</param>
    private static void Fill(IrTextOp run, Span<GlyphOrigin> destination)
    {
        IReadOnlyList<IrGlyph> glyphs = run.Glyphs;

        // The pen. It starts at the run origin and moves by advances alone — never by dx or dy,
        // which is the whole of what separates §4's formula from a naive walk. y never moves at
        // all: FS-08 §3.1's advance is "along +x", so a run's baseline is the one it started on.
        double pen = run.XPt;
        double baseline = run.YBaselinePt;

        for (int k = 0; k < glyphs.Count; k++)
        {
            IrGlyph glyph = glyphs[k];

            // Drawn at the pen plus this glyph's own offset...
            destination[k] = new GlyphOrigin(pen + glyph.DxPt, baseline + glyph.DyPt);

            // ...and only then does the pen advance. Reversing these two lines is the error §4's
            // formula is written to exclude: `Σ_{i<k}` stops one short of k.
            pen += glyph.AdvPt;
        }
    }
}
