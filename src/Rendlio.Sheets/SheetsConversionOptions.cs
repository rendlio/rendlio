namespace Rendlio.Sheets;

/// <summary>
/// What a conversion writes. A file name never decides it; only this value does. A document called
/// <c>page.png</c> is a PDF unless <see cref="Png"/> is asked for.
/// </summary>
public enum SheetsOutputFormat
{
    /// <summary>One PDF 1.7 document.</summary>
    Pdf = 0,

    /// <summary>One PDF/A-2b document, for archiving.</summary>
    PdfA2b = 1,

    /// <summary>One PNG picture for every printed page, written into a folder.</summary>
    Png = 2,
}

/// <summary>A paper that <see cref="SheetsConversionOptions.DefaultPaper"/> can name.</summary>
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

/// <summary>What is done about the formulas of a workbook.</summary>
public enum SheetsRecalculation
{
    /// <summary>
    /// A workbook with formulas that were saved without a result, or that does not say which Excel calculated
    /// them, as programs write it, is calculated, and so is one that asks for it. Any other prints the results
    /// Excel saved. Where one formula cannot be calculated as Excel does it, none is: they all print with the results
    /// the file has, or empty, and the report names that one.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// No cell is calculated. A formula without a saved result prints empty. A formula that decides how a cell looks,
    /// in a conditional format, is still evaluated.
    /// </summary>
    Off = 1,

    /// <summary>
    /// Every workbook is calculated, also one that Excel saved and a program has changed since. One with a formula
    /// that cannot be calculated as Excel does it is not converted, and the report of the
    /// <see cref="SheetsConversionException"/> names the formula.
    /// </summary>
    Strict = 2,
}

/// <summary>
/// The options of one conversion. A new instance prints every visible sheet of the workbook into one PDF. It does
/// not change, so that one instance serves any number of conversions, also at the same time.
/// </summary>
/// <remarks>
/// <para>
/// They are the options of the command <c>rendlio sheets convert</c>, with the same defaults. The option of the
/// command stands in brackets at each of them.
/// </para>
/// <para>
/// A value that is not allowed is an <see cref="ArgumentException"/> of <see cref="SheetsConverter"/>, before the
/// workbook is read.
/// </para>
/// <para>
/// The environment variables that protect a server count here too: <c>RENDLIO_TIMEOUT</c>, those that begin with
/// <c>RENDLIO_MAX_</c>, and <c>RENDLIO_SANDBOX=1</c>, which refuses <see cref="FontDirectories"/>,
/// <see cref="UseSystemFonts"/> and <see cref="SheetsRecalculation.Strict"/>. Those that decide how a document
/// looks are read by the command alone.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = new SheetsConversionOptions { Sheets = ["Invoice"], Format = SheetsOutputFormat.PdfA2b };
/// SheetsConverter.Convert("invoice.xlsx", "invoice.pdf", options);
/// </code>
/// </example>
public sealed record SheetsConversionOptions
{
    /// <summary>What to write (<c>--format</c>).</summary>
    public SheetsOutputFormat Format { get; init; }

    /// <summary>
    /// The pages to write, such as <c>1-3,5</c> (<c>--pages</c>). <see langword="null"/> writes them all.
    /// </summary>
    public string? Pages { get; init; }

    /// <summary>
    /// The names of the sheets to print, spelled exactly as in the workbook (<c>--sheets</c>). A hidden sheet
    /// prints when it is named here. <see langword="null"/> prints every visible sheet, and an empty list is
    /// refused. The pages always come in the order of the workbook.
    /// </summary>
    public IReadOnlyList<string>? Sheets { get; init; }

    /// <summary>
    /// Print only the sheet the workbook opens on (<c>--active-sheet</c>). It cannot be combined with
    /// <see cref="Sheets"/>.
    /// </summary>
    public bool ActiveSheetOnly { get; init; }

    /// <summary>
    /// Print areas that replace those of the workbook, each with the name of its sheet, such as
    /// <c>Summary!A1:H40</c> or <c>'Profit and loss'!A1:H40</c> (<c>--range</c>). Several areas of one sheet print
    /// in the order given. A sheet that none of them names prints as the workbook has it.
    /// </summary>
    public IReadOnlyList<string> PrintAreas { get; init; } = [];

    /// <summary>
    /// Write one document for each printed sheet, into a folder (<c>--split-sheets</c>). The documents are named
    /// after the workbook, so it has to be read from a path. A stream on either side is refused, and so is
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
    /// The resolution of PNG pages in dots per inch, from 96 to 600 (<c>--dpi</c>). The other formats do not use
    /// it.
    /// </summary>
    public int Dpi { get; init; } = Engine.ConvertOptions.DefaultDpi;

    /// <summary>
    /// The file names of PNG pages (<c>--png-pattern</c>). <c>{stem}</c> is the name of the workbook without its
    /// extension, <c>{page}</c> the number of the page and <c>{pages}</c> how many there are. The default is
    /// <c>{stem}-{page}.png</c>. A workbook that is read from a stream has no name, so its pages need a pattern
    /// without <c>{stem}</c>. With <see cref="SplitSheets"/> it needs <c>{stem}</c>, which then stands for the name
    /// of each sheet's document. It is a file name and not a path: one with a slash, a backslash, a colon or a
    /// control character is refused. The other formats do not use it.
    /// </summary>
    public string PngFileNamePattern { get; init; } = Engine.ConvertOptions.DefaultPngPattern;

    /// <summary>
    /// The title of the document (<c>--title</c>). <see langword="null"/> takes the name of the workbook
    /// without its extension, or no title for a workbook that is read from a stream.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// The language of month and day names in cells that do not state one, such as <c>de-CH</c>
    /// (<c>--culture</c>). <see langword="null"/> takes the one of the regional profile, or <c>en-US</c>. The
    /// culture of the running program is never used. One that is not known is refused, and the message lists those
    /// that are.
    /// </summary>
    public string? Culture { get; init; }

    /// <summary>
    /// The regional settings of the computer whose Excel is to be matched, by the name of a built-in profile such
    /// as <c>de-CH</c> (<c>--regional-profile</c>). They decide how a date or an amount of money prints when Excel
    /// takes its format from the computer. <see langword="null"/> uses one fixed set, the same everywhere; the
    /// settings of the computer the program runs on are never read. A name that is not known is refused, and the
    /// message lists those that are.
    /// </summary>
    public string? RegionalProfile { get; init; }

    /// <summary>
    /// The path of a file with regional settings, for a computer that none of the built-in profiles describes
    /// (<c>--regional-profile</c> with a path). It cannot be combined with <see cref="RegionalProfile"/>.
    /// </summary>
    /// <remarks>
    /// <see href="https://github.com/rendlio/rendlio/blob/main/docs/public/regional-profiles.md"/> says what is in
    /// such a file.
    /// </remarks>
    public string? RegionalProfilePath { get; init; }

    /// <summary>
    /// Folders with fonts, searched in this order before the built-in fonts (<c>--fonts-dir</c>), and also for
    /// letters that no built-in font has, such as Chinese ones. A folder that does not exist is refused.
    /// </summary>
    public IReadOnlyList<string> FontDirectories { get; init; } = [];

    /// <summary>
    /// Search the fonts installed on this computer too, in the same way (<c>--use-system-fonts</c>). The same
    /// workbook can then look different on another computer.
    /// </summary>
    public bool UseSystemFonts { get; init; }

    /// <summary>
    /// Whether the formulas in cells are calculated (<c>--recalculate</c>). With <c>RENDLIO_SANDBOX=1</c> none is.
    /// </summary>
    public SheetsRecalculation Recalculate { get; init; }

    /// <summary>
    /// The day that counts as today: for <c>TODAY</c> and <c>NOW</c> where formulas are calculated, for rules such
    /// as "last week", and for the date in a header or footer (<c>--reference-date</c>). <see langword="null"/>
    /// takes the current day in UTC. With <see cref="Deterministic"/> a header or footer prints 1 January 2000
    /// instead.
    /// </summary>
    public DateOnly? ReferenceDate { get; init; }

    /// <summary>
    /// Give a PDF a fixed date, and an id made from the workbook and the options, so that the same workbook with
    /// the same options gives the same bytes (<c>--deterministic</c>). Set <see cref="ReferenceDate"/> as well
    /// when the bytes have to be the same on another day.
    /// </summary>
    public bool Deterministic { get; init; }

    /// <summary>
    /// How long the conversion may take, rounded up to whole seconds (<c>--timeout</c>). It counts from the moment
    /// the bytes of the workbook have been read, and ends the conversion with a
    /// <see cref="SheetsResourceLimitException"/>. <see langword="null"/> takes what <c>RENDLIO_TIMEOUT</c> says,
    /// else 300 seconds, or 60 with <c>RENDLIO_SANDBOX=1</c>.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// The most memory the process may use while it converts, in megabytes (<c>--max-memory</c>). Above it the
    /// conversion ends with a <see cref="SheetsResourceLimitException"/>. It counts the whole process and not this
    /// conversion alone, so in a server it has to leave room for the rest. <see langword="null"/> takes what
    /// <c>RENDLIO_MAX_MEMORY</c> says, else there is no limit.
    /// </summary>
    public int? MaxMemoryMegabytes { get; init; }
}
