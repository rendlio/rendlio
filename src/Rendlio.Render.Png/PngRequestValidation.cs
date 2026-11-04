namespace Rendlio.Render.Png;

/// <summary>
/// Why a rasterisation request is invalid input. Every code is a rule FS-07 §10 states, and every
/// one of them is FS-10 §4's exit 3 — "No output. Message says exactly what and the remedy".
/// </summary>
/// <remarks>
/// These are not warning codes. FS-07 declares three (W7001–W7003) and none of them is a refusal:
/// a value the option table does not admit is not something the run can report and continue past,
/// because there is no run and no report yet.
/// </remarks>
public enum PngRequestErrorCode
{
    /// <summary>
    /// <c>--dpi</c> is outside FS-07 §10.1's closed 96–600 range. Refused, never clamped.
    /// </summary>
    DpiOutOfRange,
}

/// <summary>
/// The outcome of checking one rasterisation request's options against FS-07 §10 — the rasteriser's
/// half of a refusal, without the exit code.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the exit code is not in here.</b> FS-10 §4 owns the mapping from a refusal to a process
/// exit status, and FS-00 §3 R3 keeps the engine out of the host: a library that called
/// <c>Environment.Exit</c> would take a decision that belongs to whoever embedded it — the CLI, the
/// FS-14 API, the FS-16 worker — and would take it before the caller could write a report. So this
/// type carries the verdict and the sentence, and the caller carries them to exit 3.
/// </para>
/// <para>
/// Shaped after <c>Rendlio.Ir</c>'s <c>IrValidationResult</c>: a record whose valid case is a
/// singleton, so the common path allocates nothing and <c>IsValid</c> is the only branch a caller
/// needs. It carries one finding rather than a list because FS-07 §10 states one rule this front
/// owns (§10.1's range); §10.4's pattern rule is a page-count function and lands with the naming
/// child, which needs the page count this type never sees.
/// </para>
/// </remarks>
/// <param name="Code">Which rule refused the request, or <see langword="null"/> when none did.</param>
/// <param name="Message">
/// What is wrong and how to write a request that is not, or <see langword="null"/> when nothing is.
/// Non-null exactly when <paramref name="Code"/> is.
/// </param>
public sealed record PngRequestValidation(PngRequestErrorCode? Code, string? Message)
{
    /// <summary>A request FS-07 §10 admits.</summary>
    public static PngRequestValidation Valid { get; } = new(null, null);

    /// <summary>True when FS-07 §10 admits the request, so nothing here maps to exit 3.</summary>
    public bool IsValid => Code is null;

    /// <summary>Renders the finding for logs and test output; empty for <see cref="Valid"/>.</summary>
    /// <returns>The refusal sentence, or an empty string.</returns>
    public override string ToString() => Message ?? string.Empty;
}
