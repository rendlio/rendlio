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
    // ROUND 1 [High]. Every one of these passed the container check on its first segment and then read
    // a different container, because Uri resolves dot segments once the blob name is in the request
    // URI. Measured end to end against a real service in AzureStorageRoundTripTests; these are the
    // same shapes at the level the contract lives at.
    [InlineData("uploads/../private/x/secret.bin")]
    [InlineData("results/../private/x/secret.bin")]
    [InlineData("uploads/../../private/x/secret.bin")]
    [InlineData("uploads/./../results/x")]
    [InlineData("uploads/x/../../private/x")]
    [InlineData("uploads//../private/x")]         // an EMPTY segment, which also escaped
    [InlineData("uploads/x#/../../private/x")]    // a '#' does not stop the dot segments after it
    [InlineData("uploads/x?/../../private/x")]    // nor does a '?' — neither was in the review
    [InlineData("uploads/./x/in.xlsx")]           // a bare '.' segment, refused with the rest
    [InlineData("uploads/x//in.xlsx")]            // an empty segment on its own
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
    [InlineData("uploads/9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/in.xlsx")]
    [InlineData("results/9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/status.json")]
    [InlineData("results/9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/out.pdf")]
    [InlineData("results/9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/report.json")]
    [InlineData("results/9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/thumb-1.png")]
    [InlineData("results/9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/thumb-12.png")]
    public void Given_every_path_this_contract_actually_produces_When_it_is_split_Then_it_is_accepted(string path)
    {
        // The positive direction, and it is not decoration: round 1's fix replaced "refuse dot segments"
        // with an allow-list, and an allow-list's failure mode is being too TIGHT. These are every name
        // FS-16 §5/§6 produces across B2-04, B2-04b and B2-05 — the input, the status document, and the
        // three artefact kinds step 6 uploads. If a later tightening of IsLegalSegment breaks one of
        // them, it breaks here rather than on a job.
        (string container, string name) = AzureJobBlobStore.Split(path);

        AzureJobBlobStore.Containers.ShouldContain(container);
        path.ShouldBe($"{container}/{name}");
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
