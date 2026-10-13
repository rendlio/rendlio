namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §17's two width-dependent resolutions, as pure functions of numbers layout supplies: the
/// <c>*x</c> fill's repeat count, and the <c>#</c> the column-too-narrow rule replaces a cell
/// display with.
/// </summary>
/// <remarks>
/// <para><b>This type measures no text and knows no font.</b> §1 keeps this module a leaf (FS-00
/// §4) and it names no FS-03 or FS-06 type; the cell font enters as an <c>advance</c> delegate and
/// the content width as a <see langword="double"/>.
/// FS-03 owns computing the available width <c>A</c> and §17 rule 2's fixed-segment width <c>W</c>,
/// owns the advance function, and owns the rule 2/3/4 decision of which of these two members to
/// call. What lives here is the arithmetic §17 states, in one place, so the two callers cannot
/// derive it differently.</para>
/// <para><b>Neither member reports.</b> §17 rule 4 is explicit — "the compat report is unaffected
/// (hashing is faithful Excel behaviour, not a fidelity loss)" — so hashing is the one deliberate
/// no-report path in FS-02, and there is no <see cref="FormatDiagnostic"/> anywhere on this
/// surface for a caller to have to ignore. §14's colour is likewise untouched: the override rides
/// on <see cref="FormatResult.ColorOverride"/> and covers the whole cell text, "fills and the
/// <c>#</c> hash fill included", so replacing the segments here cannot lose it.</para>
/// <para>Pure, deterministic and thread-safe: both members read only their arguments, and the only
/// state they touch is the list they build.</para>
/// </remarks>
public static class SegmentFillResolver
{
    /// <summary>
    /// Expands the <c>*x</c> fill of a resolved cell display (§17 "Fill"), leaving every other
    /// segment where it is.
    /// </summary>
    /// <remarks>
    /// <para>§17's fill rule verbatim: the fixed segments are measured first — an
    /// <see cref="OutText"/> by summing <paramref name="advance"/> over its characters, an
    /// <see cref="OutSkip"/> by the advance of its character, and the fill itself at <b>0</b> — and
    /// the fill then becomes <c>n = floor((availableWidth − W) / advance(ch))</c> copies of its
    /// character at its own position, with <c>n ≥ 0</c>. A fill that no width is left for
    /// (<c>n = 0</c>) disappears from the display rather than becoming an empty run, which is the
    /// canonical segment form §18's rows are written against.</para>
    /// <para><b>An <see cref="OutSkip"/> stays a segment and is never expanded.</b> §17 "Skip" gives
    /// it no glyphs at all — layout "adds <c>advance(ch)</c> in the cell font to the pen position;
    /// no glyphs, no underline/strikethrough coverage" — so turning it into spaces would draw an
    /// underline where Excel draws none. It is measured here (it consumes width, so it reduces the
    /// fill's count) and passed through for FS-03 to advance the pen over.</para>
    /// <para><b>Fills counted at 0 and the count itself are two different readings of the same
    /// character, and both are §17's.</b> A <c>[OutFill('#')]</c> display — what §6 step 1.4 and
    /// §10.1 rules 1 and 6 produce — resolves here through the fill rule, so its count is
    /// <c>floor(A / advance('#'))</c> and may be 0; the <c>max(1, …)</c> floor belongs to
    /// <see cref="HashFill"/>, because rule 4 states it for the display it *replaces*. What Excel
    /// prints for §6 step 1.4's path, fill character and count both, is <b>OPEN-3</b>.</para>
    /// <para><paramref name="segments"/> is expected in the canonical form
    /// <see cref="INumberFormatEngine.Format"/> returns — no two adjacent <see cref="OutText"/>
    /// runs — and the result preserves it: the expanded characters coalesce with the runs either
    /// side of the fill. A display with no fill in it is returned unchanged, and
    /// <paramref name="advance"/> is then never called, because §17 has nothing to measure for it —
    /// but <paramref name="availableWidth"/> is validated either way, so the same call does not
    /// throw or not depending on the display it was handed.
    /// </para>
    /// </remarks>
    /// <param name="segments">
    /// The cell display, as <see cref="FormatResult.Segments"/>. At most one <see cref="OutFill"/>:
    /// §4 honours only the first <c>*</c> per section and W2108 drops the rest at compile time, and
    /// §6 applies one section, so an engine-produced display never carries two.
    /// </param>
    /// <param name="availableWidth">
    /// §17 rule 2's <c>A</c> — the cell's content width in points, column width less padding and
    /// indent (FS-03). May be negative, which the <c>n ≥ 0</c> clamp answers with an empty fill.
    /// </param>
    /// <param name="advance">
    /// The advance of one character in the cell font, in points. Called per UTF-16 code unit, so
    /// the two halves of a surrogate pair are two calls whose advances sum; every character §4
    /// admits as a fill or skip subject is a single code unit, so the count arithmetic never
    /// depends on that. Must return a finite positive width for every character it is asked about.
    /// </param>
    /// <returns>
    /// The display with the fill expanded, in canonical form — or <paramref name="segments"/>
    /// itself when it carries no fill.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="segments"/> or <paramref name="advance"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="segments"/> carries more than one <see cref="OutFill"/> — a display §4 and
    /// §6 cannot produce together — or a segment kind this module does not define.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="availableWidth"/> is not finite, or is so large that the fill would not fit
    /// in a string; or <paramref name="advance"/> returned a width that is not finite and positive.
    /// </exception>
    public static IReadOnlyList<OutSegment> Resolve(
        IReadOnlyList<OutSegment> segments,
        double availableWidth,
        Func<char, double> advance)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(advance);

        // Unconditionally, before the display is looked at: the fast path below reads no width, and
        // an argument contract that held only for some inputs would make the same bad call throw or
        // not depending on the data.
        RequireFinite(availableWidth);

        int fillIndex = -1;
        for (int index = 0; index < segments.Count; index++)
        {
            if (segments[index] is not OutFill)
            {
                continue;
            }

            if (fillIndex >= 0)
            {
                // §17 words `n` against "remaining cell width" and says nothing about how two fills
                // would divide it, so this module does not infer one — OPEN-8 is the probe that
                // would settle it. Unreachable from here: §4 emits a token for the first `*` of a
                // section only and records W2108 for each of the rest, and §6 applies one section.
                throw new ArgumentException(
                    "FS-02 §17 resolves one fill per display and §4 emits no more than one per "
                    + "section (the rest are W2108); two would divide the remaining width by a rule "
                    + "no section of FS-02 states — OPEN-8.",
                    nameof(segments));
            }

            fillIndex = index;
        }

        if (fillIndex < 0)
        {
            // Nothing width-dependent in the display, so §17's fill rule has nothing to measure
            // for and the engine's canonical form is already the answer.
            return segments;
        }

        char ch = ((OutFill)segments[fillIndex]).Ch;
        double fixedWidth = FixedWidth(segments, advance);
        int count = Count(availableWidth, availableWidth - fixedWidth, Advance(advance, ch), minimum: 0);

        var writer = new OutSegmentWriter();
        for (int index = 0; index < segments.Count; index++)
        {
            switch (segments[index])
            {
                case OutText text:
                    writer.Append(text.Text);
                    break;

                case OutFill:
                    // §17: "expands to n copies at that position". The characters join the run they
                    // land in — one glyph run is what layout draws either way, and §14 puts one
                    // colour over the whole cell text, fills included.
                    writer.Append(new string(ch, count));
                    break;

                case OutSkip skip:
                    writer.Break(skip);
                    break;

                default:
                    throw new ArgumentException(Unknown(segments[index]), nameof(segments));
            }
        }

        return writer.Complete();
    }

    /// <summary>
    /// §17 rule 4's replacement display: the whole cell becomes <c>#</c> repeated
    /// <c>max(1, floor(availableWidth / advance('#')))</c> times.
    /// </summary>
    /// <remarks>
    /// <para>Rule 4's own two clauses are the caller's, not this member's. <b>Whether</b> to call it
    /// is rule 1 and rule 3 — only a <see cref="FormatResult.NumericHashEligible"/> display whose
    /// rule 2 width exceeds <c>A</c> is hashed, so text (which clips or spills per FS-03), booleans
    /// and errors (OPEN-5's M1 default: clip, never hash) never reach here — and clipping the result
    /// to the cell is FS-03's, which is what makes the <c>max(1, …)</c> safe rather than an
    /// overflow: a column too narrow for one <c>#</c> still shows the one <c>#</c> rule 4 asks for,
    /// clipped.</para>
    /// <para>The <c>#</c> is rule 4's own character and is spelled here rather than shared with
    /// §6 step 1.4's fill character: the two are pinned by different sections for different reasons
    /// — this one replaces a display that overflowed, that one *is* the display of a value no
    /// section matched — and a single constant would make an edit to either look like an edit to
    /// both.</para>
    /// </remarks>
    /// <param name="availableWidth">
    /// §17 rule 2's <c>A</c>, in points. May be negative or smaller than one <c>#</c>; rule 4's
    /// <c>max(1, …)</c> answers both with a single <c>#</c>.
    /// </param>
    /// <param name="advance">
    /// The advance of one character in the cell font, in points. Only <c>'#'</c> is asked for. Must
    /// return a finite positive width.
    /// </param>
    /// <returns>Rule 4's display: one <see cref="OutText"/> of <c>#</c> repeats.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="advance"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="availableWidth"/> is not finite, or is so large that the hashes would not fit
    /// in a string; or <paramref name="advance"/> returned a width that is not finite and positive.
    /// </exception>
    public static IReadOnlyList<OutSegment> HashFill(double availableWidth, Func<char, double> advance)
    {
        ArgumentNullException.ThrowIfNull(advance);
        RequireFinite(availableWidth);

        int count = Count(availableWidth, availableWidth, Advance(advance, '#'), minimum: 1);
        return [new OutText(new string('#', count))];
    }

    /// <summary>
    /// §17 rule 2's <c>W</c> for one display: the fixed segments' width, with the fill counted at 0.
    /// </summary>
    /// <remarks>
    /// A skip is fixed width: it draws nothing but §17 "Skip" has layout advance the pen by its
    /// character's width, so the space it reserves is width the fill cannot have.
    /// </remarks>
    private static double FixedWidth(IReadOnlyList<OutSegment> segments, Func<char, double> advance)
    {
        double width = 0;
        foreach (OutSegment segment in segments)
        {
            switch (segment)
            {
                case OutText text:
                    foreach (char ch in text.Text)
                    {
                        width += Advance(advance, ch);
                    }

                    break;

                case OutSkip skip:
                    width += Advance(advance, skip.Ch);
                    break;

                case OutFill:
                    break;

                default:
                    throw new ArgumentException(Unknown(segment), nameof(segments));
            }
        }

        return width;
    }

    /// <summary>
    /// <c>floor(width / step)</c>, not below <paramref name="minimum"/> — §17's <c>n ≥ 0</c> for a
    /// fill and rule 4's <c>max(1, …)</c> for the hash.
    /// </summary>
    /// <remarks>
    /// The upper end is a refusal rather than a clamp. §17 puts no ceiling on the count and FS-12
    /// §5's limit registry has no row for one, so capping it here would be this module inventing a
    /// limit — which <see cref="NumberFormatLimits"/> says is an FS-12 edit and a work item, never
    /// a silent addition. What is left is the arithmetic's own bound: a count past
    /// <see cref="int.MaxValue"/> is not a string, and the width that asked for it is not a cell's.
    /// </remarks>
    /// <param name="availableWidth">The caller's own argument, for the refusal's message.</param>
    /// <param name="width">What §17 divides — <c>A − W</c> for a fill, <c>A</c> for the hash.</param>
    /// <param name="step">The repeated character's advance.</param>
    /// <param name="minimum">§17's floor for this count: 0 for a fill, 1 for the hash.</param>
    /// <returns>The count.</returns>
    private static int Count(double availableWidth, double width, double step, int minimum)
    {
        double count = Math.Floor(width / step);
        if (count <= minimum)
        {
            return minimum;
        }

        if (count > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(availableWidth),
                availableWidth,
                FormattableString.Invariant(
                    $"FS-02 §17 asks for {count} repeats of a {step}pt character, which is not a string. The content width of a cell is a column width less its padding (FS-03); this is not one."));
        }

        return (int)count;
    }

    /// <summary>One character's advance, with the delegate's own contract enforced.</summary>
    /// <remarks>
    /// Not defensive scaffolding: a zero advance makes §17's division a count no
    /// <see cref="int"/> holds and a negative one makes it run the wrong way, so the delegate's
    /// contract is load-bearing arithmetic rather than a nicety. It is checked here, at the one
    /// place every call goes through, and named as the argument it belongs to — the same shape
    /// <see cref="INumberFormatEngine.Compile"/> gives a wrong-sized palette.
    /// </remarks>
    private static double Advance(Func<char, double> advance, char ch)
    {
        double width = advance(ch);
        if (!double.IsFinite(width) || width <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(advance),
                width,
                FormattableString.Invariant(
                    $"The advance of '{ch}' in the cell font must be finite and positive; FS-02 §17 divides the remaining width by it."));
        }

        return width;
    }

    /// <summary>
    /// The width has to be a number: §17's <c>floor</c> of a NaN is not a count, and the
    /// <c>n ≥ 0</c> and <c>max(1, …)</c> clamps below would silently answer 0 and 1 for it.
    /// </summary>
    private static void RequireFinite(double availableWidth)
    {
        if (!double.IsFinite(availableWidth))
        {
            throw new ArgumentOutOfRangeException(
                nameof(availableWidth),
                availableWidth,
                "FS-02 §17's available content width is a measurement in points (FS-03), so it is "
                + "finite. A negative width is admitted — the fill's n ≥ 0 and rule 4's max(1, …) "
                + "are what answer it.");
        }
    }

    /// <summary>
    /// The <see cref="OutSegment"/> hierarchy is closed (its constructor is inaccessible outside
    /// its own file), so this is unreachable from outside this assembly and exists to make a fourth
    /// segment kind added here fail loudly rather than be dropped from a display.
    /// </summary>
    /// <param name="segment">The segment neither switch above matched.</param>
    /// <returns>The message.</returns>
    private static string Unknown(OutSegment segment) =>
        $"FS-02 §1 defines three segment kinds and {segment.GetType().Name} is not one of them.";
}
