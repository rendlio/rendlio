using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Rendlio.Playground.Worker.Storage;

/// <summary>
/// The <see cref="IJobBlobStore"/> the deployed worker runs on: the FS-16 §6 <c>uploads</c> and
/// <c>results</c> containers, on one account.
/// </summary>
/// <remarks>
/// <para><b>The first path segment is the container.</b> FS-16 §6 defines two containers and §4 puts
/// <c>"inputBlob": "uploads/9f3c2d84-.../in.xlsx"</c> on the wire, so <c>uploads</c> is a container
/// and <c>{jobId}/in.xlsx</c> is the blob inside it — which is exactly where the API's own
/// <c>BlobUploadStore</c> writes it. <see cref="Split"/> is that reading, in one place.</para>
/// <para><b>Only the two containers FS-16 §6 names are reachable.</b> An <c>inputBlob</c> arrives on
/// an untrusted queue message and is otherwise unconstrained (<see cref="Jobs.JobMessageParser"/>
/// checks only that it is present), so without this guard anything that could write the queue could
/// point the worker at any container the app's identity can read — and have the conversion publish
/// what it found. The closed set is not invented policy: it is §6's container list, and a path naming
/// a third container is not one this contract produces.</para>
/// <para><b>The container check alone does NOT deliver that, and review round 1 proved it.</b> Naming
/// the container from the first segment and leaving the rest alone is escapable with a <c>..</c>, which
/// <see cref="Uri"/> resolves once the name is in the request URI. <see cref="Split"/> therefore
/// validates the blob name against a positive shape as well; its remarks carry the measurement,
/// including the two escaping shapes the review itself did not name.</para>
/// <para><b>Directionality is deliberately NOT enforced</b> — download is not restricted to
/// <c>uploads</c>, nor writes to <c>results</c>. Both containers are job-scoped playground storage,
/// so the reachability question is settled by the paragraph above, and the port's own contract
/// (<see cref="IJobBlobStore"/>) does not promise which verb touches which container: B2-05's
/// artefact uploads land in <c>results</c> through <see cref="Outputs.IJobOutputs"/>, and pinning the
/// pairing here would be this adapter deciding that on their behalf.</para>
/// <para><b>No key, in the deployed shape.</b> The service client is built by
/// <see cref="StorageClients"/> from whichever of the two connection shapes
/// <see cref="WorkerSettings"/> allowed to boot — an account NAME plus the app's managed identity in
/// Azure, Azurite in the developer loop — so there is no branch in which a production storage key
/// exists.</para>
/// <para><b>Create-if-absent is on the write path only.</b> The worker is the FIRST writer to
/// <c>results</c> — the API creates <c>uploads</c> and nothing creates <c>results</c> — so without it
/// every job's step 1 fails against a fresh account. The download path deliberately does not create:
/// a container that has to be created before the input can be read does not contain the input, and
/// creating it would turn a missing upload into an empty file the CLI then reports as invalid input.
/// </para>
/// <para><b>The containers are created private, explicitly.</b>
/// <c>CreateIfNotExistsAsync</c> already defaults to <see cref="PublicAccessType.None"/> and this
/// passes it anyway: FS-16 §6 puts both containers behind "no anonymous access; access only via
/// per-job read-only 1h SAS", so private is a requirement of the container rather than a default it
/// happens to inherit, and a future SDK default cannot quietly widen it.</para>
/// <para><b>The create-if-absent is shared and carries no caller's cancellation</b>, the same shape
/// as the API's <c>BlobUploadStore</c>: the first caller starts the create every concurrent caller
/// then awaits, each applies its own token to its own wait, and a failed create is not remembered so
/// one transient 503 does not take the service out for the life of the process.</para>
/// </remarks>
internal sealed class AzureJobBlobStore : IJobBlobStore
{
    /// <summary>
    /// The content type every document this port writes is stored with.
    /// </summary>
    /// <remarks>
    /// <b>A property of the port, not of the path.</b> <see cref="IJobBlobStore.WriteAsync"/> writes
    /// the job's status document and nothing else (FS-16 §5 steps 1 and 6), so the type is stated once
    /// rather than guessed from an extension — the day this port carries something else, its own
    /// contract is what changes. FS-16 names no content type for <c>status.json</c>; this is the lane's
    /// choice, and it is the consequential one, because §6 has the browser fetching the document over
    /// a read-only SAS and a blob stored as <c>application/octet-stream</c> is offered as a download
    /// rather than parsed.
    /// </remarks>
    internal const string StatusContentType = "application/json";

    /// <summary>The FS-16 §6 container the API writes an upload into.</summary>
    internal const string UploadsContainer = "uploads";

    /// <summary>The FS-16 §6 container this worker writes its output into.</summary>
    internal const string ResultsContainer = "results";

    /// <summary>The two containers of FS-16 §6, and the only two any path here may name.</summary>
    internal static readonly IReadOnlyList<string> Containers = [UploadsContainer, ResultsContainer];

    private readonly BlobServiceClient _service;
    private readonly Dictionary<string, Task<BlobContainerClient>> _ensured = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>Binds the store to one account.</summary>
    /// <param name="service">The service client, built by <see cref="StorageClients.Blobs"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="service"/> is <see langword="null"/>.</exception>
    internal AzureJobBlobStore(BlobServiceClient service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
    }

    /// <summary>Splits a full blob path into the container and the blob inside it.</summary>
    /// <remarks>
    /// <para>Accepts <c>{container}/{name}</c> where the container is one of <see cref="Containers"/>
    /// and every <c>/</c>-separated segment of the name matches <see cref="IsLegalSegment"/>. Blob
    /// Storage allows <c>/</c> in a blob name and FS-16 §6 uses it as a job prefix, so
    /// <c>results/{jobId}/status.json</c> splits into <c>results</c> and <c>{jobId}/status.json</c>.
    /// </para>
    /// <para><b>The closed container set is not on its own enough, and the previous version of this
    /// remark claimed otherwise.</b> It said "there is no container-relative syntax to escape with" —
    /// there is, and it is <c>..</c>. A blob name is joined into the request URI and
    /// <see cref="Uri"/> resolves dot segments, so <c>uploads/../private/x</c> passed the container
    /// check on its first segment and then read <c>private</c>. That is the review round 1 [High], and
    /// it is measured in
    /// <c>AzureStorageRoundTripTests.Given_a_hostile_input_blob_…</c> against a real service.</para>
    /// <para><b>Why a POSITIVE shape rather than a refusal of <c>.</c> and <c>..</c>.</b> Enumerating
    /// dangerous constructs is precisely how this was missed the first time. Re-measuring the
    /// neighbourhood found <b>seven</b> escaping shapes, not the five the review named:
    /// <c>uploads/x#/../../other/s</c> and <c>uploads/x?/../../other/s</c> also escape — a <c>#</c> or
    /// <c>?</c> earlier in the name does not stop the dot segments after it — and so does the empty
    /// segment in <c>uploads//../other/s</c>. Meanwhile <c>%2e%2e</c>, <c>..%2f</c> and <c>..\</c> never
    /// escaped at all, because the SDK percent-escapes them. A blocklist has to be right about every
    /// one of those; an allow-list only has to admit what FS-16 actually produces, which is a job id
    /// and a fixed file name. So the day the SDK's escaping changes, this does not become a hole.</para>
    /// <para>The cost is stated so nobody has to discover it: a blob name outside
    /// <see cref="IsLegalSegment"/> is refused at run time rather than at compile time. Every name this
    /// contract produces is a GUID segment plus one of <c>in.xlsx</c>, <c>status.json</c>,
    /// <c>out.pdf</c>, <c>report.json</c>, <c>thumb-N.png</c>; a future one that needs a character
    /// outside that class changes this method, deliberately, with a row.</para>
    /// </remarks>
    /// <param name="blobPath">A full blob path, as FS-16 §4/§5 spell them.</param>
    /// <returns>The container name and the blob name within it.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="blobPath"/> is null or blank, has no blob name, names a container FS-16 §6 does
    /// not define, or has a blob-name segment that is empty, a dot segment, or outside
    /// <see cref="IsLegalSegment"/>.
    /// </exception>
    internal static (string Container, string Name) Split(string blobPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blobPath);

        int separator = blobPath.IndexOf('/', StringComparison.Ordinal);
        string container = separator < 0 ? string.Empty : blobPath[..separator];
        string name = separator < 0 ? string.Empty : blobPath[(separator + 1)..];

        if (name.Length == 0 || !Containers.Contains(container, StringComparer.Ordinal) || !IsLegalName(name))
        {
            // The path is NOT echoed. A blob path is content-adjacent — it carries a job id, and on a
            // hostile message it carries whatever the sender chose — and the FS-16 logging rule keeps
            // both out of anything this worker produces (JobMessageParser makes the same call).
            throw new ArgumentException(
                "a job blob path must be '<container>/<name>' naming one of the FS-16 §6 containers ("
                + string.Join(", ", Containers)
                + "), whose name is made of '/'-separated segments of letters, digits, '.', '-' and '_'"
                + " — no empty segment and no '.' or '..', which resolve out of the container; the path"
                + " itself is not repeated here because it is content-adjacent",
                nameof(blobPath));
        }

        return (container, name);
    }

    /// <summary>Whether every <c>/</c>-separated segment of a blob name is legal.</summary>
    /// <remarks>
    /// Split on <c>/</c> with no <see cref="StringSplitOptions.RemoveEmptyEntries"/>, deliberately: an
    /// empty segment is one of the shapes that escaped (<c>uploads//../other/s</c>), so it has to be
    /// seen rather than skipped.
    /// </remarks>
    private static bool IsLegalName(string name)
    {
        foreach (Range segment in name.AsSpan().Split('/'))
        {
            if (!IsLegalSegment(name.AsSpan()[segment]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// One segment of a blob name: non-empty, not a dot segment, and letters, digits, <c>.</c>,
    /// <c>-</c> and <c>_</c> only.
    /// </summary>
    /// <remarks>
    /// ASCII only — <see cref="char.IsAsciiLetterOrDigit"/> rather than <c>char.IsLetterOrDigit</c>
    /// — because a Unicode name would be percent-escaped on the wire and normalisation forms would then
    /// decide whether two paths are one, which is not a question a job id needs to raise.
    /// </remarks>
    private static bool IsLegalSegment(ReadOnlySpan<char> segment)
    {
        if (segment.IsEmpty || segment is "." or "..")
        {
            return false;
        }

        foreach (char character in segment)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public async Task DownloadAsync(string blobPath, string destinationPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        (string container, string name) = Split(blobPath);

        await _service.GetBlobContainerClient(container)
            .GetBlobClient(name)

            // To the path the caller chose, which is always {workRoot}/{jobId}/in.xlsx: the local name
            // is never derived from the blob's, so the submitter's filename cannot arrive here.
            .DownloadToAsync(destinationPath, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task WriteAsync(string blobPath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        (string container, string name) = Split(blobPath);

        BlobContainerClient client = await ContainerAsync(container, cancellationToken).ConfigureAwait(false);

        await client.GetBlobClient(name)
            .UploadAsync(
                BinaryData.FromBytes(content),
                new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders { ContentType = StatusContentType },

                    // No Conditions, so this overwrites — which is the port's contract: a job writes
                    // `running` and then exactly one terminal document to the same path, and the
                    // browser polling it (FS-16 §3.2) must see the latest. The opposite of the API's
                    // upload, which sends If-None-Match:* because a collision there is a lost job.
                },
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UploadAsync(string blobPath, string sourcePath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        (string container, string name) = Split(blobPath);

        BlobContainerClient client = await ContainerAsync(container, cancellationToken).ConfigureAwait(false);

        // A path and not a byte array, for the reason the port's contract gives: an out.pdf is the
        // largest thing this service handles and the container's tmpfs is 512 MiB. Overwrite, as for
        // WriteAsync — a redelivered job re-uploads the same artefacts to the same paths and the
        // second run's are the ones to keep.
        //
        // No content type, deliberately, and it is NOT the same call as StatusContentType above:
        // that one is a property of a port that writes one kind of document, and this member carries
        // three (out.pdf, report.json, the thumbnails). FS-16 names a type for none of them and no
        // row pins one, so stating one here would be this adapter deciding the policy on the owning
        // item's behalf. What that policy should be is open — see the note in the README's test
        // section.
        await client.GetBlobClient(name)
            .UploadAsync(sourcePath, overwrite: true, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>One container, with the create-if-absent done once per container for the process.</summary>
    private async ValueTask<BlobContainerClient> ContainerAsync(string container, CancellationToken cancellationToken)
    {
        Task<BlobContainerClient> ensure;
        lock (_gate)
        {
            if (!_ensured.TryGetValue(container, out Task<BlobContainerClient>? started))
            {
                started = EnsureAsync(container);
                _ensured[container] = started;
            }

            ensure = started;
        }

        try
        {
            // The caller's token is applied to the wait, not to the shared work: one caller giving up
            // must not fail the create every other caller is waiting on.
            return await ensure.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch when (ensure.IsFaulted || ensure.IsCanceled)
        {
            lock (_gate)
            {
                if (_ensured.TryGetValue(container, out Task<BlobContainerClient>? current)
                    && ReferenceEquals(current, ensure))
                {
                    _ensured.Remove(container);
                }
            }

            throw;
        }
    }

    private async Task<BlobContainerClient> EnsureAsync(string container)
    {
        BlobContainerClient client = _service.GetBlobContainerClient(container);

        // CancellationToken.None, deliberately: this task is shared, so a token from whichever caller
        // happened to be first would cancel the others' work too.
        await client.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: CancellationToken.None)
            .ConfigureAwait(false);

        return client;
    }
}
