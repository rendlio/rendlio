using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The wiring between FS-04 §8's three caps and the FS-12 §5 registry that carries them, asserted
/// from the one assembly that can see both tables.
/// </summary>
/// <remarks>
/// FS-00 §4 puts OOXML at stage 1 and LAYOUT at stage 5, so <c>ResourceLimitRegistry</c> cannot
/// name <see cref="CfWarnings.LimitExceeded"/> and spells W2512 as a literal instead. That literal
/// is the whole risk this class covers: a registry row wired to a code no message table knows would
/// register three limits whose breach could not be reported, and neither module's own suite could
/// see it — <c>Rendlio.Ooxml.Tests</c> has no FS-04 table to check against, and
/// <c>Rendlio.Layout.Tests</c> would not look at the registry unless something made it.
/// </remarks>
public sealed class CfCapRegistryTests
{
    /// <summary>FS-04 §8's three rows, and the cap each of them carries.</summary>
    public static TheoryData<LimitKind, string, long> Rows => new()
    {
        { LimitKind.CfRulesPerSheet, "RENDLIO_MAX_CF_RULES", 65_536L },
        { LimitKind.CfStatsDomainCells, "RENDLIO_MAX_CF_STATS_CELLS", 4_000_000L },
        { LimitKind.CfEvaluations, "RENDLIO_MAX_CF_EVALUATIONS", 10_000_000L },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Each_cap_is_a_registry_row_with_FS_04s_default_and_FS_04s_code(
        LimitKind kind,
        string variable,
        long cap)
    {
        // The defaults are FS-04 §8's, quoted: "max 65,536 cfRules per sheet; max 4,000,000 cells
        // in one rule's statistics domain; max 10,000,000 (rule × cell) evaluations per sheet".
        LimitDefinition row = ResourceLimitRegistry.For(kind);

        row.EnvironmentVariable.ShouldBe(variable);
        row.WarningCode.ShouldBe(CfWarnings.LimitExceeded);
        ResourceLimits.Defaults.Value(kind).ShouldBe(cap);
    }

    [Fact]
    public void The_code_the_registry_spells_out_is_the_row_FS_04s_table_publishes()
    {
        // The literal in ResourceLimitRegistry against the declaration that owns it. Without this
        // the two are one rename apart from disagreeing in silence.
        CfWarnings.LimitExceeded.ShouldBe("W2512");
        CfWarnings.Messages.Contains(CfWarnings.LimitExceeded).ShouldBeTrue();
        CfWarnings.SeverityOf(CfWarnings.LimitExceeded).ShouldBe(WarningSeverity.Error);

        foreach (LimitKind kind in new[]
        {
            LimitKind.CfRulesPerSheet,
            LimitKind.CfStatsDomainCells,
            LimitKind.CfEvaluations,
        })
        {
            CfWarnings.Messages.Contains(ResourceLimitRegistry.For(kind).WarningCode)
                .ShouldBeTrue(kind.ToString());
        }
    }

    [Fact]
    public void No_other_registry_row_carries_an_FS_04_code()
    {
        // The partition FS-12 §5 draws — its own W8xxx rows, and the rows another module enforces.
        // A fourth row appearing under W2512 would be a limit FS-04 §8 does not state and nothing
        // in this module meters.
        ResourceLimitRegistry.All
            .Where(row => string.Equals(row.WarningCode, CfWarnings.LimitExceeded, StringComparison.Ordinal))
            .Select(static row => row.Kind)
            .ShouldBe(
            [
                LimitKind.CfRulesPerSheet,
                LimitKind.CfStatsDomainCells,
                LimitKind.CfEvaluations,
            ]);
    }

    [Fact]
    public void The_caps_reach_the_meter_through_the_registrys_own_resolution_and_no_other_route()
    {
        // FS-12 §5's precedence has one implementation, and §8's rows go through it like every
        // other row: set the variable, and the value the meter reads moves. Asserted through
        // FromEnvironment's injected lookup rather than through the process environment — FS-00
        // §3 R4 keeps the ambient read at the composition root, which is also what makes this a
        // pure function to test.
        var lookup = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["RENDLIO_MAX_CF_RULES"] = "7",
            ["RENDLIO_MAX_CF_STATS_CELLS"] = "8",
            ["RENDLIO_MAX_CF_EVALUATIONS"] = "9",
        };

        var limits = ResourceLimits.FromEnvironment(
            name => lookup.TryGetValue(name, out string? value) ? value : null);

        limits.MaxCfRulesPerSheet.ShouldBe(7);
        limits.MaxCfStatsDomainCells.ShouldBe(8L);
        limits.MaxCfEvaluations.ShouldBe(9L);

        // And the meter reads the record it is handed, not the defaults: five rules against a cap
        // of two leaves three of them skipped, which no default of §8's could produce.
        CfRunResult run = CfRun.Of(
            File.ReadAllBytes(LayoutRepoPaths.FixtureInput(CfFixtureNames.PriorityStop)),
            ResourceLimits.Defaults with { MaxCfRulesPerSheet = 2 });

        run.Evaluator.Caps.SkipFrom.ShouldBe(2);
    }

    [Fact]
    public void An_unparseable_override_of_an_FS_04_row_is_a_usage_error_like_every_other_row()
    {
        // FS-12 §5: "an unparseable override value is a usage error, exit 3", and it is not
        // per-row — the three §8 rows resolve through the same parser as the sixteen above them,
        // so this is the assertion that they were not given one of their own.
        foreach (string variable in new[]
        {
            "RENDLIO_MAX_CF_RULES",
            "RENDLIO_MAX_CF_STATS_CELLS",
            "RENDLIO_MAX_CF_EVALUATIONS",
        })
        {
            Should.Throw<LimitOverrideException>(() => ResourceLimits.FromEnvironment(
                    name => string.Equals(name, variable, StringComparison.Ordinal) ? "0" : null))
                .Message.ShouldContain(variable);
        }
    }
}
