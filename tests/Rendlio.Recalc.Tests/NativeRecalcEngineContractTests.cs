namespace Rendlio.Recalc.Tests;

/// <summary>
/// The half of <see cref="NativeRecalcEngine"/>'s shipped contract that can be measured without a
/// library: its argument validation, and the fault type it raises.
/// </summary>
/// <remarks>
/// <para><b>Everything that needs the shim is the fourth lane's</b>
/// (<c>native/tests/Rendlio.Recalc.Native.Tests</c>, <c>native/native.sln</c>, CONTRIBUTING.md "Build &amp;
/// test") and is deliberately not restated here: an assembly inside <c>rendlio.sln</c> that loaded
/// the <c>cdylib</c> would put a container Rust build in front of the solution-wide verdict every
/// change in the tree has to take. Nothing below reaches a P/Invoke — the null check is the first
/// statement of the member it guards, ahead of the resolver and of every ABI call — so this file
/// costs the verdict nothing and stays honest on a checkout that has never run
/// <c>tools/recalc-shim/build.ps1</c>, which is every fresh one.</para>
/// <para>What it is for: these are <b>public, shipped</b> members (FS-14 §"Public API"), and their
/// documented contracts — an <see cref="ArgumentNullException"/> on the factory, a status a caller
/// can read off a fault — are the consumer's, not the lane's.</para>
/// </remarks>
public sealed class NativeRecalcEngineContractTests
{
    [Fact]
    public void TryCreate_refuses_a_null_options_record_rather_than_probing_for_a_library()
    {
        // FS-11 §2.7 (g) case 1 makes this member answer `false` with a detail for everything about
        // the ENVIRONMENT that could fail, which is exactly why a caller's own null has to be
        // distinguishable from it: a null folded into the detail string would be reported to the
        // user as "engine unavailable: …" and the conversion would carry on without its conditional
        // formatting, where what happened is a bug above the adapter.
        ArgumentNullException failure = Should.Throw<ArgumentNullException>(
            () => NativeRecalcEngine.TryCreate(null!, out _, out _));

        failure.ParamName.ShouldBe("options");
    }

    [Fact]
    public void A_fault_out_of_an_abi_call_carries_the_status_that_raised_it()
    {
        // FS-11 §5.2's statuses are read differently by the two scopes — a nonzero out of
        // `…_evaluate_formatting` is a per-rule refusal in the default mode and strict-v1's exit 5
        // under `--recalculate=strict-v1` (§3.7) — so the number is carried beside the message
        // rather than only inside it. M4's exit-code mapping is the reader that needs it.
        new RecalcEngineException(3, "rendlio_recalc_v1_load_workbook returned ERR_ENGINE (3)")
            .Status
            .ShouldBe(3);
    }

    [Fact]
    public void A_fault_raised_on_this_side_of_the_boundary_carries_no_status()
    {
        // A truncated response, an error kind the wire cannot hold, a value plane that answered for
        // the wrong number of cells: all of them are faults this assembly raises without any call
        // having returned a status. Reporting one of the ABI's own numbers for them would name a
        // status no call made.
        new RecalcEngineException().Status.ShouldBe(RecalcEngineException.NoStatus);
        new RecalcEngineException("the shim response is truncated").Status
            .ShouldBe(RecalcEngineException.NoStatus);

        var inner = new InvalidOperationException("the cause");
        var wrapped = new RecalcEngineException("the shim response is truncated", inner);

        wrapped.Status.ShouldBe(RecalcEngineException.NoStatus);
        wrapped.InnerException.ShouldBeSameAs(inner);
    }

    [Fact]
    public void No_status_is_a_number_the_abi_never_returns()
    {
        // FS-11 §5.2 fixes seven statuses, 0 (OK) through 6 (ERR_PANIC). The sentinel has to sit
        // outside all seven or a reader cannot tell "the shim said this" from "nothing did" — and
        // the trap is 0, which reads as OK and would make a fault raised on this side look like a
        // call that succeeded. The seven come from the FS rather than from the constant, so this is
        // a comparison against the spec and not against the value it pins.
        Enumerable
            .Range(0, 7)
            .ShouldNotContain(
                RecalcEngineException.NoStatus,
                "RecalcEngineException.NoStatus collides with one of FS-11 §5.2's seven ABI "
                + "statuses, so a fault raised on the managed side is indistinguishable from one "
                + "the shim reported.");
    }
}
