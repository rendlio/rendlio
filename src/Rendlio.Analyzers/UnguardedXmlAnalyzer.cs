using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rendlio.Analyzers;

/// <summary>
/// RENDLIO005 — FS-12 §4 and §13. Fails the build on any XML reader or document creation outside
/// <c>Rendlio.Ooxml.GuardedXml</c>, which is the single place the hardened
/// <c>XmlReaderSettings</c> of FS-01 §1.4 are applied.
/// </summary>
/// <remarks>
/// <para>FS-12 §13 names <c>XmlReader.Create</c> and "<c>XDocument</c> loading"; FS-00 §9 words the
/// same invariant as "no unguarded <c>XmlReader</c>/<c>XDocument</c> creation". The list below is
/// that family of entry points in full — <c>XElement.Load</c>/<c>Parse</c> and
/// <c>XmlDocument.Load</c>/<c>LoadXml</c> included. They reach the same unhardened parser as
/// <c>XDocument.Load</c> with the same DTD and entity exposure (T4, T5), so leaving any of them out
/// would leave the rule bypassable by one identifier and enforce nothing.</para>
/// <para>Construction of an <c>XmlReader</c> <em>subclass</em> is not on the list: FS-12 §4's design
/// is a decorator over the guarded reader (<c>GuardedXmlReader</c>), so banning derived-reader
/// construction would ban the factory's own implementation.</para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnguardedXmlAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The one type FS-12 §4 allows to create a reader.</summary>
    private const string GuardedXml = "Rendlio.Ooxml.GuardedXml";

    private static readonly XmlEntryPoint[] EntryPoints =
    [
        // FS-12 §4/§13: the factory this rule exists to protect.
        new XmlEntryPoint("System.Xml.XmlReader", "Create"),

        // FS-00 §9 "XDocument creation" / FS-12 §13 "XDocument loading".
        new XmlEntryPoint("System.Xml.Linq.XDocument", "Load"),
        new XmlEntryPoint("System.Xml.Linq.XDocument", "Parse"),
        new XmlEntryPoint("System.Xml.Linq.XElement", "Load"),
        new XmlEntryPoint("System.Xml.Linq.XElement", "Parse"),

        // The DOM route to the same parser.
        new XmlEntryPoint("System.Xml.XmlDocument", "Load"),
        new XmlEntryPoint("System.Xml.XmlDocument", "LoadXml"),
    ];

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(RendlioRules.UnguardedXml);

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.EnableConcurrentExecution();

        // As in RENDLIO001: generated code is analysed, because a guard a generator can bypass is
        // not a guard.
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
        if (symbol is null || !IsEntryPoint(symbol, out string api) || IsInsideGuardedXml(context.ContainingSymbol))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            RendlioRules.UnguardedXml,
            node.GetLocation(),
            "'" + api + "'"));
    }

    private static bool IsEntryPoint(ISymbol symbol, out string api)
    {
        string? containing = symbol.ContainingType is { } type ? SymbolFacts.FullName(type) : null;

        foreach (XmlEntryPoint entryPoint in EntryPoints)
        {
            if (string.Equals(symbol.Name, entryPoint.Member, StringComparison.Ordinal)
                && string.Equals(containing, entryPoint.ContainingType, StringComparison.Ordinal))
            {
                api = entryPoint.ContainingType + "." + entryPoint.Member;
                return true;
            }
        }

        api = string.Empty;
        return false;
    }

    /// <summary>
    /// Whether the reference sits inside <c>Rendlio.Ooxml.GuardedXml</c> — matched on the fully
    /// qualified name, so a <c>GuardedXml</c> declared in some other namespace is not a way out.
    /// </summary>
    private static bool IsInsideGuardedXml(ISymbol? containingSymbol)
    {
        INamedTypeSymbol? type = containingSymbol as INamedTypeSymbol ?? containingSymbol?.ContainingType;

        for (; type is not null; type = type.ContainingType)
        {
            if (string.Equals(SymbolFacts.FullName(type), GuardedXml, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private readonly struct XmlEntryPoint
    {
        internal XmlEntryPoint(string containingType, string member)
        {
            ContainingType = containingType;
            Member = member;
        }

        internal string ContainingType { get; }

        internal string Member { get; }
    }
}
