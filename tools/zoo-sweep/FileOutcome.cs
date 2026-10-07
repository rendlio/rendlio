using System.Globalization;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// How one file left the guarded parse. The seven kinds are the triage buckets of the sweep:
/// three are contract-conformant behaviour, three are defects, and one is the environment.
/// </summary>
internal enum OutcomeKind
{
    /// <summary>The parse ran to completion with no terminal fault. Warnings may still have been raised.</summary>
    ParseOk,

    /// <summary>
    /// <c>InvalidContainerException</c> — the container is hostile or is not a workbook
    /// (FS-12 §5 <c>invalid-input</c>, exit 3). Refusing is the contract, not a fault.
    /// </summary>
    Refused,

    /// <summary>
    /// <c>ResourceLimitException</c> for any limit but the deadline — an FS-12 §5 quantitative
    /// cap was reached (<c>resource-limit</c>, exit 4). Also the contract.
    /// </summary>
    LimitTrip,

    /// <summary>
    /// <c>ResourceLimitException</c> for <c>LimitKind.Timeout</c> — the governor noticed its own
    /// deadline at a checkpoint and raised W8109. Cooperative, and therefore also the contract.
    /// </summary>
    Timeout,

    /// <summary>
    /// The sweep's outer watchdog expired while the governor's deadline had already passed
    /// without being noticed: the parse is inside a stretch of work that keeps no checkpoint.
    /// FS-12 §6 says every stage keeps one, so this is always a defect.
    /// </summary>
    Hang,

    /// <summary>
    /// An exception the FS does not declare escaped the guarded surface. FS-12 §1.4's contract is
    /// refuse-gracefully-never-crash, so this is always a defect.
    /// </summary>
    Crash,

    /// <summary>
    /// The file could not be handed to the parse at all — it vanished, or the OS refused to open
    /// it. A fact about the dataset, not about the engine.
    /// </summary>
    Unreadable,
}

/// <summary>
/// Everything the sweep learned about one file. <see cref="Key"/> is the part that must repeat
/// across two runs of the same bytes; the timings deliberately are not.
/// </summary>
/// <param name="Kind">The triage bucket.</param>
/// <param name="Code">
/// The FS warning code the outcome carries (<c>W8014</c>, <c>W1008</c>, …), or
/// <see langword="null"/> for the kinds that have none.
/// </param>
/// <param name="Signature">
/// For <see cref="OutcomeKind.Crash"/>, the deduped stack signature; for
/// <see cref="OutcomeKind.Unreadable"/>, the IO exception type. Otherwise <see langword="null"/>.
/// </param>
/// <param name="Detail">One line of human-readable context, never containing a file path.</param>
/// <param name="WarningCodes">
/// Every non-terminal warning code the report accumulated, with its count — the W-code
/// distribution the aggregate reports.
/// </param>
/// <param name="Order">The FS-01 OPEN-9 row/cell-order census for this file.</param>
/// <param name="ParseMs">
/// Wall-clock milliseconds the guarded parse took on the measuring host. Only the parse: the
/// OPEN-9 census runs afterwards and costs another inflate per worksheet, so folding the two
/// together would make a census-heavy file read as a slow parse — which is the opposite of what
/// the slowest-file table is for.
/// </param>
/// <param name="CensusMs">
/// Wall-clock milliseconds the OPEN-9 census took, or 0 when it did not run (it runs only for a
/// file that parsed).
/// </param>
internal sealed record FileOutcome(
    OutcomeKind Kind,
    string? Code,
    string? Signature,
    string? Detail,
    IReadOnlyDictionary<string, int> WarningCodes,
    OrderCensus Order,
    double ParseMs,
    double CensusMs)
{
    /// <summary>An outcome carrying nothing — the starting value of a parse that has not run.</summary>
    internal static FileOutcome None { get; } = new(
        OutcomeKind.ParseOk, null, null, null, new Dictionary<string, int>(StringComparer.Ordinal), OrderCensus.Empty, 0, 0);

    /// <summary>
    /// The part of the outcome that is a function of the input bytes alone. Two runs of one file
    /// agree or the file is a flapper; timings and counts of anything host-dependent stay out.
    /// </summary>
    internal string Key => string.Create(
        CultureInfo.InvariantCulture,
        $"{Kind}|{Code ?? "-"}|{Signature ?? "-"}");

    /// <summary>
    /// What the battery spent on this file altogether — the quantity the outer watchdog bounds,
    /// and therefore the one a <see cref="OutcomeKind.Hang"/> is measured against.
    /// </summary>
    internal double ElapsedMs => ParseMs + CensusMs;

    /// <summary>Whether this outcome is one the FS-12 contract permits.</summary>
    internal bool IsConformant => Kind is OutcomeKind.ParseOk
        or OutcomeKind.Refused
        or OutcomeKind.LimitTrip
        or OutcomeKind.Timeout;

    /// <summary>Whether this outcome is a defect in the engine rather than a fact about the file.</summary>
    internal bool IsDefect => Kind is OutcomeKind.Hang or OutcomeKind.Crash;
}

/// <summary>
/// One row of the detailed per-file map: the outcome, plus the identity that lets an operator
/// find the file again. The local map carries <see cref="Path"/>; the committed aggregate carries
/// only <see cref="Sha256"/>, because a dataset filename can embed a URL or a person's name.
/// </summary>
/// <param name="Sha256">Lowercase hex SHA-256 of the file's bytes.</param>
/// <param name="Path">Absolute path on the measuring host. Never leaves the local map.</param>
/// <param name="SizeBytes">The file's size.</param>
/// <param name="Class">What the census decided the file is.</param>
/// <param name="First">The pass-1 outcome.</param>
/// <param name="Second">The confirmation run, or <see langword="null"/> when none was needed.</param>
internal sealed record SweptFile(
    string Sha256,
    string Path,
    long SizeBytes,
    FileClass Class,
    FileOutcome First,
    FileOutcome? Second)
{
    /// <summary>Short, collision-tolerant identity for the committed aggregate.</summary>
    internal string ShortId => Sha256[..16];

    /// <summary>
    /// Whether the two runs disagreed on <see cref="FileOutcome.Key"/>. A flapper's outcome is
    /// reported as a flapper and nowhere else: the aggregate's histogram would otherwise imply a
    /// classification the file does not reliably have.
    /// </summary>
    internal bool IsFlapper => Second is not null
        && !string.Equals(First.Key, Second.Key, StringComparison.Ordinal);

    /// <summary>
    /// The outcome the aggregate counts: the pass-1 one, which the confirmation run agreed with
    /// whenever a confirmation run happened at all.
    /// </summary>
    internal FileOutcome Confirmed => First;
}
