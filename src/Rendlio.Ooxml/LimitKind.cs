namespace Rendlio.Ooxml;

/// <summary>
/// One row of the FS-12 §5 limits registry. Every quantitative limit in Rendlio is a member
/// here, and <see cref="ResourceLimitRegistry"/> maps each to its environment variable and
/// warning code — so a new limit cannot be added without also being overridable and
/// reportable.
/// </summary>
/// <remarks>
/// A member is not a claim that <em>this</em> assembly enforces the limit. FS-12 §5 is "the single
/// source of truth for every quantitative limit in Rendlio", and it already carries rows another
/// module defines and enforces; the three <c>Cf*</c> rows are the first of those to ship, and
/// <see cref="Pages"/>, <see cref="GridEntries"/> and <see cref="EditedPixels"/> are FS-12's own rows
/// spent by the layout stage. What a member <em>does</em> guarantee is that the limit has exactly one
/// default, one override name and one warning code, wherever it is spent.
/// </remarks>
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

    /// <summary>Cells: those the file states, and those of its pages, <c>RENDLIO_MAX_CELLS</c> (W8108).</summary>
    UsedRangeCells,

    /// <summary>
    /// Pages the workbook paginates to, <c>RENDLIO_MAX_PAGES</c> (W8113). FS-12's own row, enforced
    /// by <c>Rendlio.Layout</c> in FS-03 §6.3's pagination pass.
    /// </summary>
    Pages,

    /// <summary>
    /// Rows and columns the layout stage materialises across every print area's grid,
    /// <c>RENDLIO_MAX_GRID_ENTRIES</c> (W8114). FS-12's own row, enforced by <c>Rendlio.Layout</c>
    /// before FS-03 §6.3 builds a sheet's first grid.
    /// </summary>
    GridEntries,

    /// <summary>
    /// Pixels of cropped, mirrored, turned, cut and recoloured pictures written again, and of painted shadows, glows
    /// and reflections, <c>RENDLIO_MAX_EDITED_PIXELS</c> (W8115). FS-12's own row, enforced by
    /// <c>Rendlio.Layout</c> before the work is done.
    /// </summary>
    EditedPixels,

    /// <summary>
    /// Bytes of the content of one page of a PDF, before it is packed, <c>RENDLIO_MAX_PAGE_CONTENT</c> (W8116). FS-12's
    /// own row, enforced by <c>Rendlio.Render.Pdf</c> while the page is written.
    /// </summary>
    PageContent,

    /// <summary>Wall-clock timeout, <c>RENDLIO_TIMEOUT</c> (W8109).</summary>
    Timeout,

    /// <summary>Memory soft cap, <c>RENDLIO_MAX_MEMORY</c> (W8110).</summary>
    Memory,

    /// <summary>Conditional-format rules per sheet, <c>RENDLIO_MAX_CF_RULES</c> (W2512, FS-04 §8).</summary>
    CfRulesPerSheet,

    /// <summary>
    /// Cells in one conditional-format rule's statistics domain,
    /// <c>RENDLIO_MAX_CF_STATS_CELLS</c> (W2512, FS-04 §8).
    /// </summary>
    CfStatsDomainCells,

    /// <summary>
    /// Conditional-format (rule × cell) evaluations per sheet, <c>RENDLIO_MAX_CF_EVALUATIONS</c>
    /// (W2512, FS-04 §8).
    /// </summary>
    CfEvaluations,
}
