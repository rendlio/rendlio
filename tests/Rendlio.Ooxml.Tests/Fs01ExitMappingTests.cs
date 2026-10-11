using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §7's third bullet, the exit mapping, driven end to end: every sentence of it against the
/// code path that produces the verdict, and the audit that no path produces one of its own.
/// </summary>
/// <remarks>
/// <para>§7's sentence: "W1001/W1002/W1003/W1004 → <c>invalid-input</c>, exit 3. FS-12 W8xxx
/// breaches map per FS-12 §5 (quantitative → <c>resource-limit</c>, exit 4; structural →
/// <c>invalid-input</c>, exit 3). Any feature occurrence with status <c>unsupported</c> … →
/// <c>unsupported-content</c>, exit 2. Otherwise warnings present → exit 1, clean → exit 0.
/// Unhandled exceptions → exit 5 (<c>error</c>)."</para>
/// <para><b>Driven, not restated.</b> <c>Rendlio.Report.Tests.ReportStatusLadderTests</c> already
/// covers the ladder as a function of its four arguments. What that cannot show is that the front's
/// paths reach the ladder with the right arguments — that W1003 arrives as
/// <see cref="TerminalCondition.InvalidInput"/> rather than as a plain warning, that a ratio bomb
/// arrives as <see cref="TerminalCondition.ResourceLimit"/>, and that no reader anywhere decides an
/// exit code for itself. Every case below therefore runs bytes through a real pipeline and reads
/// the verdict off the built report.</para>
/// <para><b>Where the FS-12 half stops.</b> §7 defers the W8xxx direction to FS-12 §5, so what is
/// audited here is that the split holds for <em>every</em> registry row and every structural code —
/// by construction, through the two exception classes that carry it. The end-to-end drives over
/// FS-12's hostile fixtures stay in <see cref="SecFixtureTests"/>, which owns them and owns the one
/// documented carve-out they need (three of those fixtures put their payload in a part no
/// relationship declares, so a graph-driven run never opens it and exits 0 — a nuance a second copy
/// of the drive here would have to restate, and would then be free to restate wrongly).</para>
/// </remarks>
public sealed partial class Fs01ExitMappingTests
{
    /// <summary>
    /// §7's four invalid-input codes, in the order the FS's sentence writes them. Each has a drive
    /// in <see cref="InvalidInput"/> that reaches its refusal.
    /// </summary>
    private static readonly string[] Section7InvalidInputCodes =
    [
        ParseWarnings.NotAZipArchive,
        ParseWarnings.OleCompoundFile,
        ParseWarnings.RequiredPartMissing,
        ParseWarnings.MalformedRequiredPart,
    ];

    public static TheoryData<string> InvalidInputCodes
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string code in Section7InvalidInputCodes)
            {
                data.Add(code);
            }

            return data;
        }
    }

    /// <summary>
    /// Template arguments for a code whose wording is not what is under test. Enough of them for
    /// the widest template in either table — <c>string.Format</c> ignores the surplus, and the
    /// exception's constructor formats its own message eagerly, so a short list throws before the
    /// assertion is reached.
    /// </summary>
    private static readonly object?[] Filler = ["0", "0", "0", "0", "0"];

    /// <summary>Every quantitative row of the FS-12 §5 registry.</summary>
    public static TheoryData<LimitKind> QuantitativeLimits
    {
        get
        {
            var data = new TheoryData<LimitKind>();
            foreach (LimitKind kind in Enum.GetValues<LimitKind>())
            {
                data.Add(kind);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(InvalidInputCodes))]
    public void Each_of_the_four_codes_section_7_names_ends_the_run_at_exit_three(string code)
    {
        GraphRunResult run = InvalidInput(code);

        run.FaultCode.ShouldBe(code);
        run.Status.ShouldBe(ReportStatus.InvalidInput, code);
        run.ExitCode.ShouldBe(3, code);

        // The report survives the rejection and names the cause (FS-12 §10.4): a verdict with no
        // warning to explain it is the failure mode this half guards.
        run.Warning(code).Severity.ShouldBe(WarningSeverity.Error, code);
    }

    [Fact]
    public void The_invalid_input_list_is_exactly_the_four_codes_the_FS_writes()
    {
        // Read out of FS-01 §7 rather than trusted from the TheoryData above, the same discipline
        // ParseWarningsTests.FsTable applies to the warning table: a fifth code added to §7's
        // sentence has to arrive here as a failure, not as a row nobody added.
        string firstSentence = Fs01SectionSeven().Split('.')[0];

        WarningCode().Matches(firstSentence).Select(static match => match.Value).ToList()
            .ShouldBe(Section7InvalidInputCodes);
    }

    [Theory]
    [MemberData(nameof(QuantitativeLimits))]
    public void Every_quantitative_registry_row_is_resource_limit_exit_four(LimitKind kind)
    {
        // The class invariant behind the split, over every row rather than the four with fixtures:
        // a row added to the registry inherits exit 4 by construction, and this is where a row that
        // stopped doing so would show up.
        GuardFault fault = new ResourceLimitException(kind, Filler).Fault;

        fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit, kind.ToString());
        fault.ExitCode.ShouldBe(4, kind.ToString());
        fault.Code.ShouldBe(ResourceLimitRegistry.For(kind).WarningCode, kind.ToString());
        fault.Severity.ShouldBe(WarningSeverity.Error, kind.ToString());
    }

    [Fact]
    public void Every_structural_rejection_is_invalid_input_exit_three()
    {
        // The other half of the split. The codes are FS-12's structural set — the container checks
        // no environment variable makes acceptable — and the invariant is the exception class, so
        // one assertion per code rather than a fixture each.
        string[] structural =
        [
            SecurityWarnings.InvalidPartName,
            SecurityWarnings.DuplicatePartName,
            SecurityWarnings.LocalHeaderMismatch,
            SecurityWarnings.UnsupportedZipFeature,
            SecurityWarnings.DtdProhibited,
            SecurityWarnings.UndecodableEntryData,
        ];

        foreach (string code in structural)
        {
            GuardFault fault = InvalidContainerException.Security(code, Filler).Fault;

            fault.Terminal.ShouldBe(TerminalCondition.InvalidInput, code);
            fault.ExitCode.ShouldBe(3, code);
        }
    }

    [Fact]
    public void An_unsupported_occurrence_takes_the_run_to_exit_two()
    {
        // §7's own first example: the strict-namespace refusal. It is not a fault — the container
        // is perfectly well-formed — so the exit comes from the occurrence's status alone, which is
        // the arm of the ladder this fixture is the front's only end-to-end drive for.
        GraphRunResult run = GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.StrictNamespace));

        run.Fault.ShouldBeNull();
        run.Features
            .ShouldHaveSingleItem()
            .ShouldSatisfyAllConditions(
                entry => entry.Id.ShouldBe(Features.F_PARSE_StrictOoxml),
                entry => entry.Status.ShouldBe(FeatureStatus.Unsupported));

        run.Status.ShouldBe(ReportStatus.UnsupportedContent);
        run.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void Warnings_with_nothing_unsupported_are_exit_one()
    {
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DetectOnlyParts));

        run.Warnings.ShouldNotBeEmpty();
        run.Features.ShouldAllBe(static entry => entry.Status != FeatureStatus.Unsupported);
        run.Status.ShouldBe(ReportStatus.Warnings);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_faithful_parse_that_reports_nothing_is_exit_zero()
    {
        // Two fixtures whose FS rows claim exit 0 in so many words — "a faithful parse reports
        // nothing (exit 0)" and "no warning and no occurrence for the ignored six; exit 0". The
        // clean arm needs a real drive as much as the others do: it is the one a stage can break by
        // reporting something extra, and then every other assertion still passes.
        foreach (string fixture in new[] { ParseFixtures.ConditionalFormattingBlocks, ParseFixtures.PrintSettings })
        {
            WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture));

            run.Warnings.ShouldBeEmpty(fixture);
            run.Status.ShouldBe(ReportStatus.Success, fixture);
            run.ExitCode.ShouldBe(0, fixture);
        }
    }

    [Fact]
    public void A_faults_own_exit_code_agrees_with_the_ladder_for_every_terminal_condition()
    {
        // GuardFault.ExitCode is a second statement of the terminal → status arm of the ladder, and
        // a second statement is a place to drift. Every number in it comes from ToExitCode, so the
        // digits cannot drift; what can is the arm it picks, so the two are compared here for every
        // declared condition.
        foreach (TerminalCondition terminal in Enum.GetValues<TerminalCondition>())
        {
            var fault = new GuardFault("W8001", WarningSeverity.Error, terminal, []);

            fault.ExitCode.ShouldBe(
                ReportStatusLadder.Resolve(terminal, false, false, false).ToExitCode(),
                terminal.ToString());
        }
    }

    [Fact]
    public void No_source_in_the_front_decides_an_exit_code_for_itself()
    {
        // §7's "all via PR-2's ReportStatusLadder", as a source property. Every mention of
        // ReportStatus or an exit code in the three projects FS-01 owns is listed with the reason
        // it is there, so a reader that grew its own mapping is a failure here rather than a
        // divergence somebody notices from a support ticket.
        FrontSource.Mentioning(["ReportStatus", "ExitCode", "ToExitCode"]).ShouldBe(
        [
            // The one call site: every arm delegates to ToExitCode, so no number is restated.
            "Rendlio.Ooxml/GuardFault.cs",

            // FS-09's own: the record that carries the verdict, the builder that resolves it, the
            // serializer that writes it, the enum, and the ladder itself.
            "Rendlio.Report/CompatibilityReport.cs",
            "Rendlio.Report/CompatibilityReportSerializer.cs",
            "Rendlio.Report/ReportBuilder.cs",
            "Rendlio.Report/ReportEnums.cs",
            "Rendlio.Report/ReportStatusLadder.cs",
        ]);
    }

    /// <summary>The shortest input that reaches each §7 invalid-input code's refusal.</summary>
    private static GraphRunResult InvalidInput(string code) => code switch
    {
        ParseWarnings.NotAZipArchive => GraphRun.Build(Encoding.UTF8.GetBytes("not a container")),

        ParseWarnings.OleCompoundFile =>
            GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.EncryptedCfb)),

        // A package with no workbook relationship at all (§2.1).
        ParseWarnings.RequiredPartMissing => GraphRun.Build(TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes()),
            ("_rels/.rels", TestPackage.Rels()))),

        // §1.4's declared-encoding branch: the graph reads the workbook only as far as its root
        // element, so an encoding it does not honour is this stage's W1004.
        ParseWarnings.MalformedRequiredPart => GraphRun.Build(TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", "<?xml version=\"1.0\" encoding=\"windows-1252\"?>"
                + "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"/>"))),

        _ => throw new InvalidOperationException(
            $"'{code}' is in InvalidInputCodes with no drive: add one rather than dropping the row."),
    };

    /// <summary>FS-01 §7's exit-mapping bullet, sliced out of the normative document.</summary>
    private static string Fs01SectionSeven()
    {
        string document = File.ReadAllText(Path.Combine(
            RepoPaths.Root,
            "docs",
            "FS",
            "FS-01-parsing-model-styles.md"));

        string section = document[document.IndexOf(
            "## 7. Determinism and error mapping",
            StringComparison.Ordinal)..];

        string bullet = section
            .Split('\n')
            .Single(static line => line.Contains("Exit mapping from this module", StringComparison.Ordinal));

        bullet.ShouldNotBeNullOrWhiteSpace();
        return bullet;
    }

    [GeneratedRegex(@"W[0-9]{4}", RegexOptions.CultureInvariant)]
    private static partial Regex WarningCode();
}
