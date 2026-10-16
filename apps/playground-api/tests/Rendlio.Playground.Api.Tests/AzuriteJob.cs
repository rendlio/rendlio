using System.Globalization;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// One job's blobs in a real emulator: the two FS-16 §6 containers, a fresh identifier, and
/// whichever of <c>status.json</c> and <c>in.xlsx</c> the test puts there.
/// </summary>
/// <remarks>
/// <para><b>The container names are production's, unprefixed.</b> They belong to
/// <see cref="JobBlobs"/>, and a fixture that could rename them would let the read tests pass
/// against names the deployed service never opens. Isolation comes from the blob names instead: a
/// job identifier is a fresh GUID, so two runs on one machine — and a developer's own local jobs —
/// cannot collide, and each handle removes exactly the blobs it wrote.</para>
/// <para><b>It creates the containers and never deletes them.</b> In Azure they are the ops repo's
/// Bicep seed and <see cref="BlobJobStore"/> deliberately cannot make them; here something has to
/// stand in for that seed. Nothing deletes them afterwards, because by then they may be holding a
/// job a developer started through their own loop five minutes ago.</para>
/// </remarks>
internal sealed class AzuriteJob : IAsyncDisposable
{
    /// <summary>
    /// The create-if-absent for both containers, done once for the process.
    /// </summary>
    /// <remarks>
    /// Once, and not once per handle: the emulator is the slowest thing this suite talks to, and
    /// two extra round trips on every storage test is the difference between a fixture that costs
    /// what it must and one that costs eight times that.
    /// </remarks>
    private static readonly Lazy<Task> Containers =
        new(EnsureContainersAsync, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly List<BlobClient> _written = [];

    private AzuriteJob(BlobServiceClient service, string jobId)
    {
        Service = service;
        JobId = jobId;
    }

    /// <summary>The emulator, at the production API version.</summary>
    internal BlobServiceClient Service { get; }

    /// <summary>This handle's job identifier — a canonical lowercase hyphenated GUID.</summary>
    internal string JobId { get; }

    /// <summary>Opens the two containers and takes a fresh job identifier.</summary>
    /// <returns>The handle.</returns>
    internal static async Task<AzuriteJob> StartAsync()
    {
        await Containers.Value.ConfigureAwait(false);

        return new AzuriteJob(
            AzuriteStorage.Service(),
            Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture));
    }

    /// <summary>Writes <c>results/{jobId}/status.json</c>, verbatim.</summary>
    /// <param name="json">The record's text, exactly as the worker would have written it.</param>
    /// <returns>This handle, for chaining.</returns>
    internal Task<AzuriteJob> WithRecordAsync(string json) =>
        PutAsync(JobBlobs.ResultsContainer, JobBlobs.Status(JobId), BinaryData.FromString(json));

    /// <summary>Writes <c>uploads/{jobId}/in.xlsx</c> — the job was accepted.</summary>
    /// <param name="content">The bytes to put there. The API never reads them.</param>
    /// <returns>This handle, for chaining.</returns>
    internal Task<AzuriteJob> WithUploadAsync(params byte[] content) =>
        PutAsync(JobBlobs.UploadsContainer, JobBlobs.Upload(JobId), BinaryData.FromBytes(content));

    /// <summary>A container client on the emulator, for the reads a test makes out of band.</summary>
    /// <param name="container">The container name.</param>
    /// <returns>The client. Nothing is created.</returns>
    internal BlobContainerClient Container(string container) =>
        Service.GetBlobContainerClient(container);

    /// <summary>Removes every blob this handle wrote.</summary>
    /// <returns>A task that completes once they are gone.</returns>
    public async ValueTask DisposeAsync()
    {
        foreach (BlobClient blob in _written)
        {
            await blob.DeleteIfExistsAsync().ConfigureAwait(false);
        }
    }

    private static async Task EnsureContainersAsync()
    {
        BlobServiceClient service = AzuriteStorage.Service();

        foreach (string container in new[] { JobBlobs.UploadsContainer, JobBlobs.ResultsContainer })
        {
            // Private, explicitly. FS-16 §6 allows "no anonymous access" on both, and passing it
            // rather than relying on the SDK default is what stops a future default from quietly
            // widening the containers these tests then read as if they were private.
            await service.GetBlobContainerClient(container)
                .CreateIfNotExistsAsync(PublicAccessType.None)
                .ConfigureAwait(false);
        }
    }

    private async Task<AzuriteJob> PutAsync(string container, string blobName, BinaryData content)
    {
        BlobClient blob = Service.GetBlobContainerClient(container).GetBlobClient(blobName);
        _written.Add(blob);

        await blob.UploadAsync(content, overwrite: true).ConfigureAwait(false);
        return this;
    }
}
