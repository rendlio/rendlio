using System.Diagnostics;
using System.Text.Json;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// Holds <c>src/Rendlio.Recalc/Rendlio.Recalc.csproj</c>'s native payload to the layout FS-11 §5.3
/// fixes: a library staged under <c>artifacts/native/&lt;rid&gt;/</c> arrives in the build output as
/// <c>runtimes/&lt;rid&gt;/native/&lt;lib&gt;</c>, for every shipping RID and none of the diagnostics
/// beside them.
/// </summary>
/// <remarks>
/// <para>
/// The csproj states that behaviour in prose and nothing measured it. Only <c>win-x64</c> is ever
/// exercised on a developer box — <c>tools/recalc-shim/build.ps1</c> builds no <c>.dylib</c> at all
/// and the Linux libraries arrive on a runner — so a typo in the <c>.so</c> or <c>.dylib</c> half of
/// the glob would ship three of the four RID archives with no native inside and no build, test or
/// format gate would notice. The <c>Link</c> transform is the same kind of claim: it rests on
/// <c>%(RecursiveDir)</c> resolving to the <c>&lt;rid&gt;/</c> segment the <c>**</c> matched, which is
/// MSBuild semantics rather than anything this repository controls.
/// </para>
/// <para>
/// Evaluation rather than a build, the way <c>Rendlio.Cli.Tests.BuildOutputPathTests</c> does it:
/// <c>dotnet msbuild -getItem:None</c> runs no targets and writes nothing under <c>bin/</c> or
/// <c>obj/</c>, so it is safe to run inside <c>dotnet test</c>. The item's <c>Link</c> is what the
/// copy step consumes, so pinning the evaluated item pins the file's destination without paying for
/// a build of the whole graph.
/// </para>
/// <para>
/// The staged library goes into a TEMPORARY directory outside the repository, and the evaluation is
/// pointed at it by overriding the glob's root property. Staging inside the worktree is what RE-1346
/// was: <c>dotnet test rendlio.sln</c> runs assemblies in parallel, <c>Rendlio.Cli.Tests</c> packs a
/// project that references <c>Rendlio.Recalc</c> and so evaluates the same glob, and a pack that saw
/// the staged file and reached its copy step after this class's <c>finally</c> removed it failed
/// with MSB3030 — fifteen red rows in an assembly nothing here names. Redirecting the root is what
/// removes the shared directory; <c>The_glob_root_defaults_to_the_artifacts_directory</c> is what
/// stops the redirection from lying about where a real build reads.
/// </para>
/// </remarks>
public sealed class NativeShimPackagingTests
{
    /// <summary>The project whose item groups are under test.</summary>
    private const string ProjectRelativePath = "src/Rendlio.Recalc/Rendlio.Recalc.csproj";

    /// <summary>
    /// The RID directory this class stages into, under a temporary root of its own. Deliberately
    /// not a real RID: the assertions below quote it inside a <c>runtimes/&lt;rid&gt;/native/</c>
    /// link, and a name no runtime graph knows is one no reader can mistake for a claim about a
    /// platform this product ships for.
    /// </summary>
    private const string SentinelRid = "zz-packaging-test";

    /// <summary>
    /// The property holding the directory the payload glob reads. Overriding it for the length of
    /// one evaluation is what lets the staging happen outside the repository; see the remarks.
    /// </summary>
    private const string GlobRootProperty = "RendlioNativeArtifactsRoot";

    /// <summary>
    /// Characters MSBuild reads inside an item spec: <c>;</c> separates specs, and <c>*</c> and
    /// <c>?</c> are wildcards. A root carrying one is not a path this class can glob from.
    /// </summary>
    private static readonly char[] HostileToAnItemSpec = [';', '*', '?'];

    /// <summary>
    /// The extensions the glob ships, and a library name for each. The three are the shipping
    /// forms of a <c>cdylib</c>; <c>osx-arm64</c> and the two Linux RIDs are built only on a
    /// runner, which is why their extensions are asserted here rather than left to CI.
    /// </summary>
    private static readonly string[] ShippingLibraries =
    [
        "rendlio_recalc_shim.dll",
        "librendlio_recalc_shim.so",
        "librendlio_recalc_shim.dylib",
    ];

    /// <summary>
    /// Files <c>build.ps1</c> drops beside a library that must NOT travel into <c>runtimes/</c>.
    /// <c>abi.txt</c> records whether a <c>win-x64</c> directory holds the <c>-gnu</c> library the
    /// local script builds or the <c>-msvc</c> one CI ships (ADR-019 §Cross-RID build); it is a
    /// local diagnostic, and the csproj's stated reason for naming extensions rather than excluding
    /// names is that it stays out of a published folder.
    /// </summary>
    private static readonly string[] NonShippingFiles = ["abi.txt"];

    /// <summary>The directory the csproj globs when nothing overrides its root.</summary>
    private static string NativeRoot => Path.Combine(RepoPaths.Root, "artifacts", "native");

    /// <summary>
    /// The muxer that launched this test host, so the nested evaluation resolves the same
    /// <c>global.json</c>-pinned SDK. Falls back to PATH when the SDK did not export it.
    /// </summary>
    private static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>
    /// Variables MSBuild exports to its children. The test host is a descendant of an MSBuild
    /// invocation, so leaving these in place could point the nested evaluation at a different SDK
    /// than <c>global.json</c> pins and make the result meaningless.
    /// </summary>
    private static readonly string[] LeakedMsbuildVariables =
    [
        "MSBUILD_EXE_PATH",
        "MSBuildExtensionsPath",
        "MSBuildExtensionsPath32",
        "MSBuildExtensionsPath64",
        "MSBuildLoadMicrosoftTargetsReadOnly",
        "MSBuildSDKsPath",
    ];

    [Fact]
    public void Every_shipping_library_extension_is_linked_under_runtimes_rid_native()
    {
        string root = Directory.CreateTempSubdirectory("rendlio-native-packaging").FullName;

        try
        {
            // The three specs the payload glob is built from are `;`-separated and end in `**`, so
            // a root carrying one of MSBuild's own metacharacters would be split or re-globbed, and
            // the failure would arrive dressed as a missing item rather than as a fact about TEMP.
            root.IndexOfAny(HostileToAnItemSpec).ShouldBe(
                -1,
                $"the temporary directory '{root}' carries a character MSBuild reads inside an item "
                    + "spec, so it cannot serve as a glob root. Point TEMP somewhere plainer.");

            // RE-1346 itself, pinned from inside the test that caused it. Every row below asserts
            // the item group's shape through an OVERRIDDEN root, and an override that names the
            // repository's own artifacts/native/ satisfies all of them just as well — which is
            // precisely what this class used to do. MEASURED 2026-12-02: put the staging back in
            // the tree and all four rows stay green, and the `finally` then wipes the evidence, so
            // the only surviving symptom is fifteen red `ToolPackageContentTests` in an assembly
            // this file never names. The staging's LOCATION therefore gets an assertion of its
            // own, here, where a revert reds in the test that performed it.
            //
            // Both sides carry a trailing separator before the prefix comparison, so a sibling of
            // the repository whose name merely begins with its own is not read as being under it.
            // Case-insensitive on both platforms rather than branching per OS: the worst a
            // case-folding comparison can do here is call a directory nested when a case-sensitive
            // filesystem would not — a red. It cannot produce the failure that matters, which is a
            // genuinely nested root going unnoticed.
            string repository = WithTrailingSeparator(RepoPaths.Root);

            WithTrailingSeparator(root)
                .StartsWith(repository, StringComparison.OrdinalIgnoreCase)
                .ShouldBeFalse(
                    $"the staging root '{root}' is inside the repository at '{repository}'. "
                        + "`dotnet test rendlio.sln` runs assemblies in parallel and "
                        + "src/Rendlio.Cli/Rendlio.Cli.csproj transitively evaluates the glob that "
                        + "directory feeds, so a library staged there is one another assembly's "
                        + "pack can copy from after this test's `finally` has removed it — MSB3030, "
                        + "against a project the change under test never went near (RE-1346). Stage "
                        + "outside the tree and hand the root in.");

            string staged = Path.Combine(root, SentinelRid);
            Directory.CreateDirectory(staged);

            foreach (string library in ShippingLibraries)
            {
                File.WriteAllBytes(Path.Combine(staged, library), [0x00]);
            }

            foreach (string diagnostic in NonShippingFiles)
            {
                File.WriteAllBytes(Path.Combine(staged, diagnostic), [0x00]);
            }

            IReadOnlyList<NoneItem> items = EvaluateNoneItems(root + Path.DirectorySeparatorChar);

            // Non-vacuity: the notice item is unconditional, so a parse that returned nothing —
            // or an evaluation that silently failed — would make every row below pass by absence.
            items.ShouldNotBeEmpty("the project evaluated no None items at all.");

            foreach (string library in ShippingLibraries)
            {
                NoneItem? item = items.SingleOrDefault(candidate =>
                    candidate.FullPath.EndsWith($"/{SentinelRid}/{library}", StringComparison.Ordinal));

                item.ShouldNotBeNull(
                    $"'{library}' staged under the glob root's {SentinelRid}/ produced no None item. "
                        + "The glob in src/Rendlio.Recalc/Rendlio.Recalc.csproj names three extensions "
                        + "and this one is not being matched, so that RID's archive would ship with no "
                        + "native library in it.");

                item.Link.ShouldBe(
                    $"runtimes/{SentinelRid}/native/{library}",
                    $"'{library}' is linked somewhere other than runtimes/<rid>/native/. FS-11 §5.3 "
                        + "fixes that path and the NuGet RID-graph convention uses the same one, so a "
                        + "library anywhere else is a library no host will probe for.");

                item.CopyToOutputDirectory.ShouldBe(
                    "PreserveNewest",
                    $"'{library}' would not be copied to the output directory.");
            }

            foreach (string diagnostic in NonShippingFiles)
            {
                items.Any(candidate =>
                    candidate.FullPath.EndsWith($"/{SentinelRid}/{diagnostic}", StringComparison.Ordinal))
                    .ShouldBeFalse(
                        $"'{diagnostic}' is a local diagnostic that build.ps1 writes beside the library, "
                            + "and it is being carried into runtimes/. The csproj names shipping "
                            + "extensions precisely so it is not.");
            }
        }
        finally
        {
            Clean(root);
        }
    }

    [Fact]
    public void The_runtimes_payload_is_exactly_the_libraries_present_on_disk()
    {
        // Both halves of the csproj's central claim, in one assertion. On a fresh checkout
        // `artifacts/` does not exist, so both sides are empty and this pins the case the csproj
        // argues at length — the glob matches nothing, yields no items and no warning, and the
        // build is clean without a Condition to get wrong. On a box where build.ps1 has run, the
        // same assertion pins the other direction: every item traces to a file that is really
        // there, so no RID is hard-coded and none is silently dropped.
        string[] onDisk = Directory.Exists(NativeRoot)
            ? [.. Directory
                .EnumerateFiles(NativeRoot, "*", SearchOption.AllDirectories)
                .Where(path => ShippingExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .Select(Normalise)
                .Order(StringComparer.Ordinal)]
            : [];

        string[] evaluated =
        [
            .. EvaluateNoneItems()
                .Where(item => item.Link.StartsWith("runtimes/", StringComparison.Ordinal))
                .Select(item => item.FullPath)
                .Order(StringComparer.Ordinal),
        ];

        evaluated.ShouldBe(
            onDisk,
            "the runtimes/ payload and the files under artifacts/native/ disagree. Every item must "
                + "trace to a staged library and every staged library must produce an item — a "
                + "difference either way means a RID ships empty or a file ships that nothing built.");
    }

    [Fact]
    public void The_notice_bill_ships_unconditionally()
    {
        // The csproj argues this one at length and the argument is load-bearing elsewhere:
        // `Rendlio.Cli.Tests.DependencyNoticeShippingTests` asserts set equality over licenses/, so
        // a notice whose presence tracked the state of artifacts/ would give that test a verdict
        // that changed with whether anyone had run a container build.
        NoneItem? notice = EvaluateNoneItems().SingleOrDefault(item =>
            item.Link.StartsWith("licenses/", StringComparison.Ordinal));

        notice.ShouldNotBeNull(
            "src/Rendlio.Recalc/Rendlio.Recalc.csproj ships no licenses/ text. The crate tree "
                + "compiled into rendlio_recalc_shim is MIT/Apache-2.0 and a release archive is a "
                + "copy, so the notice travels with it (ADR-019 §What ships where).");

        notice.Link.ShouldBe("licenses/RecalcShim-THIRD-PARTY-NOTICES.txt");
        notice.FullPath.ShouldEndWith(
            "/native/rendlio-recalc-shim/THIRD-PARTY-NOTICES.txt",
            Case.Sensitive,
            "the bill must be the generated one beside the crate, not a copy that can drift.");
        File.Exists(notice.FullPath.Replace('/', Path.DirectorySeparatorChar)).ShouldBeTrue(
            "the notice item points at a file that is not there, so the build would fail to copy it.");
    }

    [Fact]
    public void The_glob_root_defaults_to_the_artifacts_directory()
    {
        // `Every_shipping_library_extension_is_linked_under_runtimes_rid_native` asserts the item
        // group's SHAPE through an OVERRIDDEN root, so on its own it would pass just as happily if
        // the default named a directory no build has ever written to — the parameterisation that
        // ended the cross-assembly race is also a place a typo could hide. This is the other half
        // of it: with nothing overridden, the property resolves to the directory
        // `tools/recalc-shim/build.ps1` writes and `.github/workflows/build.yml` downloads into.
        //
        // The trailing separator is asserted rather than trimmed off. The item specs append `**`
        // to this value directly, so a root that lost it would glob a SIBLING of `native/` whose
        // name merely starts with it — `artifacts/native-scratch/`, say — and ship what it held.
        //
        // Ordinal comparison, and it may be: the evaluation is handed an absolute project path
        // built from `RepoPaths.Root`, so `$(MSBuildThisFileDirectory)` descends from the same
        // string the expectation does and the two cannot disagree about case.
        Path.GetFullPath(EvaluateGlobRoot()).ShouldBe(
            NativeRoot + Path.DirectorySeparatorChar,
            $"'{GlobRootProperty}' does not resolve to artifacts/native/ in the repository. The "
                + "payload glob reads that property, so a build would ship whatever sits under the "
                + "directory it does name instead, and the row that overrides it would keep passing "
                + "while it did.");
    }

    /// <summary>The extensions the glob names, derived from the library list so the two cannot drift.</summary>
    private static readonly string[] ShippingExtensions =
        [.. ShippingLibraries.Select(library => Path.GetExtension(library)).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>One evaluated <c>None</c> item, reduced to the metadata the copy step consumes.</summary>
    /// <param name="FullPath">The source file, separators normalised to <c>/</c>.</param>
    /// <param name="Link">The destination below the output directory, separators normalised.</param>
    /// <param name="CopyToOutputDirectory">The copy mode, or empty when the item declares none.</param>
    private sealed record NoneItem(string FullPath, string Link, string CopyToOutputDirectory);

    /// <summary>
    /// Runs <c>dotnet msbuild &lt;project&gt; -getItem:None</c> and returns the items it prints.
    /// </summary>
    /// <param name="globRoot">
    /// The directory to read the native payload from, ending in a directory separator, or
    /// <see langword="null"/> to leave the project's own default in place.
    /// </param>
    /// <returns>Every <c>None</c> item the project evaluates, in declaration order.</returns>
    private static IReadOnlyList<NoneItem> EvaluateNoneItems(string? globRoot = null) =>
        Parse(globRoot is null ? AsItStands.Value : Evaluate(globRoot));

    /// <summary>Reads the payload glob's root back out of the project, nothing overridden.</summary>
    /// <returns>The property's value, exactly as MSBuild evaluated it.</returns>
    private static string EvaluateGlobRoot()
    {
        using var document = JsonDocument.Parse(Json(AsItStands.Value));
        return document.RootElement.GetProperty("Properties").GetProperty(GlobRootProperty).GetString()!;
    }

    /// <summary>The project with nothing overridden, evaluated once for every test that asks.</summary>
    private static readonly Lazy<string> AsItStands = new(static () => Evaluate(globRoot: null));

    /// <summary>Runs one evaluation of the project under test and returns what it printed.</summary>
    /// <param name="globRoot">An override for the payload glob's root, or <see langword="null"/>.</param>
    /// <returns>Standard output, in full.</returns>
    private static string Evaluate(string? globRoot)
    {
        string project = Path.Combine(
            RepoPaths.Root,
            ProjectRelativePath.Replace('/', Path.DirectorySeparatorChar));

        File.Exists(project).ShouldBeTrue($"'{ProjectRelativePath}' has moved — update this test.");

        var startInfo = new ProcessStartInfo(DotnetHost)
        {
            WorkingDirectory = RepoPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add(project);
        startInfo.ArgumentList.Add("-p:Configuration=Release");

        if (globRoot is not null)
        {
            // A GLOBAL property, which is what makes this work at all: MSBuild lets one override a
            // project-level assignment, and the csproj leaves its own unconditional precisely so
            // that a stray environment variable of the same name cannot do the same thing.
            startInfo.ArgumentList.Add($"-p:{GlobRootProperty}={globRoot}");
        }

        startInfo.ArgumentList.Add("-getItem:None");
        startInfo.ArgumentList.Add($"-getProperty:{GlobRootProperty}");

        foreach (string leaked in LeakedMsbuildVariables)
        {
            startInfo.Environment.Remove(leaked);
        }

        // The pin the whole repo builds under (FS-00 §5). A shell exporting Platform=x64 would
        // otherwise evaluate a different output tree, which BuildOutputPathTests pins from the
        // other side.
        startInfo.Environment.Remove("Platform");

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{DotnetHost} msbuild'.");

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        process.ExitCode.ShouldBe(
            0,
            $"Evaluating {ProjectRelativePath} failed.\nstdout: {stdout}\nstderr: {stderr}");

        return stdout;
    }

    /// <summary>
    /// The JSON document in what MSBuild printed. It prints nothing else, but a restore notice ahead of it
    /// would read as a malformed project, so this starts at the brace.
    /// </summary>
    /// <param name="stdout">Everything the evaluation printed.</param>
    /// <returns>The document.</returns>
    private static string Json(string stdout)
    {
        int start = stdout.IndexOf('{', StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"the evaluation printed no JSON document:\n{stdout}");
        return stdout[start..];
    }

    /// <summary>Reads the items out of the JSON document.</summary>
    /// <param name="stdout">Everything the evaluation printed.</param>
    /// <returns>The items, or an empty list when the project declares none.</returns>
    private static IReadOnlyList<NoneItem> Parse(string stdout)
    {
        using var document = JsonDocument.Parse(Json(stdout));

        if (!document.RootElement.GetProperty("Items").TryGetProperty("None", out JsonElement none))
        {
            return [];
        }

        return
        [
            .. none.EnumerateArray().Select(item => new NoneItem(
                Normalise(item.GetProperty("FullPath").GetString()!),
                Normalise(Metadata(item, "Link")),
                Metadata(item, "CopyToOutputDirectory"))),
        ];
    }

    /// <summary>Reads one metadata value, or empty when the item does not carry it.</summary>
    /// <param name="item">The evaluated item.</param>
    /// <param name="name">The metadata name.</param>
    /// <returns>The value, or an empty string.</returns>
    private static string Metadata(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>
    /// Normalises separators to <c>/</c> so the assertions read the same on Windows and on the
    /// Linux leg, where MSBuild writes the metadata it was given rather than the host's separator.
    /// </summary>
    /// <param name="path">A path or link as MSBuild printed it.</param>
    /// <returns>The path with forward slashes.</returns>
    private static string Normalise(string path) => path.Replace('\\', '/');

    /// <summary>
    /// Renders a directory as an absolute path ending in a separator — the form in which two of
    /// them can be compared as prefixes without a sibling whose name merely begins with the
    /// other's reading as a child of it.
    /// </summary>
    /// <param name="directory">The directory to normalise.</param>
    /// <returns>The absolute path, ending in <see cref="Path.DirectorySeparatorChar"/>.</returns>
    private static string WithTrailingSeparator(string directory) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) + Path.DirectorySeparatorChar;

    /// <summary>
    /// Removes a staged directory and everything under it, if it is there. A delete that fails is
    /// swallowed: the reason is with the <c>catch</c> blocks.
    /// </summary>
    /// <param name="directory">The directory to remove.</param>
    private static void Clean(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        // Swallowed, the way `Rendlio.Cli.Tests.PackedTool` swallows its own: a scanner still
        // holding a file this test has just written is the realistic way the delete throws, and
        // letting that out would replace the assertion result — the actual news — with a message
        // about TEMP. It costs nothing now that the root is outside the repository: what leaks is
        // four bytes in TEMP rather than a directory the next build in the tree reads as a RID.
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
