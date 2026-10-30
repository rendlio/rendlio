using System.Collections.Frozen;
using System.Collections.Immutable;
using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// One row of FS-06 §3's metric-substitution table: the families a workbook may ask for, the
/// bundled family used instead of them, and why.
/// </summary>
/// <remarks>
/// <see cref="RequestedFamilies"/> is a list because one row of the FS's table names two spellings
/// — "Arial, Helvetica" — and splitting it in two would make the table read as seven rows where
/// FS-06 §3 publishes six. The two spellings are one decision: one substitute, one reason, one
/// warning, and an FS edit to that row edits both.
/// </remarks>
/// <param name="RequestedFamilies">
/// The families this row answers, compared case-insensitively and as exact strings
/// (<see cref="MetricSubstitutionTable"/>).
/// </param>
/// <param name="UsedFamily">
/// The family to resolve instead — one of FS-06 §2's two bundled families, matched through step 3
/// by the same family and style rules as any other request.
/// </param>
/// <param name="Reason">
/// The reason FS-06 §3's "Reason" column gives this row, which fixes both the
/// <c>fonts.substitutions[].reason</c> token and the W5xxx code (FS-06 §1's reporting contract).
/// </param>
public sealed record MetricSubstitutionRow(
    ImmutableArray<string> RequestedFamilies,
    string UsedFamily,
    FontSubstitutionReason Reason);

/// <summary>
/// FS-06 §3's metric-substitution table — FS-06 §1 step 4, in full.
/// </summary>
/// <remarks>
/// <para>
/// Six rows, seven spellings, and nothing else. FS-06's hard rule is that a mapping Excel makes and
/// this table does not is an FS change rather than a code change, so there is no prefix matching,
/// no fuzzy matching and no alias beyond the seven names §3 prints: "Calibri Light" is not Calibri,
/// and "Times" is not "Times New Roman". Liberation Sans/Serif — the metric-compatible answer to
/// the Arial and Times rows — is an M4 evaluation (FS-06 OPEN-1), so those two rows are honest
/// stop-gaps at M1 and carry <see cref="FontSubstitutionReason.Fallback"/> and W5003 rather than
/// the softer W5002.
/// </para>
/// <para>
/// <b>Comparison is ordinal-case-insensitive.</b> FS-06 §3 says "case-insensitive, exact string
/// (no prefix matching)" and FS-00 §3 R4 says the output is a function of the input bytes and the
/// options alone; every culture-aware comparison the framework offers is backed by the host's ICU
/// build, which differs between a developer's machine and the CI runner
/// (docs/DEVELOPMENT.md §6 row 3), so a fold that read ICU could map Calibri on one box and not
/// on the other. <see cref="StringComparer.OrdinalIgnoreCase"/> is the same comparer FS-06 §1's own
/// family matcher uses (FS-06 OPEN-10), so the two questions "does a face carry this family" and
/// "does §3 have a row for it" are folded the same way.
/// </para>
/// <para>
/// <b>The table names families, never faces.</b> Which face of the substitute family is used is
/// FS-06 §1's style rule, applied to the substitute exactly as it is applied to any other request:
/// the exact (bold, italic) face, or the Regular → Bold → Italic → BoldItalic preference order with
/// W5009 when the family ships no such face. §3 writes "(matching style)" on the Calibri and
/// Cambria rows and names only the family on the other four, and applying §1 uniformly is the only
/// reading consistent with §1 — a row cannot name a face, because §3's "Used" column is a family
/// and §1 owns the choice within it. With FS-06 §2's eight faces the exact face always exists, so
/// the preference order is unreachable from here today.
/// </para>
/// <para>
/// <b>Nothing here appends to <c>fonts.missing[]</c>.</b> FS-06 §1's reporting contract gives that
/// list to families "resolved only by step 5/6"; a step-4 hit found a substitute, including the two
/// Aptos rows whose reason is <c>missing-default</c>. The reason names what happened to the
/// request, not to the chain.
/// </para>
/// </remarks>
public sealed class MetricSubstitutionTable : IMetricSubstitutionTable
{
    /// <summary>FS-06 §2's sans-serif face: the Calibri metric substitute, and last resort.</summary>
    private const string Carlito = "Carlito";

    /// <summary>FS-06 §2's serif face: the Cambria metric substitute.</summary>
    private const string Caladea = "Caladea";

    /// <summary>
    /// The six rows of FS-06 §3, in the order the FS prints them.
    /// </summary>
    /// <remarks>
    /// Ordered, and asserted to be, because the table is a published contract rather than a
    /// lookup's implementation detail: a row silently added, dropped or repointed is exactly the
    /// silent approximation FS-00 §10 forbids, and an unordered set could not be diffed against
    /// the FS one line at a time.
    /// </remarks>
    internal static ImmutableArray<MetricSubstitutionRow> Rows { get; } =
    [
        new(["Calibri"], Carlito, FontSubstitutionReason.MetricSubstitute),
        new(["Cambria"], Caladea, FontSubstitutionReason.MetricSubstitute),
        new(["Aptos"], Carlito, FontSubstitutionReason.MissingDefault),
        new(["Aptos Narrow"], Carlito, FontSubstitutionReason.MissingDefault),
        new(["Arial", "Helvetica"], Carlito, FontSubstitutionReason.Fallback),
        new(["Times New Roman"], Caladea, FontSubstitutionReason.Fallback),
    ];

    /// <summary>
    /// <see cref="Rows"/> flattened onto the one question <see cref="Map"/> asks, folded the way
    /// FS-06 §3 states.
    /// </summary>
    private static readonly FrozenDictionary<string, MetricSubstitution> Lookup =
        Rows.SelectMany(static row => row.RequestedFamilies.Select(
                family => KeyValuePair.Create(family, new MetricSubstitution(row.UsedFamily, row.Reason))))
            .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private MetricSubstitutionTable()
    {
    }

    /// <summary>
    /// The table. FS-06 §3 publishes one, so there is one — and it is the default of
    /// <see cref="FontResolverOptions.MetricSubstitutions"/>, because §1 lists step 4 as a step of
    /// the pipeline rather than as an option a host may decline.
    /// </summary>
    public static MetricSubstitutionTable Instance { get; } = new();

    /// <summary>
    /// FS-06 §3's six rows, in the order the FS prints them — the "metric-substitute mapping"
    /// half of the table FS-10 §3's <c>rendlio sheets fonts list</c> prints.
    /// </summary>
    /// <remarks>
    /// A read-only view of <see cref="Rows"/> rather than a second copy, so the table a user is
    /// shown and the table <see cref="Map"/> answers from cannot disagree. Published because §3's
    /// mapping is part of a shipped command's output; <see cref="Map"/> stays the way anything
    /// <em>resolves</em> through it.
    /// </remarks>
    public static IReadOnlyList<MetricSubstitutionRow> Published => Rows;

    /// <summary>
    /// Maps a requested family onto FS-06 §3's substitute, or declines.
    /// </summary>
    /// <remarks>
    /// Trimmed before it is looked up, for the reason FS-06 §1's family matcher trims: §1 matches
    /// trimmed, so padding is not part of the family the workbook named, and a table that answered
    /// differently would put a hole in step 4 that steps 1–3 do not have.
    /// </remarks>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <returns>The substitution, or <see langword="null"/> when the table has no row for it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="requestedFamily"/> is <see langword="null"/>.
    /// </exception>
    public MetricSubstitution? Map(string requestedFamily)
    {
        ArgumentNullException.ThrowIfNull(requestedFamily);
        return Lookup.TryGetValue(requestedFamily.Trim(), out MetricSubstitution? row) ? row : null;
    }
}
