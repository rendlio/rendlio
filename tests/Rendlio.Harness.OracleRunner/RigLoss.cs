using System.Reflection;

namespace Rendlio.Harness.OracleRunner;

/// <summary>One HRESULT that means the COM server is gone, and the name Windows gives it.</summary>
/// <param name="Name">The constant, as <c>winerror.h</c> spells it.</param>
/// <param name="Hresult">Its value.</param>
internal sealed record RigLossCode(string Name, int Hresult);

/// <summary>
/// Which COM failures mean the Excel this rig drives is <em>gone</em>, as opposed to Excel declining
/// a workbook.
/// </summary>
/// <remarks>
/// <para><strong>The two are opposite claims and they arrive through the same catch.</strong> A
/// refusal is Excel answering — it read the bytes and would not print them, which FS-13 §1.8 counts
/// as one row of the denominator. A dead server answered nothing, and the file it was asked about is
/// not implicated at all. Recording the second as the first is what produced run
/// <c>e25e523124ad</c>'s 607 `HRN021` rows from one Excel death (RE-1278): every call after the
/// death threw <c>0x800706BA</c>, every throw was read as a refusal, and a published count said 618
/// files of a web crawl were declined when 11 were.</para>
/// <para><strong>Why this is a table rather than a message match.</strong> The COM edge hands the
/// loop a one-line string, and a rule written against that string would be a parser of prose Windows
/// localises. The HRESULT is the datum, so the classification is made where the exception still is
/// — and it is made <em>here</em> rather than in <see cref="ExcelOracleRig"/>, which holds no policy
/// by design (nothing in it can run off the rig), so that the rule is ordinary code a test drives on
/// any operating system.</para>
/// <para><strong>The list is the conservative one.</strong> Two members were measured on the
/// registered rig — <c>RPC_S_CALL_FAILED</c> as the instance died mid-export and
/// <c>RPC_S_SERVER_UNAVAILABLE</c> on every call after it — and the rest are their documented
/// siblings in the same two ranges: the channel to the server is broken, or the server behind it is
/// not there. Nothing Excel itself raises is here, because everything Excel raises is Excel
/// answering. An unlisted failure therefore stays a refusal, which is the documented fallback and
/// the safe direction only in one sense: a false loss costs one restart and one more attempt, and a
/// false refusal costs the rest of the queue. <strong>OPEN-39</strong> carries the discovery task
/// for widening it from a rig log.</para>
/// </remarks>
internal static class RigLoss
{
    /// <summary>
    /// Every HRESULT that is read as the rig being gone, in ascending order of value.
    /// </summary>
    /// <remarks>
    /// Data rather than a <c>switch</c>, for <see cref="PinnedExportSettings"/>' reason: the set is
    /// the rule, so a test states it once and reads it back rather than restating it as cases.
    /// </remarks>
    internal static readonly IReadOnlyList<RigLossCode> Codes =
    [
        new("CO_E_OBJNOTCONNECTED", unchecked((int)0x800401FD)),
        new("RPC_E_CONNECTION_TERMINATED", unchecked((int)0x80010006)),
        new("RPC_E_SERVER_DIED", unchecked((int)0x80010007)),
        new("RPC_E_SERVER_DIED_DNE", unchecked((int)0x80010012)),
        new("RPC_E_DISCONNECTED", unchecked((int)0x80010108)),
        new("CO_E_SERVER_EXEC_FAILURE", unchecked((int)0x80080005)),
        new("RPC_S_SERVER_UNAVAILABLE", unchecked((int)0x800706BA)),
        new("RPC_S_CALL_FAILED", unchecked((int)0x800706BE)),
        new("RPC_S_CALL_FAILED_DNE", unchecked((int)0x800706BF)),
    ];

    /// <summary>Whether a failure out of a COM call means the Excel behind it is gone.</summary>
    /// <param name="exception">What the call threw.</param>
    /// <returns>True when the rig is to be rebuilt rather than the file recorded as refused.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is null.</exception>
    /// <remarks>
    /// The chain is walked, not just the outer exception: every call on this edge is late-bound
    /// (ADR-013), so the failure arrives wrapped in a <see cref="TargetInvocationException"/> whose
    /// own HRESULT is the reflection layer's and says nothing about Excel.
    /// </remarks>
    internal static bool IsLoss(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            foreach (RigLossCode code in Codes)
            {
                if (current.HResult == code.Hresult)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
