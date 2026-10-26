namespace Rendlio.Harness.Cli;

/// <summary>Where a corpus file came from — the <c>source.kind</c> values of FS-13 §1.3.</summary>
internal enum SourceKind
{
    /// <summary>Authored by us. No permission evidence needed.</summary>
    Synthetic,

    /// <summary>Under a public licence permitting redistribution (§1.3 rule 5).</summary>
    PublicLicence,

    /// <summary>Contributed with written permission on record (§1.3 rule 4).</summary>
    Contributed,

    /// <summary>A permissioned private file; the confidential tier (§1.6).</summary>
    Confidential,
}

/// <summary>Workbook size band — FS-13 §1.4.</summary>
internal enum SizeClass
{
    /// <summary>≤ 256 KiB.</summary>
    S,

    /// <summary>&gt; 256 KiB and ≤ 2 MiB.</summary>
    M,

    /// <summary>&gt; 2 MiB and ≤ 16 MiB.</summary>
    L,

    /// <summary>&gt; 16 MiB.</summary>
    XL,
}

/// <summary>The <c>source:</c> block of a sidecar — FS-13 §1.3.</summary>
/// <param name="Kind">Which of the four provenance kinds this file is.</param>
/// <param name="Origin">Free text: where it came from.</param>
/// <param name="Url">Canonical URL; required for <see cref="SourceKind.PublicLicence"/>.</param>
/// <param name="Licence">
/// SPDX id for <see cref="SourceKind.PublicLicence"/>, <c>written-permission</c> otherwise.
/// </param>
/// <param name="PermissionRef">
/// The permission document; required for <see cref="SourceKind.Contributed"/> and
/// <see cref="SourceKind.Confidential"/>.
/// </param>
internal sealed record CorpusSource(
    SourceKind Kind,
    string? Origin,
    string? Url,
    string? Licence,
    string? PermissionRef);

/// <summary>
/// One <c>meta.yaml</c> sidecar — the C# sketch of FS-13 §1.3, member for member.
/// </summary>
/// <param name="Id">Tier-prefixed id, <c>^(PUB|CNF)-\d{4}$</c>, unique across both tiers.</param>
/// <param name="Title">Short human name.</param>
/// <param name="Source">Provenance (§1.3 rules 4 and 5).</param>
/// <param name="Sha256">Hash of the <c>workbook.xlsx</c> bytes; verified at every run (rule 2).</param>
/// <param name="SizeClass">The declared §1.4 band.</param>
/// <param name="Locale">BCP-47; drives <c>--culture</c> on the candidate render (FS-10).</param>
/// <param name="Features">Feature ids from <c>spec/features.yaml</c> this file exercises (rule 3).</param>
/// <param name="Smoke">Whether this file is in the PR-time smoke set (§4.1).</param>
/// <param name="AddedDate">When the file entered the corpus.</param>
/// <param name="Notes">Free text; may be absent.</param>
/// <remarks>
/// Nullability follows the FS sketch exactly and is part of the contract: everything on
/// <see cref="CorpusSource"/> below <c>kind</c> is optional in the shape and made mandatory by a
/// *rule* for the kinds that need it, which is why a missing <c>permissionRef</c> is an HRN005 about
/// rule 4 rather than a shape error naming a field.
/// </remarks>
internal sealed record CorpusMeta(
    string Id,
    string Title,
    CorpusSource Source,
    string Sha256,
    SizeClass SizeClass,
    string Locale,
    IReadOnlyList<string> Features,
    bool Smoke,
    DateOnly AddedDate,
    string? Notes);

/// <summary>The FS-13 §1.4 size bands, and the boundaries between them.</summary>
/// <remarks>
/// The table is written as four inclusive upper bounds, so the boundaries belong to the smaller
/// class: exactly 256 KiB is S, and 256 KiB + 1 byte is M. Powers of 1024, not 1000 — the FS says
/// KiB and MiB.
/// </remarks>
internal static class SizeClasses
{
    /// <summary>Inclusive upper bound of <see cref="SizeClass.S"/>, in bytes.</summary>
    internal const long SmallMaxBytes = 256L * 1024;

    /// <summary>Inclusive upper bound of <see cref="SizeClass.M"/>, in bytes.</summary>
    internal const long MediumMaxBytes = 2L * 1024 * 1024;

    /// <summary>Inclusive upper bound of <see cref="SizeClass.L"/>, in bytes.</summary>
    internal const long LargeMaxBytes = 16L * 1024 * 1024;

    /// <summary>The band a workbook of a given size falls in.</summary>
    /// <param name="bytes">Length of the workbook file.</param>
    /// <returns>The §1.4 class.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bytes"/> is negative.</exception>
    internal static SizeClass Classify(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);

        return bytes switch
        {
            <= SmallMaxBytes => SizeClass.S,
            <= MediumMaxBytes => SizeClass.M,
            <= LargeMaxBytes => SizeClass.L,
            _ => SizeClass.XL,
        };
    }
}
