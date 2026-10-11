namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §7's purity clause read as a source property: "no clocks, no randomness, no locale reads
/// (invariant culture everywhere), no filesystem access beyond the input".
/// </summary>
/// <remarks>
/// <para><b>Why a source scan on top of the double-run sweep.</b>
/// <see cref="Fs01DeterminismTests"/> proves the front is deterministic on the 38 workbooks the
/// front committed, on this machine, in this locale. It cannot prove it on the next workbook or
/// under the next locale: a read of the ambient culture only diverges once the two runs are in
/// different cultures, and a clock read only diverges once the two runs straddle whatever boundary
/// it is sensitive to. So this file asserts the *absence of the API* rather than the *agreement of
/// two runs*, the same reason <c>Rendlio.Engine.Tests.EngineDeterminismSourceTests</c> exists
/// beside the engine's behavioural tests.</para>
/// <para><b>Wider than RENDLIO001/002 on purpose.</b> FS-00 §9's RENDLIO002 row names three APIs —
/// <c>DateTime.Now</c>, <c>System.Random</c>, <c>Guid.NewGuid</c> — and the analyzer enforces
/// exactly those, semantically, across <c>src/Rendlio.*</c>. Everything else below is off that row
/// and may not be added to the analyzer without amending FS-00 §9 first: <c>DateTime.UtcNow</c>,
/// the ambient-culture reads, and the filesystem reach §7's fourth clause is about.</para>
/// <para>The walk itself is <see cref="FrontSource"/>, shared with the two other §7 audits that
/// ask a "which files reach this API" question.</para>
/// <para><b>Allow-lists rather than a bare absence.</b> Three of the four families have exactly one
/// or two sanctioned call sites, all of them options surfaces the FS names — FS-01 §1.3's
/// <c>RENDLIO_MAX_*</c> overrides, FS-12 §5's sandbox switch and memory sample, FS-12 §8's
/// monotonic timeout, and the one <c>FileStream</c> that opens the input. Asserting the *set of
/// files* is what makes a new call site elsewhere a failure while keeping these from needing a
/// suppression.</para>
/// </remarks>
public sealed class Fs01SourcePurityTests
{
    [Fact]
    public void No_front_source_derives_a_value_from_the_clock_or_a_random_source()
    {
        string[] banned =
        [
            "DateTime.Now",
            "DateTime.UtcNow",
            "DateTimeOffset.Now",
            "DateTimeOffset.UtcNow",
            "Guid.NewGuid",
            "new Random",
            "Random.Shared",
            "RandomNumberGenerator",
            "Environment.TickCount",
            "Path.GetRandomFileName",
            "Path.GetTempFileName",
            "Directory.CreateTempSubdirectory",
        ];

        FrontSource.Hits(banned).ShouldBeEmpty();
    }

    [Fact]
    public void The_only_time_source_in_the_front_is_the_monotonic_one_the_timeout_needs()
    {
        // FS-12 §8's wall-clock timeout has to measure elapsed time, and the RENDLIO002 analyzer's
        // own contract calls Stopwatch and TimeProvider "required, not tolerated" — they read a
        // monotonic counter rather than a date, so nothing derived from them reaches the model or
        // the report. One file, so a second one appearing is a question rather than a diff nobody
        // reads.
        FrontSource.Mentioning(["TimeProvider", "Stopwatch"]).ShouldBe(["Rendlio.Ooxml/ResourceGovernor.cs"]);
    }

    [Fact]
    public void The_only_environment_reads_in_the_front_are_the_option_surfaces_the_fs_names()
    {
        // §1.3 ("limits and environment overrides") is the sanctioned read, and it is an *option*
        // — §7's purity clause is "a pure function of input bytes + options", not "of input bytes".
        // The three files below are that surface and the whole of it.
        FrontSource.Mentioning(["Environment."]).ShouldBe(
        [
            // FS-12 §5's memory soft cap samples the working set to decide when to abort.
            "Rendlio.Ooxml/ResourceGovernor.cs",

            // FS-01 §1.3 / FS-12 §5: the RENDLIO_MAX_* overrides.
            "Rendlio.Ooxml/ResourceLimits.cs",

            // FS-12 §16: RENDLIO_SANDBOX.
            "Rendlio.Ooxml/SandboxPolicy.cs",
        ]);
    }

    [Fact]
    public void No_front_source_reads_the_ambient_culture()
    {
        // §7: "no locale reads (invariant culture everywhere)". The behavioural half of this is
        // LimitsSurfaceTests forcing de-DE, tr-TR and ar-SA over the override and message paths;
        // this half covers every path those drives do not reach.
        string[] banned =
        [
            "CultureInfo.CurrentCulture",
            "CultureInfo.CurrentUICulture",
            "CultureInfo.InstalledUICulture",
            "CultureInfo.DefaultThreadCurrentCulture",
            "NumberFormatInfo.CurrentInfo",
            "DateTimeFormatInfo.CurrentInfo",
            "StringComparison.CurrentCulture",
            "StringComparison.CurrentCultureIgnoreCase",
            "StringComparer.CurrentCulture",
            "StringComparer.CurrentCultureIgnoreCase",
        ];

        FrontSource.Hits(banned).ShouldBeEmpty();
    }

    [Fact]
    public void The_only_filesystem_reach_in_the_front_is_opening_the_input_container()
    {
        // §7's fourth clause. The overload the CLI will call opens the path it was given; every
        // other entry point takes a Stream the host owns, which is what keeps a workbook's own
        // markup from ever naming something on disk to read.
        FrontSource.Mentioning(["FileStream", "File.Open", "File.Read", "File.Exists", "Directory.Enumerate", "Directory.GetFiles"])
            .ShouldBe(["Rendlio.Ooxml/GuardedPackage.cs"]);
    }

    [Fact]
    public void No_front_source_hides_code_behind_a_block_comment()
    {
        // What FrontSource's comment stripping depends on: it drops comment-only `//` lines and
        // nothing else, so a
        // `/* ... */` naming one of the banned APIs would read as a call site (a false positive
        // somebody would then be tempted to weaken the scan for), and one commenting out a call
        // site would read as absent. The front uses neither, and this keeps it that way.
        FrontSource.Hits(["/*"]).ShouldBeEmpty();
    }
}
