using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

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
            .Where(static warning => warning.Severity != WarningSeverity.Info
                && warning.Code != TextWarnings.NoMetricCompatibleSubstitute)
            .ShouldHaveSingleItem()
            .Code.ShouldBe(SecurityWarnings.DamagedPart);

        // The control: the same file with the digit put right is an ordinary success, so the byte is
        // the only thing the run above can have been about.
        byte[] bytes = File.ReadAllBytes(damaged);
        int digit = bytes.AsSpan().IndexOf("9234567"u8);
        bytes[digit] = (byte)'1';
        ExitCodeOf(bytes).ShouldBe(0);
    }

    [Theory]
    [InlineData("IMG/anchored-pictures", "xl/media/image2.jpeg", "JFIF", "JFIG")]
    [InlineData("CHT/column-clustered-basic", "xl/charts/chart1.xml", "1200</c:v>", "9200</c:v>")]
    [InlineData("CHT/column-clustered-basic", "xl/theme/theme1.xml", "4472C4", "4472C5")]
    public void A_damaged_picture_or_chart_is_named_as_printed(
        string fixture,
        string part,
        string written,
        string changed)
    {
        // Pictures are read by another module than the XML parts, and charts at another moment than
        // the sheets. Were one of them read after step 8, the report would say that nothing is
        // printed from a part that is on the page.
        byte[] workbook = File.ReadAllBytes(Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));

        // The parts of a committed workbook are stored, so a part stands in the file as it is.
        byte[] content = ContentOf(workbook, part);
        int at = workbook.AsSpan().IndexOf(content);
        int within = content.AsSpan().IndexOf(Encoding.ASCII.GetBytes(written));
        within.ShouldBeGreaterThanOrEqualTo(0);
        Encoding.ASCII.GetBytes(changed).CopyTo(workbook, at + within);

        using var folder = new OutputDirectory();
        string input = folder.PathTo("input.xlsx");
        File.WriteAllBytes(input, workbook);
        using ConversionRunResult run = ConversionRun.Run(path: input);

        run.Outcome.Failure.ShouldBeNull();
        run.Output.FileNames().ShouldBe([ConversionRun.DocumentName]);
        run.Report.Result.ExitCode.ShouldBeInRange(1, 2);
        run.Report.Warnings
            .Where(static warning => warning.Code == SecurityWarnings.DamagedPart)
            .ShouldHaveSingleItem()
            .Message.ShouldBe(
                $"Damaged part '{part}': its content does not match its checksum; what is printed from it may be wrong.");
    }

    [Fact]
    public void A_print_area_for_the_whole_workbook_that_cannot_be_read_changes_neither_page_nor_exit_code()
    {
        // The other half of the promise: a file that prints as its author saw it is a success. Excel
        // applies such a name to no sheet (FS-01 §4.6), so the two display lists are one.
        const string ordinary = """<definedName name="TaxRate">0.19</definedName>""";
        const string unreadable =
            """<definedName name="_xlnm.Print_Area">OFFSET(Report!$A$1,0,0,2,2)</definedName>""";
        byte[] workbook = File.ReadAllBytes(
            Path.Combine(RepoPaths.Fixture("PARSE/plain-excel-exit-0"), "input.xlsx"));

        using ConversionRunResult before = Convert(workbook, ordinary, ordinary);
        using ConversionRunResult after = Convert(workbook, ordinary, unreadable);

        after.Report.Result.ExitCode.ShouldBe(0);
        after.Report.PageCount.ShouldBe(1);
        DisplayList(after).ShouldBe(DisplayList(before));

        static ConversionRunResult Convert(byte[] workbook, string from, string to)
        {
            using var folder = new OutputDirectory();
            string input = folder.PathTo("input.xlsx");
            File.WriteAllBytes(input, WithWorkbookPart(workbook, from, to));
            return ConversionRun.Run(emitIr: true, path: input);
        }
    }

    [Fact]
    public void A_workbook_packed_as_EPPlus_4_packs_it_prints_as_the_ordinary_one_does()
    {
        // Every part of what EPPlus 4.5.3.3 writes has a data descriptor behind its data and the same
        // three values ahead of it.
        byte[] ordinary = File.ReadAllBytes(
            Path.Combine(RepoPaths.Fixture("PARSE/plain-excel-exit-0"), "input.xlsx"));
        using var archive = new ZipArchive(new MemoryStream(ordinary, writable: false));
        ZipEntrySpec[] streamed =
        [
            .. archive.Entries.Select(entry =>
                new ZipEntrySpec(entry.FullName, ContentOf(ordinary, entry.FullName)) { UseDataDescriptor = true }),
        ];

        using var folder = new OutputDirectory();
        string expected = folder.PathTo("ordinary.xlsx");
        string input = folder.PathTo("input.xlsx");
        File.WriteAllBytes(expected, ordinary);
        File.WriteAllBytes(input, WithValuesAhead(ZipBuilder.Build(streamed), streamed.Length));

        using ConversionRunResult before = ConversionRun.Run(emitIr: true, path: expected);
        using ConversionRunResult after = ConversionRun.Run(emitIr: true, path: input);

        after.Report.Result.ExitCode.ShouldBe(0);
        after.Report.PageCount.ShouldBe(1);
        DisplayList(after).ShouldBe(DisplayList(before));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_changed_byte_that_reaches_a_part_ends_as_a_success(bool valuesAhead)
    {
        // Every byte of a small workbook, in the two ways a ZIP is written: with the sizes ahead of
        // the data, and with a data descriptor behind it, whose values stand ahead of the data too
        // where EPPlus 4 wrote it. One part is read, compressed; one is read, stored; one is printed
        // from by nothing; and one has the padding that Excel writes.
        //
        // A run may still end with exit 0 where the byte says nothing about the workbook: who made
        // the ZIP entry, its file attributes, the bits left over in a compressed part's last byte.
        // What it may not do is end so while a part holds something else than its author wrote.
        byte[] sound = Workbook(OrdinaryRelationships);
        if (valuesAhead)
        {
            sound = WithValuesAhead(sound, streamedParts: 2);
        }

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

    /// <summary>The display list of a run: all of it but "meta", where the checksum of the input stands.</summary>
    private static string DisplayList(ConversionRunResult run)
    {
        JsonObject ir = JsonNode.Parse(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)))!.AsObject();
        ir.Remove("meta").ShouldBeTrue();
        return ir.ToJsonString();
    }

    /// <summary>
    /// The same package, where every part with a data descriptor states its checksum and both sizes in
    /// its local header as well.
    /// </summary>
    /// <param name="workbook">The package.</param>
    /// <param name="streamedParts">How many parts have a data descriptor.</param>
    private static byte[] WithValuesAhead(byte[] workbook, int streamedParts)
    {
        byte[] stated = [.. workbook];
        ReadOnlySpan<byte> end = workbook.AsSpan(workbook.AsSpan().LastIndexOf("PK\u0005\u0006"u8));
        int record = BinaryPrimitives.ReadInt32LittleEndian(end[16..]);
        int changed = 0;
        for (int left = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]); left > 0; left--)
        {
            ReadOnlySpan<byte> entry = workbook.AsSpan(record);
            if ((entry[8] & 0x08) != 0)
            {
                int local = BinaryPrimitives.ReadInt32LittleEndian(entry[42..]);
                entry.Slice(16, 12).CopyTo(stated.AsSpan(local + 14));
                changed++;
            }

            record += 46
                + BinaryPrimitives.ReadUInt16LittleEndian(entry[28..])
                + BinaryPrimitives.ReadUInt16LittleEndian(entry[30..])
                + BinaryPrimitives.ReadUInt16LittleEndian(entry[32..]);
        }

        changed.ShouldBe(streamedParts);
        return stated;
    }

    /// <summary>One part's content, as the platform's own ZIP reader gives it.</summary>
    private static byte[] ContentOf(byte[] workbook, string part)
    {
        using var archive = new ZipArchive(new MemoryStream(workbook, writable: false));
        using Stream source = archive.GetEntry(part).ShouldNotBeNull(part).Open();
        using var content = new MemoryStream();
        source.CopyTo(content);
        return content.ToArray();
    }

    /// <summary>The same package, written again with one piece of <c>xl/workbook.xml</c> replaced.</summary>
    private static byte[] WithWorkbookPart(byte[] workbook, string from, string to)
    {
        using var archive = new ZipArchive(new MemoryStream(workbook, writable: false));
        var entries = new List<ZipEntrySpec>();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            byte[] content = ContentOf(workbook, entry.FullName);
            if (entry.FullName == "xl/workbook.xml")
            {
                string text = Encoding.UTF8.GetString(content);
                text.ShouldContain(from);
                content = Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal));
            }

            entries.Add(new ZipEntrySpec(entry.FullName, content));
        }

        return ZipBuilder.BuildStored(entries);
    }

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
                $"""<workbook xmlns="{main}" xmlns:r="{OrdinaryRelationships}"><workbookPr defaultThemeVersion="166925"/><sheets><sheet name="Data" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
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
