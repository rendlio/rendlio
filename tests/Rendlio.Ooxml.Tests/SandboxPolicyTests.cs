using System.Collections.Immutable;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Sandbox mode (FS-12 §16): the flag, the option deny-list, and the two font capabilities
/// §12.4 takes away. Every expectation here is quoted from §16's five items, because those five
/// items are the whole promise a host makes when it puts Rendlio in front of untrusted uploads.
/// </summary>
public sealed class SandboxPolicyTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] pairs)
    {
        Dictionary<string, string> map =
            pairs.ToDictionary(static p => p.Name, static p => p.Value, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out string? value) ? value : null;
    }

    private static Func<string, string?> Sandbox(string value) =>
        Env((ResourceLimitRegistry.SandboxVariable, value));

    [Fact]
    public void The_deny_list_is_the_FS12_section_16_table()
    {
        // Pinned deliberately, and it is the point of §16.4: the deny-list is in code so that
        // adding an option is also a decision about this table. Changing this assertion is how
        // that decision gets recorded.
        SandboxPolicy.DenyList.ShouldBe(
        [
            new SandboxDenial("--fonts-dir", null, SandboxDenialReason.UserFontDirectory),
            new SandboxDenial("RENDLIO_FONTS_DIR", null, SandboxDenialReason.UserFontDirectory),
            new SandboxDenial("--use-system-fonts", null, SandboxDenialReason.SystemFonts),
            new SandboxDenial("--recalculate", "strict-v1", SandboxDenialReason.RecalculationEngine),
            new SandboxDenial("RENDLIO_RECALCULATE", "strict-v1", SandboxDenialReason.RecalculationEngine),
            new SandboxDenial("--recalculate", "auto", SandboxDenialReason.RecalculationEngine),
            new SandboxDenial("RENDLIO_RECALCULATE", "auto", SandboxDenialReason.RecalculationEngine),
        ]);
    }

    [Fact]
    public void The_deny_list_cannot_be_rewritten_through_the_list_it_hands_out()
    {
        // Same reasoning as ResourceLimitRegistry.All: a process-wide static security table
        // behind IReadOnlyList over a plain array can be cast back and emptied, which here would
        // silently re-enable every denied option for the rest of the process.
        IReadOnlyList<SandboxDenial> rows = SandboxPolicy.DenyList;

        (rows is SandboxDenial[]).ShouldBeFalse();
        rows.ShouldBeOfType<ImmutableArray<SandboxDenial>>();
        SandboxPolicy.DenyList.ShouldBe(rows);
    }

    [Fact]
    public void Every_denied_option_is_refused_with_W8112_at_exit_3()
    {
        // §16 items 1-3 and the warning table's W8112 row: severity error, result invalid-input,
        // exit 3 — one refusal per option, so a host that passed two hears about both.
        foreach (SandboxDenial row in SandboxPolicy.DenyList)
        {
            GuardFault fault = SandboxPolicy.On.Validate(row.Option, row.DeniedValue).ShouldNotBeNull(row.Option);

            fault.Code.ShouldBe(SecurityWarnings.SandboxOptionDisabled, row.Option);
            fault.Severity.ShouldBe(WarningSeverity.Error, row.Option);
            fault.Terminal.ShouldBe(TerminalCondition.InvalidInput, row.Option);
            fault.ExitCode.ShouldBe(3, row.Option);
            fault.Format(SecurityWarnings.Messages)
                .ShouldBe($"W8112: Option '{row.Denied}' is disabled in sandbox mode", row.Option);
        }
    }

    [Fact]
    public void A_value_scoped_refusal_names_the_value_it_refused()
    {
        // "Option '--recalculate' is disabled" would be false: --recalculate=off is the one M1
        // mode and stays available, so W8112 has to name the thing that was actually refused.
        SandboxPolicy.On.Validate("--recalculate", SandboxPolicy.StrictV1)
            .ShouldNotBeNull()
            .Format(SecurityWarnings.Messages)
            .ShouldBe("W8112: Option '--recalculate=strict-v1' is disabled in sandbox mode");
    }

    [Theory]
    [InlineData("/fonts")]
    [InlineData("")]
    [InlineData(null)]
    public void The_fonts_dir_option_is_refused_whatever_it_is_set_to(string? value)
    {
        // §16 item 1 says "any fonts-dir flag", and the flag is repeatable and also takes a
        // value on `rendlio sheets fonts list` (FS-10 §2, §3) — so the option name alone decides.
        SandboxPolicy.On.Validate("--fonts-dir", value).ShouldNotBeNull();
        SandboxPolicy.On.Validate("RENDLIO_FONTS_DIR", value).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("off")]
    [InlineData(null)]
    [InlineData("strict-v2")]
    public void Recalculation_stays_available_in_sandbox_mode_for_every_value_but_strict_v1(string? value)
    {
        // §16 item 3 denies one value. `off` is the only M1 mode (FS-11 §3.8) and a sandbox that
        // refused it would refuse every conversion; an unknown value is FS-10's usage error to
        // report, not a sandbox refusal to dress up as one.
        SandboxPolicy.On.Validate("--recalculate", value).ShouldBeNull();
        SandboxPolicy.On.Validate("RENDLIO_RECALCULATE", value).ShouldBeNull();
    }

    [Theory]
    [InlineData("--timeout", "60")]
    [InlineData("--format", "pdf")]
    [InlineData("--deterministic", null)]
    [InlineData("RENDLIO_MAX_MEMORY", "268435456")]
    // Near misses: the match is ordinal on the canonical spelling, so nothing is refused by
    // looking similar and nothing denied is let through by looking different.
    [InlineData("--fonts-directory", "/fonts")]
    [InlineData("--FONTS-DIR", "/fonts")]
    [InlineData("fonts-dir", "/fonts")]
    public void An_option_that_is_not_on_the_list_is_allowed(string option, string? value)
    {
        SandboxPolicy.On.Validate(option, value).ShouldBeNull(option);
    }

    [Fact]
    public void Nothing_is_denied_outside_sandbox_mode()
    {
        // The deny-list is not a general option ban: away from RENDLIO_SANDBOX=1 every row is a
        // supported option, and a user's own fonts directory is their own trust domain
        // (§12.3).
        foreach (SandboxDenial row in SandboxPolicy.DenyList)
        {
            SandboxPolicy.Off.Validate(row.Option, row.DeniedValue).ShouldBeNull(row.Option);
        }
    }

    [Fact]
    public void Only_bundled_fonts_are_loadable_in_sandbox_mode()
    {
        // §16 items 1-2 and §12.4. Stated as capabilities as well as deny-list rows because
        // RENDLIO_FONTS_DIR reaches the resolver through the environment (FS-06 §1 step 1), not
        // only through a flag the deny-list sees.
        SandboxPolicy.On.AllowsUserFontDirectories.ShouldBeFalse();
        SandboxPolicy.On.AllowsSystemFonts.ShouldBeFalse();

        SandboxPolicy.Off.AllowsUserFontDirectories.ShouldBeTrue();
        SandboxPolicy.Off.AllowsSystemFonts.ShouldBeTrue();
    }

    [Fact]
    public void The_flag_turns_the_sandbox_on_only_at_exactly_one()
    {
        SandboxPolicy.FromEnvironment(Sandbox("1")).IsEnabled.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("true")]
    [InlineData("yes")]
    [InlineData("on")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("01")]
    public void Every_other_value_leaves_the_sandbox_off(string value)
    {
        // A security mode that guesses at "true" is one a typo can also switch off, so the flag
        // is exact — and the same exactness already governs which defaults §5 applies.
        SandboxPolicy.FromEnvironment(Sandbox(value)).IsEnabled.ShouldBeFalse(value);
    }

    [Fact]
    public void An_unset_flag_leaves_the_sandbox_off()
    {
        SandboxPolicy.FromEnvironment(Env()).IsEnabled.ShouldBeFalse();
    }

    [Fact]
    public void The_flag_is_read_once_for_the_process()
    {
        // §16: "Read once at process start." A property that re-read the environment could hand
        // one stage a sandboxed policy and the next an unsandboxed one.
        SandboxPolicy first = SandboxPolicy.Current;

        ReferenceEquals(first, SandboxPolicy.Current).ShouldBeTrue();

        // Not decoration: the first version of this cached the environment read in a static
        // field declared above On and Off, and static initialisers run in declaration order —
        // so Current was null for the whole process. It is now read through a nested holder
        // type, which makes the order irrelevant, and this line is what notices if it is not.
        first.ShouldNotBeNull().ShouldBeOneOf(SandboxPolicy.On, SandboxPolicy.Off);
    }

    [Fact]
    public void The_tightened_sandbox_timeout_flows_through_from_the_same_flag()
    {
        // §16 item 5, and the check that the two consumers of one flag agree: the limits
        // registry cannot be tightening the timeout for runs the deny-list treats as unsandboxed
        // or the other way round.
        Func<string, string?> on = Sandbox("1");

        SandboxPolicy.FromEnvironment(on).IsEnabled.ShouldBeTrue();
        ResourceLimits.FromEnvironment(on).Timeout.ShouldBe(TimeSpan.FromSeconds(60));
        ResourceLimits.FromEnvironment(on).ShouldBe(ResourceLimits.SandboxDefaults);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("true")]
    [InlineData("")]
    public void The_limits_registry_and_the_policy_never_disagree_about_the_flag(string value)
    {
        Func<string, string?> lookup = Sandbox(value);
        bool sandboxed = SandboxPolicy.FromEnvironment(lookup).IsEnabled;

        ResourceLimits.FromEnvironment(lookup)
            .ShouldBe(sandboxed ? ResourceLimits.SandboxDefaults : ResourceLimits.Defaults, value);
    }

    [Fact]
    public void The_public_entry_points_refuse_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(() => SandboxPolicy.FromEnvironment(null!));
        Should.Throw<ArgumentNullException>(() => SandboxPolicy.On.Validate(null!));
        Should.Throw<ArgumentNullException>(() => SandboxPolicy.Off.Validate(null!));
    }
}
