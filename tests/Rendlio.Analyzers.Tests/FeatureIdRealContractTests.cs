using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Rendlio.Analyzers.Tests;

/// <summary>
/// RENDLIO003 against the real <c>src/Rendlio.Report</c> source rather than
/// <see cref="ReportContractSource"/>.
/// </summary>
/// <remarks>
/// <para>Every other RENDLIO003 case compiles the stand-in, which is the right way to test the rule
/// and blind to the one way the rule can die quietly. <see cref="FeatureIdAnalyzer"/> matches
/// <c>Rendlio.Report.FeatureIdAttribute</c> and <c>Rendlio.Report.Features</c> by fully-qualified
/// name — an analyzer cannot reference the assembly it is loaded to analyse — so renaming either
/// type, moving it to another namespace, changing the namespace <c>tools/gen-features</c> emits,
/// dropping <c>const</c> from the generated fields, or deleting <c>[FeatureId]</c> from
/// <c>ReportBuilder.Add</c> turns the rule into a no-op. Nothing else would notice: the build stays
/// green, and every stand-in case keeps passing because the stand-in still spells the old names.
/// That is the silent failure <see cref="AnalyzerWiringTests"/> guards one level out, at the wiring;
/// these two cases guard it at the anchor.</para>
/// <para>The positive proves the anchor still binds — a literal at a real <c>ReportBuilder.Add</c>
/// call site is an error. The negative proves a real generated constant is still accepted, which is
/// what keeps the positive from passing merely because the rule flags everything.</para>
/// </remarks>
public sealed class FeatureIdRealContractTests
{
    private const string Rule = "RENDLIO003";

    /// <summary>An in-scope engine assembly (FS-12 §13): not a test project, not the harness.</summary>
    private const string Engine = "Rendlio.Ooxml";

    /// <summary>A substring of the message, which names the registry and the generator.</summary>
    private const string Remedy = "register new ids in spec/features.yaml and run tools/gen-features";

    /// <summary>
    /// An id that is in <c>spec/features.yaml</c> today, and the constant generated for it. Both
    /// cases use the pair, so a renamed registry entry fails the negative case rather than leaving
    /// the positive one to pass for the wrong reason.
    /// </summary>
    private const string RegisteredId = "F-SEC-zip-guard";

    /// <inheritdoc cref="RegisteredId"/>
    private const string RegisteredConstant = "Features.F_SEC_ZipGuard";

    /// <summary>
    /// The implicit global usings the SDK adds to a library, which the real files rely on:
    /// <c>ImplicitUsings</c> is <c>enable</c> repo-wide (<c>Directory.Build.props</c>), so
    /// <c>FeatureIdAttribute.cs</c> names <c>Attribute</c> with no <c>using System;</c> of its own.
    /// The generated <c>obj/**/*.GlobalUsings.g.cs</c> is not read instead: two TFMs write two
    /// copies of the assembly-info file beside it, so a source set assembled out of build output
    /// would compile or not depending on what was built last. <c>System.Net.Http</c> is left out of
    /// the set deliberately — FS-12 §13 bans it in engine code and nothing here uses it.
    /// </summary>
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    /// <summary>
    /// What the SDK's regex source generator emits for <c>WarningMessageTable.CodePattern()</c>.
    /// These compilations run no generators, and a <c>[GeneratedRegex]</c> partial with no
    /// implementing part is a compile error (CS8795) — which the harness reports as "the test
    /// snippet does not compile" rather than as a verdict.
    /// </summary>
    /// <remarks>
    /// The pattern is never asserted on: RENDLIO003 reads feature-id arguments, and this member
    /// exists only so the module compiles. If <c>Rendlio.Report</c> ever takes a second generator,
    /// this test fails loudly with the missing member named — add its output here in that change.
    /// </remarks>
    private const string GeneratedRegexOutput = """
        using System.Text.RegularExpressions;

        namespace Rendlio.Report;

        public sealed partial class WarningMessageTable
        {
            public static partial Regex CodePattern() => new("^W[0-9]{4}$", RegexOptions.CultureInvariant);
        }
        """;

    /// <summary>The real files RENDLIO003's two hard-coded names are declared in.</summary>
    private static readonly string[] RequiredFiles =
        ["FeatureIdAttribute.cs", "Features.g.cs", "ReportBuilder.cs"];

    [Fact]
    public async Task A_literal_at_a_real_ReportBuilder_Add_call_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($$"""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(
                        "{{RegisteredId}}",
                        FeatureStatus.Rendered,
                        ReportLocation.ForSheet("Sheet1"));
            }
            """);

        // A registered id, so ReportBuilder.Add's own Features.IsRegistered guard would accept it at
        // run time. The rule is what makes the literal a build error rather than a call that happens
        // to work — the compile-time link FS-00 §7 asks for.
        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_real_generated_constant_at_a_real_call_site_is_legal()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($$"""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(
                        {{RegisteredConstant}},
                        FeatureStatus.Rendered,
                        ReportLocation.ForSheet("Sheet1"));
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string engineSource) =>
        AnalyzerHarness.RunAsync(new FeatureIdAnalyzer(), Engine, [.. Sources(), engineSource]);

    /// <summary>
    /// Every tracked <c>.cs</c> file of <c>src/Rendlio.Report</c>, behind the two synthetic sources
    /// the SDK would otherwise contribute. <c>Rendlio.Report.csproj</c> carries no
    /// <c>PackageReference</c> and no <c>ProjectReference</c>, so the module compiles against the
    /// framework reference set alone — which is what makes running the rule over the real contract
    /// possible at all.
    /// </summary>
    private static string[] Sources()
    {
        string module = Path.Combine(RepoPaths.SourceRoot, "Rendlio.Report");
        string[] files =
        [
            .. Directory.GetFiles(module, "*.cs", SearchOption.AllDirectories)
                .Where(static path => !IsBuildOutput(path))
                .OrderBy(static path => path, StringComparer.Ordinal),
        ];

        // Self-check: the three files the anchor lives in. A source set that silently lost one of
        // them would make the negative case pass, and the positive case fail, for the wrong reason.
        string[] names = [.. files.Select(static path => Path.GetFileName(path))];
        foreach (string required in RequiredFiles)
        {
            names.ShouldContain(required);
        }

        return [ImplicitUsings, GeneratedRegexOutput, .. files.Select(File.ReadAllText)];
    }

    private static bool IsBuildOutput(string path) =>
        Path.GetRelativePath(RepoPaths.Root, path)
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar])
            .Any(static segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase));
}
