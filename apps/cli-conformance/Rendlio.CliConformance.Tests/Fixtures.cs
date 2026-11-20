namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The fixture set of CONFORMANCE.md §2, by the names the table uses. Recipes and byte properties
/// are in <c>apps/cli-conformance/fixtures/README.md</c>; that they still hold is asserted by
/// <see cref="FixtureIntegrityTests"/>.
/// </summary>
internal static class Fixtures
{
    /// <summary>Valid xlsx, two sheets — T1, T2, T3, T11, T14.</summary>
    internal const string Valid = "valid.xlsx";

    /// <summary>Neither a ZIP nor a CFB container — T4.</summary>
    internal const string NotAZip = "notazip.xlsx";

    /// <summary>A CFB (OLE2) container, which is what an encrypted workbook is — T5.</summary>
    internal const string Encrypted = "encrypted.xlsx";

    /// <summary>A ZIP that is a word-processing package, not a workbook — T6.</summary>
    internal const string Renamed = "renamed.xlsx";

    /// <summary>An xlsm carrying <c>xl/vbaProject.bin</c> — T7, T12.</summary>
    internal const string Vba = "vba.xlsm";

    /// <summary>The sheet names <see cref="Valid"/> and <see cref="Vba"/> declare, in order.</summary>
    internal static readonly string[] ValidSheetNames = ["Summary", "Data"];

    /// <summary>
    /// A sheet name <see cref="Valid"/> does not declare — row T15's trigger. That it really is
    /// absent is asserted by <see cref="FixtureIntegrityTests"/>: a workbook that happened to carry
    /// it would leave T15 asserting the outcome of a perfectly ordinary run.
    /// </summary>
    internal const string UnknownSheetName = "NoSuchSheet";

    /// <summary>
    /// The one piece of cell text in <see cref="Valid"/>. Row T11 forbids cell content in any
    /// report string (ENG-12), and a sentinel is what makes that assertion non-vacuous: without
    /// distinctive text in the workbook, "no cell content leaked" is unprovable.
    /// </summary>
    internal const string CellSentinel = "SENTINEL-CELL-TEXT-MUST-NOT-LEAK";
}
