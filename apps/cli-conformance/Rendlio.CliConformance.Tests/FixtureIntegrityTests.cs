using System.IO.Compression;
using System.Xml;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The fixtures still carry the byte properties their rows depend on.
/// </summary>
/// <remarks>
/// A conformance row proves what its fixture is. If <c>notazip.xlsx</c> ever became a real ZIP,
/// row T4 would still be green — it would just be asserting exit 3 for a different reason, and the
/// "not-a-zip" class would have no coverage at all. Every property asserted here is one a row
/// silently depends on, so fixture rot is a failure rather than a change of meaning. This is also
/// the machine-readable half of <c>fixtures/README.md</c>.
/// </remarks>
[Trait("Row", "fixtures")]
public sealed class FixtureIntegrityTests
{
    private static readonly byte[] ZipLocalFileHeader = [0x50, 0x4B, 0x03, 0x04];

    /// <summary>The OLE2/CFB signature — what an Excel-encrypted workbook actually starts with.</summary>
    private static readonly byte[] CompoundFileHeader =
        [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    [Fact]
    public void Every_row_s_fixture_is_committed()
    {
        string[] required =
            [Fixtures.Valid, Fixtures.NotAZip, Fixtures.Encrypted, Fixtures.Renamed, Fixtures.Vba];

        foreach (string name in required)
        {
            File.Exists(Path.Combine(RepoPaths.Fixtures, name)).ShouldBeTrue(
                $"{name} is missing. An item merged without its conformance fixtures counts as not "
                + "implemented.");
        }

        // The other direction: an unreferenced fixture is either dead weight or a row nobody
        // wrote, and both are worth noticing while the set is five files long.
        Directory.EnumerateFiles(RepoPaths.Fixtures)
            .Select(Path.GetFileName)
            .Where(name => !string.Equals(name, "README.md", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBe([.. required.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void Valid_xlsx_is_a_zip_declaring_exactly_Summary_and_Data_with_no_vba()
    {
        Head(Fixtures.Valid, 4).ShouldBe(ZipLocalFileHeader);

        using ZipArchive zip = Open(Fixtures.Valid);
        zip.GetEntry("xl/workbook.xml").ShouldNotBeNull();
        zip.GetEntry("xl/vbaProject.bin").ShouldBeNull(
            "valid.xlsx must be the clean-file fixture; a VBA part would turn rows T1-T3, T11 and "
            + "T14 into exit-2 rows.");

        SheetNames(zip).ShouldBe(Fixtures.ValidSheetNames);

        // Row T15 points --sheets at this name and expects a refusal, so the fixture declaring it
        // would turn that row into an assertion about a successful two-sheet convert. Stated here
        // rather than left to be read out of the list above, which is where a regeneration would
        // change it.
        SheetNames(zip).ShouldNotContain(
            Fixtures.UnknownSheetName,
            $"'{Fixtures.UnknownSheetName}' is row T15's unknown name and valid.xlsx must not have "
            + "a sheet by that name.");
    }

    [Fact]
    public void Valid_xlsx_carries_the_cell_sentinel_row_T11_looks_for()
    {
        // Without the sentinel in the workbook, T11's "no cell content in any string" assertion
        // would hold for a report that leaked everything the workbook happened not to contain.
        using ZipArchive zip = Open(Fixtures.Valid);
        SharedStrings(zip).ShouldContain(Fixtures.CellSentinel, Case.Sensitive);
    }

    [Fact]
    public void Vba_xlsm_is_valid_xlsx_plus_a_vbaProject_part()
    {
        Head(Fixtures.Vba, 4).ShouldBe(ZipLocalFileHeader);

        using ZipArchive zip = Open(Fixtures.Vba);
        zip.GetEntry("xl/workbook.xml").ShouldNotBeNull();

        ZipArchiveEntry vba = zip.GetEntry("xl/vbaProject.bin").ShouldNotBeNull(
            "Rows T7 and T12 are triggered by the presence of this part.");
        vba.Length.ShouldBeGreaterThan(0);

        // Same sheet list as valid.xlsx, so T7/T12 differ from T1/T11 in exactly one property.
        SheetNames(zip).ShouldBe(Fixtures.ValidSheetNames);

        // And the same sentinel, for the same reason the valid.xlsx test gives: T12 runs T11's leak
        // check against this fixture ("as T11 plus the VBA entry"), and a regeneration that dropped
        // the string would leave that check unfailable with everything green.
        SharedStrings(zip).ShouldContain(Fixtures.CellSentinel, Case.Sensitive);
    }

    [Fact]
    public void Renamed_xlsx_is_a_zip_with_no_workbook_part()
    {
        // FS-16 §13 `play-renamed-zip`: it passes the API's magic check and fails in the engine.
        Head(Fixtures.Renamed, 4).ShouldBe(ZipLocalFileHeader);

        using ZipArchive zip = Open(Fixtures.Renamed);
        zip.GetEntry("xl/workbook.xml").ShouldBeNull();
        zip.GetEntry("word/document.xml").ShouldNotBeNull(
            "The row's fixture is described as docx bytes under an .xlsx name.");
    }

    [Fact]
    public void Encrypted_xlsx_opens_with_the_compound_file_signature()
    {
        Head(Fixtures.Encrypted, CompoundFileHeader.Length).ShouldBe(CompoundFileHeader);
    }

    [Fact]
    public void Notazip_xlsx_is_neither_a_zip_nor_a_compound_file()
    {
        byte[] head = Head(Fixtures.NotAZip, CompoundFileHeader.Length);

        head.Take(ZipLocalFileHeader.Length).ShouldNotBe(
            ZipLocalFileHeader,
            "notazip.xlsx is row T4's whole point: bytes no container check can accept.");
        head.ShouldNotBe(CompoundFileHeader);
    }

    private static byte[] Head(string fixture, int count)
    {
        byte[] bytes = File.ReadAllBytes(RepoPaths.Fixture(fixture));
        bytes.Length.ShouldBeGreaterThanOrEqualTo(count, fixture);
        return [.. bytes.Take(count)];
    }

    private static ZipArchive Open(string fixture) =>
        ZipFile.OpenRead(RepoPaths.Fixture(fixture));

    /// <summary>The raw text of <c>xl/sharedStrings.xml</c> — where a workbook's cell text lives.</summary>
    /// <param name="zip">An open fixture.</param>
    /// <returns>The part's text.</returns>
    private static string SharedStrings(ZipArchive zip)
    {
        ZipArchiveEntry strings = zip.GetEntry("xl/sharedStrings.xml").ShouldNotBeNull();

        using var reader = new StreamReader(strings.Open());
        return reader.ReadToEnd();
    }

    /// <summary>The sheet names <c>xl/workbook.xml</c> declares, in document order.</summary>
    private static string[] SheetNames(ZipArchive zip)
    {
        ZipArchiveEntry workbook = zip.GetEntry("xl/workbook.xml").ShouldNotBeNull();

        var names = new List<string>();
        using var reader = XmlReader.Create(
            workbook.Open(),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.LocalName, "sheet", StringComparison.Ordinal))
            {
                names.Add(reader.GetAttribute("name") ?? string.Empty);
            }
        }

        return [.. names];
    }
}
