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
/// <c>unsupported-content</c>, exit 2. Otherwise a `warn` or `error` warning present → exit 1,
/// clean → exit 0 — FS-09 §4's floor, so an `info` warning alone … leaves the run at exit 0.
/// Unhandled exceptions → exit 5 (<c>error</c>)."</para>
/// <para><b>Driven, not restated.</b> <c>Rendlio.Report.Tests.ReportStatusLadderTests</c> already
/// covers the ladder as a function of its four arguments. What that cannot show is that the front's
/// paths reach the ladder with the right arguments — that W1003 arrives as
/// <see cref="TerminalCondition.InvalidInput"/> rather than as a plain warning, that a ratio bomb
/// arrives as <see cref="TerminalCondition.ResourceLimit"/>, and that no reader anywhere decides an
/// exit code for itself. Every case below therefore runs bytes through a real pipeline and reads
/// the verdict off the built report.</para>
/// <para><b>Where the FS-12 half stops.</b> §7 defers the W8xxx direction to FS-12 §5, so what is
/// audited here is that the split holds for every W8xxx code there is — but the two halves earn
/// that differently, and only one of them is an invariant of a class. The quantitative half
/// quantifies over <see cref="LimitKind"/>, so a registry row added tomorrow inherits its assertion
/// from <see cref="ResourceLimitException"/>. The structural half has no enum and no single
/// constructor: six of its codes come from <see cref="InvalidContainerException"/> and W8112 is
/// assembled by <see cref="SandboxPolicy.Validate"/>, a third site in neither exception class. So
/// the structural set is read out of FS-12's own warning table instead — its <c>exit</c> column —
/// each code is driven at the site that builds it, and
/// <see cref="Every_code_FS12_publishes_is_quantitative_structural_or_named_as_neither"/> partitions
/// that table, so a code in neither half cannot sit in it unasserted. The end-to-end drives over
/// FS-12's hostile fixtures stay in <see cref="SecFixtureTests"/>, which owns them and owns the one
/// documented carve-out they need (three of those fixtures put their payload in a part no
/// relationship declares, so a graph-driven run never opens it and exits 0 — a nuance a second copy
/// of the drive here would have to restate, and would then be free to restate wrongly).</para>
/// </remarks>
public sealed partial class Fs01ExitMappingTests
{
    /// <summary>
    /// §7's five invalid-input codes, in the order the FS's sentence writes them. Each has a drive
    /// in <see cref="InvalidInput"/> that reaches its refusal.
    /// </summary>
    private static readonly string[] Section7InvalidInputCodes =
    [
        ParseWarnings.NotAZipArchive,
        ParseWarnings.OleCompoundFile,
        ParseWarnings.RequiredPartMissing,
        ParseWarnings.MalformedRequiredPart,
        ParseWarnings.BinaryWorkbookRefused,
    ];

    /// <summary>
    /// FS-12 §5's structural half as the front expects it: the W8xxx codes that are hostility
    /// rather than a tunable quantity. Read back against FS-12's <c>exit</c> column in
    /// <see cref="Every_structural_rejection_is_invalid_input_exit_three"/> rather than trusted —
    /// this list records what the seven are today, it is not the reason they are seven.
    /// </summary>
    private static readonly string[] Fs12StructuralCodes =
    [
        SecurityWarnings.InvalidPartName,
        SecurityWarnings.DuplicatePartName,
        SecurityWarnings.LocalHeaderMismatch,
        SecurityWarnings.UnsupportedZipFeature,
        SecurityWarnings.DtdProhibited,
        SecurityWarnings.UndecodableEntryData,
        SecurityWarnings.SandboxOptionDisabled,
    ];

    /// <summary>
    /// The W8xxx codes in neither half of §5's split, with the reason each is out. A list rather than
    /// a predicate: a code escaping the split is a decision, and a decision belongs somewhere a
    /// person has to write it down.
    /// </summary>
    private static readonly string[] Fs12OutsideTheSplit =
    [
        // FS-12 §9. Host cancellation is not a breach of anything — no limit was passed and no
        // container was hostile — so §5's sentence does not reach it. It still ends the run at
        // exit 4 with the outputs deleted, and the site that builds it is Rendlio.Engine's output
        // protocol, outside the projects this front owns.
        SecurityWarnings.Cancelled,

        // FS-12 §3.1 step 8. A damaged part is named and the conversion goes on, so neither code
        // ends a run: they are `warn`, and exit 1 is the ladder's answer to them.
        SecurityWarnings.DamagedPart,
        SecurityWarnings.PartsNotChecked,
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

    /// <summary>
    /// The FS-12 §5 rows this assembly does not enforce and whose breach is not a refusal: FS-04
    /// §8's three CF caps, whose breach skips the sheet's remaining rules and lets the conversion
    /// finish (W2512, an <c>F-CF-*</c> occurrence with status <c>skipped</c>).
    /// </summary>
    /// <remarks>
    /// A list rather than a predicate, for the reason <see cref="Fs12OutsideTheSplit"/> gives: a row
    /// escaping §5's exit-4 rule is a decision, and a decision belongs somewhere a person has to
    /// write it down. Read back in
    /// <see cref="The_rows_FS_12_registers_for_another_module_are_exactly_the_ones_it_does_not_publish"/>
    /// rather than trusted, so a fourth such row cannot arrive unnoticed; the other half of their
    /// wiring — that W2512 is a code FS-04's own table publishes — is
    /// <c>Rendlio.Layout.Tests.CfCapRegistryTests</c>, the one assembly that can see both tables.
    /// </remarks>
    private static readonly LimitKind[] Fs04GracefulLimits =
        [LimitKind.CfRulesPerSheet, LimitKind.CfStatsDomainCells, LimitKind.CfEvaluations];

    /// <summary>Every FS-12 §5 row whose breach refuses the conversion — the exit-4 class.</summary>
    public static TheoryData<LimitKind> QuantitativeLimits
    {
        get
        {
            var data = new TheoryData<LimitKind>();
            foreach (LimitKind kind in Enum.GetValues<LimitKind>())
            {
                if (!Fs04GracefulLimits.Contains(kind))
                {
                    data.Add(kind);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(InvalidInputCodes))]
    public void Each_code_section_7_names_ends_the_run_at_exit_three(string code)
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
    public void The_invalid_input_list_is_exactly_the_codes_the_FS_writes()
    {
        // Read out of FS-01 §7 rather than trusted from the TheoryData above, the same discipline
        // ParseWarningsTests.FsTable applies to the warning table: a code added to §7's sentence
        // has to arrive here as a failure, not as a row nobody added.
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
        // stopped doing so would show up. The class's invariant, precisely — not every row's
        // runtime arm: FS-12 §11.2's image-pixel breach warns and continues, so W8106 is the one
        // row that never builds this exception. That carve-out is pinned as a carve-out in
        // `Every_code_FS12_publishes_is_quantitative_structural_or_named_as_neither`, and the
        // behaviour behind it is FS-12's front to drive.
        GuardFault fault = new ResourceLimitException(kind, Filler).Fault;

        fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit, kind.ToString());
        fault.ExitCode.ShouldBe(4, kind.ToString());
        fault.Code.ShouldBe(ResourceLimitRegistry.For(kind).WarningCode, kind.ToString());
        fault.Severity.ShouldBe(WarningSeverity.Error, kind.ToString());
    }

    [Fact]
    public void The_rows_FS_12_registers_for_another_module_are_exactly_the_ones_it_does_not_publish()
    {
        // §5 is "the single source of truth for every quantitative limit in Rendlio", so it carries
        // rows another FS module defines and enforces. Those rows carry that module's warning code,
        // which is how they are told apart from FS-12's own — and the split has to be read out of
        // the tables rather than written down twice, because a row registered under a code no
        // message table knows would be a limit whose breach could not be reported at all, and
        // neither module's suite would see it.
        LimitKind[] notPublishedHere =
        [
            .. ResourceLimitRegistry.All
                .Where(static row => !SecurityWarnings.Messages.Contains(row.WarningCode))
                .Select(static row => row.Kind),
        ];

        notPublishedHere.ShouldBe(Fs04GracefulLimits);

        // And they are the graceful ones, which is the property `QuantitativeLimits` excludes them
        // for: FS-12 §5 maps its own rows to exit 4, and these three do not refuse anything.
        foreach (LimitKind kind in Fs04GracefulLimits)
        {
            ResourceLimitRegistry.For(kind).WarningCode.ShouldBe("W2512", kind.ToString());
        }
    }

    [Fact]
    public void Every_structural_rejection_is_invalid_input_exit_three()
    {
        // The other half of the split — the container checks no environment variable makes
        // acceptable. It has no enum to quantify over, so the set is read out of FS-12's warning
        // table by its `exit` column: the discipline
        // `The_invalid_input_list_is_exactly_the_codes_the_FS_writes` applies to §7's five,
        // for the reason it gives — a code the FS publishes at exit 3 has to arrive here as a
        // failure, not as a row nobody added.
        string[] published = Fs12CodesPublishedAtExit("3");

        published.ShouldBe(Fs12StructuralCodes);

        foreach (string code in published)
        {
            foreach (GuardFault fault in StructuralRefusals(code))
            {
                fault.Code.ShouldBe(code);
                fault.Severity.ShouldBe(WarningSeverity.Error, code);
                fault.Terminal.ShouldBe(TerminalCondition.InvalidInput, code);
                fault.ExitCode.ShouldBe(3, code);
            }
        }
    }

    [Fact]
    public void Every_code_FS12_publishes_is_quantitative_structural_or_named_as_neither()
    {
        // What makes "the split holds for every code" a fact rather than a hope. Each half sweeps
        // its own set exhaustively, and between them they would still miss a code that is in
        // FS-12's table and in neither set: it would collect no assertion from either sweep, and
        // nothing would say so. So the table is partitioned here and the remainder has to be
        // named. Partitioning the table partitions the shipped codes, because
        // `Fs12OpenDecisionTests` pins the two against each other in both directions.
        string[] published = Fs12PublishedCodes();

        // FS-12's own rows, and not every registry row: §5 also carries the three FS-04 §8 caps,
        // whose code W2512 is FS-04's and appears nowhere in the table being partitioned here.
        // `The_rows_FS_12_registers_for_another_module_are_exactly_the_ones_it_does_not_publish`
        // is what keeps that filter from quietly swallowing an FS-12 code with no template.
        string[] quantitative =
        [
            .. ResourceLimitRegistry.All
                .Where(static row => SecurityWarnings.Messages.Contains(row.WarningCode))
                .Select(static row => row.WarningCode),
        ];

        published.ShouldNotBeEmpty();

        string[] unclassified =
        [
            .. published
                .Except(quantitative, StringComparer.Ordinal)
                .Except(Fs12StructuralCodes, StringComparer.Ordinal)
                .Except(Fs12OutsideTheSplit, StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        unclassified.ShouldBeEmpty(
            "FS-12 §5 splits W8xxx into quantitative (exit 4) and structural (exit 3): put each of "
            + $"these in the registry or in {nameof(Fs12StructuralCodes)}, or name it in "
            + $"{nameof(Fs12OutsideTheSplit)} with the reason it is neither.");

        // Disjoint as well as total: a code in two buckets is two sweeps asserting different arms
        // for it, and whichever of them is wrong still passes on its own.
        quantitative.Intersect(Fs12StructuralCodes, StringComparer.Ordinal).ShouldBeEmpty();
        Fs12OutsideTheSplit.Intersect(quantitative, StringComparer.Ordinal).ShouldBeEmpty();
        Fs12OutsideTheSplit.Intersect(Fs12StructuralCodes, StringComparer.Ordinal).ShouldBeEmpty();

        // The exit-4 arm read back the way the exit-3 arm is, which pins both carve-outs at once:
        // W8106 is the one registry row FS-12 does *not* publish at 4 (§11.2 skips the image and
        // continues, and §5 names it as the single exception it is), and W8111 is the one code
        // published at 4 that is not a registry row at all.
        Fs12CodesPublishedAtExit("4").Order(StringComparer.Ordinal).ShouldBe(
            quantitative
                .Except([SecurityWarnings.ImagePixelsExceeded], StringComparer.Ordinal)
                .Append(SecurityWarnings.Cancelled)
                .Order(StringComparer.Ordinal));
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
        // ReportStatus or an exit code in the three projects FrontSource scans is listed with the
        // reason it is there, so a reader that grew its own mapping is a failure here rather than
        // a divergence somebody notices from a support ticket.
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

        // §1.1's binary main part, driven from the committed fixture that exists for it.
        ParseWarnings.BinaryWorkbookRefused =>
            GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.XlsbRefusal)),

        _ => throw new InvalidOperationException(
            $"'{code}' is in InvalidInputCodes with no drive: add one rather than dropping the row."),
    };

    /// <summary>
    /// Every fault a structural code is actually built with, at the site or sites that build it.
    /// </summary>
    /// <param name="code">One of <see cref="Fs12StructuralCodes"/>.</param>
    /// <returns>The faults to assert the split over.</returns>
    private static IReadOnlyList<GuardFault> StructuralRefusals(string code) => code switch
    {
        // The third construction site, and the reason this half is a set rather than a class
        // invariant: FS-12 §16's refusal is assembled by SandboxPolicy.Validate and handed back
        // for the caller to report, so restating the constructor here would audit this test's own
        // opinion of it. Driven over the whole deny-list — SandboxPolicyTests owns what that list
        // contains, this gate owns where its verdict lands in §7's mapping.
        SecurityWarnings.SandboxOptionDisabled =>
        [
            .. SandboxPolicy.DenyList.Select(static row =>
                SandboxPolicy.On.Validate(row.Option, row.DeniedValue).ShouldNotBeNull(row.Denied)),
        ],

        _ => [InvalidContainerException.Security(code, Filler).Fault],
    };

    /// <summary>Every W8xxx code FS-12's warning table publishes, in table order.</summary>
    /// <returns>The codes.</returns>
    private static string[] Fs12PublishedCodes() =>
        [.. Fs12WarningRow().Matches(Fs12Document()).Select(static row => row.Groups["code"].Value)];

    /// <summary>The codes FS-12's warning table publishes with a given exit column, in table order.</summary>
    /// <param name="exit">The <c>exit</c> cell, trimmed — <c>"3"</c> or <c>"4"</c>.</param>
    /// <returns>The codes.</returns>
    private static string[] Fs12CodesPublishedAtExit(string exit) =>
    [
        .. from Match row in Fs12WarningRow().Matches(Fs12Document())
           where string.Equals(row.Groups["exit"].Value.Trim(), exit, StringComparison.Ordinal)
           select row.Groups["code"].Value,
    ];

    /// <summary>FS-12, read whole: the warning-row shape below appears in one table only.</summary>
    /// <returns>The document.</returns>
    private static string Fs12Document() => File.ReadAllText(Path.Combine(
        RepoPaths.Root,
        "docs",
        "FS",
        "FS-12-security-hostile-files.md"));

    /// <summary>FS-01 §7's exit-mapping bullet, sliced out of the normative document.</summary>
    private static string Fs01SectionSeven()
    {
        const string Heading = "## 7. Determinism and error mapping";

        string document = File.ReadAllText(Path.Combine(
            RepoPaths.Root,
            "docs",
            "FS",
            "FS-01-parsing-model-styles.md"));

        int start = document.IndexOf(Heading, StringComparison.Ordinal);

        // Checked, because an unchecked -1 slices as `document[-1..]` and the reader gets an
        // ArgumentOutOfRangeException where they needed the name of the heading that moved.
        start.ShouldBeGreaterThanOrEqualTo(0, $"FS-01 has no heading '{Heading}'");

        string section = document[start..];

        string bullet = section
            .Split('\n')
            .Single(static line => line.Contains("Exit mapping from this module", StringComparison.Ordinal));

        bullet.ShouldNotBeNullOrWhiteSpace();
        return bullet;
    }

    [GeneratedRegex(@"W[0-9]{4}", RegexOptions.CultureInvariant)]
    private static partial Regex WarningCode();

    /// <summary>
    /// A row of FS-12's §Warning codes table:
    /// <c>| code | severity | "template" | when | exit |</c>. The quoted template is what makes
    /// the row separable from the prose either side of it — the shape
    /// <c>Fs12OpenDecisionTests.WarningRow</c> uses, for the same table.
    /// </summary>
    [GeneratedRegex(
        @"^\|\s*(?<code>W[0-9]{4})\s*\|[^|]*\|\s*""[^""]*""\s*\|[^|]*\|(?<exit>[^|]*)\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Fs12WarningRow();
}
