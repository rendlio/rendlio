using System.Globalization;
using System.Text;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// <see cref="BlobJobStore"/> against a real blob service: what the two FS-16 §6 reads answer when
/// the blob is there, when it is not, and when something worse is true.
/// </summary>
/// <remarks>
/// <para>Everything else in this suite drives <see cref="IJobStore"/> through a dictionary. That
/// pins FS-16 §3.2's resolution and says nothing at all about this class, whose whole job is to
/// turn Blob Storage's answers into the port's two-valued ones — and getting that wrong in the
/// wrong direction fabricates a <c>404</c> for a job that is still running.</para>
/// <para>Skipped when no emulator answers, never in CI. <see cref="AzuriteStorage"/> carries the
/// argument and <see cref="AzuriteGuardTests"/> holds the "never in CI" half.</para>
/// </remarks>
public sealed class BlobJobStoreTests
{
    private const string DoneRecord = """{"status":"done","mode":"convert","thumbnails":2}""";

    /// <summary>The opening of an oversized record, before the padding.</summary>
    private const string PaddedPrefix = "{\"status\":\"done\",\"padding\":\"";

    /// <summary>Its close.</summary>
    private const string PaddedSuffix = "\"}";

    [AzuriteFact]
    public async Task A_job_record_that_is_there_comes_back_byte_for_byte()
    {
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithRecordAsync(DoneRecord);

        byte[]? read = await Store(job).ReadStatusAsync(job.JobId, CancellationToken.None);

        read.ShouldNotBeNull();
        Encoding.UTF8.GetString(read).ShouldBe(DoneRecord);
    }

    [AzuriteFact]
    public async Task A_job_record_that_is_not_there_is_null_and_not_an_exception()
    {
        // The ordinary case, twice over: it is what a queued job looks like and what a job whose
        // 60-minute TTL has passed looks like. FS-16 §3.2 answers both from this null.
        await using AzuriteJob job = await AzuriteJob.StartAsync();

        (await Store(job).ReadStatusAsync(job.JobId, CancellationToken.None)).ShouldBeNull();
    }

    [AzuriteFact]
    public async Task An_upload_that_is_there_is_true_and_its_content_is_never_read()
    {
        // Existence, not content: the upload is a caller's workbook, and FS-16 §3.2 asks only
        // whether the job was ever accepted. The bytes below are not a workbook, and the read must
        // not care — a store that opened them would fail here rather than in front of a visitor.
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithUploadAsync(0x00, 0x01, 0x02);

        (await Store(job).UploadExistsAsync(job.JobId, CancellationToken.None)).ShouldBeTrue();
    }

    [AzuriteFact]
    public async Task An_upload_that_is_not_there_is_false_and_not_an_exception()
    {
        await using AzuriteJob job = await AzuriteJob.StartAsync();

        (await Store(job).UploadExistsAsync(job.JobId, CancellationToken.None)).ShouldBeFalse();
    }

    [AzuriteFact]
    public async Task One_jobs_blobs_are_invisible_to_another_jobs_reads()
    {
        // The prefix is the isolation, and it is built by string concatenation (JobBlobs) — safe
        // only because JobId.IsWellFormed has already refused a '/' and a '..'. Asserted against a
        // real container rather than a dictionary whose keys could not have collided anyway.
        await using AzuriteJob mine = await AzuriteJob.StartAsync();
        await mine.WithRecordAsync(DoneRecord);
        await mine.WithUploadAsync(0x01);

        await using AzuriteJob theirs = await AzuriteJob.StartAsync();

        (await Store(theirs).ReadStatusAsync(theirs.JobId, CancellationToken.None)).ShouldBeNull();
        (await Store(theirs).UploadExistsAsync(theirs.JobId, CancellationToken.None)).ShouldBeFalse();
    }

    [AzuriteFact]
    public async Task An_empty_job_record_is_read_back_as_a_fault_and_never_as_absence()
    {
        // Measured rather than assumed, because the read asks for a byte range and a zero-length
        // blob is the one length no range can satisfy. Whichever way a service answers that — an
        // empty body or a 416 — the ONE outcome that would be wrong is `null`, which the resolver
        // reads as "no such job" and answers 404 for a job that exists.
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithRecordAsync(string.Empty);

        byte[]? read = null;
        Exception? thrown = await Record.ExceptionAsync(
            async () => read = await Store(job).ReadStatusAsync(job.JobId, CancellationToken.None));

        if (thrown is null)
        {
            read.ShouldNotBeNull("an empty job record must not read back as a missing one");
            read.ShouldBeEmpty();
        }
        else
        {
            thrown.ShouldBeOfType<RequestFailedException>().Status.ShouldBe(416);
        }
    }

    [AzuriteFact]
    public async Task A_job_record_over_the_bound_is_refused_rather_than_truncated()
    {
        // A truncated record would be invalid JSON and would surface as "the worker wrote something
        // this API cannot read", which is the wrong sentence about the wrong component. The read
        // asks for one byte more than the bound so that the edge is detectable at all.
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithRecordAsync(Padded(BlobJobStore.MaxRecordBytes + 1));

        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            async () => await Store(job).ReadStatusAsync(job.JobId, CancellationToken.None));

        thrown.Message.ShouldContain(
            BlobJobStore.MaxRecordBytes.ToString(CultureInfo.InvariantCulture),
            Case.Sensitive);
    }

    [AzuriteFact]
    public async Task A_record_exactly_at_the_bound_is_still_read()
    {
        // The other side of the same edge: the bound is inclusive, so a record of exactly
        // MaxRecordBytes is a record and not a fault.
        await using AzuriteJob job = await AzuriteJob.StartAsync();
        await job.WithRecordAsync(Padded(BlobJobStore.MaxRecordBytes));

        byte[]? read = await Store(job).ReadStatusAsync(job.JobId, CancellationToken.None);

        read.ShouldNotBeNull();
        read.Length.ShouldBe(BlobJobStore.MaxRecordBytes);
    }

    [AzuriteFact]
    public async Task A_container_that_does_not_exist_answers_a_404_that_is_not_blob_not_found()
    {
        // The measurement the whole 404-versus-500 decision rests on. Both cases are 404s and they
        // mean opposite things: a missing BLOB is the answer, a missing CONTAINER is a storage
        // account nobody seeded. Only the x-ms-error-code tells them apart, so this asks a real
        // service what it sends — and then asks BlobJobStore what it makes of it.
        //
        // Out of band with a raw client rather than through the store, because the store's
        // container names are production's: making one of them missing would mean deleting a
        // container a parallel test class is reading.
        await using AzuriteJob job = await AzuriteJob.StartAsync();

        BlobContainerClient absent = job.Container(
            "results-absent-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

        RequestFailedException thrown = await Should.ThrowAsync<RequestFailedException>(
            async () => await absent.GetBlobClient(JobBlobs.Status(job.JobId)).GetPropertiesAsync());

        thrown.Status.ShouldBe(404);
        thrown.ErrorCode.ShouldBe(BlobErrorCode.ContainerNotFound.ToString());
        BlobJobStore.IsBlobMissing(thrown).ShouldBeFalse(
            "a container this service cannot reach is a 500 and never a 404 — IJobStore says so");
    }

    [AzuriteFact]
    public async Task A_missing_blob_answers_the_error_code_the_store_swallows()
    {
        // The other half of the pair, and the one that would silently break the `queued` case: the
        // upload read asks for PROPERTIES, and a properties 404 carrying no code at all would stop
        // being absence and start being a 500 for every job that has not finished.
        await using AzuriteJob job = await AzuriteJob.StartAsync();

        RequestFailedException thrown = await Should.ThrowAsync<RequestFailedException>(
            async () => await job.Container(JobBlobs.UploadsContainer)
                .GetBlobClient(JobBlobs.Upload(job.JobId))
                .GetPropertiesAsync());

        thrown.Status.ShouldBe(404);
        thrown.ErrorCode.ShouldBe(BlobErrorCode.BlobNotFound.ToString());
        BlobJobStore.IsBlobMissing(thrown).ShouldBeTrue();
    }

    [Theory]
    [InlineData(404, "ContainerNotFound", false)]
    [InlineData(404, "BlobNotFound", true)]
    [InlineData(404, null, false)]
    [InlineData(403, "AuthorizationPermissionMismatch", false)]
    [InlineData(503, "ServerBusy", false)]
    [InlineData(409, "BlobNotFound", false)]
    public void Only_a_404_blob_not_found_is_absence(int status, string? errorCode, bool absent)
    {
        // No emulator: the discrimination itself, including the cases a running service will not
        // produce on demand. The 409 row is why the status is checked as well as the code — a
        // future error reusing the spelling on another status must not widen the arm.
        BlobJobStore.IsBlobMissing(new RequestFailedException(status, "measured", errorCode, null))
            .ShouldBe(absent);
    }

    /// <summary>A syntactically valid record of exactly <paramref name="bytes"/> ASCII bytes.</summary>
    private static string Padded(int bytes) =>
        PaddedPrefix + new string('x', bytes - PaddedPrefix.Length - PaddedSuffix.Length) + PaddedSuffix;

    private static BlobJobStore Store(AzuriteJob job) => new(job.Service);
}
