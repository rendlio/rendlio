using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The FS-16 §3.1 comparison, value by value: <c>PLAY_ENABLED != "true"</c> closes the playground.
/// </summary>
/// <remarks>
/// The point of enumerating these is that the rule is strict and fail-closed, and that is a
/// decision rather than an accident. An operator flipping the switch under §8.3 needs to know that
/// <c>True</c> does not open the playground and <c>false</c> does not half-close it.
/// </remarks>
public sealed class KillSwitchTests
{
    [Fact]
    public void Exactly_the_lowercase_string_true_opens_the_playground()
    {
        KillSwitch.IsClosed(With("true")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]          // unset — the state a revision that never configured it is in
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("false")]
    [InlineData("False")]
    [InlineData("True")]        // FS-16 §3.1 spells the comparison against "true", not against a bool
    [InlineData("TRUE")]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("on")]
    [InlineData("enabled")]
    [InlineData(" true")]       // a stray space is still not "true"
    [InlineData("true ")]
    public void Anything_other_than_true_closes_it(string? configured)
    {
        KillSwitch.IsClosed(With(configured)).ShouldBeTrue(
            "FS-16 §3.1 step 1 is `PLAY_ENABLED != \"true\"`, and a kill switch fails closed");
    }

    [Fact]
    public void The_key_is_in_the_lane_namespace_and_is_not_an_engine_variable()
    {
        // RENDLIO_* is the engine's family (FS-00 §2); service-side operational flags are PLAY_*
        // and ops-internal. A collision here would be a name that means two things.
        PlaygroundSettings.EnabledKey.ShouldBe("PLAY_ENABLED");
        PlaygroundSettings.EnabledKey.ShouldStartWith("PLAY_");
        PlaygroundSettings.EnabledKey.ShouldNotStartWith("RENDLIO");
    }

    [Fact]
    public void The_switch_is_read_through_the_configuration_root_every_time()
    {
        // Nothing is cached, which is how FS-16 §8.3's "within 30 s" is met: the same instance
        // answers differently the moment its provider does. A cached bool would pass every other
        // test in this class and still miss the requirement.
        var source = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [PlaygroundSettings.EnabledKey] = "true",
        };
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(source)
            .Build();

        KillSwitch.IsClosed(configuration).ShouldBeFalse();

        configuration[PlaygroundSettings.EnabledKey] = "false";

        KillSwitch.IsClosed(configuration).ShouldBeTrue();
    }

    [Fact]
    public void A_null_configuration_is_a_programming_error_not_a_closed_switch()
    {
        Should.Throw<ArgumentNullException>(() => KillSwitch.IsClosed(null!));
    }

    private static IConfiguration With(string? enabled)
    {
        var source = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (enabled is not null)
        {
            source[PlaygroundSettings.EnabledKey] = enabled;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(source).Build();
    }
}
