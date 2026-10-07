namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// What the intake census decided a dataset file is. Only <see cref="Xlsx"/> and
/// <see cref="Xlsm"/> reach the parse battery; every other value is a skip bucket, and the
/// census prints all of them so a population is never quietly narrowed.
/// </summary>
internal enum FileClass
{
    /// <summary>A macro-free spreadsheet package: FS-13's <c>.xlsx</c> scope row.</summary>
    Xlsx,

    /// <summary>A macro-enabled spreadsheet package: FS-13's <c>.xlsm</c> scope row.</summary>
    Xlsm,

    /// <summary>
    /// An OLE2 / compound-file container — the BIFF <c>.xls</c> family, plus <c>.doc</c> and
    /// friends. Out of scope by FS-13's scope table, and refused by FS-01 §1.1 rule 2 anyway.
    /// </summary>
    Ole2,

    /// <summary>
    /// A ZIP container that carries no <c>xl/workbook.xml</c> entry name: a <c>.docx</c>,
    /// a <c>.pptx</c>, an ODF document, a JAR. Not a spreadsheet package.
    /// </summary>
    ZipNonSpreadsheet,

    /// <summary>An extension FS-13's scope table lists as out of scope (<c>.xlsb</c>, <c>.csv</c>, …).</summary>
    OutOfScopeExtension,

    /// <summary>Neither a ZIP nor an OLE2 container, and no in-scope extension to go on.</summary>
    UnknownBinary,

    /// <summary>
    /// No extension to go on, and too short to carry a container magic. A <em>named</em> short
    /// file is classified by its name instead — a three-byte <c>.xlsx</c> is a workbook claim the
    /// battery should refuse, not a file the census should quietly drop.
    /// </summary>
    Empty,

    /// <summary>
    /// The census could not read the file at all — it vanished between enumeration and open, or
    /// the OS refused. A fact about the machine, not about the dataset.
    /// </summary>
    Unreadable,

    /// <summary>
    /// Larger than <c>ResourceLimits.MaxFileSizeBytes</c>. FS-12 §3.1 step 1 refuses these after
    /// one stat call and before the file is opened, so the sweep does the same: the bytes are
    /// never read, which means the file is never sniffed either and no finer class is available.
    /// </summary>
    Oversize,
}
