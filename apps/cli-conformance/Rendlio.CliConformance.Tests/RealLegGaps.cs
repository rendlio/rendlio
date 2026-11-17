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
    /// CONFORMANCE.md OPEN-A — row T12's exit code and status. §2 gives the row exit <b>2</b> /
    /// <c>unsupported-content</c> after FS-16 §13's fixture expectation; FS-09 §3 classifies a VBA
    /// project as <c>skipped</c>, which the FS-09 §4 ladder does not take to exit 2. Two normative
    /// texts disagree, RFC-0001 §2 asks for a ruling, and until one lands the row's expectation is
    /// whatever CONFORMANCE.md states today (<see cref="VbaContract"/>) — a suite that pre-applied
    /// the RFC's recommendation would have made the ruling by commit.
    /// </summary>
    /// <remarks>
    /// Measured on the real binary the progressive leg arms (2026-11-12, <c>src/Rendlio.Cli</c> at
    /// <c>addeceb20</c>): <c>sheets diagnose vba.xlsm</c> exits <b>1</b> and reports <c>W1010</c>
    /// "VBA project present; macros are never executed." — the FS-09 side of the conflict, which is
    /// what RFC-0001 §2 recommends and what nothing has ruled. So the row is not failing against
    /// the real CLI; it is asking a question two documents answer differently, which is the same
    /// standing as OPEN-B's rows and is rostered the same way. Row T7 states the same expectation
    /// through the same <see cref="VbaContract"/> and would decline identically, and deliberately
    /// carries no skip: it is a convert row, no leg selects it against a real binary, and a skip no
    /// run observes is a declined contract with nothing to attribute it to. It arrives with the
    /// leg that runs convert rows (B2-20), by which time OPEN-A must be closed anyway.
    /// </remarks>
    internal const string OpenA =
        "CONFORMANCE.md OPEN-A: row T12's exit 2 / unsupported-content is FS-16 §13's expectation "
        + "and FS-09 §3 classifies a VBA project as skipped, which the FS-09 §4 ladder does not "
        + "take to exit 2. The real binary follows FS-09 (exit 1, W1010). Two normative texts "
        + "disagree and RFC-0001 §2 (RE-236) asks for the ruling; whichever text it amends, "
        + "VbaContract and this roster entry change the same day.";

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
    /// CONFORMANCE.md OPEN-C — standing assertion 6, <c>input.fileName</c>. FS-16 §3.1 step 10
    /// requires the field absent from every playground report; RFC-0001 §3 records that FS-09 §2's
    /// shape block and <c>src/Rendlio.Report</c> already pin it <em>present</em> for a file input,
    /// so on the real CLI the assertion "fails by default rather than by chance". The row rules out
    /// a local workaround in either direction — no stub-side fix, no silent strip in the worker —
    /// and asks for a spine RFC, which is filed.
    /// </summary>
    /// <remarks>
    /// <para>The one gap in this file that is a <em>standing</em> assertion rather than a row, and
    /// it is declined at that granularity for the reason RFC-0001 §3 treats it at: its closing
    /// paragraph replaces assertion 6's own sentence, not four rows. Deleting the rows that trip it
    /// would take the whole of what CONFORMANCE.md §5's progressive leg exists to exercise with
    /// them — real engine parsing on the invalid-input class and the FS-09 §5 diagnose rows,
    /// including T11's sentinel-leak check — for a field neither text has ruled on.</para>
    /// <para>So the assertion is held on the stub, on every row, exactly as before
    /// (<see cref="CompatReport.ReadAndAssertStandingAssertions"/> is the one place that applies
    /// it), and <see cref="FileNamePrivacyTests"/> is the rostered test that states it as its own
    /// subject and skips with this reason against the real binary. Measured on the real binary
    /// (2026-11-12, <c>src/Rendlio.Cli</c> at <c>addeceb20</c>): rows T4, T5, T6 and T11 each
    /// produce a report carrying <c>input.fileName</c> and are otherwise green.</para>
    /// </remarks>
    internal const string OpenC =
        "CONFORMANCE.md OPEN-C: standing assertion 6 asks input.fileName to be absent (FS-16 §3.1 "
        + "step 10) while FS-09 §2 and src/Rendlio.Report pin it present for a file input, so the "
        + "real binary emits it by design of the current texts. RFC-0001 §3 (RE-236) asks for the "
        + "emission rule; the row rules out a local workaround, so the contract is declined here "
        + "rather than weakened.";

    /// <summary>
    /// CONFORMANCE.md OPEN-D — row T5's "stderr message mentions password removal", against the
    /// lane's own <c>encrypted.xlsx</c>. The row's trigger and its message assertion cannot both
    /// hold on the real binary, and the fixture is why rather than the engine: FS-01 §1.1 rule 2
    /// refines a CFB refusal by scanning the first 4 MiB for the UTF-16LE stream names
    /// <c>EncryptedPackage</c> (→ names password removal) and <c>Workbook</c>/<c>Book</c> (→ names
    /// legacy .xls), and this fixture is the 8-byte CFB signature plus arithmetic filler
    /// (fixtures/README.md), so neither name is there and the unknown-CFB branch is the
    /// <em>correct</em> one. The stub reaches the message from the magic bytes alone, which is what
    /// let the two cells sit together while only one binary was ever pointed at them.
    /// </summary>
    /// <remarks>
    /// Measured on the real binary when the progressive leg was armed (2026-11-12): exit 3, status
    /// <c>invalid-input</c>, no output, <c>W1002</c> — "Input is an OLE compound file: not a
    /// recognised Excel compound file; Rendlio Sheets reads .xlsx and .xlsm only." Everything row
    /// T5 shares with T4 and T6 holds; only this claim does not, so only this claim is declined.
    /// Same shape as OPEN-B: a real trigger that needs a fixture the lane does not have — FS-01's
    /// own <c>PARSE/encrypted-cfb</c> and FS-12's <c>SEC-encrypted-cfb</c> are the ones that carry
    /// the stream. Which of §2's two cells moves is a contract edit and not this suite's to make.
    /// </remarks>
    internal const string OpenD =
        "CONFORMANCE.md OPEN-D: row T5 asks stderr to mention password removal, and the lane's "
        + "encrypted.xlsx is a CFB signature plus filler — FS-01 §1.1's bounded name scan finds no "
        + "EncryptedPackage stream in it, so the real binary's unknown-CFB message is the correct "
        + "refinement and this claim needs a fixture carrying that stream (FS-01 PARSE/encrypted-cfb, "
        + "FS-12 SEC-encrypted-cfb). The row's other assertions run on both binaries.";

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
