using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// The cardinals FS-06 §3.1 and OPEN-20 count the metric-substitution table with: rows where the
/// arithmetic is over rows, families where it is over families.
/// </summary>
/// <remarks>
/// <para>
/// §3's table answers more requested families than it has rows — <c>Arial, Helvetica</c> share one —
/// so the two counts differ by one and every sentence above the table has to choose. Four
/// consecutive corrections have been to that choice and not to anything else: the prose said
/// "families" where the arithmetic was over rows, was corrected on the one line cited by number,
/// and stayed wrong on the lines beside it (RE-1169, then RE-1214). Nothing in this repo could see
/// any of them.
/// <see cref="MetricSubstitutionCadenceTests"/> already counts the other way, in as many words —
/// eight <c>rendered</c> occurrences for seven rows — so the engine and the spec disagreed about a
/// noun with only a reader between them.
/// </para>
/// <para>
/// <b>Both cardinals are derived from the table, not restated.</b> An assertion that spelled "eight"
/// beside a document that spells "eight" would pass by agreeing with itself and would keep passing
/// the day a row is added, split or merged — which is the one edit that moves these numbers. They
/// are read off <see cref="MetricSubstitutionTable.Published"/> instead, which
/// <see cref="MetricSubstitutionTableTests.The_table_is_exactly_the_rows_FS_06_publishes"/> holds
/// cell by cell against §3's own table. So a row edit moves the derived cardinal, the prose stops
/// matching, and this suite names the sentence to fix.
/// </para>
/// <para>
/// Read as text with the wrappers off and the whitespace flattened, for the reason
/// <see cref="Fs06OpenRowTests"/> gives: what is asserted is what the document says, not what a
/// renderer makes of it — and §3.1's sentences wrap mid-phrase, so a phrase matched against the raw
/// lines would miss the one it was written for.
/// </para>
/// </remarks>
public sealed class Fs06MetricSubstitutionCardinalsTests
{
    /// <summary>The module whose prose is normative here.</summary>
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";

    /// <summary>The grading subsection these cardinals are counted in.</summary>
    private const string GradingHeading = "### 3.1 ";

    /// <summary>The heading that ends it.</summary>
    private const string GradingEnd = "## 4. ";

    /// <summary>The Open row that commissions the measurement §3.1's grade rests on.</summary>
    private const string OpenRowMarker = "| OPEN-20 |";

    /// <summary>
    /// The two substitutes ADR-011 bundled, which is how the rows ADR-018 moved are told from the
    /// rows that were already there — the arithmetic §3.1 states about that commit ("moved N … and
    /// declined to move M … graded all N+M") is over ADR-018's own rows and no other reading of the
    /// table separates them. Named rather than positional: a row inserted above Calibri's would
    /// silently re-cut a "the first two" rule and leave the sentence graded against the wrong set.
    /// </summary>
    private static readonly string[] Adr011Substitutes = ["Carlito", "Caladea"];

    /// <summary>Whitespace a wrapped sentence can be broken on.</summary>
    private static readonly char[] Whitespace = [' ', '\t', '\r', '\n'];

    /// <summary>How this document spells a small cardinal.</summary>
    private static readonly string[] NumberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve",
    ];

    [Fact]
    public void The_table_answers_more_requested_families_than_it_has_metric_substitute_rows()
    {
        // The control, and the reason every assertion below is worth making: if the two counts were
        // equal the noun could not be wrong, and each sentence would be pinned to a number that
        // happened to be right either way. One row carrying two families is the whole distinction,
        // so it is asserted rather than assumed — §3's `Arial, Helvetica` row.
        Rows().ShouldBeGreaterThan(0, $"{Fs06} §3 declares no metric-substitute row, so this suite is reading nothing");

        Families().ShouldBe(
            Rows() + 1,
            $"{Fs06} §3's metric-substitute rows answer {Families()} requested families across "
            + $"{Rows()} rows. §3.1 and OPEN-20 count with both numbers, and every sentence there "
            + "picks one — so if they ever coincide, the sentences below stop being falsifiable and "
            + "this suite has to be rewritten rather than re-numbered.");

        MetricSubstituteRows()
            .Count(static row => row.RequestedFamilies.Length > 1)
            .ShouldBe(1, "exactly one row answers two requested families; it is what makes the two cardinals differ");

        Declined().ShouldBeGreaterThan(0, "§3's nearest-weight rows are what §3.1 says ADR-018 declined to move");

        Adr018Rows().ShouldBeInRange(
            1,
            Rows() - 1,
            "ADR-018 moved some but not all of the metric-substitute rows; ADR-011's were already there");
    }

    [Fact]
    public void Section_3_1_counts_rows_as_rows_and_families_as_families()
    {
        string grading = Region(GradingHeading, GradingEnd);

        // The sentence the convention was settled on, and the two cardinals in one clause: the
        // families are counted as families and the rows they sit on as rows.
        grading.ShouldContain(
            $"none of the {Word(Families())} families these {Word(Rows())} rows answer for",
            Case.Sensitive,
            Fix("§3.1's claim about what may be redistributed"));

        // The same set, twenty-two lines below, restated with the other noun until RE-1214.
        grading.ShouldContain(
            $"not one of the {Word(Families())} requested families is in this tree",
            Case.Sensitive,
            Fix("§3.1's \"What the grade rests on\" paragraph"));

        // ADR-018's arithmetic. It closes only over rows — the commit moved six families sitting on
        // five rows — so both the count and its noun are asserted, and the count of rows it declined
        // is the table's own nearest-weight pair rather than a number written here.
        grading.ShouldContain(
            $"moved {Word(Adr018Rows())} rows onto metric-substitute and declined to move {Word(Declined())}",
            Case.Sensitive,
            Fix("§3.1's sentence about what ADR-018 moved"));

        grading.ShouldNotContain(
            $"{Word(Rows())} requested families",
            Case.Sensitive,
            $"{Fs06} §3.1 counts the requested families with the ROW cardinal again. There are "
            + $"{Families()} of them on {Rows()} rows, because one row answers two — so the "
            + $"sentence either says {Word(Families())} families or says {Word(Rows())} rows, and "
            + "this spelling is the one that has now been written four times.");
    }

    [Fact]
    public void Open_row_20_counts_families_as_families_and_owes_one_reading_to_each()
    {
        string row = OpenRow();

        row.ShouldContain(
            $"Not one of the {Word(Families())} requested families is redistributable",
            Case.Sensitive,
            Fix("OPEN-20's statement of why nothing in this tree can check the claim"));

        row.ShouldNotContain(
            $"{Word(Rows())} requested families",
            Case.Sensitive,
            $"{Fs06} OPEN-20 counts the requested families with the ROW cardinal. Its own "
            + $"enumeration lists the Arial/Helvetica pair as one entry, so the {Rows()} is over "
            + $"rows and the families it names are {Families()}.");

        // The probe the row commissions is what the grade will eventually rest on, so it is owed per
        // requested family and not per row: the shared row asks one substitute to answer for two
        // requested families, and a task specified over rows is specified one comparison short.
        row.ShouldContain(
            $"{Word(Families())} readings",
            Case.Sensitive,
            $"OPEN-20's task commissions a reading for each of {Fs06} §3's metric-substitute rows "
            + $"and there are {Families()} requested families on them — so the row that answers two "
            + "owes two readings, or the probe measures one pair fewer than the claim covers.");

        row.ShouldContain(
            "Helvetica is on neither list",
            Case.Sensitive,
            "OPEN-20 sends the probe to a rig stocked with Office's fonts and Windows', and "
            + "Helvetica is in neither set. The row has to say so, or the reading it cannot take is "
            + "the one a later reader assumes Arial's stood in for.");
    }

    /// <summary>The rows §3's table gives the <c>metric-substitute</c> reason.</summary>
    /// <returns>Those rows, in the table's order.</returns>
    private static MetricSubstitutionRow[] MetricSubstituteRows() =>
    [
        .. MetricSubstitutionTable.Published
            .Where(static row => row.Reason == FontSubstitutionReason.MetricSubstitute),
    ];

    /// <summary>How many rows §3's table grades on the metric-compatibility claim.</summary>
    /// <returns>The row count.</returns>
    private static int Rows() => MetricSubstituteRows().Length;

    /// <summary>How many requested families those rows answer for.</summary>
    /// <returns>The family count, which exceeds the row count by the shared row.</returns>
    private static int Families() => MetricSubstituteRows().Sum(static row => row.RequestedFamilies.Length);

    /// <summary>The nearest-weight rows — what §3.1 says ADR-018 declined to move.</summary>
    /// <returns>Their count.</returns>
    private static int Declined() => MetricSubstitutionTable.Published.Count(static row => row.SubstituteAtBold);

    /// <summary>The metric-substitute rows ADR-018 moved, which is the rest of them.</summary>
    /// <returns>Their count.</returns>
    private static int Adr018Rows() => MetricSubstituteRows()
        .Count(static row => !Adr011Substitutes.Contains(row.UsedFamily, StringComparer.Ordinal));

    /// <summary>How this document spells a cardinal.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The word.</returns>
    private static string Word(int value)
    {
        value.ShouldBeInRange(
            0,
            NumberWords.Length - 1,
            $"{Fs06} spells its cardinals as words and this one is past the list; add it here "
            + "rather than letting the assertion read a number the document never writes.");

        return NumberWords[value];
    }

    /// <summary>One heading-delimited region of FS-06, flattened.</summary>
    /// <param name="heading">The heading it starts at.</param>
    /// <param name="end">The heading it stops before.</param>
    /// <returns>The region's text, wrappers off and whitespace collapsed.</returns>
    private static string Region(string heading, string end)
    {
        string markdown = TextRepoPaths.Doc(Fs06).Replace("\r\n", "\n", StringComparison.Ordinal);

        int start = markdown.IndexOf("\n" + heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"{Fs06} has no '{heading}' heading, so this suite is reading nothing.");

        int stop = markdown.IndexOf("\n" + end, start, StringComparison.Ordinal);
        stop.ShouldBeGreaterThan(start, $"{Fs06} has no '{end}' heading after '{heading}'.");

        return Flatten(markdown[start..stop]);
    }

    /// <summary>OPEN-20's row of the Open-decisions table, flattened.</summary>
    /// <returns>The row's text, wrappers off and whitespace collapsed.</returns>
    private static string OpenRow()
    {
        string[] lines = TextRepoPaths.Doc(Fs06).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        string[] matched =
        [
            .. lines.Where(static line => line.TrimStart().StartsWith(OpenRowMarker, StringComparison.Ordinal)),
        ];

        matched.Length.ShouldBe(
            1,
            $"{Fs06} should declare exactly one '{OpenRowMarker}' row; a renumber that moved it "
            + "leaves this suite asserting nothing about the measurement §3.1's grade rests on.");

        return Flatten(matched[0]);
    }

    /// <summary>
    /// Text with the wrappers off and every whitespace run collapsed, so one sentence is one string
    /// however the document happens to wrap it.
    /// </summary>
    /// <param name="text">The raw text.</param>
    /// <returns>The flattened text.</returns>
    private static string Flatten(string text) => string.Join(
        ' ',
        text.Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("`", string.Empty, StringComparison.Ordinal)
            .Split(Whitespace, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The message a moved cardinal fails with.</summary>
    /// <param name="sentence">Which sentence stopped matching.</param>
    /// <returns>The message.</returns>
    private static string Fix(string sentence) =>
        $"{Fs06} §3 answers {Families()} requested families on {Rows()} metric-substitute rows, and "
        + $"{sentence} no longer counts with the cardinal its own arithmetic is over. Rows where it "
        + "counts rows, families where it counts families — the same noun has been corrected here "
        + "four times, and the count is read off the table rather than restated, so a row edit moves "
        + "it and the prose has to follow.";
}
