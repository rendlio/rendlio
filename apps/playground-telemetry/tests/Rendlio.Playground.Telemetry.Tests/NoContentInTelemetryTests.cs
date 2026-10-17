using System.Text.RegularExpressions;

namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// The grep-style scan B2-14's acceptance asks for: no logging or metric call in this lane's
/// deployed source receives blob content, a file name, a hash, an address or an email.
/// </summary>
/// <remarks>
/// <para><b>Why a scan and not only the behavioural rows.</b> The converter worker's own privacy
/// suite drives a job and reads every line it wrote, which proves it for the paths that suite
/// exercises. This proves it for the paths nobody has written yet — the next log line in the next
/// work item, added in a file whose reviewer is thinking about something else. FS-16 is explicit
/// ("never log filenames, bytes, hashes, IPs, emails — log jobId, exit code, durations") and PLAY-30
/// and SEC-04 say it from the product side.</para>
/// <para><b>How a call site is recognised.</b> Every <c>[LoggerMessage]</c>-generated method takes
/// its <see cref="Microsoft.Extensions.Logging.ILogger"/> as the first argument, so a call to one
/// mentions <c>_logger</c> or <c>logger</c> on the same line whatever it is named; a direct
/// <c>ILogger</c> call does too; and a metric call goes through a member named <c>metrics</c>. That
/// is a line filter rather than a parse, and it is deliberately the cheap half — the expensive half
/// is the token list, which is short and specific so a failure is a real one.</para>
/// <para><b>Comment lines are skipped, and that is not a hole.</b> This file, the ports and the
/// records document exactly these words at length; a scan that read them would be unusable and would
/// be silenced with an exemption list, which is how this kind of check dies.</para>
/// </remarks>
public sealed partial class NoContentInTelemetryTests
{
    /// <summary>The deployed source of every service that records FS-16 §9 metrics.</summary>
    /// <remarks>
    /// <c>src</c> only: a test may — and does — spell a hostile file name, because asserting that
    /// one never appears in a log means having one to look for.
    /// </remarks>
    private static readonly string[] ScannedDirectories =
    [
        "apps/playground-api/src",
        "apps/converter-worker/src",
        "apps/playground-telemetry/src",
    ];

    /// <summary>
    /// Identifiers that carry content, an identity or a secret, matched whole-word and
    /// case-insensitively.
    /// </summary>
    /// <remarks>
    /// <para>Each is a thing FS-16 names, and each is reachable from somewhere in this lane:
    /// <c>StandardError</c> is the child's stderr, which FS-10 §6 fills with sheet and chart names;
    /// <c>FileName</c> is the submitter's own (FS-16 §3.1 step 10 — "NOT persisted anywhere and NOT
    /// passed onward"); <c>InputBlob</c> and <c>BlobPath</c> embed a job's storage path; the rest are
    /// the hash, the address and the email §9 names outright.</para>
    /// <para><b>Short on purpose.</b> A list that also banned <c>Content</c> or <c>Message</c> would
    /// fire on the exception text this lane logs deliberately, and the first person to hit that would
    /// add an exemption rather than a fix. Every entry here has no legitimate reason to appear on a
    /// telemetry line at all.</para>
    /// </remarks>
    private static readonly string[] ForbiddenIdentifiers =
    [
        "StandardError",
        "FileName",
        "InputBlob",
        "BlobPath",
        "Sha256",
        "Email",
        "ClientIp",
        "RemoteIpAddress",
        "UserAgent",
    ];

    [Fact]
    public void No_logging_or_metric_call_in_this_lane_receives_content()
    {
        List<string> offenders = [];

        foreach (string file in RepoFiles.SourceFilesUnder(ScannedDirectories))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (IsComment(line) || !IsTelemetryCall(line))
                {
                    continue;
                }

                foreach (string identifier in ForbiddenIdentifiers)
                {
                    if (Regex.IsMatch(
                        line,
                        $@"\b{Regex.Escape(identifier)}\b",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    {
                        offenders.Add(
                            $"{Path.GetRelativePath(RepoFiles.Root, file)}:{i + 1} -> {identifier}");
                    }
                }
            }
        }

        offenders.ShouldBeEmpty(
            "FS-16 forbids content on a log line or a metric label: log jobId, exit code and "
            + "durations. If one of these is a false positive, narrow the CALL rather than the list.");
    }

    [Fact]
    public void The_scan_reaches_the_files_it_is_supposed_to_reach()
    {
        // A scan that found nothing to scan is a green test that checks nothing, and the way this one
        // would break is silently: a moved directory, a renamed lane, a build-output filter that
        // swallowed the tree. So the count is asserted, and so is one file that must be in it.
        IReadOnlyList<string> files = RepoFiles.SourceFilesUnder(ScannedDirectories);

        files.Count.ShouldBeGreaterThan(30, "the lane source scan found almost nothing");
        files.ShouldContain(file => file.EndsWith("JobRunner.cs", StringComparison.Ordinal));
        files.ShouldContain(file => file.EndsWith("ConversionEndpoint.cs", StringComparison.Ordinal));
        files.ShouldContain(file => file.EndsWith("PlaygroundMeter.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void The_scan_would_catch_a_line_that_leaked()
    {
        // The fixture biting. Without this, a filter that stopped recognising call sites would leave
        // the row above green over a lane full of leaks.
        const string Leak = "        JobFinished(_logger, message.JobId, message.InputBlob);";
        const string Clean = "        JobFinished(_logger, message.JobId, outcome.ExitCode);";

        IsComment(Leak).ShouldBeFalse();
        IsTelemetryCall(Leak).ShouldBeTrue();
        ForbiddenIdentifiers.ShouldContain(
            identifier => Leak.Contains(identifier, StringComparison.OrdinalIgnoreCase));

        IsTelemetryCall(Clean).ShouldBeTrue();
        ForbiddenIdentifiers.ShouldNotContain(
            identifier => Clean.Contains(identifier, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsComment(string line) => CommentPattern().IsMatch(line);

    private static bool IsTelemetryCall(string line) => TelemetryCallPattern().IsMatch(line);

    /// <summary>A line whose first non-blank characters open a comment.</summary>
    [GeneratedRegex(@"^\s*(///|//|\*)", RegexOptions.CultureInvariant)]
    private static partial Regex CommentPattern();

    /// <summary>
    /// A line that hands something to a logger or to the FS-16 §9 recorder.
    /// </summary>
    [GeneratedRegex(@"\b_?(logger|metrics)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TelemetryCallPattern();
}
