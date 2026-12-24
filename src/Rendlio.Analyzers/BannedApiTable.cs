using Microsoft.CodeAnalysis;

namespace Rendlio.Analyzers;

/// <summary>
/// FS-12 §13's banned-API table, transcribed row for row. The <c>Reason</c> strings are the FS's own
/// Rationale column, so the diagnostic a developer reads is the sentence the spec wrote.
/// </summary>
/// <remarks>
/// The table is exhaustive by construction: FS-12 §13 says "Bans, exhaustively", so a ban that is
/// not a row here does not exist, and a row here that is not in §13 is a defect. Widening it needs
/// the FS changed first.
/// </remarks>
internal static class BannedApiTable
{
    private const string NoProcesses = "no process spawning anywhere in the engine";
    private const string NoDynamicCode = "no dynamic code";
    private const string NoTypeNameReflection = "no reflection over input-derived type names";
    private const string NoNetwork = "zero network I/O; zero phone-home";

    /// <summary>
    /// FS-12 §13's reason for the P/Invoke allowlist. Not a table row — the allowlist is a scope
    /// rule on the same diagnostic id.
    /// </summary>
    internal const string NativeInteropReason =
        "P/Invoke is permitted only in Rendlio.Text (Skia/HarfBuzz), Rendlio.Recalc (the FS-11 §5 shim ABI) "
        + "and Rendlio.Engine's NativeFile (two questions about an output's place)";

    /// <summary>Whole namespace trees: every type inside them is banned.</summary>
    private static readonly BannedNamespace[] Namespaces =
    [
        // §13 row 2 — "System.Reflection.Emit.*".
        new BannedNamespace("System.Reflection.Emit", NoDynamicCode),

        // §13 row 4 — "System.Net.* (Sockets, Http, WebRequest, Dns)". WebRequest and Dns live
        // directly in System.Net, so the row covers the root namespace as well as its children.
        new BannedNamespace("System.Net", NoNetwork),
    ];

    /// <summary>Single types: every reference to them is banned, members included.</summary>
    private static readonly BannedType[] Types =
    [
        // §13 row 1 — "System.Diagnostics.Process (all members, including Process.Start)".
        new BannedType("System.Diagnostics.Process", NoProcesses),
    ];

    /// <summary>Individual members of types that are otherwise legal.</summary>
    private static readonly BannedMember[] Members =
    [
        // §13 row 2 — "System.Reflection.Assembly.Load / LoadFrom / LoadFile". No parameter shape is
        // named, so every overload of each is banned.
        new BannedMember("System.Reflection.Assembly", "Load", stringFirstParameterOnly: false, NoDynamicCode),
        new BannedMember("System.Reflection.Assembly", "LoadFrom", stringFirstParameterOnly: false, NoDynamicCode),
        new BannedMember("System.Reflection.Assembly", "LoadFile", stringFirstParameterOnly: false, NoDynamicCode),

        // §13 row 2 — "System.Runtime.Loader.AssemblyLoadContext.LoadFromStream". The rest of
        // AssemblyLoadContext is not banned, so this is a member row rather than a type row.
        new BannedMember("System.Runtime.Loader.AssemblyLoadContext", "LoadFromStream", stringFirstParameterOnly: false, NoDynamicCode),

        // §13 row 3 — "System.Activator.CreateInstance(string, ...)" and "System.Type.GetType(string)".
        // The parameter shape is part of the row: reflection over a type *name* is the hazard, and
        // the overloads that take an already-resolved Type are not banned.
        new BannedMember("System.Activator", "CreateInstance", stringFirstParameterOnly: true, NoTypeNameReflection),
        new BannedMember("System.Type", "GetType", stringFirstParameterOnly: true, NoTypeNameReflection),
    ];

    /// <summary>
    /// Whether the type is banned outright, either as a §13 type row or because it lives in a banned
    /// namespace tree.
    /// </summary>
    /// <param name="type">The referenced type.</param>
    /// <param name="reason">The FS-12 §13 rationale for the matching row.</param>
    internal static bool IsBannedType(ITypeSymbol type, out string reason)
    {
        string? containing = type.ContainingNamespace?.ToDisplayString();
        foreach (BannedNamespace banned in Namespaces)
        {
            if (SymbolFacts.IsWithinNamespace(containing, banned.Name))
            {
                reason = banned.Reason;
                return true;
            }
        }

        string name = SymbolFacts.FullName(type);
        foreach (BannedType banned in Types)
        {
            if (string.Equals(name, banned.Name, StringComparison.Ordinal))
            {
                reason = banned.Reason;
                return true;
            }
        }

        reason = string.Empty;
        return false;
    }

    /// <summary>
    /// Whether the member is a §13 member row.
    /// </summary>
    /// <param name="symbol">The referenced member.</param>
    /// <param name="display">The banned member's fully-qualified name, for the diagnostic message.</param>
    /// <param name="reason">The FS-12 §13 rationale for the matching row.</param>
    internal static bool IsBannedMember(ISymbol symbol, out string display, out string reason)
    {
        string? containing = symbol.ContainingType is { } type ? SymbolFacts.FullName(type) : null;

        foreach (BannedMember banned in Members)
        {
            if (!string.Equals(symbol.Name, banned.Member, StringComparison.Ordinal)
                || !string.Equals(containing, banned.ContainingType, StringComparison.Ordinal)
                || (banned.StringFirstParameterOnly && !SymbolFacts.HasStringFirstParameter(symbol)))
            {
                continue;
            }

            display = banned.ContainingType + "." + banned.Member;
            reason = banned.Reason;
            return true;
        }

        display = string.Empty;
        reason = string.Empty;
        return false;
    }

    private readonly struct BannedNamespace
    {
        internal BannedNamespace(string name, string reason)
        {
            Name = name;
            Reason = reason;
        }

        internal string Name { get; }

        internal string Reason { get; }
    }

    private readonly struct BannedType
    {
        internal BannedType(string name, string reason)
        {
            Name = name;
            Reason = reason;
        }

        internal string Name { get; }

        internal string Reason { get; }
    }

    private readonly struct BannedMember
    {
        internal BannedMember(string containingType, string member, bool stringFirstParameterOnly, string reason)
        {
            ContainingType = containingType;
            Member = member;
            StringFirstParameterOnly = stringFirstParameterOnly;
            Reason = reason;
        }

        internal string ContainingType { get; }

        internal string Member { get; }

        internal bool StringFirstParameterOnly { get; }

        internal string Reason { get; }
    }
}
