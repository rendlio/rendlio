using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The parts of the FS-12 §5 registry's public surface that are not the defaults table:
/// <see cref="ResourceLimits.Value(LimitKind)"/>, the registry's immutability, and the
/// behaviour of both under a culture that formats numbers differently from the invariant one.
/// </summary>
public sealed class LimitsSurfaceTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] pairs)
    {
        Dictionary<string, string> map =
            pairs.ToDictionary(static p => p.Name, static p => p.Value, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out string? value) ? value : null;
    }

    [Fact]
    public void Every_row_reads_back_through_Value_as_the_property_it_names()
    {
        // Value() is the generic reader a report or a CLI --show-limits walks the table with, so
        // a row wired to the wrong property would print one limit and enforce another.
        ResourceLimits limits = ResourceLimits.Defaults with { MaxMemoryBytes = 4096 };

        limits.Value(LimitKind.FileSize).ShouldBe(limits.MaxFileSizeBytes);
        limits.Value(LimitKind.ZipEntries).ShouldBe(limits.MaxZipEntries);
        limits.Value(LimitKind.UncompressedTotal).ShouldBe(limits.MaxUncompressedTotal);
        limits.Value(LimitKind.EntryUncompressed).ShouldBe(limits.MaxEntryUncompressed);
        limits.Value(LimitKind.CompressionRatio).ShouldBe(limits.MaxCompressionRatio);
        limits.Value(LimitKind.XmlDepth).ShouldBe(limits.MaxXmlDepth);
        limits.Value(LimitKind.SharedStrings).ShouldBe(limits.MaxSharedStrings);
        limits.Value(LimitKind.StringLength).ShouldBe(limits.MaxStringLength);
        limits.Value(LimitKind.Styles).ShouldBe(limits.MaxStyles);
        limits.Value(LimitKind.MergedRanges).ShouldBe(limits.MaxMergedRanges);
        limits.Value(LimitKind.ImagesPerSheet).ShouldBe(limits.MaxImagesPerSheet);
        limits.Value(LimitKind.ImagePixels).ShouldBe(limits.MaxImagePixels);
        limits.Value(LimitKind.Sheets).ShouldBe(limits.MaxSheets);
        limits.Value(LimitKind.UsedRangeCells).ShouldBe(limits.MaxUsedRangeCells);
        limits.Value(LimitKind.Pages).ShouldBe(limits.MaxPages);
        limits.Value(LimitKind.GridEntries).ShouldBe(limits.MaxGridEntries);
        limits.Value(LimitKind.EditedPixels).ShouldBe(limits.MaxEditedPixels);
        limits.Value(LimitKind.PageContent).ShouldBe(limits.MaxPageContentBytes);
        limits.Value(LimitKind.Timeout).ShouldBe(300L);
        limits.Value(LimitKind.Memory).ShouldBe(4096L);
        limits.Value(LimitKind.CfRulesPerSheet).ShouldBe(limits.MaxCfRulesPerSheet);
        limits.Value(LimitKind.CfStatsDomainCells).ShouldBe(limits.MaxCfStatsDomainCells);
        limits.Value(LimitKind.CfEvaluations).ShouldBe(limits.MaxCfEvaluations);
    }

    [Fact]
    public void An_unset_memory_cap_reads_back_as_zero_rather_than_throwing()
    {
        ResourceLimits.Defaults.MaxMemoryBytes.ShouldBeNull();
        ResourceLimits.Defaults.Value(LimitKind.Memory).ShouldBe(0L);
    }

    [Fact]
    public void Value_and_For_refuse_a_kind_that_is_not_in_the_enum()
    {
        // Both switches document ArgumentOutOfRangeException for an undeclared value, and a cast
        // integer is how one arrives in practice.
        const LimitKind undeclared = (LimitKind)9999;

        Should.Throw<ArgumentOutOfRangeException>(() => ResourceLimits.Defaults.Value(undeclared));
        Should.Throw<ArgumentOutOfRangeException>(() => ResourceLimitRegistry.For(undeclared));
    }

    [Fact]
    public void The_registry_cannot_be_rewritten_through_the_list_it_hands_out()
    {
        // Review round 1: a process-wide static security table exposed as IReadOnlyList over a
        // plain array can be cast back to the array and rewritten, retargeting a limit's
        // environment variable or its warning code for every run in the process.
        IReadOnlyList<LimitDefinition> rows = ResourceLimitRegistry.All;

        (rows is LimitDefinition[]).ShouldBeFalse();
        rows.ShouldBeOfType<ImmutableArray<LimitDefinition>>();

        // Two reads see the same rows, so nothing a caller did to the first one carried.
        ResourceLimitRegistry.All.ShouldBe(rows);
    }

    [Fact]
    public void Every_row_the_registry_names_resolves_to_a_limit_that_is_actually_positive()
    {
        // A row whose default is zero or negative would be a cap that refuses everything or
        // nothing; neither is a value the FS-12 §5 table contains.
        foreach (LimitDefinition row in ResourceLimitRegistry.All)
        {
            if (row.Kind == LimitKind.Memory)
            {
                continue;
            }

            ResourceLimits.Defaults.Value(row.Kind).ShouldBeGreaterThan(0L, row.EnvironmentVariable);
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Overrides_resolve_the_same_under_any_current_culture(string culture)
    {
        // de-DE swaps the group and decimal separators, tr-TR has the dotless-i casing rule, and
        // ar-SA can select Arabic-Indic digits. An override read through the ambient culture
        // would resolve to a different limit — or to a usage error — on those machines.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            var limits = ResourceLimits.FromEnvironment(Env(
                ("RENDLIO_MAX_FILE_SIZE", "1048576"),
                ("RENDLIO_MAX_ZIP_ENTRIES", "1234"),
                ("RENDLIO_TIMEOUT", "90")));

            limits.MaxFileSizeBytes.ShouldBe(1_048_576L);
            limits.MaxZipEntries.ShouldBe(1234);
            limits.Timeout.ShouldBe(TimeSpan.FromSeconds(90));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void A_value_a_foreign_culture_would_accept_is_still_a_usage_error(string culture)
    {
        // "1.048.576" is a well-formed integer in de-DE and "١٢٣" is one in ar-SA. FS-12 §5 puts
        // both on the usage-error side: ASCII digits only, invariant culture, no separators.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            Should.Throw<LimitOverrideException>(() =>
                ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_FILE_SIZE", "1.048.576"))));
            Should.Throw<LimitOverrideException>(() =>
                ResourceLimits.FromEnvironment(Env(("RENDLIO_MAX_ZIP_ENTRIES", "١٢٣"))));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_guard_message_reads_the_same_under_any_culture()
    {
        // FS-09 §6: a warning that reads differently on a German machine is not a
        // machine-readable report. The numbers in W8001 must carry no group separators.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var fault = new GuardFault(
                SecurityWarnings.FileTooLarge,
                WarningSeverity.Error,
                TerminalCondition.ResourceLimit,
                [1_048_576L, 524_288_000L]);

            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string invariant = fault.Format(SecurityWarnings.Messages);

            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            fault.Format(SecurityWarnings.Messages).ShouldBe(invariant);
            invariant.ShouldContain("1048576");
            invariant.ShouldNotContain("1.048.576");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_limit_override_error_names_the_variable_and_its_unit_regardless_of_culture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            LimitOverrideException exception = Should.Throw<LimitOverrideException>(() =>
                ResourceLimits.FromEnvironment(Env(("RENDLIO_TIMEOUT", "9999999999"))));

            exception.Message.ShouldContain("RENDLIO_TIMEOUT");
            exception.Message.ShouldContain(
                ResourceLimits.MaxTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
