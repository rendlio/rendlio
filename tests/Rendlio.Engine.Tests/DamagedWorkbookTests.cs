using System.Globalization;
using System.Text;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The promise FS-12 §3.1 step 8 makes to somebody who converts files from outside without looking:
/// a damaged workbook never ends as a success.
/// </summary>
public sealed class DamagedWorkbookTests
{
    private const string DamagedPart = "SEC/damaged-part";

    /// <summary>What every relationship type and <c>r:id</c> of an ordinary workbook begins with.</summary>
    private const string OrdinaryRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>What one byte is changed by: its lowest bit alone, and all of its bits.</summary>
    private static readonly byte[] Changes = [0x01, 0xFF];

    [Fact]
    public void A_workbook_with_one_changed_digit_is_printed_and_ends_with_exit_1()
    {
        string damaged = Path.Combine(RepoPaths.Fixture(DamagedPart), "input.xlsx");
        using ConversionRunResult run = ConversionRun.Run(path: damaged);

        run.Outcome.Failure.ShouldBeNull();
        run.Output.FileNames().ShouldBe([ConversionRun.DocumentName]);
        run.Report.PageCount.ShouldBe(1);
        run.Report.Result.ExitCode.ShouldBe(1);
        run.Report.Warnings
            .Where(static warning => warning.Severity != WarningSeverity.Info)
            .ShouldHaveSingleItem()
            .Code.ShouldBe(SecurityWarnings.DamagedPart);

        // The control: the same file with the digit put right is an ordinary success, so the byte is
        // the only thing the run above can have been about.
        byte[] bytes = File.ReadAllBytes(damaged);
        int digit = bytes.AsSpan().IndexOf("9234567"u8);
        bytes[digit] = (byte)'1';
        ExitCodeOf(bytes).ShouldBe(0);
    }

    [Fact]
    public void No_changed_byte_that_reaches_a_part_ends_as_a_success()
    {
        // Every byte of a small workbook, in the two ways a ZIP is written: with the sizes ahead of
        // the data, and with a data descriptor behind it. One part is read, compressed; one is read,
        // stored; one is printed from by nothing; and one has the padding that Excel writes.
        //
        // A run may still end with exit 0 where the byte says nothing about the workbook: who made
        // the ZIP entry, its file attributes, the bits left over in a compressed part's last byte.
        // What it may not do is end so while a part holds something else than its author wrote.
        byte[] sound = Workbook(OrdinaryRelationships);
        ExitCodeOf(sound).ShouldBe(0);
        string written = ContentsOf(sound);

        var missed = new List<string>();
        int quiet = 0;
        for (int at = 0; at < sound.Length; at++)
        {
            foreach (byte change in Changes)
            {
                byte[] damaged = [.. sound];
                damaged[at] ^= change;
                if (ExitCodeOf(damaged) != 0)
                {
                    continue;
                }

                quiet++;
                if (!string.Equals(ContentsOf(damaged), written, StringComparison.Ordinal))
                {
                    missed.Add(string.Create(CultureInfo.InvariantCulture, $"byte {at} ^ {change:X2}"));
                }
            }
        }

        missed.ShouldBeEmpty();

        // And the harmless ones are few: 8 bytes of an entry's directory record, the two of the
        // archive's comment length and a handful of left-over bits. Measured: 2.7 % of this file,
        // whose parts are tiny.
        quiet.ShouldBeLessThan(sound.Length * Changes.Length / 20);
    }

    [Fact]
    public void An_ordinary_workbook_behind_strict_relationships_is_printed()
    {
        // Excel 16.0.20625 opens this package and prints its page. Whether a workbook is strict is
        // for its root element to say, and this one says that it is not (FS-01 §2.3).
        using var folder = new OutputDirectory();
        string input = folder.PathTo("input.xlsx");
        File.WriteAllBytes(input, Workbook("http://purl.oclc.org/ooxml/officeDocument/relationships"));

        using ConversionRunResult run = ConversionRun.Run(path: input);

        run.Outcome.Failure.ShouldBeNull();
        run.Report.PageCount.ShouldBe(1);
        run.Report.Result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_workbook_in_the_strict_format_is_refused_for_that_and_not_for_an_empty_print_area()
    {
        // The parse reads no sheet of it (W1008, FS-01 §2.3), so every later question about sheets
        // has a misleading answer: "no sheet has printable content", or "no sheet named Data".
        foreach (string[]? sheets in new string[]?[] { null, ["Data"] })
        {
            using ConversionRunResult run = ConversionRun.Run(
                ConversionRun.Options(sheets: sheets),
                path: Path.Combine(RepoPaths.Fixture("PARSE/strict-namespace"), "input.xlsx"));

            StrictWorkbookException refusal = run.Outcome.Failure.ShouldBeOfType<StrictWorkbookException>();
            refusal.Remedy.ShouldContain(".xlsx");
            run.Output.FileNames().ShouldBeEmpty();
            run.Report.Result.ExitCode.ShouldBe(3);
            run.Report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(ParseWarnings.StrictNamespace);
        }
    }

    /// <summary>The exit code of a whole run over the bytes, up to and including MODEL.</summary>
    /// <remarks>
    /// The diagnose pipeline rather than a conversion: both make the same two stages out of one
    /// loader, no later stage reads the file, and a test that lays a page out for every byte takes a
    /// minute.
    /// </remarks>
    private static int ExitCodeOf(byte[] workbook) => ConversionEngine.Convert(
        new ConversionRequest
        {
            Input = new InputInfo(new string('0', 64), workbook.Length, "input.xlsx"),
            Mode = ReportMode.Diagnose,
            Options = ConversionRun.Options(),
        },
        WorkbookInspection.For(
            governor => GuardedPackage.Open(new MemoryStream(workbook, writable: false), governor),
            RecalcEngineSources.None),
        static _ => { }).ExitCode;

    /// <summary>Every part's name and content, or what stopped it from being read.</summary>
    private static string ContentsOf(byte[] workbook)
    {
        var contents = new StringBuilder();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(new MemoryStream(workbook, writable: false), governor);
        foreach (OpcPart part in package.Parts)
        {
            contents.Append(part.Name).Append('\n');
            try
            {
                using MemoryStream content = package.OpenPart(part);
                contents.Append(Encoding.UTF8.GetString(content.ToArray())).Append('\n');
            }
            catch (ContainerGuardException refusal)
            {
                contents.Append(refusal.Fault.Code).Append('\n');
            }
        }

        return contents.ToString();
    }

    /// <param name="types">What the relationship types of the package begin with.</param>
    private static byte[] Workbook(string types)
    {
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string package = "http://schemas.openxmlformats.org/package/2006";

        return ZipBuilder.Build(
            ZipEntrySpec.Text(
                "[Content_Types].xml",
                $"""<Types xmlns="{package}/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/></Types>""") with
            {
                LocalExtra = ZipEntrySpec.ExcelPadding(512),
            },
            ZipEntrySpec.Text(
                "_rels/.rels",
                $"""<Relationships xmlns="{package}/relationships"><Relationship Id="rId1" Type="{types}/officeDocument" Target="xl/workbook.xml"/><Relationship Id="rId2" Type="{types}/extended-properties" Target="docProps/app.xml"/></Relationships>"""),
            ZipEntrySpec.Text(
                "xl/workbook.xml",
                $"""<workbook xmlns="{main}" xmlns:r="{OrdinaryRelationships}"><sheets><sheet name="Data" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ZipEntrySpec.Text(
                "xl/_rels/workbook.xml.rels",
                $"""<Relationships xmlns="{package}/relationships"><Relationship Id="rId1" Type="{types}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""") with
            {
                UseDataDescriptor = true,
            },
            ZipEntrySpec.Text(
                "xl/worksheets/sheet1.xml",
                $"""<worksheet xmlns="{main}"><sheetData><row r="1"><c r="A1"><v>1234567</v></c></row></sheetData></worksheet>""",
                ZipMethod.Stored),
            ZipEntrySpec.Text("docProps/app.xml", "<Properties><Application>Rendlio</Application></Properties>") with
            {
                UseDataDescriptor = true,
            });
    }
}
