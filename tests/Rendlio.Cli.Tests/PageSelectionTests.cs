using System.Diagnostics;
using Rendlio.Engine;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §2's <c>--pages</c> value, and the FS-10 §7.1 form it canonicalizes into.
/// <para>
/// The canonical form is the half worth pinning hardest, and it is not a formatting preference:
/// §7.1's byte string is hashed with the input bytes to derive a <c>--deterministic</c> document ID
/// (FS-07 §8.2), so two spellings of one selection that echoed differently would give one run two
/// document IDs — and a <c>--report</c> consumer two answers to what that run selected.
/// </para>
/// <para>
/// The second thing pinned here is that a selection is read in the number of <em>tokens</em> typed
/// and not in the number of pages they span. §2 bounds neither end of a range, and the reader runs
/// before the run has any FS-12 §5 limit to enforce, so an implementation that materialised the
/// pages would let one admissible command line take the process out of FS-10 §4's ladder
/// altogether. <see cref="A_range_at_the_top_of_the_page_numbers_is_read_without_being_expanded"/>
/// carries the whole of that.
/// </para>
/// <para>
/// <b>The type moved to <c>Rendlio.Engine</c> in RE-989 and this suite did not.</b> A selection has
/// two consumers that must agree exactly — the argument reader next door, which needs the §7.1 form
/// before a run starts, and the orchestrator's convert pipeline, which needs the same set
/// intersected with a page count LAYOUT produced — and the engine cannot reference the CLI (FS-00
/// §4), so one implementation now lives above both. What is pinned here is the half this project is
/// the consumer of: the parse, and the canonical form the echo carries. The other half,
/// <c>TryResolve</c> against a real page count, is pinned by
/// <c>Rendlio.Engine.Tests.WorkbookConversionTests</c>, beside the pipeline that calls it and the
/// FS-10 OPEN-10 refusal that reads its answer.
/// </para>
/// </summary>
public sealed class PageSelectionTests
{
    [Fact]
    public void All_is_the_default_and_canonicalizes_to_itself()
    {
        PageSelection.TryParse("all", out PageSelection? selection, out string? error)
            .ShouldBeTrue(error);

        selection!.IsAll.ShouldBeTrue();
        selection.Canonical.ShouldBe("all");
        selection.Ranges.ShouldBeEmpty(
            "'all' cannot be expanded here: the page count is not known until pagination, so an "
            + "expansion would have to invent one.");
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("8,1", "1,8")]
    [InlineData("1-5,8", "1-5,8")]
    [InlineData("4,1-2,2", "1-2,4")]
    [InlineData("1,2,3", "1-3")]
    [InlineData("3,2,1", "1-3")]
    [InlineData("1-3,2-4", "1-4")]
    [InlineData("7,7,7", "7")]
    [InlineData("2-2", "2")]
    [InlineData("10,1-2", "1-2,10")]
    public void A_selection_canonicalizes_to_its_set_ascending_and_de_duplicated(
        string typed,
        string canonical)
    {
        // §7.1's row: "the §2 selection re-rendered ascending and de-duplicated ... Re-rendered
        // from the set of pages the selection names and not from the tokens it was typed with".
        // `1,2,3` -> `1-3` is the case that makes it a canonical form rather than a tidy-up.
        PageSelection.TryParse(typed, out PageSelection? selection, out string? error)
            .ShouldBeTrue(error);

        selection!.Canonical.ShouldBe(canonical);
        selection.IsAll.ShouldBeFalse();
    }

    [Theory]
    [InlineData("1,2,3")]
    [InlineData("3,1,2")]
    [InlineData("1-3")]
    [InlineData("2-3,1")]
    [InlineData("1,2-3,3")]
    public void Every_spelling_of_one_selection_reaches_one_form(string typed)
    {
        // The property the table above states case by case: what matters is less which string comes
        // out than that these five cannot come out differently, because that difference would be a
        // difference of document ID for one conversion.
        PageSelection.TryParse(typed, out PageSelection? selection, out string? error)
            .ShouldBeTrue(error);
        PageSelection.TryParse("1-3", out PageSelection? reference, out _).ShouldBeTrue();

        selection!.Canonical.ShouldBe(reference!.Canonical);
    }

    [Fact]
    public void The_runs_a_selection_names_are_ascending_merged_and_never_adjacent()
    {
        PageSelection.TryParse("9,1-3,2,1", out PageSelection? selection, out _).ShouldBeTrue();

        selection!.Ranges.ShouldBe([new PageRange(1, 3), new PageRange(9, 9)]);
    }

    [Fact]
    public void Two_runs_that_touch_become_one()
    {
        // Adjacency merges as well as overlap, and it has to: `1-2,3-4` and `1-4` name the same
        // pages, so a form that rendered them differently would give one conversion two FS-07 §8.2
        // document IDs. The Ranges shape is what Canonical is built from, so it is asserted here
        // rather than inferred from the string.
        PageSelection.TryParse("1-2,3-4", out PageSelection? selection, out _).ShouldBeTrue();

        selection!.Ranges.ShouldBe([new PageRange(1, 4)]);
        selection.Canonical.ShouldBe("1-4");
    }

    [Theory]
    [InlineData("1-2147483647", "1-2147483647")]
    [InlineData("2147483647", "2147483647")]
    [InlineData("1-1000000000,999999999-2147483647", "1-2147483647")]
    [InlineData("5-2147483647,1-4", "1-2147483647")]
    public void A_range_at_the_top_of_the_page_numbers_is_read_without_being_expanded(
        string typed,
        string canonical)
    {
        // FS-10 §2 bounds neither end of a range and a page below 1 is the only value refused, so
        // every value here is a selection §2 admits. Before RE-666's review round this method
        // materialised each page into a SortedSet: `1-2147483647` allocated for minutes past 2.3 GB
        // and was killed, inside the argument reader — which runs before ConvertCommand builds the
        // run's ResourceLimits, so neither FS-12 §5 cap could reach it and the process never
        // arrived at FS-10 §4's ladder at all.
        //
        // The structural assertion is the pin: ONE merged range for a span of two billion pages
        // cannot be produced by any implementation that expands. The elapsed bound underneath it is
        // a smoke test rather than a benchmark — this parse is microseconds and the defect it
        // replaces was minutes, so ten seconds is load-proof on the slowest box this repo gates on.
        var stopwatch = Stopwatch.StartNew();
        PageSelection.TryParse(typed, out PageSelection? selection, out string? error)
            .ShouldBeTrue(error);
        stopwatch.Stop();

        selection!.Ranges.Count.ShouldBe(
            1,
            $"'{typed}' is one run of pages after merging, and holding it as anything but one "
            + "interval means the pages were materialised.");
        selection.Canonical.ShouldBe(canonical);

        stopwatch.Elapsed.ShouldBeLessThan(
            TimeSpan.FromSeconds(10),
            $"reading '{typed}' took {stopwatch.ElapsedMilliseconds} ms, which is the shape of an "
            + "implementation that walks the range rather than merging intervals.");
    }

    [Fact]
    public void The_top_of_the_range_terminates_rather_than_wrapping_past_it()
    {
        // The second half of the same defect: a `for (page = first; page <= last; page++)` loop
        // with last == int.MaxValue overflows to int.MinValue in the unchecked default context and
        // the condition is true again. Intervals have no such loop; this row is the observable
        // statement that the top of the page numbers is an ordinary value here.
        PageSelection.TryParse("2147483646-2147483647", out PageSelection? selection, out _)
            .ShouldBeTrue();

        selection!.Ranges.ShouldBe([new PageRange(2147483646, 2147483647)]);
        selection.Canonical.ShouldBe("2147483646-2147483647");
    }

    [Theory]
    [InlineData("1-2147483647,5", "1-2147483647")]
    [InlineData("2147483647,2147483647", "2147483647")]
    [InlineData("1-2147483646,2147483647", "1-2147483647")]
    public void A_run_ending_at_the_top_of_the_page_numbers_still_absorbs_what_follows_it(
        string typed,
        string canonical)
    {
        // The third face of the same overflow, and the only one that reaches Normalise's merge
        // arithmetic. That test merges on `range.First - 1 <= last.Last` rather than on the
        // arithmetically obvious `last.Last + 1 >= range.First`, and the comment beside it says why:
        // the second overflows to int.MinValue once a run already ends at int.MaxValue, and is then
        // false for every token that follows.
        //
        // The rows above cannot see it. `1-2147483647` and `2147483647` are single tokens, so the
        // merge never runs; `5-2147483647,1-4` sorts to (1,4),(5,MaxValue) and merges at last.Last
        // == 4, nowhere near the top. It takes a run that ALREADY ends at int.MaxValue with a token
        // behind it, which is what every row here is.
        //
        // What the overflow form produces is not a slow answer but a wrong one: `1-2147483647,5`
        // comes back as two runs and canonicalizes to "1-2147483647,5", which is neither ascending
        // nor de-duplicated. That is one selection with two §7.1 forms, and so two FS-07 §8.2
        // document IDs — the failure this whole file exists to prevent.
        PageSelection.TryParse(typed, out PageSelection? selection, out string? error)
            .ShouldBeTrue(error);

        selection!.Ranges.Count.ShouldBe(
            1,
            $"'{typed}' is one run of pages after merging. Two means the merge test overflowed at "
            + "int.MaxValue and stopped absorbing the tokens behind it.");
        selection.Canonical.ShouldBe(canonical);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("5-3")]
    [InlineData("1,,2")]
    [InlineData("1-")]
    [InlineData("-2")]
    [InlineData("1-2-3")]
    [InlineData("one")]
    [InlineData("1 ,2")]
    [InlineData("1-5, 8")]
    [InlineData("ALL")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    public void A_value_that_is_not_a_selection_is_refused_with_a_reason_and_the_form(string value)
    {
        PageSelection.TryParse(value, out PageSelection? selection, out string? error)
            .ShouldBeFalse($"'{value}' is not an FS-10 §2 page selection.");

        selection.ShouldBeNull();
        error.ShouldNotBeNullOrWhiteSpace();
        error!.ShouldContain(
            "1-5,8",
            Case.Sensitive,
            "FS-10 §4's exit-3 row asks for the remedy as well as the diagnosis, and the remedy for "
            + "a malformed selection is the shape of a well-formed one — §2's own example.");
    }

    [Fact]
    public void A_page_is_ASCII_digits_and_nothing_a_culture_would_add_to_them()
    {
        // FS-10 §7.1 rule 5, and FS-00 §3 R4 behind it — asserted as what the rule forbids rather
        // than by moving CurrentCulture, which this project cannot do: it inherits the repo-wide
        // InvariantGlobalization (Directory.Build.props) that the shipped `rendlio` apphost also
        // runs under, so every named culture here collapses to the invariant one and a theory over
        // three of them would assert nothing.
        //
        // What is left is the observable difference, and it is the whole of it: both values below
        // are refused by NumberStyles.None with the invariant culture, and a plainer
        // int.Parse(value) would accept the first under ar-SA and the second under fr-FR. A page
        // number reaches the byte string FS-07 §8.2 hashes, so one accepted here and refused on the
        // next machine is one command line with two document IDs.
        PageSelection.TryParse("\u0661\u0662", out _, out string? digits).ShouldBeFalse(
            "Arabic-Indic digits are not ASCII digits, whatever the host's culture makes of them.");
        digits.ShouldNotBeNullOrWhiteSpace();

        PageSelection.TryParse("1\u00a0000", out _, out string? separator).ShouldBeFalse(
            "a no-break space is a group separator in several cultures and is not part of a page "
            + "number in any of them.");
        separator.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_canonical_form_is_written_with_ASCII_digits()
    {
        // The other direction of rule 5: the form this produces has to be as culture-free as the
        // values it reads, or two hosts would hash different bytes for one selection.
        PageSelection.TryParse("12,1-3", out PageSelection? selection, out _).ShouldBeTrue();

        selection!.Canonical.ShouldBe("1-3,12");
        selection.Canonical.ShouldAllBe(static character => character < 128);
    }

    [Fact]
    public void A_null_value_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => PageSelection.TryParse(null!, out _, out _));
    }
}
