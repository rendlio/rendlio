namespace Rendlio.Licensing;

/// <summary>
/// The machine product ids an <c>aud</c> claim may carry, and this engine's own (FS-15 §2).
/// </summary>
/// <remarks>
/// <para>
/// <strong>These are machine tokens and never the display string.</strong> §2 says so in the
/// <c>aud</c> row itself: the product a licence unlocks is <c>sheets</c>, and the product a human
/// reads about is "Rendlio Sheets". A verifier that compared against the display name would reject
/// every licence the service mints, and one that rendered <see cref="Sheets"/> to a customer would
/// be showing them an identifier.
/// </para>
/// <para>
/// <strong>Why the accepted set has two members rather than one.</strong> §2's rule is
/// accept-own-product-id-<em>or</em>-<c>suite</c>, and the second half is the whole cross-engine
/// contract: a suite licence covers every Rendlio engine, current and future, so an engine that
/// only answered to its own id would refuse a licence its customer paid more for. It is also what
/// makes FS-15 §17's OPEN-6 — the suite-bundle filename — safe to defer: a suite licence saved
/// under this engine's own filename verifies today (§4).
/// </para>
/// <para>
/// <strong>What is deliberately absent.</strong> There is no <c>product</c> claim and no constant
/// for one. §2 defines the discriminator as <c>aud</c> and closes with "Unknown extra claims are
/// ignored", so a payload that carries a stray <c>product</c> member verifies on its <c>aud</c> and
/// the extra member costs it nothing. <c>Fs15ClaimContractTests</c> holds the document to that.
/// </para>
/// </remarks>
public static class ProductAudience
{
    /// <summary>This engine's product id — the <c>aud</c> of a Rendlio Sheets licence.</summary>
    public const string Sheets = "sheets";

    /// <summary>
    /// The cross-engine audience: a licence for every Rendlio engine, current and future.
    /// </summary>
    /// <remarks>
    /// Accepted here before any suite SKU exists, because §2 fixes the licence-format v1 value set
    /// now and a build in the field cannot be taught a new one later.
    /// </remarks>
    public const string Suite = "suite";

    /// <summary>The two values this engine answers to, in FS-15 §2's order.</summary>
    public static IReadOnlyList<string> Accepted { get; } = [Sheets, Suite];

    /// <summary>
    /// Whether an <c>aud</c> claim names an audience this engine answers to (FS-15 §5 step 7).
    /// </summary>
    /// <param name="audience">The claim's value.</param>
    /// <returns><see langword="true"/> for this engine's own id or <see cref="Suite"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="audience"/> is null.</exception>
    /// <remarks>
    /// Ordinal, because the value is an identifier rather than text: a case-insensitive comparison
    /// would accept <c>SHEETS</c> from a licence no service mints, and under tr-TR it would not
    /// even be asking the same question.
    /// </remarks>
    public static bool IsAccepted(string audience)
    {
        ArgumentNullException.ThrowIfNull(audience);

        return string.Equals(audience, Sheets, StringComparison.Ordinal)
            || string.Equals(audience, Suite, StringComparison.Ordinal);
    }
}
