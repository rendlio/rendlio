using System.IO.Compression;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Half of a surrogate pair in a workbook, written as the escape <c>_xD800_</c>: a cell or a header may
/// hold one, and a run that also writes the layout (<c>--emit-ir</c>) ends as the run without it does.
/// </summary>
public sealed class EmitIrHalfSurrogateTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("rendlio-half-pair-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_cell_with_half_a_surrogate_pair_is_converted_with_the_layout_beside_it()
    {
        byte[] ir = ConvertedAlikeWithAndWithoutTheLayout("S_xD800_1", header: "H");

        IrJson.ReadUtf8(ir).Pages
            .SelectMany(static page => page.Ops)
            .OfType<IrTextOp>()
            .Any(static run => run.Unicode.Contains('\uD800', StringComparison.Ordinal))
            .ShouldBeTrue("the layout carries the text of the cell as the workbook has it, not another one.");
    }

    [Fact]
    public void A_header_with_half_a_surrogate_pair_is_converted_with_the_layout_beside_it() =>
        ConvertedAlikeWithAndWithoutTheLayout("S", header: "&amp;L_xD800_ and _xDC00_&amp;Ca&amp;_xD800_b");

    /// <summary>Converts one workbook twice, and gives back the layout the second run wrote.</summary>
    private byte[] ConvertedAlikeWithAndWithoutTheLayout(string cell, string header)
    {
        string input = Workbook(cell, header);
        string alone = Path.Combine(_directory, "alone.pdf");
        string beside = Path.Combine(_directory, "beside.pdf");
        string layout = Path.Combine(_directory, "beside.ir.json");

        CliRun without = Convert(input, alone);
        CliRun with = Convert(input, beside, CliGrammar.EmitIrOption, layout);

        // 0, or 1 where the half is drawn as the placeholder of a missing character and the report says so.
        without.ExitCode.ShouldBeInRange(0, 1, without.Diagnostics);
        with.ExitCode.ShouldBe(without.ExitCode, with.Diagnostics);
        File.ReadAllBytes(beside).ShouldBe(File.ReadAllBytes(alone));
        return File.ReadAllBytes(layout);
    }

    private static CliRun Convert(string input, string output, params string[] more) => CliRun.Of(
        ["sheets", CliGrammar.Convert, input, CliGrammar.ShortOutputOption, output, CliGrammar.DeterministicOption, .. more]);

    /// <summary><c>PARSE/plain-excel-exit-0</c> with a text in its first cell and a header.</summary>
    private string Workbook(string cell, string header)
    {
        const string part = "xl/worksheets/sheet1.xml";
        const string number = "<c r=\"A1\"><v>42</v></c>";
        const string end = "</dataValidations>";

        string path = Path.Combine(_directory, "input.xlsx");
        File.Copy(CliTestPaths.FixtureInput("PARSE/plain-excel-exit-0"), path);

        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update);
        ZipArchiveEntry entry = package.GetEntry(part).ShouldNotBeNull();
        string xml;
        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
        {
            xml = reader.ReadToEnd();
        }

        xml.ShouldContain(number, Case.Sensitive, "the fixture is no longer the one this edits.");
        xml.ShouldContain(end, Case.Sensitive, "the fixture is no longer the one this edits.");
        entry.Delete();
        using var writer = new StreamWriter(
            package.CreateEntry(part).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(xml
            .Replace(number, $"<c r=\"A1\" t=\"inlineStr\"><is><t>{cell}</t></is></c>", StringComparison.Ordinal)
            .Replace(end, $"{end}<headerFooter><oddHeader>{header}</oddHeader></headerFooter>", StringComparison.Ordinal));
        return path;
    }
}
