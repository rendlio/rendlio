using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The assertions <c>docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md</c> §5 says it does not have.
/// </summary>
/// <remarks>
/// <para>That section files four bookkeeping pointers at this RFC — FS-04's cap row, the
/// <c>CF/cap-rules</c> README's exit-code section, and the <c>&lt;remarks&gt;</c> of
/// <see cref="CfCaps"/>'s trip site and of <see cref="CapFixtureTests"/> — and says in terms:
/// "four bookkeeping edits, <b>no assertion among them</b>". That is the gap this class closes,
/// and the reason it is worth closing is that the pointers are the whole mechanism. Nothing in the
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
/// reason: a complete rename or renumber passes, and only a half-finished one reddens. This class
/// therefore pins no position on FS-04 Open 29. It is indifferent to which of the three options is
/// ruled; what it refuses is a tree where the ruling's own paperwork has quietly stopped resolving.
/// The verdict theory over in <see cref="CapFixtureTests"/> is the tripwire for the ruling itself
/// and this is not a second one.</para>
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
    private static readonly string[] NumberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six",
        "seven", "eight", "nine", "ten", "eleven", "twelve",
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
        // §2.6's second ground for recommending Option B is a census of this front — "twelve call
        // sites against one" — and it is the one part of the argument that a later commit can
        // falsify without touching the document. Adding a thirteenth `unsupported` site, or a
        // second `skipped` one, leaves the RFC asserting a ratio the tree no longer has, and the
        // ruling would then be taken on a stale measurement.
        //
        // Both sides are read out of the tree: the counts off the sources, the words off the RFC.
        // So the census reddens when the code and the document disagree, and not when the count
        // legitimately moves and the sentence moves with it.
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
    /// this: the RFC and both <c>&lt;remarks&gt;</c> are hard-wrapped prose, so an unwrapped search
    /// for a phrase reports absence whenever the phrase happens to straddle a line break — a green
    /// that turns red on a re-flow, and a red that says nothing about the thing being pinned.
    /// </summary>
    /// <param name="document">The text.</param>
    /// <returns>The text with each run of whitespace collapsed to one space.</returns>
    private static string Unwrapped(string document) => Whitespace().Replace(document, " ");

    /// <summary>One <c>(x) `path` — …</c> bullet of §2.7's edit list, at the start of a line.</summary>
    [GeneratedRegex(@"^\((?<letter>[a-z])\) `(?<path>[^`]+)`", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex EditBullet();

    /// <summary>A run of whitespace, which in a hard-wrapped document may be a line break.</summary>
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
