using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// How <c>--timeout</c> (FS-10 §2) and <c>RENDLIO_TIMEOUT</c> (FS-12 §5) reach
/// <see cref="ResourceLimits.Timeout"/>. FS-12 §5 and FS-10 §7 both state the order — flag &gt;
/// environment &gt; default — and this file is where that order is a fact rather than a sentence.
/// </summary>
/// <remarks>
/// The sibling of <see cref="MaxMemoryFlagTests"/>, and deliberately its mirror: the two are the
/// only rows of the FS-12 §5 registry that FS-10 §2 also gives a flag, so a rule that held for one
/// and not the other would be a rule nobody stated. The enforcement half — the deadline, the
/// watchdog and the W8109 throw — is <c>ResourceGovernorTests</c>' and
/// <c>Rendlio.Engine.Tests.ConversionWatchdogTests</c>'.
/// </remarks>
public sealed class TimeoutFlagTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] pairs)
    {
        Dictionary<string, string> map =
            pairs.ToDictionary(static p => p.Name, static p => p.Value, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out string? value) ? value : null;
    }

    private static ResourceLimits Resolve(string? flag, params (string Name, string Value)[] environment) =>
        ResourceLimits.FromEnvironment(Env(environment)).WithTimeoutFlag(flag);

    [Fact]
    public void With_neither_the_flag_nor_the_variable_the_default_stands()
    {
        // FS-10 §2's default for the row, and FS-12 §5's: 300 seconds. Read from the registry
        // rather than typed, so this asserts that the flag leaves it alone and not what it is.
        Resolve(flag: null).Timeout.ShouldBe(ResourceLimits.Defaults.Timeout);
    }

    [Fact]
    public void The_variable_alone_sets_the_deadline_in_seconds()
    {
        Resolve(flag: null, ("RENDLIO_TIMEOUT", "45")).Timeout.ShouldBe(TimeSpan.FromSeconds(45));
    }

    [Fact]
    public void The_flag_alone_sets_the_deadline_in_seconds()
    {
        // Unlike --max-memory, the flag and the variable agree on their unit, so the two spellings
        // of 45 seconds have to reach the same TimeSpan and not merely the same number.
        Resolve("45").Timeout.ShouldBe(TimeSpan.FromSeconds(45));
        Resolve("45").Timeout.ShouldBe(Resolve(flag: null, ("RENDLIO_TIMEOUT", "45")).Timeout);
    }

    [Fact]
    public void The_flag_beats_the_variable()
    {
        // FS-12 §5's precedence sentence in one line: an operator who set the variable in a
        // container image and then passed the flag on one invocation gets the flag.
        Resolve("45", ("RENDLIO_TIMEOUT", "600")).Timeout.ShouldBe(TimeSpan.FromSeconds(45));
    }

    [Fact]
    public void An_absent_flag_leaves_the_variable_standing()
    {
        Resolve(flag: null, ("RENDLIO_TIMEOUT", "600")).Timeout.ShouldBe(TimeSpan.FromSeconds(600));
    }

    [Fact]
    public void The_flag_leaves_the_sandbox_deadline_where_it_finds_it_when_it_is_not_passed()
    {
        // FS-12 §16 gives a sandboxed host a 60-second deadline instead of 300. The flag is the
        // strongest precedence level, so it may raise that — but not by being absent.
        var sandboxed = ResourceLimits.FromEnvironment(Env(("RENDLIO_SANDBOX", "1")));

        sandboxed.WithTimeoutFlag(null).Timeout.ShouldBe(ResourceLimits.SandboxDefaults.Timeout);
        sandboxed.WithTimeoutFlag("600").Timeout.ShouldBe(TimeSpan.FromSeconds(600));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("1.5")]
    [InlineData("1,024")]
    [InlineData("1_024")]
    [InlineData("0x10")]
    [InlineData("30s")]
    [InlineData("١٢٣")]
    [InlineData("none")]
    public void A_flag_value_outside_the_grammar_is_a_usage_error(string value)
    {
        // FS-12 §5's "parseable" paragraph, applied to the flag: base-10 ASCII digits, invariant
        // culture, no sign, no separators, no radix prefix, strictly positive. Nothing here is
        // clamped or partially honoured — a deadline other than the one asked for is worse than a
        // refusal, in both directions.
        Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithTimeoutFlag(value));
    }

    [Fact]
    public void The_empty_flag_value_is_an_error_where_the_empty_variable_is_not()
    {
        // §5 lets an empty *variable* mean "unset" for a stated reason — clearing a variable is how
        // a host removes one, and on Windows unset and empty are indistinguishable. Neither half is
        // true of argv, so the carve-out does not travel.
        ResourceLimits.FromEnvironment(Env(("RENDLIO_TIMEOUT", ""))).Timeout
            .ShouldBe(ResourceLimits.Defaults.Timeout);

        Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithTimeoutFlag(""));
    }

    [Fact]
    public void A_usage_error_names_the_flag_and_the_unit_it_counts_in()
    {
        // Both spellings count seconds, so the unit is not the trap --max-memory's is. What has to
        // be right is the *name*: an operator who mistyped the flag must not be told about the
        // variable, and the generic "units" fallback would tell them about neither.
        LimitOverrideException flag =
            Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithTimeoutFlag("soon"));

        flag.Message.ShouldContain(ResourceLimits.TimeoutFlag);
        flag.Message.ShouldContain("seconds");
        flag.Message.ShouldNotContain("units");

        LimitOverrideException variable = Should.Throw<LimitOverrideException>(() =>
            ResourceLimits.FromEnvironment(Env(("RENDLIO_TIMEOUT", "soon"))));

        variable.Message.ShouldContain("RENDLIO_TIMEOUT");
        variable.Message.ShouldContain("seconds");
    }

    [Fact]
    public void A_flag_at_the_representable_ceiling_resolves_and_one_past_it_is_refused()
    {
        // FS-12 §8 item 3 backs the deadline with a CancellationTokenSource, whose delay cannot
        // exceed uint.MaxValue - 1 milliseconds. Past that the value is not a longer deadline but a
        // governor that cannot be constructed, so §5's "within the range of the row's type" applies
        // — the same reading the variable's route already takes.
        ResourceLimits.Defaults
            .WithTimeoutFlag(ResourceLimits.MaxTimeoutSeconds.ToString(CultureInfo.InvariantCulture))
            .Timeout
            .ShouldBe(TimeSpan.FromSeconds(ResourceLimits.MaxTimeoutSeconds));

        LimitOverrideException thrown = Should.Throw<LimitOverrideException>(() =>
            ResourceLimits.Defaults.WithTimeoutFlag(
                (ResourceLimits.MaxTimeoutSeconds + 1).ToString(CultureInfo.InvariantCulture)));

        // Both usage errors are exit 3, so only the message tells them apart — and a value every
        // character of which is a digit is not corrected by being called unreadable.
        thrown.Message.ShouldContain(ResourceLimits.TimeoutFlag);
        thrown.Message.ShouldContain(
            ResourceLimits.MaxTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
        thrown.Message.ShouldContain("largest value this limit accepts");
    }

    [Theory]
    [InlineData("9223372036854775808")]
    [InlineData("99999999999999999999999999999999")]
    public void A_flag_too_large_for_the_parser_is_still_only_a_usage_error(string value)
    {
        // Every character is an ASCII digit and the value is strictly positive, so nothing about
        // its shape is wrong — the parse is what fails. FS-12 §5 gives that one verdict, exit 3,
        // which stays true only while the refusal is a LimitOverrideException: an OverflowException
        // escaping the resolution layer is an unhandled crash on a mistyped flag.
        Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithTimeoutFlag(value));
    }

    [Fact]
    public void The_flag_is_spelled_the_way_FS10_section_2_spells_it()
    {
        // One string, three readers: the FS-10 §2 option table the parser matches, the usage error
        // above, and this resolver. CliGrammarContractTests holds the table against FS-10 itself.
        ResourceLimits.TimeoutFlag.ShouldBe("--timeout");
    }

    [Fact]
    public void Only_the_timeout_row_moves()
    {
        // A `with` expression that named the wrong member would still compile and still pass every
        // assertion above, because nothing else here reads another row.
        ResourceLimits resolved = ResourceLimits.Defaults.WithTimeoutFlag("45");

        resolved.ShouldBe(ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(45) });
    }
}
