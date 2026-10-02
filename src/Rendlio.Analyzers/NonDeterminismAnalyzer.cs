using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rendlio.Analyzers;

/// <summary>
/// RENDLIO002 — FS-00 §9. Fails the build on the three ambient APIs that row names:
/// <c>DateTime.Now</c>, <c>System.Random</c> (<c>Random.Shared</c> and <c>new Random()</c>
/// included) and <c>Guid.NewGuid</c>, anywhere the FS-12 §13 scope rule reaches.
/// </summary>
/// <remarks>
/// <para><strong>The list is closed, and shorter than "no clock".</strong> FS-00 §9's row is the
/// whole rule: three APIs, named. <c>DateTime.UtcNow</c>, <c>DateTimeOffset.Now</c>,
/// <c>Environment.TickCount</c> and the rest are NOT on it, and adding one is an FS-00 §9 amendment
/// or an OPEN-n row first — never a quiet extra entry here. A ban at severity error, repo-wide, on
/// a codebase that may not add suppressions is a one-way door.</para>
/// <para><strong><c>Stopwatch</c> and <c>TimeProvider</c> are required, not tolerated.</strong>
/// FS-12 §8.1 measures elapsed time with a monotonic counter from conversion start, and
/// <c>src/Rendlio.Ooxml/ResourceGovernor.cs</c> already does exactly that through
/// <c>TimeProvider.System</c>, <c>GetTimestamp</c> and <c>GetElapsedTime</c>. Neither type appears
/// below, and neither may: a rule that flagged them would turn <c>dotnet build</c> red on merged
/// FS-12 code that is forbidden to suppress it.
/// <c>NonDeterminismAnalyzerTests</c> pins both as legal.</para>
/// <para>Detection is semantic, not textual — a <c>Rendlio.Layout.Random</c> or a property called
/// <c>Now</c> on an engine type is legitimate, so every name is bound and the resolved symbol
/// compared. Reporting follows RENDLIO001's convention: a banned <em>type</em> carries the
/// diagnostic for its own members, so <c>Random.Shared.Next()</c> is one error on <c>Random</c>
/// rather than three.</para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NonDeterminismAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// FS-00 §9's "<c>Random</c>". A type row rather than a member row: the row names the type, and
    /// every way to reach a random number — <c>new Random()</c>, <c>Random.Shared</c>, a
    /// <c>Random</c> field — names it.
    /// </summary>
    private const string RandomType = "System.Random";

    /// <summary>
    /// FS-00 §9's "<c>DateTime.Now</c>" and "<c>Guid.NewGuid</c>". Member rows, because
    /// <c>DateTime</c> and <c>Guid</c> are themselves ordinary value types the engine uses freely:
    /// <c>DateTime</c> is how a workbook's serial dates are modelled (FS-02), and <c>Guid.Parse</c>
    /// reads ids that came out of the file.
    /// </summary>
    private static readonly AmbientMember[] BannedMembers =
    [
        new AmbientMember("System.DateTime", "Now"),
        new AmbientMember("System.Guid", "NewGuid"),
    ];

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(RendlioRules.NonDeterminism);

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.EnableConcurrentExecution();

        // As in RENDLIO001 and RENDLIO005: generated code is analysed, because a rule a generator
        // can drive through is not a rule. src/Rendlio.Report/Features.g.cs is committed generated
        // source and is in scope like any other file.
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

        context.RegisterSyntaxNodeAction(AnalyzeName, SyntaxKind.IdentifierName, SyntaxKind.GenericName);
    }

    private static void AnalyzeName(SyntaxNodeAnalysisContext context)
    {
        var node = (SimpleNameSyntax)context.Node;
        if (SymbolFacts.IsIgnoredNameReference(node))
        {
            return;
        }

        ISymbol? symbol = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol;

        // Namespaces are never reported: reaching System.Random means naming the type, and that
        // name is the diagnostic.
        if (symbol is null || symbol.Kind == SymbolKind.Namespace)
        {
            return;
        }

        if (symbol is ITypeSymbol type)
        {
            if (IsBannedType(type))
            {
                Report(context, node, SymbolFacts.FullName(type));
            }

            return;
        }

        // Locals, parameters and the engine's own members have no containing type to match a row
        // against, so nothing below can apply to them.
        if (symbol.ContainingType is not { } containing)
        {
            return;
        }

        // See the remarks: the type reference carries the diagnostic for its members, so
        // Random.Shared and Random.Next are not reported a second time.
        if (IsBannedType(containing))
        {
            return;
        }

        string containingName = SymbolFacts.FullName(containing);
        foreach (AmbientMember banned in BannedMembers)
        {
            if (string.Equals(symbol.Name, banned.Member, StringComparison.Ordinal)
                && string.Equals(containingName, banned.ContainingType, StringComparison.Ordinal))
            {
                Report(context, node, banned.ContainingType + "." + banned.Member);
                return;
            }
        }
    }

    private static bool IsBannedType(ITypeSymbol type) =>
        string.Equals(SymbolFacts.FullName(type), RandomType, StringComparison.Ordinal);

    private static void Report(SyntaxNodeAnalysisContext context, SyntaxNode node, string api) =>
        context.ReportDiagnostic(Diagnostic.Create(
            RendlioRules.NonDeterminism,
            node.GetLocation(),
            "'" + api + "'"));

    private readonly struct AmbientMember
    {
        internal AmbientMember(string containingType, string member)
        {
            ContainingType = containingType;
            Member = member;
        }

        internal string ContainingType { get; }

        internal string Member { get; }
    }
}
