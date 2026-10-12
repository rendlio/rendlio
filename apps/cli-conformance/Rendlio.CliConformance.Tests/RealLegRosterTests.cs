using System.Reflection;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The roster of tests that do not run against the real CLI, pinned. Which contracts a leg
/// <em>declines</em> to check is itself a contract, and this is where it is written down.
/// </summary>
/// <remarks>
/// <para>A skipped contract reads as a kept one — that is the whole hazard of the skip mechanism
/// this suite needs in order to be binary-agnostic (CONFORMANCE.md gives rows T8–T10 a stub-only
/// trigger, and the <c>PLAY_*</c> hooks have no subject on the real binary at all). Without a
/// roster, a red row on the real leg could be quieted by adding an attribute, and swap day would be
/// proven by a suite that had stopped asserting the thing that failed.</para>
/// <para>So the exemption list is data, in one place, and the tests below hold it from both
/// sides: nothing may be exempt that is not on this list, and every entry must still exist. Adding
/// a skip means editing a list a reviewer reads, which is the point. The <c>Row</c> trait
/// vocabulary below is the same argument for the other list this class owns — which rows exist at
/// all — and is held the same way.</para>
/// <para>Reflection rather than a hand-kept count: a new stub-only test in any class lands here
/// whether or not its author thought about the real leg.</para>
/// </remarks>
[Trait("Row", "roster")]
public sealed class RealLegRosterTests
{
    /// <summary>
    /// Every test in this assembly that does not run against the real CLI, and the reason it
    /// claims. Grouped by the document that owes the answer; both sides are sorted before
    /// comparison, so the order below is for reading rather than for the assertion.
    /// </summary>
    private static readonly (string Test, string Reason)[] Roster =
    [
        // CONFORMANCE.md §2 — the three rows whose real trigger the table leaves open.
        ($"{nameof(ContractMatrixTests)}.T10_an_internal_error_exits_5_and_asks_for_an_issue",
            RealLegGaps.OpenB),
        ($"{nameof(ContractMatrixTests)}.T8_a_resource_limit_deletes_the_output_and_reports_resource_limit",
            RealLegGaps.OpenBZipBombFixture),
        ($"{nameof(ContractMatrixTests)}.T9_a_timeout_reports_resource_limit_and_carries_W8109",
            RealLegGaps.OpenB),

        // CONFORMANCE.md §2's stub sandbox/limit fidelity notes.
        ($"{nameof(StubFidelityTests)}.The_forced_resource_limit_reports_W8110_with_the_FS12_byte_template",
            RealLegGaps.StubFidelityNotes),
        ($"{nameof(StubFidelityTests)}.The_sandbox_acknowledgement_is_caused_by_the_env_var_and_not_a_constant",
            RealLegGaps.StubFidelityNotes),
        ($"{nameof(StubFidelityTests)}.The_sandbox_refuses_the_font_options_with_the_W8112_wording",
            RealLegGaps.StubFidelityNotes),

        // CONFORMANCE.md §3 — the two hooks no §2 row reaches.
        ($"{nameof(StubHookTests)}.PLAY_STUB_EXIT_0_simulates_a_licensed_clean_run_with_no_watermark_warning",
            RealLegGaps.PlayHooks),
        ($"{nameof(StubHookTests)}.PLAY_STUB_EXIT_2_forces_one_unsupported_feature_entry",
            RealLegGaps.PlayHooks),
    ];

    [Fact]
    public void Exactly_the_rostered_tests_are_stub_only_and_each_claims_the_rostered_reason()
    {
        StubOnlyTests().ShouldBe(
            [.. Roster.OrderBy(entry => entry.Test, StringComparer.Ordinal)],
            "The set of tests that skip against the real CLI has changed. Every one of them is a "
            + "contract this suite declines to check at swap day, so the list belongs in a diff: "
            + "add the entry to RealLegRosterTests.Roster, or take the attribute off.");
    }

    /// <summary>
    /// The <c>Row</c> trait vocabulary. <c>T1</c>–<c>T14</c> are CONFORMANCE.md §2's row ids; the
    /// rest name the things this suite asserts that §2 does not have a row for.
    /// </summary>
    /// <remarks>
    /// Held from three sides, because a vocabulary checked in one direction only is a list that can
    /// shrink: every test claims an entry
    /// (<see cref="Every_test_carries_exactly_one_known_Row_trait"/>), every entry is claimed by a
    /// test (<see cref="Every_known_Row_trait_is_carried_by_at_least_one_test"/>), and the row-id
    /// half is CONFORMANCE.md §2's own
    /// (<see cref="The_row_id_vocabulary_is_exactly_the_one_CONFORMANCE_md_section_2_declares"/>).
    /// </remarks>
    private static readonly string[] KnownRowTraits =
    [
        "T1", "T2", "T3", "T4", "T5", "T6", "T7", "T8", "T9", "T10", "T11", "T12", "T13", "T14",
        // Which binary, and that it answers at all — every leg runs these whatever else it selects.
        "seam",
        // The suite's own non-vacuity proofs: the fixtures' byte properties, the schema validator,
        // the standing assertions, this roster, and CONFORMANCE.md §4's own cross-references.
        "fixtures", "selftest", "roster", "doc",
        // Properties that hold across rows rather than within one.
        "determinism",
        // The stub-only ground of CONFORMANCE.md §3 and §2's fidelity notes.
        "hook", "fidelity",
    ];

    [Fact]
    public void Every_test_carries_exactly_one_known_Row_trait()
    {
        // A leg selects rows with `--filter Row=…` (CONFORMANCE.md §5's progressive leg is "rows
        // T4-T6, T11-T13"), so a test with no Row trait is one no filtered leg can ever run — it
        // would sit in the assembly looking like coverage. A misspelt value is the same failure
        // with a plausible-looking cause.
        string[] wrong =
        [
            .. TestMethods()
                .Select(static method => (Method: method, Traits: RowTraits(method)))
                .Where(static pair =>
                    pair.Traits.Length != 1 || !KnownRowTraits.Contains(pair.Traits[0], StringComparer.Ordinal))
                .Select(static pair => $"{Name(pair.Method)} -> [{string.Join(", ", pair.Traits)}]")
                .Order(StringComparer.Ordinal),
        ];

        wrong.ShouldBeEmpty(
            "Each test needs exactly one [Trait(\"Row\", …)] — on the method, or once on its class — "
            + $"with a value from RealLegRosterTests.KnownRowTraits ({string.Join(", ", KnownRowTraits)}).");
    }

    [Fact]
    public void Every_known_Row_trait_is_carried_by_at_least_one_test()
    {
        // The other direction, and the one that was missing. The test above proves every *test*
        // claims a known row; nothing proved every *row* is claimed by a test — so a row's method
        // could be deleted or renamed with nothing in the repo turning red. The stub leg would
        // simply count one lower (this assembly has no test-gate floor; spec/test-assemblies.json
        // is the engine manifest and does not cover apps/), the real leg selects by trait rather
        // than by name, and the roster above pins method names for T8–T10 only.
        //
        // Equality rather than containment, so it holds both ways: a row that loses its last test
        // is a contract nothing checks, and a trait retired from the vocabulary must lose its tests
        // in the same edit. Same shape as FixtureIntegrityTests' both-directions check on the
        // fixture set, for the same reason.
        TraitsInUse().ShouldBe(
            [.. KnownRowTraits.Order(StringComparer.Ordinal)],
            "The Row trait vocabulary and the traits the tests actually carry have diverged. A "
            + "CONFORMANCE.md §2 row with no test is a contract nothing checks — the seam is a test "
            + "suite, not folklore — and a vocabulary entry with no test is that one step earlier.");
    }

    [Fact]
    public void The_row_id_vocabulary_is_exactly_the_one_CONFORMANCE_md_section_2_declares()
    {
        // What anchors the fact above to something outside the suite. On its own, retiring a row is
        // two deletions inside this assembly — the method and the vocabulary entry — and §2 goes on
        // claiming the row. With this, the authority is the normative table itself: a row leaves the
        // suite only when it leaves the document that defines the seam, in a diff that says so.
        string[] declared =
            [.. ConformanceDocument.ContractTableRowIds().Order(StringComparer.Ordinal)];

        declared.ShouldNotBeEmpty(
            "§2's contract table parsed to no row ids at all, so this comparison would hold for any "
            + "vocabulary. Check the table's shape before trusting a green here.");

        KnownRowIds().ShouldBe(
            declared,
            "CONFORMANCE.md §2's row ids and RealLegRosterTests.KnownRowTraits have diverged. A row "
            + "added to the table needs a test carrying its id; a row deleted from the table needs "
            + "its test and its vocabulary entry to go with it.");
    }

    [Fact]
    public void No_test_in_this_suite_is_skipped_unconditionally()
    {
        // The other way to make a contract vanish quietly: `[Fact(Skip = "...")]`. A skip that is
        // not conditioned on the binary under test is a row nobody runs on either leg.
        string[] unconditional =
        [
            .. TestMethods()
                .Select(static method => (Method: method, Fact: method.GetCustomAttribute<FactAttribute>()))
                .Where(static pair =>
                    pair.Fact?.Skip is not null
                    && pair.Fact is not StubOnlyFactAttribute
                    && pair.Fact is not StubOnlyTheoryAttribute)
                .Select(static pair => Name(pair.Method))
                .Order(StringComparer.Ordinal),
        ];

        unconditional.ShouldBeEmpty(
            "Use [StubOnlyFact]/[StubOnlyTheory] with a RealLegGaps reason, which skips only "
            + "against the real binary and is rostered above.");
    }

    [Fact]
    public void Nothing_is_skipped_when_the_binary_under_test_is_the_stub()
    {
        // The stub leg is the one CI runs on every PR, and it is the leg that proves the suite. If
        // a stub-only attribute could skip there too, the acceptance criterion "suite green vs stub"
        // would be satisfiable by skipping everything.
        if (!string.Equals(CliUnderTest.Kind, CliUnderTest.StubKind, StringComparison.Ordinal))
        {
            RealLegGaps.SkipWhenTheBinaryIsReal(RealLegGaps.PlayHooks).ShouldNotBeNull(
                $"CLI_UNDER_TEST_KIND is '{CliUnderTest.Kind}', so a stub-only test must carry a "
                + "skip reason.");
            return;
        }

        string[] skipped =
        [
            .. TestMethods()
                .Where(static method => method.GetCustomAttribute<FactAttribute>()?.Skip is not null)
                .Select(Name)
                .Order(StringComparer.Ordinal),
        ];

        skipped.ShouldBeEmpty(
            "CLI_UNDER_TEST_KIND=stub is the leg every row was written for, so no row may skip on "
            + "it.");
    }

    /// <summary>The stub-only tests and the reason each claims, ordered by name.</summary>
    /// <returns>Class-qualified method name and reason.</returns>
    private static (string Test, string Reason)[] StubOnlyTests() =>
        [.. TestMethods()
            .Select(static method => (Method: method, Reason: StubOnlyReason(method)))
            .Where(static pair => pair.Reason is not null)
            .Select(static pair => (Name(pair.Method), pair.Reason!))
            .OrderBy(static entry => entry.Item1, StringComparer.Ordinal)];

    /// <summary>The distinct <c>Row</c> trait values the assembly's tests actually carry.</summary>
    /// <returns>The values, ordered.</returns>
    private static string[] TraitsInUse() =>
        [.. TestMethods()
            .SelectMany(RowTraits)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>
    /// The row-id half of <see cref="KnownRowTraits"/> — the entries that name a CONFORMANCE.md §2
    /// row rather than something the suite asserts on its own account.
    /// </summary>
    /// <returns>The ids, ordered.</returns>
    private static string[] KnownRowIds() =>
        [.. KnownRowTraits.Where(ConformanceDocument.IsRowId).Order(StringComparer.Ordinal)];

    /// <summary>The reason a method claims, or <see langword="null"/> if it is not stub-only.</summary>
    private static string? StubOnlyReason(MethodInfo method) =>
        method.GetCustomAttribute<StubOnlyFactAttribute>()?.Reason
        ?? method.GetCustomAttribute<StubOnlyTheoryAttribute>()?.Reason;

    /// <summary>
    /// The <c>Row</c> trait values in force for a test — its own and its class's.
    /// </summary>
    /// <remarks>
    /// Read from <see cref="CustomAttributeData"/> rather than from a <c>TraitAttribute</c>
    /// instance: xUnit's attribute discards its constructor arguments (the values reach the runner
    /// through a discoverer), so there is no <c>Name</c> or <c>Value</c> property to read.
    /// </remarks>
    /// <param name="method">The test method.</param>
    /// <returns>The values, in declaration order.</returns>
    private static string[] RowTraits(MethodInfo method) =>
        [.. method.GetCustomAttributesData()
            .Concat(method.DeclaringType!.GetCustomAttributesData())
            .Where(static data => data.AttributeType == typeof(TraitAttribute))
            .Where(static data =>
                data.ConstructorArguments.Count == 2
                && string.Equals(data.ConstructorArguments[0].Value as string, "Row", StringComparison.Ordinal))
            .Select(static data => (string)data.ConstructorArguments[1].Value!)];

    /// <summary>
    /// Every test method in the assembly. <c>[Theory]</c> derives from <c>[Fact]</c>, so one lookup
    /// finds both.
    /// </summary>
    /// <returns>The methods.</returns>
    private static IEnumerable<MethodInfo> TestMethods() =>
        typeof(RealLegRosterTests).Assembly
            .GetTypes()
            .SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(static method => method.GetCustomAttribute<FactAttribute>() is not null);

    private static string Name(MethodInfo method) =>
        $"{method.DeclaringType!.Name}.{method.Name}";
}
