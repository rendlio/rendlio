using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Rendlio.Analyzers.Tests;

/// <summary>
/// RENDLIO003 against FS-00 §9 and <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §4: an argument bound to
/// a <c>[FeatureId]</c> parameter is a generated <c>Features.*</c> constant or another
/// <c>[FeatureId]</c> parameter, and nothing else. Every rejected shape that section names —
/// literal, interpolation, concatenation, <c>nameof</c>, local — has a case here, and so does each
/// of the two it allows.
/// </summary>
/// <remarks>
/// Each case compiles two files: <see cref="ReportContractSource"/>, standing in for the parts of
/// <c>src/Rendlio.Report</c> the rule reads, and the engine module under test.
/// </remarks>
public sealed class FeatureIdAnalyzerTests
{
    private const string Rule = "RENDLIO003";

    /// <summary>An in-scope engine assembly (FS-12 §13): not a test project, not the harness.</summary>
    private const string Engine = "Rendlio.Ooxml";

    /// <summary>A substring of the §4 message, which names the registry and the generator.</summary>
    private const string Remedy = "register new ids in spec/features.yaml and run tools/gen-features";

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string engineSource, string assemblyName = Engine) =>
        AnalyzerHarness.RunAsync(new FeatureIdAnalyzer(), assemblyName, ReportContractSource.Text, engineSource);

    // ---- §4's two legal shapes ----

    [Fact]
    public async Task A_generated_constant_is_the_legal_form()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(Features.F_SEC_ZipGuard, FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Forwarding_a_FeatureId_parameter_is_legal()
    {
        // §4's shape (b). A helper that takes a feature id must be able to pass it on — and it is
        // not a hole: the helper's own call site was checked by this same rule.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Degrade(ReportBuilder report, [FeatureId] string featureId) =>
                    report.Add(featureId, FeatureStatus.Unsupported);

                internal static void Record(ReportBuilder report) =>
                    Degrade(report, Features.F_STY_Fonts);
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Forwarding_a_FeatureId_parameter_captured_by_a_lambda_is_legal()
    {
        // The value still came from a checked parameter; a closure does not launder it into
        // something else.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System;
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static Action Deferred(ReportBuilder report, [FeatureId] string featureId) =>
                    () => report.Add(featureId, FeatureStatus.Unsupported);
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_using_static_of_the_registry_is_legal()
    {
        // The rule reads the field symbol, not the syntax that reached it, so importing the
        // registry's members is the same constant reference spelled shorter.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;
            using static Rendlio.Report.Features;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(F_SEC_ZipGuard, FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_literal_for_a_parameter_without_the_attribute_is_not_this_rules_business()
    {
        // The anchor is the attribute. Warning codes are strings too, and FS-09 §6 keeps them at
        // the call site on purpose — flagging them would make the rule unusable.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) => report.Warn("W1201", "detail");
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    // ---- §4's rejected shapes ----

    [Fact]
    public async Task A_string_literal_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add("F-SEC-zip-guard", FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task An_interpolated_string_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report, string area) =>
                    report.Add($"F-{area}-zip-guard", FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_concatenation_is_an_error()
    {
        // Even one built entirely from generated constants: the result is a new string, and
        // deleting either constant from the registry would leave this compiling.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(Features.F_SEC_ZipGuard + "-x", FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_conditional_between_two_generated_constants_is_an_error()
    {
        // Same reasoning as the concatenation above, and the same remedy: branch the *call*, not
        // the id. A conditional expression is not a constant reference, so deleting either registry
        // entry would leave this compiling — and hoisting it into a local is rejected too.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report, bool flag) =>
                    report.Add(flag ? Features.F_SEC_ZipGuard : Features.F_STY_Fonts, FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_nameof_is_an_error()
    {
        // nameof(Features.F_SEC_ZipGuard) is "F_SEC_ZipGuard", not "F-SEC-zip-guard" — it looks
        // registry-derived and is not even the right string.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(nameof(Features.F_SEC_ZipGuard), FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_local_holding_the_constant_is_an_error()
    {
        // §4 rejects locals by name. The value is right today, but the compile-time link FS-00 §7
        // asks for is broken the moment anything can reassign it.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report)
                {
                    string featureId = Features.F_SEC_ZipGuard;
                    report.Add(featureId, FeatureStatus.Rendered);
                }
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_method_result_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                private static string Resolve(string element) => "F-SEC-" + element;

                internal static void Record(ReportBuilder report) =>
                    report.Add(Resolve("zip-guard"), FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task An_engine_constant_of_its_own_is_an_error()
    {
        // A const is not enough: it has to be a const of the generated registry, or a module could
        // keep its own private copy of an id that the yaml no longer contains.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                private const string ZipGuard = "F-SEC-zip-guard";

                internal static void Record(ReportBuilder report) =>
                    report.Add(ZipGuard, FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_Features_class_in_another_namespace_is_not_the_registry()
    {
        // The registry is one fully-qualified type, not a class name anyone can reuse.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Layout;

            internal static class Features
            {
                internal const string F_SEC_ZipGuard = "F-SEC-zip-guard";
            }

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(Features.F_SEC_ZipGuard, FeatureStatus.Rendered);
            }
            """, "Rendlio.Layout");

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_non_const_member_of_the_registry_is_an_error()
    {
        // Features.Newest resolves at run time, so renaming the yaml entry behind it would not
        // break this call — which is the whole property FS-00 §7 buys with constants.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(Features.Newest, FeatureStatus.Rendered);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task An_unannotated_parameter_is_not_a_forwarding_source()
    {
        // §4's shape (b) is a parameter that itself carries [FeatureId]. A plain string parameter
        // was never checked anywhere, so forwarding it is how an unregistered id would get in.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Degrade(ReportBuilder report, string featureId) =>
                    report.Add(featureId, FeatureStatus.Unsupported);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_marker_attribute_of_the_same_name_elsewhere_does_not_annotate_anything()
    {
        // Matched fully qualified, like the registry: a Rendlio.Layout.FeatureIdAttribute is not
        // the marker, so a parameter carrying it is not a forwarding source either.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Layout;

            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            internal sealed class FeatureIdAttribute : System.Attribute;

            internal static class Sheet
            {
                internal static void Degrade(ReportBuilder report, [FeatureId] string featureId) =>
                    report.Add(featureId, FeatureStatus.Unsupported);
            }
            """, "Rendlio.Layout");

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_named_argument_is_checked_like_a_positional_one()
    {
        // The rule reads the bound parameter, not the argument's position, so reordering is not a
        // way past it.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add(status: FeatureStatus.Rendered, featureId: "F-SEC-zip-guard");
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_constructor_parameter_carrying_the_marker_is_checked()
    {
        // [FeatureId] is an AttributeTargets.Parameter attribute, so it is not confined to method
        // calls. One argument action covers every call form; a rule keyed on ReportBuilder.Add
        // would miss this entirely.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal sealed class Degradation
            {
                internal Degradation([FeatureId] string featureId) => FeatureId = featureId;

                internal string FeatureId { get; }
            }

            internal static class Sheet
            {
                internal static Degradation Record() => new("F-SEC-zip-guard");
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task An_indexer_parameter_carrying_the_marker_is_checked()
    {
        // The remarks claim one argument action covers every call form. An indexer is the form that
        // proves it: there is no method name here to key a rule on at all.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal sealed class Bag
            {
                internal string this[[FeatureId] string featureId] => featureId;
            }

            internal static class Sheet
            {
                internal static string Read(Bag bag) => bag["F-SEC-zip-guard"];
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task A_primary_constructor_parameter_carrying_the_marker_is_checked()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal sealed class Degradation([FeatureId] string featureId)
            {
                internal string Id { get; } = featureId;
            }

            internal static class Sheet
            {
                internal static Degradation Record() => new("F-SEC-zip-guard");
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task An_attribute_argument_bound_to_the_marker_is_checked()
    {
        // Attribute arguments are a separate operation tree and an easy one for a rule to miss.
        // A [Covers("F-…")] on a stage class is the shape someone reaches for when they want the
        // id next to the code rather than in the call.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System;
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            [AttributeUsage(AttributeTargets.Class)]
            internal sealed class CoversAttribute : Attribute
            {
                internal CoversAttribute([FeatureId] string featureId) => FeatureId = featureId;

                internal string FeatureId { get; }
            }

            [Covers("F-SEC-zip-guard")]
            internal static class Sheet
            {
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Fact]
    public async Task An_omitted_optional_arguments_default_is_not_checked()
    {
        // A boundary of the ArgumentKind.Explicit choice the analyzer's remarks state, pinned here
        // so that closing it is a visible test edit rather than a surprise. The literal below lives
        // in the *declaration*, which the rule never reads, so every call that omits the argument
        // uses it silently — with ReportBuilder.Add's Features.IsRegistered guard as the only
        // remaining backstop. No [FeatureId] parameter in the repo is optional today; filed as a
        // follow-up rather than fixed here, because what the rule should check is the default in
        // the declaration and that is a rule extension, not a test change.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Degrade(ReportBuilder report, [FeatureId] string featureId = "F-BOGUS") =>
                    report.Add(featureId, FeatureStatus.Unsupported);

                internal static void Record(ReportBuilder report) => Degrade(report);
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_method_group_conversion_drops_the_marker_and_is_not_checked()
    {
        // The second boundary of an attribute-anchored rule, pinned next to the optional-parameter
        // one above rather than left to be discovered. A delegate type carries no parameter
        // attributes, so once ReportBuilder.Add is converted to an Action the invocation binds to
        // the delegate's own unannotated parameter and there is nothing for the rule to key on.
        // Roslyn offers no way around that — the marker genuinely is not there any more — so the
        // backstop is ReportBuilder.Add's Features.IsRegistered guard, which still runs on the
        // invocation (docs/FEATURE-REGISTRY-TOOLING.md §5). Strengthening this would take a
        // dataflow rule over conversions, which is a rule extension and not a test change.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System;
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report)
                {
                    Action<string, FeatureStatus> add = report.Add;
                    add("F-SEC-zip-guard", FeatureStatus.Rendered);
                }
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_offending_argument_in_one_file_is_reported()
    {
        // The rule does not stop at the first, and the legal call in the middle stays clean.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static void Record(ReportBuilder report)
                {
                    report.Add("F-SEC-zip-guard", FeatureStatus.Rendered);
                    report.Add(Features.F_STY_Fonts, FeatureStatus.Rendered);
                    report.Add(nameof(Features), FeatureStatus.Unsupported);
                }
            }
            """);

        diagnostics.Length.ShouldBe(2);
        foreach (Diagnostic diagnostic in diagnostics)
        {
            diagnostic.Id.ShouldBe(Rule);
            diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
        }
    }

    [Theory]
    [InlineData("Rendlio")]
    [InlineData("Rendlio.Fuzz")]
    public async Task The_facade_and_the_fuzz_project_are_in_scope(string assemblyName)
    {
        // FS-12 §13 grants two exemptions by name — ".Tests" and Rendlio.Harness — and these are
        // neither. "Rendlio" carries no dot-suffix, so it is the case a prefix-only scope check
        // would drop.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Whatever;

            internal static class Sut
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add("F-SEC-zip-guard", FeatureStatus.Rendered);
            }
            """, assemblyName);

        diagnostics.ShouldBeSingleError(Rule, Remedy);
    }

    [Theory]
    [InlineData("Rendlio.Ooxml.Tests")]
    [InlineData("Rendlio.Harness")]
    [InlineData("gen-features")]
    public async Task Out_of_scope_assemblies_are_exempt(string assemblyName)
    {
        // FS-12 §13's scope rule. A report test asserts on ids as data — "the builder rejects
        // 'F-NOPE'" is a case it has to be able to write.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Rendlio.Report;

            namespace Whatever;

            internal static class Sut
            {
                internal static void Record(ReportBuilder report) =>
                    report.Add("F-SEC-zip-guard", FeatureStatus.Rendered);
            }
            """, assemblyName);

        diagnostics.ShouldBeEmpty();
    }
}
