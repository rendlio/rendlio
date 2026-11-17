using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §8.5's division of a cell's text into the visual lines a page draws — step 1's hard breaks,
/// over the styled runs FS-06 §6 shapes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Step 1 only, and that is the whole of what this release can divide on.</b> §8.5 breaks a
/// cell's text at two kinds of place: literal LF, which "always ends a line", and the UAX #14
/// opportunities step 2's greedy fill chooses among. The first needs nothing but the string and is
/// here. The second needs a line-break-opportunity classification, and <b>this type consumes
/// none</b> — the front's ruling is that Unicode segmentation comes from the FS-06 front
/// (<see cref="GraphemeSegmenter"/> is the standing precedent for UAX #29) and is never derived ad
/// hoc in this assembly, because a wrong break class moves a line count, which moves a row height
/// (§3.2 step 3), which moves a page count. So step 2 arrives separately, and what a cell that
/// needed a soft break gets meanwhile is recorded rather than approximated — see
/// <c>CellContentLayout.WrapUnsupportedDetail</c>.
/// </para>
/// <para>
/// The claim above is deliberately about what this pass does and not about what
/// <c>Rendlio.Text</c> contains: an assembly that describes another assembly's contents goes stale
/// the moment that one changes, and nothing in the tree checks such a sentence.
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
/// content is a <c>.notdef</c> box on the page.
/// </para>
/// <para>
/// Pure: a function of its argument, no state, no culture, no clock (FS-03 §1, FS-00 §3 R4). The
/// line count it yields is what §3.2 step 3's "line count from §8.5" reads, through
/// <see cref="CellContent.LineCount"/>.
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
