using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §5 step 7 — every claim of the §2 table, each rule it states, and the order failures are
/// reported in.
/// </summary>
/// <remarks>
/// <para>
/// The vectors under <c>spec/fixtures/LIC/</c> carry one claim failure each, because a committed
/// artifact is worth its weight only when it stands for a case a reader would recognise. The rules
/// themselves are arithmetic — six tiers, two audiences, four length bounds, a GUID and a date — and
/// sweeping them here is what keeps the vector set from growing a file per boundary.
/// </para>
/// <para>
/// Every case goes through the payload segment rather than through a claim object, so what is
/// tested is the reader's own decoding and typing: §2 fixes a type for each claim, and a payload
/// that says <c>"iat": "1746057600"</c> is a different payload from one that says
/// <c>"iat": 1746057600</c>.
/// </para>
/// </remarks>
public sealed class LicenseClaimsReaderTests
{
    /// <summary>FS-15 §2's example claims, as a dictionary this suite can vary one member of.</summary>
    /// <remarks>
    /// Written out as JSON fragments rather than as typed values, because half the cases here are
    /// about a claim being the wrong JSON <em>type</em> — which a typed builder could not express.
    /// </remarks>
    private static Dictionary<string, string> Example() => new(StringComparer.Ordinal)
    {
        [LicenseClaimsReader.Lic] = "\"7c9e6679-7425-40de-944b-e07fc1f90ae7\"",
        [LicenseClaimsReader.Sub] = "\"ACME Industries AG\"",
        [LicenseClaimsReader.Tier] = "\"professional\"",
        [LicenseClaimsReader.MaintenanceUntil] = "\"2027-05-01\"",
        [LicenseClaimsReader.IssuedAt] = "1746057600",
        [LicenseClaimsReader.Audience] = "\"sheets\"",
    };

    [Fact]
    public void The_section_2_example_payload_is_a_valid_claim_set()
    {
        // The control every case below is a variation of. A reader that refused this one would make
        // each of them pass for the wrong reason.
        Assert.True(TryRead(LicenseVectors.ProfessionalPayload, out LicenseClaims? claims, out string? claim));
        Assert.Null(claim);

        Assert.Equal(Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7"), claims.Id);
        Assert.Equal("ACME Industries AG", claims.Subject);
        Assert.Equal(LicenseTier.Professional, claims.Tier);
        Assert.Equal(new DateOnly(2027, 5, 1), claims.MaintenanceUntil);
        Assert.Equal(1746057600L, claims.IssuedAt);
        Assert.Equal(ProductAudience.Sheets, claims.Audience);
        Assert.Empty(claims.Affiliates);
        Assert.Null(claims.Email);
    }

    [Theory]
    [InlineData(LicenseClaimsReader.Lic)]
    [InlineData(LicenseClaimsReader.Sub)]
    [InlineData(LicenseClaimsReader.Tier)]
    [InlineData(LicenseClaimsReader.MaintenanceUntil)]
    [InlineData(LicenseClaimsReader.IssuedAt)]
    [InlineData(LicenseClaimsReader.Audience)]
    public void Every_claim_section_2_marks_required_is_required(string required)
    {
        // §2's `required` column says "yes" for all six. A claim required on paper and unenforced
        // in the verifier is a claim every future minting path may omit.
        Dictionary<string, string> claims = Example();
        claims.Remove(required);

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(required, claim);
    }

    [Theory]
    [InlineData(LicenseClaimsReader.Lic, "42")]
    [InlineData(LicenseClaimsReader.Sub, "null")]
    [InlineData(LicenseClaimsReader.Tier, "[\"professional\"]")]
    [InlineData(LicenseClaimsReader.MaintenanceUntil, "20270501")]
    [InlineData(LicenseClaimsReader.IssuedAt, "\"1746057600\"")]
    [InlineData(LicenseClaimsReader.Audience, "true")]
    public void A_claim_of_the_wrong_json_type_is_the_same_failure_as_a_missing_one(string name, string value)
    {
        // Nothing is coerced. A numeric `lic` that stringified to "42" would be this code inventing
        // a value the licence did not carry, and a string `iat` would let a payload smuggle a
        // non-integer past a rule that says integer.
        Dictionary<string, string> claims = Example();
        claims[name] = value;

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(name, claim);
    }

    [Fact]
    public void Unknown_extra_claims_are_ignored()
    {
        // §2's closing sentence, and the whole of forward compatibility: a licence minted against a
        // later claim set still verifies here. It is also what makes a stray `product` member — the
        // claim the audience amendment superseded — cost a licence nothing.
        Dictionary<string, string> claims = Example();
        claims["product"] = "\"sheets\"";
        claims["issuer_note"] = "{\"nested\":[1,2,3]}";

        Assert.True(TryRead(Payload(claims), out LicenseClaims? read, out _));
        Assert.Equal(LicenseTier.Professional, read.Tier);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("")]
    [InlineData("7c9e6679-7425-40de-944b-e07fc1f90ae")]
    public void The_lic_claim_must_parse_as_a_guid(string value)
    {
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Lic] = $"\"{value}\"";

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(LicenseClaimsReader.Lic, claim);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(LicenseClaims.MaximumSubjectLength, true)]
    [InlineData(LicenseClaims.MaximumSubjectLength + 1, false)]
    [InlineData(0, false)]
    public void The_sub_claim_is_one_to_two_hundred_characters(int length, bool valid)
    {
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Sub] = $"\"{new string('x', length)}\"";

        Assert.Equal(valid, TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(valid ? null : LicenseClaimsReader.Sub, claim);
    }

    [Theory]
    [InlineData("community", LicenseTier.Community)]
    [InlineData("trial", LicenseTier.Trial)]
    [InlineData("founding", LicenseTier.Founding)]
    [InlineData("early_access", LicenseTier.EarlyAccess)]
    [InlineData("professional", LicenseTier.Professional)]
    [InlineData("enterprise", LicenseTier.Enterprise)]
    public void Every_tier_section_2_declares_is_read(string token, LicenseTier tier)
    {
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Tier] = $"\"{token}\"";

        Assert.True(TryRead(Payload(claims), out LicenseClaims? read, out _));
        Assert.Equal(tier, read.Tier);
        Assert.Equal(token, LicenseTiers.Token(tier));
    }

    [Theory]
    [InlineData("Professional")]
    [InlineData("EarlyAccess")]
    [InlineData("earlyaccess")]
    [InlineData("early-access")]
    [InlineData("4")]
    [InlineData("")]
    public void No_other_spelling_of_a_tier_is_accepted(string token)
    {
        // Enum.TryParse would take three of these six. §2's row lists six tokens and those are the
        // whole set: a licence spelling one differently is a licence no minting service produced.
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Tier] = $"\"{token}\"";

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(LicenseClaimsReader.Tier, claim);
    }

    [Theory]
    [InlineData("2027-05-01", true)]
    [InlineData("2027-5-1", false)]
    [InlineData("01/05/2027", false)]
    [InlineData("2027-05-01T00:00:00Z", false)]
    [InlineData("2027-02-30", false)]
    [InlineData("", false)]
    public void The_maintenance_until_claim_is_an_iso_calendar_date(string value, bool valid)
    {
        // Exact and invariant. §7 compares this against a release stamp written in the same format,
        // so a lenient parse would let the release-date rule measure against a date the licence did
        // not say — and on a host with another calendar it would not even be the same date.
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.MaintenanceUntil] = $"\"{value}\"";

        Assert.Equal(valid, TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(valid ? null : LicenseClaimsReader.MaintenanceUntil, claim);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("1746057600", true)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("1746057600.5", false)]
    [InlineData("9223372036854775808", false)]
    public void The_iat_claim_is_a_positive_integer(string value, bool valid)
    {
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.IssuedAt] = value;

        Assert.Equal(valid, TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(valid ? null : LicenseClaimsReader.IssuedAt, claim);
    }

    [Theory]
    [InlineData("sheets", true)]
    [InlineData("suite", true)]
    [InlineData("words", false)]
    [InlineData("Sheets", false)]
    [InlineData("", false)]
    public void Only_this_engines_own_id_and_suite_are_accepted_audiences(string value, bool valid)
    {
        // The two halves of §2's rule, and both directions of getting it wrong: narrowed to the own
        // id alone, every suite licence is refused; widened to anything, every sibling product's
        // licence unlocks this one.
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Audience] = $"\"{value}\"";

        Assert.Equal(valid, TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(valid ? null : LicenseClaimsReader.Audience, claim);
    }

    [Theory]
    [InlineData(LicenseTiers.Community)]
    [InlineData(LicenseTiers.Trial)]
    [InlineData(LicenseTiers.Founding)]
    [InlineData(LicenseTiers.EarlyAccess)]
    [InlineData(LicenseTiers.Professional)]
    public void Affiliates_are_refused_on_every_tier_but_enterprise(string tier)
    {
        // §2: "Present on any other tier → invalid claims". Swept across the five, because the
        // committed vector can only stand for one of them and the rule is about all five.
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Tier] = $"\"{tier}\"";
        claims[LicenseClaimsReader.Affiliates] = "[\"Some Other Entity Ltd\"]";

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(LicenseClaimsReader.Affiliates, claim);
    }

    [Fact]
    public void An_enterprise_licence_may_carry_no_affiliates_at_all()
    {
        // §2 marks the claim optional, so an enterprise licensee with no other covered entity is
        // ordinary rather than malformed.
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Tier] = $"\"{LicenseTiers.Enterprise}\"";

        Assert.True(TryRead(Payload(claims), out LicenseClaims? read, out _));
        Assert.Empty(read.Affiliates);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(LicenseClaims.MaximumAffiliates, true)]
    [InlineData(LicenseClaims.MaximumAffiliates + 1, false)]
    [InlineData(0, false)]
    public void An_enterprise_affiliates_list_holds_one_to_a_thousand_entries(int count, bool valid)
    {
        // §17 OPEN-4 revisits the cap during founding-customer interviews; until then 1000 is the
        // number §2 states, and an empty array is a claim that says nothing rather than a claim
        // that is absent.
        Dictionary<string, string> claims = Enterprise();
        claims[LicenseClaimsReader.Affiliates] =
            "[" + string.Join(',', Enumerable.Range(0, count).Select(index => $"\"Entity {index}\"")) + "]";

        Assert.Equal(valid, TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(valid ? null : LicenseClaimsReader.Affiliates, claim);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(LicenseClaims.MaximumAffiliateLength, true)]
    [InlineData(LicenseClaims.MaximumAffiliateLength + 1, false)]
    [InlineData(0, false)]
    public void Each_affiliate_is_one_to_two_hundred_characters(int length, bool valid)
    {
        Dictionary<string, string> claims = Enterprise();
        claims[LicenseClaimsReader.Affiliates] = $"[\"{new string('x', length)}\"]";

        Assert.Equal(valid, TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(valid ? null : LicenseClaimsReader.Affiliates, claim);
    }

    [Theory]
    [InlineData("\"Not A List Ltd\"")]
    [InlineData("[1, 2, 3]")]
    [InlineData("[\"Real Ltd\", null]")]
    public void An_affiliates_claim_that_is_not_a_list_of_strings_is_refused(string value)
    {
        Dictionary<string, string> claims = Enterprise();
        claims[LicenseClaimsReader.Affiliates] = value;

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(LicenseClaimsReader.Affiliates, claim);
    }

    [Theory]
    [InlineData("\"ops@example.com\"", "ops@example.com")]
    [InlineData("42", null)]
    [InlineData("null", null)]
    public void The_email_claim_is_carried_and_never_validated(string value, string? expected)
    {
        // §2 says "Informational only; never validated against anything", and §5 step 7's checklist
        // — aud, lic, sub, tier, maintenance_until, iat, affiliates — omits it. So §2's "≤254 chars"
        // binds the minting service (FS-18), not this reader: enforcing it here could only ever
        // reject a signed licence over a field nothing reads.
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Email] = value;

        Assert.True(TryRead(Payload(claims), out LicenseClaims? read, out _));
        Assert.Equal(expected, read.Email);
    }

    [Fact]
    public void An_email_far_past_section_2s_bound_still_verifies()
    {
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Email] = $"\"{new string('e', 4000)}\"";

        Assert.True(TryRead(Payload(claims), out _, out string? claim));
        Assert.Null(claim);
    }

    [Theory]
    [MemberData(nameof(UnreadablePayloads))]
    public void A_payload_that_is_not_a_json_object_fails_with_no_claim_named(string segment, string why)
    {
        // `bad-claims` on its own. There is no claim to name in any of these, and
        // LicenseSignatureResult's remarks say why none may be reported as `bad-signature` — a
        // licence whose signature verified has a good signature whatever its payload turns out to
        // hold.
        Assert.False(LicenseClaimsReader.TryRead(segment, out _, out string? claim), why);
        Assert.Null(claim);
        Assert.Equal(LicenseReasons.BadClaims, LicenseReasons.Token(LicenseReason.BadClaims, claim));
    }

    /// <summary>The four ways a payload segment can carry no claim set at all.</summary>
    /// <returns>The segment and what is wrong with it.</returns>
    /// <remarks>
    /// Three of the four are encoded here rather than written out as base64url, so the case is the
    /// JSON it says it is: a hand-transcribed segment that had decoded to something else would
    /// still fail, and would be testing a different thing than its name claims.
    /// </remarks>
    public static TheoryData<string, string> UnreadablePayloads()
    {
        var data = new TheoryData<string, string>
        {
            { "not base64url at all!!", "not base64url" },
            { LicenseMinter.EncodeText("not json"), "base64url of something that is not JSON" },
            { LicenseMinter.EncodeText("[\"an\",\"array\"]"), "a JSON array rather than an object" },
            { LicenseMinter.EncodeText("null"), "JSON null" },
        };

        return data;
    }

    [Fact]
    public void The_audience_is_answered_before_any_other_claim()
    {
        // §5 step 7 lists `aud` first, and the order is what a payload with two bad claims reports.
        // A `sheets` engine handed a sibling product's licence should say so rather than complaining
        // about whatever else it noticed on the way past.
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Audience] = "\"words\"";
        claims[LicenseClaimsReader.Lic] = "\"not-a-guid\"";
        claims[LicenseClaimsReader.Tier] = "\"platinum\"";

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(LicenseClaimsReader.Audience, claim);
    }

    [Fact]
    public void The_tier_is_answered_before_the_affiliates_rule_it_governs()
    {
        // The one order dependency inside step 7 that is real rather than incidental: `affiliates`
        // is a rule *about* `tier`, so a payload whose tier is nonsense cannot be told whether its
        // affiliates belong.
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Tier] = "\"platinum\"";
        claims[LicenseClaimsReader.Affiliates] = "[\"Some Other Entity Ltd\"]";

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(LicenseClaimsReader.Tier, claim);
    }

    [Theory]
    [InlineData(LicenseClaimsReader.Audience, LicenseClaimsReader.Lic)]
    [InlineData(LicenseClaimsReader.Lic, LicenseClaimsReader.Sub)]
    [InlineData(LicenseClaimsReader.Sub, LicenseClaimsReader.Tier)]
    [InlineData(LicenseClaimsReader.Tier, LicenseClaimsReader.MaintenanceUntil)]
    [InlineData(LicenseClaimsReader.MaintenanceUntil, LicenseClaimsReader.IssuedAt)]
    [InlineData(LicenseClaimsReader.IssuedAt, LicenseClaimsReader.Affiliates)]
    public void A_payload_with_two_bad_claims_names_the_earlier_of_them(string earlier, string later)
    {
        // §5 step 7 lists what it validates — aud, lic, sub, tier, maintenance_until, iat,
        // affiliates — and that list, rather than §2's table order, is the order a payload with
        // more than one thing wrong reports, so the claim W9004 names is the same one on every run
        // and a fixture's expected reason does not depend on which check happened to run first.
        //
        // The two ends of the list had a case each (`aud` before everything, and `tier` before the
        // affiliates rule it governs) and the four adjacencies between them had none: the middle of
        // step 7 could be reordered with this suite still green. Swept adjacency by adjacency
        // rather than as one seven-claim payload, because a single payload with everything wrong
        // proves only that the first check is first.
        Dictionary<string, string> claims = Example();
        Break(claims, earlier);
        Break(claims, later);

        Assert.False(TryRead(Payload(claims), out _, out string? claim));
        Assert.Equal(earlier, claim);
    }

    [Fact]
    public void A_non_ascii_claim_value_survives_as_utf8()
    {
        // The LIC/enterprise-affiliates vector's reason for existing, at the reader's level: §2
        // calls each entry an exact legal entity name, and the payload is UTF-8 under a base64url
        // that keeps the file itself ASCII.
        Assert.True(TryRead(LicenseVectors.EnterpriseAffiliatesPayload, out LicenseClaims? claims, out _));
        string[] expected = ["Litware Nord AG", "Litware Süd AG", "Litware Ost AG"];
        Assert.Equal(expected, claims.Affiliates);
    }

    [Fact]
    public void The_trial_window_is_thirty_days_from_iat()
    {
        // §8.1's window, stated once on the claims so §5 step 8b and §10's "Trial expires:" line
        // cannot each arrive at their own idea of a day.
        Assert.True(TryRead(LicenseVectors.TrialActivePayload, out LicenseClaims? claims, out _));

        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(claims.IssuedAt), claims.IssuedAtUtc);
        Assert.Equal(claims.IssuedAtUtc.AddDays(30), claims.TrialExpiresAtUtc);
        Assert.Equal(30, LicenseClaims.TrialDays);
    }

    /// <summary>
    /// Makes one claim of FS-15 §2's table fail its own rule, leaving every other claim valid.
    /// </summary>
    /// <param name="claims">The payload members.</param>
    /// <param name="name">The claim to break.</param>
    /// <remarks>
    /// A value of the right JSON type that breaks the claim's own rule, rather than a removal or a
    /// type error: those two are one failure already
    /// (<see cref="A_claim_of_the_wrong_json_type_is_the_same_failure_as_a_missing_one"/>), and
    /// going through the rule keeps each row exercising the check §5 step 7 actually runs at that
    /// position. <c>affiliates</c> breaks by being present at all, which is what §2 forbids
    /// everywhere but enterprise and what <see cref="Example"/>'s professional tier makes true.
    /// </remarks>
    private static void Break(Dictionary<string, string> claims, string name) =>
        claims[name] = name switch
        {
            LicenseClaimsReader.Audience => "\"words\"",
            LicenseClaimsReader.Lic => "\"not-a-guid\"",
            LicenseClaimsReader.Sub => "\"\"",
            LicenseClaimsReader.Tier => "\"platinum\"",
            LicenseClaimsReader.MaintenanceUntil => "\"2027-5-1\"",
            LicenseClaimsReader.IssuedAt => "0",
            LicenseClaimsReader.Affiliates => "[\"Some Other Entity Ltd\"]",
            _ => throw new ArgumentOutOfRangeException(
                nameof(name),
                name,
                "FS-15 §5 step 7 validates seven claims and this is not one of them."),
        };

    /// <summary>FS-15 §2's example claims with the tier raised to enterprise.</summary>
    /// <returns>The claims.</returns>
    private static Dictionary<string, string> Enterprise()
    {
        Dictionary<string, string> claims = Example();
        claims[LicenseClaimsReader.Tier] = $"\"{LicenseTiers.Enterprise}\"";

        return claims;
    }

    /// <summary>A compact JSON payload from claim-name to raw-JSON-value pairs.</summary>
    /// <param name="claims">The members.</param>
    /// <returns>The payload JSON.</returns>
    private static string Payload(Dictionary<string, string> claims) =>
        "{" + string.Join(',', claims.Select(member => $"\"{member.Key}\":{member.Value}")) + "}";

    /// <summary>
    /// Runs FS-15 §5 step 7 over a payload, encoding it the way a licence carries one.
    /// </summary>
    /// <param name="payloadJson">The claims, as compact JSON.</param>
    /// <param name="claims">The validated claims.</param>
    /// <param name="claim">The claim that refused.</param>
    /// <returns>Whether the payload is a valid §2 claim set.</returns>
    /// <remarks>
    /// Through the base64url segment rather than the JSON directly, because that is what step 7 is
    /// handed: <c>LicenseSignatureResult.PayloadSegment</c> is segment 2 exactly as the licence
    /// spells it, and the decoding is step 7's own first act.
    /// </remarks>
    private static bool TryRead(
        string payloadJson,
        [NotNullWhen(true)] out LicenseClaims? claims,
        out string? claim) =>
        LicenseClaimsReader.TryRead(
            LicenseMinter.Encode(Encoding.UTF8.GetBytes(payloadJson)),
            out claims,
            out claim);
}
