using System.Globalization;

namespace SecStatus.Tests;

/// <summary>
/// The one guarantee this tool makes about itself: a given repo state and a given instant always
/// produce the same bytes. That is why <c>--now</c> is required rather than defaulted, why the
/// Friday scoreboard is allowed to <em>copy</em> the artifact instead of recomputing it, and why
/// a past artifact can be re-derived from a commit hash.
/// </summary>
/// <remarks>
/// <para>The guarantee names two inputs — the tree and the instant — so anything else the output
/// moves with is a hidden third one. Two of them are reachable from a machine that is merely
/// configured differently: <see cref="TimeZoneInfo.Local"/> and
/// <see cref="CultureInfo.CurrentCulture"/>. Neither is visible in a diff, neither is visible in
/// the artifact, and the failure they produce is the worst kind this tool can have — the same
/// commit answering differently on CI and on the machine of whoever is checking CI.</para>
/// <para>These are not hypothetical for the timestamps: every FS-12 §14.5 clock
/// (<c>discoveredUtc</c>, <c>filedUtc</c>, <c>assessedUtc</c>, <c>fixedUtc</c>) is hand-typed by
/// whoever files a crash, under a 24-hour deadline, into a field whose name ends in
/// <c>Utc</c>.</para>
/// </remarks>
public class DeterminismTests
{
    private const string Now = "2026-08-21T12:00:00Z";

    /// <summary>An open crash discovered at 2026-08-20T00:00:00Z, so the document carries an age.</summary>
    private const string OpenCrash = """
        [{ "id": "zip-eocd-overflow", "target": "OoxmlPackage", "state": "open",
           "discoveredUtc": "2026-08-20T00:00:00Z",
           "filedUtc": "2026-08-20T04:00:00Z", "assessedUtc": "2026-08-20T20:00:00Z",
           "summary": "central directory offset past EOF" }]
        """;

    [Theory]
    [InlineData("2026-08-21T00:00:00")]
    [InlineData("2026-08-21T00:00")]
    [InlineData("2026-08-21")]
    public void A_now_with_no_offset_is_a_usage_error_rather_than_the_hosts_local_midnight(string now)
    {
        // The README and the usage line both call this argument an ISO-8601 *instant*, and
        // SEC012's whole job is to reject a timestamp that is not one. A date-time with no `Z`
        // and no offset is not an instant: it is a wall-clock reading that needs a time zone to
        // become one, and the only time zone available here is the host's. Accepting it makes
        // TimeZoneInfo.Local an input to a tool that documents exactly two.
        using var repo = TestRepo.Create();

        ToolRun run = repo.Run("--now", now);

        run.ExitCode.ShouldBe(3, run.Stdout + run.Stderr);
        run.Stderr.ShouldContain("is not an ISO-8601 instant");
    }

    [Fact]
    public void A_ledger_timestamp_with_no_offset_is_a_finding_rather_than_the_hosts_local_time()
    {
        // This row is clean read as instants: filed one hour after it was discovered. Read
        // against the host clock it is not, and the damage runs both ways from UTC:
        //
        //   * West of UTC is the loud failure. On UTC+2, `filedUtc` resolves to 08:00Z — BEFORE
        //     `discoveredUtc` — so SEC013 fires and `security-status` exits 1 on a ledger that is
        //     fine. Same commit, green on CI's UTC runner, red on a European developer's machine.
        //   * East of UTC is the quiet one. An offset-less `discoveredUtc` on UTC+9 lands nine
        //     hours earlier than written, aging every FS-12 §14.5 clock built on it by nine hours
        //     and moving crashes in and out of `filingOverdue` / `assessmentOverdue`.
        //
        // Either way the answer belongs to the machine rather than to the repository. SEC012 is
        // where it should land: the timestamp is not an instant.
        using var repo = TestRepo.Create();
        repo.WriteLedger("""
            [{ "id": "zip-eocd-overflow", "target": "OoxmlPackage", "state": "open",
               "discoveredUtc": "2026-08-21T09:00:00Z",
               "filedUtc": "2026-08-21T10:00:00",
               "summary": "central directory offset past EOF" }]
            """);

        ToolRun run = repo.Run("--now", "2026-08-22T00:00:00Z");

        run.Codes.ShouldContain(
            "SEC012",
            "an offset-less filedUtc must be refused as not-an-instant. Today it is resolved "
                + "against TimeZoneInfo.Local, which reports SEC013 on a UTC+n host and nothing "
                + "at all on a UTC one — from the same committed bytes. Stderr was: " + run.Stderr);
        run.ExitCode.ShouldBe(1, run.Stderr);
    }

    [Fact]
    public void An_instant_and_the_same_text_without_its_designator_cannot_produce_two_documents()
    {
        // The invariant behind the two cases above, stated without picking the fix: whichever way
        // an offset-less spelling is handled, it must not SUCCEED with a different answer than the
        // instant it is one designator away from. Refusing it and reading it as UTC both satisfy
        // this; reading it as local time is the only option that does not.
        //
        // Non-vacuous on any host whose local offset is not zero — i.e. on the machines this is
        // actually run from. It is vacuous on a UTC runner, which is why the two cases above
        // assert the outcome directly rather than relying on this one.
        using var repo = TestRepo.Create();
        repo.WriteLedger(OpenCrash);

        ToolRun instant = repo.Run("--now", "2026-08-21T00:00:00Z");
        ToolRun wallClock = repo.Run("--now", "2026-08-21T00:00:00");

        instant.ExitCode.ShouldBe(0, instant.Stderr);

        if (wallClock.ExitCode == 0)
        {
            wallClock.Stdout.ShouldBe(
                instant.Stdout,
                "'2026-08-21T00:00:00' was accepted, so it has to mean the instant it spells.");
        }
        else
        {
            wallClock.ExitCode.ShouldBe(3, wallClock.Stderr);
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_document_is_byte_identical_under_any_current_culture(string culture)
    {
        // de-DE swaps the decimal separator and reorders every date pattern; tr-TR adds the
        // dotless-i casing rule on top. The artifact carries an ISO instant, an hour count and a
        // set of ordinal state words, and the ledger it is built from carries four more
        // timestamps — a single culture-sensitive parse or format among them would make the
        // Friday artifact a property of the machine that produced it.
        using var repo = TestRepo.Create();
        repo.WriteLedger(OpenCrash);

        ToolRun invariant = repo.Run("--now", Now);
        invariant.ExitCode.ShouldBe(0, invariant.Stderr);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            ShouldBeARealCulture(CultureInfo.CurrentCulture);

            ToolRun localised = repo.Run("--now", Now);

            localised.ExitCode.ShouldBe(0, localised.Stderr);
            localised.Stdout.ShouldBe(invariant.Stdout);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void A_findings_run_reports_the_same_codes_under_any_current_culture(string culture)
    {
        // The failure path formats too — every SEC code interpolates an id, a state or a
        // timestamp back into its message — and it is the path a reader trusts least, so it is
        // the one that must not read differently per machine.
        using var repo = TestRepo.Create();
        repo.WriteLedger("""
            [{ "id": "no-such-target", "target": "NumberFormatParser", "state": "fixed",
               "discoveredUtc": "2026-08-20T00:00:00Z", "summary": "x" }]
            """);

        ToolRun invariant = repo.Run("--now", Now);
        invariant.ExitCode.ShouldBe(1, invariant.Stdout);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            ShouldBeARealCulture(CultureInfo.CurrentCulture);

            ToolRun localised = repo.Run("--now", Now);

            localised.ExitCode.ShouldBe(invariant.ExitCode);
            localised.Stderr.ShouldBe(invariant.Stderr);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static void ShouldBeARealCulture(CultureInfo culture) =>
        1.5.ToString(culture).ShouldBe(
            "1,5",
            $"'{culture.Name}' carries invariant data — InvariantGlobalization is not switched off "
                + "for this project, so every culture assertion here would be vacuous.");
}
