using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using Rendlio.Report;

namespace Rendlio.Licensing;

/// <summary>
/// FS-15 §5 step 7: from a verified payload segment to a validated claim set, or to the name of the
/// claim that refused it.
/// </summary>
/// <remarks>
/// <para>
/// <strong>The order is §5 step 7's own.</strong> Step 7 lists what it validates —
/// <c>aud</c>, <c>lic</c> GUID, <c>sub</c> length, <c>tier</c> enum, <c>maintenance_until</c> date
/// parse, <c>iat</c> positive integer, <c>affiliates</c> only with enterprise and its entry limits
/// — and that list, not §2's table order, is the order below, so a payload with two bad claims
/// names the same one every time. One dependency inside it is real rather than incidental:
/// <c>affiliates</c> is a rule about <c>tier</c>, so <c>tier</c> is settled first, which step 7's
/// order already arranges.
/// </para>
/// <para>
/// <strong>Missing and mistyped are one failure.</strong> §2 fixes a type for every claim, so a
/// <c>tier</c> that is a number and a <c>tier</c> that is absent are both "this payload does not
/// carry the <c>tier</c> §2 requires" and both report <c>bad-claims:tier</c>. Nothing is coerced:
/// a numeric claim that stringified to something would be this code inventing a value the licence
/// did not contain, which is the same argument <c>LicenseSignatureVerifier</c> makes about the
/// header.
/// </para>
/// <para>
/// <strong>Unknown members are ignored, and that sentence is load-bearing.</strong> §2 closes with
/// "Unknown extra claims are ignored (forward compatibility)", which is what lets a licence minted
/// against a later claim set — or one carrying a member this engine has never heard of — verify
/// here rather than being refused for saying too much. Only the members below are read.
/// </para>
/// <para>
/// <strong>Nothing here reads the clock or the build.</strong> Whether a valid claim set covers
/// this build is §5 step 8's, and it is the step that owns both the release-date comparison and the
/// single UTC read §6 permits. This one is pure computation over the payload.
/// </para>
/// </remarks>
internal static class LicenseClaimsReader
{
    /// <summary>The <c>lic</c> claim's member name, as §5 step 7 spells it in a failure.</summary>
    internal const string Lic = "lic";

    /// <summary>The <c>sub</c> claim's member name.</summary>
    internal const string Sub = "sub";

    /// <summary>The <c>tier</c> claim's member name.</summary>
    internal const string Tier = "tier";

    /// <summary>The <c>maintenance_until</c> claim's member name.</summary>
    internal const string MaintenanceUntil = "maintenance_until";

    /// <summary>The <c>iat</c> claim's member name.</summary>
    internal const string IssuedAt = "iat";

    /// <summary>The <c>aud</c> claim's member name.</summary>
    internal const string Audience = "aud";

    /// <summary>The <c>affiliates</c> claim's member name.</summary>
    internal const string Affiliates = "affiliates";

    /// <summary>The <c>email</c> claim's member name.</summary>
    internal const string Email = "email";

    /// <summary>No affiliates, shared rather than allocated per licence.</summary>
    private static readonly string[] NoAffiliates = [];

    /// <summary>
    /// Runs FS-15 §5 step 7 over the payload segment a verified signature handed on.
    /// </summary>
    /// <param name="payloadSegment">
    /// Segment 2 of the compact serialization, still base64url — <c>LicenseSignatureResult</c>'s
    /// <c>PayloadSegment</c>.
    /// </param>
    /// <param name="claims">The validated claims, when every one of them passed.</param>
    /// <param name="claim">
    /// The name of the claim that refused, or <see langword="null"/> when the payload itself could
    /// not be read as a JSON object — <c>bad-claims</c> with nothing after it.
    /// </param>
    /// <returns><see langword="true"/> when the payload is a valid §2 claim set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payloadSegment"/> is null.</exception>
    internal static bool TryRead(
        string payloadSegment,
        [NotNullWhen(true)] out LicenseClaims? claims,
        out string? claim)
    {
        ArgumentNullException.ThrowIfNull(payloadSegment);

        claims = null;
        claim = null;

        if (!Base64UrlText.TryDecode(payloadSegment, out byte[] payload))
        {
            return false;
        }

        // The same decoder segment 1 went through, so both steps read one alphabet — and the
        // failures here are claim failures rather than signature ones, because a licence whose
        // signature verified has a good signature whatever its payload turns out to hold.
        try
        {
            using var document = JsonDocument.Parse(payload);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && TryReadObject(document.RootElement, out claims, out claim);
        }
        catch (JsonException)
        {
            // Not JSON, or not UTF-8 — JsonDocument reports both this way. Nothing is logged: these
            // bytes are the licence's, and the licence is not one this engine will accept.
            return false;
        }
    }

    /// <summary>
    /// Validates each claim of FS-15 §2's table, in §5 step 7's order.
    /// </summary>
    /// <param name="payload">The payload object.</param>
    /// <param name="claims">The validated claims.</param>
    /// <param name="claim">The name of the claim that refused.</param>
    /// <returns><see langword="true"/> when every claim passed.</returns>
    private static bool TryReadObject(
        JsonElement payload,
        [NotNullWhen(true)] out LicenseClaims? claims,
        out string? claim)
    {
        claims = null;

        // aud — the product audience. First because §5 step 7 lists it first, and the order matters
        // to a licence with more than one thing wrong: a `sheets` engine handed a licence for a
        // sibling product should say so rather than complaining about whatever else it noticed.
        claim = Audience;
        if (!TryString(payload, Audience, out string? audience) || !ProductAudience.IsAccepted(audience))
        {
            return false;
        }

        claim = Lic;
        if (!TryString(payload, Lic, out string? id) || !Guid.TryParse(id, out Guid licenceId))
        {
            // §2 says "MUST parse as GUID", which is this call and not a spelling rule: the
            // hyphenated form is what the service writes and what §2's example shows, but the
            // requirement as written is that the value parse.
            return false;
        }

        claim = Sub;
        if (!TryString(payload, Sub, out string? subject) || !IsWithinLength(subject, LicenseClaims.MaximumSubjectLength))
        {
            return false;
        }

        claim = Tier;
        if (!TryString(payload, Tier, out string? tierToken) || !LicenseTiers.TryParse(tierToken, out LicenseTier tier))
        {
            return false;
        }

        claim = MaintenanceUntil;
        if (!TryString(payload, MaintenanceUntil, out string? until)
            || !DateOnly.TryParseExact(
                until,
                RendlioBuild.ReleaseDateFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly maintenanceUntil))
        {
            // Exact and invariant, and the same format constant §7 compares it against: a lenient
            // parse would accept a date the release-date rule then measured against a value the
            // licence did not say, and on a machine with another calendar it would not even be the
            // same date.
            return false;
        }

        claim = IssuedAt;
        if (!TryPositiveInteger(payload, IssuedAt, out long issuedAt))
        {
            return false;
        }

        claim = Affiliates;
        if (!TryAffiliates(payload, tier, out IReadOnlyList<string> affiliates))
        {
            return false;
        }

        claim = null;
        claims = new LicenseClaims(
            licenceId,
            subject,
            tier,
            maintenanceUntil,
            issuedAt,
            audience,
            affiliates,
            TryString(payload, Email, out string? email) ? email : null);

        return true;
    }

    /// <summary>
    /// Reads a JSON string member.
    /// </summary>
    /// <param name="payload">The payload object.</param>
    /// <param name="name">The claim's member name.</param>
    /// <param name="value">The member's value, when it is present and a string.</param>
    /// <returns><see langword="true"/> when the member is present and a string.</returns>
    private static bool TryString(JsonElement payload, string name, [NotNullWhen(true)] out string? value)
    {
        if (payload.TryGetProperty(name, out JsonElement member) && member.ValueKind == JsonValueKind.String)
        {
            value = member.GetString();
            return value is not null;
        }

        value = null;
        return false;
    }

    /// <summary>
    /// Reads FS-15 §5 step 7's "<c>iat</c> positive integer".
    /// </summary>
    /// <param name="payload">The payload object.</param>
    /// <param name="name">The claim's member name.</param>
    /// <param name="value">The value, when it is a positive integer.</param>
    /// <returns><see langword="true"/> when the member is present and a positive integer.</returns>
    /// <remarks>
    /// <see cref="JsonElement.TryGetInt64"/> refuses a fractional or out-of-range number, which is
    /// the "integer" half; the comparison is the "positive" half. Zero is refused with the
    /// negatives: §2 calls <c>iat</c> "Unix seconds of issuance", and a licence issued at the epoch
    /// is a licence whose issuance was not recorded.
    /// </remarks>
    private static bool TryPositiveInteger(JsonElement payload, string name, out long value)
    {
        if (payload.TryGetProperty(name, out JsonElement member)
            && member.ValueKind == JsonValueKind.Number
            && member.TryGetInt64(out value)
            && value > 0)
        {
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Reads FS-15 §2's <c>affiliates</c> claim: enterprise only, 1–1000 entries of 1–200 chars.
    /// </summary>
    /// <param name="payload">The payload object.</param>
    /// <param name="tier">The tier this licence claims, already validated.</param>
    /// <param name="affiliates">The entries, or empty when the claim is absent.</param>
    /// <returns><see langword="true"/> when the claim is absent or valid for this tier.</returns>
    /// <remarks>
    /// Absent is valid on every tier, enterprise included: §2 marks the claim optional, and an
    /// enterprise licensee with no other covered entity has nothing to list. What is invalid is the
    /// claim's presence anywhere but enterprise — §2's "Present on any other tier → invalid
    /// claims" — because that is a licence claiming to cover entities its tier was never sold to.
    /// </remarks>
    private static bool TryAffiliates(JsonElement payload, LicenseTier tier, out IReadOnlyList<string> affiliates)
    {
        affiliates = NoAffiliates;
        if (!payload.TryGetProperty(Affiliates, out JsonElement member))
        {
            return true;
        }

        if (tier != LicenseTier.Enterprise
            || member.ValueKind != JsonValueKind.Array
            || member.GetArrayLength() is 0 or > LicenseClaims.MaximumAffiliates)
        {
            return false;
        }

        var entries = new List<string>(member.GetArrayLength());
        foreach (JsonElement entry in member.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String
                || entry.GetString() is not { } name
                || !IsWithinLength(name, LicenseClaims.MaximumAffiliateLength))
            {
                return false;
            }

            entries.Add(name);
        }

        affiliates = entries;
        return true;
    }

    /// <summary>
    /// FS-15 §2's "1–200 characters" bound, on <c>sub</c> and on each affiliate.
    /// </summary>
    /// <param name="value">The claim's value.</param>
    /// <param name="maximum">The upper bound.</param>
    /// <returns><see langword="true"/> when the value is within the bound.</returns>
    /// <remarks>
    /// Characters as .NET counts them — UTF-16 code units — rather than text elements or code
    /// points. §2 gives a bound on a legal entity name, not a rule about grapheme clusters, and
    /// this is the measure every other length in the module uses; a name long enough for the
    /// difference to matter is far past the bound on any of the three.
    /// </remarks>
    private static bool IsWithinLength(string value, int maximum) =>
        value.Length > 0 && value.Length <= maximum;
}
