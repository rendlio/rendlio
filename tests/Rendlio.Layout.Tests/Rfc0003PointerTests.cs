using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What holds the four pointers <c>docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md</c> §5 was filed
/// with nothing holding.
/// </summary>
/// <remarks>
/// <para>That section files four bookkeeping pointers at this RFC — FS-04's cap row, the
/// <c>CF/cap-rules</c> README's exit-code section, and the <c>&lt;remarks&gt;</c> of
/// <see cref="CfCaps"/>'s trip site and of <see cref="CapFixtureTests"/> — and as first written
/// said in terms: "four bookkeeping edits, no assertion among them". That is the gap this class
/// closes; §5 and §2.2 have since been corrected to name it, and §2.7 to say what a ruling does to
/// it. The reason it was worth closing is that the pointers are the whole mechanism. Nothing in the
/// tree behaves differently for this RFC existing; its entire value is that the day
/// <see cref="CapFixtureTests.A_capped_run_gets_the_verdict_FS_09s_ladder_gives_it(string)"/>
/// reddens, the reader who lands in one of those four places is told where the ruling was priced.
/// A pointer that has rotted sends them nowhere at exactly the moment it is load-bearing, and no
/// other assertion in the repository reads a single one of them.</para>
/// <para>The rot has a known shape here, and it is not hypothetical. An RFC's number is picked by
/// appending "the next number" to <c>docs/rfc</c>, which is the identical procedure that renumbered
/// the row this document is about — 26 → 28 → 29, three times, each time because two branches off
/// one base both chose the same id and git merged the pair with no conflict. Two of the four
/// pointers are C# comments and a third is a fixture README, so none of them is reached by the
/// assertions in <see cref="Fs04FixtureWiringTests"/> that guard that row's *number*: those compare
/// the documents to each other, and a file name is not a row id. Hence the census below, which is
/// the same idea one directory over.</para>
/// <para>Every number and every letter is read out of the thing that prints it rather than spelled
/// out here — the arrangement <see cref="Fs04FixtureWiringTests"/> uses throughout, and for its
/// reason: a complete rename or renumber passes, and only a half-finished one reddens. What the
/// first three theories below refuse is a tree where the ruling's own paperwork has quietly stopped
/// resolving, and they refuse it identically under Option A, Option B and Option C: none of the
/// three renumbers §2.7's list or moves a file, so all any of them asks of the ruling is that it
/// re-point the four pointers rather than drop them with the paragraphs around them.</para>
/// <para><b>The fourth is not neutral, and the RFC's own edit list now says so.</b>
/// <see cref="The_convention_the_recommendation_rests_on_still_counts_what_it_says"/> asserts that
/// the two files §2.6 names hold the whole of the front's <c>unsupported</c> sites and that this
/// front's one <c>skipped</c> site is <see cref="CfCaps"/>'s. Option B — the option §2.6
/// recommends — moves that site by its edit (d), so the theory reddens on the ruling itself, before
/// it has read a byte of the document, and no rewording of §2.6 clears it. It is still not a second
/// tripwire beside <see cref="CapFixtureTests"/>'s verdict theory: it is a census whose question
/// the ruling answers, §2.6's call-sites-against-one turning from a live count into a record of the
/// tree as it stood at filing. §2.7 carries it as edit <b>(f)</b> to be retired in the ruling's own
/// commit, and names Option A and Option C as leaving this class alone.</para>
/// </remarks>
public sealed partial class Rfc0003PointerTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";
    private const string Rfc = "docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md";
    private const string RfcDirectory = "docs/rfc";
    private const string CapsSource = "src/Rendlio.Layout/CfCaps.cs";
    private const string CapsTests = "tests/Rendlio.Layout.Tests/CapFixtureTests.cs";

    /// <summary>
    /// The marker FS-04's cap row carries in its own text. The row is addressed by this and never
    /// by its number, for the reason its three renumbers give and that
    /// <see cref="Fs04FixtureWiringTests"/> states at length: an assertion addressing a row by id
    /// reads whichever question took the old id.
    /// </summary>
    private const string RowMarker = "CfCaps.Trip";

    private const string Unsupported = "FeatureStatus.Unsupported";
    private const string Skipped = "FeatureStatus.Skipped";

    /// <summary>
    /// Cardinals as §2.6 writes them. The document argues in words and the tree counts in
    /// integers, so one of the two has to be translated to compare them; doing it here keeps every
    /// number in the assertion read out of the source rather than typed into it.
    /// </summary>
    /// <remarks>
    /// The list runs well past what this front currently holds, and that headroom is the point.
    /// The guard below turns a count no cardinal here can spell into a failure, so a list ending
    /// at the census's present value would red on the very change the census invites — one more
    /// site added with §2.6's cardinal moved to match, which is a tree and a document that agree.
    /// Ending it here instead reds on a count this translation genuinely cannot express, and not
    /// on the front growing by one. It has already done its job twice: RE-1183's engine seam took
    /// the count from twelve to sixteen and RE-1462's later moment took it from sixteen to
    /// eighteen, and §2.6's sentence moved with it both times.
    /// </remarks>
    private static readonly string[] NumberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six",
        "seven", "eight", "nine", "ten", "eleven", "twelve",
        "thirteen", "fourteen", "fifteen", "sixteen", "seventeen",
        "eighteen", "nineteen", "twenty",
    ];

    [Fact]
    public void The_RFC_the_four_pointers_name_is_the_document_on_disk()
    {
        // Each pointer is read out of the file that prints it, so a rename that reached all four
        // passes and one that reached three reddens. The FS-04 side is found by the marker its own
        // text carries: this row has been renumbered three times and an assertion addressing it by
        // id would read whichever question took the old number.
        File.Exists(Path.Combine(LayoutRepoPaths.Root, Rfc.Replace('/', Path.DirectorySeparatorChar)))
            .ShouldBeTrue(Rfc);

        string[] rows =
        [
            .. LayoutRepoPaths.Doc(Fs04)
                .Split('\n')
                .Where(line => line.Contains(RowMarker, StringComparison.Ordinal)),
        ];

        // One row, not none and not two — the same uniqueness census Fs04FixtureWiringTests runs on
        // this row's number, here on the marker that stands in for it. Without it the containment
        // assertion below would be true of nothing on the day the marker moved.
        rows.Length.ShouldBe(1, RowMarker);
        Unwrapped(rows[0]).ShouldContain(Rfc, Case.Sensitive);

        Unwrapped(LayoutRepoPaths.Doc(CapsSource)).ShouldContain(Rfc, Case.Sensitive);
        Unwrapped(LayoutRepoPaths.Doc(CapsTests)).ShouldContain(Rfc, Case.Sensitive);
        Unwrapped(File.ReadAllText(
                Path.Combine(LayoutRepoPaths.Fixture(CfCapFixtures.CapRules), "README.md")))
            .ShouldContain(Rfc, Case.Sensitive);
    }

    [Fact]
    public void No_second_document_has_taken_this_RFCs_number()
    {
        // The collision the four pointers cannot survive, and the one this repository keeps
        // producing: two branches off one base both append "the next number", and git merges the
        // pair with no conflict because they are different files. FS-04's cap row was moved three
        // times by exactly that, which is why it is addressed by a marker above. A file cannot
        // carry a marker, so uniqueness is the whole of the defence here — the day a second 0003
        // lands, all four pointers become ambiguous at once and nothing else would say so.
        string prefix = Path.GetFileName(Rfc)[..5];

        string[] sharing =
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(LayoutRepoPaths.Root, RfcDirectory.Replace('/', Path.DirectorySeparatorChar)),
                    $"{prefix}*.md")
                .Select(Path.GetFileName)
                .Order(StringComparer.Ordinal)!,
        ];

        sharing.Length.ShouldBe(1, prefix);
        sharing[0].ShouldBe(Path.GetFileName(Rfc));
    }

    [Fact]
    public void The_two_source_remarks_name_the_edits_the_RFC_actually_enumerates()
    {
        // Both `.cs` pointers claim a position in §2.7's Option B list — CfCaps.Trip says it is
        // edit (d), CapFixtureTests says it is edit (e) — and a reader who has just watched the
        // verdict theory redden follows exactly that reference to find out what to change. §2.7's
        // letters are as re-orderable as any other enumeration in a prose document, and this one
        // has already been rewritten once in its own filing round. Neither letter is written down
        // below: the letter is read out of the RFC and then looked for in the file that claims it,
        // so a renumbered list that carried both sites passes and a half-carried one reddens.
        string section = Section(LayoutRepoPaths.Doc(Rfc), "### 2.7", "## 3.");

        string capsLetter = EditLetter(section, CapsSource);
        string testsLetter = EditLetter(section, CapsTests);

        capsLetter.ShouldNotBe(testsLetter, "one edit letter cannot name both sites");
        Unwrapped(LayoutRepoPaths.Doc(CapsSource)).ShouldContain($"edit ({capsLetter})", Case.Sensitive);
        Unwrapped(LayoutRepoPaths.Doc(CapsTests)).ShouldContain($"edit ({testsLetter})", Case.Sensitive);
    }

    [Fact]
    public void The_convention_the_recommendation_rests_on_still_counts_what_it_says()
    {
        // §2.6's second ground for recommending Option B is a census of this front — its
        // `unsupported` call sites against the one `skipped` — and it is the one part of the
        // argument that a later commit can falsify without touching the document. One more
        // `unsupported` site, or a second `skipped` one, leaves the RFC asserting a ratio the tree
        // no longer has, and the ruling would then be taken on a stale measurement.
        //
        // That is also why the count is spelled out in §2.6 and in `CfCaps.Trip`'s remarks and
        // nowhere else: every other sentence that names this census — §5's pointer row, §2.7's
        // edits (b) and (f), this class's own remarks — calls it "call-sites-against-one" and
        // states no cardinal, so a change to the front moves the two sentences this theory watches
        // and does not quietly falsify a handful it does not. RE-1462 arrived at that the expensive
        // way, its two new `unsupported` sites having falsified every one of them at once.
        //
        // Both sides are read out of the tree: the counts off the sources, the words off the RFC.
        // So a new site lands green if the sentence moves with it — but only while the site
        // is in one of the two files §2.6 names, because what is pinned is not the ratio, it is the
        // word "every". A site in a third file falsifies that wherever the document's cardinals end
        // up. Option B's edit (d) is exactly such a site, which is why this theory is not neutral on
        // the ruling and why §2.7 carries it as edit (f) — the class remarks have the rest.
        //
        // The one other way this reddens is a count NumberWords cannot spell — that list's
        // headroom is what keeps this paragraph true, and is called out where it is declared.
        string[] front =
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(LayoutRepoPaths.Root, "src", "Rendlio.Layout"),
                    "Cf*.cs")
                .Order(StringComparer.Ordinal),
        ];

        front.ShouldNotBeEmpty();

        int inCollection = CodeSites(LayoutRepoPaths.Doc("src/Rendlio.Layout/CfRuleCollection.cs"), Unsupported);
        int inTwin = CodeSites(LayoutRepoPaths.Doc("src/Rendlio.Layout/CfTwinMerge.cs"), Unsupported);
        int across = front.Sum(path => CodeSites(File.ReadAllText(path), Unsupported));
        int skipped = front.Sum(path => CodeSites(File.ReadAllText(path), Skipped));

        // "Every other way a CF rule fails to run" — so the two files §2.6 names have to be the
        // whole of the front's `unsupported` sites, not merely most of them.
        across.ShouldBe(inCollection + inTwin, "§2.6 names CfRuleCollection and CfTwinMerge as the whole of it");

        // The sentence that makes CfCaps.Trip the exception rather than one of a set.
        skipped.ShouldBe(1);
        CodeSites(LayoutRepoPaths.Doc(CapsSource), Skipped).ShouldBe(1, CapsSource);

        across.ShouldBeLessThan(NumberWords.Length, "§2.6 spells its cardinals out in words");

        string rfc = Unwrapped(LayoutRepoPaths.Doc(Rfc));

        rfc.ShouldContain(
            $"at {NumberWords[across]} call sites against {NumberWords[skipped]}", Case.Sensitive);
        rfc.ShouldContain(
            $"{NumberWords[inCollection]} in `CfRuleCollection` and {NumberWords[inTwin]} in `CfTwinMerge`",
            Case.Sensitive);

        // The SECOND copy of the same cardinal, and the one nothing read until now. `CfCaps.Trip`'s
        // remarks argue the ruling from this very ratio and cite the RFC by path a sentence earlier,
        // so the two are one census written twice — but every assertion above reads the RFC alone,
        // and the edit-letter theory reads this file for its letter and its `skipped` count and
        // never for this sentence. A branch adding an `unsupported` site was therefore FORCED to
        // move the RFC (this theory reddens) and NOT forced to move `CfCaps.cs`, which then ships a
        // cardinal the tree has falsified, in the XML documentation a consumer of this type reads.
        //
        // It is falsified at a distance — `CfCaps.cs` need not appear in such a branch's diff at
        // all — so a diff-scoped review cannot see it, which is what makes a gate the remedy rather
        // than care. RE-1462 is the demonstration: it added the two sites, moved the RFC, and left
        // this sentence reading "sixteen" until a later reading of the whole census caught it by
        // hand. One assertion closes the asymmetry, and it is the same count off the same tree.
        Unwrapped(LayoutRepoPaths.Doc(CapsSource)).ShouldContain(
            $"against {NumberWords[across]} <see cref=\"{Unsupported}\"/> sites",
            Case.Sensitive);
    }

    /// <summary>
    /// The lines of a source file that are not comments. A census of a status token has to drop
    /// them or it counts the prose about a call site as a second call site — and both `.cs`
    /// pointers this class exists for are XML documentation naming the very tokens counted here.
    /// </summary>
    /// <param name="source">The file's text.</param>
    /// <param name="token">The token to count lines of.</param>
    /// <returns>The number of code lines containing it.</returns>
    /// <remarks>
    /// A line whose first non-space characters are <c>//</c> is a comment whichever of the two
    /// forms it is, and never a call site; a trailing comment on a real statement is left alone,
    /// because that line does carry the call.
    /// </remarks>
    private static int CodeSites(string source, string token) =>
        source
            .Split('\n')
            .Count(line =>
                !line.TrimStart().StartsWith("//", StringComparison.Ordinal)
                && line.Contains(token, StringComparison.Ordinal));

    /// <summary>
    /// One section of a markdown document, from its heading to the next one named.
    /// </summary>
    /// <param name="document">The document's text.</param>
    /// <param name="heading">The opening heading.</param>
    /// <param name="next">The heading that closes it.</param>
    /// <returns>The section's text, including its own heading.</returns>
    private static string Section(string document, string heading, string next)
    {
        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);

        int end = document.IndexOf(next, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, next);

        return document[start..end];
    }

    /// <summary>
    /// The letter of §2.7's edit naming one file, read out of the document.
    /// </summary>
    /// <param name="section">§2.7's text.</param>
    /// <param name="site">The repo-relative path of the file the edit is for.</param>
    /// <returns>The single letter naming it.</returns>
    /// <remarks>
    /// Compared without the <c>.cs</c> extension because §2.7 writes one of the two sites as a type
    /// and the other as a file, and which of those a prose list uses is not a fact worth reddening
    /// a build over.
    /// </remarks>
    private static string EditLetter(string section, string site)
    {
        string wanted = WithoutExtension(site);

        string[] letters =
        [
            .. EditBullet()
                .Matches(section)
                .Where(match => string.Equals(
                    WithoutExtension(match.Groups["path"].Value), wanted, StringComparison.Ordinal))
                .Select(match => match.Groups["letter"].Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        // Exactly one: none means the site has dropped out of the edit list it still claims a place
        // in, and two means the list names it twice under different letters, which is the state
        // where a reader following either pointer is told to make half a change.
        letters.Length.ShouldBe(1, site);

        return letters[0];
    }

    private static string WithoutExtension(string path) =>
        path.EndsWith(".cs", StringComparison.Ordinal) ? path[..^3] : path;

    /// <summary>
    /// A document with its line wrapping collapsed. Every containment assertion above runs over
    /// this: the RFC and both <c>&lt;remarks&gt;</c> are hard-wrapped prose, so a search of the raw
    /// text reports absence whenever the phrase it wants happens to straddle a line break — a green
    /// that turns red on a re-flow, and a red that says nothing about the thing being pinned.
    /// </summary>
    /// <param name="document">The text.</param>
    /// <returns>
    /// The text with each line's <c>///</c> opener dropped and each run of whitespace collapsed to
    /// one space.
    /// </returns>
    /// <remarks>
    /// <para>Dropping the opener is the half that earns this its place. Two of the four pointers
    /// are XML documentation, and there the line break arrives carrying a <c>///</c> that a
    /// whitespace collapse leaves sitting inside the phrase — so without this, un-wrapping does
    /// nothing for exactly the two files a ruling rewrites, which is where a re-flow is likeliest.
    /// The phrases that need it are <c>edit (d)</c> and <c>edit (e)</c>, which live in that prose
    /// and contain a space to break at.</para>
    /// <para>What is recovered is a phrase broken at a space; a token split mid-word is not, by
    /// this or by any other collapse, and is not claimed. It is also not reachable for the phrases
    /// above: the RFC's path is one token with no space in it, so no wrap can separate it.</para>
    /// </remarks>
    private static string Unwrapped(string document) =>
        Whitespace().Replace(DocCommentOpener().Replace(document, " "), " ");

    /// <summary>One <c>(x) `path` — …</c> bullet of §2.7's edit list, at the start of a line.</summary>
    [GeneratedRegex(@"^\((?<letter>[a-z])\) `(?<path>[^`]+)`", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex EditBullet();

    /// <summary>A run of whitespace, which in a hard-wrapped document may be a line break.</summary>
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();

    /// <summary>
    /// The <c>///</c> that opens a documentation line, and nothing else — anchored, so a
    /// <c>///</c> occurring anywhere but at the head of a line survives.
    /// </summary>
    [GeneratedRegex(@"^[ \t]*///", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex DocCommentOpener();
}
