using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/REC/format-eval-rules</c>, for the half that needs no formula library: the list
/// that holds what Excel paints is a list of the workbook's own rules.
/// </summary>
/// <remarks>
/// The comparison with Excel is the native lane's (<c>FormatEvalRulesTests</c>). It walks the list,
/// so a rule missing from it would be compared with nothing, and nobody would see that.
/// </remarks>
public sealed class FormatEvalRulesFixtureTests
{
    private const string Fixture = "REC/format-eval-rules";

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    [Fact]
    public void The_list_of_what_Excel_paints_is_the_workbooks_rules_in_order()
    {
        string directory = RepoPaths.Fixture(Fixture);
        string[] listed =
        [
            .. File.ReadLines(Path.Combine(directory, "rules.tsv"))
                .Select(static line => line[..line.LastIndexOf('\t')]),
        ];

        // Off the package and not off the model, which holds a formula that is one cell or one number
        // as that and not as its text.
        using ZipArchive package = ZipFile.OpenRead(Path.Combine(directory, "input.xlsx"));
        string[] stated =
        [
            .. Part("workbook.xml").Descendants(Main + "sheet").SelectMany((sheet, index) =>
                Part("worksheets/sheet" + (index + 1).ToString(CultureInfo.InvariantCulture) + ".xml")
                    .Descendants(Main + "conditionalFormatting")
                    .Select(block => string.Join(
                        '\t',
                        (string)sheet.Attribute("name")!,
                        (string)block.Attribute("sqref")!,
                        block.Descendants(Main + "formula").Single().Value))),
        ];

        stated.Zip(listed).Where(static pair => pair.First != pair.Second).ShouldBeEmpty();
        (stated.Length, listed.Length).ShouldBe((673, 673));

        // And every one of them was read off Excel: the generator leaves a question mark.
        File.ReadAllText(Path.Combine(directory, "rules.tsv")).ShouldNotContain("\t?\n");

        XDocument Part(string name)
        {
            using Stream part = package.GetEntry("xl/" + name).ShouldNotBeNull().Open();
            return XDocument.Load(part);
        }
    }
}
