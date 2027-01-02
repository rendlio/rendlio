using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;

namespace Rendlio.Sheets.Tests;

/// <summary>
/// The whole test run under Turkish settings, where <c>"i".ToUpper()</c> is not <c>"I"</c> and a decimal has a comma.
/// The command line never sees a culture, so a library that reads one shows here as different bytes.
/// </summary>
internal static class HostCulture
{
    [ModuleInitializer]
    internal static void Set()
    {
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        CultureInfo.DefaultThreadCurrentCulture = turkish;
        CultureInfo.DefaultThreadCurrentUICulture = turkish;
        CultureInfo.CurrentCulture = turkish;
        CultureInfo.CurrentUICulture = turkish;
    }
}

/// <summary>A folder of its own for one test.</summary>
internal sealed class Folder : IDisposable
{
    private readonly string _path = Directory.CreateTempSubdirectory("rendlio-sheets-").FullName;

    internal string Path => _path;

    internal string[] FileNames =>
        [.. Directory.EnumerateFiles(_path).Select(static file => System.IO.Path.GetFileName(file)).Order(StringComparer.Ordinal)];

    internal string At(string name) => System.IO.Path.Combine(_path, name);

    internal string Inner(string name) => Directory.CreateDirectory(At(name)).FullName;

    internal string Workbook(string name = "book.xlsx", string sheets = "First,Second,!Hidden,Third")
    {
        File.WriteAllBytes(At(name), TestWorkbook.Bytes(sheets));
        return At(name);
    }

    public void Dispose()
    {
        // Windows lets go of the folder a program stood in a moment after the program has ended.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(_path, recursive: true);
                return;
            }
            catch (IOException) when (attempt < 50)
            {
                Thread.Sleep(100);
            }
        }
    }
}

/// <summary>
/// Small workbooks. Each sheet has 60 rows, which take two pages, with a date, a word and a number in each row. A
/// <c>!</c> before a name hides the sheet.
/// </summary>
internal static class TestWorkbook
{
    internal const int PagesPerSheet = 2;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    internal static byte[] Bytes(string sheets = "First,Second,!Hidden,Third", int activeTab = 1, int rows = 60)
    {
        string[] names = sheets.Split(',');
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part(zip, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
                """ + Each(names, static (_, at) =>
                    $"""<Override PartName="/xl/worksheets/sheet{at}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""")
                + "</Types>");
            Part(zip, "_rels/.rels", $"""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{Relations}/officeDocument" Target="xl/workbook.xml"/></Relationships>
                """);
            Part(zip, "xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">"""
                + Each(names, static (_, at) => $"""<Relationship Id="rId{at}" Type="{Relations}/worksheet" Target="worksheets/sheet{at}.xml"/>""")
                + $"""<Relationship Id="rIdStyles" Type="{Relations}/styles" Target="styles.xml"/></Relationships>""");
            Part(zip, "xl/workbook.xml", $"""<workbook xmlns="{Main}" xmlns:r="{Relations}"><bookViews><workbookView activeTab="{activeTab}"/></bookViews><sheets>"""
                + Each(names, static (name, at) =>
                    $"""<sheet name="{name.TrimStart('!')}" sheetId="{at}" r:id="rId{at}"{(name[0] == '!' ? " state=\"hidden\"" : string.Empty)}/>""")
                + "</sheets></workbook>");
            Part(zip, "xl/styles.xml", $"""
                <styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="3"><xf/><xf numFmtId="14" applyNumberFormat="1"/><xf numFmtId="4" applyNumberFormat="1"/></cellXfs></styleSheet>
                """);
            for (int sheet = 1; sheet <= names.Length; sheet++)
            {
                Part(zip, $"xl/worksheets/sheet{sheet}.xml", $"""<worksheet xmlns="{Main}"><sheetData>"""
                    + string.Concat(Enumerable.Range(1, rows).Select(row =>
                        $"""<row r="{row}"><c r="A{row}" s="1"><v>{45000 + row}</v></c><c r="B{row}" t="inlineStr"><is><t>file {row}</t></is></c><c r="C{row}" s="2"><v>{row * sheet}.5</v></c></row>"""))
                    + """</sheetData><headerFooter><oddHeader>&amp;D &amp;F</oddHeader></headerFooter></worksheet>""");
            }
        }

        return stream.ToArray();
    }

    private static string Each(string[] names, Func<string, int, string> write) =>
        string.Concat(names.Select((name, index) => write(name, index + 1)));

    private static void Part(ZipArchive zip, string name, string xml)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name);
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using Stream stream = entry.Open();
        stream.Write(Encoding.UTF8.GetBytes(xml));
    }
}

/// <summary>Programs of this repository, started as a user starts them.</summary>
internal static class Programs
{
    // Until a program hangs. Building a new small program took more than five minutes once, with the computer at work.
    private const int PatienceMilliseconds = 900_000;

    internal static string Root { get; } = FindRoot();

    /// <summary>Debug or Release, whichever these tests were built as.</summary>
    internal static string Configuration { get; } = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;

    internal static string CommandLineFolder { get; } =
        Path.Combine(Root, "src", "Rendlio.Cli", "bin", Configuration, "net10.0");

    /// <summary>Runs <c>rendlio sheets convert</c> and returns its exit code.</summary>
    internal static int Convert(params string[] arguments) => Dotnet(
        Root,
        [Path.Combine(CommandLineFolder, "Rendlio.Cli.dll"), "sheets", "convert", .. arguments]).ExitCode;

    internal static (int ExitCode, string Output) Dotnet(
        string folder,
        string[] arguments,
        params (string Name, string Value)[] variables)
    {
        using Process process = Start(folder, arguments, variables);
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(PatienceMilliseconds))
        {
            process.Kill();
            throw new TimeoutException($"dotnet {string.Join(' ', arguments)} did not end.");
        }

        return (process.ExitCode, output.Result + error.Result);
    }

    /// <summary>Starts <c>dotnet</c> and comes back at once: for a program that does not end by itself.</summary>
    internal static Process Start(string folder, string[] arguments, params (string Name, string Value)[] variables)
    {
        var start = new ProcessStartInfo(
            Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet",
            arguments)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        // Not the settings of whoever started the tests, and not those MSBuild leaves for a program it starts itself. A package
        // folder named by NUGET_PACKAGES outranks the one a program's own nuget.config names.
        foreach (string name in start.Environment.Keys.Where(static name =>
            name.StartsWith("RENDLIO_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("NUGET_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            start.Environment.Remove(name);
        }

        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        foreach ((string name, string value) in variables)
        {
            start.Environment[name] = value;
        }

        return Process.Start(start)!;
    }

    private static string FindRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "rendlio.sln")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("rendlio.sln is in no folder above the tests.");
    }
}
