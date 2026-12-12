using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rendlio.Text;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The two files a public repository is read for before it is read for code: <c>LICENSE.txt</c>,
/// the full text of the Purpose Source License 1.0 that Rendlio Sheets is released under, and
/// <c>NOTICE</c>, which carries the copyright line and the third-party attributions for everything
/// this engine bundles or redistributes.
/// </summary>
/// <remarks>
/// <para>What the licence rows pin is the part a well-meaning edit breaks: the licence text is
/// copied, not written. A reworded, re-wrapped or shortened copy is no longer the Purpose Source
/// License 1.0 (the licence's own §12 allows the name only for the unchanged text), and the package
/// metadata (<c>PackageLicenseFile</c> in <c>Directory.Build.props</c>) would then point at a file
/// that is not the licence it names. So the whole file is held by a hash, and a
/// handful of passages name which section moved when the hash says one has. Note what these rows
/// do <em>not</em> establish: a file at the root is not a file in a package. The item that packs it
/// lives in <c>Directory.Build.targets</c>, and <c>LicencePackagingWiringTests</c> holds it.</para>
/// <para>What the <c>NOTICE</c> rows pin is completeness, and every one of them derives its
/// expectation from something else in the tree rather than from a list written here: the font
/// families are read off the fonts directory, the vendored components off
/// <c>spec/dependency-policy.json</c>, and the redistributed packages off the lock files of both
/// projects that become artefacts, since neither closure contains the other. A component that
/// arrives without an attribution is then a red build rather than a quiet omission, which is the
/// same arrangement <c>tools/licence-gate</c> already gives the licence itself.</para>
/// <para>A known limit of those three rows, recorded rather than left to be rediscovered: each
/// looks for a bare name, so a longer name that contains a shorter one satisfies the shorter one
/// too — <c>Noto</c> is inside <c>Noto Sans Arabic</c>, <c>HarfBuzzSharp</c> inside
/// <c>HarfBuzzSharp.NativeAssets.Linux</c>. It only ever weakens a row and never makes one report
/// something false, and a boundary rule would close the package half while leaving the font-profile
/// half exactly as it is, so the limit is stated here instead of half-fixed.</para>
/// <para>Naming a component is not the same as saying where its terms are, and for the two
/// licences that require their text to travel — OFL-1.1 and the MIT grant reproduced below — the
/// pointer is the operative half. So three further rows hold what <c>NOTICE</c> asserts about the
/// tree rather than about its own list: every vendored licence text in <c>src/</c> is cited, every
/// repository path cited resolves, and the one count it states is the count the lock file
/// resolves. The same argument <c>tools/licence-gate.Tests</c> makes for
/// <c>spec/dependency-policy.json</c> — an evidence string naming a deleted document is the check
/// reduced back to someone's memory — applies here with more force, because <c>NOTICE</c> is the
/// copy a recipient reads and the only one they can act on. What those rows do <em>not</em> re-do:
/// the licence texts' own bytes, their embedded resource names and the copy written beside a built
/// binary are held by <c>Rendlio.Text.Tests</c>' <c>BundledAssetsTests</c> and
/// <c>Rendlio.Render.Pdf.Tests</c>' <c>BundledIccProfileTests</c> against
/// <c>Assets/manifest.json</c>.</para>
/// </remarks>
public sealed class LicenceAndNoticeTests
{
    private const string Licence = "LICENSE.txt";

    private const string Notice = "NOTICE";

    /// <summary>The copyright holder, as <c>NOTICE</c> and the package metadata name him.</summary>
    private const string CopyrightHolder = "Dimitrie Vatra";

    /// <summary>
    /// SHA-256 over the whole of <c>LICENSE.txt</c>'s UTF-8 bytes, line endings normalised to LF,
    /// and its length. This is the published text at
    /// https://purposesource.org/license/PurposeSource-1.0.txt, unmodified.
    /// </summary>
    /// <remarks>
    /// Re-derive with:
    /// <code>
    /// python -c "import hashlib,io; b=io.open('LICENSE.txt',encoding='utf-8').read().replace(chr(13)+chr(10),chr(10)).encode('utf-8'); print(len(b), hashlib.sha256(b).hexdigest())"
    /// </code>
    /// </remarks>
    private const string LicenceSha256 = "34a34b3cc933e2b58b8ad9a34d0de49f2d6dec886c0bfbabb386dba1d09628a9";

    /// <summary>Length of the licence text in UTF-8 bytes, pinned beside the hash.</summary>
    private const int LicenceByteCount = 23021;

    /// <summary>
    /// One passage per part of the licence. These do <em>not</em> establish that the text is
    /// unmodified — <see cref="LicenceSha256"/> does that — they name <em>which</em> part moved
    /// when it has, because a hash mismatch alone cannot.
    /// </summary>
    private static readonly string[] LicenceSections =
    [
        "Purpose Source License 1.0\nhttps://purposesource.org",
        "This summary is governed by the licence terms below.",
        "1. Steward and Registry",
        "3. What you may do",
        "5. Who counts as large",
        "7. Apache-2.0 after four years",
        "11. Notices",
        "13. No warranty",
        "Licence text copyright (C) 2026 Purpose Source Association",
    ];

    /// <summary>The command line's lock file: its closure is what a release archive carries.</summary>
    private const string CommandLineLockFile = "src/Rendlio.Cli/packages.lock.json";

    /// <summary>The engine library's lock file: its closure is what a consumer of the package acquires.</summary>
    private const string EngineLockFile = "src/Rendlio.Engine/packages.lock.json";

    /// <summary>
    /// The lock files of the two projects that become artefacts. Neither closure is a subset of the
    /// other, so both are read.
    /// </summary>
    private static readonly string[] ArtefactLockFiles = [CommandLineLockFile, EngineLockFile];

    /// <summary>
    /// English for the small counts a dependency closure reaches, so a number <c>NOTICE</c> spells
    /// out can be checked against one the tree resolves. Indexed by the number itself.
    /// </summary>
    private static readonly string[] NumberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen",
        "nineteen", "twenty",
    ];

    /// <summary>
    /// Trailing and leading punctuation a path picks up from the prose around it — a comma after a
    /// record, a full stop ending a sentence, the bracket around a parenthetical.
    /// </summary>
    private static readonly char[] CitationPunctuation = [',', '.', ';', ':', ')', '(', ']', '[', '"', '\''];

    /// <summary>
    /// Every component <c>spec/dependency-policy.json</c> declares under <c>vendoredAssets</c>,
    /// against the name <c>NOTICE</c> gives it. The policy ids are machine identifiers and the
    /// notice reads as prose, so the two spellings differ on purpose; the map is what ties them,
    /// and a component with no entry fails the row below rather than passing unnoticed.
    /// </summary>
    private static readonly Dictionary<string, string> VendoredComponentNames = new(StringComparer.Ordinal)
    {
        ["Caladea"] = "Caladea",
        ["Carlito"] = "Carlito",
        ["CompactIccProfiles"] = "Compact ICC Profiles",
        ["DisposableEmailDomains"] = "disposable-email-domains",
        ["FreeEmailDomains"] = "free-email-domains",
        ["Gelasio"] = "Gelasio",
        ["Liberation"] = "Liberation",

        // The prose name is the whole of §1.3's heading rather than "Liberation", because the id
        // above already matches that word: the two components are the licence text of the ofl-only
        // harness profile, whose faces are fetched and never committed, and the twelve faces
        // FS-06 §2 bundles. A prose name that both ids matched would let either section stand in
        // for the other's attribution (ADR-018 §The duplication with the ofl-only profile).
        ["LiberationBundled"] = "Liberation Sans, Liberation Serif and Liberation Mono",
        ["Noto"] = "Noto",
        ["NotoSansArabic"] = "Noto Sans Arabic",
        ["NotoSansCJK"] = "Noto Sans CJK",
        ["Selawik"] = "Selawik",
        ["UnicodeCharacterDatabase"] = "Unicode Character Database",
    };

    [Theory]
    [InlineData(Licence)]
    [InlineData(Notice)]
    public void The_file_exists_at_the_repository_root(string name)
    {
        string path = Path.Combine(RepoRoot(), name);

        Assert.True(
            File.Exists(path),
            $"{name} is missing from the repository root. README.md names it, and for {Licence} so "
                + "does Directory.Build.targets' packed item, so a reader follows a promise to "
                + "nothing and a pack has no licence file to carry.");
        Assert.True(
            new FileInfo(path).Length > 0,
            $"{name} exists but is empty.");
    }

    [Fact]
    public void The_licence_is_the_published_purpose_source_text_byte_for_byte()
    {
        // The text is copied, not written: a reworded or re-wrapped licence is not the one the
        // package metadata names. The whole file is pinned, because a sample of it is not.
        string licence = Read(Licence);
        byte[] bytes = Encoding.UTF8.GetBytes(licence);
        string actual = Convert.ToHexStringLower(SHA256.HashData(bytes));

        if (bytes.Length == LicenceByteCount && string.Equals(actual, LicenceSha256, StringComparison.Ordinal))
        {
            return;
        }

        string[] moved =
        [
            .. LicenceSections
                .Where(section => !licence.Contains(section, StringComparison.Ordinal))
                .Select(section => section.Split('\n')[0].Trim()),
        ];

        Assert.Fail(
            $"{Licence} is not the published Purpose Source License 1.0 text. Expected {LicenceByteCount} "
                + $"bytes hashing to {LicenceSha256}; found {bytes.Length} bytes hashing to {actual}."
                + "\n\n"
                + (moved.Length == 0
                    ? "Every pinned section is still present verbatim, so what changed lies between "
                        + "them, or in the whitespace around one."
                    : "Section(s) that moved, by opening line: " + string.Join("; ", moved))
                + "\n\nReplace the file with https://purposesource.org/license/PurposeSource-1.0.txt as "
                + "published rather than editing it in place. The copyright line belongs in "
                + $"{Notice}, not in the licence text.");
    }

    [Fact]
    public void The_licence_carries_every_section_of_the_published_text()
    {
        // The locators behind the row above, kept as a row of their own: a hash mismatch cannot
        // say which section moved, and it is what lets the failure above name one.
        string licence = Read(Licence);

        foreach (string section in LicenceSections)
        {
            Assert.True(
                licence.Contains(section, StringComparison.Ordinal),
                $"{Licence} no longer carries this passage of the Purpose Source License 1.0 verbatim:"
                    + $"\n\n{section}");
        }
    }

    [Fact]
    public void The_notice_names_the_copyright_holder_and_the_licence()
    {
        // §11 of the licence makes every copyright and attribution notice travel with each copy,
        // and the licence text itself carries no project copyright, so the NOTICE head is where
        // the project's own copyright line lives.
        string head = Flatten(string.Join('\n', Read(Notice).Split('\n').Take(10)));

        Assert.True(
            head.Contains(CopyrightHolder, StringComparison.Ordinal)
                && head.Contains("Purpose Source License 1.0", StringComparison.Ordinal),
            $"{Notice} no longer opens by naming {CopyrightHolder} and the Purpose Source License "
                + $"1.0. Its head is the one place this project's own copyright line is written; the "
                + $"licence text in {Licence} carries none, by design.");
    }

    [Fact]
    public void The_readme_names_the_licence()
    {
        string readme = File.ReadAllText(Path.Combine(RepoRoot(), "README.md"));

        Assert.True(
            readme.Contains("Purpose Source License 1.0", StringComparison.Ordinal),
            "README.md no longer names the Purpose Source License 1.0. It is the only document a stranger "
                + "is guaranteed to read, and its licence section is where the licence is named in "
                + "plain words.");
    }

    [Fact]
    public void The_notice_names_every_font_family_bundled_in_the_engine()
    {
        // The acceptance this file was added for. Read off the vendored files rather than listed
        // here: a family vendored without an attribution is exactly the omission a hand-written
        // list would share.
        string notice = Read(Notice);
        string[] families = BundledFontFamilies();

        Assert.True(
            families.Length > 0,
            "No .ttf files were found under src/Rendlio.Text/Assets/Fonts, so this row has no "
                + "oracle and its clean result would mean nothing.");

        foreach (string family in families)
        {
            Assert.True(
                notice.Contains(family, StringComparison.Ordinal),
                $"{Notice} does not name the bundled font family '{family}'. Every bundled family "
                    + "is under the SIL Open Font License, which requires the licence and "
                    + "copyright notice to travel with the font software (ADR-011, ADR-018), so a "
                    + "face that ships without an attribution ships out of compliance.");
        }
    }

    [Fact]
    public void The_notice_names_every_vendored_component_the_policy_declares()
    {
        // Compared against the notice with its whitespace collapsed: a component's name is its
        // name however the paragraph it sits in happens to wrap, and a re-flow that split one
        // across a line break would otherwise redden a file that still says the right thing.
        string notice = Flatten(Read(Notice));
        string[] declared = VendoredAssetIds();

        Assert.True(
            declared.Length > 0,
            "spec/dependency-policy.json declares no vendoredAssets, so this row has no oracle.");

        foreach (string id in declared)
        {
            Assert.True(
                VendoredComponentNames.TryGetValue(id, out string? name),
                $"spec/dependency-policy.json declares a vendored component '{id}' that "
                    + $"{nameof(VendoredComponentNames)} has no entry for. Add the name {Notice} "
                    + "gives it here and the attribution there, in the same change — a component "
                    + "vendored into this tree is a component a source distribution carries.");

            Assert.True(
                notice.Contains(name!, StringComparison.Ordinal),
                $"{Notice} does not name the vendored component '{name}' ('{id}' in "
                    + "spec/dependency-policy.json). The policy file is the record of every "
                    + "third-party file committed to this tree; the notice is where a recipient "
                    + "reads it.");
        }
    }

    [Fact]
    public void The_notice_names_every_package_the_artefacts_redistribute()
    {
        // Two closures, because there are two artefacts and neither contains the other: the command
        // line adds the Linux native satellites its per-platform publishes need, and the library's
        // net8.0 leg adds System.Diagnostics.DiagnosticSource, which is inbox on net10.0. Read from
        // the lock files because those are the resolved graphs rather than the declared ones — most
        // of these arrive transitively and are named in no project file.
        string notice = Read(Notice);
        string[] packages = RedistributedPackageIds();

        Assert.True(
            packages.Length > 0,
            "Neither lock file resolved a third-party package, so this row has no oracle.");

        foreach (string id in packages)
        {
            Assert.True(
                notice.Contains(id, StringComparison.Ordinal),
                $"{Notice} does not name '{id}', which one of the two artefact lock files resolves "
                    + $"into its closure ({string.Join(", ", ArtefactLockFiles)}). Every package in "
                    + "either closure travels inside a release archive or into a consumer's own "
                    + "graph, and every one of them is licensed on the condition that its notice "
                    + "travels with it.");
        }
    }

    [Fact]
    public void The_readme_sends_a_reader_to_both_files()
    {
        string readme = File.ReadAllText(Path.Combine(RepoRoot(), "README.md"));

        foreach (string name in new[] { Licence, Notice })
        {
            Assert.True(
                readme.Contains(name, StringComparison.Ordinal),
                $"README.md no longer names {name}. It is the only document a stranger is "
                    + "guaranteed to read, and the licence section is where both files are named.");
        }
    }

    [Fact]
    public void The_notice_says_where_the_full_text_of_every_vendored_licence_lives()
    {
        // OFL-1.1 and the MIT grant both require their text to travel with the software, so for a
        // recipient the operative line is not the component's name but the path under it. Read off
        // the tree rather than listed here, for the same reason the font row is: a text committed
        // without a pointer to it is exactly the omission a hand-written list would share.
        string notice = Flatten(Read(Notice));
        string[] texts = VendoredLicenceTexts();

        Assert.True(
            texts.Length > 0,
            "No licence texts were found under src/**/Assets/Licenses, so this row has no oracle "
                + "and its clean result would mean nothing.");

        foreach (string text in texts)
        {
            Assert.True(
                notice.Contains(text, StringComparison.Ordinal),
                $"{Notice} does not say that the full text of this vendored licence is at "
                    + $"'{text}'. The file is committed to this tree, so a source distribution "
                    + "carries it; naming the component without saying where its terms are leaves "
                    + "a recipient with an attribution they cannot act on, which is the half of "
                    + "OFL-1.1 and MIT that is a duty rather than a courtesy.");
        }
    }

    [Fact]
    public void Every_repository_path_the_notice_cites_resolves()
    {
        // The reverse direction, and the one that rots by itself: nothing that moves a file is
        // obliged to look in NOTICE, so a pointer here outlives what it points at. tools/licence-
        // gate.Tests makes this argument for spec/dependency-policy.json's evidence strings — a
        // citation naming a deleted document is the check reduced back to someone's memory. It
        // holds harder here, because this is the copy a recipient reads.
        string[] cited = CitedRepositoryPaths();

        // Self-check: the scan recognises a citation by its leading directory, so a scanner that
        // matched nothing — or a NOTICE that had stopped citing anything — would pass in silence.
        // Every text the row above requires has to be among what this one found.
        foreach (string text in VendoredLicenceTexts())
        {
            Assert.Contains(text, cited, StringComparer.Ordinal);
        }

        string[] dangling =
        [
            .. cited
                .Where(path => !Exists(path))
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            dangling.Length == 0,
            $"{Notice} cites these repository paths and the repository does not have them:\n\n  "
                + string.Join("\n  ", dangling)
                + $"\n\nA path is read out of {Notice} whenever its first segment is a directory "
                + "at the root of this repository, so each of these was written as somewhere a "
                + "reader could go. Repoint it at where the record moved to, in the change that "
                + "moved it. (A path wrapped across two lines reads as two broken ones here, and "
                + "is a defect of its own in a file whose purpose is to send someone somewhere.)");
    }

    [Fact]
    public void The_notice_states_the_closure_size_the_command_lines_lock_file_resolves()
    {
        // NOTICE's own rule for version numbers — "the copy that gets missed is the one that lies"
        // — is a rule about facts duplicated out of the resolved graph, and a count of that graph
        // is one. It is true today and nothing but this row would notice the package that made it
        // false, because adding a dependency reddens no gate that reads prose.
        string notice = Flatten(Read(Notice));
        int resolved = PackageIdsIn(CommandLineLockFile).Length;

        string[] spellings = resolved < NumberWords.Length
            ? [$"{NumberWords[resolved]} packages", $"{resolved} packages"]
            : [$"{resolved} packages"];

        Assert.True(
            spellings.Any(spelling => notice.Contains(spelling, StringComparison.Ordinal)),
            $"{Notice} does not say that {CommandLineLockFile} resolves {resolved} packages. It "
                + $"describes that closure by size, and the size is now {resolved} — looked for as "
                + $"{string.Join(" or ", spellings.Select(spelling => $"'{spelling}'"))}. If a "
                + "dependency was added or dropped, say the new number and add the component to "
                + "section 2; if only the sentence around it was reworded, re-pin the wording "
                + "here. Every other package fact in this file is derived, so this is the one that "
                + "can go stale on its own.");
    }

    /// <summary>The families of the faces bundled under <c>src/Rendlio.Text/Assets/Fonts</c>.</summary>
    /// <returns>Each family once, ordered, taken from the segment before the first hyphen.</returns>
    private static string[] BundledFontFamilies()
    {
        string fonts = Path.Combine(
            RepoRoot(), "src", "Rendlio.Text", "Assets", "Fonts");

        if (!Directory.Exists(fonts))
        {
            return [];
        }

        // The directory is still the oracle — a face nobody attributed is the omission this row
        // exists for, and only the filesystem can see one — but the family a face belongs to is
        // read off its manifest row rather than guessed from the file name. The two stopped
        // agreeing when ADR-018 vendored Liberation: `LiberationMono-Regular.ttf` is the file and
        // "Liberation Mono" is the family, and NOTICE is written in families because that is what a
        // reader of a licence notice is looking for. A file with no row is a failure of its own and
        // BundledAssetsTests is where it reds, in both directions; here it would be a family named
        // `null`, so it is made to say so instead.
        var byFile = BundledFonts.Faces.ToDictionary(
            face => face.ResourceName[(face.ResourceName.LastIndexOf('.', face.ResourceName.Length - 5) + 1)..],
            face => face.Family,
            StringComparer.Ordinal);

        return
        [
            .. Directory.EnumerateFiles(fonts, "*.ttf", SearchOption.TopDirectoryOnly)
                .Select(path => Path.GetFileName(path))
                .Select(file => byFile.TryGetValue(file, out string? family)
                    ? family
                    : $"<{file}: no Assets/manifest.json row>")
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>The <c>vendoredAssets</c> component ids in <c>spec/dependency-policy.json</c>.</summary>
    private static string[] VendoredAssetIds()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(RepoRoot(), "spec", "dependency-policy.json")));

        if (!document.RootElement.TryGetProperty("vendoredAssets", out JsonElement assets))
        {
            return [];
        }

        return
        [
            .. assets.EnumerateArray()
                .Select(asset => asset.GetProperty("id").GetString() ?? string.Empty)
                .Where(id => id.Length > 0)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// The third-party package ids resolved into the graph of either artefact project, across
    /// every target framework, project references excluded.
    /// </summary>
    private static string[] RedistributedPackageIds() =>
    [
        .. ArtefactLockFiles
            .SelectMany(PackageIdsIn)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// The third-party package ids one lock file resolves, across every target framework, project
    /// references excluded.
    /// </summary>
    private static string[] PackageIdsIn(string relative)
    {
        List<string> ids = [];

        using var document = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar))));

        foreach (JsonProperty framework in document.RootElement.GetProperty("dependencies").EnumerateObject())
        {
            foreach (JsonProperty package in framework.Value.EnumerateObject())
            {
                string? kind = package.Value.TryGetProperty("type", out JsonElement type)
                    ? type.GetString()
                    : null;

                if (!string.Equals(kind, "Project", StringComparison.Ordinal))
                {
                    ids.Add(package.Name);
                }
            }
        }

        return [.. ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Every vendored licence text committed under <c>src/**/Assets/Licenses</c>, as a
    /// repository-relative path with forward slashes.
    /// </summary>
    /// <remarks>
    /// <para>The <c>Assets/Licenses</c> pair is matched segment by segment and case-sensitively,
    /// rather than by enumerating a directory named <c>Licenses</c>: a build writes the same texts
    /// to a lowercase <c>licenses</c> folder beside every binary, and a directory-name pattern
    /// matches that on Windows and not on Linux — the platform split
    /// <c>docs/DEVELOPMENT.md</c> §6 row 2 warns about. Build output is skipped outright as
    /// well, so neither half depends on the other being right.</para>
    /// <para>Scoped to <c>src/</c>, which is what a release artefact is built from. The licence
    /// texts of the reproducible font profile sit under <c>spec/</c> and are not vendored into any
    /// assembly; <c>NOTICE</c> cites their directory, and
    /// <see cref="Every_repository_path_the_notice_cites_resolves"/> is what holds that citation.
    /// </para>
    /// </remarks>
    private static string[] VendoredLicenceTexts()
    {
        string root = RepoRoot();
        string source = Path.Combine(root, "src");

        if (!Directory.Exists(source))
        {
            return [];
        }

        List<string> texts = [];

        foreach (string path in Directory.EnumerateFiles(source, "*.txt", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
            string[] segments = relative.Split('/');

            if (segments.Contains("bin", StringComparer.OrdinalIgnoreCase)
                || segments.Contains("obj", StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            int at = Array.IndexOf(segments, "Licenses");

            if (at > 0
                && at == segments.Length - 2
                && string.Equals(segments[at - 1], "Assets", StringComparison.Ordinal))
            {
                texts.Add(relative);
            }
        }

        return [.. texts.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Every repository path <c>NOTICE</c> cites: a whitespace-delimited token, stripped of the
    /// punctuation the prose around it leaves on, whose first segment is a directory at the root
    /// of this repository.
    /// </summary>
    /// <remarks>
    /// The leading-directory test is what separates a citation from a slash that merely occurs:
    /// the MIT text reproduced in section 2 says "and/or", every upstream URL carries several, and
    /// the copy written beside a built binary is cited as <c>licenses/…</c>, which is relative to
    /// an output directory and not to this tree. None of them opens with a directory name this
    /// repository has, and the set of those names is read from the root rather than listed.
    /// </remarks>
    private static string[] CitedRepositoryPaths()
    {
        HashSet<string> top = new(
            new DirectoryInfo(RepoRoot()).EnumerateDirectories().Select(directory => directory.Name),
            StringComparer.Ordinal);

        return
        [
            .. Read(Notice)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(token => token.Trim(CitationPunctuation))
                .Where(token => token.Split('/') is { Length: > 1 } segments
                    && top.Contains(segments[0]))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>Whether a repository-relative path names a file or a directory in this tree.</summary>
    private static bool Exists(string relative)
    {
        string path = Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar));

        return File.Exists(path) || Directory.Exists(path);
    }

    /// <summary>
    /// Reads a repository-root file with its line endings normalised to LF, so that a checkout
    /// which delivered CRLF cannot fail a passage pinned across line breaks.
    /// </summary>
    private static string Read(string name) =>
        Normalise(File.ReadAllText(Path.Combine(RepoRoot(), name)));

    private static string Normalise(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Collapses each run of whitespace to one space, so a name survives a line break.</summary>
    private static string Flatten(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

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
