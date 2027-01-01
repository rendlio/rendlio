namespace Rendlio.Sheets;

/// <summary>What a conversion writes. A file name never decides it; only this value does.</summary>
public enum SheetsOutputFormat
{
    /// <summary>One PDF 1.7 document.</summary>
    Pdf = 0,

    /// <summary>One PDF/A-2b document, for archiving.</summary>
    PdfA = 1,

    /// <summary>One PNG picture for every printed page, written into a folder.</summary>
    Png = 2,
}

/// <summary>A paper that <see cref="SheetsConvertOptions.DefaultPaper"/> can name.</summary>
public enum SheetsPaperSize
{
    /// <summary>Letter, 8.5 × 11 inches.</summary>
    Letter = 0,

    /// <summary>Legal, 8.5 × 14 inches.</summary>
    Legal = 1,

    /// <summary>A3, 297 × 420 millimetres.</summary>
    A3 = 2,

    /// <summary>A4, 210 × 297 millimetres.</summary>
    A4 = 3,

    /// <summary>A5, 148 × 210 millimetres.</summary>
    A5 = 4,
}

/// <summary>What is done about the formulas of a workbook (<c>--recalculate</c>).</summary>
public enum SheetsRecalculation
{
    /// <summary>
    /// A workbook with formulas that were saved without a result, or that does not say which Excel calculated
    /// them, as programs write it, is calculated, and so is one that asks for it. Any other prints the results
    /// Excel saved.
    /// </summary>
    Auto = 0,

    /// <summary>Nothing is calculated. A formula without a saved result prints empty.</summary>
    Off = 1,

    /// <summary>
    /// Every workbook is calculated. One with a formula that cannot be calculated as Excel does it is not
    /// converted, and the report of the <see cref="SheetsConversionException"/> names the formula.
    /// </summary>
    StrictV1 = 2,
}

/// <summary>
/// The options of one conversion. They are the options of the command <c>rendlio sheets convert</c>, with
/// the same defaults: a new instance prints every visible sheet of the workbook into one PDF.
/// </summary>
/// <remarks>
/// A value that is not allowed is refused when <see cref="SheetsConverter"/> is called, before the workbook
/// is read. The environment variables <c>RENDLIO_CULTURE</c> and <c>RENDLIO_FONTS_DIR</c> belong to the
/// command and are not read here.
/// </remarks>
/// <example>
/// <code>
/// var options = new SheetsConvertOptions { Sheets = ["Invoice"], Format = SheetsOutputFormat.PdfA };
/// SheetsConverter.Convert("invoice.xlsx", "invoice.pdf", options);
/// </code>
/// </example>
public sealed record SheetsConvertOptions
{
    /// <summary>What to write (<c>--format</c>).</summary>
    public SheetsOutputFormat Format { get; init; }

    /// <summary>
    /// The pages to write, such as <c>1-3,5</c> (<c>--pages</c>). <see langword="null"/> writes them all.
    /// </summary>
    public string? Pages { get; init; }

    /// <summary>
    /// The names of the sheets to print, spelled exactly as in the workbook (<c>--sheets</c>). A hidden sheet
    /// prints when it is named here. <see langword="null"/> prints every visible sheet. The pages always come
    /// in the order of the workbook.
    /// </summary>
    public IReadOnlyList<string>? Sheets { get; init; }

    /// <summary>
    /// Print only the sheet the workbook opens on (<c>--active-sheet</c>). It cannot be combined with
    /// <see cref="Sheets"/>.
    /// </summary>
    public bool ActiveSheetOnly { get; init; }

    /// <summary>
    /// Print areas that replace those of the workbook, each with the name of its sheet, such as
    /// <c>Summary!A1:H40</c> (<c>--range</c>). Several areas of one sheet print in the order given.
    /// </summary>
    public IReadOnlyList<string> PrintRanges { get; init; } = [];

    /// <summary>
    /// Write one document for each printed sheet, into a folder (<c>--split-sheets</c>). It needs a workbook
    /// that is read from a path, because the documents are named after it, and it cannot be combined with
    /// <see cref="Pages"/>.
    /// </summary>
    public bool SplitSheets { get; init; }

    /// <summary>
    /// The paper of a sheet that names none (<c>--default-paper</c>). A sheet that names its paper keeps it. A
    /// workbook that a program wrote often names none, and prints on <see cref="SheetsPaperSize.Letter"/> unless
    /// this says otherwise.
    /// </summary>
    public SheetsPaperSize DefaultPaper { get; init; }

    /// <summary>
    /// The resolution of PNG pages, from 96 to 600 (<c>--dpi</c>). The other formats do not use it.
    /// </summary>
    public int Dpi { get; init; } = Engine.ConvertOptions.DefaultDpi;

    /// <summary>
    /// The file names of PNG pages (<c>--png-pattern</c>). <c>{stem}</c> is the name of the workbook without
    /// its extension, <c>{page}</c> the number of the page and <c>{pages}</c> how many there are. A workbook
    /// that is read from a stream has no name, so its pattern does without <c>{stem}</c>.
    /// </summary>
    public string PngPattern { get; init; } = Engine.ConvertOptions.DefaultPngPattern;

    /// <summary>
    /// The title of the document (<c>--title</c>). <see langword="null"/> takes the name of the workbook
    /// without its extension, or no title for a workbook that is read from a stream.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// The language of month and day names in cells that do not state one, such as <c>de-CH</c>
    /// (<c>--culture</c>). <see langword="null"/> takes the one of <see cref="RegionalProfile"/>, or
    /// <c>en-US</c>. The culture of the running program is never used.
    /// </summary>
    public string? Culture { get; init; }

    /// <summary>
    /// The regional settings of the computer whose Excel is to be matched (<c>--regional-profile</c>): the name
    /// of a built-in profile such as <c>de-CH</c>, or the path of a profile file. <see langword="null"/> uses
    /// one fixed set, the same everywhere. The settings of the computer the program runs on are never read. A value
    /// that comes from outside the program can name any file; hand on only the names that are meant.
    /// </summary>
    public string? RegionalProfile { get; init; }

    /// <summary>
    /// Folders with fonts, searched in this order before the built-in fonts (<c>--fonts-dir</c>), and also for
    /// letters that no built-in font has, such as Chinese ones.
    /// </summary>
    public IReadOnlyList<string> FontDirectories { get; init; } = [];

    /// <summary>
    /// Search the fonts installed on this computer too, in the same way (<c>--use-system-fonts</c>). The same
    /// workbook can then look different on another computer.
    /// </summary>
    public bool UseSystemFonts { get; init; }

    /// <summary>
    /// Whether formulas are calculated (<c>--recalculate</c>). <c>TODAY</c> and <c>NOW</c> give
    /// <see cref="ReferenceDate"/>. With <c>RENDLIO_SANDBOX=1</c> nothing is, and
    /// <see cref="SheetsRecalculation.StrictV1"/> is refused.
    /// </summary>
    public SheetsRecalculation Recalculate { get; init; }

    /// <summary>
    /// The day that counts as today, for rules such as "last week" and for the date in a header or footer
    /// (<c>--reference-date</c>). <see langword="null"/> takes the current day in UTC. With
    /// <see cref="Deterministic"/> a header or footer prints 1 January 2000 instead.
    /// </summary>
    public DateOnly? ReferenceDate { get; init; }

    /// <summary>
    /// Give a PDF a fixed date, and an id made from the workbook and the options, so that the same workbook with
    /// the same options gives the same bytes (<c>--deterministic</c>). Set <see cref="ReferenceDate"/> as well
    /// when the bytes have to be the same on another day.
    /// </summary>
    public bool Deterministic { get; init; }

    /// <summary>
    /// How long the conversion may take, in whole seconds (<c>--timeout</c>). It counts from the moment the bytes
    /// of the workbook have been read. <see langword="null"/> takes the default of 300 seconds, or what
    /// <c>RENDLIO_TIMEOUT</c> says.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// The most memory the process may use while it converts, in megabytes (<c>--max-memory</c>). It counts the
    /// whole process and not this conversion alone, so in a server it has to leave room for the rest.
    /// <see langword="null"/> sets no limit, or takes what <c>RENDLIO_MAX_MEMORY</c> says.
    /// </summary>
    public int? MaxMemoryMegabytes { get; init; }
}
