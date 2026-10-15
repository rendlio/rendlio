using System.Text.Json;
using Rendlio.Playground.Api.Errors;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The FS-16 §3 envelope on the wire: <c>{ "error": { "code", "message" } }</c>, and the top-level
/// <c>killSwitch</c> §3.1 adds to the kill switch's 503 and to nothing else.
/// </summary>
/// <remarks>
/// Asserted on the serialised body rather than on the object, because the body is what B1's island
/// and its mocked fixtures see (FS-17 Open decision 1). The options are
/// <see cref="JsonSerializerDefaults.Web"/> — what minimal APIs serialise with — so the property
/// names here are the ones a caller receives.
/// </remarks>
public sealed class ErrorEnvelopeTests
{
    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);

    [Fact]
    public void An_ordinary_error_is_the_envelope_and_nothing_else()
    {
        using JsonDocument body = Wire(new ErrorEnvelope("some_code", "Some message."));

        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["error"]);
        body.RootElement.GetProperty("error").EnumerateObject().Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["code", "message"]);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("some_code");
        body.RootElement.GetProperty("error").GetProperty("message").GetString().ShouldBe("Some message.");
    }

    [Fact]
    public void An_ordinary_error_carries_no_kill_switch_member_at_all()
    {
        // Not `killSwitch: false` — absent. FS-16 §3.1 says the flag is what the 503 "additionally
        // carries", and FS-17 §6 has the island switch state on it; a false on every error would
        // make the island's cue a value to compare rather than a member to find.
        using JsonDocument body = Wire(new ErrorEnvelope("some_code", "Some message."));

        body.RootElement.TryGetProperty("killSwitch", out _).ShouldBeFalse();
    }

    [Fact]
    public void The_kill_switch_error_adds_killSwitch_true_at_the_top_level()
    {
        using JsonDocument body = Wire(
            new ErrorEnvelope(ApiErrors.TemporarilyDisabled, "The playground is temporarily disabled.")
            {
                KillSwitch = true,
            });

        body.RootElement.EnumerateObject().Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["error", "killSwitch"]);
        body.RootElement.GetProperty("killSwitch").GetBoolean().ShouldBeTrue();
        body.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe("temporarily_disabled");
    }

    [Fact]
    public void The_kill_switch_code_is_the_spelling_FS_16_uses()
    {
        // Clients switch on the code, so its spelling is the contract — snake_case, no product
        // token, and the same string FS-16 §3.1 and §8.3 both name.
        ApiErrors.TemporarilyDisabled.ShouldBe("temporarily_disabled");
    }

    [Fact]
    public void Every_conversion_ladder_code_is_the_spelling_FS_16_section_3_1_uses()
    {
        // The six §3.1 names a rung by. B1 mocks these from the same FS text (FS-17 Open decision
        // 1) and FS-17 §6 maps each to a sentence the visitor reads, so a spelling that drifted here
        // would leave the island with a branch it never takes.
        ApiErrors.FileTooLarge.ShouldBe("file_too_large");
        ApiErrors.RateLimited.ShouldBe("rate_limited");
        ApiErrors.MissingField.ShouldBe("missing_field");
        ApiErrors.TurnstileFailed.ShouldBe("turnstile_failed");
        ApiErrors.UnsupportedType.ShouldBe("unsupported_type");
        ApiErrors.EncryptedFile.ShouldBe("encrypted_file");
        ApiErrors.BadOptions.ShouldBe("bad_options");
    }

    [Theory]
    [InlineData("", "message")]
    [InlineData(" ", "message")]
    [InlineData("code", "")]
    [InlineData("code", " ")]
    public void A_blank_code_or_message_is_refused_rather_than_serialised(string code, string message)
    {
        // An envelope with an empty code is an error a client cannot switch on, which is worse
        // than no envelope: it looks handled.
        Should.Throw<ArgumentException>(() => new ErrorEnvelope(code, message));
    }

    [Fact]
    public void Every_code_this_surface_can_return_is_snake_case_and_product_free()
    {
        string[] codes =
        [
            ApiErrors.TemporarilyDisabled,
            ApiErrors.FileTooLarge,
            ApiErrors.RateLimited,
            ApiErrors.MissingField,
            ApiErrors.TurnstileFailed,
            ApiErrors.UnsupportedType,
            ApiErrors.EncryptedFile,
            ApiErrors.BadOptions,
            ApiErrors.NotFound,
            ApiErrors.MethodNotAllowed,
            ApiErrors.NotImplemented,
            ApiErrors.Unexpected,
        ];

        foreach (string code in codes)
        {
            code.ShouldNotBeNullOrWhiteSpace();
            code.ShouldBe(code.ToLowerInvariant());
            code.ShouldNotContain("rendlio", Case.Insensitive);
            code.ShouldNotContain("excel", Case.Insensitive);
            code.All(character => char.IsAsciiLetterLower(character) || character == '_')
                .ShouldBeTrue($"{code} is not snake_case");
        }

        codes.Distinct(StringComparer.Ordinal).Count().ShouldBe(codes.Length);
    }

    private static JsonDocument Wire(ErrorEnvelope envelope) =>
        JsonDocument.Parse(JsonSerializer.Serialize(envelope, WebDefaults));
}
