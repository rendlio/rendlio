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
/// </remarks>
public sealed class NativeShimPackagingTests
{
    /// <summary>The project whose item groups are under test.</summary>
    private const string ProjectRelativePath = "src/Rendlio.Recalc/Rendlio.Recalc.csproj";

    /// <summary>
    /// The RID directory this class stages into. Deliberately not a real RID: it is created and
    /// removed inside one test, and a name no runtime graph knows means a copy that outlived a
    /// crashed host is recognisable on sight rather than mistaken for a build artefact.
    /// </summary>
    private const string SentinelRid = "zz-packaging-test";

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

    /// <summary>The repo-root-relative directory the csproj globs.</summary>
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
        string staged = Path.Combine(NativeRoot, SentinelRid);

        // Self-healing: a host killed mid-test leaves the directory behind, and a stale sentinel
        // would then be indistinguishable from the one this run is about to assert on.
        Clean(staged);
        Directory.CreateDirectory(staged);

        try
        {
            foreach (string library in ShippingLibraries)
            {
                File.WriteAllBytes(Path.Combine(staged, library), [0x00]);
            }

            foreach (string diagnostic in NonShippingFiles)
            {
                File.WriteAllBytes(Path.Combine(staged, diagnostic), [0x00]);
            }

            IReadOnlyList<NoneItem> items = EvaluateNoneItems();

            // Non-vacuity: the notice item is unconditional, so a parse that returned nothing —
            // or an evaluation that silently failed — would make every row below pass by absence.
            items.ShouldNotBeEmpty("the project evaluated no None items at all.");

            foreach (string library in ShippingLibraries)
            {
                NoneItem? item = items.SingleOrDefault(candidate =>
                    candidate.FullPath.EndsWith($"/{SentinelRid}/{library}", StringComparison.Ordinal));

                item.ShouldNotBeNull(
                    $"'{library}' staged under artifacts/native/{SentinelRid}/ produced no None item. "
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
            Clean(staged);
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
    /// <returns>Every <c>None</c> item the project evaluates, in declaration order.</returns>
    private static IReadOnlyList<NoneItem> EvaluateNoneItems()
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
        startInfo.ArgumentList.Add("-getItem:None");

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

        return Parse(stdout);
    }

    /// <summary>Reads the <c>-getItem:None</c> JSON document.</summary>
    /// <param name="stdout">Everything the evaluation printed.</param>
    /// <returns>The items, or an empty list when the project declares none.</returns>
    private static IReadOnlyList<NoneItem> Parse(string stdout)
    {
        // `-getItem` prints JSON and nothing else, but a restore notice ahead of it would make
        // the document un-parseable in a way that reads as a malformed project. Start at the brace.
        int start = stdout.IndexOf('{', StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"the evaluation printed no JSON document:\n{stdout}");

        using var document = JsonDocument.Parse(stdout[start..]);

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

    /// <summary>Removes a staged directory and everything under it, if it is there.</summary>
    /// <param name="directory">The directory to remove.</param>
    private static void Clean(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
