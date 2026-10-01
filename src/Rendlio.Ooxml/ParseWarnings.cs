using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The FS-01 W1xxx codes the container layer can raise — file identity only (FS-01 §1.1).
/// FS-01 owns W1001–W1099; the SpreadsheetML parser adds the rest of that range as it lands,
/// so this is a partial view of the module table rather than the whole of it.
/// </summary>
public static class ParseWarnings
{
    /// <summary>Input carries no PK signature, so it is not a ZIP/OPC container (FS-01 §1.1 rule 3).</summary>
    public const string NotAZipArchive = "W1001";

    /// <summary>Input is an OLE compound file: encrypted OOXML, legacy <c>.xls</c>, or neither (FS-01 §1.1 rule 2).</summary>
    public const string OleCompoundFile = "W1002";

    /// <summary>FS-01 §1.1 detail for a container holding an <c>EncryptedPackage</c> stream.</summary>
    public const string EncryptedDetail =
        "password-protected workbook; Rendlio cannot open encrypted files — remove the password in Excel and retry";

    /// <summary>FS-01 §1.1 detail for a container holding a <c>Workbook</c> or <c>Book</c> stream.</summary>
    public const string LegacyWorkbookDetail = "legacy binary .xls workbook; save as .xlsx and retry";

    /// <summary>
    /// Detail used when neither stream name is found. FS-01 §1.1 names two refinements and
    /// requires W1002 for every CFB input, so an unrecognised CFB still reports W1002; this
    /// wording is the honest third branch of the same rule, not a third rule.
    /// </summary>
    public const string UnknownCompoundFileDetail =
        "not a recognised Excel compound file; Rendlio reads .xlsx and .xlsm only";

    /// <summary>The FS-01 warning-code rows for the two file-identity codes, verbatim.</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(NotAZipArchive, "Input is not a ZIP archive (missing PK signature)."),
        new(OleCompoundFile, "Input is an OLE compound file: {0}."),
    ]);
}
