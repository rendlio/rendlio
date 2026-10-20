using System.Reflection;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// What this suite <em>declines</em> to check when there is no emulator, and the machinery that
/// stops that being silent.
/// </summary>
/// <remarks>
/// A skipped contract reads as a kept one — the hazard the conformance suite's
/// <c>RealLegRosterTests</c> names, arriving here for the same reason. The storage rows have to be
/// able to skip: they run in three places, and one of them (<c>tools/linux-gate</c>'s SDK image)
/// has no emulator and no Docker daemon to start one with. So the skip is paired with a switch CI
/// sets, and with the rows below that hold both ends of it.
/// </remarks>
public sealed class StorageCoverageTests
{
    /// <summary>The workflow that runs this lane, relative to the repository root.</summary>
    private const string AppsCiRelativePath = ".github/workflows/apps-ci.yml";

    [Fact]
    public void The_storage_rows_ran_wherever_CI_asked_for_them()
    {
        if (Azurite.Required)
        {
            Azurite.SkipReason.ShouldBeNull(
                $"{Azurite.RequireStorageKey} is set, so this run is one where the storage rows are"
                + " a requirement — and no emulator answered, which would have let the whole suite"
                + " go green over the TTL semantics never being exercised");
            return;
        }

        // Unset: a developer's run or the Linux gate's, where skipping is the intended outcome.
        // What is still asserted is that the switch is spelled the way the workflow sets it — the
        // row below is what makes that a fact about CI rather than about this constant.
        Azurite.RequireStorageKey.ShouldBe("CLEANUP_REQUIRE_STORAGE");
    }

    [Fact]
    public void The_workflow_that_runs_this_lane_supplies_an_emulator_and_demands_the_rows()
    {
        // Without both halves the pairing above is decoration: an apps-ci without Azurite would
        // skip every storage row, and one without the switch would do it quietly.
        string workflow = JobFiles.ReadRepoText(AppsCiRelativePath);

        workflow.ShouldContain("azure-storage/azurite", Case.Sensitive);
        workflow.ShouldContain(Azurite.RequireStorageKey, Case.Sensitive);
    }

    [Fact]
    public void The_only_row_that_may_skip_is_the_one_with_no_emulator()
    {
        // Without this, a red row could be quieted by adding Skip = "flaky" to its attribute, and
        // the suite would keep reporting green over a contract it had stopped asserting.
        string[] adhoc =
        [
            .. typeof(StorageCoverageTests).Assembly
                .GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .SelectMany(
                    method => method.GetCustomAttributes<FactAttribute>(inherit: true),
                    (method, attribute) => (Method: method, Attribute: attribute))
                .Where(row => row.Attribute.Skip is not null && row.Attribute is not AzuriteFactAttribute)
                .Select(row => $"{row.Method.DeclaringType?.Name}.{row.Method.Name}")
                .Order(StringComparer.Ordinal),
        ];

        adhoc.ShouldBeEmpty(
            "a row in this suite skips for a reason other than an absent emulator; every skip has to"
            + $" go through {nameof(AzuriteFactAttribute)}, which {Azurite.RequireStorageKey} makes"
            + " impossible in CI");
    }

    [Fact]
    public void Every_storage_row_carries_the_attribute_that_makes_an_absent_emulator_visible()
    {
        // The other direction: a storage row written with a plain [Fact] would not skip on a
        // machine without an emulator — it would fail, and the honest failure of a developer's
        // `dotnet test` would be indistinguishable from a real regression.
        string[] plain =
        [
            .. new[]
            {
                typeof(BlobTtlCleanerTests),
                typeof(CleanupJobTests),
                typeof(CleanupMetricsTests),
                typeof(EntryPointTests),
            }
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Where(method => method.GetCustomAttribute<FactAttribute>(inherit: true) is not null)
                .Where(method => method.GetCustomAttribute<AzuriteFactAttribute>(inherit: true) is null)
                .Select(method => $"{method.DeclaringType?.Name}.{method.Name}")
                .Order(StringComparer.Ordinal),
        ];

        // The rows that legitimately need no emulator, named rather than inferred, so adding one is
        // an edit a reviewer reads.
        plain.ShouldBe(
        [
            $"{nameof(BlobTtlCleanerTests)}.{nameof(BlobTtlCleanerTests.A_negative_ttl_is_refused)}",
            $"{nameof(BlobTtlCleanerTests)}.{nameof(BlobTtlCleanerTests.The_threshold_is_floored_to_a_whole_second)}",
            $"{nameof(CleanupJobTests)}.{nameof(CleanupJobTests.A_cancelled_run_exits_zero_and_says_it_was_cancelled)}",
            $"{nameof(CleanupJobTests)}.{nameof(CleanupJobTests.A_malformed_storage_connection_stops_the_job_before_it_reaches_storage)}",
            $"{nameof(CleanupJobTests)}.{nameof(CleanupJobTests.A_malformed_ttl_stops_the_job_before_it_reaches_storage)}",
            $"{nameof(CleanupJobTests)}.{nameof(CleanupJobTests.A_storage_endpoint_that_does_not_answer_exits_with_the_storage_code)}",
            $"{nameof(CleanupJobTests)}.{nameof(CleanupJobTests.An_identity_that_cannot_get_a_token_exits_with_the_storage_code)}",
            $"{nameof(CleanupJobTests)}.{nameof(CleanupJobTests.Every_argument_is_required)}",
            $"{nameof(CleanupJobTests)}.{nameof(CleanupJobTests.No_configured_storage_stops_the_job)}",
            $"{nameof(CleanupMetricsTests)}.{nameof(CleanupMetricsTests.A_run_that_deletes_nothing_records_nothing)}",
            $"{nameof(CleanupMetricsTests)}.{nameof(CleanupMetricsTests.Disposing_twice_is_safe_and_a_disposed_meter_records_nothing)}",
            $"{nameof(CleanupMetricsTests)}.{nameof(CleanupMetricsTests.The_counter_is_the_name_FS16_section_9_gives_it)}",
            $"{nameof(EntryPointTests)}.{nameof(EntryPointTests.An_unconfigured_process_exits_with_the_configuration_code)}",
        ]);
    }
}
