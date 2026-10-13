using System.Reflection;
using System.Text.Json;

namespace Rendlio.Playground.Api.Samples;

/// <summary>
/// The FS-16 §3.3 sample gallery, read once from the embedded document and resolved against the
/// configured asset base.
/// </summary>
/// <remarks>
/// <para>§3.3 calls this "a static JSON document" and that is what it stays: the response is built
/// once at startup and handed out unchanged, with no Turnstile, no rate limit beyond Cloudflare's
/// defaults, no queue and no storage call. The one thing the committed document does not carry is
/// the assets' origin — see <see cref="PlaygroundSettings.SamplesBaseUrl"/> — so loading it means
/// composing each path onto that base.</para>
/// <para>Loading fails the boot rather than the request. The gallery is what the site falls back to
/// when the kill switch is on (PLAY-40), so it has to be the surface least able to break at run
/// time; a malformed document is a build-and-deploy mistake and belongs in the startup log.</para>
/// </remarks>
internal static class SampleGallery
{
    /// <summary>
    /// The embedded document's resource name, pinned in the project file so moving the file cannot
    /// silently rename what is looked up here.
    /// </summary>
    internal const string ResourceName = "Rendlio.Playground.Api.Samples.samples.v1.json";

    /// <summary>The reader's options: camelCase, matching the document and the wire.</summary>
    private static readonly JsonSerializerOptions DocumentOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Reads the embedded gallery and resolves its asset paths.</summary>
    /// <param name="assetBase">The absolute base to resolve paths against; must end in <c>/</c>.</param>
    /// <returns>The response <c>GET /v1/samples</c> serves.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="assetBase"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The embedded document is missing or malformed.</exception>
    internal static SampleGalleryResponse Load(Uri assetBase)
    {
        ArgumentNullException.ThrowIfNull(assetBase);

        return Parse(ReadEmbeddedDocument(), assetBase);
    }

    /// <summary>Parses a gallery document and resolves its asset paths.</summary>
    /// <param name="document">The document's JSON text.</param>
    /// <param name="assetBase">The absolute base to resolve paths against; must end in <c>/</c>.</param>
    /// <returns>The response <c>GET /v1/samples</c> would serve for that document.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The document is malformed.</exception>
    internal static SampleGalleryResponse Parse(string document, Uri assetBase)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(assetBase);

        SampleDocument? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<SampleDocument>(document, DocumentOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                "the sample gallery document is not valid JSON", exception);
        }

        IReadOnlyList<SampleEntry>? entries = parsed?.Samples;
        if (entries is null || entries.Count == 0)
        {
            // An empty gallery is the kill-switch fallback showing nothing at all, which reads to a
            // visitor as a broken site rather than as a disabled playground.
            throw Malformed("it lists no samples");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var samples = new List<GallerySample>(entries.Count);
        foreach (SampleEntry entry in entries)
        {
            string id = Slug(entry.Id);
            if (!seen.Add(id))
            {
                // Duplicate ids would collide in the island's list keys and in the result route.
                throw Malformed("the id " + id + " appears twice");
            }

            samples.Add(new GallerySample(
                id,
                Text(entry.Title, "title", id),
                Text(entry.Description, "description", id),
                Resolve(assetBase, entry.ThumbnailPath, "thumbnailPath", id),
                Resolve(assetBase, entry.ResultPath, "resultPath", id),
                Resolve(assetBase, entry.ReportPath, "reportPath", id)));
        }

        return new SampleGalleryResponse(samples);
    }

    private static string ReadEmbeddedDocument()
    {
        Assembly assembly = typeof(SampleGallery).Assembly;
        using Stream? stream = assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            throw new InvalidOperationException(
                $"the sample gallery document is not embedded in {assembly.GetName().Name} as {ResourceName}");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Validates an id as a URL-safe slug. Ids reach a URL — the asset paths below are built from
    /// them, and the island keys its gallery on them — so anything that would need escaping is a
    /// document defect rather than something to escape on the way out.
    /// </summary>
    private static string Slug(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw Malformed("a sample has no id");
        }

        foreach (char character in value)
        {
            bool allowed = character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-';
            if (!allowed)
            {
                throw Malformed($"the id {value} is not a lowercase slug ([a-z0-9-])");
            }
        }

        return value;
    }

    private static string Text(string? value, string field, string id) =>
        string.IsNullOrWhiteSpace(value) ? throw Malformed($"{id} has no {field}") : value;

    /// <summary>
    /// Resolves one asset path onto the configured base. The path must be relative and may not
    /// climb: an absolute value would let the document override the configured origin, and a
    /// <c>..</c> segment would point outside the samples container.
    /// </summary>
    private static string Resolve(Uri assetBase, string? path, string field, string id)
    {
        string value = Text(path, field, id);

        // Rooted-path/traversal check FIRST: Uri.TryCreate(UriKind.Absolute) accepts a
        // rooted path like "/a/t.png" as a file URI on Unix but not on Windows, so
        // letting it reach the absolute-URI check makes the refusal message (and the
        // conformance suite) platform-dependent.
        if (value.StartsWith('/') || value.Contains("..", StringComparison.Ordinal))
        {
            throw Malformed(
                $"the {field} of {id} must be a relative path with no leading '/' and no '..' segment");
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out _))
        {
            throw Malformed(
                $"the {field} of {id} is absolute; asset references are paths relative to {PlaygroundSettings.SamplesBaseUrlKey}");
        }

        if (!Uri.TryCreate(assetBase, value, out Uri? resolved))
        {
            throw Malformed($"the {field} of {id} does not resolve against {assetBase}");
        }

        // Belt and braces, and it earns its keep: Uri normalises a backslash to '/' in an http(s)
        // path, so "\\thumb.png" resolves to the base's ROOT rather than under it and passes both
        // checks above. Rather than enumerate the escapes — backslashes, encoded dot-dot, a
        // scheme-relative form Uri happens to accept — assert the property that matters, which is
        // that the result is still under the configured base.
        if (!resolved.AbsoluteUri.StartsWith(assetBase.AbsoluteUri, StringComparison.Ordinal))
        {
            throw Malformed($"the {field} of {id} resolves outside {assetBase}");
        }

        return resolved.AbsoluteUri;
    }

    private static InvalidOperationException Malformed(string why) =>
        new("the sample gallery document is unusable: " + why);
}

/// <summary>
/// The body of <c>GET /v1/samples</c> (FS-16 §3.3).
/// </summary>
/// <param name="Samples">The gallery, in document order.</param>
/// <remarks>
/// The shape is FS-16 §3.3's, exactly, and B1 mocks it from that text (FS-17 Open decision 1): a
/// <c>samples</c> array of objects with <c>id</c>, <c>title</c>, <c>description</c>,
/// <c>thumbnailUrl</c>, <c>resultUrl</c> and <c>reportUrl</c>. Nothing else — a product field in
/// particular is rejected gold-plating, not an oversight.
/// </remarks>
internal sealed record SampleGalleryResponse(IReadOnlyList<GallerySample> Samples);

/// <summary>One gallery entry, as a caller receives it.</summary>
/// <param name="Id">Stable slug, e.g. <c>invoice-3p</c>.</param>
/// <param name="Title">Display title.</param>
/// <param name="Description">Display description.</param>
/// <param name="ThumbnailUrl">Absolute URL of the preview image.</param>
/// <param name="ResultUrl">Absolute URL of the pre-converted PDF.</param>
/// <param name="ReportUrl">Absolute URL of its compat report (schema v1).</param>
internal sealed record GallerySample(
    string Id,
    string Title,
    string Description,
    string ThumbnailUrl,
    string ResultUrl,
    string ReportUrl);

/// <summary>The committed document's shape — asset PATHS, not URLs.</summary>
/// <param name="Samples">The entries, or null when the document has no <c>samples</c> member.</param>
internal sealed record SampleDocument(IReadOnlyList<SampleEntry>? Samples);

/// <summary>One entry of the committed document. Every member is validated on load.</summary>
/// <param name="Id">Lowercase slug.</param>
/// <param name="Title">Display title.</param>
/// <param name="Description">Display description.</param>
/// <param name="ThumbnailPath">Preview image, relative to the configured asset base.</param>
/// <param name="ResultPath">Pre-converted PDF, relative to the configured asset base.</param>
/// <param name="ReportPath">Compat report, relative to the configured asset base.</param>
internal sealed record SampleEntry(
    string? Id,
    string? Title,
    string? Description,
    string? ThumbnailPath,
    string? ResultPath,
    string? ReportPath);
