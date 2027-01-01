namespace Rendlio.Engine;

/// <summary>
/// Where one conversion's outputs go: the document, and FS-10 §2's <c>--emit-ir</c> diagnostic
/// beside it. Resolved by the host and handed to the pipeline, which opens no file of its own.
/// </summary>
/// <remarks>
/// <para>
/// <b>The pipeline never names a destination and never opens a stream.</b> FS-12 §10 makes
/// <see cref="PartialOutputScope"/> the single write site, and FS-10 owns output naming — the
/// <c>-o</c> flag, the <c>-</c> token, the <c>--png-pattern</c> whose expansion FS-07 §10.4 defines.
/// So this record carries the answer the host already reached, and the pipeline's only choice is
/// which of
/// <see cref="PartialOutputScope.Write(string, System.Action{System.IO.Stream})"/> and
/// <see cref="PartialOutputScope.WriteBuffered(System.IO.Stream, System.Action{System.IO.Stream})"/>
/// it calls. That is also why the three are separate factories rather than nullable members a
/// caller fills in: exactly one of them is a destination, and three nullable members would let a
/// caller state several or none.
/// </para>
/// <para>
/// <b>Why a directory is a third kind rather than a re-reading of <see cref="Path"/>.</b> FS-10 §2's
/// <c>-o</c> bullet calls its argument an "output path" and its own example writes <c>-o pages/</c>;
/// nothing in §2 says the word directory, and that silence is <b>FS-10 OPEN-21</b>, whose documented
/// fallback is that under <c>--format png</c> the flag names the directory FS-07 §10.4's expanded
/// names are written into. Carrying that on <see cref="Path"/> would give one member two meanings
/// discriminated by a field on another object — a caller holding a
/// <see cref="ConversionDestination"/> could not say whether it named a file or its parent without
/// also holding the run's <see cref="ConvertOptions.Format"/> — so the fallback gets a member that
/// states it. A pipeline handed the wrong kind for its format refuses rather than writing pages
/// into a path that is a file's name.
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
    private ConversionDestination(string? path, Stream? stream, string? directory, string? irPath)
    {
        Path = path;
        Stream = stream;
        Directory = directory;
        IrPath = irPath;
    }

    /// <summary>
    /// No destination: the run makes its document and drops it. What a <c>diagnose</c> runs under
    /// (FS-09 §5), so that its report says what the conversion's would.
    /// </summary>
    internal static ConversionDestination Nowhere { get; } = new(path: null, stream: null, directory: null, irPath: null);

    /// <summary>Whether this is <see cref="Nowhere"/>.</summary>
    internal bool IsNowhere => ReferenceEquals(this, Nowhere);

    /// <summary>
    /// Where the single document belongs on disk, or <see langword="null"/> for a stream or a
    /// directory destination.
    /// </summary>
    public string? Path { get; }

    /// <summary>
    /// The stream the document is emitted to on success, or <see langword="null"/> for a file or a
    /// directory destination. FS-12 §10.5's <c>-o -</c> case; the caller keeps ownership of it.
    /// </summary>
    public Stream? Stream { get; }

    /// <summary>
    /// The directory FS-07 §10.4's expanded page names are written into, or <see langword="null"/>
    /// when the run produces one document rather than a set.
    /// </summary>
    /// <remarks>
    /// It is the destination of a <c>--format png</c> run and of nothing else at M1: FS-07 §10 is
    /// "one file per printed page", and the only other thing this pipeline writes is a single PDF.
    /// </remarks>
    public string? Directory { get; }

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
        return new ConversionDestination(path, stream: null, directory: null, irPath);
    }

    /// <summary>
    /// A destination that is a directory — where FS-07 §10's one-file-per-printed-page set lands,
    /// under the names FS-07 §10.4's pattern expands to.
    /// </summary>
    /// <param name="directory">
    /// The directory the pages are written into. <b>It must already exist</b>, for the reason
    /// <see cref="ToFile"/>'s own path does: FS-12 §10.1 writes each page's
    /// <c>.rendlio-partial</c> file beside its final name, so the run needs somewhere to put it and
    /// creating a tree the user did not ask for is not this pipeline's to decide. A host reading
    /// FS-10 §2's <c>-o</c> checks it before the input is opened and refuses with exit 3
    /// (<b>FS-10 OPEN-21</b>); reaching here with a directory that is absent, or with a path that is
    /// an existing file, fails the write and is an internal error.
    /// </param>
    /// <param name="irPath">Where <c>--emit-ir</c> belongs, or <see langword="null"/>.</param>
    /// <returns>The destination.</returns>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is null, empty or whitespace.</exception>
    /// <remarks>
    /// The whole set is promoted by one <see cref="PartialOutputScope.CommitAll"/> or none of it is
    /// (FS-12 §10 item 2), so a directory destination never receives a half-written set — that is a
    /// property of the scope rather than of this record, which only says where.
    /// </remarks>
    public static ConversionDestination ToDirectory(string directory, string? irPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        return new ConversionDestination(path: null, stream: null, directory, irPath);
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
        return new ConversionDestination(path: null, stream, directory: null, irPath);
    }
}
