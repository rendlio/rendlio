namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §2's <c>--pages</c> value, and the FS-10 §7.1 form it canonicalizes into.
/// <para>
/// The canonical form is the half worth pinning hardest, and it is not a formatting preference:
/// §7.1's byte string is hashed with the input bytes to derive a <c>--deterministic</c> document ID
/// (FS-07 §8.2), so two spellings of one selection that echoed differently would give one run two
/// document IDs — and a <c>--report</c> consumer two answers to what that run selected.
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
        selection.Pages.ShouldBeEmpty(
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
    public void The_pages_a_selection_names_are_ascending_and_without_duplicates()
    {
        PageSelection.TryParse("9,1-3,2,1", out PageSelection? selection, out _).ShouldBeTrue();

        selection!.Pages.ShouldBe([1, 2, 3, 9]);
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
