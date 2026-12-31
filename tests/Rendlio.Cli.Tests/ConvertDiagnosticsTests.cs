using Rendlio.Engine;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// What <c>convert</c> says when a run ends in a terminal condition — FS-10 §4's "message says
/// exactly what and the remedy", for the rows answered by the report rather than by a usage error.
/// </summary>
/// <remarks>
/// <para>
/// FS-09 §4 puts two different FS-12 conditions on one status: a §5 limit breach and a §9 host
/// cancellation are both <c>resource-limit</c>, exit 4. Only the first has a limit to name, and
/// only the second arrives as a bare <see cref="OperationCanceledException"/> carrying an
/// <see cref="WarningSeverity.Info"/> entry. They are asserted as a pair, because the way to get
/// this wrong is to write a diagnosis that reads correctly for one of them and not the other.
/// </para>
/// <para>
/// Driven through <see cref="OutputProtocol.Run"/> rather than through
/// <see cref="ConvertCommand.Run(TextWriter, ParsedCommandLine, ConvertOptions, CliHost)"/>:
/// the console interrupt that
/// reaches this branch for real is installed inside
/// <see cref="ConversionEngine.ConvertFromConsole"/> and cannot be pressed from a test. The
/// outcomes below are therefore the protocol's own — classified by the code that classifies a real
/// Ctrl-C, not assembled here — and what the *governor* raises at a checkpoint is pinned on the
/// other side by <c>Rendlio.Engine.Tests.HostCancellationTests</c>.
/// </para>
/// </remarks>
public sealed class ConvertDiagnosticsTests
{
    [Fact]
    public void A_cancelled_run_is_diagnosed_by_its_own_W8111_entry()
    {
        using var diagnostics = new StringWriter();

        ConvertCommand.Describe(diagnostics, Ended(new OperationCanceledException()), CliRun.Host);
        string said = diagnostics.ToString();

        said.ShouldContain(
            SecurityWarnings.Cancelled,
            Case.Sensitive,
            "FS-12 §9 makes a host cancellation informational W8111, and FS-10 §4 wants the "
            + "message to say exactly what happened. The entry is in the report either way; the "
            + "question is whether the CLI prints it.");

        said.ShouldContain(
            "Conversion cancelled by host request",
            Case.Sensitive,
            "the report's own words for the code, so the CLI and the report cannot describe one "
            + "failure two ways.");

        said.ShouldNotContain(
            nameof(OperationCanceledException),
            Case.Sensitive,
            "a .NET type name is the fallback for a failure that recorded no entry, and this one "
            + "recorded W8111. Printing it means the entry was filtered out by severity.");
    }

    [Fact]
    public void A_cancelled_run_is_not_offered_a_limit_to_raise()
    {
        using var diagnostics = new StringWriter();

        ConvertCommand.Describe(diagnostics, Ended(new OperationCanceledException()), CliRun.Host);
        string said = diagnostics.ToString();

        said.ShouldContain(
            ConvertCommand.Remedy.Cancelled,
            Case.Sensitive,
            "nothing was breached, so FS-10 §4's remedy for this row is what to do next and not "
            + "which cap to raise.");

        said.ShouldNotContain(
            ConvertCommand.Remedy.Limit,
            Case.Sensitive,
            "the exit-4 remedy asserts that a limit is named above. Nothing is, and a remedy that "
            + "says otherwise sends a user looking for a cap they never set.");

        said.ShouldNotContain(
            "RENDLIO_MAX_",
            Case.Sensitive,
            "independent of which constant was selected: a cancelled run must not be pointed at "
            + "an override.");

        said.ShouldNotContain(
            ResourceLimits.MaxMemoryFlag,
            Case.Sensitive,
            "same, for the flag half of FS-12 §5's precedence.");
    }

    [Fact]
    public void A_breached_cap_still_names_the_limit_and_the_overrides_that_raise_it()
    {
        // The control, and the half FS-10 §4's exit-4 row is written for. It is here rather than
        // only in the ladder fixture because the row above is defined by what it does *differently*
        // — a filter that let W8111 through by dropping the severity test altogether would pass
        // that one and quietly stop distinguishing the cause of a real breach from a warning
        // recorded before it.
        using var diagnostics = new StringWriter();

        ConvertCommand.Describe(
            diagnostics,
            Ended(new ResourceLimitException(LimitKind.Memory, OneByte)),
            CliRun.Host);
        string said = diagnostics.ToString();

        said.ShouldContain(
            SecurityWarnings.MemoryCapExceeded,
            Case.Sensitive,
            "FS-10 §4's exit-4 row requires the message to name the limit.");

        said.ShouldContain(
            ConvertCommand.Remedy.Limit,
            Case.Sensitive,
            "and the override env/flag beside it.");
    }

    [Fact]
    public void Where_a_range_asks_for_too_much_the_line_names_it_and_the_remedy_is_a_smaller_range()
    {
        // A letter typed by mistake in the last row of a sheet: raising the limit prints twenty thousand empty
        // pages, and the cell is what the person has to find.
        var range = ReportLocation.ForCell("My data", "A1:E1048576");

        string pages = Said(ResourceLimitException.At(range, LimitKind.Pages, 20_972L, 10_000L));
        pages.ShouldContain(
            "Pagination reached 20972 pages; limit is 10000 (RENDLIO_MAX_PAGES) at My data!A1:E1048576 [W8113]");
        pages.ShouldContain(ConvertCommand.Remedy.Range);
        pages.ShouldNotContain(ConvertCommand.Remedy.Limit);

        string cells = Said(
            ResourceLimitException.At(range, LimitKind.UsedRangeCells, "on the pages", 60_014_592L, 50_000_000L));
        cells.ShouldContain("(RENDLIO_MAX_CELLS) at My data!A1:E1048576 [W8108]");
        cells.ShouldContain(ConvertCommand.Remedy.Range);

        // As many cells in the file itself are no matter of a range.
        string stated = Said(
            new ResourceLimitException(LimitKind.UsedRangeCells, "in the file", 60_014_592L, 50_000_000L));
        stated.ShouldContain("(RENDLIO_MAX_CELLS) [W8108]");
        stated.ShouldContain(ConvertCommand.Remedy.Limit);
        stated.ShouldNotContain(ConvertCommand.Remedy.Range);
    }

    private static string Said(ResourceLimitException refusal)
    {
        using var diagnostics = new StringWriter();
        ConvertCommand.Describe(diagnostics, Ended(refusal), CliRun.Host);
        return diagnostics.ToString();
    }

    /// <summary>The cap value the control breaches, in the bytes FS-12 §5 counts.</summary>
    private const long OneByte = 1L;

    /// <summary>
    /// The outcome of a run the FS-12 §10 protocol ended with <paramref name="failure"/> — the
    /// report, the verdict and the classified cause, exactly as a real run produces them.
    /// </summary>
    private static ConversionOutcome Ended(Exception failure) => OutputProtocol.Run(
        new ReportBuilder(EngineWarnings.Messages),
        Envelope(),
        _ => throw failure,
        static _ => { });

    /// <summary>What the host knows before the run, in the shape <c>ConvertCommand</c> builds it.</summary>
    private static ReportEnvelope Envelope() => new(
        RendlioBuild.Engine,
        new InputInfo(Sha256OfNothing, SizeBytes: 0, "input.xlsx"),
        CanonicalOptions.From(new ConvertOptions(), ResourceLimits.Defaults),
        ReportMode.Convert,
        PageCount: 0,
        FormulaReport.None,
        Timings.Zero);

    /// <summary>SHA-256 of the empty byte sequence — an identity no assertion here reads.</summary>
    private const string Sha256OfNothing =
        "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
}
