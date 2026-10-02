using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Rendlio.Analyzers;

/// <summary>
/// RENDLIO003 — FS-00 §9 and §7. Fails the build when an argument bound to a
/// <c>[Rendlio.Report.FeatureId]</c> parameter is anything other than a generated
/// <c>Features.*</c> constant or another <c>[FeatureId]</c> parameter forwarding one on.
/// </summary>
/// <remarks>
/// <para>The two legal shapes are <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §4's, verbatim: (a) a
/// direct reference to a <c>const</c> field of <c>Rendlio.Report.Features</c>, or (b) a reference
/// to a parameter that itself carries <c>[FeatureId]</c> — which was checked at its own call site.
/// Literals, interpolation, concatenation, <c>nameof</c>, locals and method results are all
/// rejected. That is stricter than "no string literals" on purpose: FS-00 §7 wants a deleted or
/// renamed registry entry to break its use sites at the next build, and only a constant reference
/// does that. <c>ReportBuilder.Add</c>'s <c>Features.IsRegistered</c> guard is the runtime half,
/// for the paths this rule cannot see (§5 of the same document).</para>
/// <para>The anchor is the attribute, never a method name. <c>ReportBuilder.Add</c> carries
/// <c>[FeatureId]</c> today and it is the only site that does, but the rule follows the attribute
/// wherever it is applied — the FS calls for it on "any helper that forwards a feature id", and a
/// rule keyed on one method name would be bypassed by the first such helper.</para>
/// <para>Dispatch is one <see cref="OperationKind.Argument"/> action rather than one per call form.
/// <see cref="IArgumentOperation"/> exposes the bound parameter directly, so a constructor, an
/// indexer, a delegate invocation and an ordinary call are all covered by the same code —
/// <c>[FeatureId]</c> is an <c>AttributeTargets.Parameter</c> attribute and may appear on any of
/// them.</para>
/// <para>The analyzer matches the attribute and the constants' container by fully-qualified name.
/// It cannot reference <c>Rendlio.Report</c>: an analyzer is loaded by the compiler that is
/// building that assembly.</para>
/// <para><strong>Boundary, stated rather than left to be discovered.</strong> Only arguments the
/// developer wrote are checked — <see cref="ArgumentKind.Explicit"/>. A <c>[FeatureId] params
/// string[]</c> parameter would therefore go unchecked, because a params expansion's elements are
/// not arguments of their own. That shape does not exist: §4's contract is one <c>string</c>
/// argument per <c>[FeatureId]</c> parameter, and defining what the rule should do with a list of
/// ids is a spec decision, not one to make here. Whoever adds such a parameter has to extend this
/// rule in the same change.</para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FeatureIdAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The hand-written marker of <c>src/Rendlio.Report/FeatureIdAttribute.cs</c>.</summary>
    private const string MarkerAttribute = "Rendlio.Report.FeatureIdAttribute";

    /// <summary>
    /// The generated registry, <c>src/Rendlio.Report/Features.g.cs</c>. Matched fully qualified, so
    /// a <c>Features</c> class declared anywhere else is not a source of feature ids.
    /// </summary>
    private const string GeneratedFeatures = "Rendlio.Report.Features";

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(RendlioRules.FeatureId);

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.EnableConcurrentExecution();

        // As in the other rules: generated code is analysed. Features.g.cs is itself generated and
        // committed, and a generator that emitted a literal feature id would be exactly the drift
        // FS-00 §7 exists to prevent.
        context.ConfigureGeneratedCodeAnalysis(
            GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);

        context.RegisterCompilationStartAction(OnCompilationStart);
    }

    private static void OnCompilationStart(CompilationStartAnalysisContext context)
    {
        if (!RendlioScope.IsEnforced(context.Compilation.AssemblyName))
        {
            return;
        }

        context.RegisterOperationAction(AnalyzeArgument, OperationKind.Argument);
    }

    private static void AnalyzeArgument(OperationAnalysisContext context)
    {
        var argument = (IArgumentOperation)context.Operation;

        // Explicit arguments only. An omitted optional parameter and a params expansion have no
        // expression of their own in source, so the value operation's syntax is the whole call and
        // the squiggle would land on code the developer did not write.
        if (argument.ArgumentKind != ArgumentKind.Explicit
            || argument.Parameter is not { } parameter
            || !CarriesFeatureId(parameter)
            || IsGeneratedConstantOrForwardedParameter(argument.Value))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            RendlioRules.FeatureId,
            argument.Value.Syntax.GetLocation()));
    }

    /// <summary>The two shapes §4 allows, and nothing else.</summary>
    private static bool IsGeneratedConstantOrForwardedParameter(IOperation value) => value switch
    {
        IFieldReferenceOperation field =>
            field.Field.IsConst && IsGeneratedFeatures(field.Field.ContainingType),

        // (b) forwarding. The parameter was itself checked where its own caller supplied it, so
        // trusting it here is not a hole — it is what lets a helper take a feature id at all.
        IParameterReferenceOperation reference => CarriesFeatureId(reference.Parameter),

        _ => false,
    };

    private static bool IsGeneratedFeatures(INamedTypeSymbol? type) =>
        type is not null
        && string.Equals(SymbolFacts.FullName(type), GeneratedFeatures, StringComparison.Ordinal);

    private static bool CarriesFeatureId(IParameterSymbol parameter)
    {
        foreach (AttributeData attribute in parameter.GetAttributes())
        {
            if (attribute.AttributeClass is { } attributeClass
                && string.Equals(SymbolFacts.FullName(attributeClass), MarkerAttribute, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
