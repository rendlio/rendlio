using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The resolution half of <c>F-SEC-memory-cap</c>: how <c>--max-memory</c> (FS-10 §2) and
/// <c>RENDLIO_MAX_MEMORY</c> (FS-12 §5) reach <see cref="ResourceLimits.MaxMemoryBytes"/>, and
/// what the run's governor then carries. FS-12 §5 and FS-10 §7 both state the order — flag &gt;
/// environment &gt; default — and this file is where that order is a fact rather than a sentence.
/// </summary>
/// <remarks>
/// The enforcement half — the sampling, the forced collection and the W8110 throw — is
/// <see cref="ResourceGovernorTests"/>'s; what happens to a run once the throw escapes is
/// <c>Rendlio.Engine.Tests.MemoryCapTests</c>'s.
/// </remarks>
public sealed class MaxMemoryFlagTests
{
    private const long OneMegabyte = 1024L * 1024L;

    private static Func<string, string?> Env(params (string Name, string Value)[] pairs)
    {
        Dictionary<string, string> map =
            pairs.ToDictionary(static p => p.Name, static p => p.Value, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out string? value) ? value : null;
    }

    private static ResourceLimits Resolve(string? flag, params (string Name, string Value)[] environment) =>
        ResourceLimits.FromEnvironment(Env(environment)).WithMaxMemoryFlag(flag);

    [Fact]
    public void With_neither_the_flag_nor_the_variable_there_is_no_cap()
    {
        // FS-12 §5's Default column for this row is "unset (no cap)" — the one row in the table
        // whose default is an absence. FS-10 §2 prints a 1024 MB default for the flag instead;
        // FS-10 OPEN-3 records the disagreement, and §5 is the table that calls itself the single
        // source of truth for every quantitative limit, so this is the behaviour until it closes.
        Resolve(flag: null).MaxMemoryBytes.ShouldBeNull();
        ResourceLimits.Defaults.MaxMemoryBytes.ShouldBeNull();
    }

    [Fact]
    public void The_variable_alone_sets_the_cap_in_bytes()
    {
        Resolve(flag: null, ("RENDLIO_MAX_MEMORY", "268435456")).MaxMemoryBytes.ShouldBe(268_435_456L);
    }

    [Fact]
    public void The_flag_alone_sets_the_cap_in_megabytes()
    {
        // The units differ between the two spellings and only one conversion site exists, so a
        // flag of 256 has to land on the same byte count the variable's 268435456 does.
        Resolve("256").MaxMemoryBytes.ShouldBe(256L * OneMegabyte);
        Resolve("256").MaxMemoryBytes.ShouldBe(Resolve(flag: null, ("RENDLIO_MAX_MEMORY", "268435456")).MaxMemoryBytes);
    }

    [Fact]
    public void The_flag_beats_the_variable()
    {
        // The whole of FS-12 §5's precedence sentence in one line: an operator who set the
        // variable in a container image and then passed the flag on one invocation gets the flag.
        Resolve("64", ("RENDLIO_MAX_MEMORY", "268435456")).MaxMemoryBytes.ShouldBe(64L * OneMegabyte);
    }

    [Fact]
    public void An_absent_flag_leaves_the_variable_standing()
    {
        // The other direction of the same rule, and the one an implementation gets wrong by
        // applying the flag layer unconditionally: "no flag" must not overwrite the environment
        // with a null.
        Resolve(flag: null, ("RENDLIO_MAX_MEMORY", "12345")).MaxMemoryBytes.ShouldBe(12_345L);
        ResourceLimits.Defaults.WithMaxMemoryMegabytes(null).MaxMemoryBytes.ShouldBeNull();
    }

    [Fact]
    public void The_flag_layer_touches_no_other_row()
    {
        // A `with` expression that named the wrong property, or a resolution that rebuilt the
        // record from the defaults, would quietly discard every RENDLIO_MAX_* the host had set.
        var environment = ResourceLimits.FromEnvironment(Env(
            ("RENDLIO_MAX_SHEETS", "7"),
            ("RENDLIO_TIMEOUT", "45"),
            ("RENDLIO_MAX_MEMORY", "999")));

        ResourceLimits resolved = environment.WithMaxMemoryFlag("8");

        resolved.MaxMemoryBytes.ShouldBe(8L * OneMegabyte);
        resolved.ShouldBe(environment with { MaxMemoryBytes = 8L * OneMegabyte });
    }

    [Fact]
    public void The_governor_built_for_the_run_carries_the_resolved_cap()
    {
        // FS-12 §6: one governor per conversion, measured against the resolved registry. The
        // resolution above is only worth anything if the object that enforces it reads the same
        // number, so the last link of the chain is asserted rather than assumed.
        ResourceLimits limits = Resolve("16", ("RENDLIO_MAX_MEMORY", "1"));

        using var governor = new ResourceGovernor(limits, new FakeTimeProvider(), CancellationToken.None);

        governor.Limits.MaxMemoryBytes.ShouldBe(16L * OneMegabyte);
        governor.Limits.Value(LimitKind.Memory).ShouldBe(16L * OneMegabyte);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("1.5")]
    [InlineData("1,024")]
    [InlineData("1_024")]
    [InlineData("0x10")]
    [InlineData("1MB")]
    [InlineData("١٢٣")]
    [InlineData("all")]
    public void A_flag_value_outside_the_grammar_is_a_usage_error(string value)
    {
        // FS-12 §5's "parseable" paragraph, applied to the flag: base-10 ASCII digits, invariant
        // culture, no sign, no separators, no radix prefix, strictly positive. Nothing here is
        // clamped or partially honoured, because a cap weaker than the operator asked for is
        // worse than a refusal.
        Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithMaxMemoryFlag(value));
    }

    [Fact]
    public void The_empty_flag_value_is_an_error_where_the_empty_variable_is_not()
    {
        // §5 lets an empty *variable* mean "unset" for a stated reason — clearing a variable is
        // how a host removes one, and on Windows unset and empty are indistinguishable. Neither
        // half is true of argv, so the carve-out does not travel: `--max-memory ""` is a host that
        // asked for a cap and said nothing about it.
        ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_MEMORY", ""))).MaxMemoryBytes.ShouldBeNull();

        Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithMaxMemoryFlag(""));
    }

    [Fact]
    public void A_usage_error_names_the_flag_and_the_unit_the_flag_counts_in()
    {
        // The variable counts bytes and the flag counts megabytes, so a message that named the
        // wrong unit would send an operator to multiply by 1,048,576 a second time.
        LimitOverrideException flag =
            Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithMaxMemoryFlag("lots"));

        flag.Message.ShouldContain(ResourceLimits.MaxMemoryFlag);
        flag.Message.ShouldContain("megabytes");

        LimitOverrideException variable = Should.Throw<LimitOverrideException>(() =>
            ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_MEMORY", "lots"))));

        variable.Message.ShouldContain("RENDLIO_MAX_MEMORY");
        variable.Message.ShouldContain("bytes");
    }

    [Fact]
    public void A_flag_larger_than_the_cap_can_represent_is_a_usage_error()
    {
        // Past this the megabyte-to-byte product overflows a long, so the value is not a bigger
        // cap — it is a cap that cannot be held. §5 puts "within the range of the row's type" on
        // the usage-error side, the same reading RENDLIO_TIMEOUT's ceiling gets.
        ResourceLimits.Defaults
            .WithMaxMemoryMegabytes(ResourceLimits.MaxMemoryMegabytes)
            .MaxMemoryBytes
            .ShouldBe(ResourceLimits.MaxMemoryMegabytes * ResourceLimits.BytesPerMegabyte);

        LimitOverrideException thrown = Should.Throw<LimitOverrideException>(() =>
            ResourceLimits.Defaults.WithMaxMemoryMegabytes(ResourceLimits.MaxMemoryMegabytes + 1));

        thrown.Message.ShouldContain(ResourceLimits.MaxMemoryFlag);
        thrown.Message.ShouldContain(
            ResourceLimits.MaxMemoryMegabytes.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_flag_at_the_representable_ceiling_resolves_to_a_positive_cap()
    {
        // The ceiling reached through the door an operator uses. The test above makes the claim
        // about WithMaxMemoryMegabytes — FS-14's route, a number — and the text route arrives at
        // the same guard only after parsing, so its own boundary is a separate fact. What is
        // being pinned is that the megabyte-to-byte product is *guarded* rather than merely
        // computed: one megabyte further is 2^63 bytes exactly, and unchecked arithmetic would
        // wrap it to long.MinValue. A negative cap is not a loose cap — ResourceGovernor.
        // CheckMemory finds every sample above it, so every run in the product would be refused
        // with W8110 and the report would blame the workbook.
        long? resolved = ResourceLimits.Defaults
            .WithMaxMemoryFlag(ResourceLimits.MaxMemoryMegabytes.ToString(CultureInfo.InvariantCulture))
            .MaxMemoryBytes;

        resolved.ShouldBe(ResourceLimits.MaxMemoryMegabytes * ResourceLimits.BytesPerMegabyte);
        resolved!.Value.ShouldBeGreaterThan(0L);
    }

    [Fact]
    public void A_flag_past_the_ceiling_is_refused_for_being_too_large_and_not_for_being_unreadable()
    {
        // Both usage errors are exit 3, so only the message tells them apart — and it is the
        // message an operator acts on. "8796093022208 is not a positive whole number" is a
        // correction they cannot make, because it is one; the ceiling is the number they need.
        LimitOverrideException thrown = Should.Throw<LimitOverrideException>(() =>
            ResourceLimits.Defaults.WithMaxMemoryFlag(
                (ResourceLimits.MaxMemoryMegabytes + 1).ToString(CultureInfo.InvariantCulture)));

        thrown.Message.ShouldContain(ResourceLimits.MaxMemoryFlag);
        thrown.Message.ShouldContain(
            ResourceLimits.MaxMemoryMegabytes.ToString(CultureInfo.InvariantCulture));
        thrown.Message.ShouldContain("largest value this limit accepts");
    }

    [Theory]
    [InlineData("9223372036854775808")]
    [InlineData("99999999999999999999999999999999")]
    public void A_flag_too_large_for_the_parser_is_still_only_a_usage_error(string value)
    {
        // The one input class the grammar theory above cannot express: every character is an
        // ASCII digit and the value is strictly positive, so nothing about its *shape* is wrong
        // — the parse is what fails. FS-12 §5 gives that one verdict, exit 3, which is only true
        // while the refusal stays a LimitOverrideException: an OverflowException or a
        // FormatException escaping the resolution layer is an unhandled crash on a mistyped flag.
        Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithMaxMemoryFlag(value));
    }

    [Fact]
    public void The_flag_raises_a_cap_a_sandboxed_host_set_and_leaves_the_sandbox_timeout_alone()
    {
        // FS-12 §16 item 5 has the playground *set* this cap through the environment rather than
        // deny the option, and §5's precedence sentence is not qualified for sandbox mode — so a
        // sandboxed host's cap is a default and not a ceiling. The_flag_is_spelled_the_way_the_
        // registry_and_the_deny_list_would_ask_for_it asserts the deny-list permits the option;
        // this asserts the resolution then carries it, which is the half a host actually feels.
        var sandboxed = ResourceLimits.FromEnvironment(Env(
            (ResourceLimitRegistry.SandboxVariable, "1"),
            ("RENDLIO_MAX_MEMORY", "67108864")));

        sandboxed.MaxMemoryBytes.ShouldBe(64L * OneMegabyte);

        ResourceLimits raised = sandboxed.WithMaxMemoryFlag("512");

        raised.MaxMemoryBytes.ShouldBe(512L * OneMegabyte);

        // And the flag layer is applied over the *sandbox's* registry rather than over the
        // ordinary defaults: a resolution that rebuilt the record would hand a sandboxed run
        // §5's 300-second timeout back, which is the one default §16 tightens.
        raised.Timeout.ShouldBe(ResourceLimits.SandboxDefaults.Timeout);
        raised.Timeout.ShouldNotBe(ResourceLimits.Defaults.Timeout);
    }

    [Fact]
    public void A_parsed_value_that_is_not_positive_is_the_same_usage_error_as_the_text()
    {
        // FS-14's MaxMemoryMegabytes arrives as a number rather than as argv, and 0 there must not mean
        // "no cap": §5 says an override is strictly greater than zero, so both routes refuse it.
        Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithMaxMemoryMegabytes(0));
        Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithMaxMemoryMegabytes(-1));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_flag_resolves_the_same_under_any_current_culture(string culture)
    {
        // The same claim LimitsSurfaceTests makes for the environment route. de-DE would read
        // "1.024" as a thousand and twenty-four, and ar-SA can select Arabic-Indic digits: a flag
        // read through the ambient culture would resolve to a different cap on those machines.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            ResourceLimits.Defaults.WithMaxMemoryFlag("1024").MaxMemoryBytes.ShouldBe(1024L * OneMegabyte);
            Should.Throw<LimitOverrideException>(() => ResourceLimits.Defaults.WithMaxMemoryFlag("1.024"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void The_flag_is_spelled_the_way_the_registry_and_the_deny_list_would_ask_for_it()
    {
        // One spelling for the flag, so the parser, a usage error and FS-12 §16's option check
        // cannot disagree about which option is being talked about — and the same spelling the
        // module that owns the flag uses, so a rename in FS-10 §2 cannot leave this constant
        // guarding an option nobody can pass. SandboxPolicyContractTests makes the same check
        // from the deny-list's side.
        ResourceLimits.MaxMemoryFlag.ShouldBe("--max-memory");
        File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "FS", "FS-10-cli.md"))
            .ShouldContain("`" + ResourceLimits.MaxMemoryFlag + "`");
        ResourceLimitRegistry.For(LimitKind.Memory).EnvironmentVariable.ShouldBe("RENDLIO_MAX_MEMORY");
        ResourceLimitRegistry.For(LimitKind.Memory).WarningCode.ShouldBe(SecurityWarnings.MemoryCapExceeded);

        // Not on the sandbox deny-list, and deliberately: FS-12 §16 item 5 has the playground
        // *set* this cap rather than refuse it (§5's Default column says so too). SandboxPolicy's
        // own remarks make adding an option a decision about the §16 table, and this is the diff
        // that gives --max-memory a resolution route, so the decision is stated rather than left
        // to the absence of a row. Its consequence, which §5's precedence sentence requires and
        // §16 does not qualify: a sandboxed host that set RENDLIO_MAX_MEMORY can have the flag
        // *raise* that cap, because the flag outranks the variable for this row as for every
        // other. If §16 ever wants the sandbox's cap to be a ceiling rather than a default, that
        // is a value-scoped deny-list row and an FS-12 §16 amendment, not a change here.
        SandboxPolicy.On.Validate(ResourceLimits.MaxMemoryFlag, "64").ShouldBeNull();
    }
}
