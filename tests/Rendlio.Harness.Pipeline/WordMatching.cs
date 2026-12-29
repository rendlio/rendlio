using System.Text;

namespace Rendlio.Harness.Pipeline;

/// <summary>The same text on both pages.</summary>
/// <param name="Excel">Its first word on Excel's page, as an index into that page's tokens.</param>
/// <param name="ExcelWords">How many words it is there.</param>
/// <param name="Ours">Its first word on our page.</param>
/// <param name="OurWords">How many words it is here.</param>
internal sealed record WordPair(int Excel, int ExcelWords, int Ours, int OurWords);

/// <summary>Which words two pages share.</summary>
/// <param name="Pairs">The shared ones, in Excel's order.</param>
/// <param name="Missing">Words only Excel's page holds, as indices.</param>
/// <param name="Extra">Words only our page holds, as indices.</param>
internal sealed record WordPairs(
    IReadOnlyList<WordPair> Pairs,
    IReadOnlyList<int> Missing,
    IReadOnlyList<int> Extra);

/// <summary>
/// Finds the words two pages both hold where the alignment of FS-13 §3 step 5b does not, for the page-1
/// table of §3.2.
/// </summary>
/// <remarks>
/// <para><strong>The rubric's scoring does not use this.</strong> RUBRIC §2 defines a matched pair by the
/// alignment alone, and its document is signed: what counts there changes with a new version of it.</para>
/// <para>The longest common subsequence compares two lists, and two things that are no difference on
/// paper are one in a list.</para>
/// <para><strong>A line is cut into words by the gaps between its letters</strong>, and the two
/// documents set those gaps differently: <c>Key Not Found</c> on one side is <c>KeyNotFound</c> on the
/// other. A run of words that reads the same without its blanks is the same text.</para>
/// <para><strong>Words are listed line by line, and two cells of one row need not share a line.</strong>
/// Where one stands two points higher than on the other side, it changes places with its neighbour in the
/// list. A word that stands on both pages, as far from its place as the words around it do, is there.</para>
/// <para>Both rules only ever pair equal text. A number that reads differently stays a wrong number, and
/// so does one that is right but stands in another cell.</para>
/// </remarks>
internal static class WordMatching
{
    /// <summary>
    /// How much further than its neighbour a word may stand from its place and still be the same word, in
    /// points: less than a row is high.
    /// </summary>
    internal const double Near = 12.0;

    private const int LongestWord = 200;

    /// <summary>Pairs the words of two pages.</summary>
    /// <param name="excel">Excel's page.</param>
    /// <param name="ours">The page under test.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The pairs, or null for pages too long to align (<see cref="TokenAlignment.MaxCells"/>).</returns>
    /// <exception cref="ArgumentNullException">Either page is null.</exception>
    internal static WordPairs? Pair(PageText excel, PageText ours, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(excel);
        ArgumentNullException.ThrowIfNull(ours);

        PageAlignment aligned = TokenAlignment.Align(excel.Page, excel.Texts, ours.Texts, ct);
        if (!aligned.Measured)
        {
            return null;
        }

        List<WordPair> matches = [.. aligned.Matches.Select(static match => new WordPair(match.Oracle, 1, match.Candidate, 1))];
        List<int> missing = [.. aligned.OracleOnly];
        List<int> extra = [.. aligned.CandidateOnly];

        SplitDifferently(excel, ours, matches, missing, extra);
        ListedElsewhere(excel, ours, matches, missing, extra);

        return new WordPairs([.. matches.OrderBy(static match => match.Excel)], missing, extra);
    }

    /// <summary>
    /// Takes out of two word counts what is the same text split differently.
    /// </summary>
    /// <param name="missing">Words only Excel's document holds, with how often.</param>
    /// <param name="extra">Words only the other document holds, with how often.</param>
    /// <exception cref="ArgumentNullException">Either count is null.</exception>
    internal static void Reconcile(Dictionary<string, int> missing, Dictionary<string, int> extra)
    {
        ArgumentNullException.ThrowIfNull(missing);
        ArgumentNullException.ThrowIfNull(extra);

        Join(missing, extra);
        Join(extra, missing);
    }

    private static void SplitDifferently(
        PageText excel,
        PageText ours,
        List<WordPair> matches,
        List<int> missing,
        List<int> extra)
    {
        int from = 0;
        for (int at = 0; at < missing.Count;)
        {
            bool found = false;
            for (int other = from; other < extra.Count && !found; other++)
            {
                (int left, int right) = SameRun(excel.Tokens, missing, at, ours.Tokens, extra, other);
                if (left == 0)
                {
                    continue;
                }

                matches.Add(new WordPair(missing[at], left, extra[other], right));
                missing.RemoveRange(at, left);
                extra.RemoveRange(other, right);
                from = other;
                found = true;
            }

            if (!found)
            {
                at++;
            }
        }
    }

    // Two runs of neighbouring words that read the same without the blanks between them, beginning at one
    // word each; (0, 0) when they do not, or when it is one word against one, which the alignment has
    // already judged.
    private static (int Left, int Right) SameRun(
        IReadOnlyList<NormalisedToken> left,
        List<int> leftOnly,
        int leftAt,
        IReadOnlyList<NormalisedToken> right,
        List<int> rightOnly,
        int rightAt)
    {
        var a = new StringBuilder(left[leftOnly[leftAt]].Text);
        var b = new StringBuilder(right[rightOnly[rightAt]].Text);
        int takenLeft = 1;
        int takenRight = 1;

        while (true)
        {
            int shared = Math.Min(a.Length, b.Length);
            if (!a.ToString(0, shared).Equals(b.ToString(0, shared), StringComparison.Ordinal))
            {
                return (0, 0);
            }

            if (a.Length == b.Length)
            {
                return takenLeft + takenRight == 2 ? (0, 0) : (takenLeft, takenRight);
            }

            bool grew = a.Length < b.Length
                ? Grow(a, left, leftOnly, leftAt, ref takenLeft)
                : Grow(b, right, rightOnly, rightAt, ref takenRight);
            if (!grew)
            {
                return (0, 0);
            }
        }
    }

    private static bool Grow(
        StringBuilder text,
        IReadOnlyList<NormalisedToken> tokens,
        List<int> only,
        int at,
        ref int taken)
    {
        // The next word of the page and not merely the next unpaired one: a run with a paired word in the
        // middle is not one text.
        if (at + taken >= only.Count || only[at + taken] != only[at] + taken)
        {
            return false;
        }

        text.Append(tokens[only[at + taken]].Text);
        taken++;
        return true;
    }

    private static void ListedElsewhere(
        PageText excel,
        PageText ours,
        List<WordPair> matches,
        List<int> missing,
        List<int> extra)
    {
        WordPair[] known = [.. matches];
        for (int at = 0; at < missing.Count;)
        {
            NormalisedToken word = excel.Tokens[missing[at]];
            (double across, double down) = Displacement(word, known, excel, ours);

            int best = -1;
            double least = double.MaxValue;
            for (int other = 0; other < extra.Count; other++)
            {
                NormalisedToken candidate = ours.Tokens[extra[other]];
                double x = Math.Abs(candidate.LeftPt - word.LeftPt - across);
                double y = Math.Abs(candidate.BaselineTopPt - word.BaselineTopPt - down);
                if (x <= Near && y <= Near && x + y < least
                    && string.Equals(candidate.Text, word.Text, StringComparison.Ordinal))
                {
                    best = other;
                    least = x + y;
                }
            }

            if (best < 0)
            {
                at++;
                continue;
            }

            matches.Add(new WordPair(missing[at], 1, extra[best], 1));
            missing.RemoveAt(at);
            extra.RemoveAt(best);
        }
    }

    // How far the nearest paired word stands from its place. A page whose columns are too narrow moves
    // everything on it, and a word is looked for where its neighbours went.
    private static (double Across, double Down) Displacement(
        NormalisedToken word,
        WordPair[] known,
        PageText excel,
        PageText ours)
    {
        double nearest = double.MaxValue;
        (double, double) displacement = (0.0, 0.0);
        foreach (WordPair match in known)
        {
            NormalisedToken other = excel.Tokens[match.Excel];
            double distance = Math.Abs(other.LeftPt - word.LeftPt)
                + Math.Abs(other.BaselineTopPt - word.BaselineTopPt);
            if (distance < nearest)
            {
                NormalisedToken partner = ours.Tokens[match.Ours];
                nearest = distance;
                displacement = (partner.LeftPt - other.LeftPt, partner.BaselineTopPt - other.BaselineTopPt);
            }
        }

        return displacement;
    }

    private static void Join(Dictionary<string, int> parts, Dictionary<string, int> wholes)
    {
        foreach (string whole in wholes.Keys.Order(StringComparer.Ordinal).ToArray())
        {
            while (wholes[whole] > 0 && whole.Length is > 1 and <= LongestWord && Take(whole, 0, parts, []))
            {
                wholes[whole]--;
            }
        }
    }

    // Takes the parts a word is made of out of their count, longest first; leaves the count as it was when
    // the word is not made of them.
    private static bool Take(string whole, int from, Dictionary<string, int> parts, HashSet<int> dead)
    {
        if (from == whole.Length)
        {
            return true;
        }

        for (int length = whole.Length - from; length > 0 && !dead.Contains(from); length--)
        {
            string part = whole.Substring(from, length);
            if (length == whole.Length || !parts.TryGetValue(part, out int left) || left == 0)
            {
                continue;
            }

            parts[part] = left - 1;
            if (Take(whole, from + length, parts, dead))
            {
                return true;
            }

            parts[part] = left;
        }

        dead.Add(from);
        return false;
    }
}
