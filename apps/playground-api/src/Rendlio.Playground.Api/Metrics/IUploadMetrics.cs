namespace Rendlio.Playground.Api.Metrics;

/// <summary>
/// The two FS-16 §9 upload counters, by the exact names and label values §9 spells.
/// </summary>
/// <remarks>
/// <para><b>The names are the contract, not an implementation detail.</b> §9 names
/// <c>rendlio_play_upload_rejected_total{reason=…}</c> and
/// <c>rendlio_play_uploads_total{outcome=…}</c>; a dashboard, an alert rule and the ops runbook are
/// all written against those strings, so they live in one place rather than at each call site. The
/// exporter that publishes them is B2-14 — this is the abstraction it wires, which is why the
/// interface exists at all rather than a <c>Meter</c> being reached for directly in the endpoint.</para>
/// <para><b>One pair of counters for both POST ladders, with no <c>mode</c> dimension.</b> §9's names
/// and labels were written for §3.1 and §3.4 adds none of its own, so a diagnose rejection counts in
/// exactly the same series a convert one does. Splitting them — or adding a ninth label, or a second
/// dimension — would be inventing part of the contract B2-14's exporter and the ops dashboards read.
/// Recorded as an FS-16 §9 <c>[OPEN]</c> in the lane README, because it does mean a dashboard cannot
/// tell the two ladders apart.</para>
/// <para><b>Step 4 has no <c>reason</c>, and that is an FS-16 §9 [OPEN] rather than an omission
/// here.</b> The eight labels §9 lists cover ladder steps 1, 2, 3, 5, 6, 7 (twice) and 8 — there is
/// no value for step 4's <c>missing_field</c>. Inventing a ninth would be inventing part of the
/// metric contract B2-14 and the ops dashboards read, so the documented fallback is
/// <see cref="UploadRejected"/> with no reason: the rejection still counts in
/// <c>rendlio_play_uploads_total{outcome=rejected}</c>, and only the per-reason breakdown is
/// silent about it. Recorded in the lane README.</para>
/// </remarks>
internal interface IUploadMetrics
{
    /// <summary>
    /// Counts one accepted job — FS-16 §3.1 step 12 answered 202, on either POST route.
    /// </summary>
    /// <remarks>
    /// Emitted after the blob and the queue message are both written, so the counter means "this
    /// service accepted the job" rather than "this service was about to".
    /// </remarks>
    public void UploadAccepted();

    /// <summary>Counts one rejected upload, and why.</summary>
    /// <param name="reason">
    /// One of <see cref="UploadRejectionReasons"/>, or <see langword="null"/> for a rejection §9
    /// gives no label for — see the type's remarks. Never anything derived from the request.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="reason"/> is neither null nor one of the §9 values.
    /// </exception>
    public void UploadRejected(string? reason);
}

/// <summary>The metric names FS-16 §9 fixes.</summary>
internal static class UploadMetricNames
{
    /// <summary>
    /// The meter every counter here is published on. B2-14's exporter subscribes to this name.
    /// </summary>
    /// <remarks>
    /// The assembly's own name rather than a <c>rendlio_play_</c> prefix: a meter name is the
    /// instrumentation scope and .NET's convention is the producing library, while the metric names
    /// below are the wire contract and are §9's exactly. Both facts stay true at once.
    /// </remarks>
    internal const string MeterName = "Rendlio.Playground.Api";

    /// <summary>
    /// <c>rendlio_play_uploads_total{outcome=accepted|rejected}</c> — every upload the ladder
    /// decided, whichever way.
    /// </summary>
    internal const string UploadsTotal = "rendlio_play_uploads_total";

    /// <summary>
    /// <c>rendlio_play_upload_rejected_total{reason=…}</c> — the per-rung breakdown of the
    /// rejections.
    /// </summary>
    internal const string UploadRejectedTotal = "rendlio_play_upload_rejected_total";

    /// <summary>The label carrying <see cref="UploadOutcomes"/>.</summary>
    internal const string OutcomeLabel = "outcome";

    /// <summary>The label carrying <see cref="UploadRejectionReasons"/>.</summary>
    internal const string ReasonLabel = "reason";
}

/// <summary>The two values of <c>rendlio_play_uploads_total</c>'s <c>outcome</c> label.</summary>
internal static class UploadOutcomes
{
    /// <summary>FS-16 §3.1 step 12 — the job was stored, enqueued and answered 202.</summary>
    /// <remarks>A diagnose job too: §3.4 shares §3.1's ladder and therefore its step 12.</remarks>
    internal const string Accepted = "accepted";

    /// <summary>Any rung of the ladder refused.</summary>
    internal const string Rejected = "rejected";

    /// <summary>Both values, for the roster tests and for a reader.</summary>
    internal static readonly string[] All = [Accepted, Rejected];
}

/// <summary>
/// The eight values FS-16 §9 gives <c>rendlio_play_upload_rejected_total</c>'s <c>reason</c> label,
/// each named for the ladder rung that refuses.
/// </summary>
internal static class UploadRejectionReasons
{
    /// <summary>Step 1 — <c>PLAY_ENABLED</c> is not <c>true</c>.</summary>
    internal const string Disabled = "disabled";

    /// <summary>Step 2 — over 10 MB, by the header or by the bytes that actually arrived.</summary>
    internal const string Size = "size";

    /// <summary>Step 3 — the FS-16 §8.2 allowance is spent.</summary>
    internal const string Rate = "rate";

    /// <summary>Step 5 — siteverify did not answer success.</summary>
    internal const string Turnstile = "turnstile";

    /// <summary>Step 6 — the filename's extension is not <c>.xlsx</c> or <c>.xlsm</c>.</summary>
    internal const string Extension = "extension";

    /// <summary>Step 7 — the first bytes are neither ZIP nor the CFB wrapper.</summary>
    internal const string Magic = "magic";

    /// <summary>Step 7 — the CFB wrapper Excel puts an encrypted workbook in.</summary>
    internal const string Encrypted = "encrypted";

    /// <summary>
    /// Step 8 — the <c>options</c> JSON is not the object §3.1 specifies, or (§3.4, diagnose only)
    /// it asked for PDF/A. One label for one rung: §9 names no second value for it.
    /// </summary>
    internal const string Options = "options";

    /// <summary>Every value §9 lists, in ladder order.</summary>
    internal static readonly string[] All =
        [Disabled, Size, Rate, Turnstile, Extension, Magic, Encrypted, Options];
}
