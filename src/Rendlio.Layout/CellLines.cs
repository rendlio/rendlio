using System.Globalization;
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
/// <para>
/// It is the width of a whole line, and a line the fill opens is one. What the line a stretch begins on carries
/// already is <see cref="LineShare"/>, stated per call, because it is a fact about one stretch.
/// </para>
/// </param>
/// <param name="Measure">
/// One candidate prefix's shaped advance, in points — <see cref="TextShaper.Measure"/> bound to the
/// cell, and deliberately not <c>ShapeCell</c>: a fill asks about prefixes the page will not draw,
/// and FS-06 §6.7's per-cell entries belong to the one shaping that does. The same route §8.1's
/// width rules and §8.7's search already probe through.
/// </param>
/// <param name="Cell">
/// Whether this is the text of a cell, which Excel divides in a way of its own (<see cref="CellLines"/>):
/// between words only at a space or behind a hyphen, and inside a word that is longer than a whole line. The hyphen
/// a line ends in may stand over its edge.
/// </param>
/// <param name="Shape">
/// Whether this is the text of a shape. Excel divides it as a cell's, but a line may also end beside a Chinese,
/// Japanese or Korean character, and no hyphen stands over the edge (FS-19 §7.2).
/// </param>
/// <param name="MostLines">How many lines there are at most; what comes after them is left out.</param>
/// <param name="Checkpoint">
/// Called while places for a line to end at are looked for, every so many letters (FS-12 §6), or <see langword="null"/>. A
/// text may have none for a very long time, and nothing is measured meanwhile.
/// </param>
internal readonly record struct LineFill(
    double AvailablePt,
    Func<IReadOnlyList<StyledRun>, double> Measure,
    bool Cell = false,
    bool Shape = false,
    int MostLines = int.MaxValue,
    Action? Checkpoint = null);

/// <summary>
/// What the line a stretch of text begins on carries already, in the place of which nothing of the stretch can stand.
/// </summary>
/// <param name="ConsumedPt">
/// The width already on that line, in points: how far a shape's first line begins from the others (FS-19 §7.3).
/// </param>
internal readonly record struct LineShare(double ConsumedPt)
{
    /// <summary>
    /// A stretch that has its line to itself, as the text of every cell has.
    /// </summary>
    internal static LineShare None => default;
}

/// <summary>
/// FS-03 §8.5's division of a cell's text into the visual lines a page draws — step 1's hard breaks
/// and step 2's greedy fill, over the styled runs FS-06 §6 shapes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Both steps, and the second one only where §8.5's trigger asked for it.</b> §8.5 breaks a
/// cell's text at two kinds of place: literal LF, which "always ends a line", and the ends of words
/// step 2's greedy fill chooses among. The first needs nothing but the string (<see cref="HardLines"/>).
/// </para>
/// <para>
/// <b>What a word is depends on whose text it is.</b> Excel ends a line of a cell behind a blank or a hyphen
/// and knows nothing of UAX #14, so a cell's words are found here (<see cref="Words"/>). A shape's are the
/// opportunities of <see cref="LineBreaker"/> that Excel takes there (<see cref="ShapeWords"/>). A wrong word
/// moves a line count, which moves a row height (§3.2 step 3), which moves a page count.
/// </para>
/// <para>
/// <b>Every line feed ends a line here.</b> Whether a cell asks at all is the caller's: without <c>wrapText</c> a line
/// feed is nothing (§8.5, measured), and the caller drops it first.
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

    /// <summary>The tab, whose place in a cell stays empty (<see cref="PrintedText.HiddenPt"/>).</summary>
    internal const char Tab = '\t';

    /// <summary>U+00AD, which Excel prints as a hyphen wherever it stands, and ends no line at (measured).</summary>
    internal const char SoftHyphen = (char)0xAD;

    /// <summary><see cref="HardBreak"/> as a string.</summary>
    internal const string HardBreakText = "\n";

    /// <summary>
    /// What stays in a run where a tab, or a line feed that ends no line, is cut out of it: a control character, which
    /// draws nothing (FS-06 §6 step 1) and kerns the letters beside it as those two do (step 5).
    /// </summary>
    internal const string KerningMarkText = "\v";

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
    internal static List<List<StyledRun>> HardLines(IReadOnlyList<StyledRun> runs) =>
        [.. HardDivisions(runs).Select(static line => line.Runs)];

    /// <summary>The same lines, each with the run whose line feed ends it (§3.2 measures both).</summary>
    /// <param name="runs">The runs, in text order.</param>
    /// <returns>The lines; always at least one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> or one of its members is <see langword="null"/>.</exception>
    internal static List<CellLine> Hard(IReadOnlyList<StyledRun> runs) =>
        [.. HardDivisions(runs).Select(static line => new CellLine(line.Runs, line.Feed))];

    /// <summary>
    /// <see cref="HardLines"/> with each slice's source — the index, into <paramref name="runs"/>, of
    /// the run it was cut from.
    /// </summary>
    /// <param name="runs">The runs, in text order.</param>
    /// <returns>One division per line, in order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> or one of its members is <see langword="null"/>.</exception>
    private static List<Divided> HardDivisions(IReadOnlyList<StyledRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        List<Divided> lines = [];
        var current = Divided.Empty();

        for (int source = 0; source < runs.Count; source++)
        {
            StyledRun run = runs[source];
            ArgumentNullException.ThrowIfNull(run);

            int start = 0;
            int at;
            while ((at = run.Text.IndexOf(HardBreak, start)) >= 0)
            {
                Append(current, source, run, start, at - start);
                lines.Add(current with { Feed = run });
                current = Divided.Empty();
                start = at + 1;
            }

            Append(current, source, run, start, run.Text.Length - start);
        }

        lines.Add(current);
        return lines;
    }

    /// <summary>
    /// §8.5 step 2 for a cell and for a shape: the greedy fill as Excel makes it.
    /// </summary>
    /// <remarks>
    /// Read off Excel, some two hundred texts in ten column widths each (FS-03 §8.5). Spaces at the end of a
    /// line hang over its edge and weigh nothing, and in a cell one hyphen too. A word that is longer than a whole line starts a line of its
    /// own and is cut wherever the line ends, between two characters; what is left of it shares its last line
    /// with the words that follow.
    /// <para>
    /// How many words fit is asked in steps that double, so that a line of thousands of words, as a range merged over
    /// hundreds of columns has it, is measured a few times and not once for every word.
    /// </para>
    /// </remarks>
    private static IEnumerable<Divided> FillWords(
        Divided line,
        string logical,
        LineFill fill,
        double consumedPt)
    {
        double available = fill.AvailablePt - consumedPt;
        int start = 0;

        // Looked for as far as they are asked for: who wants the first lines alone does not pay for the whole text.
        using IEnumerator<(int Start, int End)> rest = (fill.Shape ? ShapeWords(logical, fill.Checkpoint) : Words(logical)).GetEnumerator();
        List<(int Start, int End)> words = [];
        for (int word = 0; Has(word); word++)
        {
            bool grows = true;
            for (int step = 1; step > 0 && Has(word); step = grows ? step * 2 : step / 2)
            {
                int next = Has(word + step - 1) ? word + step : words.Count;
                if (Fits(words[next - 1].End))
                {
                    word = next;
                }
                else
                {
                    grows = false;
                }
            }

            if (!Has(word))
            {
                break;
            }

            (int wordStart, int end) = words[word];
            if (wordStart > start)
            {
                yield return Slice(line, start, wordStart);
                start = wordStart;
                available = fill.AvailablePt;
            }

            foreach (int cut in Cuts(line, logical, start, Weighed(logical, start, end, fill.Cell), fill, available))
            {
                yield return Slice(line, start, cut);
                start = cut;
                available = fill.AvailablePt;
            }
        }

        yield return start == 0 ? line : Slice(line, start, logical.Length);

        bool Has(int word)
        {
            while (words.Count <= word && rest.MoveNext())
            {
                words.Add(rest.Current);
            }

            return word < words.Count;
        }

        bool Fits(int to) =>
            fill.Measure(Slice(line, start, Weighed(logical, start, to, fill.Cell)).Runs) <= available + LayoutConstants.Eps;
    }

    /// <summary>
    /// Where a word that is longer than a line is cut: each part is the longest that fits, and at least one
    /// character. Nothing when the word fits whole.
    /// </summary>
    /// <remarks>
    /// A part is looked for from its first character on, in steps that double: what is measured is a few times
    /// what a line holds, however long the word is.
    /// </remarks>
    private static IEnumerable<int> Cuts(Divided line, string logical, int start, int end, LineFill fill, double available)
    {
        int[] characters = StringInfo.ParseCombiningCharacters(logical[start..end]);
        bool Fits(int from, int to) =>
            fill.Measure(Slice(
                line,
                start + characters[from],
                to == characters.Length ? end : start + characters[to]).Runs) <= available + LayoutConstants.Eps;

        int at = 0;
        while (characters.Length - at > 1)
        {
            // The first `fits` characters fit, or are the one that a line must take; `fails` do not, or are
            // more than the word has left.
            int left = characters.Length - at;
            int fits = 1;
            int fails = 2;
            while (fails <= left && Fits(at, at + fails))
            {
                fits = fails;
                fails *= 2;
            }

            fails = Math.Min(fails, left + 1);
            while (fails - fits > 1)
            {
                int middle = fits + ((fails - fits) / 2);
                if (Fits(at, at + middle))
                {
                    fits = middle;
                }
                else
                {
                    fails = middle;
                }
            }

            if (fits == left)
            {
                yield break;
            }

            at += fits;
            yield return start + characters[at];
            available = fill.AvailablePt;
        }
    }

    /// <summary>
    /// The end of what a stretch weighs: without the spaces it closes with, and in a cell without the hyphen
    /// before them. Of a shape's text the whole of it when nothing else is left; in a cell that weighs nothing (measured).
    /// </summary>
    private static int Weighed(string logical, int start, int end, bool cell)
    {
        int weighed = end;
        while (weighed > start && logical[weighed - 1] == ' ')
        {
            weighed--;
        }

        if (weighed == start)
        {
            return cell ? start : end;
        }

        return cell && logical[weighed - 1] == '-' && weighed - 1 > start ? weighed - 1 : weighed;
    }

    /// <summary>
    /// The pieces of a cell's text a line may end between: Excel ends one behind a blank and behind a hyphen,
    /// and nowhere else.
    /// </summary>
    /// <param name="logical">The text, without a line feed.</param>
    /// <returns>Where each word starts and ends, the blanks behind it included; nothing for an empty text.</returns>
    /// <remarks>
    /// The same in every script but those with a dictionary (FS-06 §12): Korean, Chinese and Japanese words are not
    /// divided between two characters, only cut like any other that is longer than a line. A blank is U+0020 alone and a
    /// hyphen is U+002D alone. The no-break, em and ideographic spaces, the tab, the dashes and the soft hyphen
    /// end no word, and what stands beside the blank does not matter: a bracket or a quotation mark, say.
    /// </remarks>
    private static IEnumerable<(int Start, int End)> Words(string logical)
    {
        int start = 0;
        for (int at = 1; at < logical.Length; at++)
        {
            if (EndsWord(logical, at))
            {
                yield return (start, at);
                start = at;
            }
        }

        if (logical.Length > 0)
        {
            yield return (start, logical.Length);
        }
    }

    /// <summary>
    /// The pieces of a shape's text a line may end between: a cell's words, and some of FS-06 §12's opportunities
    /// as well. A slash, a comma or an at-sign ends no line there either.
    /// </summary>
    private static IEnumerable<(int Start, int End)> ShapeWords(string logical, Action? checkpoint)
    {
        // Worked out once a text needs them, which one of letters, spaces and hyphens does not, and as far as the words
        // are asked for: what a box shows may be the first lines of a text of a hundred million letters.
        using IEnumerator<LineBreakUnit> opportunities = LineBreaker.Units(logical, checkpoint).GetEnumerator();
        int opportunity = 0;
        bool IsOpportunity(int at)
        {
            while (opportunity < at && opportunities.MoveNext())
            {
                opportunity = opportunities.Current.Start;
            }

            return opportunity == at;
        }

        int start = 0;
        for (int at = 1; at < logical.Length; at++)
        {
            if (EndsWord(logical, at) || (EndsShapeWord(logical, at) && IsOpportunity(at)))
            {
                yield return (start, at);
                start = at;
            }
        }

        if (logical.Length > 0)
        {
            yield return (start, logical.Length);
        }
    }

    /// <summary>Behind a space or a hyphen, whatever follows: a digit, a full stop, another hyphen.</summary>
    private static bool EndsWord(string logical, int at) => logical[at - 1] is ' ' or '-' && logical[at] != ' ';

    private static bool EndsShapeWord(string logical, int at) =>
        char.IsWhiteSpace(logical[at - 1])
        || logical[at - 1] is '\u00AD' or '\u2013' or '\u2014'
        || logical[at - 1] >= FirstWithoutSpaces
        || logical[at] >= FirstWithoutSpaces;

    /// <summary>The first code unit of the scripts whose characters a line of a shape may end between.</summary>
    private const char FirstWithoutSpaces = '\u2E80';

    /// <summary>
    /// Divides one stretch of styled runs the way §8.5 asks for the cell: at its hard breaks
    /// (step 1), and then — when the cell wraps — filling each of those into as many lines as its
    /// width takes (step 2).
    /// </summary>
    /// <param name="runs">The runs, in text order.</param>
    /// <param name="fill">§8.5 step 2's fill, or <see langword="null"/> for a cell that does not wrap.</param>
    /// <param name="share">
    /// What the line this stretch begins on carries already: <see cref="LineShare.None"/> for the text of a cell. Ignored
    /// when <paramref name="fill"/> is <see langword="null"/>: a cell that does not wrap has no width comparison to make.
    /// </param>
    /// <returns>The lines, in order; always at least one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> or one of its members is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// Step 1 first and unconditionally, because §8.5 states it that way and because the two are not
    /// interchangeable: a hard break ends a line however much room is left on it, so a fill run over
    /// the undivided string would have to re-discover the LFs it had already been told about. The
    /// order also keeps step 2's input to what it can measure — a string with no LF in it.
    /// </para>
    /// <para>
    /// <b>The share reaches the first segment and no other</b>, for the same reason: a hard break ends the line it is on.
    /// </para>
    /// </remarks>
    internal static List<List<StyledRun>> Lines(IReadOnlyList<StyledRun> runs, LineFill? fill, LineShare share) =>
        Lines(runs, fill, share, out _);

    /// <inheritdoc cref="Lines(IReadOnlyList{StyledRun}, LineFill?, LineShare)"/>
    /// <param name="runs">The runs, in text order.</param>
    /// <param name="fill">§8.5 step 2's fill, or <see langword="null"/> for a cell that does not wrap.</param>
    /// <param name="share">What the line this stretch begins on carries besides it.</param>
    /// <param name="softBreakTaken">
    /// Whether step 2's fill divided one of step 1's segments into more than one line — the first of
    /// the two arms §8.5's closing paragraph gives for "a cell that <b>needed</b> a soft break", and
    /// the fact only the division knows. <see langword="false"/> for a cell that does not wrap, and
    /// for one every segment of which fitted the line it began on.
    /// </param>
    /// <remarks>
    /// <para>
    /// <b>The flag is the division's own count and not a re-derivation of it.</b> A caller could
    /// compare the returned line count with <see cref="HardLines"/>', and would divide the text twice for it. The count that
    /// answers the question is the one this loop already has.
    /// </para>
    /// <para>
    /// The <em>other</em> arm — a single break-unit "placed alone" and overflowing — is deliberately
    /// not answered here: this type never measures a lone unit (the early return in
    /// <see cref="Fill"/> is what keeps the ordinary one-word wrapped cell free of a shaping it does
    /// not need), and the finished width of the line it lands on is measured by the caller anyway,
    /// at the size the page draws it at. See <c>CellContentLayout.ReportLineBreak</c>.
    /// </para>
    /// </remarks>
    internal static List<List<StyledRun>> Lines(
        IReadOnlyList<StyledRun> runs,
        LineFill? fill,
        LineShare share,
        out bool softBreakTaken) =>
        [.. Divisions(runs, fill, share, out softBreakTaken).Select(static line => line.Runs)];

    /// <inheritdoc cref="Lines(IReadOnlyList{StyledRun}, LineFill?, LineShare, out bool)"/>
    /// <param name="runs">The runs, in text order.</param>
    /// <param name="fill">§8.5 step 2's fill, or <see langword="null"/> for a cell that does not wrap.</param>
    /// <param name="share">What the line this stretch begins on carries besides it.</param>
    /// <param name="softBreakTaken">Whether step 2's fill divided one of step 1's segments.</param>
    /// <param name="sources">
    /// Index-aligned with the returned lines and with each line's runs: the position, in
    /// <paramref name="runs"/>, of the run each slice was cut from.
    /// </param>
    /// <remarks>
    /// <para>
    /// <b>Why the division answers this rather than a caller re-deriving it.</b> FS-06 §8's unit is
    /// "the run whose <c>u</c> and <c>strike</c> asked for the decoration", so a caller that decorates
    /// a divided cell needs one <c>RunDecoration</c> per slice — and a slice carries no trace of the
    /// run it came from: <see cref="Append"/> keeps the whole run's own instance but produces
    /// <c>run with { Text = … }</c> for a partial one, and two rich runs that differ only in their
    /// <c>strike</c> are the same <see cref="StyledRun"/>. A caller could recover the mapping by walking
    /// the divided lines against the original runs and matching text lengths with the hard breaks
    /// skipped, and that would be a second reading of step 1's own division — right until this file's
    /// LF handling moved. The division already knows the answer; this is where it says it.
    /// </para>
    /// <para>
    /// A line the division left empty has an empty source list, not a missing one, so the two lists
    /// index alike at every level.
    /// </para>
    /// </remarks>
    internal static List<List<StyledRun>> Lines(
        IReadOnlyList<StyledRun> runs,
        LineFill? fill,
        LineShare share,
        out bool softBreakTaken,
        out List<List<int>> sources) =>
        Lines(runs, fill, share, out softBreakTaken, out sources, out _);

    /// <inheritdoc cref="Lines(IReadOnlyList{StyledRun}, LineFill?, LineShare, out bool, out List{List{int}})"/>
    /// <param name="runs">The runs, in text order.</param>
    /// <param name="fill">§8.5 step 2's fill, or <see langword="null"/> for a cell that does not wrap.</param>
    /// <param name="share">What the line this stretch begins on carries besides it.</param>
    /// <param name="softBreakTaken">Whether step 2's fill divided one of step 1's segments.</param>
    /// <param name="sources">Where each run of each line was cut from.</param>
    /// <param name="feeds">
    /// For each line the run whose line feed ends it, or <see langword="null"/>: a line feed is as high as the font it is
    /// written in, although nothing of it is drawn (§8.3).
    /// </param>
    internal static List<List<StyledRun>> Lines(
        IReadOnlyList<StyledRun> runs,
        LineFill? fill,
        LineShare share,
        out bool softBreakTaken,
        out List<List<int>> sources,
        out List<StyledRun?> feeds)
    {
        List<Divided> divided = Divisions(runs, fill, share, out softBreakTaken);
        sources = [.. divided.Select(static line => line.Sources)];
        feeds = [.. divided.Select(static line => line.Feed)];
        return [.. divided.Select(static line => line.Runs)];
    }

    /// <summary>
    /// The lines <see cref="Lines(IReadOnlyList{StyledRun}, LineFill?, LineShare)"/> returns, each worked out when it
    /// is asked for: a shape whose box cuts its text off asks for no more of them than it has room for (FS-19 §7.4).
    /// </summary>
    /// <param name="runs">The runs, in text order.</param>
    /// <param name="fill">§8.5 step 2's fill, or <see langword="null"/> where no line is divided at a width.</param>
    /// <param name="share">What the lines this stretch begins and ends on carry besides it.</param>
    /// <returns>Each line's runs, and for each of them the position in <paramref name="runs"/> of the one it was cut from.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> or one of its members is <see langword="null"/>.</exception>
    internal static IEnumerable<(List<StyledRun> Runs, List<int> Sources)> OneByOne(
        IReadOnlyList<StyledRun> runs,
        LineFill? fill,
        LineShare share)
    {
        List<Divided> hard = HardDivisions(runs);
        return hard
            .SelectMany((segment, at) => fill is { } step2 ? FillSegment(segment, step2, share, at) : [segment])
            .Select(static line => (line.Runs, line.Sources));
    }

    /// <summary>The division itself — <see cref="Lines(IReadOnlyList{StyledRun}, LineFill?, LineShare, out bool)"/>'s body, keeping the sources.</summary>
    private static List<Divided> Divisions(
        IReadOnlyList<StyledRun> runs,
        LineFill? fill,
        LineShare share,
        out bool softBreakTaken)
    {
        List<Divided> hard = HardDivisions(runs);
        softBreakTaken = false;
        if (fill is not LineFill step2)
        {
            return hard;
        }

        List<Divided> filled = [];
        for (int segment = 0; segment < hard.Count && filled.Count < step2.MostLines; segment++)
        {
            int before = filled.Count;
            filled.AddRange(FillSegment(hard[segment], step2, share, segment).Take(step2.MostLines - filled.Count));

            softBreakTaken |= filled.Count - before > 1;
            filled[^1] = filled[^1] with { Feed = hard[segment].Feed };
        }

        return filled;
    }

    /// <summary>One segment of several: the first alone shares its line with what stands before the stretch.</summary>
    private static IEnumerable<Divided> FillSegment(Divided segment, LineFill fill, LineShare share, int at) =>
        Fill(segment, fill, at == 0 ? share.ConsumedPt : 0.0);

    /// <summary>
    /// FS-03 §8.5 step 2 for one hard-break segment. A cell's and a shape's go to <see cref="FillWords"/>. Any
    /// other is divided here: "compute UAX #14 line-break opportunities over the logical string; greedy fill:
    /// place the longest prefix of break-units whose shaped width ≤ <c>wIn − indentPt + EPS</c>; a single
    /// break-unit wider than the line is placed alone and overflows (clipped by §8.10)".
    /// </summary>
    /// <param name="line">One line of <see cref="HardLines"/> — its runs carry no LF.</param>
    /// <param name="fill">The width to fill to and the measure to fill by.</param>
    /// <param name="consumedPt">The width the line this segment begins on already carries, in points.</param>
    /// <returns>The lines in order, at least one, each worked out when it is asked for.</returns>
    /// <remarks>
    /// <para>
    /// <b>The prefix is measured whole, and that is the section's own arithmetic.</b> "The shaped
    /// width of a prefix" is not the sum of its units' widths: shaping is contextual, so a kern or a
    /// ligature across a unit boundary belongs to neither unit alone. So each candidate is measured
    /// as one shaped stretch: a unit is measured as the last of a prefix that fits, or as the first
    /// of the line it starts, and never more than twice.
    /// </para>
    /// <para>
    /// <b>The longest prefix of all is asked about first</b>, which is the step's own sentence read
    /// literally — "place the longest prefix … whose shaped width ≤ …" — and it is the case the
    /// ordinary wrapped cell takes: text narrower than its column, which <c>wrapText</c> set over a
    /// whole column mostly produces. That cell now costs <b>one</b> measurement instead of one per
    /// unit of a growing prefix, and the cell that does break pays one extra. The walk below is what
    /// answers the step for a segment the whole-prefix question said no to.
    /// </para>
    /// <para>
    /// <b>The width is the line's and not the segment's.</b> The comparison is made against what is
    /// left of <see cref="LineFill.AvailablePt"/> after <paramref name="consumedPt"/> until the fill
    /// breaks; every line it opens after that carries nothing, so it gets the whole width back.
    /// </para>
    /// <para>
    /// <b><see cref="LineBreakUnit.Mandatory"/> is deliberately not read, and that is not an
    /// oversight.</b> §8.5 says which characters end a line unconditionally, and it says it in step
    /// 1, naming exactly one: "literal LF (U+000A)". Step 2 is a <em>fill</em> — it chooses among
    /// opportunities by width — and reading UAX #14's LB4/LB5 as four more unconditional break
    /// characters would add U+000B, U+000C (both already dropped by FS-06 §6.1), U+0085, U+2028,
    /// U+2029 and a lone CR to a set the FS closed, which is a rule the FS does not state. So those
    /// characters reach the shaper exactly as they do in a cell that does not wrap at all: this
    /// step changes nothing about them. In a cell Excel does the same (FS-03 OPEN-40).
    /// </para>
    /// <para>
    /// <b>Trailing spaces are inside the measured prefix</b>, because UAX #14's LB7 does not break before a
    /// space and so glues one to the end of the unit it follows. In a cell and in a shape they weigh nothing
    /// (<see cref="Weighed"/>, measured).
    /// </para>
    /// </remarks>
    private static IEnumerable<Divided> Fill(Divided line, LineFill fill, double consumedPt)
    {
        string logical = Logical(line.Runs);
        return fill.Cell || fill.Shape
            ? FillWords(line, logical, fill, consumedPt)
            : FillUnits(line, logical, fill, consumedPt);
    }

    /// <summary>The division of a text that is neither a cell's nor a shape's (<see cref="Fill"/>).</summary>
    private static IEnumerable<Divided> FillUnits(
        Divided line,
        string logical,
        LineFill fill,
        double consumedPt)
    {
        IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment(logical);
        if (units.Count <= 1)
        {
            // Nothing to choose among: a segment of no characters is the empty line §8.3 still pays
            // for, and one indivisible unit is placed alone whether or not it fits — which is what
            // the whole line already is. Neither case is measured, and neither is copied.
            yield return line;
            yield break;
        }

        // What is left of the line this segment starts on, until the fill opens one of its own.
        double available = fill.AvailablePt - consumedPt;

        if (fill.Measure(line.Runs) <= available + LayoutConstants.Eps)
        {
            // The longest prefix of break-units is the segment itself, so there is nothing to choose
            // and nothing to copy. The walk below would reach the same division one measurement at a
            // time — and this way the cell that never breaks pays for one.
            yield return line;
            yield break;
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

            if (fill.Measure(Slice(line, start, unit.Start + unit.Length).Runs) <= available + LayoutConstants.Eps)
            {
                continue;
            }

            // The longest prefix that fits is the one before this unit; this unit opens the next
            // line, where it is the unit placed unmeasured by the clause above, and that line carries nothing else.
            yield return Slice(line, start, unit.Start);
            start = unit.Start;
            available = fill.AvailablePt;
        }

        // Whatever is left after the last break. It is always a proper suffix: the walk's final
        // comparison is of the whole segment, which is the measurement the clause above already
        // found too wide, so a segment that reaches here breaks at least once. The segment the fill
        // never broke — the case every wrapped cell narrower than its column takes — left uncopied
        // by that clause and never got here.
        yield return Slice(line, start, logical.Length);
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
    /// size, colour and <c>vertAlign</c> of the run it came from — and the source it came from.
    /// </summary>
    /// <param name="line">The line, in text order.</param>
    /// <param name="start">The slice's first index into the concatenation.</param>
    /// <param name="end">One past the slice's last index.</param>
    /// <returns>The division; empty when the range is.</returns>
    private static Divided Slice(Divided line, int start, int end)
    {
        var slice = Divided.Empty();
        int at = 0;
        for (int index = 0; index < line.Runs.Count; index++)
        {
            StyledRun run = line.Runs[index];
            int from = Math.Max(start, at);
            int to = Math.Min(end, at + run.Text.Length);
            Append(slice, line.Sources[index], run, from - at, to - from);
            at += run.Text.Length;
            if (at >= end)
            {
                break;
            }
        }

        return slice;
    }

    /// <summary>Adds one run's slice to a line, unless the slice is empty.</summary>
    /// <param name="line">The line being built.</param>
    /// <param name="source">
    /// Which run of the stretch this slice was cut from — the index the decorating caller reads
    /// (<see cref="Lines(IReadOnlyList{StyledRun}, LineFill?, LineShare, out bool, out List{List{int}})"/>).
    /// </param>
    /// <param name="run">The run being sliced.</param>
    /// <param name="start">The slice's first index inside <paramref name="run"/>.</param>
    /// <param name="length">Its length.</param>
    /// <remarks>
    /// The one place a run reaches a line, which is why the source is recorded here: an empty slice
    /// is dropped and a whole one keeps its instance, so a list built anywhere else would have to
    /// reproduce both of those rules.
    /// </remarks>
    private static void Append(Divided line, int source, StyledRun run, int start, int length)
    {
        if (length <= 0)
        {
            return;
        }

        // The whole run, undivided, is the common case and keeps its own instance: a `with` that
        // copied the same string back would allocate a record per run of every cell on the page.
        line.Runs.Add(
            start == 0 && length == run.Text.Length
                ? run
                : run with { Text = run.Text.Substring(start, length) });
        line.Sources.Add(source);
    }

    /// <summary>
    /// One line of a division: its runs, and the index into the stretch's own run list that each of
    /// them was cut from.
    /// </summary>
    /// <remarks>
    /// The two lists are built by one <see cref="Append"/> and are the same length by construction.
    /// A struct over two lists rather than a list of pairs, so that <see cref="Runs"/> is the
    /// <c>List&lt;StyledRun&gt;</c> every measurement and every public return here already wants and
    /// no projection is spent on the callers that do not decorate.
    /// </remarks>
    /// <param name="Runs">The line's runs, in text order.</param>
    /// <param name="Sources">Where each of them came from.</param>
    /// <param name="Feed">The run whose line feed ends the line, or <see langword="null"/>.</param>
    private readonly record struct Divided(List<StyledRun> Runs, List<int> Sources, StyledRun? Feed = null)
    {
        /// <summary>A line with nothing on it yet.</summary>
        internal static Divided Empty() => new([], []);
    }
}
