using HarfBuzzSharp;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Text;

/// <summary>
/// FS-15 §9's evaluation watermark, composed: the pinned literal, shaped and outlined, placed on a
/// page of a given size as the single <see cref="IrFillPathOp"/> §9 step 6 describes.
/// </summary>
/// <remarks>
/// <para>
/// <b>The eight steps, and which of them are here.</b> §9 is a numbered recipe and this type is
/// steps 1–6: the literal (1), shaping it with the bundled Carlito Regular at 48 pt through
/// HarfBuzz, ltr, language <c>en</c> (2), the shaped glyphs as one outline path with its ink
/// bounding box and total advance width (3), the diagonal scale factor (4), the transform baked
/// into the path (5), and the fill op that carries it (6). Step 7 — W9001 once per conversion — is
/// <c>LicenseOutcome.RecordInto</c>'s, because the warning is a property of the run's licence
/// verdict and not of a page; nothing here touches a report. Step 8 is mostly a property of the
/// six — every input is a constant of this file or the page's own size, and no clock, locale or
/// random source is read on the way (FS-00 §3 R4) — but not entirely; see the next paragraph.
/// </para>
/// <para>
/// <b>Two normalisations step 8 needs and §9 does not state: FS-15 §17 OPEN-10.</b> The native
/// backends behind <c>SKTypeface.FromData</c> spell one outline two ways — one of them writes out a
/// closing line the <c>Z</c> would draw anyway, and one of them rounds coordinates off the grid the
/// geometry lies on by ~2.5e-6 pt, which is invisible on paper and enough to move FS-08 §6's
/// canonical bytes. <see cref="Append"/> settles both, changing no drawn coordinate; its remarks
/// carry the measurements and <see cref="ShapedOutline.WorstSnapPt"/> keeps the second honest.
/// </para>
/// <para>
/// <b>What is NOT here: the decision, and the append.</b> Whether a run is watermarked at all is
/// <c>LicenseOutcome.IsWatermarked</c> (FS-15 §5 step 9, FS-00 §4's "watermark decision"), and
/// where the op goes is FS-08 §5's assembly step 9 — "watermark (FS-15), if unlicensed", the LAST
/// op of every page's array — which FS-03 owns. This type answers only what the op is.
/// </para>
/// <para>
/// <b>Why it lives in this assembly.</b> Everything §9 steps 2–3 name is here and is internal to
/// here: the twenty-six bundled faces (FS-06 §2), the one place a face is opened for shaping
/// (<see cref="ShapingFont"/>), the script itemizer §6.2 owns, and SkiaSharp. Composing it beside
/// the append site instead would mean a second face-opening path in the engine — two answers to
/// "how is text shaped" in a tree whose determinism claim rests on there being one. The op it
/// returns is a <c>Rendlio.Ir</c> type for the same reason <see cref="TextShaper"/>'s
/// <see cref="IrTextOp"/> is: the IR is a leaf library, and this module already produces ops.
/// </para>
/// <para>
/// <b>No font entry, and no transform op.</b> §9 step 6 says both, and both are consequences of
/// outlining rather than promises made here: a filled path names no font, so nothing is added to
/// <c>DocumentIr.fonts</c> and nothing is embedded; and the transform of step 5 is applied to the
/// coordinates, so no op outside FS-08 §3.1's frozen nine is needed to express it.
/// </para>
/// <para>
/// <b>The outline is computed once per process.</b> Steps 1–3 depend on nothing but constants, so
/// they are a <see cref="Lazy{T}"/> shared by every page of every conversion; only steps 4–6, which
/// are the page's own arithmetic, run per call. The cached path is never handed out —
/// <see cref="Place"/> allocates fresh <see cref="IrPathSeg"/>s, whose <c>Args</c> arrays are
/// mutable and would otherwise be shared between pages.
/// </para>
/// </remarks>
public static class EvaluationWatermark
{
    /// <summary>
    /// FS-15 §9 step 1's text, exactly: <c>Rendlio Sheets Evaluation — rendlio.com</c>, with an em
    /// dash (U+2014). Never localized.
    /// </summary>
    /// <remarks>
    /// The wording is the one FS-15 §17 OPEN-7 ruled on 2026-10-20 (option B2, the rename), which
    /// is also why it is a constant of the engine and not a message-table row: FS-09 §6's table is
    /// for warnings a user reads, and this is geometry input — every coordinate the composed op
    /// carries is a function of these characters through step 4's advance width.
    /// </remarks>
    internal const string Literal = "Rendlio Sheets Evaluation — rendlio.com";

    /// <summary>
    /// FS-15 §9 step 6's fill colour: <c>rgba(200, 0, 0, 0.30)</c>, which is alpha byte 77 and so
    /// <c>#c800004d</c> in FS-08 §4's spelling.
    /// </summary>
    internal const uint FillRgba = 0xc800004du;

    /// <summary>FS-15 §9 step 2's shaping size, in points.</summary>
    internal const double SizePt = 48.0;

    /// <summary>
    /// How many grid steps to the point in the grid every coordinate of a shaped outline lands on
    /// (FS-15 §17 OPEN-10): <c>6 × unitsPerEm / sizePt</c>, which is 256 for Carlito's 2048-unit em
    /// at 48 pt.
    /// </summary>
    /// <param name="unitsPerEm">The face's own em square.</param>
    /// <returns>The grid, as steps per point.</returns>
    /// <remarks>
    /// <para>
    /// The 6 is two factors. A glyph point is an integer count of design units, so it is a multiple
    /// of <c>sizePt / unitsPerEm</c>; TrueType lets two off-curve points imply an on-curve one
    /// halfway between them, which halves that; and raising a quadratic to the cubic FS-08 §3.1
    /// admits divides by three (<c>(P₀ + 2P₁)/3</c>). Two times three is the grid.
    /// </para>
    /// <para>
    /// Taken from the face rather than written as 256, because the em is the face's fact and
    /// <see cref="BundledFontFace"/> is free to be revendored. It is not a tolerance chosen to make
    /// something pass — <see cref="ShapedOutline.WorstSnapPt"/> and <see cref="MaxSnapPt"/> are what
    /// keep it honest.
    /// </para>
    /// </remarks>
    internal static double GridStepsPerPt(double unitsPerEm) => 6.0 * unitsPerEm / SizePt;

    /// <summary>
    /// The most the snap of FS-15 §17 OPEN-10 may move a coordinate before it stops being a
    /// correction of one backend's rounding and becomes a quantisation of real geometry.
    /// </summary>
    /// <remarks>
    /// Measured at 2.6e-6 pt on Windows and exactly 0 on Linux, so this bound is four times the
    /// larger of the two and still ten times below FS-08 §6's own 1e-4 pt canonical precision. It is
    /// asserted rather than assumed: a face or a size whose outlines did not lie on
    /// <see cref="GridStepsPerPt(double)"/>'s grid would breach it, which is the failure the bound
    /// exists to produce.
    /// </remarks>
    internal const double MaxSnapPt = 1e-5;

    /// <summary>FS-15 §9 step 2's language tag.</summary>
    internal const string LanguageTag = "en";

    /// <summary>
    /// FS-15 §9 step 4's coverage fraction: the text is scaled to fit within this much of the page
    /// diagonal.
    /// </summary>
    internal const double DiagonalCoverage = 0.8;

    /// <summary>
    /// FS-15 §9 step 5's rotation, in FS-00 §6's degrees — clockwise-positive on a top-left origin
    /// with +y down, so a negative angle reads ascending from lower-left to upper-right.
    /// </summary>
    internal const double RotationDegrees = -45.0;

    /// <summary>
    /// <c>cos(−45°)</c>, and the negation of <c>sin(−45°)</c>: the one number step 5's rotation
    /// needs.
    /// </summary>
    /// <remarks>
    /// From <see cref="Math.Sqrt(double)"/> rather than <see cref="Math.Cos(double)"/> on purpose.
    /// Square root is the one transcendental-looking operation IEEE-754 requires to be correctly
    /// rounded, so it is bit-identical on every platform .NET runs on; <c>cos</c> is not — it is
    /// the C runtime's, and glibc's and the Windows CRT's are free to differ in the last place.
    /// FS-00 §3 R4 makes that difference a rendered page, not a rounding note, so the angle is
    /// spelled as the exact value it has rather than evaluated.
    /// </remarks>
    private static readonly double CosMinus45 = Math.Sqrt(2.0) / 2.0;

    /// <summary>FS-15 §9 step 2's language, as HarfBuzz wants it.</summary>
    /// <remarks>
    /// One per process, and never disposed, which is what <c>hb_language_t</c> is: HarfBuzz interns
    /// every tag in a table that lives as long as the library and hands out borrowed pointers, so
    /// there is nothing to free and a per-call instance would only re-look-up the same one.
    /// </remarks>
    private static readonly Language English = new(LanguageTag);

    /// <summary>FS-15 §9 steps 1–3, which depend on nothing but the constants above.</summary>
    internal static readonly Lazy<ShapedOutline> Outline =
        new(BuildOutline, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Composes FS-15 §9's watermark for one page.
    /// </summary>
    /// <param name="pageWidthPt">The page's width in points (FS-08 §3's <c>IrPage.WidthPt</c>).</param>
    /// <param name="pageHeightPt">The page's height in points.</param>
    /// <returns>
    /// The op FS-08 §5 step 9 appends last to that page: a <c>fillPath</c> in
    /// <see cref="FillRgba"/> with <see cref="IrFillRule.Nonzero"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A page side is not a finite, strictly positive length. FS-00 §6 makes both lengths, and a
    /// page of no extent has no centre for step 5 to translate to.
    /// </exception>
    /// <example>
    /// The call the page assembly makes, once per page, when the run is unlicensed:
    /// <code>
    /// if (license.IsWatermarked)
    /// {
    ///     ops.Add(EvaluationWatermark.Compose(page.WidthPt, page.HeightPt));
    /// }
    /// </code>
    /// </example>
    public static IrFillPathOp Compose(double pageWidthPt, double pageHeightPt)
    {
        ShapedOutline outlined = Outline.Value;

        return new IrFillPathOp(
            Place(outlined.Path, outlined.Ink, outlined.AdvanceWidthPt, pageWidthPt, pageHeightPt),
            FillRgba,
            IrFillRule.Nonzero);
    }

    /// <summary>
    /// FS-15 §9 step 4: <c>s = min(1, 0.8 × sqrt(pageWidthPt² + pageHeightPt²) / W)</c>.
    /// </summary>
    /// <param name="advanceWidthPt">Step 3's <c>W</c> — the shaped run's total advance width, pt.</param>
    /// <param name="pageWidthPt">The page's width in points.</param>
    /// <param name="pageHeightPt">The page's height in points.</param>
    /// <returns>The scale factor, never above 1.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Any argument is not a finite, strictly positive length.
    /// </exception>
    /// <remarks>
    /// The clamp is one-sided by design: §9 scales text DOWN onto a page too small to hold it at
    /// 48 pt and never up onto a large one, so an A0 sheet and an A4 sheet carry the same watermark
    /// at the same size, differently centred.
    /// </remarks>
    internal static double ScaleFor(double advanceWidthPt, double pageWidthPt, double pageHeightPt)
    {
        Length(advanceWidthPt, nameof(advanceWidthPt));
        Length(pageWidthPt, nameof(pageWidthPt));
        Length(pageHeightPt, nameof(pageHeightPt));

        double diagonalPt = Math.Sqrt((pageWidthPt * pageWidthPt) + (pageHeightPt * pageHeightPt));

        return Math.Min(1.0, DiagonalCoverage * diagonalPt / advanceWidthPt);
    }

    /// <summary>
    /// FS-15 §9 steps 4–5: scales the outline onto the page diagonal and bakes the transform into
    /// its coordinates.
    /// </summary>
    /// <param name="outline">Step 3's path, in the shaped run's own points.</param>
    /// <param name="ink">Step 3's ink bounding box of <paramref name="outline"/>, in the same frame.</param>
    /// <param name="advanceWidthPt">Step 3's <c>W</c>.</param>
    /// <param name="pageWidthPt">The page's width in points.</param>
    /// <param name="pageHeightPt">The page's height in points.</param>
    /// <returns>Fresh segments in the page frame — top-left origin, +y down (FS-00 §6).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="outline"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A page side or <paramref name="advanceWidthPt"/> is not a finite, strictly positive length.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The four transforms compose in §5's order, applied to every coordinate rather than emitted:
    /// <c>translate(−C.x, −C.y)</c> puts the ink centre at the origin, <c>scale(s)</c> shrinks about
    /// it, <c>rotate(−45°)</c> turns it, and <c>translate(pageWidthPt/2, pageHeightPt/2)</c> lands
    /// it on the page centre. Written out, with <c>h = cos(−45°) = −sin(−45°)</c>:
    /// </para>
    /// <code>
    /// u = (x − C.x) · s        x' = h · (u + v) + pageWidthPt / 2
    /// v = (y − C.y) · s        y' = h · (v − u) + pageHeightPt / 2
    /// </code>
    /// <para>
    /// The rotation's sense is FS-00 §6's, not a convention chosen here: angles are
    /// clockwise-positive, and the page frame's +y points down, so <c>−45°</c> carries the reading
    /// direction <c>(1, 0)</c> to <c>(h, −h)</c> — right and up the page, which is the "ascending
    /// from lower-left to upper-right" §9 step 5 describes.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<IrPathSeg> Place(
        IReadOnlyList<IrPathSeg> outline,
        IrRect ink,
        double advanceWidthPt,
        double pageWidthPt,
        double pageHeightPt)
    {
        ArgumentNullException.ThrowIfNull(outline);

        double scale = ScaleFor(advanceWidthPt, pageWidthPt, pageHeightPt);
        double centreX = ink.X + (ink.W / 2.0);
        double centreY = ink.Y + (ink.H / 2.0);
        double pageCentreX = pageWidthPt / 2.0;
        double pageCentreY = pageHeightPt / 2.0;

        var placed = new IrPathSeg[outline.Count];
        for (int index = 0; index < outline.Count; index++)
        {
            IrPathSeg segment = outline[index];
            double[] args = new double[segment.Args.Length];

            // Arguments alternate x, y from index 0 for every command the IR has: M and L are one
            // point, C is three, Z has none and the loop does not run.
            for (int arg = 0; arg + 1 < args.Length; arg += 2)
            {
                double u = (segment.Args[arg] - centreX) * scale;
                double v = (segment.Args[arg + 1] - centreY) * scale;

                args[arg] = (CosMinus45 * (u + v)) + pageCentreX;
                args[arg + 1] = (CosMinus45 * (v - u)) + pageCentreY;
            }

            placed[index] = new IrPathSeg(segment.Cmd, args);
        }

        return placed;
    }

    /// <summary>
    /// FS-15 §9 steps 2–3: shapes <see cref="Literal"/> with the bundled Carlito Regular and
    /// returns the glyphs as one outline path with its ink box and total advance width.
    /// </summary>
    /// <returns>The outline, in points, with the run's pen origin at <c>(0, 0)</c>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The bundled set holds no Carlito Regular, or a glyph outline uses a conic — see
    /// <see cref="Append"/>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Script comes from §6.2's itemizer, and language from §9.</b> HarfBuzz needs both, and the
    /// one API that would supply them from the host — <c>GuessSegmentProperties</c> — reads the
    /// process locale. <see cref="ScriptItemizer"/> is this module's own answer for the first, so
    /// the literal is shaped as the runs FS-06 §6.2 would cut in a cell (one Latin run, its spaces,
    /// em dash and full stop attached as weak characters). The second is the constant <c>en</c>
    /// §9 step 2 pins.
    /// </para>
    /// <para>
    /// <b>Hinting is off.</b> An unhinted outline is the one both emitters are specified to draw —
    /// FS-06 §11 drops the hinting programs from every subset, and FS-07 §11 rasterizes PNG text
    /// from unhinted glyph outlines so that raster geometry stays identical to the PDF outlines —
    /// and it is also the only setting that makes the returned path a pure function of the face.
    /// </para>
    /// <para>
    /// <b>The ink box is a union of per-glyph tight boxes.</b> Tight, because a control point of a
    /// cubic lies outside the ink it draws and §9 step 3 asks for the ink; per glyph and unioned in
    /// <see cref="double"/>, because a glyph's own box is computed at glyph magnitudes while the
    /// pen reaches past 700 pt, where a <see cref="float"/> can no longer separate two coordinates
    /// 1e-4 pt apart. A glyph that draws nothing — every space in the literal — contributes no box
    /// and no segments, which is what "ink" means.
    /// </para>
    /// </remarks>
    internal static ShapedOutline BuildOutline()
    {
        BundledFontFace face = CarlitoRegular();
        byte[] fontBytes = face.ReadBytes();

        using var shaping = ShapingFont.Open(fontBytes);
        using var data = SKData.CreateCopy(fontBytes);
        using var typeface = SKTypeface.FromData(data);
        if (typeface is null)
        {
            throw new InvalidOperationException(
                $"SkiaSharp could not open the bundled {face.Family} face '{face.ResourceName}', "
                + "which FS-15 §9 step 3 outlines the evaluation watermark from.");
        }

        using var font = new SKFont(typeface, (float)SizePt) { Hinting = SKFontHinting.None };

        double unitsPerEm = shaping.UnitsPerEm;
        double grid = GridStepsPerPt(unitsPerEm);
        double penPt = 0.0;
        double worstSnapPt = 0.0;
        List<IrPathSeg> path = [];
        InkBox ink = InkBox.Empty;

        foreach (ScriptSpan span in ScriptItemizer.Itemize(Literal))
        {
            ShapedGlyphs shaped = shaping.Shape(
                Literal.Substring(span.Start, span.Length),
                span.Script,
                English);

            for (int index = 0; index < shaped.Count; index++)
            {
                GlyphPosition position = shaped.Positions[index];

                // FS-06 §6.6's formula, and its one sign flip: HarfBuzz measures a glyph offset
                // with +y UP and the page frame is +y DOWN (FS-00 §6).
                double dxPt = (position.XOffset / unitsPerEm * SizePt) + penPt;
                double dyPt = -position.YOffset / unitsPerEm * SizePt;

                using SKPath? glyph = font.GetGlyphPath((ushort)shaped.Infos[index].Codepoint);
                if (glyph is not null && !glyph.IsEmpty)
                {
                    ink = ink.Union(glyph.TightBounds, dxPt, dyPt);
                    worstSnapPt = Math.Max(worstSnapPt, Append(path, glyph, dxPt, dyPt, grid));
                }

                penPt += position.XAdvance / unitsPerEm * SizePt;
            }
        }

        return new ShapedOutline(path, ink.ToRect(), penPt, worstSnapPt);
    }

    /// <summary>
    /// Puts one coordinate on the grid of <see cref="GridStepsPerPt(double)"/> — FS-15 §17 OPEN-10.
    /// </summary>
    /// <param name="valuePt">The coordinate as the backend reported it, pt.</param>
    /// <param name="gridStepsPerPt">The grid, as steps per point.</param>
    /// <param name="worstSnapPt">Running maximum of how far a coordinate has had to move.</param>
    /// <returns>The coordinate, on the grid.</returns>
    /// <remarks>
    /// Half-to-even, the rule FS-08 §6.1 rule 6 already fixes for the IR's own rounding, so this
    /// file introduces no second convention. The distance is accumulated rather than checked here:
    /// one coordinate cannot tell whether it is being corrected or quantised, and the answer is a
    /// property of the whole outline (<see cref="MaxSnapPt"/>).
    /// </remarks>
    private static double Snap(double valuePt, double gridStepsPerPt, ref double worstSnapPt)
    {
        double snapped = Math.Round(valuePt * gridStepsPerPt, MidpointRounding.ToEven) / gridStepsPerPt;
        worstSnapPt = Math.Max(worstSnapPt, Math.Abs(snapped - valuePt));
        return snapped;
    }

    /// <summary>FS-15 §9 step 2's face: the bundled Carlito Regular.</summary>
    /// <returns>The face.</returns>
    /// <exception cref="InvalidOperationException">The bundled set does not hold it.</exception>
    /// <remarks>
    /// Selected out of <see cref="BundledFonts.Faces"/> by family and style rather than by resource
    /// name, so that the version and <c>sourceHash</c> §9 step 2 calls pinned are the manifest's
    /// single record of them (FS-06 §2) and not a second spelling here. The family is
    /// <see cref="FontResolver.LastResortFamily"/> for the same reason: FS-06 §6.4 already names
    /// Carlito once.
    /// </remarks>
    private static BundledFontFace CarlitoRegular()
    {
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            if (!face.Bold
                && !face.Italic
                && string.Equals(face.Family, FontResolver.LastResortFamily, StringComparison.Ordinal))
            {
                return face;
            }
        }

        throw new InvalidOperationException(
            $"The bundled face set holds no {FontResolver.LastResortFamily} Regular, which FS-15 §9 "
            + "step 2 shapes the evaluation watermark with.");
    }

    /// <summary>
    /// Appends one glyph's outline to the run's path, offset to where the pen put it.
    /// </summary>
    /// <param name="path">The run's segments so far.</param>
    /// <param name="glyph">The glyph outline, in its own points with the pen at the origin.</param>
    /// <param name="dxPt">Where this glyph's origin sits along the run, pt.</param>
    /// <param name="dyPt">Its vertical offset from the baseline, pt, +y down.</param>
    /// <param name="gridStepsPerPt">The grid every emitted coordinate is put on.</param>
    /// <returns>The furthest any of this glyph's coordinates had to move to reach that grid.</returns>
    /// <exception cref="InvalidOperationException">
    /// The outline uses a conic. TrueType glyph outlines are lines and quadratics and CFF ones are
    /// cubics, so no bundled face reaches this — and a conic cannot be turned into FS-08 §3.1's
    /// four commands without approximating it, which FS-00 §3 R2 would make a report entry that no
    /// FS states.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The quadratic is raised to the cubic FS-08 §3.1 admits, which is an identity and not an
    /// approximation: <c>C1 = P0 + ⅔(P1 − P0)</c> and <c>C2 = P2 + ⅔(P1 − P2)</c> describe the very
    /// same curve, point for point. The offset is applied in <see cref="double"/> after the float
    /// coordinates are widened, so the pen's position never rounds into a glyph's geometry.
    /// </para>
    /// <para>
    /// <b>Two normalisations, both of them FS-15 §17 OPEN-10, and the only inferences in this
    /// file.</b> They exist because the native backends behind <c>SKTypeface.FromData</c> —
    /// DirectWrite on Windows, FreeType on Linux — spell one outline two ways, while §9 step 8
    /// requires one answer.
    /// </para>
    /// <list type="number">
    /// <item>
    /// <b>A line back to where the contour began, immediately before its close, is dropped.</b>
    /// <c>Z</c> is defined as closing the subpath, which draws exactly that line, so the two forms
    /// describe one shape and the drop changes no drawn coordinate. Measured on §9's literal: 990
    /// segments on Windows against 1015 on Linux — same 736 cubics, same 50 contours, same points,
    /// 25 extra closing lines.
    /// </item>
    /// <item>
    /// <b>Every emitted coordinate is put on <see cref="GridStepsPerPt(double)"/>'s grid</b>, which
    /// is the grid the geometry provably lies on and which one backend rounds off. Linux lands on it
    /// exactly — <see cref="ShapedOutline.WorstSnapPt"/> is 0 there — and Windows misses by up to
    /// 2.6e-6 pt, enough to cross a rounding boundary in FS-08 §6's 1e-4 pt canonical form for a few
    /// dozen of the 4824 coordinates and so to change the document's bytes. With the snap the two
    /// platforms agree byte for byte.
    /// </item>
    /// </list>
    /// </remarks>
    internal static double Append(
        List<IrPathSeg> path,
        SKPath glyph,
        double dxPt,
        double dyPt,
        double gridStepsPerPt)
    {
        const double twoThirds = 2.0 / 3.0;
        var points = new SKPoint[4];
        double worstSnapPt = 0.0;
        double startX = 0.0;
        double startY = 0.0;

        using SKPath.RawIterator segments = glyph.CreateRawIterator();
        while (true)
        {
            switch (segments.Next(points))
            {
                case SKPathVerb.Move:
                    startX = Snap(points[0].X + dxPt, gridStepsPerPt, ref worstSnapPt);
                    startY = Snap(points[0].Y + dyPt, gridStepsPerPt, ref worstSnapPt);
                    path.Add(new IrPathSeg('M', [startX, startY]));
                    break;

                case SKPathVerb.Line:
                    path.Add(new IrPathSeg(
                        'L',
                        [
                            Snap(points[1].X + dxPt, gridStepsPerPt, ref worstSnapPt),
                            Snap(points[1].Y + dyPt, gridStepsPerPt, ref worstSnapPt),
                        ]));
                    break;

                case SKPathVerb.Quad:
                    double x0 = points[0].X + dxPt;
                    double y0 = points[0].Y + dyPt;
                    double x1 = points[1].X + dxPt;
                    double y1 = points[1].Y + dyPt;
                    double x2 = points[2].X + dxPt;
                    double y2 = points[2].Y + dyPt;
                    path.Add(new IrPathSeg(
                        'C',
                        [
                            Snap(x0 + (twoThirds * (x1 - x0)), gridStepsPerPt, ref worstSnapPt),
                            Snap(y0 + (twoThirds * (y1 - y0)), gridStepsPerPt, ref worstSnapPt),
                            Snap(x2 + (twoThirds * (x1 - x2)), gridStepsPerPt, ref worstSnapPt),
                            Snap(y2 + (twoThirds * (y1 - y2)), gridStepsPerPt, ref worstSnapPt),
                            Snap(x2, gridStepsPerPt, ref worstSnapPt),
                            Snap(y2, gridStepsPerPt, ref worstSnapPt),
                        ]));
                    break;

                case SKPathVerb.Cubic:
                    path.Add(new IrPathSeg(
                        'C',
                        [
                            Snap(points[1].X + dxPt, gridStepsPerPt, ref worstSnapPt),
                            Snap(points[1].Y + dyPt, gridStepsPerPt, ref worstSnapPt),
                            Snap(points[2].X + dxPt, gridStepsPerPt, ref worstSnapPt),
                            Snap(points[2].Y + dyPt, gridStepsPerPt, ref worstSnapPt),
                            Snap(points[3].X + dxPt, gridStepsPerPt, ref worstSnapPt),
                            Snap(points[3].Y + dyPt, gridStepsPerPt, ref worstSnapPt),
                        ]));
                    break;

                case SKPathVerb.Close:
                    if (path.Count > 0
                        && path[^1] is { Cmd: 'L', Args: [double lastX, double lastY] }
                        && lastX == startX
                        && lastY == startY)
                    {
                        path.RemoveAt(path.Count - 1);
                    }

                    path.Add(new IrPathSeg('Z', []));
                    break;

                case SKPathVerb.Done:
                    return worstSnapPt;

                default:
                    throw new InvalidOperationException(
                        "A bundled glyph outline uses a conic, which FS-08 §3.1's path language "
                        + "(M, L, C, Z) can only approximate.");
            }
        }
    }

    /// <summary>Guards one of FS-00 §6's lengths.</summary>
    /// <param name="value">The value.</param>
    /// <param name="name">Its parameter name.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is not finite and strictly positive.</exception>
    private static void Length(double value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, name);
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "Expected a finite length in points.");
        }
    }

    /// <summary>What FS-15 §9 step 3 produces.</summary>
    /// <param name="Path">The shaped glyphs as one outline, pt, pen origin at <c>(0, 0)</c>.</param>
    /// <param name="Ink">Its ink bounding box — step 3's <c>C</c> is this box's centre.</param>
    /// <param name="AdvanceWidthPt">Step 3's <c>W</c>: the run's total advance width, pt.</param>
    /// <param name="WorstSnapPt">
    /// The furthest any coordinate had to move to reach <see cref="GridStepsPerPt"/>'s grid — the
    /// size of the backend rounding FS-15 §17 OPEN-10's snap removed, and the evidence that it was
    /// a correction rather than a quantisation. Zero on a backend that was already exact.
    /// </param>
    internal sealed record ShapedOutline(
        IReadOnlyList<IrPathSeg> Path,
        IrRect Ink,
        double AdvanceWidthPt,
        double WorstSnapPt);

    /// <summary>
    /// An ink bounding box under construction — edges rather than an <see cref="IrRect"/>, because
    /// a union is four comparisons and a rect would re-derive its own width twice per glyph.
    /// </summary>
    /// <param name="Left">Least x seen, pt.</param>
    /// <param name="Top">Least y seen, pt.</param>
    /// <param name="Right">Greatest x seen, pt.</param>
    /// <param name="Bottom">Greatest y seen, pt.</param>
    private readonly record struct InkBox(double Left, double Top, double Right, double Bottom)
    {
        /// <summary>The box before any ink: inverted, so the first union takes the glyph whole.</summary>
        internal static InkBox Empty { get; } = new(
            double.PositiveInfinity,
            double.PositiveInfinity,
            double.NegativeInfinity,
            double.NegativeInfinity);

        /// <summary>Grows this box to hold one glyph's box, offset to where the pen put it.</summary>
        /// <param name="glyph">The glyph's own tight box.</param>
        /// <param name="dxPt">Its horizontal offset along the run, pt.</param>
        /// <param name="dyPt">Its vertical offset from the baseline, pt.</param>
        /// <returns>The grown box.</returns>
        internal InkBox Union(SKRect glyph, double dxPt, double dyPt) =>
            new(
                Math.Min(Left, glyph.Left + dxPt),
                Math.Min(Top, glyph.Top + dyPt),
                Math.Max(Right, glyph.Right + dxPt),
                Math.Max(Bottom, glyph.Bottom + dyPt));

        /// <summary>This box as FS-00 §6's top-left rectangle.</summary>
        /// <returns>The rectangle.</returns>
        /// <exception cref="InvalidOperationException">No glyph of the literal drew any ink.</exception>
        internal IrRect ToRect()
        {
            if (!double.IsFinite(Left))
            {
                throw new InvalidOperationException(
                    "FS-15 §9's watermark literal shaped to glyphs that draw no ink, so step 3's "
                    + "bounding box has no centre.");
            }

            return new IrRect(Left, Top, Right - Left, Bottom - Top);
        }
    }
}
