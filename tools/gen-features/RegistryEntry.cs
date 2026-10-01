namespace Rendlio.Tools.GenFeatures;

/// <summary>One `features:` entry of spec/features.yaml, with the yaml line it came from.</summary>
internal sealed record RegistryEntry(
    string Id,
    string Area,
    string Title,
    string Milestone,
    string Fs,
    IReadOnlyList<string> Fixtures,
    string Scope,
    int Line)
{
    internal const string EngineScope = "engine";
    internal const string ServiceScope = "service";

    /// <summary>`scope: service` rows are FS-16 playground/commerce rows: not generated, not fixture-checked.</summary>
    internal bool IsEngineScoped => string.Equals(Scope, EngineScope, StringComparison.Ordinal);

    /// <summary>The generated C# identifier for this entry.</summary>
    internal string Identifier => FeatureIdentifier.Mangle(Id);
}

/// <summary>
/// A parsed spec/features.yaml. <see cref="Entries"/> keeps file order — the ordering
/// invariants (I12) need it, and the generator sorts its own copy.
/// </summary>
internal sealed record Registry(IReadOnlyList<RegistryEntry> Entries)
{
    /// <summary>Engine-scoped entries, ordinal-sorted by id — exactly what the generator emits.</summary>
    internal IReadOnlyList<RegistryEntry> GeneratedEntries =>
        [.. Entries.Where(static e => e.IsEngineScoped).OrderBy(static e => e.Id, StringComparer.Ordinal)];
}
