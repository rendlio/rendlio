namespace Rendlio.Cli.Tests;

/// <summary>
/// A destination for a run that <b>does</b> write a document, in a directory of its own — the
/// counterpart of <see cref="ScratchOutput"/>.
/// </summary>
/// <remarks>
/// <para>
/// A directory rather than a path, for <see cref="ScratchOutput"/>'s reason read the other way: what
/// a conversion leaves behind is a claim about the whole directory, not about the one name the test
/// asked for. FS-12 §10.1 writes the document to a <c>.rendlio-partial</c> sibling and renames it on
/// the commit, so "the document is there" and "nothing else is" are two different assertions and
/// only the directory can carry the second.
/// </para>
/// <para>
/// Under the OS temp directory and not in the worktree: several censuses in this repo read
/// <c>spec/</c> and <c>src/</c>, and a stray PDF in either reds a test that has nothing to do with
/// the one that wrote it.
/// </para>
/// </remarks>
/// <param name="prefix">
/// A temp-directory name prefix identifying the suite, so a leaked directory can be traced back.
/// </param>
internal sealed class DocumentOutput(string prefix) : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory(prefix).FullName;

    /// <summary>Where the run is told to write.</summary>
    internal string Path => System.IO.Path.Combine(_directory, "out.pdf");

    /// <summary>The document's bytes, read back off disk.</summary>
    internal byte[] Bytes => File.ReadAllBytes(Path);

    /// <summary>
    /// Asserts the run wrote one document and nothing beside it.
    /// </summary>
    /// <remarks>
    /// The magic bytes as well as the name, because a zero-byte file at the right path is what a
    /// half-wired write site produces and the file's existence alone cannot tell the two apart.
    /// <c>%PDF-</c> is ISO 32000-1's header and is what both FS-07 §7 profiles begin with.
    /// </remarks>
    internal void ShouldBeADocument()
    {
        Directory.EnumerateFileSystemEntries(_directory)
            .Select(System.IO.Path.GetFileName)
            .ShouldBe(
                ["out.pdf"],
                "FS-12 §10 promotes the document and leaves no '.rendlio-partial' sibling behind.");

        byte[] bytes = Bytes;
        bytes.Length.ShouldBeGreaterThan(1024, "a PDF this engine wrote is not a stub.");
        System.Text.Encoding.ASCII.GetString(bytes, 0, 5).ShouldBe("%PDF-");
    }

    /// <summary>Asserts the run wrote nothing at all.</summary>
    /// <param name="because">Why it must not have, in the FS's own terms.</param>
    internal void ShouldBeEmpty(string because) =>
        Directory.EnumerateFileSystemEntries(_directory)
            .Select(System.IO.Path.GetFileName)
            .ShouldBeEmpty(because);

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}

/// <summary>
/// The directory FS-10 <b>OPEN-21</b> makes <c>-o</c> under <c>--format png</c>: where FS-07 §10.4's
/// expanded page names land.
/// </summary>
/// <remarks>
/// It exists before the run, which is OPEN-21's shipped fallback — <c>OutputDestination.Refuse</c>
/// turns an absent one into exit 3 before the input is opened — so a suite that wants the refusal
/// names a directory that is not there rather than using this.
/// </remarks>
/// <param name="prefix">A temp-directory name prefix identifying the suite.</param>
internal sealed class PageDirectory(string prefix) : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory(prefix).FullName;

    /// <summary>The directory the run is told to write into.</summary>
    internal string Path => _directory;

    /// <summary>
    /// The names the run wrote, ordered.
    /// </summary>
    /// <returns>The file names, sorted ordinally.</returns>
    /// <remarks>
    /// Sorted rather than left in enumeration order: <see cref="Directory.EnumerateFiles(string)"/>
    /// is the file system's order and this repo gates on two of them. What FS-07 §10.4 fixes is the
    /// set of names, and the order pages are written in is asserted by the engine's own fixture
    /// (<c>spec/fixtures/PNG/workbook-to-png</c>).
    /// </remarks>
    internal string[] Names() =>
    [
        .. Directory.EnumerateFiles(_directory)
            .Select(System.IO.Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Asserts the run left the directory exactly as it found it.</summary>
    internal void ShouldBeEmpty() =>
        Directory.EnumerateFileSystemEntries(_directory)
            .Select(System.IO.Path.GetFileName)
            .ShouldBeEmpty(
                "FS-12 §10 item 2 renames a PNG set only after every page succeeded, so a refused "
                + "run leaves the directory as it was — no page and no '.rendlio-partial'.");

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
