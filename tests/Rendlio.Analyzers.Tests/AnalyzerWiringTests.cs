using System.Collections.Immutable;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rendlio.Analyzers.Tests;

/// <summary>
/// Guards the half of FS-12 §13 that unit tests cannot reach: that the rules are actually attached
/// to the engine projects, and that nothing downgrades them once they are. An analyzer nobody
/// references — or one every project suppresses — is a green build with nothing enforced, and the
/// failure mode is silent.
/// </summary>
/// <remarks>
/// <para>What these tests pin is the <em>declaration</em>: the item in
/// <c>src/Directory.Build.props</c>, and the absence of anything that turns the rules off. They do
/// not run a compiler, so they cannot prove the diagnostics reach a real build — that is the
/// `Build (warnings are errors)` step in <c>.github/workflows/build.yml</c>, and the probe ritual
/// (drop a violation into an engine project, build, delete it) that every round on this rule has
/// run by hand.</para>
/// <para><strong>Never write <c>element.Attribute(name)?.Value.ShouldBe(…)</c> here.</strong> The
/// null-conditional short-circuits the whole member chain including the <c>ShouldBe</c> call, so a
/// missing attribute asserts precisely nothing — it reads like a check and is not one. That mistake
/// shipped in round 1 of this work item: deleting <c>OutputItemType="Analyzer"</c> from the props
/// file left all six tests here green while an engine project with <c>Process.Start</c> in it built
/// clean. Use <see cref="AttributeOrNull"/>, which yields null and lets the assertion fail.</para>
/// </remarks>
public sealed class AnalyzerWiringTests
{
    private const string AnalyzerProject = "Rendlio.Analyzers";

    /// <summary>FS-00 §9's live rules. RENDLIO004 (public-API baseline) is M4.</summary>
    private static readonly string[] LiveRules = ["RENDLIO001", "RENDLIO002", "RENDLIO003", "RENDLIO005"];

    /// <summary>
    /// The categories those rules report under. Every one is a bulk-configuration handle
    /// (<c>dotnet_analyzer_diagnostic.category-&lt;name&gt;.severity</c>), so
    /// <see cref="EditorConfigDowngrades"/> has to watch them by name as well as the ids.
    /// </summary>
    private static readonly string[] LiveCategories =
        ["Rendlio.Correctness", "Rendlio.Determinism", "Rendlio.Security"];

    /// <summary>MSBuild properties that can suppress a diagnostic id the analyzer reports.</summary>
    private static readonly string[] SuppressingProperties = ["NoWarn", "WarningsNotAsErrors"];

    /// <summary>
    /// MSBuild properties that switch off <em>every</em> analyzer at once, this package included.
    /// They name no diagnostic id, so <see cref="ProjectFileSuppressions"/> cannot see them —
    /// <c>EnableNETAnalyzers</c> is deliberately absent, because it governs only the built-in CA
    /// rules and not a project-referenced analyzer.
    /// </summary>
    private static readonly string[] AnalyzerKillSwitchProperties = ["RunAnalyzers", "RunAnalyzersDuringBuild"];

    [Fact]
    public void Src_Directory_Build_props_loads_the_analyzer_as_an_analyzer()
    {
        XElement reference = AnalyzerProjectReference();

        // OutputItemType="Analyzer" is what makes the compiler load it as a rule set rather than
        // link it; ReferenceOutputAssembly="false" keeps Rendlio.Analyzers.dll out of the engine
        // assemblies' reference sets, because it is a build-time extension and not a dependency.
        // Both must be asserted as present — losing OutputItemType is the silent repo-wide
        // disabling of RENDLIO001 and RENDLIO005 that this file exists to catch.
        AttributeOrNull(reference, "OutputItemType").ShouldBe("Analyzer");
        AttributeOrNull(reference, "ReferenceOutputAssembly").ShouldBe("false");

        File.Exists(ResolvedIncludePath(reference)).ShouldBeTrue(
            "The analyzer ProjectReference in src/Directory.Build.props does not resolve to a file.");
    }

    [Fact]
    public void Only_the_analyzer_project_itself_is_excluded()
    {
        // An allowlist here would silently omit the next engine project someone adds, so the
        // condition has to be a single exclusion of the one project that cannot analyse itself.
        XElement itemGroup = AnalyzerProjectReference().Parent
            ?? throw new InvalidOperationException("The analyzer ProjectReference has no parent ItemGroup.");

        AttributeOrNull(itemGroup, "Condition").ShouldBe($"'$(MSBuildProjectName)' != '{AnalyzerProject}'");

        // A condition on the item itself would narrow the scope past the ItemGroup's, and the
        // assertion above would not see it.
        AttributeOrNull(AnalyzerProjectReference(), "Condition").ShouldBeNull();
    }

    [Fact]
    public void No_engine_project_carries_its_own_copy_of_the_reference()
    {
        // src/Directory.Build.props is the single source of truth. A per-project reference would
        // duplicate the analyzer and let one project drift out of scope unnoticed.
        string[] offenders =
        [
            .. EngineProjects()
                .Where(project => XDocument.Load(project)
                    .Descendants()
                    .Where(element => string.Equals(element.Name.LocalName, "ProjectReference", StringComparison.Ordinal))
                    .Any(element => (AttributeOrNull(element, "Include") ?? string.Empty)
                        .EndsWith($"{AnalyzerProject}.csproj", StringComparison.Ordinal)))
                .Select(project => Path.GetRelativePath(RepoRoot(), project)),
        ];

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Nothing_in_the_repo_downgrades_the_live_rules()
    {
        // The second silent-disable route, and the cheaper one to take by accident: the wiring can
        // be perfect while a `dotnet_diagnostic.RENDLIO001.severity = none` line or a NoWarn entry
        // turns the rule off everywhere. Both descriptors default to Error, so TreatWarningsAsErrors
        // is irrelevant to them — these are the vectors that are not.
        string[] downgrades =
        [
            .. EditorConfigDowngrades()
                .Concat(ProjectFileSuppressions())
                .Concat(AnalyzerKillSwitches()),
        ];

        downgrades.ShouldBeEmpty();
    }

    [Fact]
    public void Src_has_no_second_Directory_Build_props_that_could_shadow_the_wiring()
    {
        // The third silent-disable route, and the one with no diagnostic id and no property to
        // grep for: MSBuild imports only the *nearest* Directory.Build.props. Dropping one into
        // src/<subtree>/ detaches every project beneath it from src/Directory.Build.props — so the
        // analyzer ItemGroup never applies there, and the projects still build clean. A subtree
        // that quietly stopped being enforced is indistinguishable from one that has no violations.
        //
        // src/Directory.Build.props itself is expected; anything else under src/ must chain to its
        // parent with GetPathOfFileAbove, the way that file does.
        string[] unchained =
        [
            .. Directory.GetFiles(SourceRoot(), "Directory.Build.props", SearchOption.AllDirectories)
                .Where(file => !string.Equals(
                    Path.GetDirectoryName(file),
                    SourceRoot().TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.Ordinal))
                .Where(file => !File.ReadAllText(file).Contains("GetPathOfFileAbove", StringComparison.Ordinal))
                .Select(file => Path.GetRelativePath(RepoRoot(), file)),
        ];

        unchained.ShouldBeEmpty();
    }

    [Fact]
    public void The_analyzer_targets_netstandard20_as_roslyn_requires()
    {
        var project = XDocument.Load(Path.Combine(SourceRoot(), AnalyzerProject, $"{AnalyzerProject}.csproj"));

        project.Descendants()
            .Where(element => string.Equals(element.Name.LocalName, "TargetFramework", StringComparison.Ordinal))
            .Select(element => element.Value)
            .ShouldBe(["netstandard2.0"]);
    }

    [Fact]
    public void The_assembly_reports_exactly_the_live_rules_at_error_severity()
    {
        ImmutableArray<DiagnosticDescriptor> descriptors = Descriptors();

        descriptors.Select(descriptor => descriptor.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ShouldBe(LiveRules);

        // LiveCategories drives the config sweep above, so a rule reporting under a category that
        // list does not know about would be silently bulk-disableable.
        descriptors.Select(descriptor => descriptor.Category).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(LiveCategories);

        // FS-12 §13: "severity error". A warning would be an advisory, and the CI build step that
        // relies on these being build-breaking would pass with a violation in the tree.
        foreach (DiagnosticDescriptor descriptor in descriptors)
        {
            descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Error, descriptor.Id);
            descriptor.IsEnabledByDefault.ShouldBeTrue(descriptor.Id);
        }
    }

    [Fact]
    public void Every_reported_rule_is_declared_in_the_release_tracking_file()
    {
        // RS2008's ledger. Without it a rule id can appear in a consumer's build with no record of
        // when it started firing. Reads Unshipped only, which is where both live rules are today;
        // this needs Shipped too once a rule graduates.
        string unshipped = File.ReadAllText(
            Path.Combine(SourceRoot(), AnalyzerProject, "AnalyzerReleases.Unshipped.md"));

        foreach (DiagnosticDescriptor descriptor in Descriptors())
        {
            unshipped.ShouldContain(descriptor.Id);
        }
    }

    /// <summary>
    /// The attribute's value, or null when the attribute is absent — so a missing attribute fails
    /// the assertion instead of skipping it. See this class's remarks for why
    /// <c>Attribute(name)?.Value.ShouldBe(…)</c> must never be used in its place.
    /// </summary>
    private static string? AttributeOrNull(XElement element, string name) => element.Attribute(name)?.Value;

    /// <summary>
    /// Every analyzer-config line that sets a RENDLIO rule, or the category one reports under, to
    /// anything but error. Reads <c>.globalconfig</c> as well as <c>.editorconfig</c>: both can
    /// carry <c>dotnet_diagnostic.&lt;id&gt;.severity</c>, and the repo has no <c>.globalconfig</c>
    /// today — which is precisely why adding one would be an unwatched way in.
    /// </summary>
    /// <remarks>
    /// The category form is watched too, and it is the wider door of the two: one
    /// <c>dotnet_analyzer_diagnostic.category-Rendlio.Determinism.severity = none</c> switches off
    /// every rule in that category at once while naming no id, so an id-only sweep would report
    /// nothing wrong.
    /// </remarks>
    private static IEnumerable<string> EditorConfigDowngrades()
    {
        string[] watched =
        [
            "dotnet_diagnostic.RENDLIO",
            .. LiveCategories.Select(static category => $"dotnet_analyzer_diagnostic.category-{category}."),
        ];

        foreach (string file in RepoFiles(".editorconfig").Concat(RepoFiles("*.globalconfig")))
        {
            string[] lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index].Trim();
                if (!watched.Any(prefix => line.StartsWith(prefix, StringComparison.Ordinal))
                    || line.EndsWith("= error", StringComparison.Ordinal))
                {
                    continue;
                }

                yield return $"{Path.GetRelativePath(RepoRoot(), file)}:{index + 1}: {line}";
            }
        }
    }

    /// <summary>Every MSBuild property that suppresses a RENDLIO diagnostic id.</summary>
    private static IEnumerable<string> ProjectFileSuppressions()
    {
        foreach (string file in BuildFiles())
        {
            IEnumerable<XElement> suppressions = XDocument.Load(file)
                .Descendants()
                .Where(element => SuppressingProperties.Contains(element.Name.LocalName, StringComparer.Ordinal))
                .Where(element => element.Value.Contains("RENDLIO", StringComparison.Ordinal));

            foreach (XElement suppression in suppressions)
            {
                yield return $"{Path.GetRelativePath(RepoRoot(), file)}: <{suppression.Name.LocalName}>{suppression.Value}</>";
            }
        }
    }

    /// <summary>
    /// Every MSBuild property that turns all analyzers off, which takes RENDLIO001 and RENDLIO005
    /// with it while naming neither.
    /// </summary>
    private static IEnumerable<string> AnalyzerKillSwitches()
    {
        foreach (string file in BuildFiles())
        {
            IEnumerable<XElement> switches = XDocument.Load(file)
                .Descendants()
                .Where(element => AnalyzerKillSwitchProperties.Contains(element.Name.LocalName, StringComparer.Ordinal))
                .Where(element => !string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));

            foreach (XElement killSwitch in switches)
            {
                yield return $"{Path.GetRelativePath(RepoRoot(), file)}: <{killSwitch.Name.LocalName}>{killSwitch.Value}</>";
            }
        }
    }

    /// <summary>
    /// Every MSBuild file in the repo that can carry a property. Deliberately all <c>*.props</c> and
    /// <c>*.targets</c>, not just the <c>Directory.Build.*</c> pair: a <c>NoWarn</c> or a
    /// <c>RunAnalyzers</c> in any imported props file disables the rules just as effectively.
    /// </summary>
    private static IEnumerable<string> BuildFiles() =>
        RepoFiles("*.csproj").Concat(RepoFiles("*.props")).Concat(RepoFiles("*.targets"));

    /// <summary>Tracked files matching <paramref name="pattern"/>; build output is not tracked.</summary>
    private static string[] RepoFiles(string pattern) =>
        [
            .. Directory.GetFiles(RepoRoot(), pattern, SearchOption.AllDirectories)
                .Where(path => !IsBuildOutput(Path.GetRelativePath(RepoRoot(), path))),
        ];

    private static bool IsBuildOutput(string relativePath) =>
        relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar])
            .Any(segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase));

    /// <summary>Every <c>DiagnosticDescriptor</c> the analyzer assembly can report.</summary>
    private static ImmutableArray<DiagnosticDescriptor> Descriptors()
    {
        Type[] analyzers =
        [
            .. typeof(BannedApiAnalyzer).Assembly
                .GetTypes()
                .Where(type => !type.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(type)),
        ];

        // Self-check: reflection finding nothing would make every assertion above vacuous.
        analyzers.ShouldNotBeEmpty();

        return
        [
            .. analyzers.SelectMany(type =>
            {
                // Roslyn only loads a type the attribute marks, so an analyzer without it is
                // dead code that still looks wired.
                type.GetCustomAttributes(typeof(DiagnosticAnalyzerAttribute), inherit: false)
                    .ShouldNotBeEmpty(type.Name);

                object instance = Activator.CreateInstance(type)
                    ?? throw new InvalidOperationException($"{type.Name} has no parameterless constructor.");

                return ((DiagnosticAnalyzer)instance).SupportedDiagnostics;
            }),
        ];
    }

    private static XElement AnalyzerProjectReference()
    {
        XElement[] references =
        [
            .. XDocument.Load(Path.Combine(SourceRoot(), "Directory.Build.props"))
                .Descendants()
                .Where(element => string.Equals(element.Name.LocalName, "ProjectReference", StringComparison.Ordinal))
                .Where(element => (AttributeOrNull(element, "Include") ?? string.Empty)
                    .EndsWith($"{AnalyzerProject}.csproj", StringComparison.Ordinal)),
        ];

        return references.ShouldHaveSingleItem();
    }

    /// <summary>The <c>Include</c> path, resolved the way MSBuild resolves it.</summary>
    private static string ResolvedIncludePath(XElement reference)
    {
        string include = AttributeOrNull(reference, "Include")
            ?? throw new InvalidOperationException("The analyzer ProjectReference has no Include attribute.");

        return Path.GetFullPath(include
            .Replace("$(MSBuildThisFileDirectory)", SourceRoot() + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            .Replace('\\', Path.DirectorySeparatorChar));
    }

    /// <summary>Every engine project file — the set <c>src/Directory.Build.props</c> governs.</summary>
    private static string[] EngineProjects()
    {
        string[] projects = Directory.GetFiles(SourceRoot(), "*.csproj", SearchOption.AllDirectories);

        // Self-check: an empty src/ tree would make No_engine_project_carries_its_own_copy pass for
        // the wrong reason.
        projects.Length.ShouldBeGreaterThan(1);

        return projects;
    }

    private static string SourceRoot() => Path.Combine(RepoRoot(), "src");

    /// <summary>
    /// The repo root, identified by <c>rendlio.sln</c>. Walks up from the test assembly rather than
    /// using a compile-time source path, which CI's deterministic-path rewriting breaks.
    /// </summary>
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
