using System.Text.Json;
using System.Xml.Linq;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The four records ADR-012 leaves behind, and the invariants that keep them agreeing. FS-13 §3
/// step 2's rasteriser is <c>PDFtoImage</c>: pinned in <c>Directory.Packages.props</c>, attested in
/// <c>spec/dependency-policy.json</c>, enumerated component-by-component in the ADR, and scoped to
/// <c>tests/Rendlio.Harness</c> alone.
/// <para>
/// None of that is reachable by <c>tools/licence-gate</c> today, which is the whole reason this
/// suite exists. The six ids arrive as pins nothing resolves — the consuming
/// <c>PackageReference</c> lands with the FS-13 §3 steps 1–3 change — so the gate's pin path checks
/// the id, the policy entry and the recorded licence, while its nuspec cross-check (DEP011/DEP013)
/// cannot reach a package that appears in no lock file. `evidence` is an opaque string to the gate,
/// and a version quoted in an ADR or an FS module is opaque to everything.
/// </para>
/// <para>
/// So the version is READ from the pins file and every other record is asserted to quote *it*,
/// rather than any of them being asserted against a literal. Moving off 5.1.1 stays a one-line pin
/// edit — the reason it is 5.1.1 rather than the latest is that <c>PDFtoImage</c>'s SkiaSharp floor
/// is repo-wide under <c>CentralPackageTransitivePinningEnabled</c>, so 5.3.0+ would bump a shipping
/// engine dependency 3.x → 4.x — and the failure here names each document still carrying the old
/// number instead of leaving three lying records behind.
/// </para>
/// <para>
/// Lives in this project for the reason <see cref="AdrNumberingTests"/> does: a repo-wide invariant
/// spanning the pins file, the policy file, an ADR and an FS module belongs to no single library.
/// </para>
/// </summary>
public sealed class Adr012RasteriserPinTests
{
    private const string Adr = "docs/adr/012-pdfium-rasteriser-licence-chain.md";
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";
    private const string Policy = "spec/dependency-policy.json";
    private const string Pins = "Directory.Packages.props";

    /// <summary>The one project FS-00 §5's harness-only exception admits the chain into.</summary>
    private const string Harness = "tests/Rendlio.Harness";

    /// <summary>
    /// The pdfium natives the rasteriser loads. One <c>pdfium-binaries</c> commit builds all three,
    /// so they move together or the chain's evidence describes a build that was never shipped.
    /// </summary>
    private static readonly string[] Natives =
        ["bblanchon.PDFium.Linux", "bblanchon.PDFium.Win32", "bblanchon.PDFium.macOS"];

    /// <summary>Every id ADR-012 adds to the tree — six pins, six policy rows, one scope.</summary>
    private static readonly string[] Chain =
    [
        "PDFtoImage",
        "SkiaSharp.NativeAssets.WebAssembly",
        "Sungaila.PDFium.BlazorWebAssembly",
        .. Natives,
    ];

    [Fact]
    public void Every_record_of_the_rasteriser_version_quotes_the_pin()
    {
        string pin = PinnedVersion("PDFtoImage");

        // The ADR titles itself after the version it decided, so a bump that misses the document
        // leaves the decision named for a version the tree no longer pins.
        Assert.Contains(pin, Line(Adr, "# ADR-012"), StringComparison.Ordinal);

        // The evidence field names the nuspec the licence was read from. A stale version there is
        // an attestation against a file nobody opened.
        Assert.Contains($"nuspec {pin}:", Evidence("PDFtoImage"), StringComparison.Ordinal);

        // FS-13 §3 step 2 is the normative renderer sentence the diff pipeline is built from.
        Assert.Contains(pin, Step2(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_pdfium_natives_are_pinned_as_one_build_and_the_records_quote_it()
    {
        string[] versions = [.. Natives.Select(PinnedVersion).Distinct(StringComparer.Ordinal)];

        Assert.True(
            versions.Length == 1,
            "the three bblanchon.PDFium.* natives come from one pdfium-binaries commit and are "
            + $"pinned as one build; {Pins} now pins {versions.Length} different versions "
            + $"({string.Join(", ", versions)}), so ADR-012's per-component table describes a "
            + "build this tree does not use.");

        foreach (string native in Natives)
        {
            Assert.Contains($"nuspec {versions[0]}:", Evidence(native), StringComparison.Ordinal);
        }

        // A pdfium bump can move antialiasing by a pixel, so it re-baselines the whole FS-13 corpus
        // diff. The ADR is where that consequence is written down; it has to name the version.
        Assert.Contains(versions[0], Read(Adr), StringComparison.Ordinal);
    }

    [Fact]
    public void The_WebAssembly_satellite_tracks_the_engine_SkiaSharp_pin()
    {
        // The satellite arrives with PDFtoImage 5.1.1, whose non-browser dependency group is not
        // yet split. Central transitive pinning means one SkiaSharp version for the whole tree, so
        // a satellite pinned away from SkiaSharp itself is a resolution conflict waiting for the
        // first restore that resolves it — and the version decision in ADR-012 is precisely about
        // not letting a harness-only package dictate the engine's SkiaSharp.
        Assert.Equal(PinnedVersion("SkiaSharp"), PinnedVersion("SkiaSharp.NativeAssets.WebAssembly"));
    }

    [Fact]
    public void Every_pdfium_chain_package_is_scoped_to_the_harness_alone()
    {
        // `projects-only` naming exactly the harness is what makes every attribution duty in
        // ADR-012's table a duty of redistribution we never incur. `none` or `not-in-src` would
        // both still admit pdfium into a tests/** or tools/** graph, and DEP008 is silent inside
        // the list — so the restriction's FORM is the containment, not the prose around it.
        string[] expected = [Harness];

        foreach (string id in Chain)
        {
            JsonElement entry = PolicyEntry(id);

            Assert.Equal("projects-only", entry.GetProperty("restriction").GetString());
            Assert.Equal(expected, Projects(entry));
        }
    }

    [Fact]
    public void No_project_reference_reaches_the_harness_that_carries_the_chain()
    {
        // ADR-012 calls this the load-bearing half of "we owe nothing today": the harness is
        // IsPackable=false AND nothing project-references it, so pdfium reaches a developer's
        // machine and a CI runner and stops there. Four test projects consume harness *source*
        // through a linked <Compile>, which puts no package in the referrer's graph.
        //
        // The gate cannot hold this yet. DEP008 fires on a resolved package in a project outside
        // `projects`, and nothing resolves the chain until the FS-13 §3 steps 1–3 change lands — so
        // a ProjectReference added today turns the whole duty table live in silence.
        string root = RepoRoot();
        var referrers = new List<string>();
        int projectFiles = 0;
        int references = 0;

        foreach (string file in ProjectFiles())
        {
            projectFiles++;

            foreach (XElement reference in XDocument
                .Load(Path.Combine(root, file))
                .Descendants()
                .Where(static element => string.Equals(
                    element.Name.LocalName,
                    "ProjectReference",
                    StringComparison.Ordinal)))
            {
                references++;

                string include = (reference.Attribute("Include")?.Value ?? string.Empty)
                    .Replace('\\', '/');

                if (include.EndsWith("Rendlio.Harness.csproj", StringComparison.Ordinal))
                {
                    referrers.Add(file);
                }
            }
        }

        // A walk that finds nothing passes, so the walk is asserted before its result is.
        Assert.True(projectFiles > 20, $"the walk found only {projectFiles} project files under {root}");
        Assert.True(references > 0, "the walk found no ProjectReference at all, so it asserts nothing");

        Assert.True(
            referrers.Count == 0,
            "these projects reference tests/Rendlio.Harness, which pulls the pdfium chain into "
            + "their graph: that fails the licence gate with DEP008 once the rasteriser resolves, "
            + "and if the referrer ships it turns every attribution duty in ADR-012's per-component "
            + $"table into a bill ({string.Join(", ", referrers.Order(StringComparer.Ordinal))}).");
    }

    [Fact]
    public void FS_13_records_OPEN_1_as_resolved_by_the_ADR()
    {
        string open1 = Line(Fs13, "| OPEN-1 |");

        Assert.Contains("Resolved", open1, StringComparison.Ordinal);
        Assert.Contains(Adr, open1, StringComparison.Ordinal);
        Assert.Contains(Harness, open1, StringComparison.Ordinal);

        // The register is not the only place that called the chain unaudited. §3 step 2 named
        // OPEN-1 in the normative sentence, and that is the copy whoever builds the diff pipeline
        // actually reads.
        Assert.Contains(Adr, Step2(), StringComparison.Ordinal);
        Assert.DoesNotContain("licence chain audit is OPEN-1", Read(Fs13), StringComparison.Ordinal);
    }

    /// <summary>FS-13 §3's rasterisation step — the normative sentence naming the renderer.</summary>
    /// <returns>The step's whole line.</returns>
    private static string Step2() => Line(Fs13, "2. **Rasterise both PDFs at 150 dpi.**");

    /// <summary>
    /// The single line of <paramref name="relative"/> starting with <paramref name="startsWith"/>.
    /// Asserting there is exactly one is what stops a renamed heading or a reflowed table row from
    /// turning an assertion about that line into an assertion about nothing.
    /// </summary>
    /// <param name="relative">Repo-relative path of the document.</param>
    /// <param name="startsWith">The line's opening text.</param>
    /// <returns>The matching line, without its line ending.</returns>
    private static string Line(string relative, string startsWith)
    {
        string[] matches =
        [
            .. Read(relative)
                .Split('\n')
                .Select(static line => line.TrimEnd('\r'))
                .Where(line => line.StartsWith(startsWith, StringComparison.Ordinal)),
        ];

        Assert.True(
            matches.Length == 1,
            $"{relative} has {matches.Length} lines starting '{startsWith}', so an assertion about "
            + "that line would measure the wrong text, or nothing at all.");

        return matches[0];
    }

    /// <summary>The version <c>Directory.Packages.props</c> pins for one package id.</summary>
    /// <param name="id">The package id, exactly as the pin spells it.</param>
    /// <returns>The pinned version.</returns>
    private static string PinnedVersion(string id)
    {
        string[] versions =
        [
            .. XDocument
                .Load(Path.Combine(RepoRoot(), Pins))
                .Descendants()
                .Where(static element => string.Equals(
                    element.Name.LocalName,
                    "PackageVersion",
                    StringComparison.Ordinal))
                .Where(element => string.Equals(
                    element.Attribute("Include")?.Value,
                    id,
                    StringComparison.Ordinal))
                .Select(static element => element.Attribute("Version")?.Value ?? string.Empty),
        ];

        Assert.True(versions.Length == 1, $"{Pins} pins '{id}' {versions.Length} times; expected exactly one.");
        Assert.NotEqual(string.Empty, versions[0]);

        return versions[0];
    }

    /// <summary>One <c>packages</c> entry of the policy file, detached from the parsed document.</summary>
    /// <param name="id">The package id the entry records.</param>
    /// <returns>The entry.</returns>
    private static JsonElement PolicyEntry(string id)
    {
        using var document = JsonDocument.Parse(Read(Policy));

        JsonElement[] matches =
        [
            .. document.RootElement
                .GetProperty("packages")
                .EnumerateArray()
                .Where(entry => string.Equals(
                    entry.GetProperty("id").GetString(),
                    id,
                    StringComparison.Ordinal))
                .Select(static entry => entry.Clone()),
        ];

        Assert.True(matches.Length == 1, $"{Policy} has {matches.Length} entries for '{id}'; expected exactly one.");

        return matches[0];
    }

    /// <summary>The FS-00 §5 licence attestation recorded for one package.</summary>
    /// <param name="id">The package id.</param>
    /// <returns>The entry's <c>evidence</c> text.</returns>
    private static string Evidence(string id) =>
        PolicyEntry(id).GetProperty("evidence").GetString() ?? string.Empty;

    /// <summary>The project directories a <c>projects-only</c> entry admits its package into.</summary>
    /// <param name="entry">A policy <c>packages</c> entry.</param>
    /// <returns>The declared project directories.</returns>
    private static string[] Projects(JsonElement entry) =>
    [
        .. entry
            .GetProperty("projects")
            .EnumerateArray()
            .Select(static project => project.GetString() ?? string.Empty),
    ];

    /// <summary>Repo-relative paths of every project file a <c>ProjectReference</c> can live in.</summary>
    /// <returns>The paths, with forward slashes.</returns>
    private static IEnumerable<string> ProjectFiles()
    {
        string root = RepoRoot();
        string[] pruned = ["bin", "obj", ".git", ".vs", "artifacts", "corpus", "TestResults", "node_modules"];
        string[] extensions = [".csproj", ".props", ".targets"];
        var pending = new Stack<string>([root]);

        while (pending.Count > 0)
        {
            string directory = pending.Pop();

            foreach (string child in Directory.EnumerateDirectories(directory))
            {
                if (!pruned.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
                {
                    pending.Push(child);
                }
            }

            foreach (string file in Directory.EnumerateFiles(directory))
            {
                if (extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                {
                    yield return Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
                }
            }
        }
    }

    /// <summary>Reads a repo-relative text file whole.</summary>
    /// <param name="relative">Repo-relative path, with forward slashes.</param>
    /// <returns>The file's text.</returns>
    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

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
