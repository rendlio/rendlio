using System.Globalization;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The FS-12 §5 registry. Every default here is quoted from the table, because the table is
/// the contract a user reads before deciding whether Rendlio can open their workbook.
/// </summary>
public sealed class ResourceLimitsTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] pairs)
    {
        Dictionary<string, string> map =
            pairs.ToDictionary(static p => p.Name, static p => p.Value, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out string? value) ? value : null;
    }

    [Fact]
    public void Defaults_are_the_FS12_table()
    {
        ResourceLimits limits = ResourceLimits.Defaults;

        limits.MaxFileSizeBytes.ShouldBe(524_288_000L);
        limits.MaxZipEntries.ShouldBe(10_000);
        limits.MaxUncompressedTotal.ShouldBe(2_147_483_648L);
        limits.MaxEntryUncompressed.ShouldBe(536_870_912L);
        limits.MaxCompressionRatio.ShouldBe(1_000);
        limits.MaxXmlDepth.ShouldBe(128);
        limits.MaxSharedStrings.ShouldBe(2_000_000);
        limits.MaxStringLength.ShouldBe(32_767);
        limits.MaxStyles.ShouldBe(65_490);
        limits.MaxMergedRanges.ShouldBe(100_000);
        limits.MaxImagesPerSheet.ShouldBe(1_000);
        limits.MaxImagePixels.ShouldBe(100_000_000L);
        limits.MaxSheets.ShouldBe(1_000);
        limits.MaxUsedRangeCells.ShouldBe(50_000_000L);
        limits.MaxPages.ShouldBe(10_000);
        limits.MaxGridEntries.ShouldBe(10_000_000L);
        limits.MaxEditedPixels.ShouldBe(500_000_000L);
        limits.MaxPageContentBytes.ShouldBe(1_073_741_824L);
        limits.Timeout.ShouldBe(TimeSpan.FromSeconds(300));
        limits.MaxMemoryBytes.ShouldBeNull();

        // The three rows FS-12 §5 registers for FS-04 §8, quoted from §8's own sentence: "max
        // 65,536 cfRules per sheet; max 4,000,000 cells in one rule's statistics domain; max
        // 10,000,000 (rule × cell) evaluations per sheet".
        limits.MaxCfRulesPerSheet.ShouldBe(65_536);
        limits.MaxCfStatsDomainCells.ShouldBe(4_000_000L);
        limits.MaxCfEvaluations.ShouldBe(10_000_000L);
    }

    [Fact]
    public void Every_registry_row_is_overridable_by_a_distinct_variable_and_a_known_code()
    {
        ResourceLimitRegistry.All.Count.ShouldBe(Enum.GetValues<LimitKind>().Length);
        ResourceLimitRegistry.All.Select(static row => row.Kind).ShouldBeUnique();
        ResourceLimitRegistry.All.Select(static row => row.EnvironmentVariable).ShouldBeUnique();

        foreach (LimitDefinition row in ResourceLimitRegistry.All)
        {
            row.EnvironmentVariable.ShouldStartWith("RENDLIO_");
            row.WarningCode.ShouldNotBeNullOrEmpty();
        }

        // The codes, split the way FS-12 §5 splits the table itself: its own rows carry a W8xxx
        // this assembly publishes, and a row it registers for another module carries that module's
        // code, which cannot be checked from here — `Fs01ExitMappingTests` reads the split out of
        // the tables and `Rendlio.Layout.Tests.CfCapRegistryTests` holds FS-04's half of it.
        foreach (LimitDefinition row in ResourceLimitRegistry.All
            .Where(static row => row.WarningCode.StartsWith("W8", StringComparison.Ordinal)))
        {
            SecurityWarnings.Messages.Contains(row.WarningCode).ShouldBeTrue(row.WarningCode);
        }
    }

    [Fact]
    public void Every_registry_row_actually_moves_when_its_variable_is_set()
    {
        // Not a tautology: the point is that no row is wired to the wrong field, or to none.
        foreach (LimitDefinition row in ResourceLimitRegistry.All)
        {
            long baseline = ResourceLimits.Defaults.Value(row.Kind);
            long overridden = row.Kind == LimitKind.Memory ? 4096 : baseline + 1;

            var limits = ResourceLimits.FromEnvironment(
                Env((row.EnvironmentVariable, overridden.ToString(CultureInfo.InvariantCulture))));

            limits.Value(row.Kind).ShouldBe(overridden, row.EnvironmentVariable);
        }
    }

    [Fact]
    public void An_unset_variable_leaves_the_default_in_place()
    {
        ResourceLimits.FromEnvironment(Env()).ShouldBe(ResourceLimits.Defaults);
    }

    [Fact]
    public void An_empty_variable_is_read_as_unset()
    {
        // Setting a variable to "" is how Windows deletes it; treating that as a parse failure
        // would refuse to run for a host that cleared an override.
        ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_XML_DEPTH", string.Empty)))
            .MaxXmlDepth.ShouldBe(ResourceLimits.Defaults.MaxXmlDepth);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("12.5")]
    [InlineData(" 64 ")]
    [InlineData("+64")]
    [InlineData("0x40")]
    [InlineData("9223372036854775808")]
    public void An_unparseable_override_is_a_usage_error(string value)
    {
        // FS-12 §5: "An unparseable override value is a usage error, exit 3." Not a W-code and
        // not a clamp — the run never starts.
        Should.Throw<LimitOverrideException>(
            () => ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_XML_DEPTH", value))))
            .Message.ShouldContain("RENDLIO_MAX_XML_DEPTH");
    }

    [Fact]
    public void An_override_too_large_for_an_int_row_is_a_usage_error()
    {
        Should.Throw<LimitOverrideException>(
            () => ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_ZIP_ENTRIES", "4294967296"))))
            .Message.ShouldContain("4294967296");
    }

    [Theory]
    // TimeSpan.FromSeconds overflows outright.
    [InlineData("1000000000000")]
    // Parses and fits a TimeSpan, but the watchdog's CancellationTokenSource delay caps at
    // uint.MaxValue - 1 ms, so this used to throw from the ResourceGovernor constructor instead.
    [InlineData("4294968")]
    public void A_timeout_out_of_range_is_a_usage_error_not_a_framework_exception(string value)
    {
        // Review round 1, Medium: FS-12 §5 puts "within the range of the row's type" on the
        // usage-error side, and every Int32 row already honoured it — only RENDLIO_TIMEOUT did
        // not, so an out-of-range override left the engine as an ArgumentOutOfRangeException
        // (an internal error) rather than exit 3.
        Should.Throw<LimitOverrideException>(
            () => ResourceLimits.FromEnvironment(Env(("RENDLIO_TIMEOUT", value))))
            .Message.ShouldContain("RENDLIO_TIMEOUT");
    }

    [Fact]
    public void A_timeout_at_the_ceiling_is_accepted_and_the_governor_can_be_built_from_it()
    {
        // The boundary from the legal side: the largest accepted value must actually work,
        // otherwise the ceiling would just be a different place to fail.
        var limits = ResourceLimits.FromEnvironment(
            Env(("RENDLIO_TIMEOUT", ResourceLimits.MaxTimeoutSeconds.ToString(CultureInfo.InvariantCulture))));

        limits.Timeout.ShouldBe(TimeSpan.FromSeconds(ResourceLimits.MaxTimeoutSeconds));
        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        governor.Checkpoint(PipelineStage.Parse);
    }

    [Fact]
    public void Sandbox_mode_tightens_the_timeout_and_nothing_else()
    {
        var sandbox = ResourceLimits.FromEnvironment(Env((ResourceLimitRegistry.SandboxVariable, "1")));

        sandbox.Timeout.ShouldBe(TimeSpan.FromSeconds(60));
        sandbox.ShouldBe(ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(60) });
    }

    [Fact]
    public void An_explicit_timeout_override_beats_the_sandbox_default()
    {
        var limits = ResourceLimits.FromEnvironment(
            Env((ResourceLimitRegistry.SandboxVariable, "1"), ("RENDLIO_TIMEOUT", "5")));

        limits.Timeout.ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Sandbox_is_only_the_exact_value_one()
    {
        ResourceLimits.FromEnvironment(Env((ResourceLimitRegistry.SandboxVariable, "true")))
            .Timeout.ShouldBe(ResourceLimits.Defaults.Timeout);
    }

    [Fact]
    public void The_memory_cap_is_unset_by_default_and_settable_in_bytes()
    {
        ResourceLimits.Defaults.MaxMemoryBytes.ShouldBeNull();
        ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_MEMORY", "268435456")))
            .MaxMemoryBytes.ShouldBe(268_435_456L);
    }

    [Fact]
    public void Reading_the_process_environment_yields_the_same_shape()
    {
        // The engine reads ambient state in exactly one place; this proves that place agrees
        // with the injectable one rather than drifting from it.
        ResourceLimits.FromProcessEnvironment()
            .ShouldBe(ResourceLimits.FromEnvironment(static name => Environment.GetEnvironmentVariable(name)));
    }
}
