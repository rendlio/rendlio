using System.Text.Json.Nodes;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-09 §5 at the command line: <c>diagnose</c> says what <c>convert</c> says in the same environment.
/// </summary>
/// <remarks>
/// <c>DiagnoseConvertRungTests</c> asks it of the engine, over every committed workbook and with one set of options.
/// Here it is asked of the two commands, because each reads the environment and puts its options together by itself: a
/// variable that only one of them passed on would part the two reports.
/// </remarks>
public sealed class DiagnoseConvertEnvironmentTests
{
    private const int ResourceLimit = 4;

    /// <summary>A variable, and a workbook of which the two commands say something else when it is set.</summary>
    public static TheoryData<string, string, string> Variables { get; } = new()
    {
        { "NUM/locale-lcid", CliEnvironment.CultureVariable, "de-DE" },
        { "REC/stale-fullcalc", CliEnvironment.RecalculateVariable, "off" },
        {
            "TXT/resolve-fonts-dir",
            CliEnvironment.FontsDirVariable,
            Path.Combine(Path.GetDirectoryName(CliTestPaths.FixtureInput("TXT/resolve-fonts-dir"))!, "fonts")
        },
        { "LAY/manual-breaks", "RENDLIO_MAX_PAGES", "1" },
    };

    [Theory]
    [MemberData(nameof(Variables))]
    public void Both_commands_read_a_variable_and_say_the_same(string fixture, string variable, string value)
    {
        string diagnosed = Said(CliGrammar.Diagnose, fixture, Host(variable, value));

        diagnosed.ShouldBe(Said(CliGrammar.Convert, fixture, Host(variable, value)));
        diagnosed.ShouldNotBe(
            Said(CliGrammar.Diagnose, fixture, CliRun.Host), $"{variable} changes what is said of {fixture}");
    }

    /// <summary>
    /// The one variable that parts them (FS-09 §5): strict mode refuses to write a document whose formulas nobody
    /// calculated, and a diagnose writes none. It says what it says without the mode.
    /// </summary>
    [Fact]
    public void Strict_mode_refuses_no_report()
    {
        const string fixture = "REC/stale-fullcalc";

        Said(CliGrammar.Diagnose, fixture, Host(CliEnvironment.RecalculateVariable, "strict-v1"))
            .ShouldBe(Said(CliGrammar.Diagnose, fixture, CliRun.Host));
    }

    /// <summary>What a user is told to do is something that the command they typed can do.</summary>
    [Theory]
    [InlineData(CliGrammar.Convert, true)]
    [InlineData(CliGrammar.Diagnose, false)]
    public void A_command_at_a_limit_names_only_the_options_it_has(string verb, bool hasThem)
    {
        using var output = new DocumentOutput("rendlio-limit-remedy-");

        CliRun run = Run(verb, "PARSE/print-settings", Host("RENDLIO_MAX_SHEETS", "1"), output);

        run.ExitCode.ShouldBe(ResourceLimit, run.Diagnostics);
        run.Diagnostics.ShouldContain("(RENDLIO_MAX_SHEETS)", Case.Sensitive);
        foreach (string flag in (string[])["--max-memory", "--timeout"])
        {
            run.Diagnostics.Contains(flag, StringComparison.Ordinal).ShouldBe(hasThem, run.Diagnostics);
        }
    }

    private static CliHost Host(string variable, string value) => CliRun.Host with
    {
        Environment = name => string.Equals(name, variable, StringComparison.Ordinal) ? value : null,
    };

    private static CliRun Run(string verb, string fixture, CliHost host, DocumentOutput output) => CliRun.With(
        host,
        [
            "sheets", verb, CliTestPaths.FixtureInput(fixture), CliGrammar.ReportOption, output.ReportPath,
            .. verb == CliGrammar.Convert ? (string[])[CliGrammar.ShortOutputOption, output.Path] : [],
        ]);

    /// <summary>The exit code and the report, without what FS-09 §5 lets differ.</summary>
    private static string Said(string verb, string fixture, CliHost host)
    {
        using var output = new DocumentOutput("rendlio-same-environment-");
        CliRun run = Run(verb, fixture, host, output);

        JsonNode report = JsonNode.Parse(File.ReadAllText(output.ReportPath))!;
        IEnumerable<string> entries = report["features"]!.AsArray()
            .Where(static entry => entry!["status"]!.GetValue<string>() != "rendered")
            .Concat([report["warnings"], report["fonts"], report["formulas"]])
            .Select(static entry => entry!.ToJsonString());
        return string.Join('\n', entries.Prepend($"exit {run.ExitCode}"));
    }
}
