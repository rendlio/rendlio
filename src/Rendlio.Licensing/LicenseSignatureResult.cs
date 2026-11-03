namespace Rendlio.Licensing;

/// <summary>
/// What <see cref="LicenseSignatureVerifier"/> concluded, and — when it concluded the signature is
/// good — the two things FS-15 §5 step 7 needs to carry on with.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Nothing is exposed unless the signature verified.</strong> <see cref="Header"/> and
/// <see cref="PayloadSegment"/> are <see langword="null"/> for every refusal, including the ones
/// that got far enough to have read a header. That is not caution for its own sake: unverified
/// header fields are attacker-controlled text, and a diagnostic that printed the <c>kid</c> or the
/// <c>sub</c> off a licence that failed its signature would be quoting whatever the file said.
/// §5 step 9 agrees — an <c>Invalid</c> outcome carries a reason and nothing else.
/// </para>
/// <para>
/// <strong>Why the payload is handed on undecoded.</strong> <see cref="PayloadSegment"/> is
/// segment 2 exactly as it appeared in the licence, still base64url. Decoding it is §5 step 7's
/// first act, and step 7 owns every way it can fail — a payload that is not base64url, not UTF-8,
/// or not an object is a claims failure, reported as <c>bad-claims</c> and surfaced through W9004.
/// Decoding it here would move one of those verdicts into step 6 and let a licence with a perfectly
/// good signature be refused as <c>bad-signature</c>, which is both the wrong code and the wrong
/// story. <see cref="Base64UrlText.TryDecode"/> is the decoder step 7 should use, so both steps
/// read the same alphabet.
/// </para>
/// </remarks>
internal sealed record LicenseSignatureResult
{
    private LicenseSignatureResult(
        LicenseSignatureVerdict verdict,
        LicenseHeader? header,
        string? payloadSegment)
    {
        Verdict = verdict;
        Header = header;
        PayloadSegment = payloadSegment;
    }

    /// <summary>The step that refused, or <see cref="LicenseSignatureVerdict.Valid"/>.</summary>
    internal LicenseSignatureVerdict Verdict { get; }

    /// <summary>The verified protected header, or <see langword="null"/> for any refusal.</summary>
    internal LicenseHeader? Header { get; }

    /// <summary>
    /// Segment 2 of the compact serialization — the still-encoded payload — or
    /// <see langword="null"/> for any refusal.
    /// </summary>
    internal string? PayloadSegment { get; }

    /// <summary>Whether FS-15 §5 steps 1–6 all passed.</summary>
    internal bool IsSignatureValid => Verdict == LicenseSignatureVerdict.Valid;

    /// <summary>
    /// The outcome of a licence whose signature verified.
    /// </summary>
    /// <param name="header">The header read in step 4.</param>
    /// <param name="payloadSegment">Segment 2, still base64url.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static LicenseSignatureResult Verified(LicenseHeader header, string payloadSegment)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(payloadSegment);

        return new LicenseSignatureResult(LicenseSignatureVerdict.Valid, header, payloadSegment);
    }

    /// <summary>
    /// The outcome of a licence one of steps 2–6 refused.
    /// </summary>
    /// <param name="verdict">The refusing step's verdict.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="verdict"/> is <see cref="LicenseSignatureVerdict.Valid"/> — a refusal has to
    /// name the step that refused, and this factory is the only way to build one.
    /// </exception>
    internal static LicenseSignatureResult Refused(LicenseSignatureVerdict verdict)
    {
        if (verdict == LicenseSignatureVerdict.Valid)
        {
            throw new ArgumentOutOfRangeException(
                nameof(verdict),
                verdict,
                "A refusal names the FS-15 §5 step that refused; use Verified for a licence whose "
                + "signature checked out.");
        }

        return new LicenseSignatureResult(verdict, header: null, payloadSegment: null);
    }
}
