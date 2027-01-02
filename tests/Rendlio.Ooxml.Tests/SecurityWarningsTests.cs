using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The W8xxx table. FS-09 §6 puts warning wording in a table so a code always reads the same
/// way; these tests make sure the table is complete and that composing it with FS-01's does
/// not collide.
/// </summary>
public sealed class SecurityWarningsTests
{
    private static readonly string[] AllSecurityCodes =
    [
        "W8001", "W8002", "W8003", "W8004", "W8005", "W8006", "W8007", "W8008", "W8009",
        "W8010", "W8013", "W8014", "W8015", "W8016", "W8101", "W8102", "W8103", "W8104", "W8105",
        "W8106", "W8107", "W8108", "W8109", "W8110", "W8111", "W8112", "W8113", "W8114", "W8115",
        "W8116",
    ];

    [Fact]
    public void Every_code_in_the_FS12_table_has_a_template()
    {
        foreach (string code in AllSecurityCodes)
        {
            SecurityWarnings.Messages.Contains(code).ShouldBeTrue(code);
        }
    }

    [Fact]
    public void The_table_holds_nothing_the_FS12_table_does_not()
    {
        // A code with no FS row is a code no user can look up. Over FS-12's own registry rows: §5
        // also carries rows another module defines and enforces, and those carry that module's
        // code rather than a W8xxx — the three FS-04 §8 CF caps are the first of them.
        // `Fs01ExitMappingTests` reads that split out of the tables, so the filter here cannot
        // widen into an escape hatch for a W8xxx nobody added a template for.
        foreach (LimitDefinition row in ResourceLimitRegistry.All
            .Where(static row => row.WarningCode.StartsWith("W8", StringComparison.Ordinal)))
        {
            AllSecurityCodes.ShouldContain(row.WarningCode);
        }
    }

    [Fact]
    public void The_FS12_and_FS01_tables_compose_without_a_collision()
    {
        // FS-00 §8 partitions the ranges; WarningMessageTable.Combine throws if two modules
        // ever claim the same code, so this is the wiring test for that partition.
        WarningMessageTable composed = Should.NotThrow(
            () => SecurityWarnings.Messages.Combine(ParseWarnings.Messages));

        composed.Contains(SecurityWarnings.DtdProhibited).ShouldBeTrue();
        composed.Contains(ParseWarnings.NotAZipArchive).ShouldBeTrue();
    }

    [Fact]
    public void A_limit_warning_names_the_variable_that_tunes_it()
    {
        // FS-12 §10.4: the report names the limit, its configured value and the measured one,
        // because "resource limit hit" without a knob to turn is not actionable.
        string message = SecurityWarnings.Messages.Format(SecurityWarnings.FileTooLarge, [900L, 500L]);

        message.ShouldBe("Input file is 900 bytes; limit is 500 (RENDLIO_MAX_FILE_SIZE)");
    }

    [Fact]
    public void A_fault_records_itself_as_a_warning_with_the_table_wording()
    {
        var builder = new ReportBuilder(GuardedRun.Messages);
        new GuardFault(
            SecurityWarnings.InvalidPartName,
            WarningSeverity.Error,
            TerminalCondition.InvalidInput,
            ["../../evil.xml"]).Report(builder);

        ReportWarning warning = builder.Build(EmptyEnvelope(TerminalCondition.InvalidInput))
            .Warnings.ShouldHaveSingleItem();

        warning.Code.ShouldBe("W8005");
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldBe("Invalid OPC part name '../../evil.xml' (traversal or malformed)");
        warning.Location.ShouldBeNull();
    }

    [Theory]
    [InlineData(TerminalCondition.InvalidInput, 3)]
    [InlineData(TerminalCondition.ResourceLimit, 4)]
    public void A_fault_carries_the_FS00_exit_code_for_its_terminal_condition(
        TerminalCondition terminal,
        int expected)
    {
        new GuardFault("W8005", WarningSeverity.Error, terminal, []).ExitCode.ShouldBe(expected);
    }

    private static ReportEnvelope EmptyEnvelope(TerminalCondition terminal) => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        [],
        ReportMode.Convert,
        0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        terminal);
}
