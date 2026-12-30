using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The build half of the release-date stamp (<c>Directory.Build.props</c>): that
/// <c>$(RendlioReleaseDate)</c> really is
/// derived from <c>SOURCE_DATE_EPOCH</c>, that it really falls back to the epoch when the variable is
/// unset, and that both stamps are still applied.
/// <para>
/// <c>ReleaseDateStampTests</c> asserts the value a compiled assembly carries, which is the half that
/// matters at run time — but it can only see the value <em>this</em> build produced. It would pass
/// unchanged on a repo whose derivation had been replaced by the literal <c>1970-01-01</c>, and that
/// is precisely the regression that matters: the version banner and every compat report carry this
/// date, so a release build stuck at the epoch would tell every reader it was built in 1970. The only
/// way to see the derivation is to evaluate it with the variable set, which is what these tests do.
/// </para>
/// <para>
/// They live in this project for the reason <see cref="BuildOutputPathTests"/> and
/// <see cref="RepoBuildConfigurationTests"/> do: repo-wide build invariants that no single library
/// owns are asserted here, and the nested-MSBuild machinery already exists here.
/// </para>
/// </summary>
public sealed class ReleaseDateStampPlumbingTests
{
    /// <summary>The property <c>Directory.Build.props</c> derives and both stamps read.</summary>
    private const string Property = "RendlioReleaseDate";

    /// <summary>
    /// How long one <see cref="Evaluate"/> child may take before it is a hang rather than a slow box.
    /// A property evaluation with no target takes a second or two on an idle computer. It reads some
    /// hundred small files of the SDK, though, and 60 to 97 seconds were measured on 2026-12-30 with
    /// the computer at work, so a ceiling of two minutes turned good changes red now and then.
    /// </summary>
    private const int PatienceMilliseconds = 600_000;

    /// <summary>
    /// The project that applies the strongly-typed attribute — the one project that can, because the
    /// attribute type is declared in it and FS-00 §4 makes it a leaf with no project references.
    /// </summary>
    private const string StampedProject = "src/Rendlio.Report/Rendlio.Report.csproj";

    /// <summary>
    /// The attribute the release-date stamp names, fully qualified as an <c>AssemblyAttribute</c> item has
    /// to name it.
    /// </summary>
    private const string AttributeType = "Rendlio.Report.RendlioReleaseDateAttribute";

    /// <summary>
    /// <c>SOURCE_DATE_EPOCH</c> values and the date the release-date stamp derives from each. Literal pairs
    /// rather than a computed expectation, so the test is an oracle and not a second copy of the
    /// derivation.
    /// </summary>
    public static TheoryData<string, string> DerivedDates { get; } = new()
    {
        // Midnight and one second before the next midnight: the same date, which is what makes the
        // derivation a truncation to a day rather than a rounding.
        { "1787097600", "2026-08-19" },
        { "1787183999", "2026-08-19" },

        // Midday on the epoch itself. "0" is not the empty string, so this takes the derived branch
        // and must still land on the epoch date rather than on the fallback by accident.
        { "43200", "1970-01-01" },

        // A leap day, because a derivation that went through a naive day count would miss it.
        { "951782400", "2000-02-29" },
    };

    /// <summary>
    /// The muxer that launched this test host, so the nested evaluation resolves the same
    /// <c>global.json</c>-pinned SDK. Falls back to PATH when the SDK did not export it.
    /// </summary>
    private static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>
    /// Variables MSBuild exports to its children. This test host is itself a descendant of an MSBuild
    /// invocation, so leaving them in place could point the nested evaluation at a different SDK than
    /// <c>global.json</c> pins.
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

    [Theory]
    [MemberData(nameof(DerivedDates))]
    public void The_release_date_is_derived_from_SOURCE_DATE_EPOCH(string epoch, string expected)
    {
        Evaluate(epoch).ShouldBe(
            expected,
            $"SOURCE_DATE_EPOCH={epoch} must stamp {expected}. The release-date stamp derives the release "
            + "date from the same variable that makes the build reproducible.");
    }

    [Fact]
    public void An_unset_SOURCE_DATE_EPOCH_falls_back_to_the_development_date()
    {
        // The development fallback, and the reason Directory.Build.props warns against "fixing" it to today:
        // a dev build stamped with today's date would licence-gate development and break build
        // determinism at the same time.
        Evaluate(epoch: null).ShouldBe(Rendlio.Report.RendlioBuild.DevelopmentReleaseDate);
    }

    [Fact]
    public void An_empty_SOURCE_DATE_EPOCH_falls_back_too()
    {
        // Unset and set-to-empty are indistinguishable on Windows, which is the same carve-out
        // FS-12 §5 makes for the RENDLIO_MAX_* overrides. An empty value must not reach
        // FromUnixTimeSeconds, where it would fail the build rather than fall back.
        Evaluate(string.Empty).ShouldBe(Rendlio.Report.RendlioBuild.DevelopmentReleaseDate);
    }

    [Fact]
    public void The_repo_wide_metadata_stamp_is_still_applied_to_every_assembly()
    {
        var props = XDocument.Load(Path.Combine(CliTestPaths.Root, "Directory.Build.props"));

        XElement[] stamps =
        [
            .. props.Descendants()
                .Where(static element =>
                    string.Equals(element.Name.LocalName, "AssemblyMetadata", StringComparison.Ordinal)
                    && string.Equals(
                        element.Attribute("Include")?.Value,
                        Property,
                        StringComparison.Ordinal)),
        ];

        stamps.Length.ShouldBe(
            1,
            "Directory.Build.props carries the release-date stamp's \"every release assembly\" half as one "
            + $"AssemblyMetadata item named {Property}. It is what the fourteen assemblies that "
            + "cannot reference Rendlio.Report are stamped with.");

        stamps[0].Attribute("Value")?.Value.ShouldBe(
            $"$({Property})",
            "the metadata stamp has to read the derived property, not a literal.");
    }

    [Fact]
    public void The_strongly_typed_attribute_is_applied_from_the_same_property()
    {
        var project = XDocument.Load(Path.Combine(
            CliTestPaths.Root,
            StampedProject.Replace('/', Path.DirectorySeparatorChar)));

        XElement[] attributes =
        [
            .. project.Descendants()
                .Where(static element =>
                    string.Equals(element.Name.LocalName, "AssemblyAttribute", StringComparison.Ordinal)
                    && string.Equals(
                        element.Attribute("Include")?.Value,
                        AttributeType,
                        StringComparison.Ordinal)),
        ];

        attributes.Length.ShouldBe(
            1,
            $"{StampedProject} applies the strongly-typed release-date stamp. Without it "
            + "RendlioBuild.ReleaseDate throws and no report can be written.");

        attributes[0].Elements()
            .First(static element => string.Equals(element.Name.LocalName, "_Parameter1", StringComparison.Ordinal))
            .Value
            .ShouldBe(
                $"$({Property})",
                "both stamps read one property, or the diagnostic stamp and the licence-gating one "
                + "can disagree about which build this is.");
    }

    /// <summary>
    /// Evaluates <c>$(RendlioReleaseDate)</c> in a child MSBuild with a chosen
    /// <c>SOURCE_DATE_EPOCH</c>.
    /// </summary>
    /// <param name="epoch">
    /// The value to export, or <see langword="null"/> to guarantee the variable is absent. The host's
    /// own value is always removed first, so the result does not depend on how this process was
    /// launched.
    /// </param>
    /// <returns>The evaluated property.</returns>
    private static string Evaluate(string? epoch)
    {
        string project = Path.Combine(
            CliTestPaths.Root,
            StampedProject.Replace('/', Path.DirectorySeparatorChar));
        File.Exists(project).ShouldBeTrue($"'{StampedProject}' has moved — update this test.");

        var startInfo = new ProcessStartInfo(DotnetHost)
        {
            WorkingDirectory = CliTestPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add(project);

        // -getProperty with no target evaluates and prints; it executes no targets and writes nothing
        // under bin/ or obj/, so it is safe to run inside `dotnet test`.
        startInfo.ArgumentList.Add($"-getProperty:{Property}");

        foreach (string leaked in LeakedMsbuildVariables)
        {
            startInfo.Environment.Remove(leaked);
        }

        startInfo.Environment.Remove("SOURCE_DATE_EPOCH");
        if (epoch is not null)
        {
            startInfo.Environment["SOURCE_DATE_EPOCH"] = epoch;
        }

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{DotnetHost} msbuild'.");

        // Both pipes go to a reader BEFORE the wait, and the wait is bounded. Draining them in turn
        // — ReadToEnd() on stdout, then on stderr, then an unbounded WaitForExit() — is the
        // redirect-deadlock shape: a child that fills the stderr pipe while this thread sits inside
        // stdout's ReadToEnd never exits, so stdout never closes and neither read returns. `dotnet
        // msbuild` does write to stderr (MSBUILD : error MSB1008 is one line it puts there), and one
        // short line of stdout is not an argument for the shape: a child that hangs hangs the TEST
        // HOST, and a stopped host is TRN003/004/005 — a whole-solution re-run that carries no
        // verdict at all (CONTRIBUTING.md, tools/test-gate/README.md §"Why a host stops"). Bounded, the
        // same wedge is one red row that names this test and the child it could not finish. Same
        // shape as PlatformSensitivityGateTests.Translate, which spawns from this same project.
        Task<string> outDrain = process.StandardOutput.ReadToEndAsync();
        Task<string> errDrain = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(PatienceMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail(
                $"'{DotnetHost} msbuild {StampedProject} -getProperty:{Property}' with "
                + $"SOURCE_DATE_EPOCH='{epoch}' did not exit within "
                + PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)
                + " ms and was killed. Evaluating one property executes no targets, so the ceiling "
                + "is a diagnosis and not a measurement of anything.");
        }

        string stdout = outDrain.GetAwaiter().GetResult();
        string stderr = errDrain.GetAwaiter().GetResult();

        process.ExitCode.ShouldBe(
            0,
            $"Evaluating {Property} with SOURCE_DATE_EPOCH='{epoch}' failed.\n"
            + $"stdout: {stdout}\nstderr: {stderr}");

        return stdout.Trim();
    }
}
