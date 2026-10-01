using System.Collections.Frozen;
using System.Collections.Immutable;

namespace Rendlio.Ooxml;

/// <summary>
/// One row of the FS-12 §5 registry: the limit, the environment variable that overrides it,
/// and the warning code raised when it is breached.
/// </summary>
/// <param name="Kind">The limit.</param>
/// <param name="EnvironmentVariable">The <c>RENDLIO_*</c> variable that overrides the default.</param>
/// <param name="WarningCode">The W8xxx code raised on breach.</param>
public sealed record LimitDefinition(LimitKind Kind, string EnvironmentVariable, string WarningCode);

/// <summary>
/// The FS-12 §5 registry as data. Every quantitative limit is here exactly once, which is what
/// lets a test walk the table and prove that each row is overridable, each override name is
/// distinct, and each breach reports a code the message table knows.
/// </summary>
public static class ResourceLimitRegistry
{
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
        new(LimitKind.Timeout, "RENDLIO_TIMEOUT", SecurityWarnings.TimeoutExceeded),
        new(LimitKind.Memory, "RENDLIO_MAX_MEMORY", SecurityWarnings.MemoryCapExceeded),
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
