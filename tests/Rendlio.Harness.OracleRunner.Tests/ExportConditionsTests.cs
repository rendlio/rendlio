using System.Globalization;
using System.IO.Compression;
using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// FS-13 §2.2 rules 4 to 6: what Excel is told about a workbook so that its PDF does not depend on the
/// day or the desk, and what the run leaves beside a workbook it could not export.
/// </summary>
public sealed class ExportConditionsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("orc-").FullName;

    [Theory]
    [InlineData("<c r=\"A1\"><f>TODAY()+1</f><v>1</v></c>", true)]
    [InlineData("<x:c r=\"A1\"><x:f ca=\"1\">NOW()</x:f></x:c>", true)]
    [InlineData("<c r=\"A1\"><f t=\"shared\" si=\"0\">IF(RAND()&gt;0.5,1,2)</f></c>", true)]
    [InlineData("<c r=\"A1\"><f>MYTODAY()</f></c>", false)]
    [InlineData("<c r=\"A1\"><f>SUM(B1:B3)</f></c><conditionalFormatting><cfRule><formula>A1=TODAY()</formula></cfRule></conditionalFormatting>", false)]
    [InlineData("<c r=\"A1\" t=\"inlineStr\"><is><t>TODAY()</t></is></c>", false)]
    public void Only_a_cell_that_reads_the_clock_keeps_its_stored_value(string cells, bool stored)
    {
        string path = Workbook(("Sheet1", "<worksheet><sheetData>" + cells + "</sheetData></worksheet>"));

        ExportConditions.Of(path).StoredValues.ShouldBe(stored);
    }

    [Fact]
    public void A_sheet_that_names_no_paper_is_given_letter_and_one_that_does_is_left_alone()
    {
        string path = Workbook(
            ("No setup", "<worksheet/>"),
            ("A4", "<worksheet><pageSetup paperSize=\"9\" orientation=\"landscape\"/></worksheet>"),
            ("Printer's choice", "<worksheet><pageSetup orientation=\"portrait\" paperSize=\"0\"/></worksheet>"),
            ("Setup without paper", "<x:worksheet><x:pageSetup scale=\"80\"/></x:worksheet>"));

        ExportConditions.Of(path).LetterSheets.ShouldBe([1, 3, 4]);
    }

    [Theory]
    [InlineData("<headerFooter><oddFooter>&amp;L&amp;Z&amp;F</oddFooter></headerFooter>", true)]
    [InlineData("<headerFooter><oddHeader xml:space=\"preserve\">&amp;L\n&amp;Z</oddHeader></headerFooter>", true)]
    [InlineData("<headerFooter><oddFooter>R&amp;&amp;Z</oddFooter></headerFooter>", false)]
    [InlineData("<headerFooter><evenHeader>&amp;&amp;&amp;Z</evenHeader></headerFooter>", true)]
    [InlineData("<sheetData><c><f>CELL(\"filename\",A1)</f></c></sheetData>", true)]
    [InlineData("<sheetData><c><f>INFO(&quot;directory&quot;)</f></c></sheetData>", true)]
    [InlineData("<sheetData><c><f>CELL(\"width\",A1)</f></c></sheetData>", false)]
    public void A_workbook_that_prints_its_folder_is_not_exported_from_a_persons_own(string content, bool asks)
    {
        string path = Workbook(("Sheet1", "<worksheet>" + content + "</worksheet>"));

        ExportConditions.PrintsPrivateFolder(path, _root).ShouldBe(asks);
        ExportConditions.PrintsPrivateFolder(path, _root + "-of-somebody-else").ShouldBeFalse();
    }

    [Fact]
    public void A_file_that_is_no_package_needs_nothing_and_is_left_to_excel()
    {
        string path = Path.Combine(_root, "broken.xlsx");
        File.WriteAllText(path, "not a zip");

        ExportConditions.Of(path).ShouldBe(ExportConditions.None);
    }

    [Fact]
    public void The_sidecar_names_the_day_the_stored_values_and_the_public_name_of_the_machine()
    {
        string path = Workbook(("Sheet1", "<worksheet><sheetData><c><f>TODAY()</f></c></sheetData></worksheet>"));
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);

        ExportRun.Execute([Item(path)], rig, TestRepo.Baseline, Clock, TimeSpan.FromSeconds(1), "PUBLIC-NAME");

        rig.Conditions.Single().StoredValues.ShouldBeTrue();
        OracleRecord.TryRead(File.ReadAllText(Item(path).SidecarPath), out OracleRecord? record, out string? reason)
            .ShouldBeTrue(reason);
        record!.Day.ShouldBe(DateOnly.FromDateTime(Clock.GetLocalNow().DateTime));
        record.StoredValues.ShouldBeTrue();
        record.Machine.ShouldBe("PUBLIC-NAME");
    }

    [Theory]
    [InlineData("\"day\": \"29.12.2026\"", "day")]
    [InlineData("\"storedValues\": \"yes\"", "storedValues")]
    public void A_day_or_a_flag_of_another_shape_is_refused(string member, string named)
    {
        string path = Workbook(("Sheet1", "<worksheet/>"));
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);
        ExportRun.Execute([Item(path)], rig, TestRepo.Baseline, Clock, TimeSpan.FromSeconds(1));
        string json = File.ReadAllText(Item(path).SidecarPath);
        string line = json.Split('\n').Single(text => text.Contains('"' + named + '"', StringComparison.Ordinal));

        OracleRecord.TryRead(
                json.Replace(line.Trim().TrimEnd(','), member, StringComparison.Ordinal),
                out _,
                out string? reason)
            .ShouldBeFalse();
        reason.ShouldNotBeNull().ShouldContain("'" + named + "'");
    }

    [Fact]
    public void A_workbook_excel_declines_leaves_its_reason_and_is_not_asked_for_again()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002");
        using var rig = new FakeRig(
            TestRepo.State, ScriptedAttempt.Failed("no such format"), ScriptedAttempt.Exported);

        repo.Run(Answering(rig), Clock, "export").ExitCode.ShouldBe(Program.ExitGateFailure);
        File.ReadAllText(Path.Combine(repo.Tree, "PUB-0001.refused.txt")).ShouldBe("no such format\n");

        RunnerRun again = repo.Run(NeverStarted, null, "export");
        again.ExitCode.ShouldBe(Program.ExitPass);
        again.Stdout.ShouldContain("nothing to export");
        again.Stderr.ShouldContain("1 not queued");
    }

    [Fact]
    public void The_folder_excel_quotes_does_not_get_into_the_note()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002");
        using var rig = new FakeRig(
            TestRepo.State,
            ScriptedAttempt.Failed(@"Excel cannot open 'C:\Users\dev\my files\files\workbook.xlsx': see http://help/x."),
            ScriptedAttempt.Failed(@"'\\server\share\some body\workbook.xlsx' is not valid."));

        repo.Run(Answering(rig), Clock, "export");

        Note(repo, "PUB-0001").ShouldBe("Excel cannot open 'workbook.xlsx': see http://help/x.\n");
        Note(repo, "PUB-0002").ShouldBe("'workbook.xlsx' is not valid.\n");
    }

    [Fact]
    public void What_is_not_an_answer_about_the_workbook_is_not_remembered_against_it()
    {
        // A PDF somebody holds open, a time-out: HRN001 says so, and the next run asks again.
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002").WithEntry("public", "PUB-0003");
        using var rig = new FakeRig(
            TestRepo.State,
            ScriptedAttempt.NoAnswer("the file is in use"),
            ScriptedAttempt.TimedOut,
            ScriptedAttempt.TimedOut,
            ScriptedAttempt.RigLost,
            ScriptedAttempt.Failed("no such format"));

        RunnerRun run = repo.Run(Answering(rig), Clock, "export");

        run.Codes.ShouldBe(["HRN001", "HRN001", "HRN001"]);
        Directory.GetFiles(repo.Tree).Select(Path.GetFileName).ShouldBe(["PUB-0003.refused.txt"]);
        Note(repo, "PUB-0003").ShouldBe("no such format\n", "Excel's own words, without what happened before them");
        repo.Run(NeverStarted, null, "plan").Stdout.ShouldContain("2 files to export of 3 files");
    }

    [Fact]
    public void A_note_that_cannot_be_written_is_a_line_and_not_the_end_of_the_run()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001").WithEntry("public", "PUB-0002");

        // A folder of the note's own name: it cannot be written on any system, whoever runs this.
        Directory.CreateDirectory(Path.Combine(repo.Tree, "PUB-0001.refused.txt"));
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Failed("no"), ScriptedAttempt.Exported);

        RunnerRun run = repo.Run(Answering(rig), Clock, "export");

        run.Stderr.ShouldContain("PUB-0001: Excel's answer could not be written");
        File.Exists(Path.Combine(repo.Tree, "PUB-0002.pdf")).ShouldBeTrue();
    }

    [Fact]
    public void What_a_person_has_to_know_about_an_export_that_stands_is_said()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");
        using var rig = new FakeRig(
            TestRepo.State, new ScriptedAttempt(ExportOutcome.Exported, "values may be struck through", true));

        RunnerRun run = repo.Run(Answering(rig), Clock, "export");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldContain("PUB-0001: values may be struck through.");
    }

    [Fact]
    public void An_export_without_page_counts_per_sheet_stands_and_is_named()
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");
        using var silent = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);

        RunnerRun run = repo.Run(Answering(silent), Clock, "export");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldContain("no page count per sheet for PUB-0001");

        File.Delete(Path.Combine(repo.Tree, "PUB-0001.oracle.json"));
        using var counting = new FakeRig(TestRepo.State, ScriptedAttempt.Exported)
        {
            SheetPages = [new OracleSheetPages("Sheet1", true, 1)],
        };
        repo.Run(Answering(counting), Clock, "export").Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void A_turn_that_is_over_leaves_the_rest_for_the_next_run()
    {
        string path = Workbook(("Sheet1", "<worksheet/>"));
        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported, ScriptedAttempt.Exported);

        ExportRunResult result = ExportRun.Execute(
            [Item(path, "PUB-0001"), Item(path, "PUB-0002")],
            rig,
            TestRepo.Baseline,
            new SteppingClock(TimeSpan.FromMinutes(3)),
            TimeSpan.FromSeconds(1),
            turn: TimeSpan.FromMinutes(4));

        result.Exported.ShouldBe(["PUB-0001"]);
        result.Failed.ShouldBeEmpty();
        result.Abandoned.ShouldBeNull("a turn that ended is not a rig that died");
    }

    [Theory]
    [InlineData("export", "--minutes", "0")]
    [InlineData("export", "--minutes", "soon")]
    [InlineData("plan", "--minutes", "5")]
    public void A_turn_is_a_whole_number_of_minutes_and_only_an_export_has_one(params string[] line)
    {
        using var repo = new TestRepo();
        repo.WithEntry("public", "PUB-0001");

        RunnerRun run = repo.Run(NeverStarted, null, line);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("--minutes");
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Note(TestRepo repo, string id) =>
        File.ReadAllText(Path.Combine(repo.Tree, id + OracleRecord.RefusedSuffix));

    private static FixedClock Clock { get; } = new(new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero));

    private static RigFactory Answering(FakeRig rig) =>
        (OracleBaseline _, out string? failure) =>
        {
            failure = null;
            return rig;
        };

    private static IOracleRig? NeverStarted(OracleBaseline pin, out string? failure) =>
        throw new InvalidOperationException("Excel was started for " + pin.Directory);

    private ExportItem Item(string workbook, string id = "PUB-0001") => new(
        id,
        "public/" + id,
        workbook,
        Path.Combine(_root, "tree", id + ".pdf"),
        Path.Combine(_root, "tree", id + ".oracle.json"));

    private string Workbook(params (string Name, string Xml)[] sheets)
    {
        string path = Path.Combine(_root, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".xlsx");
        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Create);
        string list = string.Concat(sheets.Select((sheet, at) =>
            $"<sheet name=\"{sheet.Name}\" sheetId=\"{at + 1}\" r:id=\"rId{at + 1}\"/>"));
        Part(package, "xl/workbook.xml", "<workbook xmlns:r=\"urn:r\"><sheets>" + list + "</sheets></workbook>");

        // Listed the other way round: a sheet is found by its relationship, not by its place in the part.
        Part(package, "xl/_rels/workbook.xml.rels", "<Relationships>" + string.Concat(sheets.Select((_, at) =>
            $"<Relationship Id=\"rId{at + 1}\" Target=\"worksheets/s{sheets.Length - at}.xml\"/>").Reverse())
            + "</Relationships>");
        for (int at = 0; at < sheets.Length; at++)
        {
            Part(package, $"xl/worksheets/s{sheets.Length - at}.xml", sheets[at].Xml);
        }

        return path;
    }

    private static void Part(ZipArchive package, string name, string text)
    {
        using var writer = new StreamWriter(package.CreateEntry(name).Open());
        writer.Write(text);
    }

    private sealed class SteppingClock(TimeSpan step) : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            long now = _ticks;
            _ticks += step.Ticks;
            return now;
        }
    }
}
