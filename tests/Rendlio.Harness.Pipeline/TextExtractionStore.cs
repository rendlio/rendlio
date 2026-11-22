using System.Text.Json;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// Where FS-13 §3 step 5a's normalised extraction is kept, so that RUBRIC §1.3's "reproducible from
/// the stored rasters and text extractions" is a fact about a run rather than a hope.
/// </summary>
/// <remarks>
/// <para><strong>Under <c>runs/</c>, beside the raster cache.</strong> FS-13 §1.2 calls that tree
/// "candidate renders + scores, per engine version (CI artefacts, not committed)" and
/// <c>.gitignore</c> root-anchors it, so nothing written here can be committed by accident.
/// <see cref="RasterCache"/> is the neighbour and the shape is deliberately the same.</para>
/// <para><strong>Not a cache — a record.</strong> The raster cache is addressed by a content key
/// and is read back on a hit; this is written and never read by the pipeline. The difference is
/// what each is for: a raster is expensive to produce and cheap to identify, while an extraction is
/// cheap to produce and is wanted for a reason a key cannot serve — a person, or a later tool,
/// asking what the tokens behind a <c>C-TEXT-NUM</c> actually were. So it is keyed by the corpus id
/// and the side, which is how that reader would look for it, and a second run overwrites the
/// first.</para>
/// <para><strong>Numbers are written unrounded.</strong> Every threshold in step 5e is a comparison
/// against a fraction of a point, and the stored document is what a reader recomputes from; a
/// rounded coordinate would be reproducible only to the rounding. <c>System.Text.Json</c> writes a
/// <see cref="double"/> in its shortest round-trippable form and invariantly, which is both
/// properties at once.</para>
/// </remarks>
internal sealed class TextExtractionStore
{
    /// <summary>The directory name under <c>runs/</c>.</summary>
    internal const string DirectoryName = "text-extractions";

    /// <summary>The schema version every written document carries.</summary>
    /// <remarks>
    /// Still <c>1</c> though the document gained its <c>unreadable</c> field after the writer was
    /// first written: both shapes are inside the same unmerged change, so no reader has ever seen a
    /// version 1 without that field. This constant records when the shape moved <em>between
    /// releases</em>, and bumping it here would claim a move between two shapes that never both
    /// existed.
    /// </remarks>
    internal const int SchemaVersion = 1;

    /// <summary>The oracle side's file name.</summary>
    internal const string OracleFileName = "oracle.text.json";

    /// <summary>The candidate side's file name.</summary>
    internal const string CandidateFileName = "candidate.text.json";

    private readonly string root;

    /// <summary>Opens a store rooted at a directory.</summary>
    /// <param name="root">The root — <c>runs/text-extractions</c> for a real run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
    internal TextExtractionStore(string root)
    {
        ArgumentNullException.ThrowIfNull(root);

        this.root = root;
    }

    /// <summary>The store root of a repo checkout: <c>runs/text-extractions</c> (FS-13 §1.2).</summary>
    /// <param name="repoRoot">The repo root.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static string RootFor(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        return Path.Combine(repoRoot, "runs", DirectoryName);
    }

    /// <summary>
    /// Writes one side's extraction and returns where it went.
    /// </summary>
    /// <param name="corpusId">The file's FS-13 §1.3 id, or a fixture id.</param>
    /// <param name="oracleSide">True for the oracle's extraction, false for the candidate's.</param>
    /// <param name="text">The normalised extraction.</param>
    /// <returns>The absolute path written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="corpusId"/> or <paramref name="text"/> is null.</exception>
    internal string Write(string corpusId, bool oracleSide, DocumentText text)
    {
        ArgumentNullException.ThrowIfNull(corpusId);
        ArgumentNullException.ThrowIfNull(text);

        string directory = Path.Combine(root, Safe(corpusId));
        Directory.CreateDirectory(directory);

        string path = Path.Combine(directory, oracleSide ? OracleFileName : CandidateFileName);

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });

        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", SchemaVersion);
        writer.WriteString("corpusId", corpusId);
        writer.WriteString("side", oracleSide ? "oracle" : "candidate");
        writer.WriteString("units", "points, top-left origin (FS-00 §6)");

        // FS-13 OPEN-22: a document the reader refused is stored as an empty extraction that says
        // why. Written unconditionally, null when it read, so a reader of this file never has to
        // decide whether an empty `pages` is a document with no text or one nobody could read.
        if (text.Unreadable is { } reason)
        {
            writer.WriteString("unreadable", reason);
        }
        else
        {
            writer.WriteNull("unreadable");
        }

        writer.WriteStartArray("pages");
        foreach (PageText page in text.Pages)
        {
            WritePage(writer, page);
        }

        writer.WriteEndArray();

        writer.WriteStartArray("anomalies");
        foreach (TextOrderAnomaly anomaly in text.Anomalies)
        {
            writer.WriteStartObject();
            writer.WriteNumber("page", anomaly.Page);
            writer.WriteString("reason", anomaly.Reason);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();

        return path;
    }

    /// <summary>Writes one page's tokens.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="page">The page.</param>
    private static void WritePage(Utf8JsonWriter writer, PageText page)
    {
        writer.WriteStartObject();
        writer.WriteNumber("page", page.Page);
        writer.WriteNumber("widthPt", page.WidthPt);
        writer.WriteNumber("heightPt", page.HeightPt);

        writer.WriteStartArray("tokens");
        foreach (NormalisedToken token in page.Tokens)
        {
            writer.WriteStartObject();
            writer.WriteNumber("line", token.Line);
            writer.WriteString("text", token.Text);
            writer.WriteNumber("leftPt", token.LeftPt);
            writer.WriteNumber("baselineTopPt", token.BaselineTopPt);
            writer.WriteStartObject("box");
            writer.WriteNumber("leftPt", token.Box.LeftPt);
            writer.WriteNumber("topPt", token.Box.TopPt);
            writer.WriteNumber("widthPt", token.Box.WidthPt);
            writer.WriteNumber("heightPt", token.Box.HeightPt);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>
    /// A corpus id as a directory name.
    /// </summary>
    /// <param name="corpusId">The id.</param>
    /// <returns>The id with every character the filesystem refuses replaced by an underscore.</returns>
    /// <remarks>
    /// FS-13 §1.3's ids and the fixture directory names are already safe, so this changes nothing
    /// for any input the pipeline meets today. It is here because the id reaches this function from
    /// a caller's request rather than from a validated corpus entry, and a path built from an
    /// unchecked string is the one way a store writes outside its own root. The two relative names
    /// are refused by name rather than by character, because neither holds one the filesystem
    /// objects to and <c>Path.Combine(root, "..")</c> leaves the root.
    /// </remarks>
    private static string Safe(string corpusId)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        char[] name = corpusId.ToCharArray();
        for (int index = 0; index < name.Length; index++)
        {
            if (Array.IndexOf(invalid, name[index]) >= 0)
            {
                name[index] = '_';
            }
        }

        string safe = new(name);

        return safe.Length == 0 || string.Equals(safe, ".", StringComparison.Ordinal)
            || string.Equals(safe, "..", StringComparison.Ordinal)
                ? "_"
                : safe;
    }
}
