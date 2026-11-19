namespace Rendlio.Engine;

/// <summary>
/// Where one conversion's outputs go: the document, and FS-10 §2's <c>--emit-ir</c> diagnostic
/// beside it. Resolved by the host and handed to the pipeline, which opens no file of its own.
/// </summary>
/// <remarks>
/// <para>
/// <b>The pipeline never names a destination and never opens a stream.</b> FS-12 §10 makes
/// <see cref="PartialOutputScope"/> the single write site, and FS-10 owns output naming — the
/// <c>-o</c> flag, the <c>-</c> token, the <c>--png-pattern</c> a sibling front will expand. So this
/// record carries the answer the host already reached, and the pipeline's only choice is which of
/// <see cref="PartialOutputScope.Write(string, System.Action{System.IO.Stream})"/> and
/// <see cref="PartialOutputScope.WriteBuffered(System.IO.Stream, System.Action{System.IO.Stream})"/>
/// it calls. That is also why the two are separate factories rather than a nullable path plus a
/// nullable stream: exactly one of them is a destination, and two nullable members would let a
/// caller state both or neither.
/// </para>
/// <para>
/// <b><see cref="IrPath"/> rides here rather than on <see cref="ConversionRequest"/></b> for the
/// reason <see cref="ConvertOptions"/>'s remarks give about its own absences: FS-10 §7.1 class 2
/// excludes <c>--emit-ir</c> from the canonical options form, because it is a destination for an
/// additional artifact of a run and not an input to it. A path on the request would be a path in a
/// record whose whole content is "what were this run's options".
/// </para>
/// </remarks>
public sealed class ConversionDestination
{
    private ConversionDestination(string? path, Stream? stream, string? irPath)
    {
        Path = path;
        Stream = stream;
        IrPath = irPath;
    }

    /// <summary>Where the document belongs on disk, or <see langword="null"/> for a stream destination.</summary>
    public string? Path { get; }

    /// <summary>
    /// The stream the document is emitted to on success, or <see langword="null"/> for a file
    /// destination. FS-12 §10.5's <c>-o -</c> case; the caller keeps ownership of it.
    /// </summary>
    public Stream? Stream { get; }

    /// <summary>
    /// Where FS-10 §2's <c>--emit-ir</c> canonical IR belongs, or <see langword="null"/> when the
    /// run asked for none.
    /// </summary>
    public string? IrPath { get; }

    /// <summary>A destination on disk.</summary>
    /// <param name="path">Where the document belongs once the whole set succeeds. Its directory must exist.</param>
    /// <param name="irPath">Where <c>--emit-ir</c> belongs, or <see langword="null"/>.</param>
    /// <returns>The destination.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null, empty or whitespace.</exception>
    public static ConversionDestination ToFile(string path, string? irPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return new ConversionDestination(path, stream: null, irPath);
    }

    /// <summary>A destination that is a stream — FS-10 §2's <c>-o -</c>.</summary>
    /// <param name="stream">The stream the document is written to from the commit, never before it.</param>
    /// <param name="irPath">Where <c>--emit-ir</c> belongs, or <see langword="null"/>.</param>
    /// <returns>The destination.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <remarks>
    /// The document is buffered whole and emitted only from <see cref="PartialOutputScope.CommitAll"/>
    /// (FS-12 §10.5): there is no temp file to rename because there is no file at all, and a stream
    /// that had already received bytes could not be rolled back.
    /// </remarks>
    public static ConversionDestination ToStream(Stream stream, string? irPath = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return new ConversionDestination(path: null, stream, irPath);
    }
}
