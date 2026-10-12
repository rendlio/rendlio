namespace Rendlio.CliConformance.Tests;

/// <summary>
/// Why a test in this suite has no subject on the real CLI, in the words of the document that says
/// so. One constant per authority, so a skip is never a bare sentence somebody typed.
/// </summary>
/// <remarks>
/// <para>The suite is binary-agnostic: the same assembly runs against the stub today and the real
/// CLI at swap day, selected by <c>CLI_UNDER_TEST</c> with <c>CLI_UNDER_TEST_KIND</c> choosing the
/// per-row trigger (CONFORMANCE.md §2's two trigger columns). Most rows have the same trigger on
/// both binaries — "same bytes in, same code out" — and simply run twice. A handful do not, because
/// CONFORMANCE.md gives them a stub-only trigger and records the real one as open, and those are
/// the reasons below.</para>
/// <para><strong>Why a skip and not a failure.</strong> A skipped contract does read as a kept one,
/// which is why the mechanism is three things and not one: the reason string names the document
/// that owes the answer, <see cref="RealLegRosterTests"/> pins the roster so a skip can never be
/// added without editing a list somebody reviews, and <see cref="CliUnderTest.StubOnlyHook"/> and
/// <see cref="CliUnderTest.RequireStubBinary"/> still fail loudly for a row that reaches a stub-only
/// trigger without carrying the attribute. What a bare failure would buy instead is a permanently
/// red real leg from the day it is switched on, which is a signal nobody reads.</para>
/// </remarks>
internal static class RealLegGaps
{
    /// <summary>
    /// CONFORMANCE.md OPEN-B — rows T9 (timeout) and T10 (internal error). Both cells read
    /// <c>[OPEN — decide via issue]</c>: the real binary has no test hook, and whether the apps
    /// lane may drive a timeout from the engine's generated <c>SEC-timeout-1m-rows</c> fixture is a
    /// question for the M1 team. Filed as RFC-0001 §4 (work item RE-236); must be closed before
    /// swap day.
    /// </summary>
    internal const string OpenB =
        "CONFORMANCE.md OPEN-B: rows T9/T10 have no real-CLI trigger — the real binary has no test "
        + "hook, and the fixture-reuse question is with the M1 team (RFC-0001 §4, RE-236). OPEN-B "
        + "must be closed before swap day.";

    /// <summary>
    /// CONFORMANCE.md §2 row T8 — the real trigger is an FS-12 zip-bomb fixture from
    /// <c>spec/fixtures/SEC/</c>, "once available from the engine repo". Which fixture is part of
    /// the same answer OPEN-B is waiting for: RFC-0001 §4 records that the cell's
    /// <c>SEC-zip-bomb</c> does not exist — the tree carries <c>ratio-bomb</c>, <c>entry-bomb</c>
    /// and <c>total-bomb</c> — and that the correction lands with the M1 team's reply. Correcting
    /// the cell here is not this item's to do: CONFORMANCE.md §2 is edited when the answer arrives.
    /// </summary>
    internal const string OpenBZipBombFixture =
        "CONFORMANCE.md §2 row T8: the real-CLI trigger is an FS-12 zip-bomb fixture from "
        + "spec/fixtures/SEC/, and which one is part of OPEN-B's answer (RFC-0001 §4, RE-236 — "
        + "there is no SEC-zip-bomb; the tree has ratio-bomb, entry-bomb and total-bomb).";

    /// <summary>
    /// CONFORMANCE.md §3 — the <c>PLAY_*</c> hooks exist only on the stub. §3, verbatim: "the real
    /// CLI never reads <c>PLAY_*</c> vars", so a hook's own contract has no subject on the real
    /// binary rather than an unanswered one.
    /// </summary>
    internal const string PlayHooks =
        "CONFORMANCE.md §3: the PLAY_* hooks are stub-only and \"the real CLI never reads PLAY_* "
        + "vars\", so this hook's contract has no subject on the real binary.";

    /// <summary>
    /// CONFORMANCE.md §2's "Stub sandbox/limit fidelity notes" paragraph — claims about how the
    /// <em>stub</em> implements ground FS-12 §16 gives the real CLI. The row T14 cell names the real
    /// binary's authority for the same ground: "the engine's own <c>SEC-sandbox-options</c>
    /// fixture, not re-tested here".
    /// </summary>
    internal const string StubFidelityNotes =
        "CONFORMANCE.md §2's stub sandbox/limit fidelity notes: the subject is the stub's own "
        + "implementation of ground FS-12 §16 gives the real CLI, whose authority is the engine's "
        + "own SEC-sandbox-options fixture (CONFORMANCE.md §2 row T14).";

    /// <summary>
    /// The <c>Skip</c> value for a stub-only test: <see langword="null"/> — run it — unless
    /// <c>CLI_UNDER_TEST_KIND</c> is exactly <c>real</c>.
    /// </summary>
    /// <remarks>
    /// Exactly <c>real</c>, and no other value, deliberately. A typo (<c>Stub</c>, <c>reaL</c>,
    /// <c>rael</c>) must not be able to silently retire every stub-only row and leave the leg
    /// reading green; here it makes them run, and
    /// <see cref="BinaryUnderTestTests.The_kind_of_binary_under_test_is_one_this_suite_knows"/> is
    /// what turns the typo itself into a red.
    /// </remarks>
    /// <param name="reason">One of the constants above.</param>
    /// <returns>The skip reason, or <see langword="null"/> to run the test.</returns>
    internal static string? SkipWhenTheBinaryIsReal(string reason) =>
        string.Equals(CliUnderTest.Kind, CliUnderTest.RealKind, StringComparison.Ordinal)
            ? $"CLI_UNDER_TEST_KIND={CliUnderTest.RealKind}. {reason}"
            : null;
}
