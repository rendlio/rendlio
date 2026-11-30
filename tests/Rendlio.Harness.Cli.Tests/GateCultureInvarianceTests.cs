using System.Globalization;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §4's two gates under a machine that does not count years from the same place — the one
/// input neither workflow pins.
/// </summary>
/// <remarks>
/// <para><strong>Why this is not hypothetical for this binary.</strong> The rest of the tree builds
/// with <c>InvariantGlobalization=true</c>; this project deliberately does not (its csproj says why
/// — FS-13 §3 step 5a asks for Unicode NFC, which invariant mode does not perform), so
/// <see cref="CultureInfo.CurrentCulture"/> here is live ICU data. §4.2's nightly runs on the
/// self-hosted <c>[self-hosted, corpus]</c> runner, whose locale is not pinned by
/// <c>corpus-nightly.yml</c>, by <c>spec/harness-config.yaml</c> or by anything else — and the whole
/// vocabulary of §4.2 is dates: a waiver's expiry decides whether a regression fails the run, and
/// the day the run executes on is written into the freeze marker and the auto-filed issue.</para>
/// <para><strong>Why a real culture and not the clone <see cref="OracleCultureInvarianceTests"/>
/// uses.</strong> That clone overrides <c>DateSeparator</c> and <c>TimeSeparator</c>, which is
/// exactly right for <c>oracle.json</c>'s <c>yyyy-MM-ddTHH:mm:ssZ</c>. It is VACUOUS here: in a
/// custom format string <c>-</c> is a literal and there is no <c>:</c> at all, so neither override
/// can touch <c>yyyy-MM-dd</c>. What moves those digits is the culture's
/// <see cref="System.Globalization.Calendar"/>, and <c>DateTimeFormatInfo.Calendar</c> refuses any
/// calendar outside its own culture's <c>OptionalCalendars</c> — which for the invariant culture is
/// Gregorian alone. So the hostility has to come from a named culture, and
/// <see cref="Hostile"/> self-checks that it arrived.</para>
/// <para><strong>Both directions are live, and they fail opposite ways.</strong> Measured under
/// <c>th-TH</c>: formatting 2026-06-30 gives <c>2569-06-30</c>, and parsing <c>"2026-06-30"</c>
/// gives 1483-06-30. A write that lost its provider would date a freeze 543 years out; a read that
/// lost one would make every waiver in <c>spec/corpus-waivers.yaml</c> expire five centuries ago and
/// fail a nightly the gate should pass. One row here for each.</para>
/// <para><strong>And the third row reads the committed config rather than a synthetic one.</strong>
/// The two rows above build their own repository, so the file the nightly actually loads —
/// <c>spec/harness-config.yaml</c>, whose <c>referenceDate</c> and <c>rubric.signedDate</c> both go
/// through one <c>ReadDate</c> — is read under the ambient culture by every other suite and under no
/// hostile one. <c>signedDate</c> is the reason that now matters: it stopped being null on
/// 2026-11-27 (RE-1144), so for the first time a date in that file has a value anything depends
/// on.</para>
/// </remarks>
public sealed class GateCultureInvarianceTests
{
    private const string Id = "PUB-0001";

    /// <summary>A pair the corpus does not hold, so its waiver covers nothing and merely lapses.</summary>
    private const string Absent = "PUB-0002";

    /// <summary>The last day the waiver below is live — FS-13 §4.2 rule 3's boundary.</summary>
    private static readonly FixedRunClock LastLiveDay = FixedRunClock.On(2026, 6, 30);

    [Fact]
    public async Task A_live_waiver_is_still_live_on_a_machine_whose_calendar_is_not_gregorian()
    {
        // The read direction. The waiver's expiry is the day this run executes on, so it is live by
        // one day's margin in one calendar and dead by 543 years in the other: if the reader ever
        // stopped passing the invariant culture to DateOnly.TryParseExact, this run would fail with
        // HRN017 for a regression FS-13 §4.2 rule 3 says is waived.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Id, repo.Profile, repo.RubricVersion, 'A', 0));
        repo.WriteWaivers(Waiver(Id, "2026-06-30"));

        // Settled first, for Two_runs_on_one_day_write_identical_documents' reason: what has to be
        // identical is two runs from one state.
        await repo.Run(RunMode.Nightly, LastLiveDay);

        (int gregorian, string gregorianOut, string gregorianErr) =
            await repo.Run(RunMode.Nightly, LastLiveDay);
        string[] documents = Documents(repo);

        (int exit, string stdout, string stderr) =
            await InHostileCulture(() => repo.Run(RunMode.Nightly, LastLiveDay));

        exit.ShouldBe(
            Program.ExitPass,
            "the waiver expires on the day this run executes on, in the calendar the file is written in");
        exit.ShouldBe(gregorian);
        stdout.ShouldBe(gregorianOut);
        stderr.ShouldBe(gregorianErr);
        stdout.ShouldContain("waived " + Id);
        Documents(repo).ShouldBe(documents, ignoreOrder: false);
        repo.Freeze().Frozen.ShouldBeFalse();
    }

    [Fact]
    public async Task A_frozen_marker_and_its_issue_record_the_day_in_the_calendar_they_are_read_in()
    {
        // The write direction, over all three places a run formats a date: the marker's reason, the
        // issue body's first sentence and HRN019's lapsed-waiver line. spec/merge-freeze.json is
        // committed and read back by the next nightly and by build.yml's jq, and the issue is filed
        // on the repository — none of them may say 2569 because of where the runner was set up.
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.NumberTypoPair);
        repo.WriteBaseline(new BandBaselineEntry(Id, repo.Profile, repo.RubricVersion, 'A', 0));
        repo.WriteWaivers(Waiver(Absent, "2026-01-31"));

        (int exit, string stdout, string stderr) =
            await InHostileCulture(() => repo.Run(RunMode.Nightly, LastLiveDay));

        exit.ShouldBe(Program.ExitGateFailure);
        stderr.ShouldContain("HRN019: Waiver for " + Absent + " under " + repo.Profile
            + " expired on 2026-01-31");

        MergeFreezeDocument marker = repo.Freeze();
        marker.Frozen.ShouldBeTrue();
        marker.Since.ShouldBe(new DateOnly(2026, 6, 30));
        marker.Reason.ShouldNotBeNull().ShouldContain("nightly corpus run of 2026-06-30");
        repo.ReadGate(RunMode.Nightly, NightlyRun.IssueFileName)
            .ShouldContain("The nightly corpus run of 2026-06-30");

        // The Buddhist era, spelled out, so a failure here names the defect rather than a diff.
        string[] everything = [stdout, stderr, .. Documents(repo)];
        foreach (string text in everything)
        {
            text.ShouldNotContain(
                "2569",
                customMessage: "a date formatted under the ambient culture reached a gate document");
        }
    }

    [Fact]
    public void The_committed_configs_dates_read_the_same_on_a_machine_that_counts_years_elsewhere()
    {
        // Both dates in spec/harness-config.yaml come out of one ReadDate, which passes the
        // invariant culture to DateOnly.TryParseExact. Drop that argument and `2026-11-27` is read
        // as a Buddhist year on a th-TH machine: rubric.signedDate lands in 1483 — still non-null,
        // so the signature gate would still PASS and no refusal would say anything — and
        // referenceDate, which FS-13 §1.4 measures size classes against, moves with it.
        //
        // The control arm is the invariant culture rather than whatever this box is set to, so the
        // row cannot go vacuous by being run on a machine that is already th-TH.
        HarnessConfig hostile = InCulture(Hostile(), Committed);
        HarnessConfig control = InCulture(CultureInfo.InvariantCulture, Committed);

        control.Rubric.SignedDate.ShouldNotBeNull(
            "the row is about a value, so it needs the config to carry one — ConfigTests owns which");

        hostile.Rubric.SignedDate.ShouldBe(
            control.Rubric.SignedDate,
            "rubric.signedDate is an ISO date in the file and must be one on every machine");
        hostile.ReferenceDate.ShouldBe(control.ReferenceDate);
    }

    /// <summary>The committed <c>spec/harness-config.yaml</c>, loaded through the verb's own reader.</summary>
    /// <returns>The configuration.</returns>
    private static HarnessConfig Committed()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Load(TestCorpus.RepoRoot);
        loaded.Findings.ShouldBeEmpty();
        return loaded.Config.ShouldNotBeNull();
    }

    /// <summary>Runs <paramref name="body"/> under one culture, then restores the culture.</summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="culture">The culture to run under.</param>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// Not the same helper as <see cref="InHostileCulture{T}"/> and not expressible through it: this
    /// one restores the culture when <paramref name="body"/> returns, which for a synchronous body
    /// is when its work is done. Handing it an async body would restore the culture at the first
    /// await and run every continuation — the part that actually reads the dates — under the
    /// original one.
    /// </remarks>
    private static T InCulture<T>(CultureInfo culture, Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>One well-formed FS-13 §4.2 rule 3 waiver, as the committed file writes them.</summary>
    /// <param name="id">The corpus file it covers.</param>
    /// <param name="expiry">Its expiry date, <c>yyyy-MM-dd</c>.</param>
    /// <returns>The document's text.</returns>
    private static string Waiver(string id, string expiry) =>
        "version: 1\n"
            + "waivers:\n"
            + "  - id: " + id + "\n"
            + "    profile: " + SyntheticRepo.DefaultProfile + "\n"
            + "    rationale: the oracle re-export is queued behind the rig window\n"
            + "    approvers:\n"
            + "      - A. Maintainer\n"
            + "      - B. Maintainer\n"
            + "    expiry: " + expiry + "\n";

    /// <summary>Every document one nightly left behind, in a fixed order.</summary>
    /// <param name="repo">The repository.</param>
    /// <returns>Their text.</returns>
    private static string[] Documents(SyntheticRepo repo) =>
    [
        .. new[] { NightlyRun.GateFileName, NightlyRun.SummaryFileName, NightlyRun.IssueFileName }
            .Where(name => File.Exists(repo.GateFile(RunMode.Nightly, name)))
            .Select(name => repo.ReadGate(RunMode.Nightly, name)),
    ];

    /// <summary>
    /// Runs <paramref name="body"/> under a culture whose calendar is not the Gregorian one, then
    /// restores the culture.
    /// </summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to the execution context — its setter
    /// writes through an <c>AsyncLocal</c> — so it reaches every continuation of the awaited body
    /// and no concurrently running test collection.
    /// </remarks>
    private static async Task<T> InHostileCulture<T>(Func<Task<T>> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = Hostile();
            return await body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>A culture that counts years from somewhere else, having checked that it does.</summary>
    /// <returns>The culture.</returns>
    /// <remarks>
    /// The self-check is the whole difference between this suite and a vacuous one: a run under a
    /// culture that turned out to be Gregorian — because the platform's ICU data went missing, or
    /// because this project's <c>InvariantGlobalization=false</c> was removed — would pass every
    /// assertion above while testing nothing. Both directions are checked, because the two rows
    /// above need one each.
    /// </remarks>
    private static CultureInfo Hostile()
    {
        var culture = CultureInfo.GetCultureInfo("th-TH");

        new DateOnly(2026, 6, 30).ToString("yyyy-MM-dd", culture).ShouldBe(
            "2569-06-30",
            "th-TH must still count years in the Buddhist era for these rows to be about anything");

        DateOnly.TryParseExact("2026-06-30", "yyyy-MM-dd", culture, DateTimeStyles.None, out DateOnly read)
            .ShouldBeTrue();
        read.ShouldBe(
            new DateOnly(1483, 6, 30),
            "and it must read a Gregorian date as a Buddhist one, or the read half proves nothing");

        return culture;
    }
}
