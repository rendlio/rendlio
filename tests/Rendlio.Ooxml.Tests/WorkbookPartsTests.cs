using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="WorkbookReader.ReadWithParts"/> — which part each sheet's <c>r:id</c> addressed.
/// </summary>
/// <remarks>
/// FS-01 §4.1 gives the model no member for that relationship (the gap FS-01 <b>OPEN-22</b> carries
/// for the drawing rels), so a caller that needs to hand <see cref="WorksheetReader.Read"/> the
/// right part had to pair sheets with worksheet parts by position — right for every workbook whose
/// two orders happen to agree, and silently wrong for one whose do not. The package below is one
/// whose do not.
/// </remarks>
public sealed class WorkbookPartsTests
{
    [Fact]
    public void The_map_is_keyed_on_the_relationship_and_not_on_a_position()
    {
        // Sheet 0 addresses rId2 and sheet 1 addresses rId1, while the relationships list them the
        // other way round. Pairing by position binds each sheet to the other's part.
        using var stream = new MemoryStream(Crossed(), writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(GuardedRun.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);

        WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, report);

        read.Workbook.Sheets.Select(static sheet => sheet.Name).ShouldBe(["First", "Second"]);
        read.SheetParts[0].Name.ShouldBe("xl/worksheets/sheet2.xml");
        read.SheetParts[1].Name.ShouldBe("xl/worksheets/sheet1.xml");
    }

    [Fact]
    public void The_map_covers_every_sheet_the_model_carries()
    {
        using var stream = new MemoryStream(Crossed(), writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(GuardedRun.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);

        WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, report);

        foreach (Sheet sheet in read.Workbook.Sheets)
        {
            read.SheetParts.ContainsKey(sheet.Index).ShouldBeTrue(sheet.Name);
        }
    }

    [Fact]
    public void Read_returns_the_same_model_the_overload_does()
    {
        // One reader, two surfaces: Read is ReadWithParts' model, so nothing can drift between
        // what a caller sees with the map and what it sees without.
        using var withParts = new MemoryStream(Crossed(), writable: false);
        using ResourceGovernor first = GuardedRun.Governor();
        using var firstPackage = GuardedPackage.Open(withParts, first);
        var firstReport = new ReportBuilder(GuardedRun.Messages);
        WorkbookModel mapped = WorkbookReader
            .ReadWithParts(firstPackage, OpcPartGraph.Build(firstPackage, first, firstReport), first, firstReport)
            .Workbook;

        using var plain = new MemoryStream(Crossed(), writable: false);
        using ResourceGovernor second = GuardedRun.Governor();
        using var secondPackage = GuardedPackage.Open(plain, second);
        var secondReport = new ReportBuilder(GuardedRun.Messages);
        WorkbookModel direct = WorkbookReader.Read(
            secondPackage,
            OpcPartGraph.Build(secondPackage, second, secondReport),
            second,
            secondReport);

        direct.Sheets.Select(static sheet => (sheet.Index, sheet.Name))
            .ShouldBe([.. mapped.Sheets.Select(static sheet => (sheet.Index, sheet.Name))]);
    }

    /// <summary>
    /// A two-sheet package whose <c>sheets</c> order and worksheet-relationship order disagree.
    /// </summary>
    private static byte[] Crossed() => TestPackage.WithWorkbookBody(
        """<sheets><sheet name="First" sheetId="1" r:id="rId2"/><sheet name="Second" sheetId="2" r:id="rId1"/></sheets>""",
        [
            Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
            Rel.Office("rId2", "worksheet", "worksheets/sheet2.xml"),
        ],
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
        ("xl/worksheets/sheet2.xml", TestPackage.Worksheet()));
}
