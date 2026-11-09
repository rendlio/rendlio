using System.Globalization;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The report half of FS-02's <c>NUM/builtins</c>, read through the real emitter.
/// </summary>
/// <remarks>
/// <para><b>Why a NUM fixture is read from this project.</b> §16 requires a fallback id to raise
/// <b>W2103</b> and grade <c>F-NUM-builtin</c> <c>approximated</c>, and FS-02 §5's carrier table
/// puts that emitter at id → code resolution — "upstream of <c>Compile</c>", which is
/// <see cref="StyleTableReader"/>. FS-02's own test project cannot reach it: its module returns
/// <see cref="FormatDiagnostic"/> and §1's <c>DiagnosticKind</c> has no member for this half of
/// W2103 precisely because it fires before a <c>CompiledFormat</c> exists. So the fixture's
/// rendering clauses run there and its reporting clauses run here, and the fixture README lists
/// which is which.</para>
/// <para><b>What this adds over <see cref="XfResolutionFixtureTests"/>.</b> That file already reads
/// <c>STY/numfmt-builtin-ids</c>, which names ids 0–49 with <b>one</b> <c>cellXfs</c> entry each —
/// so "once per id" cannot fail there, because no id is referenced twice. <c>NUM/builtins</c> is
/// the workbook where it can: it puts two entries on id 30, reaches past the implicit range into
/// 50–58, and declares a <c>numFmt</c> over a <em>reserved</em> id rather than a pinned one. Three
/// arms of §16 that had no falsifying workbook until this fixture landed.</para>
/// </remarks>
public sealed class NumBuiltinsFixtureTests
{
    /// <summary>FS-02's built-in fixture, named here because <c>StyleFixtures</c> does not own it.</summary>
    private const string Builtins = "NUM/builtins";

    /// <summary>
    /// The reserved id <c>NUM/builtins</c> puts two <c>cellXfs</c> entries on. How many entries it
    /// puts there is read off the workbook rather than named here: the cardinality claim is vacuous
    /// if the workbook stopped repeating the id, so that premise is asserted, not assumed.
    /// </summary>
    private const int RepeatedReservedId = 30;

    /// <summary>The reserved id the fixture reaches above §16's implicit range.</summary>
    private const int ReservedIdAboveTheImplicitRange = 50;

    /// <summary>
    /// How many distinct ids of this workbook resolve through one of §16.2's aliases: 23–36 (the
    /// reserved block inside the sweep) and 50. Id 58 is a sixteenth aliased id the workbook names
    /// and is <b>not</b> counted — its <c>numFmt</c> declaration wins, which is the assertion two
    /// tests down. Ids 41–44 were counted here until RE-777 pinned them.
    /// </summary>
    private const int FallbackIdCount = 15;

    /// <summary>
    /// How many distinct ids of this workbook resolve to a code Excel composes from the machine
    /// (§16.3): the thirteen pinned ones, all of which this workbook names, plus the eleven
    /// reserved ids that inherit it through an alias onto id 14 or id 21 — 27–36 and 50. Id 58
    /// again is not counted, and this workbook overrides no machine-composed id, so unlike
    /// <c>STY/numfmt-builtin-ids</c> every one of the thirteen reports.
    /// </summary>
    private const int MachineComposedIdCount = 24;

    [Fact]
    public void Two_cellXfs_entries_on_one_reserved_id_raise_W2103_once()
    {
        // FS-02 §16's cardinality rule — "emit W2103 once per id" — against the first workbook in
        // the repo that can break it. The premise is asserted first: if the fixture stopped
        // carrying two entries on the id, "one warning" would be true for the wrong reason.
        StyleRunResult run = Run();

        run.Table.CellFormats
            .Count(format => format.NumberFormatId == RepeatedReservedId)
            .ShouldBe(
                2,
                "NUM/builtins puts a second cellXfs entry on one reserved id so that once-per-id "
                + "is falsifiable; without it this test asserts nothing");

        BuiltInFormatCodes.Resolve(run.Table.NumberFormats, RepeatedReservedId).Origin
            .ShouldBe(NumberFormatOrigin.Approximated);
        Approximations(run)
            .Count(message => string.Equals(
                message,
                ApproximationMessage(RepeatedReservedId, BuiltInFormatCodes.ReservedDateFallback),
                StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_reserved_id_above_the_implicit_range_is_reported_like_the_ones_below_it()
    {
        // §16 indexes 0–58 while only 0–49 are implicit, and every fixture before this one stopped
        // at 49. §16.2's alias table does not: "27–31, 36, 50–58 → id 14". One id from the upper
        // half, resolved and reported exactly as its lower-half twins are — both warnings, since
        // id 14 is machine-composed and the alias carries that with it.
        StyleRunResult run = Run();

        BuiltInFormatCodes.Resolve(run.Table.NumberFormats, ReservedIdAboveTheImplicitRange).ShouldBe(
            new EffectiveNumberFormat(
                ReservedIdAboveTheImplicitRange,
                BuiltInFormatCodes.ReservedDateFallback,
                NumberFormatOrigin.Approximated,
                MachineComposed: true));

        Approximations(run).ShouldContain(ApproximationMessage(
            ReservedIdAboveTheImplicitRange,
            BuiltInFormatCodes.ReservedDateFallback));
        MachineComposed(run).ShouldContain(MachineComposedMessage(
            ReservedIdAboveTheImplicitRange,
            BuiltInFormatCodes.ReservedDateFallback));

        // And it is a built-in to FS-01's ladder too, so it is not also a W2001.
        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
    }

    [Fact]
    public void The_reserved_time_ids_render_a_time_where_their_block_neighbours_render_a_date()
    {
        // The correction RE-34 forced, at the id tier and in the one workbook that carries both
        // groups on the SAME serial. Until then §16 called the whole 27–36 block dates and these
        // four printed `1/1/2023` for a cell Excel resolves to a long time.
        //
        // Asserted as a contrast rather than as four codes: what makes this a finding is that
        // 32–35 and their neighbours differ, so the neighbours are read too and the two answers
        // are required to be different strings. Four ShouldBes on `h:mm:ss` alone would still pass
        // if the whole block had been moved onto id 21 by mistake.
        StyleRunResult run = Run();

        foreach (int id in Enumerable.Range(32, 4))
        {
            BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).ShouldBe(
                new EffectiveNumberFormat(
                    id,
                    BuiltInFormatCodes.ReservedTimeFallback,
                    NumberFormatOrigin.Approximated,
                    MachineComposed: true),
                Invariant(id));
        }

        foreach (int id in (int[])[27, 28, 29, 30, 31, 36])
        {
            BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).Code.ShouldBe(
                BuiltInFormatCodes.ReservedDateFallback,
                Invariant(id));
        }

        BuiltInFormatCodes.ReservedTimeFallback.ShouldNotBe(BuiltInFormatCodes.ReservedDateFallback);

        // The alias targets, so the contrast is anchored to §16.2's ids rather than to two strings
        // that happen to differ today.
        BuiltInFormatCodes.ReservedAliases[33].ShouldBe(21);
        BuiltInFormatCodes.ReservedAliases[31].ShouldBe(14);
    }

    [Fact]
    public void Every_machine_composed_id_reports_once_and_the_two_warnings_are_independent()
    {
        // §16.3's cardinality rule, and the claim §16.3 spells out that nothing else in the tree
        // can break: W2103 and W2112 are not exclusive. Eleven of this workbook's ids owe both —
        // the reserved ids that alias a machine-composed one — and a reader that filtered one list
        // out of the other would emit only the first.
        StyleRunResult run = Run();

        int[] composed =
        [
            .. run.Table.CellFormats
                .Select(static format => format.NumberFormatId)
                .Distinct()
                .Where(id => BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).MachineComposed)
                .Order(),
        ];

        composed.Length.ShouldBe(MachineComposedIdCount);
        MachineComposed(run).ShouldBe(
            [
                .. composed.Select(id => MachineComposedMessage(
                    id,
                    BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).Code)),
            ],
            ignoreOrder: true);

        // The overlap, named: every id in 27–36 and 50 is in both lists, and the counts say so from
        // both sides — so neither warning can be suppressing the other.
        int[] both = [.. composed.Where(id =>
            BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).Origin
                == NumberFormatOrigin.Approximated)];

        both.ShouldBe([.. Enumerable.Range(27, 10), ReservedIdAboveTheImplicitRange]);
        foreach (int id in both)
        {
            string code = BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).Code;

            Approximations(run).ShouldContain(ApproximationMessage(id, code), Invariant(id));
            MachineComposed(run).ShouldContain(MachineComposedMessage(id, code), Invariant(id));
        }

        // Ids 23–26 are the control: aliased, so approximated, but onto id 0 — which no regional
        // setting moves. They owe W2103 and no W2112, which is what stops "aliased" and
        // "machine-composed" from being the same predicate spelled twice.
        foreach (int id in Enumerable.Range(23, 4))
        {
            composed.ShouldNotContain(id);
            Approximations(run).ShouldContain(
                ApproximationMessage(id, BuiltInFormatCodes.General),
                Invariant(id));
        }
    }

    [Fact]
    public void A_declared_numFmt_on_a_reserved_id_wins_and_takes_its_W2103_with_it()
    {
        // §16's closing sentence over the arm STY/numfmt-builtin-ids cannot reach: it overrides a
        // *pinned* id, where this workbook overrides a *reserved* one. The difference is what is
        // displaced — a fallback rather than a code — and therefore that the override also silences
        // a warning the id would otherwise have earned.
        StyleRunResult run = Run();
        (int id, string code) = run.Table.NumberFormats.Single();

        BuiltInFormatCodes.Resolve(null, id).Origin.ShouldBe(
            NumberFormatOrigin.Approximated,
            "the fixture overrides a reserved id on purpose; a pinned one would not test this");
        BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).ShouldBe(
            new EffectiveNumberFormat(id, code, NumberFormatOrigin.Custom));

        // The silence is the claim (FS-01 §6.3: "no warning"), so it is asserted about this id
        // rather than about the run — nineteen other ids of this workbook do warn.
        Approximations(run).ShouldNotContain(
            ApproximationMessage(id, BuiltInFormatCodes.ReservedDateFallback));
        Approximations(run).ShouldNotContain(ApproximationMessage(id, code));
    }

    [Fact]
    public void The_workbook_reports_one_W2103_per_fallback_id_and_one_graded_occurrence()
    {
        // The whole run, in the shape FS-01's fixture-table row states for its sibling: N warnings,
        // one `approximated` occurrence of F-NUM-builtin, exit 1 — an approximation is
        // rendered-with-warnings, never unsupported content. The exact set rather than the count,
        // because an equal-sized list naming a pinned id would pass a count check and "no W2103 for
        // an id §16 pins a code for" is half of what this fixture is built to catch.
        StyleRunResult run = Run();

        int[] fallback =
        [
            .. run.Table.CellFormats
                .Select(static format => format.NumberFormatId)
                .Distinct()
                .Where(id => BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).Origin
                    == NumberFormatOrigin.Approximated)
                .Order(),
        ];

        fallback.Length.ShouldBe(FallbackIdCount);
        Approximations(run).ShouldBe(
            [
                .. fallback.Select(id => ApproximationMessage(
                    id,
                    BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).Code)),
            ],
            ignoreOrder: true);

        FeatureEntry entry = run.Feature(Features.F_NUM_Builtin, FeatureStatus.Approximated);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(
            StyleTableReader.ApproximatedNumberFormatDetail
            + " "
            + StyleTableReader.MachineComposedNumberFormatDetail);
        run.HasFeature(Features.F_NUM_Builtin, FeatureStatus.Rendered).ShouldBeFalse();
        run.Status.ShouldNotBe(ReportStatus.UnsupportedContent);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void No_pinned_id_the_workbook_uses_is_approximated()
    {
        // The other direction of the partition, over the thirty-six ids §16 prints a code for: the
        // id resolved, nothing was substituted, and this stage owes the report no W2103. A pinned
        // id that started warning would mean §16's table lost a row.
        //
        // W2112 is a different question and deliberately not asserted away here: thirteen of the
        // pinned ids ARE machine-composed and do report, which is §16.3 rather than §16.2 — the
        // test above owns that half.
        StyleRunResult run = Run();

        foreach (int id in run.Table.CellFormats.Select(static format => format.NumberFormatId).Distinct())
        {
            if (!BuiltInFormatCodes.Pinned.TryGetValue(id, out string? code))
            {
                continue;
            }

            BuiltInFormatCodes.Resolve(run.Table.NumberFormats, id).ShouldBe(
                new EffectiveNumberFormat(
                    id,
                    code,
                    NumberFormatOrigin.BuiltIn,
                    BuiltInFormatCodes.MachineComposedIds.Contains(id)),
                Invariant(id));
            Approximations(run).ShouldNotContain(ApproximationMessage(id, code), Invariant(id));
        }
    }

    /// <summary>The fixture read the way the engine reads it, styles part and all.</summary>
    private static StyleRunResult Run() =>
        StyleRun.BuildFile(RepoPaths.FixtureInput(Builtins));

    /// <summary>Every W2103 message the run recorded, as the composed table worded them.</summary>
    private static IReadOnlyList<string> Approximations(StyleRunResult run) =>
    [
        .. run.Warnings
            .Where(static warning => string.Equals(
                warning.Code,
                NumberFormatWarnings.BuiltInApproximated,
                StringComparison.Ordinal))
            .Select(static warning => warning.Message),
    ];

    /// <summary>
    /// W2103 as FS-02's own row words it, formatted through the report's table rather than spelled
    /// here — the wording is FS-02's and a second copy of it in a test would drift silently.
    /// </summary>
    private static string ApproximationMessage(int id, string code) =>
        NumberFormatMessages.Messages.Format(NumberFormatWarnings.BuiltInApproximated, [id, code]);

    /// <summary>Every W2112 message the run recorded, as the composed table worded them.</summary>
    private static IReadOnlyList<string> MachineComposed(StyleRunResult run) =>
    [
        .. run.Warnings
            .Where(static warning => string.Equals(
                warning.Code,
                NumberFormatWarnings.BuiltInMachineComposed,
                StringComparison.Ordinal))
            .Select(static warning => warning.Message),
    ];

    /// <summary>W2112 as FS-02's own row words it, formatted through the report's table.</summary>
    private static string MachineComposedMessage(int id, string code) =>
        NumberFormatMessages.Messages.Format(NumberFormatWarnings.BuiltInMachineComposed, [id, code]);

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
