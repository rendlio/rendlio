using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Render.Pdf;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The one field of a produced PDF two suites here read: ISO 32000-1's trailer <c>/ID</c>, which
/// FS-07 §8 makes a document's identity.
/// </summary>
/// <remarks>
/// <para>
/// Read with a regex over the file rather than through a PDF library, because a library is a second
/// reader of the same bytes and this repo ships none for reading: what FS-07 §8 fixes is what the
/// file <em>says</em>, and the hex string in the trailer is that. The pattern is anchored on
/// <c>/ID</c> so a hex literal elsewhere in the document cannot answer for it.
/// </para>
/// <para>
/// Here rather than private to one suite because two need it and for opposite reasons:
/// <c>ConvertDeterminismLimitsTests</c> asserts the id <b>is</b> FS-07 §8.2's digest, and
/// <c>SandboxOptionsCliFixtureTests</c> asserts two runs' ids <b>differ</b> — FS-10 §7.1 puts
/// <c>sandbox</c> in the form §8.2 hashes, so a sandboxed run and an unsandboxed one of one
/// workbook cannot share one. Two spellings of this regex would be two answers to where the id is.
/// </para>
/// </remarks>
internal static partial class PdfTrailer
{
    /// <summary>
    /// The two entries of a document's <c>/ID</c> array, lower-case hex.
    /// </summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <returns>The entries in the order the trailer writes them, or empty when there is no array.</returns>
    internal static string[] DocumentIds(byte[] pdf)
    {
        Match match = DocumentIdArray().Match(Encoding.Latin1.GetString(pdf));
        return match.Success
            ? [match.Groups[1].Value.ToLowerInvariant(), match.Groups[2].Value.ToLowerInvariant()]
            : [];
    }

    /// <summary>
    /// The document with every copy of its identity replaced by a placeholder, so two documents
    /// that differ only in <em>which run made them</em> compare equal.
    /// </summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <returns>The same bytes with the trailer array and the XMP pair masked.</returns>
    /// <remarks>
    /// <para>
    /// <b>Three copies, not one, and the count was measured rather than assumed.</b> The trailer's
    /// <c>/ID</c> array carries it twice; a <see cref="PdfProfile"/> that writes XMP — which every
    /// PDF/A document does (FS-07 §7) — carries it twice more, as <c>xmpMM:DocumentID</c> and
    /// <c>xmpMM:InstanceID</c>, in RFC 4122 form with the version and variant bits set, so the two
    /// spellings are not a reformat of each other and one pattern cannot match both. Masking only
    /// the trailer leaves an XMP packet that still differs, which is what a first cut of this
    /// method did.
    /// </para>
    /// <para>
    /// Latin-1 both ways, which is byte-preserving for every code point a PDF's structure uses and
    /// leaves a deflated stream's bytes untouched through the round trip — the mask has to run over
    /// a whole document without becoming a re-encoding of it.
    /// </para>
    /// <para>
    /// <b>What it deliberately does not hide.</b> Only the identity. The dates a
    /// non-deterministic run stamps are <em>not</em> masked, so a caller comparing two documents has
    /// to pin those itself with <c>--deterministic</c> (FS-07 §8 item 1) — a mask wide enough to
    /// cover them would be wide enough to hide a real difference, and the point of comparing two
    /// documents at all is everything that is not their identity.
    /// </para>
    /// </remarks>
    internal static byte[] WithoutDocumentId(byte[] pdf)
    {
        string text = DocumentIdArray().Replace(Encoding.Latin1.GetString(pdf), "/ID[<id><id>]");
        return Encoding.Latin1.GetBytes(DocumentIdUuid().Replace(text, "uuid:<id>"));
    }

    /// <summary>ISO 32000-1's trailer <c>/ID</c>, as PDFsharp writes it: two hex strings.</summary>
    [GeneratedRegex(@"/ID\s*\[\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*\]")]
    private static partial Regex DocumentIdArray();

    /// <summary>The same id as XMP spells it — <c>uuid:</c> and RFC 4122's five groups.</summary>
    [GeneratedRegex(@"uuid:[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex DocumentIdUuid();
}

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

    /// <summary>
    /// Where the run is told to write its FS-09 report, for a suite that reads one back.
    /// </summary>
    /// <remarks>
    /// <b>Beside the directory and never inside it.</b> <see cref="ShouldBeEmpty"/> and
    /// <see cref="ShouldBeADocument"/> both assert over the directory's whole contents — that is
    /// what makes them able to see a leftover <c>.rendlio-partial</c> — so a report written into it
    /// would be an extra entry both of them would have to learn to ignore, and the next thing a run
    /// left behind would hide behind that exemption.
    /// </remarks>
    internal string ReportPath => _directory + ".report.json";

    /// <summary>
    /// Where the run is told to write its FS-08 canonical IR, for a suite that compares two runs'
    /// display lists. Beside the directory, for <see cref="ReportPath"/>'s reason.
    /// </summary>
    internal string IrPath => _directory + ".ir.json";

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
    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
        File.Delete(ReportPath);
        File.Delete(IrPath);
    }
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
