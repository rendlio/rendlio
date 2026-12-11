using System.Reflection;
using System.Runtime.InteropServices;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// Which COM failures <see cref="RigLoss"/> reads as the Excel behind the call being gone.
/// </summary>
/// <remarks>
/// <para>The rule lives off the rig on purpose — <see cref="ExcelOracleRig"/> cannot run anywhere a
/// test can — so the whole of it is exercised here, on either operating system, by handing it the
/// exceptions the edge would hand it. What it costs to get wrong is asymmetric and that is why each
/// direction has its own row: a refusal read as a death spends one restart and one more attempt, and
/// a death read as a refusal spends the rest of the queue (RE-1278: 607 handles).</para>
/// <para>The exceptions are asked of <see cref="Marshal.GetExceptionForHR(int)"/> rather than
/// constructed, and not only because CA2201 reserves <c>COMException</c>: the runtime's own mapping
/// is what the COM edge actually catches, so a row here fails if that mapping ever stops preserving
/// the HRESULT this rule reads.</para>
/// </remarks>
public sealed class RigLossTests
{
    /// <summary>The two the registered rig produced on 2026-12-09, run <c>e25e523124ad</c>.</summary>
    /// <remarks>
    /// Named separately from the table because these are a measurement rather than a reading of
    /// <c>winerror.h</c>: <c>RPC_S_CALL_FAILED</c> is what the instance threw as it died on the
    /// 1,392nd handle, and <c>RPC_S_SERVER_UNAVAILABLE</c> is what all 607 calls after it threw. A
    /// table that stopped covering those two would have stopped covering the defect.
    /// </remarks>
    public static TheoryData<string, int> Measured =>
        new()
        {
            { "RPC_S_CALL_FAILED", unchecked((int)0x800706BE) },
            { "RPC_S_SERVER_UNAVAILABLE", unchecked((int)0x800706BA) },
        };

    /// <summary>Every row of the rule, so none of them is listed and unreachable.</summary>
    public static TheoryData<int> Listed => [.. RigLoss.Codes.Select(code => code.Hresult)];

    [Theory]
    [MemberData(nameof(Measured))]
    public void The_hresults_the_rig_actually_died_with_are_losses(string name, int hresult)
    {
        RigLoss.Codes.ShouldContain(code => code.Name == name && code.Hresult == hresult);
        RigLoss.IsLoss(Thrown(hresult)).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(Listed))]
    public void Every_listed_hresult_is_a_loss(int hresult)
    {
        RigLoss.IsLoss(Thrown(hresult)).ShouldBeTrue();
    }

    [Fact]
    public void A_workbook_excel_declines_is_not_a_loss()
    {
        // 0x800A03EC is the one an Excel that read the bytes and would not print them raises, and
        // it is the case the whole separation exists to leave alone: a file Excel declines is one
        // row of FS-13 §1.8's denominator, and rebuilding the rig for it would spend a restart and
        // a second 300 s budget to be declined identically.
        RigLoss.IsLoss(Thrown(unchecked((int)0x800A03EC))).ShouldBeFalse();
    }

    [Fact]
    public void A_failure_arriving_through_late_binding_is_still_read()
    {
        // ADR-013: every call on this edge is Type.InvokeMember, so the COMException never arrives
        // bare — it arrives inside a TargetInvocationException whose own HResult is the reflection
        // layer's. A classifier that looked only at the outer exception would find no rig loss on
        // the rig, which is the only place there are any.
        Exception wrapper = new TargetInvocationException(Thrown(unchecked((int)0x800706BA)));

        wrapper.HResult.ShouldNotBe(unchecked((int)0x800706BA));
        RigLoss.IsLoss(wrapper).ShouldBeTrue();
    }

    [Fact]
    public void A_failure_that_is_not_com_at_all_is_not_a_loss()
    {
        RigLoss.IsLoss(new InvalidOperationException("the apartment was abandoned")).ShouldBeFalse();
    }

    [Fact]
    public void The_words_are_not_read_only_the_hresult()
    {
        // The remarks' reason for a table rather than a message match, held from the side a match
        // would get wrong: an exception that only SAYS the server is gone, in the very words the rig
        // logged, carries no HRESULT from the list and is not a loss. The other side — a listed
        // HRESULT whatever its text says — is every row above, whose messages are the runtime's
        // own and were never chosen to match anything.
        RigLoss.IsLoss(new InvalidOperationException("The RPC server is unavailable. (0x800706BA)"))
            .ShouldBeFalse();
    }

    [Fact]
    public void A_null_exception_is_refused_rather_than_answered()
    {
        // The documented contract, and not a formality: with the guard gone the chain walk would
        // answer "not a loss" for nothing at all, which is the refusal reading this table exists to
        // keep away from anything that is not a refusal.
        Should.Throw<ArgumentNullException>(() => RigLoss.IsLoss(null!));
    }

    [Fact]
    public void The_table_carries_no_duplicate_and_names_every_row()
    {
        // The list is the rule, so it is read back rather than restated: a duplicated value is a
        // name that silently stopped being covered, and a blank name is a constant nobody can check
        // against winerror.h. Every HRESULT is negative, which is what a failure HRESULT is — a
        // positive one would be a success code the runtime maps to no exception at all.
        RigLoss.Codes.Select(code => code.Hresult).Distinct().Count().ShouldBe(RigLoss.Codes.Count);
        RigLoss.Codes.Select(code => code.Name).Distinct().Count().ShouldBe(RigLoss.Codes.Count);
        RigLoss.Codes.ShouldAllBe(code => code.Name.Length > 0 && code.Hresult < 0);
    }

    /// <summary>The exception the runtime raises for an HRESULT, as the COM edge would catch it.</summary>
    private static Exception Thrown(int hresult) =>
        Marshal.GetExceptionForHR(hresult).ShouldNotBeNull();
}
