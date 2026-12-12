using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The other half of the licence contract: <c>LicenceAndNoticeTests</c> holds what
/// <c>LICENSE.txt</c> says, and this holds that the licence reaches the package a consumer
/// installs.
/// </summary>
/// <remarks>
/// <para>The two halves of that wiring live in two files and neither can see the other.
/// <c>Directory.Build.props</c> sets <c>PackageLicenseFile</c> — the nuspec's
/// <c>&lt;license type="file"&gt;</c>, which is what nuget.org shows, because
/// <c>LicenseRef-PurposeSource-1.0</c> is not an identifier NuGet accepts as an expression — and
/// <c>Directory.Build.targets</c> supplies the packed <c>None</c> item that puts the full text at
/// the package root, because no property can. The property has to name the file the item packs,
/// and the file has to reach the package, so both halves are asserted here.</para>
/// <para>This became testable rather than theoretical when <c>src/Rendlio.Cli</c> became packable
/// (<c>Rendlio.Sheets.Tool</c>, M2 release prep) and <c>LICENSE.txt</c> landed at the root: both
/// <c>Exists()</c> guards are now live and the tool packs the file for real. Until then the only
/// thing standing behind any of it was a step in <c>release.yml</c> that runs on a tag, on Linux,
/// behind <c>vars.RELEASE_PACK_ENABLED</c> — so it would first have been exercised on launch day.
/// These rows are static reads of the build files, which is deliberate: the fact they encode was
/// measured against a real <c>dotnet pack -c Release</c>, but paying for one in the unit suite
/// would buy a slower gate rather than a stronger one.</para>
/// <para>The sweep at the end is the reverse direction — not what the build does, but what the
/// build files tell the next maintainer it does. Its limit is the usual one for a sweep over
/// prose: it matches recorded wordings, so a fresh paraphrase of the same claim passes. It is
/// here because one event — the licence file arriving — has left the same claim behind in three
/// files so far, each found a round later than the last: <c>Directory.Build.props</c>,
/// <c>src/Rendlio.Cli/Rendlio.Cli.csproj</c> and <c>.github/workflows/release.yml</c>. Those are not
/// the two files the first paragraph above calls the halves of the wiring:
/// <c>Directory.Build.targets</c> is one of those and has never carried one of these claims, and
/// the only file on both lists is <c>Directory.Build.props</c>.</para>
/// <para>The match runs over the whole file rather than the sentence naming the licence, which is
/// what lets it read a claim wrapped across comment lines. The cost is that a generic wording is
/// matched wherever it sits: <c>src/Rendlio.Cli/Rendlio.Cli.csproj</c> carries a second "not here
/// yet" TODO about <c>PackageIcon</c>, and were it ever reworded into one of these phrasings this
/// row would red about the licence. Latent, not live — the present icon wording matches nothing —
/// and the failure message quotes the sentence it matched so the misdirection is visible in the
/// first line a maintainer reads. Narrowing the match to the comment block naming the licence is
/// the fix if it ever fires; it is not taken pre-emptively because a block-splitting bug would
/// silently narrow the sweep, and a claim slipping through is the failure this row exists to
/// prevent.</para>
/// </remarks>
public sealed class LicencePackagingWiringTests
{
    private const string Props = "Directory.Build.props";

    private const string Targets = "Directory.Build.targets";

    private const string ReleaseWorkflow = ".github/workflows/release.yml";

    /// <summary>The licence file this repository keeps at its root and packs.</summary>
    private const string LicenceFile = "LICENSE.txt";

    /// <summary>The project that packs today, and therefore the one whose comments are followed.</summary>
    private const string PackableProject = "src/Rendlio.Cli/Rendlio.Cli.csproj";

    /// <summary>
    /// <c>PackagePath</c> values that put a packed file at the root of the package, which is where
    /// release.yml's refusal step looks for the licence text.
    /// </summary>
    private static readonly string[] PackageRootPaths = [string.Empty, "/", "\\"];

    /// <summary>
    /// Present-tense claims that the licence file has yet to arrive, in the wordings this
    /// repository has actually used. One per file that has carried the claim, in the order each
    /// was found: <c>Directory.Build.props</c>, <c>src/Rendlio.Cli/Rendlio.Cli.csproj</c>, and
    /// <c>.github/workflows/release.yml</c>, whose "until then this refuses" said the step below
    /// it was standing in for a file that had not arrived — after it had.
    /// </summary>
    /// <remarks>
    /// Deliberately NOT in this list: "packs WITHOUT licence metadata". Both files carry it, and in
    /// <c>Directory.Build.props</c> it is the true conditional that explains the <c>Exists()</c>
    /// guard ("While the file is absent a packable project … packs WITHOUT licence metadata"). A
    /// phrase that both a true and a false sentence contain cannot separate them. The same test
    /// excludes the bare "until then", which a true conditional about the <c>Exists()</c> fallback
    /// could reach for; the verb is what makes the release-workflow wording a claim about now.
    /// </remarks>
    private static readonly string[] StillToComeClaims =
    [
        "lands at the repo root after",
        "does not exist yet",
        "until then this refuses",
    ];

    /// <summary>
    /// A TODO asking for the licence file to be landed. An instruction is worse than a stale
    /// sentence: it names an action, so a maintainer who reads it does it.
    /// </summary>
    private static readonly Regex LandItTodo =
        new(@"TODO\([^)]*\):\s*land\s+LICENSE\.txt", RegexOptions.None);

    [Fact]
    public void The_props_declare_the_licence_file_and_no_expression()
    {
        var props = XDocument.Load(Path.Combine(RepoRoot(), Props));
        string[] files = [.. props.Descendants("PackageLicenseFile").Select(e => e.Value.Trim())];
        string[] acceptance = [.. props.Descendants("PackageRequireLicenseAcceptance").Select(e => e.Value.Trim())];

        Assert.True(
            files is [LicenceFile],
            $"{Props} declares [{string.Join(", ", files)}] as PackageLicenseFile. Rendlio Sheets is "
                + "licensed under the Purpose Source License 1.0, whose identifier NuGet does not "
                + $"accept as an expression, so exactly one property has to name '{LicenceFile}' "
                + "(FS-14 §9 item 3).");
        Assert.Empty(props.Descendants("PackageLicenseExpression"));
        Assert.True(
            acceptance is ["false"],
            $"{Props} declares [{string.Join(", ", acceptance)}] as PackageRequireLicenseAcceptance. "
                + "Installing a package is not made conditional on a licence prompt, so exactly one "
                + "property has to say 'false'.");
    }

    [Fact]
    public void The_packed_item_puts_the_licence_text_at_the_root_of_the_package()
    {
        // The text travels with the package (§11 of the licence), at its root, where the
        // release workflow's refusal step looks for it by name.
        string name = LicenceFileName();
        XElement item = PackedLicenceItem();

        Assert.Equal("true", (string?)item.Attribute("Pack") ?? string.Empty);

        string packagePath = (string?)item.Attribute("PackagePath") ?? string.Empty;
        Assert.True(
            PackageRootPaths.Contains(packagePath, StringComparer.Ordinal),
            $"{Targets} packs {name} to PackagePath '{packagePath}'. release.yml's refusal step "
                + "greps for a package-root entry of that name, so the item has to land it there.");
    }

    [Fact]
    public void The_packed_item_is_guarded_on_the_file_existing()
    {
        // The guard is what lets a checkout without the licence file still build and pack, and the
        // release workflow's refusal step is what stops such a package from being published.
        string name = LicenceFileName();
        string guard = $"Exists('$(MSBuildThisFileDirectory){name}')";
        string itemGroupCondition =
            (string?)PackedLicenceItem().Parent?.Attribute("Condition") ?? string.Empty;

        Assert.True(
            itemGroupCondition.Contains(guard, StringComparison.Ordinal),
            $"{Targets}' ItemGroup is not guarded on {guard}: condition read was "
                + $"'{itemGroupCondition}'.");
    }

    [Fact]
    public void The_release_refusal_step_names_the_entry_the_pack_produces()
    {
        // release.yml refuses to push a package that carries no licence text, which is the one
        // thing standing between the Exists() fallback and a package on nuget.org without its
        // licence. It tests for a package-root entry by name, so it and the packed item have to
        // agree on that name — and nothing else in the repository makes them.
        string name = LicenceFileName();
        string workflow = Read(ReleaseWorkflow);
        string expected = $"grep -qx '{name}'";

        Assert.True(
            workflow.Contains(expected, StringComparison.Ordinal),
            $"{ReleaseWorkflow} has no \"{expected}\" test. That step is what refuses to publish a "
                + $"package carrying no licence; if the name it greps for and the name "
                + $"{Props} packs ('{name}') drift apart, the refusal either never fires or fires "
                + "on every release. If the step's shell form changed, re-pin it here in the same "
                + "change.");
    }

    [Fact]
    public void No_build_file_says_the_licence_file_is_still_to_come()
    {
        string name = LicenceFileName();
        (string Path, string Relative)[] carriers =
            [.. BuildFiles().Where(file => Flatten(File.ReadAllText(file.Path))
                .Contains(name, StringComparison.Ordinal))];

        // Self-check: the sweep is scoped to build files that name the licence file, so an empty
        // scope would pass for a repository that had stopped mentioning it at all.
        Assert.Contains(PackableProject, carriers.Select(file => file.Relative), StringComparer.Ordinal);
        Assert.Contains(Props, carriers.Select(file => file.Relative), StringComparer.Ordinal);

        if (!File.Exists(Path.Combine(RepoRoot(), name)))
        {
            // The file is not there, so saying so is correct. LicenceAndNoticeTests is what fails
            // when it goes missing; this row has nothing to add to that.
            return;
        }

        string[] offenders =
        [
            .. carriers
                .Select(file => (file.Relative, Text: Flatten(File.ReadAllText(file.Path))))
                .Select(file => (
                    file.Relative,
                    file.Text,
                    Claim: StillToComeClaims
                        .FirstOrDefault(claim => file.Text.Contains(claim, StringComparison.Ordinal))
                        ?? (LandItTodo.Match(file.Text) is { Success: true } todo ? todo.Value : null)))
                .Where(file => file.Claim is not null)
                .Select(file => $"{file.Relative} — \"{file.Claim}\"\n      in: …{InContext(file.Text, file.Claim!)}…")
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            offenders.Length == 0,
            $"{name} is at the repository root, and these build files still tell a maintainer it "
                + $"is not:\n\n  {string.Join("\n  ", offenders)}\n\n"
                + "These are the files that decide what is packed, so a claim here is not a stale "
                + "comment but a wrong instruction sitting where it will be followed — a reader is "
                + "told the package has no licence metadata and sent to land a file that is "
                + "already there.");
    }

    /// <summary>The licence file name, as this class asserts it is packed.</summary>
    private static string LicenceFileName() => LicenceFile;

    /// <summary>The packed <c>None</c> item in <see cref="Targets"/> that carries the licence file.</summary>
    private static XElement PackedLicenceItem()
    {
        string name = LicenceFileName();
        var targets = XDocument.Load(Path.Combine(RepoRoot(), Targets));

        XElement[] items =
        [
            .. targets.Descendants("None").Where(element => ((string?)element.Attribute("Include"))
                ?.EndsWith(name, StringComparison.Ordinal) == true),
        ];

        Assert.True(
            items.Length == 1,
            $"{Targets} has {items.Length} None items including '{name}'. Exactly one packs the "
                + "licence text into every packable project, and no property can put it in the "
                + "package.");

        return items[0];
    }

    /// <summary>
    /// Line-comment markers, which repeat on every wrapped line and so land inside a claim
    /// whenever one wraps. Dropped by <see cref="Flatten"/> as whitespace would be.
    /// </summary>
    /// <remarks>
    /// The block delimiters <c>&lt;!--</c> and <c>--&gt;</c> are deliberately NOT here. They occur
    /// once per comment rather than once per line, so they never sit inside a wrapped sentence, and
    /// dropping them would splice the end of one comment onto the start of the next — inventing a
    /// sentence no file contains. <c>//</c> earns its place by being the marker of the first
    /// <c>.cs</c> or script file to enter <see cref="BuildFiles"/>, not by any file in scope today.
    /// </remarks>
    private static readonly string[] LineCommentMarkers = ["#", "//"];

    /// <summary>Collapses each run of whitespace to one space, so a claim survives a line break.</summary>
    /// <remarks>
    /// <para>Not optional. These are wrapped comments, and every phrase in
    /// <see cref="StillToComeClaims"/> is longer than what fits on one of their lines — a raw
    /// <c>Contains</c> finds none of them in any of the files.</para>
    /// <para>Whitespace alone is not enough for <c>.github/workflows/release.yml</c>, the one file
    /// in scope whose comments carry a marker on every line: flattening leaves those <c>#</c>
    /// tokens between the words, so a claim escaped whenever a wrap fell inside it. Measured, not
    /// supposed — moving one word of the release workflow's own "until then this refuses" onto the
    /// previous line, changing nothing else, passed this class 16/16 with the false sentence still
    /// in the file. Since a wrap point moves whenever anyone edits the sentence before it, that put
    /// the sweep's whole guarantee at the mercy of a reflow.</para>
    /// </remarks>
    private static string Flatten(string text) =>
        string.Join(
            ' ',
            text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Where(token => !LineCommentMarkers.Contains(token, StringComparer.Ordinal)));

    /// <summary>The matched claim with the prose around it, so the offender list shows its subject.</summary>
    /// <remarks>
    /// The row matches file-wide (see the class remarks), so a phrase can in principle be caught in
    /// a sentence that is not about the licence at all. Quoting the neighbourhood is what makes that
    /// visible immediately rather than after a maintainer has gone looking for a licence claim that
    /// is not there.
    /// </remarks>
    private static string InContext(string flattened, string claim, int margin = 70)
    {
        int at = flattened.IndexOf(claim, StringComparison.Ordinal);
        if (at < 0)
        {
            return claim;
        }

        int start = Math.Max(0, at - margin);
        int end = Math.Min(flattened.Length, at + claim.Length + margin);

        return flattened[start..end];
    }

    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(
            RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// The build files that decide what is packed: the root props and targets pair, the two other
    /// identity files, the release workflow, and every project file outside build output.
    /// </summary>
    private static IEnumerable<(string Path, string Relative)> BuildFiles()
    {
        string root = RepoRoot();

        string[] named =
        [
            Props,
            Targets,
            "src/Directory.Build.props",
            "Directory.Packages.props",
            ReleaseWorkflow,
        ];

        foreach (string relative in named)
        {
            string path = Path.Combine(
                root, relative.Replace('/', Path.DirectorySeparatorChar));

            if (File.Exists(path))
            {
                yield return (path, relative);
            }
        }

        foreach (string path in Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, path);
            string[] segments = relative.Split(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (segments.Contains("bin", StringComparer.OrdinalIgnoreCase)
                || segments.Contains("obj", StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            yield return (path, relative.Replace(Path.DirectorySeparatorChar, '/'));
        }
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
