namespace Rendlio.Render.Png.Tests;

/// <summary>
/// Holds this front to the two documents that state its rule — FS-07 §10.4, which owns the tokens
/// and the refusal, and FS-10 §2, which §10.4 calls the canonical surface for the option.
/// </summary>
/// <remarks>
/// <para>
/// Without these, the FS is link one of a chain nothing tests: a default pattern retyped into a
/// constant agrees with the spec on the day it is written and never again, and the three questions
/// §10.4 leaves unanswered could be closed in the document — or in the code — with nothing noticing
/// that the other half had not moved.
/// </para>
/// <para>
/// The Open rows are matched on what they <em>say</em> rather than on their numbers.
/// <c>OPEN-n</c> ids renumber whenever two branches add rows to one table, and a test keyed on the
/// id would then fail for a reason that is not the defect — while a test keyed on the question
/// still fires when the question is deleted, which is the defect.
/// </para>
/// <para>
/// Uniqueness is the one property of the ids themselves that is pinned, and it does not contradict
/// the paragraph above: it names no number, so a renumber keeps it green, and it fires only when
/// one id has been given to two decisions — the outcome that same merge produces just as quietly,
/// and the only one a citation cannot be read through.
/// </para>
/// </remarks>
public sealed class Fs07NamingContractTests
{
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    private const string Fs10 = "docs/FS/FS-10-cli.md";

    [Fact]
    public void Fs07_Section104_StillStatesTheTokensAndTheDefaultThisImplements()
    {
        string naming = NamingItem();

        Assert.Contains("`" + PngNamePattern.StemToken + "`", naming, StringComparison.Ordinal);
        Assert.Contains("`" + PngNamePattern.PageToken + "`", naming, StringComparison.Ordinal);
        Assert.Contains("`" + PngNamePattern.PagesToken + "`", naming, StringComparison.Ordinal);
        Assert.Contains("`" + PngNamePattern.DefaultPattern + "`", naming, StringComparison.Ordinal);
        Assert.Contains("One file per printed page", naming, StringComparison.Ordinal);
    }

    [Fact]
    public void Fs07_Section104_StillConditionsItsRefusalOnTheDocumentBeingMultiPage()
    {
        // The condition is the whole of what separates the two branches this front implements, and
        // it is the one a reader assumes away: a §10.4 rewritten to refuse a pattern without
        // {page} outright would make PngNamePatternTests.SinglePageDocument_* assert the opposite
        // of the rule while still passing.
        string naming = NamingItem();

        Assert.Contains("multi-page document", naming, StringComparison.Ordinal);
        Assert.Contains("invalid input, exit 3", naming, StringComparison.Ordinal);
    }

    [Fact]
    public void Fs10_Section2_PublishesTheSameDefaultAndTheSameTokens()
    {
        // §10.4 defers to FS-10 §2 by name ("canonical surface"), so the two have to spell one
        // option one way. They are edited by different fronts, which is exactly how they drift.
        string row = Single(
            Section(Fs10, "## 2.")
                .Split('\n')
                .Where(line => line.TrimStart().StartsWith("| `--png-pattern`", StringComparison.Ordinal)),
            "FS-10 §2's --png-pattern row");

        Assert.Contains("`" + PngNamePattern.DefaultPattern + "`", row, StringComparison.Ordinal);
        Assert.Contains("`" + PngNamePattern.StemToken + "`", row, StringComparison.Ordinal);
        Assert.Contains("`" + PngNamePattern.PageToken + "`", row, StringComparison.Ordinal);
        Assert.Contains("`" + PngNamePattern.PagesToken + "`", row, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("`{sheet}`", "the unknown-token question")]
    [InlineData("Zero-padded", "the page-number width question")]
    [InlineData("An expansion is a name, not a path", "the separator question")]
    public void Fs07_StillRecordsTheQuestionThisFrontAnsweredWithAFallback(string question, string what)
    {
        // Each of the three is a rule the code follows and the FS does not state, so each is only
        // admissible while it is written down as a fallback (CONTRIBUTING.md's hard rule, FS-00 §10). A
        // row deleted, or one quietly promoted from "fallback" to "the answer", is the drift this
        // catches — in either direction, because the row is what says the choice is still open.
        string row = Single(
            OpenRows().Where(line => line.Contains(question, StringComparison.Ordinal)),
            "an FS-07 Open row carrying " + what);

        Assert.Contains("documented fallback in force", row, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOpenRowsAreFoundAtAll()
    {
        // The firing control: a renamed section heading or a reshaped table would leave the theory
        // above searching an empty set, and Single() is what would notice — but only if the set is
        // meant to be non-empty, which is what this says.
        Assert.True(OpenRows().Count >= 10, "FS-07's Open table parsed as " + OpenRows().Count + " rows.");
    }

    [Fact]
    public void TheOpenRowIdsAreDistinct()
    {
        // Not keyed on any particular number: a renumber is not a defect, which is why every other
        // Open assertion here matches on the question instead. A COLLISION is the defect, and it is
        // the one shape this table cannot survive silently. Two branches amending one FS module each
        // take the next free number, and the merge that brings them together says nothing — both
        // rows are real and keeping both is the natural resolution. FS-12's table paid for that four
        // times and FS-13's once, each before a uniqueness pin was added there
        // (`Fs12RatioContractTests`, `Fs13OpenRowTests`); FS-07's had no pin, and this front is the
        // change that hands it three new rows at once.
        //
        // Nothing else in THIS assembly would see it: `TheOpenRowsAreFoundAtAll` asserts a MINIMUM
        // count, so a stranded extra row passes it, and a question-keyed assertion still finds both
        // questions when the two rows wearing one id are both present. Measured with a second
        // `OPEN-8` injected: of this assembly's tests, only this one fails.
        //
        // The repo as a whole is not silent, and the difference is diagnosis rather than detection.
        // `Rendlio.Ir.Tests.Fs07CrossFrontTests` builds FS-07's Open table into a dictionary keyed
        // by id, so the same injection throws `ArgumentException: An item with the same key has
        // already been added. Key: OPEN-8` out of three of its tests — named for owners, vocabulary
        // and cross-front citations, none of them for uniqueness, in a foreign assembly that has no
        // stake in these rows. What this adds is a failure that names the defect and the remedy in
        // the assembly whose change created it.
        string[] ids = [.. OpenRows().Select(row => row.Split('|')[1].Trim())];

        // The firing control: the id is the row's first cell, so an extraction that stopped working
        // would yield empty strings — which collide with each other and fail loudly — but one that
        // yielded nothing at all would pass vacuously.
        Assert.True(ids.Length >= 10, "FS-07's Open ids parsed as " + ids.Length + " ids.");

        string[] duplicated =
        [
            .. ids
                .GroupBy(id => id, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            duplicated.Length == 0,
            "FS-07's Open table has two decisions wearing one id: "
                + string.Join(", ", duplicated)
                + ". Both rows are real; renumber the newer one and sweep every site that cites it.");
    }

    /// <summary>FS-07 §10's item 4 — the paragraph this whole front implements.</summary>
    private static string NamingItem() => Single(
        Section(Fs07, "## 10.").Split('\n').Where(line => line.StartsWith("4. **Naming.**", StringComparison.Ordinal)),
        "FS-07 §10 item 4");

    private static IReadOnlyList<string> OpenRows() =>
    [
        .. Section(Fs07, "## Open decisions")
            .Split('\n')
            .Where(line => line.StartsWith("| OPEN-", StringComparison.Ordinal)),
    ];

    /// <summary>One section of a document: its heading up to the next heading of the same depth.</summary>
    private static string Section(string document, string heading)
    {
        string text = SpecFixtures.ReadRepositoryText(document).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = text.IndexOf("\n" + heading, StringComparison.Ordinal);
        Assert.True(start >= 0, document + " has no section " + heading + ".");

        string depth = new('#', heading.IndexOf(' ', StringComparison.Ordinal));
        int end = text.IndexOf("\n" + depth + " ", start + 1, StringComparison.Ordinal);

        return end < 0 ? text[start..] : text[start..end];
    }

    private static string Single(IEnumerable<string> matches, string what)
    {
        string[] found = [.. matches];
        Assert.True(found.Length == 1, found.Length + " matches for " + what + "; expected exactly one.");

        return found[0];
    }
}
