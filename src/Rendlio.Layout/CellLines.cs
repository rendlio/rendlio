using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// What FS-03 §8.5 step 2's greedy fill needs beyond the text: the width a line is filled to, and
/// the shaped width of a candidate prefix.
/// </summary>
/// <param name="AvailablePt">
/// §8.5 step 2's own width — <c>wIn − indentPt</c> (§8.1, §8.4), in points. The <c>+ EPS</c> the
/// step compares with is <see cref="LayoutConstants.Eps"/> and is added where the comparison is
/// made, so one caller cannot pass a width that has already absorbed it and a second one that has
/// not.
/// </param>
/// <param name="Measure">
/// One candidate prefix's shaped advance, in points — <see cref="TextShaper.Measure"/> bound to the
/// cell, and deliberately not <c>ShapeCell</c>: a fill asks about prefixes the page will not draw,
/// and FS-06 §6.7's per-cell entries belong to the one shaping that does. The same route §8.1's
/// width rules and §8.7's search already probe through.
/// </param>
internal readonly record struct LineFill(double AvailablePt, Func<IReadOnlyList<StyledRun>, double> Measure);

/// <summary>
/// FS-03 §8.5's division of a cell's text into the visual lines a page draws — step 1's hard breaks
/// and step 2's greedy fill, over the styled runs FS-06 §6 shapes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Both steps, and the second one only where §8.5's trigger asked for it.</b> §8.5 breaks a
/// cell's text at two kinds of place: literal LF, which "always ends a line", and the UAX #14
/// opportunities step 2's greedy fill chooses among. The first needs nothing but the string
/// (<see cref="HardLines"/>). The second needs a line-break-opportunity classification, and <b>this
/// type derives none</b> — it consumes <see cref="LineBreaker"/>, because the front's ruling is that
/// Unicode segmentation comes from the FS-06 front (<see cref="GraphemeSegmenter"/> is the standing
/// precedent for UAX #29) and is never derived ad hoc in this assembly: a wrong break class moves a
/// line count, which moves a row height (§3.2 step 3), which moves a page count.
/// </para>
/// <para>
/// The claim above is deliberately about where this pass gets its classification and not about what
/// <c>Rendlio.Text</c> contains beyond the one API named: an assembly that describes another
/// assembly's contents goes stale the moment that one changes, and nothing in the tree checks such
/// a sentence.
/// </para>
/// <para>
/// <b>Hard breaks are unconditional.</b> Every §8 path that lays text out divides on LF: §8.5 states
/// it for <c>wrapText=1</c>, its closing paragraph states it provisionally for <c>wrapText=0</c>
/// (OPEN-7), §8.6 step 1 lays rotated text out as "unrotated lines (hard LF only)", and §8.7 shrinks
/// "multi-line (hard LF) content". There is no §8 rule under which an LF does not end a line, so
/// this takes no flag for it.
/// </para>
/// <para>
/// <b>Over runs and not over the string</b>, so FS-02 §12 rule 3's rich text survives the division:
/// a run that spans an LF becomes one run on each side, each keeping its own face, size, colour and
/// <c>vertAlign</c>. Splitting the concatenated characters instead would break at the right place
/// and lose which run each side came from.
/// </para>
/// <para>
/// <b>The LF itself is dropped</b> rather than carried into a line's runs. It is a break and not a
/// character to shape: FS-06 §6.1 filters what it filters, and a U+000A handed to the shaper as
/// content is a <c>.notdef</c> box on the page. A soft break drops nothing — the units UAX #14
/// yields tile the string, so every character of a filled line is a character of some unit.
/// </para>
/// <para>
/// Pure: a function of its arguments, no state, no culture, no clock (FS-03 §1, FS-00 §3 R4) — the
/// measure the fill is handed is the only thing it does not itself compute, and that is
/// <see cref="TextShaper.Measure"/>, which is pure on the same terms. The line count it yields is
/// what §3.2 step 3's "line count from §8.5" reads, through <see cref="CellContent.LineCount"/>.
/// </para>
/// </remarks>
internal static class CellLines
{
    /// <summary>§8.5 step 1's break character — "literal LF (U+000A) in the string always ends a line".</summary>
    internal const char HardBreak = '\n';

    /// <summary>
    /// Divides one stretch of styled runs at its hard breaks (§8.5 step 1).
    /// </summary>
    /// <param name="runs">The runs, in text order.</param>
    /// <returns>
    /// One list of runs per line, in order; always at least one, and never fewer than the number of
    /// hard breaks plus one. A line whose text was empty — text opening with an LF, or two adjacent
    /// LFs — is an empty list, which is a line that occupies §8.3's block height and draws nothing.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> or one of its members is <see langword="null"/>.</exception>
    /// <remarks>
    /// Runs of no characters are dropped as they are produced: a run whose whole text was consumed
    /// by the break on either side of it has nothing to shape, and an empty run reaching
    /// <see cref="TextShaper.ShapeCell"/> would be a segment in the shaped result that no line
    /// draws from.
    /// </remarks>
    internal static List<List<StyledRun>> HardLines(IReadOnlyList<StyledRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        List<List<StyledRun>> lines = [];
        List<StyledRun> current = [];

        foreach (StyledRun run in runs)
        {
            ArgumentNullException.ThrowIfNull(run);

            int start = 0;
            int at;
            while ((at = run.Text.IndexOf(HardBreak, start)) >= 0)
            {
                Append(current, run, start, at - start);
                lines.Add(current);
                current = [];
                start = at + 1;
            }

            Append(current, run, start, run.Text.Length - start);
        }

        lines.Add(current);
        return lines;
    }

    /// <summary>
    /// Divides one stretch of styled runs the way §8.5 asks for the cell: at its hard breaks
    /// (step 1), and then — when the cell wraps — filling each of those into as many lines as its
    /// width takes (step 2).
    /// </summary>
    /// <param name="runs">The runs, in text order.</param>
    /// <param name="fill">§8.5 step 2's fill, or <see langword="null"/> for a cell that does not wrap.</param>
    /// <returns>The lines, in order; always at least one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> or one of its members is <see langword="null"/>.</exception>
    /// <remarks>
    /// Step 1 first and unconditionally, because §8.5 states it that way and because the two are not
    /// interchangeable: a hard break ends a line however much room is left on it, so a fill run over
    /// the undivided string would have to re-discover the LFs it had already been told about. The
    /// order also keeps step 2's input to what it can measure — a string with no LF in it.
    /// </remarks>
    internal static List<List<StyledRun>> Lines(IReadOnlyList<StyledRun> runs, LineFill? fill)
    {
        List<List<StyledRun>> hard = HardLines(runs);
        if (fill is not LineFill step2)
        {
            return hard;
        }

        List<List<StyledRun>> filled = [];
        foreach (List<StyledRun> line in hard)
        {
            Fill(line, step2, filled);
        }

        return filled;
    }

    /// <summary>
    /// FS-03 §8.5 step 2 for one hard-break segment: "compute UAX #14 line-break opportunities over
    /// the logical string; greedy fill: place the longest prefix of break-units whose shaped width
    /// ≤ <c>wIn − indentPt + EPS</c>; a single break-unit wider than the line is placed alone and
    /// overflows (clipped by §8.10)".
    /// </summary>
    /// <param name="line">One line of <see cref="HardLines"/> — its runs carry no LF.</param>
    /// <param name="fill">The width to fill to and the measure to fill by.</param>
    /// <param name="into">The lines produced, appended in order; at least one per call.</param>
    /// <remarks>
    /// <para>
    /// <b>The prefix is measured whole, and that is the section's own arithmetic.</b> "The shaped
    /// width of a prefix" is not the sum of its units' widths: shaping is contextual, so a kern or a
    /// ligature across a unit boundary belongs to neither unit alone. So each candidate is measured
    /// as one shaped stretch, which costs one measurement per unit over the whole segment — a unit
    /// is measured as the last of a prefix that fits, or as the first of the line it starts, and
    /// never more than twice.
    /// </para>
    /// <para>
    /// <b><see cref="LineBreakUnit.Mandatory"/> is deliberately not read, and that is not an
    /// oversight.</b> §8.5 says which characters end a line unconditionally, and it says it in step
    /// 1, naming exactly one: "literal LF (U+000A)". Step 2 is a <em>fill</em> — it chooses among
    /// opportunities by width — and reading UAX #14's LB4/LB5 as four more unconditional break
    /// characters would add U+000B, U+000C (both already dropped by FS-06 §6.1), U+0085, U+2028,
    /// U+2029 and a lone CR to a set the FS closed, which is a rule the FS does not state. So those
    /// characters reach the shaper exactly as they do in a cell that does not wrap at all: this
    /// step changes nothing about them. FS-03 <b>OPEN-40</b> owns the question and names the probe.
    /// </para>
    /// <para>
    /// <b>Trailing spaces are inside the measured prefix</b>, because UAX #14's LB7 does not break
    /// before a space and so glues one to the end of the unit it follows. §8.5 step 2 measures "the
    /// longest prefix of break-units", and a unit is what that annex says it is; subtracting a
    /// trailing space's advance before comparing would be a rule §8.5 does not state, and it can
    /// move a line count. OPEN-40 owns that too.
    /// </para>
    /// </remarks>
    private static void Fill(List<StyledRun> line, LineFill fill, List<List<StyledRun>> into)
    {
        string logical = Logical(line);
        IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment(logical);
        if (units.Count <= 1)
        {
            // Nothing to choose among: a segment of no characters is the empty line §8.3 still pays
            // for, and one indivisible unit is placed alone whether or not it fits — which is what
            // the whole line already is. Neither case is measured, and neither is copied.
            into.Add(line);
            return;
        }

        int start = 0;
        for (int index = 0; index < units.Count; index++)
        {
            LineBreakUnit unit = units[index];

            // The segment's first unit is placed unmeasured, and every line after a break opens with
            // the unit that caused it — so a line always has one unit on it before anything is
            // measured. That is deliberate and it is §8.5's own answer for a unit wider than the
            // line: it "is placed alone and overflows". The alternative, comparing a one-unit prefix
            // too, could only ever choose the empty prefix and loop.
            if (index == 0)
            {
                continue;
            }

            if (fill.Measure(Slice(line, start, unit.Start + unit.Length)) <= fill.AvailablePt + LayoutConstants.Eps)
            {
                continue;
            }

            // The longest prefix that fits is the one before this unit; this unit opens the next
            // line, where it is the unit placed unmeasured by the clause above.
            into.Add(Slice(line, start, unit.Start));
            start = unit.Start;
        }

        // A segment the fill never broke is the segment itself, uncopied — the case every wrapped
        // cell narrower than its column takes.
        into.Add(start == 0 ? line : Slice(line, start, logical.Length));
    }

    /// <summary>One line's runs as the single string UAX #14 is asked about.</summary>
    /// <param name="line">The runs, in text order.</param>
    /// <returns>Their concatenation — the "logical string" of §8.5 step 2.</returns>
    /// <remarks>
    /// The concatenation and not each run separately: a break opportunity is a property of the
    /// characters around a position, and a rich run boundary is not one of them. Splitting first
    /// would make <c>Ex</c>+<c>cel</c> break where <c>Excel</c> does not.
    /// </remarks>
    private static string Logical(List<StyledRun> line) =>
        line.Count switch
        {
            0 => string.Empty,
            1 => line[0].Text,
            _ => string.Concat(line.Select(static run => run.Text)),
        };

    /// <summary>
    /// The runs covering <c>[start, end)</c> of a line's logical string, each keeping the face,
    /// size, colour and <c>vertAlign</c> of the run it came from.
    /// </summary>
    /// <param name="line">The runs, in text order.</param>
    /// <param name="start">The slice's first index into the concatenation.</param>
    /// <param name="end">One past the slice's last index.</param>
    /// <returns>The runs; empty when the range is.</returns>
    private static List<StyledRun> Slice(List<StyledRun> line, int start, int end)
    {
        List<StyledRun> slice = [];
        int at = 0;
        foreach (StyledRun run in line)
        {
            int from = Math.Max(start, at);
            int to = Math.Min(end, at + run.Text.Length);
            Append(slice, run, from - at, to - from);
            at += run.Text.Length;
            if (at >= end)
            {
                break;
            }
        }

        return slice;
    }

    /// <summary>Adds one run's slice to a line, unless the slice is empty.</summary>
    private static void Append(List<StyledRun> line, StyledRun run, int start, int length)
    {
        if (length <= 0)
        {
            return;
        }

        // The whole run, undivided, is the common case and keeps its own instance: a `with` that
        // copied the same string back would allocate a record per run of every cell on the page.
        line.Add(
            start == 0 && length == run.Text.Length
                ? run
                : run with { Text = run.Text.Substring(start, length) });
    }
}
