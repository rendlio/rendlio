namespace Rendlio.Ooxml;

/// <summary>
/// One row of the FS-12 §5 limits registry. Every quantitative limit in Rendlio is a member
/// here, and <see cref="ResourceLimitRegistry"/> maps each to its environment variable and
/// warning code — so a new limit cannot be added without also being overridable and
/// reportable.
/// </summary>
public enum LimitKind
{
    /// <summary>Input file size, <c>RENDLIO_MAX_FILE_SIZE</c> (W8001).</summary>
    FileSize,

    /// <summary>ZIP entry count, <c>RENDLIO_MAX_ZIP_ENTRIES</c> (W8002).</summary>
    ZipEntries,

    /// <summary>Total uncompressed bytes, <c>RENDLIO_MAX_UNCOMPRESSED_TOTAL</c> (W8003).</summary>
    UncompressedTotal,

    /// <summary>Per-entry uncompressed bytes, <c>RENDLIO_MAX_ENTRY_UNCOMPRESSED</c> (W8013).</summary>
    EntryUncompressed,

    /// <summary>Per-entry compression ratio, <c>RENDLIO_MAX_COMPRESSION_RATIO</c> (W8004).</summary>
    CompressionRatio,

    /// <summary>XML element depth, <c>RENDLIO_MAX_XML_DEPTH</c> (W8010).</summary>
    XmlDepth,

    /// <summary>Shared-string entries, <c>RENDLIO_MAX_SHARED_STRINGS</c> (W8101).</summary>
    SharedStrings,

    /// <summary>Single string length, <c>RENDLIO_MAX_STRING_LENGTH</c> (W8102).</summary>
    StringLength,

    /// <summary>Style records, <c>RENDLIO_MAX_STYLES</c> (W8103).</summary>
    Styles,

    /// <summary>Merged ranges, <c>RENDLIO_MAX_MERGED_RANGES</c> (W8104).</summary>
    MergedRanges,

    /// <summary>Images per sheet, <c>RENDLIO_MAX_IMAGES_PER_SHEET</c> (W8105).</summary>
    ImagesPerSheet,

    /// <summary>Pixels per image decode, <c>RENDLIO_MAX_IMAGE_PIXELS</c> (W8106).</summary>
    ImagePixels,

    /// <summary>Sheet count, <c>RENDLIO_MAX_SHEETS</c> (W8107).</summary>
    Sheets,

    /// <summary>Used-range cells, <c>RENDLIO_MAX_CELLS</c> (W8108).</summary>
    UsedRangeCells,

    /// <summary>Wall-clock timeout, <c>RENDLIO_TIMEOUT</c> (W8109).</summary>
    Timeout,

    /// <summary>Memory soft cap, <c>RENDLIO_MAX_MEMORY</c> (W8110).</summary>
    Memory,
}
