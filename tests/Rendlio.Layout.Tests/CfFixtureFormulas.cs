using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.Layout.Tests;

/// <summary>
/// One committed cell's formula <em>text</em>, read out of the package a CF fixture is.
/// </summary>
/// <remarks>
/// <para><b>Out of the container, because the parse front does not carry it.</b> FS-01 §4.5 rule 1
/// records that a cell has a formula and deliberately drops the text with it — <c>CellValues</c>
/// builds every <see cref="Rendlio.Model.CellFormula"/> as
/// <c>new CellFormula(kind, hasCachedValue, null)</c>, and the record's own doc comment says why:
/// the text is "retained only when recalculation is requested (M4)", because "a million retained
/// strings buy nothing that renders". So <c>Cell.Formula.Text</c> is <see langword="null"/> for
/// every cell of every fixture in this tree at M1, and a test that needs to know which formula
/// Excel evaluated has exactly one honest source: the bytes.</para>
/// <para>The same deliberate route, and the same reason, as
/// <see cref="DefinedNameTodayFixtureTests"/>' own part reader and
/// <see cref="FixtureWorksheetOrderTests"/>: the subject is what the committed package
/// <em>states</em>, which FS-01 §2's role-located graph is under no obligation to preserve and the
/// model is under no obligation to carry.</para>
/// <para>The worksheet part is resolved through the <c>r:id</c> its <c>&lt;sheet&gt;</c> binds,
/// never by position — <c>CF/defined-name-today</c> states its two worksheet relationships in the
/// opposite order to its sheets, so a positional pairing here would read the other sheet's cells
/// and answer with a formula that parses, looks plausible and is the wrong one.</para>
/// </remarks>
internal static class CfFixtureFormulas
{
    /// <summary>The SpreadsheetML namespace a worksheet's cells are spelled in.</summary>
    private static readonly XNamespace Spreadsheet =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>The namespace a <c>&lt;sheet&gt;</c> spells its <c>r:id</c> in.</summary>
    private static readonly XNamespace Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>One committed cell's formula text.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="address">The cell's A1 address on that sheet.</param>
    /// <param name="sheetName">
    /// The sheet, for a fixture declaring more than one. Omitted takes the fixture's only worksheet
    /// relationship, under a guard that it is the only one — the same shape, and the same guard, as
    /// <see cref="CfRun.Of(string, ICfTwinMerge?, string, DateOnly?, string?, ICfExpressionEvaluator?)"/>.
    /// </param>
    /// <returns>
    /// The text of the cell's <c>&lt;f&gt;</c>, without the leading <c>=</c> Excel's UI shows and
    /// the file does not store — or <see langword="null"/> when that cell states none, which covers
    /// three different things on purpose: no cell at the address, a cell carrying a value and no
    /// formula, and a shared-formula <em>slave</em>, whose <c>&lt;f t="shared"/&gt;</c> is empty
    /// because its text lives on the master. A caller that means "the master's own text" asks for
    /// the master's address.
    /// </returns>
    internal static string? Formula(string fixture, string address, string? sheetName = null)
    {
        using ZipArchive archive = ZipFile.OpenRead(LayoutRepoPaths.FixtureInput(fixture));

        XElement worksheet = Part(archive, WorksheetPartName(archive, sheetName));

        return worksheet
            .Descendants(Spreadsheet + "c")
            .Where(cell => string.Equals((string?)cell.Attribute("r"), address, StringComparison.Ordinal))
            .Select(static cell => cell.Element(Spreadsheet + "f"))
            .OfType<XElement>()
            .Select(static formula => formula.Value)
            .Select(static text => text.Length == 0 ? null : text)
            .FirstOrDefault();
    }

    /// <summary>The part name of one sheet's worksheet, resolved through the relationship it binds.</summary>
    /// <param name="archive">The opened package.</param>
    /// <param name="sheetName">The sheet, or <see langword="null"/> for a one-worksheet fixture.</param>
    /// <returns>The part name, e.g. <c>xl/worksheets/sheet1.xml</c>.</returns>
    private static string WorksheetPartName(ZipArchive archive, string? sheetName)
    {
        List<(string Id, string Target)> worksheets =
        [
            .. Part(archive, "xl/_rels/workbook.xml.rels")
                .Elements()
                .Where(static element => ((string?)element.Attribute("Type"))
                    ?.EndsWith("/worksheet", StringComparison.Ordinal) is true)
                .Select(static element => (
                    Id: (string?)element.Attribute("Id") ?? string.Empty,
                    Target: (string?)element.Attribute("Target") ?? string.Empty)),
        ];

        string id = sheetName is null
            ? worksheets.ShouldHaveSingleItem().Id
            : Part(archive, "xl/workbook.xml")
                .Descendants(Spreadsheet + "sheet")
                .Where(element => string.Equals(
                    (string?)element.Attribute("name"), sheetName, StringComparison.Ordinal))
                .Select(static element => (string?)element.Attribute(Relationships + "id"))
                .OfType<string>()
                .ToList()
                .ShouldHaveSingleItem();

        string target = worksheets
            .Where(relationship => string.Equals(relationship.Id, id, StringComparison.Ordinal))
            .Select(static relationship => relationship.Target)
            .ToList()
            .ShouldHaveSingleItem();

        // Every save in this tree states the target relative to the workbook part's own folder,
        // which is `xl/`. An absolute one would start with a slash, and is rejected rather than
        // silently mis-joined — no committed fixture writes one, and a fixture that started to
        // should red here rather than be read from the wrong part.
        target.StartsWith('/').ShouldBeFalse(
            $"'{target}' is an absolute part target, which this reader does not resolve");

        return "xl/" + target;
    }

    /// <summary>One part of a package, parsed.</summary>
    /// <param name="archive">The opened package.</param>
    /// <param name="name">The part name.</param>
    /// <returns>Its root element.</returns>
    private static XElement Part(ZipArchive archive, string name)
    {
        ZipArchiveEntry entry = archive.GetEntry(name)
            ?? throw new InvalidOperationException($"the fixture carries no {name}");

        using Stream content = entry.Open();
        return XElement.Load(content);
    }
}
