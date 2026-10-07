using System.Text;

namespace ZooSweep.Tests;

/// <summary>
/// AT-01..AT-05 of <c>tools/zoo-sweep/README.md</c> §7 — the intake census: which files reach the
/// battery, which are skipped, and into which bucket.
/// </summary>
public sealed class CensusTests
{
    /// <summary>An OLE2 / compound-file header, which is what a real <c>.xls</c> starts with.</summary>
    private static readonly byte[] Ole2 =
        [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00, 0x00, 0x00, 0x00];

    [Fact]
    public void AT01_A_named_xlsx_and_xlsm_are_in_scope_and_everything_else_named_is_not()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx")
            // A named file is taken at its name (DatasetCensus.Classify), so what makes this row
            // .xlsm is the extension the dataset gave it and not what the bytes carry.
            .WithFixture("PARSE/detect-only-parts", "input.xlsx", "b.xlsm")
            .WithBytes("c.xls", Ole2)
            .WithText("d.csv", "a,b,c\n")
            .WithText("e.txt", "notes");

        SweepRun run = dataset.Sweep();

        run.Stdout.ShouldContain("2 parsed of 5 enumerated");
        Census(run, "Xlsx").ShouldBe(1);
        Census(run, "Xlsm").ShouldBe(1);
        Census(run, "OutOfScopeExtension").ShouldBe(3);
    }

    [Fact]
    public void AT02_An_extensionless_file_is_sniffed_rather_than_skipped()
    {
        // The entire FUSE half of this tool rests on this: cc-binaries is 249 376 files named by
        // GUID with no extension, so an extension-only filter would sweep exactly nothing.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "0ba21114-298f-4787-840b-2bf313f7e46a")
            .WithBytes("25401149-02fa-402e-94f4-c660bcf386b6", Ole2);

        SweepRun run = dataset.Sweep();

        Census(run, "Xlsx").ShouldBe(1);
        Census(run, "Ole2").ShouldBe(1);
        run.Field("0ba21114-298f-4787-840b-2bf313f7e46a", "kind").ShouldBe("ParseOk");
    }

    [Fact]
    public void AT03_A_zip_that_is_not_a_spreadsheet_package_is_skipped_before_the_battery()
    {
        // A .docx, a .pptx or a JAR in a web crawl is a ZIP with no xl/workbook.xml. Handing it to
        // the parse would fill the Refused bucket with files that were never workbooks.
        using TestDataset dataset = TestDataset.Empty()
            .WithBytes("zip-no-workbook", Zip("word/document.xml"))
            .WithBytes("zip-with-workbook", Zip("xl/workbook.xml"));

        SweepRun run = dataset.Sweep();

        Census(run, "ZipNonSpreadsheet").ShouldBe(1);
        Census(run, "Xlsx").ShouldBe(1);
    }

    [Fact]
    public void AT04_A_macro_project_makes_a_sniffed_package_xlsm()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithBytes("macro", Zip("xl/workbook.xml", "xl/vbaProject.bin"))
            .WithBytes("plain", Zip("xl/workbook.xml"));

        SweepRun run = dataset.Sweep();

        Census(run, "Xlsm").ShouldBe(1);
        Census(run, "Xlsx").ShouldBe(1);
    }

    [Fact]
    public void AT05_Short_and_unrecognised_files_land_in_their_own_buckets()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithBytes("tiny", [0x01, 0x02])
            .WithBytes("noise", Encoding.ASCII.GetBytes("this is not a container at all"));

        SweepRun run = dataset.Sweep();

        Census(run, "Empty").ShouldBe(1);
        Census(run, "UnknownBinary").ShouldBe(1);
        run.Stdout.ShouldContain("0 parsed of 2 enumerated");
    }

    [Fact]
    public void AT06_The_extension_tally_names_every_extension_including_the_absent_one()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithText("a.txt", "x")
            .WithText("b.txt", "y")
            .WithBytes("c", [0x01]);

        SweepRun run = dataset.Sweep();

        run.Aggregate.ShouldContain("| `.txt` | 2 |");
        run.Aggregate.ShouldContain("| `(none)` | 1 |");
    }

    [Fact]
    public void AT07_The_class_census_accounts_for_every_considered_file()
    {
        // The census table is the tool's claim about what it looked at. If it does not sum to the
        // considered count, some file left the run through a path nobody wrote down.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx")
            .WithFixture("PARSE/strict-namespace", "input.xlsx", "b.xlsx")
            .WithBytes("c.xls", Ole2)
            .WithBytes("d", [0x01])
            .WithText("e.csv", "1");

        SweepRun run = dataset.Sweep();

        Total(run).ShouldBe(5);
    }

    /// <summary>The class census's count for one bucket, read back out of the aggregate.</summary>
    private static int Census(SweepRun run, string className)
    {
        string marker = "| `" + className + "` | ";
        int at = run.Aggregate.IndexOf(marker, StringComparison.Ordinal);
        at.ShouldBeGreaterThanOrEqualTo(0, $"the census has no '{className}' row:\n{run.Aggregate}");
        string rest = run.Aggregate[(at + marker.Length)..];
        return int.Parse(rest[..rest.IndexOf(' ', StringComparison.Ordinal)], Culture);
    }

    private static int Total(SweepRun run) =>
        Enum.GetNames<Rendlio.Tools.ZooSweep.FileClass>().Sum(name => Census(run, name));

    private static System.Globalization.CultureInfo Culture => System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>
    /// The smallest ZIP the census has to classify: stored (method 0) empty entries with the given
    /// names. Written by hand rather than with <c>ZipArchive</c> so the bytes the census sniffs are
    /// the bytes this test wrote, and so the suite stays honest about what it is exercising — the
    /// two-byte magic and a literal entry-name search, nothing more.
    /// </summary>
    private static byte[] Zip(params string[] entryNames)
    {
        var local = new MemoryStream();
        var central = new MemoryStream();

        foreach (string entryName in entryNames)
        {
            byte[] name = Encoding.ASCII.GetBytes(entryName);
            int offset = (int)local.Length;

            Write(local, [0x50, 0x4B, 0x03, 0x04]);
            Write(local, new byte[22]);
            Write(local, BitConverter.GetBytes((ushort)name.Length));
            Write(local, new byte[2]);
            Write(local, name);

            Write(central, [0x50, 0x4B, 0x01, 0x02]);
            Write(central, new byte[24]);
            Write(central, BitConverter.GetBytes((ushort)name.Length));

            // extra(2) + comment(2) + disk(2) + internal(2) + external(4) before the offset at 42.
            Write(central, new byte[12]);
            Write(central, BitConverter.GetBytes(offset));
            Write(central, name);
        }

        var file = new MemoryStream();
        Write(file, local.ToArray());
        int directoryOffset = (int)file.Length;
        Write(file, central.ToArray());
        Write(file, [0x50, 0x4B, 0x05, 0x06]);
        Write(file, new byte[4]);
        Write(file, BitConverter.GetBytes((ushort)entryNames.Length));
        Write(file, BitConverter.GetBytes((ushort)entryNames.Length));
        Write(file, BitConverter.GetBytes((int)central.Length));
        Write(file, BitConverter.GetBytes(directoryOffset));
        Write(file, new byte[2]);
        return file.ToArray();
    }

    private static void Write(Stream stream, byte[] bytes) => stream.Write(bytes, 0, bytes.Length);
}
