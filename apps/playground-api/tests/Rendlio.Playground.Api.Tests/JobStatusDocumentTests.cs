using System.Text;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The <c>results/{jobId}/status.json</c> seam: what this API requires of the worker's job record,
/// and what it refuses to guess.
/// </summary>
/// <remarks>
/// This is the half of an FS-16 [OPEN] that lives in code. FS-16 §5 step 6 lists the record's fields
/// for the convert pipeline only, and §3.4 needs this endpoint to tell a diagnose job apart from a
/// convert one; the README states the whole contract and these tests pin it, so the worker's own
/// work item (B2-04/05) has something exact to write against.
/// </remarks>
public sealed class JobStatusDocumentTests
{
    // The four states are four facts rather than one theory: JobRunState is internal, and an
    // internal type cannot be a parameter of the public method xUnit needs to discover. Widening it
    // to make a theory tidier would be widening the surface for the tests, which this lane does not
    // do (apps/README.md; the same rule that keeps InternalsVisibleTo the seam here).
    [Fact]
    public void The_queued_state_is_read()
    {
        Parse("""{"status":"queued"}""").State.ShouldBe(JobRunState.Queued);
    }

    [Fact]
    public void The_running_state_is_read()
    {
        Parse("""{"status":"running"}""").State.ShouldBe(JobRunState.Running);
    }

    [Fact]
    public void The_done_state_is_read()
    {
        Parse("""{"status":"done"}""").State.ShouldBe(JobRunState.Done);
    }

    [Fact]
    public void The_failed_state_is_read()
    {
        Parse("""{"status":"failed"}""").State.ShouldBe(JobRunState.Failed);
    }

    [Fact]
    public void A_status_outside_the_four_is_refused_rather_than_mapped_onto_one()
    {
        // A fifth state would have to be either invented on the wire — an FS-16 §3.2 change, and
        // therefore an RFC — or silently folded into one of the four, which would tell a caller
        // something untrue about its job.
        Should.Throw<JobStatusDocumentException>(() => Parse("""{"status":"cancelled"}"""));
    }

    [Fact]
    public void A_record_with_no_status_is_refused()
    {
        Should.Throw<JobStatusDocumentException>(() => Parse("""{"pages":3}"""));
    }

    [Fact]
    public void A_record_that_is_not_json_is_refused_without_echoing_it()
    {
        JobStatusDocumentException failure =
            Should.Throw<JobStatusDocumentException>(() => Parse("not json at all"));

        failure.Message.ShouldNotContain("not json at all", Case.Insensitive);
    }

    [Fact]
    public void The_json_literal_null_is_refused()
    {
        Should.Throw<JobStatusDocumentException>(() => Parse("null"));
    }

    [Fact]
    public void A_record_without_a_mode_is_a_convert_job()
    {
        // FS-16 §5 step 6 describes the convert pipeline's record and lists no discriminator, so a
        // document written to that list exactly is a convert job.
        Parse("""{"status":"done"}""").Mode.ShouldBe(JobMode.Convert);
    }

    [Fact]
    public void The_convert_mode_is_read()
    {
        Parse("""{"status":"done","mode":"convert"}""").Mode.ShouldBe(JobMode.Convert);
    }

    [Fact]
    public void The_diagnose_mode_is_read()
    {
        Parse("""{"status":"done","mode":"diagnose"}""").Mode.ShouldBe(JobMode.Diagnose);
    }

    [Fact]
    public void A_mode_outside_the_two_is_refused_rather_than_defaulted_to_convert()
    {
        // Defaulting the unknown case to convert is the one direction that leaks: it would publish
        // resultUrl and thumbnails for a job that may be a diagnose, which §3.4 forbids outright.
        Should.Throw<JobStatusDocumentException>(() => Parse("""{"status":"done","mode":"analyse"}"""));
    }

    [Fact]
    public void A_record_without_a_thumbnail_count_has_none()
    {
        Parse("""{"status":"done"}""").Thumbnails.ShouldBe(0);
    }

    [Fact]
    public void The_thumbnail_count_is_read()
    {
        Parse("""{"status":"done","thumbnails":3}""").Thumbnails.ShouldBe(3);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(JobStatusDocument.MaxThumbnails + 1)]
    public void A_thumbnail_count_outside_the_guard_is_refused(int thumbnails)
    {
        // Not a product page limit — FS-16 has its own, and a job past it fails with resource_limit.
        // This is the bound past which a malformed record is likelier than a real job, and it earns
        // its keep because every thumbnail costs one minted URL in the response.
        Should.Throw<JobStatusDocumentException>(
            () => Parse($$"""{"status":"done","thumbnails":{{thumbnails}}}"""));
    }

    [Fact]
    public void A_thumbnail_count_that_is_not_a_number_is_refused()
    {
        Should.Throw<JobStatusDocumentException>(
            () => Parse("""{"status":"done","thumbnails":["thumb-1.png"]}"""));
    }

    [Theory]
    [InlineData("invalid_input")]
    [InlineData("resource_limit")]
    [InlineData("timeout")]
    [InlineData("internal_error")]
    public void A_published_failure_code_is_read_through(string code)
    {
        JobStatusDocument document = Parse($$"""{"status":"failed","errorCode":"{{code}}"}""");

        document.ErrorCode.ShouldBe(code);

        // Nothing was rewritten, so there is nothing for an operator to be told about.
        document.ErrorCodeDrift.ShouldBeNull();
    }

    [Fact]
    public void A_failure_code_this_api_does_not_publish_becomes_internal_error()
    {
        // Projected rather than refused, and this is the one value that is. The record is
        // self-consistent — the job failed, which is the fact the caller needs — so answering 500
        // would replace a true `failed` with something the caller can do even less with. And a
        // worker writing a code we do not publish IS an internal fault.
        JobStatusDocument document = Parse("""{"status":"failed","errorCode":"disk_full"}""");

        document.ErrorCode.ShouldBe(JobErrorCodes.InternalError);

        // What was rewritten is kept for the log JobStatusResolver writes — the half of the argument
        // that makes rewriting defensible rather than silent.
        document.ErrorCodeDrift.ShouldBe("disk_full");
    }

    [Theory]
    [InlineData("""{"status":"failed","errorCode":"cannot read sheet 'Salaries'"}""")]
    [InlineData("""{"status":"failed","errorCode":"C:\\jobs\\Q4 pricing.xlsx"}""")]
    [InlineData("""{"status":"failed","errorCode":"INVALID_INPUT"}""")]
    [InlineData("""{"status":"failed","errorCode":""}""")]
    public void A_failure_code_that_is_not_shaped_like_one_is_reported_without_being_repeated(string json)
    {
        // The drift is worth an operator's attention; the worker's string is not vouched for by this
        // API, so a "code" that is really a sentence could carry a sheet name or a path — and this
        // lane puts nothing content-derived in a log any more than in a body.
        JobStatusDocument document = Parse(json);

        document.ErrorCode.ShouldBe(JobErrorCodes.InternalError);
        document.ErrorCodeDrift.ShouldBe("(not a code)");
    }

    [Fact]
    public void The_length_bound_on_a_repeated_code_is_a_bound_and_not_a_suggestion()
    {
        // Both of these are bare lowercase, so the alphabet alone would let either through; the
        // length is the whole of the difference, which is what makes it worth asserting from both
        // sides. One character more than a code can be is a sentence, and a sentence is where
        // content gets in.
        string longest = new('a', JobErrorCodes.MaxLoggableLength);

        Parse($$"""{"status":"failed","errorCode":"{{longest}}"}""")
            .ErrorCodeDrift.ShouldBe(longest);

        Parse($$"""{"status":"failed","errorCode":"{{longest + "a"}}"}""")
            .ErrorCodeDrift.ShouldBe("(not a code)");
    }

    [Fact]
    public void A_failed_record_with_no_code_at_all_becomes_internal_error()
    {
        JobStatusDocument document = Parse("""{"status":"failed"}""");

        document.ErrorCode.ShouldBe(JobErrorCodes.InternalError);

        // Also drift: a worker that stops writing errorCode blinds an operator exactly as one that
        // writes the wrong value does.
        document.ErrorCodeDrift.ShouldBe("(absent)");
    }

    [Fact]
    public void A_code_on_a_record_that_did_not_fail_is_dropped()
    {
        // FS-16 §3.2: error is "present only when failed". Reading the code off a done record would
        // put it one careless edit away from the wire.
        JobStatusDocument document = Parse("""{"status":"done","errorCode":"timeout"}""");

        document.ErrorCode.ShouldBeNull();
        document.ErrorCodeDrift.ShouldBeNull();
    }

    [Fact]
    public void The_fields_this_api_does_not_read_are_ignored_rather_than_refused()
    {
        // exitCode, pages, startedUtc and finishedUtc are FS-16 §5 step 6's and are not members of
        // the §3.2 response. The record may carry them; this API neither needs them nor echoes them.
        JobStatusDocument document = Parse(
            """
            {
              "status": "done",
              "mode": "convert",
              "thumbnails": 2,
              "exitCode": 0,
              "pages": 3,
              "startedUtc": "2026-08-24T10:00:00Z",
              "finishedUtc": "2026-08-24T10:00:12Z"
            }
            """);

        document.State.ShouldBe(JobRunState.Done);
        document.Mode.ShouldBe(JobMode.Convert);
        document.Thumbnails.ShouldBe(2);
    }

    [Fact]
    public void A_null_record_is_a_programming_error()
    {
        Should.Throw<ArgumentNullException>(() => JobStatusDocument.Parse(null!));
    }

    [Fact]
    public void The_four_failure_codes_are_the_ones_fs16_lists()
    {
        JobErrorCodes.All.ShouldBe(["invalid_input", "resource_limit", "timeout", "internal_error"]);
    }

    [Fact]
    public void Every_failure_code_has_a_sentence_that_says_nothing_about_the_request()
    {
        foreach (string code in JobErrorCodes.All)
        {
            string message = JobErrorCodes.Message(code);

            message.ShouldNotBeNullOrWhiteSpace();
            message.ShouldEndWith(".");

            // The message is ours, and the code is what a client switches on. A message that
            // repeated the code would be the code twice and a sentence never written for a human.
            message.ShouldNotContain(code, Case.Insensitive);
        }
    }

    private static JobStatusDocument Parse(string json) =>
        JobStatusDocument.Parse(Encoding.UTF8.GetBytes(json));
}
