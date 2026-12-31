using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// No script or program in <c>tools/</c> ends an Excel by its name, or because it "was not there before". Either
/// ends a workbook that somebody else has open on the same computer, with whatever is not saved: until 2026-12-31
/// fifteen of the drivers in <c>tools/oracle-probe</c> wrote down which Excels ran when they began and ended every
/// other one afterwards. The one process a driver may end is the one behind the window of its own Application object
/// (<c>tools/oracle-probe/own-excel.ps1</c>).
/// </summary>
public sealed partial class OwnExcelOnlyTests
{
    private static readonly string[] Kinds = [".ps1", ".psm1", ".py", ".cs", ".sh", ".cmd"];

    [Fact]
    public void Nothing_in_tools_ends_an_Excel_that_may_be_somebody_elses()
    {
        string tools = Path.Combine(Root(), "tools");
        string[] files =
        [
            .. Directory
                .EnumerateFiles(tools, "*", new EnumerationOptions { RecurseSubdirectories = true })
                .Where(static file => Kinds.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                .Where(static file => !BuildOutput().IsMatch(file.Replace('\\', '/')))
                .Order(StringComparer.Ordinal)
        ];

        // A rule that looks at nothing is green too: the drivers that start an Excel are among what it reads.
        files.Count(static file => File.ReadAllText(file).Contains("Excel.Application", StringComparison.Ordinal)).ShouldBeGreaterThan(20);

        string[] wrong =
        [
            .. from file in files
               let why = Offence(File.ReadAllText(file))
               where why is not null
               select $"{Path.GetRelativePath(tools, file).Replace('\\', '/')}: {why}"
        ];
        wrong.ShouldBeEmpty(string.Join(Environment.NewLine, wrong));
    }

    [Theory]
    [InlineData("Get-Process EXCEL -ErrorAction SilentlyContinue |\n    Where-Object { $_.Id -notin $script:Before } |\n    Stop-Process -Force")]
    [InlineData("foreach ($p in @(Get-Process -Name 'EXCEL')) {\n    if ($before -notcontains $p.Id) { $p | Stop-Process -Force }\n}")]
    [InlineData("$ours = @(Get-Process EXCEL | Where-Object { $_.Id -notin $before })\n$ours | Stop-Process -Force")]
    [InlineData("Get-Process excel | Stop-Process")]
    [InlineData("Stop-Process -Name EXCEL -Force")]
    [InlineData("taskkill /IM EXCEL.EXE /F")]
    [InlineData("foreach (Process p in Process.GetProcessesByName(\"EXCEL\")) { p.Kill(entireProcessTree: true); }")]
    [InlineData("[void] [W]::GetWindowThreadProcessId($h, [ref] $own)\nGet-Process EXCEL | Where-Object { $_.Id -notin $before } | Stop-Process")]
    public void Each_way_to_end_somebody_elses_is_seen(string script) => Offence(script).ShouldNotBeNull();

    [Theory]
    [InlineData("[void] [W]::GetWindowThreadProcessId([IntPtr] $excel.Hwnd, [ref] $own)\nStop-Process -Id $own -Force")]
    [InlineData("$before = @(Get-Process EXCEL | ForEach-Object Id)\n[void] [W]::GetWindowThreadProcessId($h, [ref] $own)\nif ($before -contains [int] $own) { throw 'not a new one' }\nStop-Process -Id $own")]
    [InlineData("# A blanket `Get-Process EXCEL | Stop-Process -Force` ends the workbooks of whoever works here.\nStop-OwnExcel")]
    [InlineData("<#\n    Get-Process EXCEL | Stop-Process\n#>\nStop-OwnExcel")]
    [InlineData("Stop-Process -Id $server.Id")]
    public void An_end_by_ones_own_number_is_none_of_them(string script) => Offence(script).ShouldBeNull();

    /// <summary>What a script does that may end somebody else's Excel, or <see langword="null"/>. Remarks do not count.</summary>
    /// <param name="text">The whole script.</param>
    /// <returns>The offence in words, for the message of a red test.</returns>
    private static string? Offence(string text)
    {
        string code = Remarks().Replace(text, string.Empty);
        if (EndsByName().Match(code) is { Success: true } named)
        {
            return $"ends processes by their name: {named.Value.Trim()}";
        }

        if (!ExcelsByName().IsMatch(code) || !Ends().IsMatch(code))
        {
            return null;
        }

        if (NotThereBefore().Match(code) is { Success: true } absent)
        {
            return $"ends the Excels that were not there before: {absent.Value.Trim()}";
        }

        return code.Contains("GetWindowThreadProcessId", StringComparison.Ordinal) ? null : "asks for Excels by their name and ends processes, and does not know which one is its own";
    }

    private static string Root()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }

    [GeneratedRegex(@"/(bin|obj|artifacts|node_modules)/", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BuildOutput();

    [GeneratedRegex(@"<#.*?#>|(?<=^|\n)[ \t]*(#|//)[^\n]*", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Remarks();

    [GeneratedRegex(@"\bStop-Process\b[^\r\n|;]*\s-(Process)?Name\b[^\r\n]*|\b(taskkill|pkill|killall)\b[^\r\n]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EndsByName();

    [GeneratedRegex(@"\b(Get-Process|gps)\s+(-(Process)?Name\s+)?['""]?EXCEL\b|GetProcessesByName\(\s*""EXCEL", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExcelsByName();

    [GeneratedRegex(@"\bStop-Process\b|\.Kill\(|\bTerminateProcess\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ends();

    [GeneratedRegex(@"[^\r\n]*-(not(in|contains))\b[^\r\n]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotThereBefore();
}
