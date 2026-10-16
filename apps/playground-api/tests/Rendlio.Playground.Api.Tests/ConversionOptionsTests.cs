using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §3.1 step 8: the <c>options</c> object, and what is not one — plus §3.4's one addition to
/// it.
/// </summary>
/// <remarks>
/// The ladder tests drive a handful of these over HTTP; this is the table, because the rule has more
/// edges than a route test should carry — and because "unknown fields rejected" and the email shape
/// are the two places where a lenient parser would silently accept something the queue message then
/// carries onward.
/// </remarks>
public sealed class ConversionOptionsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_absent_options_field_is_the_documented_defaults(string? json)
    {
        // §3.1 makes the field optional, so a caller who sent nothing asked for the defaults rather
        // than for a rejection.
        ConversionOptions.TryParse(json, out ConversionOptions options).ShouldBeTrue();

        options.Pdfa.ShouldBeFalse();
        options.Email.ShouldBeNull();
        options.MarketingOptIn.ShouldBeFalse();

        // The URS COR-03 / PLAY-22 consent. A consent that defaulted to true would be no consent.
        options.CorpusOptIn.ShouldBeFalse();
    }

    [Fact]
    public void An_empty_object_is_the_same_as_no_object()
    {
        ConversionOptions.TryParse("{}", out ConversionOptions options).ShouldBeTrue();

        options.Pdfa.ShouldBeFalse();
        options.Email.ShouldBeNull();
        options.MarketingOptIn.ShouldBeFalse();
        options.CorpusOptIn.ShouldBeFalse();
    }

    [Fact]
    public void Every_member_FS_16_names_is_read()
    {
        ConversionOptions.TryParse(
            """{"pdfa":true,"email":"a@b.example","marketingOptIn":true,"corpusOptIn":true}""",
            out ConversionOptions options).ShouldBeTrue();

        options.Pdfa.ShouldBeTrue();
        options.Email.ShouldBe("a@b.example");
        options.MarketingOptIn.ShouldBeTrue();
        options.CorpusOptIn.ShouldBeTrue();
    }

    [Theory]
    [InlineData("""{"unknown":true}""")]
    [InlineData("""{"pdfa":true,"engine":"v2"}""")]
    [InlineData("""{"PDFA":true}""")]
    [InlineData("""{"Email":"a@b.example"}""")]
    [InlineData("""{"corpusoptin":true}""")]
    public void An_unknown_member_is_rejected_and_a_case_variant_is_an_unknown_member(string json)
    {
        // §3.1: "unknown fields rejected". Case-sensitive matching is what makes the second half
        // true — with insensitive matching `PDFA` would bind to `pdfa` and the rejection rule would
        // never see it. It also keeps the FS-16 conversions engine discriminator out, which the WI
        // names as rejected gold-plating rather than a missing feature.
        ConversionOptions.TryParse(json, out _).ShouldBeFalse(json);
    }

    [Theory]
    [InlineData("""{"pdfa":"true"}""")]
    [InlineData("""{"pdfa":1}""")]
    [InlineData("""{"pdfa":null}""")]
    [InlineData("""{"corpusOptIn":"yes"}""")]
    [InlineData("""{"email":42}""")]
    [InlineData("""{"email":[]}""")]
    public void A_member_of_the_wrong_type_is_a_rejection_rather_than_a_coercion(string json)
    {
        // A `1` read as true would be a consent the caller never gave, in the one member where that
        // matters most.
        ConversionOptions.TryParse(json, out _).ShouldBeFalse(json);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("\"a string\"")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("""{"pdfa":true,}""")]
    [InlineData("""{/* comment */"pdfa":true}""")]
    public void A_value_that_is_not_the_object_at_all_is_a_rejection(string json)
    {
        ConversionOptions.TryParse(json, out _).ShouldBeFalse(json);
    }

    [Theory]
    [InlineData("a@b.example")]
    [InlineData("first.last@sub.domain.example")]
    [InlineData("user+tag@example.co.uk")]
    [InlineData("x@y.zz")]
    public void An_address_of_the_shape_FS_16_asks_for_is_accepted(string email)
    {
        ConversionOptions.TryParse($$"""{"email":"{{email}}"}""", out ConversionOptions options)
            .ShouldBeTrue(email);

        options.Email.ShouldBe(email);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-at-sign")]
    [InlineData("@example.com")]
    [InlineData("a@")]
    [InlineData("a@b")]
    [InlineData("a@.com")]
    [InlineData("a@com.")]
    [InlineData("a@b..com")]
    [InlineData("two@at@example.com")]
    [InlineData("a b@example.com")]
    [InlineData("a@exam ple.com")]
    public void An_address_outside_that_shape_is_a_rejection(string email)
    {
        ConversionOptions.TryParse($$"""{"email":"{{email}}"}""", out _).ShouldBeFalse(email);
    }

    [Fact]
    public void An_address_at_the_254_character_bound_is_accepted_and_one_past_it_is_not()
    {
        // §3.1: "≤254 chars". The bound is a number in one place, so it is read from the code rather
        // than typed here.
        const string Domain = "@b.example";
        string atBound = new string('a', ConversionOptions.MaxEmailLength - Domain.Length) + Domain;
        string overBound = new string('a', ConversionOptions.MaxEmailLength - Domain.Length + 1) + Domain;

        atBound.Length.ShouldBe(ConversionOptions.MaxEmailLength);

        ConversionOptions.TryParse($$"""{"email":"{{atBound}}"}""", out _).ShouldBeTrue();
        ConversionOptions.TryParse($$"""{"email":"{{overBound}}"}""", out _).ShouldBeFalse();
    }

    [Fact]
    public void An_explicit_null_email_is_the_same_as_no_email()
    {
        // `"email": null` is what a form serialiser writes for an empty optional field, and §3.1
        // types the member `string?` — so it is the absent case rather than a malformed address.
        ConversionOptions.TryParse("""{"email":null}""", out ConversionOptions options).ShouldBeTrue();
        options.Email.ShouldBeNull();
    }

    [Theory]
    [InlineData(@"{""email"":""a\n@b.example""}")]
    [InlineData(@"{""email"":""a\r\nBcc: someone@example.test""}")]
    [InlineData(@"{""email"":""a\u0000@b.example""}")]
    [InlineData(@"{""email"":""a\t@b.example""}")]
    public void A_control_character_never_reaches_the_queue_message(string json)
    {
        // These are LEGAL JSON — the escapes decode to real control characters inside the string —
        // so the parser accepts them and the shape check is what has to refuse. A newline in the
        // address is a header-injection shape for whatever sends the mail, and the address travels
        // to a consumer this service does not control.
        ConversionOptions.TryParse(json, out _).ShouldBeFalse(json);
    }

    // ── §3.4's one addition. The parse above is identical on both routes; this is not. ───────────

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("""{"pdfa":false}""")]
    [InlineData("""{"pdfa":false,"email":"a@b.example","marketingOptIn":true,"corpusOptIn":true}""")]
    public void Options_that_did_not_ask_for_pdfa_are_allowed_in_both_pipelines(string? json)
    {
        // `pdfa: false` in particular: §3.4 says "options.pdfa is rejected" without saying whether
        // the MEMBER or the REQUEST is what is rejected, and the reading here is the request — a
        // false says exactly what a diagnose job does anyway, and it lets the island post one
        // options object to both routes. Recorded as an FS-16 §3.4 [OPEN] in the lane README.
        ConversionOptions.TryParse(json, out ConversionOptions options).ShouldBeTrue();

        options.IsAllowedIn(JobMode.Convert).ShouldBeTrue();
        options.IsAllowedIn(JobMode.Diagnose).ShouldBeTrue();
    }

    [Theory]
    [InlineData("""{"pdfa":true}""")]
    [InlineData("""{"pdfa":true,"email":"a@b.example"}""")]
    [InlineData("""{"corpusOptIn":true,"pdfa":true}""")]
    public void A_request_for_pdfa_is_allowed_in_convert_and_refused_in_diagnose(string json)
    {
        // §3.4: the report "is produced from structure only; no PDF, no thumbnails, no cell content
        // is ever rendered or stored" — so there is nothing for PDF/A-2b to be a conformance level
        // OF. The convert half of each row is what makes this a MODE rule rather than a new parse
        // rule: the same JSON is perfectly good on the other route.
        ConversionOptions.TryParse(json, out ConversionOptions options).ShouldBeTrue(json);

        options.IsAllowedIn(JobMode.Convert).ShouldBeTrue(json);
        options.IsAllowedIn(JobMode.Diagnose).ShouldBeFalse(json);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mode_outside_the_two_throws_rather_than_taking_the_permissive_arm(bool pdfa)
    {
        // The documented `<exception>` on IsAllowedIn, and the one assertion that holds its SHAPE
        // rather than its answers. Written as `mode != Diagnose || !Pdfa` the two theories above
        // stay green — Convert is still true, Diagnose still refuses a pdfa — while a third
        // JobMode silently inherits the ALLOWING arm. This is the row that goes red for that,
        // and it is the twin of ConvertJobMessageTests'
        // A_mode_outside_the_two_throws_rather_than_being_written_as_convert: one rung apart, the
        // same refusal to guess which pipeline a caller is in.
        //
        // Both pdfa values, because the permissive rewrite differs by it: with `pdfa: true` the
        // wrong arm returns true, with `pdfa: false` it returns true as well and only the
        // exception distinguishes a rule that ran from one that did not.
        ConversionOptions.TryParse(pdfa ? """{"pdfa":true}""" : "{}", out ConversionOptions options)
            .ShouldBeTrue();

        Should.Throw<ArgumentOutOfRangeException>(() => options.IsAllowedIn((JobMode)42));
    }

    [Fact]
    public void The_parse_itself_is_mode_blind()
    {
        // The rule is a SECOND call rather than a parameter of the first, so no future call site can
        // obtain a different PARSE by passing a different mode. `pdfa: true` parses on both routes;
        // only IsAllowedIn tells them apart.
        ConversionOptions.TryParse("""{"pdfa":true}""", out ConversionOptions options).ShouldBeTrue();
        options.Pdfa.ShouldBeTrue();
    }

    [Fact]
    public void The_failed_parse_leaves_the_defaults_rather_than_a_half_read_object()
    {
        // The out parameter is read by nothing on the failure path today, and it must stay safe to
        // read: a half-populated options object escaping a rejection is how a caller's `corpusOptIn`
        // could survive a request that was refused.
        ConversionOptions.TryParse("""{"corpusOptIn":true,"unknown":1}""", out ConversionOptions options)
            .ShouldBeFalse();

        options.CorpusOptIn.ShouldBeFalse();
        options.ShouldBeSameAs(ConversionOptions.Defaults);
    }
}
