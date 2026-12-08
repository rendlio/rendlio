using System.Text.Json;

namespace Rendlio.Playground.Samples;

/// <summary>
/// The two documents a run writes, and the one shape behind them.
/// </summary>
/// <remarks>
/// <para>FS-16 §3.3 fixes the gallery's wire shape: <c>{ "samples": [ { "id", "title",
/// "description", "thumbnailUrl", "resultUrl", "reportUrl" } ] }</c>. Those six members, in that
/// order, and nothing else — a <c>product</c> field in particular is rejected gold-plating, and a
/// top-level member beside <c>samples</c> is the same answer for the same reason. That is what
/// <see cref="WriteGallery"/> emits.</para>
/// <para><see cref="WriteDocument"/> emits the OTHER form of the same data: the document the
/// service embeds and serves from
/// (<c>apps/playground-api/src/Rendlio.Playground.Api/Samples/samples.v1.json</c>), which carries
/// asset <b>paths</b> and no host at all. FS-16 §3.3 does not say where the samples container is
/// published, so the origin is ops' to configure through <c>PLAY_SAMPLES_BASE_URL</c> and a
/// generator that baked one in would be inventing infrastructure in the repository. Both documents
/// come out of one run, so the pair cannot disagree about what was converted.</para>
/// <para><b>The placeholder marker is text, not a field.</b> Until swap day the gallery is produced
/// from the contract stub, and nothing produced from it may be shown as real output on the public
/// site — but the marking must not change the §3.3 shape either, because B1 mocked that shape from
/// the FS text (FS-17 Open decision 1) and a member the island did not expect is a contract change
/// dressed as a warning. So the marker goes in the <c>description</c> string each entry already
/// has. See <see cref="PlaceholderMarker"/>.</para>
/// </remarks>
internal static class GalleryDocument
{
    /// <summary>
    /// What every description opens with while the gallery is produced from the contract stub.
    /// </summary>
    /// <remarks>
    /// The word <c>PLACEHOLDER</c> is load-bearing outside this file too: this lane's
    /// <c>PlaceholderMarkingTests</c> asserts every stub-built description opens with it, and since
    /// the playground-api lane's committed document became real engine output (2026-12-04)
    /// <c>SampleGalleryTests.The_committed_document_is_real_engine_output_and_carries_no_placeholder_marker</c>
    /// asserts its absence there — so a stub-built gallery committed over real output is a red row,
    /// not a silent one.
    /// </remarks>
    internal const string PlaceholderMarker =
        "PLACEHOLDER — not a real conversion. Produced by the contract stub, not the Rendlio Sheets "
        + "engine; nothing here is shown as real output on the public site before swap day. ";

    /// <summary>The file name of the served gallery, absolute URLs resolved.</summary>
    internal const string GalleryFileName = "samples.json";

    /// <summary>The file name of the committed document, asset paths unresolved.</summary>
    internal const string DocumentFileName = "samples.v1.json";

    /// <summary>The JSON writer both documents use.</summary>
    /// <remarks>
    /// Every knob that could make one machine's bytes differ from another's is set rather than
    /// defaulted: two-space indent, a line feed, and no relaxed escaping. Determinism is the
    /// deliverable (the acceptance criterion is a byte-identical document across runs), so the
    /// writer is not left to a framework default that a future runtime is free to retune.
    /// </remarks>
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        IndentCharacter = ' ',
        IndentSize = 2,
        NewLine = "\n",
    };

    /// <summary>One gallery entry as a run produced it.</summary>
    /// <param name="Id">The lowercase slug.</param>
    /// <param name="Title">The display title.</param>
    /// <param name="Description">The display description, marker included when there is one.</param>
    /// <param name="ThumbnailPath">The preview image, relative to the asset base.</param>
    /// <param name="ResultPath">The converted document, relative to the asset base.</param>
    /// <param name="ReportPath">The compatibility report, relative to the asset base.</param>
    internal sealed record Entry(
        string Id,
        string Title,
        string Description,
        string ThumbnailPath,
        string ResultPath,
        string ReportPath);

    /// <summary>
    /// Writes the committed-document form: asset paths, no host.
    /// </summary>
    /// <param name="entries">The gallery, in order.</param>
    /// <param name="path">Where to write.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteDocument(IReadOnlyList<Entry> entries, string path)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(path);

        Write(path, writer =>
        {
            writer.WriteStartObject();
            writer.WriteStartArray("samples");
            foreach (Entry entry in entries)
            {
                writer.WriteStartObject();
                writer.WriteString("id", entry.Id);
                writer.WriteString("title", entry.Title);
                writer.WriteString("description", entry.Description);
                writer.WriteString("thumbnailPath", entry.ThumbnailPath);
                writer.WriteString("resultPath", entry.ResultPath);
                writer.WriteString("reportPath", entry.ReportPath);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        });
    }

    /// <summary>
    /// Writes the FS-16 §3.3 gallery: the same entries with every asset path resolved against
    /// <paramref name="assetBase"/>.
    /// </summary>
    /// <param name="entries">The gallery, in order.</param>
    /// <param name="assetBase">The absolute https base; must end in <c>/</c>.</param>
    /// <param name="path">Where to write.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="SampleGenerationException">A path does not resolve under the base.</exception>
    internal static void WriteGallery(IReadOnlyList<Entry> entries, Uri assetBase, string path)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(assetBase);
        ArgumentNullException.ThrowIfNull(path);

        Write(path, writer =>
        {
            writer.WriteStartObject();
            writer.WriteStartArray("samples");
            foreach (Entry entry in entries)
            {
                writer.WriteStartObject();
                writer.WriteString("id", entry.Id);
                writer.WriteString("title", entry.Title);
                writer.WriteString("description", entry.Description);
                writer.WriteString("thumbnailUrl", Resolve(assetBase, entry.ThumbnailPath));
                writer.WriteString("resultUrl", Resolve(assetBase, entry.ResultPath));
                writer.WriteString("reportUrl", Resolve(assetBase, entry.ReportPath));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        });
    }

    /// <summary>
    /// Resolves one asset path onto the base, and refuses anything that leaves it.
    /// </summary>
    /// <remarks>
    /// The same property the service asserts when it loads the committed document
    /// (<c>SampleGallery.Resolve</c>): the result must still start with the base. This tool builds
    /// its own paths from ids it also validates, so nothing here should ever fire — which is the
    /// reason to check rather than to skip. A path that escaped the samples container would be
    /// published to a public-read origin.
    /// </remarks>
    /// <param name="assetBase">The base.</param>
    /// <param name="path">The relative asset path.</param>
    /// <returns>The absolute URL.</returns>
    private static string Resolve(Uri assetBase, string path)
    {
        if (!Uri.TryCreate(assetBase, path, out Uri? resolved)
            || !resolved.AbsoluteUri.StartsWith(assetBase.AbsoluteUri, StringComparison.Ordinal))
        {
            throw new SampleGenerationException(
                $"the asset path '{path}' does not resolve under '{assetBase}'");
        }

        return resolved.AbsoluteUri;
    }

    /// <summary>
    /// Writes one document: UTF-8 with no byte-order mark, and a final newline.
    /// </summary>
    /// <remarks>
    /// No BOM and a trailing line feed because the committed document is checked into a repository
    /// whose format gate forbids the first and requires the second, and because swap day replaces
    /// that file with this output.
    /// </remarks>
    private static void Write(string path, Action<Utf8JsonWriter> body)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            body(writer);
        }

        buffer.Write("\n"u8);
        File.WriteAllBytes(path, buffer.ToArray());
    }
}
