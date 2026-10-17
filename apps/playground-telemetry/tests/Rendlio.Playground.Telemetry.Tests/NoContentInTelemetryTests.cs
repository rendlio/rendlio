using System.Text;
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
/// mentions <c>_logger</c> or <c>logger</c> somewhere in the statement whatever it is named; a direct
/// <c>ILogger</c> call does too; and a metric call goes through a member named <c>metrics</c>. That
/// is a text filter rather than a parse, and it is deliberately the cheap half — the expensive half
/// is the token list, which is short and specific so a failure is a real one.</para>
/// <para><b>Whole statements, not lines, and that is the difference between a scan and a green
/// tick.</b> Every logging call in this lane with more than three arguments is wrapped one argument
/// per line, so a line filter would look for the logger token and the forbidden identifier on the
/// same line and never find them together — <c>_logger,</c> sits alone on its own line and
/// <c>message.InputBlob,</c> on another, and neither line is an offender by itself. So the lines are
/// folded back into logical statements first (<see cref="LogicalStatements"/>) and both filters run
/// over the joined text.</para>
/// <para><b>Comment lines are skipped, and that is not a hole.</b> This file, the ports and the
/// records document exactly these words at length; a scan that read them would be unusable and would
/// be silenced with an exemption list, which is how this kind of check dies. They are skipped rather
/// than terminating a statement, so a comment between two arguments does not split the call it sits
/// inside.</para>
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
            foreach ((int line, string statement) in LogicalStatements(File.ReadAllLines(file)))
            {
                if (!IsTelemetryCall(statement))
                {
                    continue;
                }

                foreach (string identifier in ForbiddenIdentifiers)
                {
                    if (Mentions(statement, identifier))
                    {
                        offenders.Add(
                            $"{Path.GetRelativePath(RepoFiles.Root, file)}:{line} -> {identifier}");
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
    public void The_scan_would_catch_a_leak_written_the_way_this_lane_writes_calls()
    {
        // The fixture biting, and it bites on the WRAPPED shape deliberately: this is how every
        // logging call in the lane with more than three arguments is actually written
        // (JobRunner.JobFinished is seven lines of it), so a scan proved only against a one-liner
        // would be proved against the shape the lane does not use. Change one argument in the clean
        // version below to message.InputBlob and a line filter sees a logger token on one line and a
        // forbidden identifier on another and reports neither.
        string[] wrappedLeak =
        [
            "        JobFinished(",
            "            _logger,",
            "            message.JobId,",
            "            // the submitter's own name, which FS-16 §3.1 step 10 forbids passing onward",
            "            message.InputBlob,",
            "            outcome.ExitCode);",
        ];
        string[] wrappedClean =
        [
            "        JobFinished(",
            "            _logger,",
            "            message.JobId,",
            "            outcome.Status,",
            "            outcome.ExitCode);",
        ];

        ScanFor(wrappedLeak).ShouldBe([(1, "InputBlob")]);
        ScanFor(wrappedClean).ShouldBeEmpty();

        // The one-liner still has to be caught, and a statement that mentions no logger still has to
        // be ignored however much content it carries — folding must not turn the filter into "any
        // file that mentions a blob path".
        ScanFor(["        JobFinished(_logger, message.JobId, message.InputBlob);"])
            .ShouldBe([(1, "InputBlob")]);
        ScanFor(["        string path = message.InputBlob;"]).ShouldBeEmpty();
    }

    [Fact]
    public void A_comment_between_two_arguments_does_not_split_the_call_it_sits_inside()
    {
        // Skipped rather than treated as a statement boundary. If a comment ended a statement, one
        // placed above the offending argument would hide it — the cheapest possible way to silence
        // this scan, and one nobody would have to mean.
        ScanFor(
        [
            "        Rejected(",
            "            _logger,",
            "            // deliberately explaining the very thing below",
            "            request.ClientIp);",
        ]).ShouldBe([(1, "ClientIp")]);
    }

    [Fact]
    public void Two_statements_on_consecutive_lines_are_not_folded_into_one()
    {
        // The folding's own failure mode, and the one that would make this scan useless by crying
        // wolf: a logging call followed by an unrelated assignment must stay two statements, or
        // every file that logs anything at all near a blob path becomes an offender.
        ScanFor(
        [
            "        JobStarted(_logger, message.JobId);",
            "        string path = message.InputBlob;",
        ]).ShouldBeEmpty();
    }

    /// <summary>Runs both filters over one snippet, the way the scan runs them over a file.</summary>
    /// <param name="lines">The snippet.</param>
    /// <returns>The 1-based statement start line and the identifier, per offence.</returns>
    private static IReadOnlyList<(int Line, string Identifier)> ScanFor(string[] lines) =>
    [
        .. from statement in LogicalStatements(lines)
           where IsTelemetryCall(statement.Text)
           from identifier in ForbiddenIdentifiers
           where Mentions(statement.Text, identifier)
           select (statement.Line, identifier),
    ];

    /// <summary>
    /// The lines folded back into logical statements: comments dropped, and everything up to a line
    /// that closes one joined with single spaces.
    /// </summary>
    /// <param name="lines">A source file's lines.</param>
    /// <returns>Each statement, with the 1-based line it starts on.</returns>
    /// <remarks>
    /// A statement ends at a line whose last character is <c>;</c>, <c>{</c> or <c>}</c>, or at a
    /// blank line. That is a boundary rule rather than a parse — counting parentheses would need to
    /// know which of them are inside a string literal — and it errs the safe way: the only thing a
    /// wrong boundary can do is join or split two statements, and both filters have to match the
    /// same text for anything to be reported.
    /// </remarks>
    private static IEnumerable<(int Line, string Text)> LogicalStatements(string[] lines)
    {
        var statement = new StringBuilder();
        int start = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            if (IsComment(lines[i]))
            {
                continue;
            }

            string trimmed = lines[i].Trim();
            if (trimmed.Length == 0)
            {
                if (statement.Length > 0)
                {
                    yield return (start + 1, statement.ToString());
                    statement.Clear();
                }

                continue;
            }

            if (statement.Length == 0)
            {
                start = i;
            }
            else
            {
                statement.Append(' ');
            }

            statement.Append(trimmed);

            if (trimmed[^1] is ';' or '{' or '}')
            {
                yield return (start + 1, statement.ToString());
                statement.Clear();
            }
        }

        if (statement.Length > 0)
        {
            yield return (start + 1, statement.ToString());
        }
    }

    private static bool Mentions(string statement, string identifier) => Regex.IsMatch(
        statement,
        $@"\b{Regex.Escape(identifier)}\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsComment(string line) => CommentPattern().IsMatch(line);

    private static bool IsTelemetryCall(string statement) => TelemetryCallPattern().IsMatch(statement);

    /// <summary>A line whose first non-blank characters open a comment.</summary>
    [GeneratedRegex(@"^\s*(///|//|\*)", RegexOptions.CultureInvariant)]
    private static partial Regex CommentPattern();

    /// <summary>
    /// A statement that hands something to a logger or to the FS-16 §9 recorder.
    /// </summary>
    [GeneratedRegex(@"\b_?(logger|metrics)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TelemetryCallPattern();
}
