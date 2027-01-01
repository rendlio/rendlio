namespace Rendlio.Recalc;

/// <summary>
/// A fault raised by the native formula-engine shim — FS-11 §5.2's "every other nonzero status is
/// a fault", carrying the shim's own <c>rendlio_recalc_v1_last_error</c> text.
/// </summary>
/// <remarks>
/// <para><b>A fault, and in one place a refusal.</b> §5.2's <c>ERR_REFUSED</c> and <c>ERR_LIMIT</c> out of
/// <c>rendlio_recalc_v1_evaluate_formatting</c> are "read before anything else" and become a
/// populated <see cref="ExpressionRefusal"/> on the <see cref="PreparedExpression"/> that
/// <see cref="IRecalcEngine.PrepareExpression"/> returns, so they never reach this type. What does
/// reach it is a wire fault, an engine evaluation fault, a caught panic, or a bad handle —
/// everything FS-11 §2.7 (g) case 2 turns into one rule's <see cref="ExpressionRefusalKind.EngineFault"/>. Out
/// of <see cref="IFormulaCalculation.Calculate"/> it is a refusal where <see cref="Status"/> is
/// <see cref="Refused"/>: a value came up that only Excel can read, and no result of the workbook counts.</para>
/// <para><b>Thrown out of the member that faulted</b>, which is FS-11 §4 rule 4's routing: "A fault
/// reaches the driver the way FS-14 §6 already routes an engine defect — as an exception out of the
/// member that faulted — and it is the driver, not the member, that decides what to do with it."
/// <see cref="FormattingEvaluation"/> is that driver in the default mode and turns this into a
/// per-rule refusal; <see cref="Recalculation"/> makes it the reason why a workbook is not calculated.</para>
/// <para>It is deliberately <em>not</em> raised for a library that will not load: that is §2.7 (g)
/// case <b>1</b>, which <see cref="NativeRecalcEngine.TryCreate(EvalOptions, out NativeRecalcEngine, out string)"/>
/// reports as <see langword="false"/> with a detail string and never as an exception.</para>
/// </remarks>
public sealed class RecalcEngineException : Exception
{
    /// <summary>The status no shim call returned — what <see cref="Status"/> reads when none was.</summary>
    /// <remarks>
    /// Zero is the ABI's <c>OK</c>, so it cannot stand for "no status"; −1 is outside the seven
    /// codes FS-11 §5.2 fixes and can never be mistaken for one of them.
    /// </remarks>
    public const int NoStatus = -1;

    /// <summary>The status of a calculation that ends at a value Excel reads in a way nobody knows.</summary>
    public const int Refused = ShimAbi.ErrRefused;

    /// <summary>A fault with no status and no message of its own.</summary>
    public RecalcEngineException()
        : this("The native formula-engine shim faulted.")
    {
    }

    /// <summary>A fault with a message and no status.</summary>
    /// <param name="message">What failed.</param>
    public RecalcEngineException(string message)
        : base(message)
    {
        Status = NoStatus;
    }

    /// <summary>A fault with a message and an inner cause.</summary>
    /// <param name="message">What failed.</param>
    /// <param name="innerException">The cause.</param>
    public RecalcEngineException(string message, Exception innerException)
        : base(message, innerException)
    {
        Status = NoStatus;
    }

    /// <summary>A fault carrying the ABI status that raised it.</summary>
    /// <param name="status">The nonzero status the shim call returned.</param>
    /// <param name="message">
    /// The shim's <c>last_error</c> text, with the call that faulted named in front of it.
    /// </param>
    public RecalcEngineException(int status, string message)
        : base(message)
    {
        Status = status;
    }

    /// <summary>
    /// The ABI status the faulting call returned, or <see cref="NoStatus"/> when the fault was
    /// raised on this side of the boundary.
    /// </summary>
    /// <remarks>
    /// Carried rather than folded into the message because what it costs depends on it (FS-11 §5.2, §3.7).
    /// </remarks>
    public int Status { get; }
}
