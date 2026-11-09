using System.Text.RegularExpressions;

namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// The README sections this tool's diagnostics send an operator to, held to the headings
/// <c>tools/font-profiles/README.md</c> actually carries.
/// </summary>
/// <remarks>
/// <para>
/// A diagnostic that names a section is worth exactly as much as the section. FNT003 shipped citing
/// "§Recording ms-fonts", a heading that README has never had, and nothing could see it: the
/// citation is prose on one side and a heading on the other, and no gate reads both. Both are
/// committed bytes, so the pair can simply be read — the arrangement
/// <see cref="CommittedProfilesTests"/> already uses for the records under <c>spec/font-profiles/</c>.
/// </para>
/// <para>
/// The first test reads the messages the tool <em>emits</em>, not the source that spells them, so a
/// citation re-composed or moved into a helper still counts. The second guards the first's scope,
/// which is the failure mode a hand-listed sweep otherwise has: <c>Message.cs</c> may not grow a
/// citation this suite does not check without saying so.
/// </para>
/// </remarks>
public sealed partial class ReadmeCitationTests
{
    private const string Readme = "tools/font-profiles/README.md";

    private const string MessageSource = "tools/font-profiles/Message.cs";

    /// <summary>The heading prefix a cited section is written as; the file's one <c>#</c> is its title.</summary>
    private const string HeadingPrefix = "## ";

    /// <summary>
    /// Every diagnostic that sends an operator to a README section. The arguments are immaterial —
    /// only the citation each message carries is read — but they are the shapes a real call passes.
    /// </summary>
    private static IReadOnlyList<string> Citing =>
    [
        Message.Fnt001NoDirectory(FontProfile.MsFonts, "fonts/ms-fonts"),
        Message.Fnt003Unregistered(FontProfile.MsFonts, FontProfile.LockPath(FontProfile.MsFonts)),
    ];

    private static string Repo =>
        RepoLocator.Locate(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException("the suite must run from inside a checkout");

    [Fact]
    public void Every_section_a_diagnostic_cites_is_a_heading_the_readme_has()
    {
        List<string> headings = Headings();
        headings.ShouldNotBeEmpty($"{Readme} parsed to no '{HeadingPrefix}' heading at all.");

        foreach (string message in Citing)
        {
            Match cite = Citation().Match(message);
            cite.Success.ShouldBeTrue($"this message no longer cites {Readme}: {message}");

            string heading = cite.Groups["heading"].Value;
            headings.Contains(heading, StringComparer.Ordinal).ShouldBeTrue(
                $"{Readme} has no '{HeadingPrefix}{heading}', and this message sends an operator "
                + $"there: {message}");
        }
    }

    /// <summary>
    /// Keeps <see cref="Citing"/> the whole set. A message added with a citation this suite does not
    /// list would otherwise be unchecked, and the class would go on reporting that every citation
    /// resolves while a new one did not.
    /// </summary>
    [Fact]
    public void No_message_cites_a_section_outside_this_suites_reach()
    {
        string source = File.ReadAllText(RepoLocator.Absolute(Repo, MessageSource));

        Citation().Count(source).ShouldBe(
            Citing.Count,
            $"{MessageSource} cites a different number of {Readme} sections than this suite checks — "
            + "add the new message to Citing.");
    }

    /// <summary>The <c>##</c> headings of the README, in file order.</summary>
    private static List<string> Headings()
    {
        List<string> headings = [];
        foreach (string line in File.ReadAllLines(RepoLocator.Absolute(Repo, Readme)))
        {
            if (line.StartsWith(HeadingPrefix, StringComparison.Ordinal))
            {
                headings.Add(line[HeadingPrefix.Length..].Trim());
            }
        }

        return headings;
    }

    /// <summary>
    /// A README section citation inside a diagnostic. The heading runs to the punctuation that ends
    /// the sentence or closes the parenthesis it sits in, which is how both call sites write it.
    /// </summary>
    [GeneratedRegex(@"tools/font-profiles/README\.md §(?<heading>[^.)\r\n]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Citation();
}
