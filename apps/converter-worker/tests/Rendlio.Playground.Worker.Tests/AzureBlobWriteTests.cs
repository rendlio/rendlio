using System.Globalization;
using System.Text;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The two WRITE members of <see cref="AzureJobBlobStore"/> against real storage, and what an
/// already-cancelled token does to them.
/// </summary>
/// <remarks>
/// <para><b>Why a second storage-backed class.</b> <see cref="AzureStorageRoundTripTests"/> drives the
/// FS-16 §5 ladder end to end, and the whole of what it touches on the blob side is
/// <see cref="AzureJobBlobStore.WriteAsync"/> (the status document) and
/// <see cref="AzureJobBlobStore.DownloadAsync"/> (the input). <c>UploadAsync</c> — step 6's
/// <c>out.pdf</c>, <c>report.json</c> and thumbnails, and the member B2-05's
/// <see cref="Outputs.JobOutputs"/> publishes every artefact through — had no row against a service at
/// all. It is also the member of this adapter written last and by hand, so "a faithful mirror of
/// <c>WriteAsync</c>" was a claim with nothing measuring it.</para>
/// <para><b>And the container guard is asserted on the WRITE path, not only on the read path.</b>
/// Review round 1's [High] is framed as exfiltration, which is a download. The same escape on a write
/// is an OVERWRITE of another lane's blob — a different consequence with a different precondition (the
/// target container must exist, rather than the app's identity being able to read it), and FS-18's
/// another container in the same storage account is reachable by the same app identity.
/// <see cref="BlobPathTests"/> proves <see cref="AzureJobBlobStore.Split"/> refuses those shapes; what
/// these rows prove is that the two write members ASK it before they touch the service — which is not
/// the same statement, and is the one a future member added next to them could quietly fail.</para>
/// <para>Byte arrays rather than text, deliberately: an <c>out.pdf</c> is binary, and a row that
/// compared decoded strings would pass through an encoding round trip the artefact path does not have.
/// </para>
/// </remarks>
[Collection(AzuriteSuite.Name)]
[Trait(AzuriteRows.Name, AzuriteRows.Trait)]
public sealed class AzureBlobWriteTests
{
    /// <summary>
    /// An <c>out.pdf</c> stand-in: a PDF header, a NUL, and two bytes no UTF-8 decoder round-trips.
    /// </summary>
    /// <remarks>
    /// The tail is the point. <c>0xFF 0xFE</c> is not valid UTF-8, so if anything on this path decoded
    /// and re-encoded the artefact the comparison below would fail rather than silently pass on a
    /// replacement character.
    /// </remarks>
    private static readonly byte[] Artefact =
        [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0x0A, 0x00, 0xFF, 0xFE];

    /// <summary>The same artefact, converted a second time. Different length as well as different bytes.</summary>
    private static readonly byte[] Reconverted =
        [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0x0A, 0x01, 0x02, 0x03, 0x04];

    private readonly AzuriteFixture _azurite;

    /// <summary>Creates the fixture-bound rows.</summary>
    /// <param name="azurite">The collection's emulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="azurite"/> is null.</exception>
    public AzureBlobWriteTests(AzuriteFixture azurite)
    {
        ArgumentNullException.ThrowIfNull(azurite);
        _azurite = azurite;
    }

    [Fact]
    public async Task Given_an_artefact_the_CLI_wrote_When_step_6_uploads_it_Then_the_bytes_arrive_byte_for_byte()
    {
        // FS-16 §5 step 6, at the boundary: the CLI wrote a file into the job's tmpfs directory and the
        // worker publishes it at results/{jobId}/out.pdf, where §6's per-job read-only SAS will serve
        // it. Nothing else in this suite has ever asked a real container what UploadAsync stored.
        string jobId = AzuriteFixture.JobId();
        string blobPath = JobStatus.ResultPath(jobId, "out.pdf");
        _azurite.Track(blobPath);

        using var workRoot = TempWorkRoot.Create(nameof(Given_an_artefact_the_CLI_wrote_When_step_6_uploads_it_Then_the_bytes_arrive_byte_for_byte));
        string source = Path.Combine(workRoot.Path, "out.pdf");
        await File.WriteAllBytesAsync(source, Artefact);

        var store = new AzureJobBlobStore(_azurite.Blobs());
        await store.UploadAsync(blobPath, source, CancellationToken.None);

        (byte[] Content, string? ContentType)? stored = await ReadAsync(blobPath);
        stored.ShouldNotBeNull($"nothing was stored at {blobPath}");
        stored.Value.Content.ShouldBe(Artefact);

        // The state of an OPEN decision, pinned so that closing it is a visible edit rather than a
        // silent change of what the browser gets. UploadAsync sets no content type — deliberately, and
        // the adapter says why: it carries three kinds of document where WriteAsync carries one, and
        // FS-16 names a type for none of them. The consequence is measured here rather than reasoned
        // about: the service stores application/octet-stream, so §6's SAS offers out.pdf as a download
        // rather than letting the browser render it inline. That is the whole content of the tier-2
        // item filed against this member; whoever settles it changes this row on purpose.
        stored.Value.ContentType.ShouldBe("application/octet-stream");
    }

    [Fact]
    public async Task Given_a_redelivered_job_When_it_uploads_the_same_artefact_again_Then_the_second_run_is_what_is_kept()
    {
        // The overwrite contract IJobBlobStore.UploadAsync states, and the reason it is not
        // if-none-match: FS-16 §4 redelivers a message whose lease expired, so the same job converts
        // twice and re-publishes to the same paths. A second write that failed — or that appended —
        // would leave the submitter with the first run's artefact behind a status document describing
        // the second's.
        string jobId = AzuriteFixture.JobId();
        string blobPath = JobStatus.ResultPath(jobId, "report.json");
        _azurite.Track(blobPath);

        using var workRoot = TempWorkRoot.Create(nameof(Given_a_redelivered_job_When_it_uploads_the_same_artefact_again_Then_the_second_run_is_what_is_kept));
        string first = Path.Combine(workRoot.Path, "first.bin");
        string second = Path.Combine(workRoot.Path, "second.bin");
        await File.WriteAllBytesAsync(first, Artefact);
        await File.WriteAllBytesAsync(second, Reconverted);

        var store = new AzureJobBlobStore(_azurite.Blobs());
        await store.UploadAsync(blobPath, first, CancellationToken.None);
        await store.UploadAsync(blobPath, second, CancellationToken.None);

        (byte[] Content, string? ContentType)? stored = await ReadAsync(blobPath);
        stored.ShouldNotBeNull();

        // Not merely "different from the first": the exact second payload, so a truncating or appending
        // overwrite is red too.
        stored.Value.Content.ShouldBe(Reconverted);
    }

    [Theory]
    [InlineData("results/../{0}/canary.txt")]
    [InlineData("uploads/../{0}/canary.txt")]
    [InlineData("results/./../{0}/canary.txt")]
    [InlineData("results/x/../../{0}/canary.txt")]
    public async Task Given_a_hostile_result_path_When_either_write_member_is_called_Then_a_blob_outside_the_two_containers_is_never_touched(
        string shape)
    {
        // The write direction of review round 1's [High]. A blob name is joined into the request URI and
        // System.Uri resolves dot segments, so before the fix `results/../<other>/canary.txt` passed the
        // closed-set check on its first segment and then addressed <other> — and on THIS path that is an
        // overwrite of a blob in a container this worker has no business writing to, not a read.
        //
        // The precondition is different from the download row's and is set up here: an escaping write
        // only lands if the target container already exists, so the canary container is created rather
        // than assumed. Both members are driven, because the guard lives in Split and each member has to
        // call it — WriteAsync and UploadAsync are separate call sites and a third would be too.
        const string Outside = "b204b-writeguard";
        byte[] canary = Encoding.UTF8.GetBytes("the canary is intact; the write guard held");

        string path = string.Format(CultureInfo.InvariantCulture, shape, Outside);

        BlobContainerClient outside = _azurite.Blobs().GetBlobContainerClient(Outside);
        await outside.CreateIfNotExistsAsync(PublicAccessType.None);
        await outside.GetBlobClient("canary.txt")
            .UploadAsync(BinaryData.FromBytes(canary), overwrite: true);

        using var workRoot = TempWorkRoot.Create(nameof(Given_a_hostile_result_path_When_either_write_member_is_called_Then_a_blob_outside_the_two_containers_is_never_touched));
        string source = Path.Combine(workRoot.Path, "artefact.bin");
        await File.WriteAllBytesAsync(source, Artefact);

        var store = new AzureJobBlobStore(_azurite.Blobs());

        try
        {
            // The tight contract, and it is tight on purpose here where BlobPathTests' equivalent rows
            // are: every shape above is a dot segment, which Split refuses outright, so unlike the
            // download theory there is no "or the SDK escaped it" branch to allow for. An
            // ArgumentException means the request was never made.
            ArgumentException write = await Should.ThrowAsync<ArgumentException>(
                async () => await store.WriteAsync(path, Artefact, CancellationToken.None));
            write.ParamName.ShouldBe("blobPath");
            write.Message.ShouldNotContain(Outside);

            ArgumentException upload = await Should.ThrowAsync<ArgumentException>(
                async () => await store.UploadAsync(path, source, CancellationToken.None));
            upload.ParamName.ShouldBe("blobPath");
            upload.Message.ShouldNotContain(Outside);

            // And the service agrees, which is the assertion that would survive the guard moving: the
            // canary is byte-identical and it is still the only blob in there, so nothing landed under
            // a name this row did not think to check.
            BlobDownloadResult stored = await outside.GetBlobClient("canary.txt").DownloadContentAsync();
            stored.Content.ToArray().ShouldBe(canary, $"'{shape}' overwrote a blob outside the FS-16 §6 containers");

            List<string> blobs = [];
            await foreach (BlobItem item in outside.GetBlobsAsync())
            {
                blobs.Add(item.Name);
            }

            blobs.ShouldBe(["canary.txt"], $"'{shape}' created a blob outside the FS-16 §6 containers");
        }
        finally
        {
            await outside.DeleteIfExistsAsync();
        }
    }

    [Fact]
    public async Task Given_an_already_cancelled_token_When_either_write_member_is_called_Then_it_throws_and_stores_nothing()
    {
        // JobRunner hands its stoppingToken to every one of these, and ConversionWorker cancels it on
        // shutdown — an ACA revision being replaced mid-job, which FS-16 §4 covers by letting the
        // message's visibility timeout redeliver it. What must not happen is a half-written result: a
        // status document or an artefact that lands anyway, after the worker was told to stop, is a
        // published answer for a job the next replica is about to run again.
        string jobId = AzuriteFixture.JobId();
        string statusPath = JobStatus.BlobPath(jobId);
        string artefactPath = JobStatus.ResultPath(jobId, "out.pdf");
        _azurite.Track(statusPath);
        _azurite.Track(artefactPath);

        using var workRoot = TempWorkRoot.Create(nameof(Given_an_already_cancelled_token_When_either_write_member_is_called_Then_it_throws_and_stores_nothing));
        string source = Path.Combine(workRoot.Path, "out.pdf");
        await File.WriteAllBytesAsync(source, Artefact);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var store = new AzureJobBlobStore(_azurite.Blobs());

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await store.WriteAsync(statusPath, Artefact, cancelled.Token));

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await store.UploadAsync(artefactPath, source, cancelled.Token));

        (await ReadAsync(statusPath)).ShouldBeNull("a cancelled write stored a status document anyway");
        (await ReadAsync(artefactPath)).ShouldBeNull("a cancelled upload stored an artefact anyway");
    }

    [Fact]
    public async Task Given_a_caller_that_gave_up_When_the_next_job_writes_Then_the_shared_container_create_still_serves_it()
    {
        // The claim in AzureJobBlobStore.ContainerAsync's remarks, made checkable: "the caller's token is
        // applied to the wait, not to the shared work: one caller giving up must not fail the create
        // every other caller is waiting on." The create-if-absent is memoised per container for the life
        // of the process, so getting this wrong takes a whole replica's blob writes out the first time
        // one job is cancelled during startup — and works in every row that never cancels.
        //
        // WHAT THIS ROW CATCHES, MEASURED RATHER THAN CLAIMED. Two mechanisms deliver that promise, and
        // it bites on the PAIR rather than on either alone:
        //   (a) EnsureAsync starts the create with CancellationToken.None;
        //   (b) ContainerAsync evicts a create that faulted or cancelled, so the next caller starts one.
        // Mutating (a) alone — handing EnsureAsync the caller's token — leaves this row GREEN, because
        // (b) then rescues the second caller by starting a fresh create. Mutating both (the token, plus
        // `||` to `&&` in the catch filter, which never evicts) makes it red. So this is a row about the
        // property, not about either mechanism, and a reader should not expect it to localise a break.
        string jobId = AzuriteFixture.JobId();
        string blobPath = JobStatus.BlobPath(jobId);
        _azurite.Track(blobPath);

        // A store with nothing memoised yet, so the cancelled call is the one that starts the create.
        var store = new AzureJobBlobStore(_azurite.Blobs());

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await store.WriteAsync(blobPath, Artefact, cancelled.Token));

        // Same store instance, same container, a live token. This is the second caller.
        await store.WriteAsync(blobPath, Reconverted, CancellationToken.None);

        (byte[] Content, string? ContentType)? stored = await ReadAsync(blobPath);
        stored.ShouldNotBeNull("the cancelled caller poisoned the shared container create");
        stored.Value.Content.ShouldBe(Reconverted);
        stored.Value.ContentType.ShouldBe(AzureJobBlobStore.StatusContentType);
    }

    /// <summary>Reads a blob's bytes and content type, or <see langword="null"/> when it is not there.</summary>
    /// <remarks>
    /// <see cref="AzuriteFixture.ReadAsync"/> hands back text, which is right for a status document and
    /// wrong for an artefact — see the type's remarks on why these rows compare bytes.
    /// </remarks>
    private async Task<(byte[] Content, string? ContentType)?> ReadAsync(string blobPath)
    {
        (string container, string name) = AzureJobBlobStore.Split(blobPath);
        BlobClient client = _azurite.Blobs().GetBlobContainerClient(container).GetBlobClient(name);

        try
        {
            BlobDownloadResult downloaded = await client.DownloadContentAsync();
            return (downloaded.Content.ToArray(), downloaded.Details.ContentType);
        }
        catch (RequestFailedException failure) when (failure.Status == 404)
        {
            return null;
        }
    }
}
