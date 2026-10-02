using Microsoft.CodeAnalysis;

namespace Rendlio.Analyzers;

/// <summary>
/// The diagnostic descriptors of FS-00 §9, in one place so the ids, titles and severities can be
/// read against the table that defines them.
/// </summary>
/// <remarks>
/// Only the rules that are live ship here. RENDLIO002 (no clock/randomness) and RENDLIO003
/// (feature ids only via the generated constants) are separate work items; RENDLIO004 (public-API
/// baseline) is M4 and is deliberately absent — declaring a descriptor for a rule no analyzer
/// enforces would report it as available to every consumer of this package.
/// </remarks>
internal static class RendlioRules
{
    /// <summary>Both live rules are security invariants, so they share one category.</summary>
    internal const string Category = "Rendlio.Security";

    internal const string BannedApiId = "RENDLIO001";
    internal const string UnguardedXmlId = "RENDLIO005";

    /// <summary>
    /// FS-12 §13's banned-API table and its DllImport/LibraryImport allowlist. Argument 0 names the
    /// API (or the declaration), argument 1 gives the reason it is banned — the message has to say
    /// why, because the remedy differs per row: drop the call, or move the P/Invoke to
    /// <c>Rendlio.Text</c>/<c>Rendlio.Recalc</c>.
    /// </summary>
    internal static readonly DiagnosticDescriptor BannedApi = new(
        BannedApiId,
        title: "Banned API in Rendlio engine code",
        messageFormat: "{0} is banned in Rendlio engine code — {1} (FS-12 §13)",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FS-12 §13 bans process spawning, dynamic code loading, reflection over type "
            + "names and network I/O anywhere under src/Rendlio.*, and permits DllImport or "
            + "LibraryImport declarations only in Rendlio.Text and Rendlio.Recalc.");

    /// <summary>
    /// FS-12 §4's single XML entry point. Argument 0 names the creation API that was reached
    /// outside <c>GuardedXml</c>.
    /// </summary>
    internal static readonly DiagnosticDescriptor UnguardedXml = new(
        UnguardedXmlId,
        title: "Unguarded XML reader creation",
        messageFormat: "{0} is legal only inside Rendlio.Ooxml.GuardedXml — every XML part is read "
            + "through the hardened factory (FS-12 §4, §13)",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FS-12 §4 routes every XML part through GuardedXml.CreateReader so that no "
            + "parser can forget the hardened XmlReaderSettings; RENDLIO005 makes that factory the "
            + "only legal creation site.");
}
