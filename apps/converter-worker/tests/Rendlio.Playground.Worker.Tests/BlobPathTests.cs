using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// How <see cref="AzureJobBlobStore"/> reads a full blob path — the one piece of the adapter that is
/// pure arithmetic, and the piece a hostile message reaches first.
/// </summary>
/// <remarks>
/// Hermetic, deliberately: this is the guard that decides which containers the worker can be pointed
/// at, and it should be checkable on every push rather than only when a Docker daemon is around.
/// </remarks>
public sealed class BlobPathTests
{
    [Fact]
    public void Given_the_status_document_path_the_worker_composes_When_it_is_split_Then_results_is_the_container()
    {
        // FS-16 §6 has two containers and §5 spells results/{jobId}/status.json, so the first segment
        // is the container and the job prefix stays part of the blob name. That reading is the whole
        // reason the API's upload — container `uploads`, blob `{jobId}/in.xlsx` — is findable from here.
        (string container, string name) = AzureJobBlobStore.Split(JobStatus.BlobPath(JobMessages.JobId));

        container.ShouldBe(AzureJobBlobStore.ResultsContainer);
        name.ShouldBe($"{JobMessages.JobId}/{JobStatus.StatusBlobName}");
    }

    [Fact]
    public void Given_the_input_blob_FS16_section_4_quotes_When_it_is_split_Then_uploads_is_the_container()
    {
        // FS-16 §4's own example value: "inputBlob": "uploads/9f3c2d84-.../in.xlsx".
        (string container, string name) = AzureJobBlobStore.Split(JobMessages.InputBlob(JobMessages.JobId));

        container.ShouldBe(AzureJobBlobStore.UploadsContainer);
        name.ShouldBe($"{JobMessages.JobId}/{JobMessage.InputFileName}");
    }

    [Theory]
    [InlineData("private/x/secret.bin")]          // another container in the same storage account
    [InlineData("$logs/x")]                       // the account's own analytics container
    [InlineData("Uploads/x/in.xlsx")]             // case matters: container names are lower-case
    [InlineData("uploadsx/x/in.xlsx")]            // a near miss, refused like any other name
    [InlineData("in.xlsx")]                       // no container at all
    [InlineData("uploads/")]                      // a container and no blob
    [InlineData("/x/in.xlsx")]                    // an empty container name
    public void Given_a_path_outside_the_FS16_section_6_containers_When_it_is_split_Then_it_is_refused(string path)
    {
        // An inputBlob arrives on an untrusted queue message and JobMessageParser constrains it only to
        // be non-empty, so this closed set is what stops anything that can write the queue from
        // pointing the worker at any container the app's identity can read — and having the conversion
        // publish what it found. The set is not invented policy: it is FS-16 §6's container list.
        ArgumentException failure = Should.Throw<ArgumentException>(() => AzureJobBlobStore.Split(path));

        // Never the path. It is content-adjacent, and on a hostile message it is whatever the sender
        // chose — the same call JobMessageParser makes about echoing one.
        failure.Message.ShouldNotContain(path);
        failure.ParamName.ShouldBe("blobPath");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Given_no_path_at_all_When_it_is_split_Then_it_is_refused(string? path)
    {
        Should.Throw<ArgumentException>(() => AzureJobBlobStore.Split(path!));
    }

    [Fact]
    public void Given_the_two_containers_FS16_section_6_defines_When_the_closed_set_is_read_Then_it_is_those_two_and_no_more()
    {
        // A third entry here widens what an untrusted message can reach, so it is worth a row of its
        // own: adding one is a decision about the worker's blast radius, not a tidy-up.
        AzureJobBlobStore.Containers.ShouldBe(
            [AzureJobBlobStore.UploadsContainer, AzureJobBlobStore.ResultsContainer],
            ignoreOrder: false);
    }
}
