using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// One gallery, generated once with the binary under test and shared by every row that only needs
/// to look at the result.
/// </summary>
/// <remarks>
/// A collection fixture rather than a per-class one: generating the gallery runs the CLI six times,
/// and the rows below assert properties OF one run rather than properties of running twice. The two
/// rows that genuinely need a second run — determinism, and the placeholder refusal — do their own
/// generation into their own scratch directories.
/// <para>Public because xUnit constructs a collection fixture by reflection; every member that
/// touches the tool's internals stays internal, which is what <c>InternalsVisibleTo</c> makes
/// legal.</para>
/// </remarks>
public sealed class GeneratedGallery : IDisposable
{
    /// <summary>The base every asset URL in <see cref="Gallery"/> is resolved against.</summary>
    /// <remarks>
    /// A reserved-for-testing name, and https because the SERVICE refuses anything else for
    /// <c>PLAY_SAMPLES_BASE_URL</c>. Nothing in this suite reaches it: <c>apps-ci.yml</c>'s header
    /// forbids a cloud endpoint, and the cold-cache row serves the same tree over a local socket.
    /// </remarks>
    internal const string AssetBase = "https://assets.example.test/samples/";

    private readonly ScratchDirectory _scratch;

    /// <summary>Generates the gallery.</summary>
    public GeneratedGallery()
    {
        _scratch = ScratchDirectory.For("gallery");
        Root = _scratch.Child("out");
        Outcome = SampleGeneration.Run(
            new SampleGeneration.Request(
                LaneFiles.CliUnderTest,
                CliKinds.Parse(LaneFiles.CliKind),
                LaneFiles.Fixtures,
                LaneFiles.ReportSchema,
                Root,
                new Uri(AssetBase)),
            TextWriter.Null);
    }

    /// <summary>The generated tree's root — the samples container's content root.</summary>
    internal string Root { get; }

    /// <summary>What the run produced.</summary>
    internal SampleGeneration.Outcome Outcome { get; }

    /// <summary>The FS-16 §3.3 gallery's text.</summary>
    internal string GalleryText => File.ReadAllText(Outcome.GalleryPath!);

    /// <summary>The committed-document form's text.</summary>
    internal string DocumentText => File.ReadAllText(Outcome.DocumentPath);

    /// <summary>The FS-16 §3.3 gallery, parsed.</summary>
    internal JsonDocument Gallery() => JsonDocument.Parse(GalleryText);

    /// <summary>The committed-document form, parsed.</summary>
    internal JsonDocument Document() => JsonDocument.Parse(DocumentText);

    /// <summary>An asset's absolute path on disk.</summary>
    /// <param name="relativePath">A path as the document spells it, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal string Asset(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <inheritdoc/>
    public void Dispose() => _scratch.Dispose();
}

/// <summary>The collection that shares one <see cref="GeneratedGallery"/>.</summary>
[CollectionDefinition(Name)]
public sealed class SharedGalleryDefinition : ICollectionFixture<GeneratedGallery>
{
    /// <summary>The collection's name.</summary>
    internal const string Name = "generated gallery";
}
