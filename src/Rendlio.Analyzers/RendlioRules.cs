using Microsoft.CodeAnalysis;

namespace Rendlio.Analyzers;

/// <summary>
/// The diagnostic descriptors of FS-00 §9, in one place so the ids, titles and severities can be
/// read against the table that defines them.
/// </summary>
/// <remarks>
/// Only the rules that are live ship here. RENDLIO004 (public-API baseline) is M4 and is
/// deliberately absent — declaring a descriptor for a rule no analyzer enforces would report it as
/// available to every consumer of this package.
/// </remarks>
internal static class RendlioRules
{
    /// <summary>
    /// RENDLIO001 and RENDLIO005: both are security invariants, so they share one category.
    /// </summary>
    internal const string SecurityCategory = "Rendlio.Security";

    /// <summary>
    /// RENDLIO002. Its own category rather than <see cref="SecurityCategory"/>: determinism is a
    /// product feature (FS-00 §3 R4), not a hardening measure, and a category is the axis a
    /// consumer configures in bulk — the two must not be switchable as one.
    /// </summary>
    internal const string DeterminismCategory = "Rendlio.Determinism";

    /// <summary>
    /// RENDLIO003. Fixed by <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §4, which names this category
    /// alongside the severity and the message.
    /// </summary>
    internal const string CorrectnessCategory = "Rendlio.Correctness";

    internal const string BannedApiId = "RENDLIO001";
    internal const string NonDeterminismId = "RENDLIO002";
    internal const string FeatureIdId = "RENDLIO003";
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
        SecurityCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FS-12 §13 bans process spawning, dynamic code loading, reflection over type "
            + "names and network I/O anywhere under src/Rendlio.*, and permits DllImport or "
            + "LibraryImport declarations only in Rendlio.Text, in Rendlio.Recalc and in "
            + "Rendlio.Engine's NativeFile.");

    /// <summary>
    /// FS-00 §9's three ambient APIs. Argument 0 names the one that was reached. The message does
    /// not prescribe the replacement, because §9 offers two ("inject <c>IClock</c>/derive from
    /// input hash") and which one fits is the caller's decision.
    /// </summary>
    internal static readonly DiagnosticDescriptor NonDeterminism = new(
        NonDeterminismId,
        title: "Non-deterministic API in Rendlio engine code",
        messageFormat: "{0} makes engine output vary between runs and is banned in Rendlio engine "
            + "code — inject the value or derive it from the input hash (FS-00 §9)",
        DeterminismCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FS-00 §9's RENDLIO002 row names three ambient APIs — DateTime.Now, "
            + "System.Random (Random.Shared included) and Guid.NewGuid. Determinism is a product "
            + "feature (FS-00 §3 R4): the same input must render to the same bytes on every run, "
            + "on every machine.");

    /// <summary>
    /// FS-00 §9's registry rule, as <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §4 spells it out. The
    /// message is that section's verbatim, and takes no argument: there is one remedy whatever the
    /// offending expression was.
    /// </summary>
    internal static readonly DiagnosticDescriptor FeatureId = new(
        FeatureIdId,
        title: "Feature id is not a generated Features constant",
        messageFormat: "feature id must be a generated Features.* constant — register new ids in "
            + "spec/features.yaml and run tools/gen-features",
        CorrectnessCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FS-00 §7 makes spec/features.yaml the single source of truth for feature "
            + "ids, and FS-00 §9 requires report ids to reach ReportBuilder as generated "
            + "Features.* constants so that deleting or renaming a registry entry breaks its use "
            + "sites at the next build rather than at run time.");

    /// <summary>
    /// FS-12 §4's single XML entry point. Argument 0 names the creation API that was reached
    /// outside <c>GuardedXml</c>.
    /// </summary>
    internal static readonly DiagnosticDescriptor UnguardedXml = new(
        UnguardedXmlId,
        title: "Unguarded XML reader creation",
        messageFormat: "{0} is legal only inside Rendlio.Ooxml.GuardedXml — every XML part is read "
            + "through the hardened factory (FS-12 §4, §13)",
        SecurityCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FS-12 §4 routes every XML part through GuardedXml.CreateReader so that no "
            + "parser can forget the hardened XmlReaderSettings; RENDLIO005 makes that factory the "
            + "only legal creation site.");
}
