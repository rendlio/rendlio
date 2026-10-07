using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Tools.ZooSweep;

namespace ZooSweep.Tests;

/// <summary>What one in-process sweep produced.</summary>
/// <param name="ExitCode">The tool's exit code.</param>
/// <param name="Stdout">Everything the run logged, LF-normalised.</param>
/// <param name="Aggregate">The committed-half Markdown.</param>
/// <param name="Map">The local detailed map, header row included.</param>
internal sealed record SweepRun(int ExitCode, string Stdout, string Aggregate, string Map)
{
    /// <summary>The map's data rows, split into fields.</summary>
    internal IReadOnlyList<string[]> Rows =>
        [.. Map.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => line.Split('\t'))];

    /// <summary>The one row whose path ends in <paramref name="name"/>.</summary>
    /// <param name="name">The dataset filename.</param>
    /// <returns>Its fields.</returns>
    internal string[] Row(string name) =>
        Rows.Where(row => row[^1].EndsWith(name, StringComparison.Ordinal)).ToList().ShouldHaveSingleItem();

    /// <summary>One named column of the row for <paramref name="name"/>.</summary>
    /// <param name="name">The dataset filename.</param>
    /// <param name="column">The column header.</param>
    /// <returns>The field.</returns>
    internal string Field(string name, string column)
    {
        string[] headers = Map.Split('\n')[0].Split('\t');
        int at = Array.IndexOf(headers, column);
        at.ShouldBeGreaterThanOrEqualTo(0, $"the map has no '{column}' column");
        return Row(name)[at];
    }
}

/// <summary>
/// A throwaway dataset directory plus an output directory. The sweep only ever reads files under
/// the roots it is given, so a temp tree holding the handful of workbooks a test cares about is a
/// complete environment.
/// </summary>
/// <remarks>
/// The workbooks are the repo's own committed fixtures, copied in under dataset-shaped names —
/// including one with no extension, which is the shape the whole FUSE half of the tool exists
/// for. Nothing new is committed for this suite: a fixture that changes meaning should change
/// these assertions too, which is the point of not minting a private copy.
/// </remarks>
internal sealed class TestDataset : IDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private TestDataset(string root)
    {
        Root = Path.Combine(root, "data");
        Output = Path.Combine(root, "out");
        _base = root;
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Output);
    }

    private readonly string _base;

    /// <summary>The dataset root the sweep is pointed at.</summary>
    internal string Root { get; }

    /// <summary>Where the sweep writes its two outputs.</summary>
    internal string Output { get; }

    /// <summary>An empty tree.</summary>
    /// <returns>The tree.</returns>
    internal static TestDataset Empty() =>
        new(Path.Combine(Path.GetTempPath(), "rendlio-zoosweep-" + Guid.NewGuid().ToString("N")));

    /// <summary>Copies a committed fixture workbook in under a dataset filename.</summary>
    /// <param name="fixture">Fixture directory, as <c>AREA/name</c>.</param>
    /// <param name="input">The file inside it.</param>
    /// <param name="name">The name it takes in the dataset.</param>
    /// <returns>This tree.</returns>
    internal TestDataset WithFixture(string fixture, string input, string name)
    {
        File.Copy(Path.Combine(RepoPaths.Fixture(fixture), input), Path.Combine(Root, name));
        return this;
    }

    /// <summary>Writes an arbitrary file into the dataset.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="bytes">Its bytes.</param>
    /// <returns>This tree.</returns>
    internal TestDataset WithBytes(string name, byte[] bytes)
    {
        File.WriteAllBytes(Path.Combine(Root, name), bytes);
        return this;
    }

    /// <summary>Writes a text file into the dataset.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="text">Its content.</param>
    /// <returns>This tree.</returns>
    internal TestDataset WithText(string name, string text) => WithBytes(name, Utf8NoBom.GetBytes(text));

    /// <summary>
    /// Writes a synthetic workbook holding one worksheet per entry in <paramref name="sheets"/>,
    /// each entry becoming that sheet's <c>sheetData</c> content verbatim.
    /// </summary>
    /// <remarks>
    /// Built here rather than taken from <c>spec/fixtures</c> because every committed workbook
    /// carries exactly one worksheet, and the quantity these counters publish is a sum over
    /// 25 551 of them. The part layout is the one <c>PARSE/sheetdata-unordered/input.xlsx</c>
    /// uses, widened to N sheets: clean-roomed markup, no dataset bytes, and nothing new
    /// committed to <c>spec/fixtures</c> for a tool test.
    /// </remarks>
    /// <param name="name">The name it takes in the dataset.</param>
    /// <param name="sheets">One <c>sheetData</c> body per worksheet, in workbook sheet order.</param>
    /// <returns>This tree.</returns>
    internal TestDataset WithWorkbook(string name, params string[] sheets)
    {
        var types = new StringBuilder(
            Declaration
            + """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">"""
            + """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>"""
            + """<Default Extension="xml" ContentType="application/xml"/>"""
            + """<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        var entries = new StringBuilder(Declaration + $"""<workbook xmlns="{SpreadsheetMl}" xmlns:r="{OfficeRels}"><sheets>""");
        var links = new StringBuilder(Declaration + $"""<Relationships xmlns="{PackageRels}">""");

        // The sheet number is folded to a string up front: every interpolation below then inserts
        // one, so not a single one of them can read CultureTests' de-DE.
        for (int at = 1; at <= sheets.Length; at++)
        {
            string n = at.ToString(CultureInfo.InvariantCulture);
            types.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/worksheets/sheet{n}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
            entries.Append(CultureInfo.InvariantCulture, $"""<sheet name="S{n}" sheetId="{n}" r:id="rId{n}"/>""");
            links.Append(CultureInfo.InvariantCulture, $"""<Relationship Id="rId{n}" Type="{OfficeRels}/worksheet" Target="worksheets/sheet{n}.xml"/>""");
        }

        var package = new MemoryStream();
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part(archive, "[Content_Types].xml", types.Append("</Types>").ToString());
            Part(
                archive,
                "_rels/.rels",
                Declaration + $"""<Relationships xmlns="{PackageRels}"><Relationship Id="rId1" Type="{OfficeRels}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Part(archive, "xl/workbook.xml", entries.Append("</sheets></workbook>").ToString());
            Part(archive, "xl/_rels/workbook.xml.rels", links.Append("</Relationships>").ToString());

            for (int at = 1; at <= sheets.Length; at++)
            {
                string n = at.ToString(CultureInfo.InvariantCulture);
                Part(
                    archive,
                    $"xl/worksheets/sheet{n}.xml",
                    Declaration + $"""<worksheet xmlns="{SpreadsheetMl}"><sheetData>{sheets[at - 1]}</sheetData></worksheet>""");
            }
        }

        return WithBytes(name, package.ToArray());
    }

    /// <summary>Runs the sweep over this tree.</summary>
    /// <param name="extra">Extra command-line arguments.</param>
    /// <returns>What it produced.</returns>
    internal SweepRun Sweep(params string[] extra)
    {
        string[] args = ["--root", Root, "--dataset", "test", "--out", Output, .. extra];
        var options = SweepOptions.TryParse(args, out string? error);
        options.ShouldNotBeNull(error);

        using var log = new StringWriter();
        int exit = Program.Run(options, log);

        return new SweepRun(
            exit,
            log.ToString().Replace("\r\n", "\n", StringComparison.Ordinal),
            Read(options.AggregatePath),
            Read(options.DetailedMapPath));
    }

    /// <summary>Deletes the tree.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_base, recursive: true);
        }
        catch (IOException)
        {
            // A temp tree that will not delete is the OS's business, not a test failure.
        }
    }

    private static string Read(string path) =>
        File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal) : string.Empty;

    private const string Declaration = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";
    private const string SpreadsheetMl = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string PackageRels = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string OfficeRels = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static void Part(ZipArchive archive, string name, string xml)
    {
        using Stream entry = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
        entry.Write(Utf8NoBom.GetBytes(xml));
    }
}
