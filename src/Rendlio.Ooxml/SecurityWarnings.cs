using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The FS-12 warning table: every W8xxx code Rendlio can raise, with the wording FS-12
/// publishes for it. FS-09 §6 keeps message text out of call sites, so a guard raises a code
/// and its arguments and this table decides how it reads.
/// </summary>
public static class SecurityWarnings
{
    /// <summary>Input file is larger than the file-size limit (FS-12 §3.1 step 1).</summary>
    public const string FileTooLarge = "W8001";

    /// <summary>Archive declares more entries than the entry-count limit (§3.1 step 3).</summary>
    public const string TooManyZipEntries = "W8002";

    /// <summary>Decompressed bytes across all parts exceeded the total cap (§3.1 step 5).</summary>
    public const string UncompressedTotalExceeded = "W8003";

    /// <summary>One entry inflated past the compression-ratio cap (§3.1 step 5).</summary>
    public const string CompressionRatioExceeded = "W8004";

    /// <summary>An OPC part name failed validation — traversal or malformed (§3.2).</summary>
    public const string InvalidPartName = "W8005";

    /// <summary>Two entries resolve to the same OPC part name (§3.1 step 4).</summary>
    public const string DuplicatePartName = "W8006";

    /// <summary>An entry local header contradicts its central-directory record (§3.1 step 6).</summary>
    public const string LocalHeaderMismatch = "W8007";

    /// <summary>The archive uses a ZIP feature Rendlio refuses to read (§3.1 step 3).</summary>
    public const string UnsupportedZipFeature = "W8008";

    /// <summary>An XML part carries a DOCTYPE (§4.1) — covers XXE and billion-laughs alike.</summary>
    public const string DtdProhibited = "W8009";

    /// <summary>Element nesting in an XML part exceeded the depth cap (§4.2).</summary>
    public const string XmlDepthExceeded = "W8010";

    /// <summary>One entry inflated past the per-entry uncompressed cap (§3.1 step 5).</summary>
    public const string EntryUncompressedExceeded = "W8013";

    /// <summary>
    /// An entry declares Deflate over bytes that are not a decodable deflate stream (§3.1
    /// step 5). Distinct from <see cref="UnsupportedZipFeature"/> because the remedy differs:
    /// this container is damaged, not written with a feature Rendlio declines to read.
    /// </summary>
    public const string UndecodableEntryData = "W8014";

    /// <summary>
    /// A part is not what the file's own records say it is (§3.1 step 8): the file is damaged, and
    /// the conversion goes on.
    /// </summary>
    public const string DamagedPart = "W8015";

    /// <summary>Parts nothing is printed from were too large together to be checked for damage (§3.1 step 8).</summary>
    public const string PartsNotChecked = "W8016";

    /// <summary>The shared-string table declared more items than the cap allows (§5).</summary>
    public const string SharedStringsExceeded = "W8101";

    /// <summary>A single string exceeded the string-length cap (§4.3).</summary>
    public const string StringTooLong = "W8102";

    /// <summary>The style table declared more records than the cap allows (§5).</summary>
    public const string StylesExceeded = "W8103";

    /// <summary>A sheet declared more merged ranges than the cap allows (§5).</summary>
    public const string MergedRangesExceeded = "W8104";

    /// <summary>A sheet carried more images than the per-sheet cap allows (§11.1).</summary>
    public const string ImagesPerSheetExceeded = "W8105";

    /// <summary>An image is over the decode pixel cap and was skipped (§11.2).</summary>
    public const string ImagePixelsExceeded = "W8106";

    /// <summary>The workbook declared more sheets than the cap allows (§5).</summary>
    public const string SheetsExceeded = "W8107";

    /// <summary>The file states more cells than the cap allows, or its pages would draw more (§5).</summary>
    public const string UsedRangeCellsExceeded = "W8108";

    /// <summary>The conversion ran past its wall-clock deadline (§8).</summary>
    public const string TimeoutExceeded = "W8109";

    /// <summary>Measured memory use passed the soft cap (§7).</summary>
    public const string MemoryCapExceeded = "W8110";

    /// <summary>The host cancelled the conversion (§9).</summary>
    public const string Cancelled = "W8111";

    /// <summary>An option is disabled under <c>RENDLIO_SANDBOX=1</c> (§16).</summary>
    public const string SandboxOptionDisabled = "W8112";

    /// <summary>
    /// The workbook paginates to more pages than the cap allows (§5; FS-03 §6.3). Raised by
    /// <c>Rendlio.Layout</c>, which charges each print area's page count against a workbook-total
    /// budget before the area's pages are materialised.
    /// </summary>
    public const string PagesExceeded = "W8113";

    /// <summary>
    /// The print areas' grids total more rows and columns than the cap allows (§5; FS-03 §6.3).
    /// Raised by <c>Rendlio.Layout</c>, which charges a sheet's areas against a workbook-total
    /// budget before the first of their grids is built.
    /// </summary>
    public const string GridEntriesExceeded = "W8114";

    /// <summary><see cref="DamagedPart"/> detail for a part the conversion reads.</summary>
    public const string PrintedContentDiffersDetail =
        "its content does not match its checksum; what is printed from it may be wrong";

    /// <summary><see cref="DamagedPart"/> detail for a part the conversion does not read.</summary>
    public const string UnprintedContentDiffersDetail =
        "its content does not match its checksum; nothing is printed from it";

    /// <summary><see cref="DamagedPart"/> detail for an unread part whose content cannot be recovered.</summary>
    public const string UnprintedUnreadableDetail = "its content cannot be read; nothing is printed from it";

    /// <summary><see cref="DamagedPart"/> detail for a part whose content matches its checksum.</summary>
    public const string RecordDamagedDetail = "the file's record of it is damaged; its content is intact";

    /// <summary>
    /// The workbook's edited pictures and its shapes' effects have more pixels to write than the cap allows
    /// (§5; FS-03 §14.1, §14.5; FS-19 §6). Raised by <c>Rendlio.Layout</c> before the work is done.
    /// </summary>
    public const string EditedPixelsExceeded = "W8115";

    /// <summary>
    /// The content of one page of a PDF is larger than the cap allows (§5; FS-07 §4). Raised by
    /// <c>Rendlio.Render.Pdf</c>'s host while the page is written.
    /// </summary>
    public const string PageContentExceeded = "W8116";

    /// <summary>
    /// The FS-12 warning-code table, verbatim. Compose it with the other modules' tables
    /// through <see cref="WarningMessageTable.Combine"/> before handing the result to
    /// <see cref="ReportBuilder"/>.
    /// </summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(FileTooLarge, "Input file is {0} bytes; limit is {1} (RENDLIO_MAX_FILE_SIZE)"),
        new(TooManyZipEntries, "Archive has {0} entries; limit is {1} (RENDLIO_MAX_ZIP_ENTRIES)"),
        new(UncompressedTotalExceeded, "Total uncompressed size exceeds {0} bytes (RENDLIO_MAX_UNCOMPRESSED_TOTAL)"),
        new(CompressionRatioExceeded, "Entry '{0}' exceeds compression ratio {1}:1 (RENDLIO_MAX_COMPRESSION_RATIO)"),
        new(InvalidPartName, "Invalid OPC part name '{0}' (traversal or malformed)"),
        new(DuplicatePartName, "Duplicate OPC part name '{0}'"),
        new(LocalHeaderMismatch, "ZIP local header does not match central directory for '{0}'"),
        new(UnsupportedZipFeature, "Unsupported ZIP feature: {0} (encryption, multi-disk, or compression method)"),
        new(DtdProhibited, "XML DOCTYPE/DTD content is prohibited (part '{0}')"),
        new(XmlDepthExceeded, "XML depth exceeds {0} in part '{1}' (RENDLIO_MAX_XML_DEPTH)"),
        new(
            EntryUncompressedExceeded,
            "Entry '{0}' exceeds the per-entry uncompressed cap {1} (RENDLIO_MAX_ENTRY_UNCOMPRESSED)"),
        new(
            UndecodableEntryData,
            "Entry '{0}' does not hold a decodable deflate stream (damaged or truncated container)"),
        new(DamagedPart, "Damaged part '{0}': {1}."),
        new(
            PartsNotChecked,
            "Not checked for damage: {0} of the parts that nothing is printed from; together they exceed "
                + "{1} bytes (RENDLIO_MAX_UNCOMPRESSED_TOTAL)"),
        new(SharedStringsExceeded, "Shared string count exceeds {0} (RENDLIO_MAX_SHARED_STRINGS)"),
        new(StringTooLong, "String longer than {0} characters in part '{1}' (RENDLIO_MAX_STRING_LENGTH)"),
        new(StylesExceeded, "Style record count exceeds {0} (RENDLIO_MAX_STYLES)"),
        new(MergedRangesExceeded, "Merged range count exceeds {0} (RENDLIO_MAX_MERGED_RANGES)"),
        new(ImagesPerSheetExceeded, "Sheet '{0}' has more than {1} images (RENDLIO_MAX_IMAGES_PER_SHEET)"),
        new(
            ImagePixelsExceeded,
            "Image '{0}' on sheet '{1}' is {2}x{3} px, over the {4}-pixel decode cap; skipped"),
        new(SheetsExceeded, "Workbook has {0} sheets; limit is {1} (RENDLIO_MAX_SHEETS)"),
        new(UsedRangeCellsExceeded, "Cells {0} total {1}; limit is {2} (RENDLIO_MAX_CELLS)"),
        new(TimeoutExceeded, "Conversion exceeded the {0}-second timeout"),
        new(MemoryCapExceeded, "Memory use exceeded the {0}-byte cap"),
        new(Cancelled, "Conversion cancelled by host request"),
        new(SandboxOptionDisabled, "Option '{0}' is disabled in sandbox mode"),
        new(PagesExceeded, "Pagination reached {0} pages; limit is {1} (RENDLIO_MAX_PAGES)"),
        new(
            GridEntriesExceeded,
            "Print-area grids total {0} rows and columns; limit is {1} (RENDLIO_MAX_GRID_ENTRIES)"),
        new(
            EditedPixelsExceeded,
            "Edited pictures and painted effects total {0} pixels; limit is {1} (RENDLIO_MAX_EDITED_PIXELS)"),
        new(
            PageContentExceeded,
            "The content of page {0} of the PDF exceeds {1} bytes (RENDLIO_MAX_PAGE_CONTENT)"),
    ]);
}
