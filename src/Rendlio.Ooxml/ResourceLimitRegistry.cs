using System.Collections.Frozen;
using System.Collections.Immutable;

namespace Rendlio.Ooxml;

/// <summary>
/// One row of the FS-12 §5 registry: the limit, the environment variable that overrides it,
/// and the warning code raised when it is breached.
/// </summary>
/// <param name="Kind">The limit.</param>
/// <param name="EnvironmentVariable">The <c>RENDLIO_*</c> variable that overrides the default.</param>
/// <param name="WarningCode">
/// The code raised on breach. FS-12's own rows carry a <c>W8xxx</c> from
/// <see cref="SecurityWarnings"/>; a row FS-12 §5 registers but another module enforces —
/// "registered here, enforced there" — carries that module's code instead, which is why this is a
/// string and not a member of one table.
/// </param>
public sealed record LimitDefinition(LimitKind Kind, string EnvironmentVariable, string WarningCode);

/// <summary>
/// The FS-12 §5 registry as data. Every quantitative limit is here exactly once, which is what
/// lets a test walk the table and prove that each row is overridable, each override name is
/// distinct, and each breach reports a code the message table knows.
/// </summary>
public static class ResourceLimitRegistry
{
    /// <summary>
    /// FS-04's W2512 — "CF limit exceeded ({what}); remaining rules skipped" — the code the three
    /// conditional-formatting rows below raise.
    /// </summary>
    /// <remarks>
    /// Spelt as a literal here and not as a reference, because FS-00 §4 puts OOXML at stage 1 and
    /// LAYOUT at stage 5: the module that owns the row is downstream and this assembly cannot name
    /// it. The declaration a reader should treat as the source is
    /// <c>Rendlio.Layout.CfWarnings.LimitExceeded</c>, which carries the wording and the severity
    /// FS-04's table assigns; <c>Rendlio.Layout.Tests.CfCapRegistryTests</c> holds the two strings
    /// equal from the side that can see both, so a renamed code fails a test rather than silently
    /// registering a limit under a code no message table knows.
    /// </remarks>
    private const string CfLimitExceeded = "W2512";

    private static readonly ImmutableArray<LimitDefinition> Rows =
    [
        new(LimitKind.FileSize, "RENDLIO_MAX_FILE_SIZE", SecurityWarnings.FileTooLarge),
        new(LimitKind.ZipEntries, "RENDLIO_MAX_ZIP_ENTRIES", SecurityWarnings.TooManyZipEntries),
        new(LimitKind.UncompressedTotal, "RENDLIO_MAX_UNCOMPRESSED_TOTAL", SecurityWarnings.UncompressedTotalExceeded),
        new(LimitKind.EntryUncompressed, "RENDLIO_MAX_ENTRY_UNCOMPRESSED", SecurityWarnings.EntryUncompressedExceeded),
        new(LimitKind.CompressionRatio, "RENDLIO_MAX_COMPRESSION_RATIO", SecurityWarnings.CompressionRatioExceeded),
        new(LimitKind.XmlDepth, "RENDLIO_MAX_XML_DEPTH", SecurityWarnings.XmlDepthExceeded),
        new(LimitKind.SharedStrings, "RENDLIO_MAX_SHARED_STRINGS", SecurityWarnings.SharedStringsExceeded),
        new(LimitKind.StringLength, "RENDLIO_MAX_STRING_LENGTH", SecurityWarnings.StringTooLong),
        new(LimitKind.Styles, "RENDLIO_MAX_STYLES", SecurityWarnings.StylesExceeded),
        new(LimitKind.MergedRanges, "RENDLIO_MAX_MERGED_RANGES", SecurityWarnings.MergedRangesExceeded),
        new(LimitKind.ImagesPerSheet, "RENDLIO_MAX_IMAGES_PER_SHEET", SecurityWarnings.ImagesPerSheetExceeded),
        new(LimitKind.ImagePixels, "RENDLIO_MAX_IMAGE_PIXELS", SecurityWarnings.ImagePixelsExceeded),
        new(LimitKind.Sheets, "RENDLIO_MAX_SHEETS", SecurityWarnings.SheetsExceeded),
        new(LimitKind.UsedRangeCells, "RENDLIO_MAX_CELLS", SecurityWarnings.UsedRangeCellsExceeded),

        // FS-03 §6.3's page cap. FS-12's own row — a W8xxx code and exit 4 like every quantitative
        // row above it — enforced in Rendlio.Layout rather than here: the page count is known only
        // once §6.3 has cut a print area's strips and bands, and the layout stage charges that
        // product against a workbook-total budget before the area's pages are materialised. Not
        // graceful, unlike the FS-04 rows below: a clamped page count would be a silently truncated
        // document, which is what FS-12 §10 exists to forbid.
        new(LimitKind.Pages, "RENDLIO_MAX_PAGES", SecurityWarnings.PagesExceeded),

        // FS-03 §6.3's grid cap, the page cap's sibling and charged one step earlier. The rows and
        // columns a sheet's print areas materialise are known from §4's rectangles and §6.1's titles
        // before any grid is built, and Rendlio.Layout charges the sheet's total against a
        // workbook-total budget there — so a union of full-height areas that stays under the page
        // cap by hiding every row is refused before its first row record exists. Not graceful, for
        // the reason the row above gives.
        new(LimitKind.GridEntries, "RENDLIO_MAX_GRID_ENTRIES", SecurityWarnings.GridEntriesExceeded),

        // FS-03 §14.1's edits. A crop is a payload of its own, so neither the per-decode cap nor the
        // per-sheet count bounds how many a small file can ask for; Rendlio.Layout charges each one's
        // pixels against a workbook total before it decodes.
        new(LimitKind.EditedPixels, "RENDLIO_MAX_EDITED_PIXELS", SecurityWarnings.EditedPixelsExceeded),

        // FS-07 §4's operators of one page. They stand in memory as a whole until the page is packed, and nothing
        // before them bounds how many a page has; Rendlio.Render.Pdf looks at each line it writes.
        new(LimitKind.PageContent, "RENDLIO_MAX_PAGE_CONTENT", SecurityWarnings.PageContentExceeded),
        new(LimitKind.Timeout, "RENDLIO_TIMEOUT", SecurityWarnings.TimeoutExceeded),
        new(LimitKind.Memory, "RENDLIO_MAX_MEMORY", SecurityWarnings.MemoryCapExceeded),

        // FS-04 §8's three caps. Registered here rather than as constants of the module that
        // spends them, because a hard-coded cap would be a second limits mechanism — one with no
        // override, no single default and nothing for a test to walk. They are the first rows of
        // the shape FS-12 §5 already describes for FS-11's and FS-02's: registered centrally,
        // enforced by the owning module. Unlike every row above them the breach is graceful — the
        // remaining rules are skipped and the conversion continues — so none of them maps to
        // exit 4, and `Fs01ExitMappingTests` names them beside W8106 for that reason.
        new(LimitKind.CfRulesPerSheet, "RENDLIO_MAX_CF_RULES", CfLimitExceeded),
        new(LimitKind.CfStatsDomainCells, "RENDLIO_MAX_CF_STATS_CELLS", CfLimitExceeded),
        new(LimitKind.CfEvaluations, "RENDLIO_MAX_CF_EVALUATIONS", CfLimitExceeded),
    ];

    private static readonly FrozenDictionary<LimitKind, LimitDefinition> ByKind =
        Rows.ToFrozenDictionary(static row => row.Kind);

    /// <summary>
    /// Set when the process runs in playground/sandbox mode (FS-12 §16). The registry names it
    /// because §5 makes one default — the timeout — depend on it; the flag itself is read by
    /// <see cref="SandboxPolicy"/>, which also owns the §16 option deny-list.
    /// </summary>
    public const string SandboxVariable = "RENDLIO_SANDBOX";

    /// <summary>
    /// Every row, in FS-12 §5 table order.
    /// </summary>
    /// <remarks>
    /// Backed by an <see cref="ImmutableArray{T}"/>, not by an array. This is a process-wide,
    /// <see langword="static"/>, security-relevant table: a plain array handed out as
    /// <see cref="IReadOnlyList{T}"/> can be cast straight back to <c>LimitDefinition[]</c> and
    /// rewritten, which would let any consumer retarget a limit's environment variable or its
    /// warning code for the whole process.
    /// </remarks>
    public static IReadOnlyList<LimitDefinition> All => Rows;

    /// <summary>The row for a limit.</summary>
    /// <param name="kind">The limit.</param>
    /// <returns>Its registry row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a declared value.</exception>
    public static LimitDefinition For(LimitKind kind) =>
        ByKind.TryGetValue(kind, out LimitDefinition? row)
            ? row
            : throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
}
