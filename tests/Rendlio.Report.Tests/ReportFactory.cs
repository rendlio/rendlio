using System.Text.Json.Nodes;

namespace Rendlio.Report.Tests;

/// <summary>Shared builders so each test states only the fact it is about.</summary>
internal static class ReportFactory
{
    internal const string Sha256 = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    /// <summary>Warning codes used by these tests, with the templates a real FS module would own.</summary>
    internal static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new WarningMessageDefinition(
            "W5001",
            "Default font '{0}' is not available; substituted '{1}'. Column widths and line breaks may shift."),
        new WarningMessageDefinition("W1011", "External links are not followed."),
        new WarningMessageDefinition("W3001", "Sheet '{0}' has no print area."),
    ]);

    internal static ReportBuilder Builder() => new(Messages);

    /// <summary>An envelope with fixed values, so any two reports built from it are comparable.</summary>
    internal static ReportEnvelope Envelope(
        ReportMode mode = ReportMode.Convert,
        TerminalCondition terminal = TerminalCondition.None,
        string? fileName = "invoice.xlsx",
        int pageCount = 7,
        FormulaReport? formulas = null,
        JsonObject? options = null) => new(
        new EngineInfo("0.3.1", "2026-10-01"),
        new InputInfo(Sha256, 183422, fileName),
        options ?? Options(),
        mode,
        pageCount,
        formulas ?? new FormulaReport(1420, 12, RecalcMode.Off, null),
        Timings.Zero,
        terminal);

    /// <summary>An options echo shaped like the FS-10 flag set will be.</summary>
    internal static JsonObject Options() => new()
    {
        ["out"] = "invoice.pdf",
        ["deterministic"] = true,
        ["dpi"] = 300,
        ["pages"] = new JsonArray("1", "3-5"),
        ["password"] = null,
    };
}
