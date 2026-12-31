using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-03 §11 through the command line, over <c>LAY/hf-letterhead</c>: the logos of the headers and footers are
/// in the document, which header a page takes when only some sheets or some pages are printed, and what both
/// verbs say of a logo that is not drawn.
/// </summary>
/// <remarks>
/// <c>HeaderFooterExcelFixtureTests</c> holds the place of every text and picture to Excel's own page, and hands
/// the layout its pictures itself. Here they come the way a user's do: read from the drawing part of the sheet,
/// admitted as an image, laid out and written.
/// </remarks>
public sealed class HeaderFooterCliTests
{
    private const string Prefix = "rendlio-headers-";

    /// <summary>FS-10 §4 row 2: written, and something of the workbook is missing.</summary>
    private const int UnsupportedContent = 2;

    private static string Input => SheetExportFixtureRegeneration.FixtureFile("LAY/hf-letterhead", "input.xlsx");

    [Fact]
    public void A_letterhead_is_printed_with_its_logos_and_nothing_is_missing()
    {
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(Input, output);

        run.ExitCode.ShouldBe(0, run.Diagnostics);
        output.ShouldBeADocument();
        Encoding.Latin1.GetString(File.ReadAllBytes(output.Path)).ShouldContain("/Subtype/Image");

        // The logo of the first page's header, of the second one's footer, and two each on the sheets Half and Under.
        Pages(output).Select(static ops => ops.Count(static op => Kind(op) == "image"))
            .ShouldBe([1, 1, 0, 0, 0, 0, 0, 2, 0, 0, 2]);
        Lost(Read(output.ReportPath)).ShouldBeEmpty();
    }

    // The place of a page is counted over the sheets that are printed, so a sheet printed alone begins with its own
    // first header, though its pages are numbered from 10 on. A choice of pages is made after the headers are.
    [Theory]
    [InlineData("--sheets", "Offer", "first of its sheet|even 11|odd 12")]
    [InlineData("--sheets", "Offer,Unaligned", "first of its sheet|even 11|odd 12|L C R")]
    [InlineData("--sheets", "Letter,Offer", "Letterhead & co Page 1 of 5|Page 2 of 5|odd 10|even 11|odd 12")]
    [InlineData("--pages", "4-5", "even 11|odd 12")]
    [InlineData("--pages", "1,3", "Letterhead & co Page 1 of 11|odd 10")]
    public void A_print_of_a_part_of_the_workbook_has_the_headers_of_that_print(string option, string value, string expected)
    {
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(Input, output, option, value);

        run.ExitCode.ShouldBe(0, run.Diagnostics);
        Pages(output).Select(Header).ShouldBe(expected.Split('|'));
    }

    [Fact]
    public void A_logo_that_is_a_metafile_leaves_its_room_and_both_verbs_name_it()
    {
        // The kind of an image is what the package declares it as.
        using var workbook = new ScratchWorkbook(Edited(
            File.ReadAllBytes(Input),
            "[Content_Types].xml",
            "ContentType=\"image/png\"",
            "ContentType=\"image/x-emf\""));
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(workbook.Path, output);

        run.ExitCode.ShouldBe(UnsupportedContent, run.Diagnostics);
        output.ShouldBeADocument();
        JsonArray[] pages = Pages(output);
        pages.SelectMany(static ops => ops).Count(static op => Kind(op) == "image").ShouldBe(0);
        Header(pages[0]).ShouldBe("Letterhead & co Page 1 of 11");

        using var diagnosed = new DocumentOutput(Prefix);
        CliRun.Of(["sheets", CliGrammar.Diagnose, workbook.Path, CliGrammar.ReportOption, diagnosed.ReportPath])
            .ExitCode.ShouldBe(UnsupportedContent);

        string[] places = ["Half!CF", "Half!LH", "Letter!LHFIRST", "Letter!RF", "Under!CF", "Under!CH"];
        Lost(Read(output.ReportPath)).ShouldBe(places, ignoreOrder: true);
        Lost(Read(diagnosed.ReportPath)).ShouldBe(places, ignoreOrder: true);
    }

    private static CliRun Convert(string input, DocumentOutput output, params string[] options) =>
        CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            input,
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            output.ReportPath,
            CliGrammar.EmitIrOption,
            output.IrPath,
            .. options,
        ]);

    /// <summary>The ops of every page.</summary>
    private static JsonArray[] Pages(DocumentOutput output) =>
        [.. Read(output.IrPath)["pages"]!.AsArray().Select(static page => page!["ops"]!.AsArray())];

    /// <summary>The texts of a page's header, which lie on the white paper and under the sheet (§12).</summary>
    private static string Header(JsonArray ops) =>
        string.Join(' ', ops
            .TakeWhile(static op => Kind(op) != "save")
            .Where(static op => Kind(op) == "text")
            .Select(static op => op!["unicode"]!.GetValue<string>()));

    private static string Kind(JsonNode? op) => op!["op"]!.GetValue<string>();

    /// <summary>Where the report says that a picture of a header or footer is missing.</summary>
    private static string[] Lost(JsonNode report) =>
    [
        .. report["warnings"]!.AsArray()
            .Where(static warning => warning!["code"]!.GetValue<string>() == "W3008")
            .Select(static warning => warning!["location"]!)
            .Select(static at => $"{at["sheet"]!.GetValue<string>()}!{at["objectId"]!.GetValue<string>()}"),
    ];

    private static JsonNode Read(string path) =>
        JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidOperationException($"{path} is not JSON.");

    /// <summary>The package with every <paramref name="old"/> of one part replaced; the part must hold one.</summary>
    private static byte[] Edited(byte[] package, string part, string old, string replacement)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        stream.Position = 0;

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry(part)
                ?? throw new InvalidOperationException($"the fixture has no {part}");

            string text;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                text = reader.ReadToEnd();
            }

            string edited = text.Replace(old, replacement, StringComparison.Ordinal);
            edited.ShouldNotBe(text, $"the fixture's {part} has nothing to replace");

            entry.Delete();
            using var writer = new StreamWriter(
                archive.CreateEntry(part).Open(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write(edited);
        }

        return stream.ToArray();
    }

    /// <summary>A changed workbook on disk, in a folder of its own.</summary>
    private sealed class ScratchWorkbook : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory(Prefix).FullName;

        internal ScratchWorkbook(byte[] bytes)
        {
            File.WriteAllBytes(Path, bytes);
        }

        internal string Path => System.IO.Path.Combine(_directory, "input.xlsx");

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }
}
