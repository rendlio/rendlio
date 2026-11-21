using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SkiaSharp;

namespace Rendlio.Harness.Pipeline;

/// <summary>What a cache lookup did.</summary>
internal enum RasterCacheDisposition
{
    /// <summary>No cache was consulted — there is none, or the caller did not ask.</summary>
    NotAttempted,

    /// <summary>The key was not present; the rasters were produced and stored.</summary>
    Miss,

    /// <summary>The key was present; the stored rasters were returned.</summary>
    Hit,

    /// <summary>The cache was consulted with bypass in force: the rasters were produced and stored anyway.</summary>
    Bypassed,
}

/// <summary>One cache lookup's outcome, as the run state records it.</summary>
/// <param name="Disposition">What happened.</param>
/// <param name="Key">
/// The key that was looked up, or the empty string when none was computed. Recorded even on a miss:
/// RUBRIC §1.3 wants every finding reproducible from the stored rasters, and the key is the only
/// thing that says which stored rasters those were.
/// </param>
internal sealed record RasterCacheOutcome(RasterCacheDisposition Disposition, string Key)
{
    /// <summary>A lookup that never happened.</summary>
    internal static RasterCacheOutcome None { get; } = new(RasterCacheDisposition.NotAttempted, string.Empty);
}

/// <summary>
/// The FS-13 §3 step 1 cache key of one candidate render, spelled out component by component.
/// </summary>
/// <param name="InputSha256">SHA-256 of the workbook's bytes, lower-case hex.</param>
/// <param name="CanonicalOptions">
/// The adapter's <see cref="ICandidateAdapter.CacheIdentity"/> — the options in a form two machines
/// agree on.
/// </param>
/// <param name="EngineName">The adapter's <see cref="ICandidateAdapter.Name"/>.</param>
/// <param name="EngineVersion">The adapter's <see cref="ICandidateAdapter.Version"/>.</param>
/// <remarks>
/// <para><strong>Why this is sound, and the one thing it rests on.</strong> FS-13 §3 step 1:
/// "Determinism makes candidate bytes a pure function of (input, options, engine version), so
/// rasters are cached by that key." The determinism is <c>--deterministic</c>'s — FS-10 §2 fixes the
/// PDF dates and derives the document ID from <c>SHA-256(input bytes ‖ canonical options)</c>, and
/// FS-00 §3 R4 forbids the engine a clock, a network and a random source at all. Take
/// <c>--deterministic</c> off the command line and this key is no longer a key: two renders of one
/// workbook would differ in their dates and the cache would serve the first one's rasters for the
/// second one's document. That flag's presence in
/// <see cref="RendlioSheetsCli.Arguments"/> is what makes this type honest, and it is the reason
/// this paragraph is here rather than in a design note.</para>
/// <para><strong>Rasters, not renders.</strong> A hit skips step 2 and nothing else. Step 1 still
/// runs, because its exit code, its compat report and its <c>C-RENDER-FAIL</c> are part of the file
/// result and are not derivable from a raster — which is also what FS-13 says: "*rasters* are
/// cached by that key". The saving that matters is on the other side: an oracle PDF is fixed for the
/// life of a build pin, so on the nightly full-corpus run every oracle raster is a hit.</para>
/// </remarks>
internal sealed record CandidateRasterKey(
    string InputSha256,
    string CanonicalOptions,
    string EngineName,
    string EngineVersion) : IRasterKey
{
    /// <inheritdoc/>
    public string Kind => "candidate";

    /// <inheritdoc/>
    public IReadOnlyList<string> Components =>
        [InputSha256, CanonicalOptions, EngineName, EngineVersion];
}

/// <summary>
/// The cache key of one oracle raster: FS-13 §2.3 keys a baseline on the Excel build, and a file's
/// bytes identify the file.
/// </summary>
/// <param name="OracleBuild">
/// The <c>&lt;build&gt;-&lt;channelCode&gt;</c> pair FS-13 §2.3 names a baseline tree with. An
/// oracle PDF is fixed for the life of that pin and moves only through §2.4's re-baseline, so it is
/// the whole of the "which Excel" half of the key.
/// </param>
/// <param name="FileSha256">SHA-256 of the oracle PDF's bytes, lower-case hex.</param>
/// <remarks>
/// No engine version and no options: nothing this repo builds produced the document. Keying an
/// oracle raster on the candidate engine's version would invalidate every oracle raster on every
/// engine build, which is the one entry in the cache that never has to move.
/// </remarks>
internal sealed record OracleRasterKey(string OracleBuild, string FileSha256) : IRasterKey
{
    /// <inheritdoc/>
    public string Kind => "oracle";

    /// <inheritdoc/>
    public IReadOnlyList<string> Components => [OracleBuild, FileSha256];
}

/// <summary>A cache key: a kind and the ordered components it is composed from.</summary>
internal interface IRasterKey
{
    /// <summary>Which side of the comparison this key is for.</summary>
    public string Kind { get; }

    /// <summary>The components, in the order they enter the digest.</summary>
    public IReadOnlyList<string> Components { get; }
}

/// <summary>
/// FS-13 §3's raster cache: the rasterised form of a PDF, stored under <c>runs/</c> and addressed
/// by what produced it.
/// </summary>
/// <remarks>
/// <para><strong>Where it lives.</strong> <c>runs/</c>, which FS-13 §1.2 describes as "candidate
/// renders + scores, per engine version (CI artefacts, not committed)" and <c>.gitignore</c>
/// root-anchors so it can never be committed. Flat under <c>runs/raster-cache/</c> rather than
/// nested under <c>&lt;engineVersion&gt;/&lt;profile&gt;/&lt;id&gt;/</c> like the renders beside it,
/// because the engine version, the options and the file are already *in* the key: a second copy of
/// them in the path would let one entry live at two addresses, and the two would drift the first
/// time a profile was renamed.</para>
/// <para><strong>No sampling, and therefore no seed.</strong> The reproducibility rail asks that any
/// cache-bypass or sampling behaviour be seeded and the seed recorded. This cache has neither: it is
/// consulted for every page pair, and the only way past it is <see cref="Bypass"/>, an explicit
/// boolean a caller sets and the run state records (<see cref="RasterCacheDisposition.Bypassed"/>).
/// A probabilistic bypass would need a random source, and the harness has none by design — so the
/// rail is satisfied by there being nothing to seed rather than by seeding something.</para>
/// <para><strong>A hit returns the same pixels a miss would have.</strong> The stored form is
/// FS-13 §3 step 2's own output — a 24-bit sRGB PNG and an 8-bit grayscale PNG per page — and PNG is
/// lossless, so a plane written and read back is the plane. <c>RasterCacheTests</c> asserts that on
/// real pdfium output rather than on trust: a cache that returned nearly the right pixels would move
/// an SSIM in the fourth decimal, and RUBRIC §4's floor is at the fourth decimal.</para>
/// </remarks>
internal sealed class RasterCache
{
    /// <summary>The directory name under <c>runs/</c>.</summary>
    internal const string DirectoryName = "raster-cache";

    /// <summary>The manifest that makes one entry self-describing.</summary>
    internal const string ManifestFileName = "manifest.json";

    /// <summary>The schema version the manifest carries.</summary>
    internal const int ManifestSchemaVersion = 1;

    private readonly string root;

    /// <summary>Opens a cache rooted at a directory.</summary>
    /// <param name="root">The cache root — <c>runs/raster-cache</c> for a real run.</param>
    /// <param name="bypass">
    /// Whether to rasterise even on a hit. False for every run; true only where a caller means to
    /// measure the rasteriser rather than to use its output.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
    internal RasterCache(string root, bool bypass = false)
    {
        ArgumentNullException.ThrowIfNull(root);

        this.root = root;
        Bypass = bypass;
    }

    /// <summary>Whether a lookup rasterises even when the key is present.</summary>
    internal bool Bypass { get; }

    /// <summary>The cache root of a repo checkout: <c>runs/raster-cache</c> (FS-13 §1.2).</summary>
    /// <param name="repoRoot">The repo root.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static string RootFor(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        return Path.Combine(repoRoot, "runs", DirectoryName);
    }

    /// <summary>
    /// The digest one key addresses its entry by.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>Lower-case hex SHA-256 of the key's canonical form.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <remarks>
    /// The components are joined with <c>U+0000</c>, which cannot occur in any of them — a path, a
    /// version, a hex digest or the options line — so no two different component lists can produce
    /// one joined string. Joining with a printable separator would let a component containing it
    /// impersonate a boundary, which is the classic way a content key stops being one.
    /// </remarks>
    internal static string Digest(IRasterKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(key))));
    }

    /// <summary>The exact string <see cref="Digest"/> hashes, for a test that has to see it.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The canonical form.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    internal static string Canonical(IRasterKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return string.Join('\0', [key.Kind, .. key.Components]);
    }

    /// <summary>SHA-256 of a byte sequence, lower-case hex — the form both keys carry.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The digest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> is null.</exception>
    internal static string Sha256(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>
    /// Returns the rasters for one key, producing them if the cache has none.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="rasterise">
    /// How to produce the rasters on a miss. Called at most once, and not at all on a hit.
    /// </param>
    /// <param name="ct">
    /// Cancellation, observed at entry and once per page of the write. Encoding two PNGs per page is
    /// the second-largest cost in FS-13 §3 step 2 after the rasterisation itself.
    /// </param>
    /// <returns>The rasters — or the HRN004 <paramref name="rasterise"/> reported — and what the lookup did.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    /// <remarks>
    /// A rasterisation that failed is never stored. HRN004 is an error-severity diagnostic that
    /// stops the file (FS-13 §3 step 2), and a cached failure would make the next run's diagnosis
    /// a property of the cache rather than of the document.
    /// </remarks>
    internal (RasterResult Result, RasterCacheOutcome Outcome) GetOrAdd(
        IRasterKey key,
        Func<RasterResult> rasterise,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(rasterise);
        ct.ThrowIfCancellationRequested();

        string digest = Digest(key);
        string entry = EntryDirectory(digest);

        if (!Bypass && TryRead(entry) is { } cached)
        {
            return (new RasterResult(cached, null), new RasterCacheOutcome(RasterCacheDisposition.Hit, digest));
        }

        RasterResult produced = rasterise();
        RasterCacheDisposition disposition = Bypass ? RasterCacheDisposition.Bypassed : RasterCacheDisposition.Miss;

        if (produced.Document is { } document)
        {
            Write(entry, key, digest, document, ct);
        }

        return (produced, new RasterCacheOutcome(disposition, digest));
    }

    /// <summary>Whether the cache already holds an entry for a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the entry is on disk and its manifest reads.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    internal bool Contains(IRasterKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return TryRead(EntryDirectory(Digest(key))) is not null;
    }

    /// <summary>
    /// One entry's directory: two fan-out characters, then the whole digest.
    /// </summary>
    /// <param name="digest">The entry's digest.</param>
    /// <returns>The absolute directory.</returns>
    /// <remarks>
    /// The fan-out is git's, and for git's reason: a nightly full-corpus run over 360 files on two
    /// profiles puts thousands of directories under one parent, and some filesystems get slow
    /// enumerating that. The whole digest is still the leaf name, so an entry is identifiable from
    /// its path alone.
    /// </remarks>
    private string EntryDirectory(string digest) => Path.Combine(root, digest[..2], digest);

    /// <summary>Reads an entry back, or null when there is not a complete one.</summary>
    /// <param name="entry">The entry directory.</param>
    /// <returns>The document, or null.</returns>
    private static RasterDocument? TryRead(string entry)
    {
        string manifestPath = Path.Combine(entry, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        try
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));

            if (!manifest.RootElement.TryGetProperty("schemaVersion", out JsonElement schema)
                || schema.GetInt32() != ManifestSchemaVersion)
            {
                return null;
            }

            var pages = new List<RasterPage>();
            foreach (JsonElement page in manifest.RootElement.GetProperty("pages").EnumerateArray())
            {
                int index = page.GetProperty("page").GetInt32();
                string rgbPath = Path.Combine(entry, RgbFileName(index));
                string grayPath = Path.Combine(entry, GrayFileName(index));

                if (!File.Exists(rgbPath) || !File.Exists(grayPath))
                {
                    return null;
                }

                byte[] rgb = File.ReadAllBytes(rgbPath);
                byte[] gray = File.ReadAllBytes(grayPath);

                // The manifest's own digests. A plane whose bytes moved is a miss, not a raster:
                // see the note beside where they are written for what being lenient here would
                // serve up.
                if (!Matches(page, "rgbSha256", rgb) || !Matches(page, "graySha256", gray))
                {
                    return null;
                }

                pages.Add(new RasterPage(
                    page.GetProperty("widthPx").GetInt32(),
                    page.GetProperty("heightPx").GetInt32(),
                    page.GetProperty("widthPt").GetDouble(),
                    page.GetProperty("heightPt").GetDouble(),
                    PdfRaster.DecodePng(rgb, SKColorType.Rgb888x),
                    PdfRaster.DecodePng(gray, SKColorType.Gray8)));
            }

            return pages.Count == 0 ? null : new RasterDocument(pages);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // A half-written or older-shaped entry is a miss, not a failure: the cache is a CI
            // artefact tree that a cancelled job can leave mid-write, and the correct response is
            // to rasterise again. Deliberately not a bare catch — an IOException here is the disk
            // or a permission, which is infrastructure (FS-13 §4.2 exit 2) and must not be swallowed
            // into a silent re-render on every page of every file.
            return null;
        }
    }

    /// <summary>Writes one entry: the two planes per page, plus the manifest that describes them.</summary>
    /// <param name="entry">The entry directory.</param>
    /// <param name="key">The key, recorded so an entry says what produced it.</param>
    /// <param name="digest">The key's digest.</param>
    /// <param name="document">The rasters.</param>
    /// <param name="ct">Cancellation, observed once per page.</param>
    /// <remarks>
    /// A write cancelled part-way leaves planes with no manifest, which <see cref="TryRead"/> treats
    /// as a miss — the same state a killed job leaves, and the reason the manifest goes last.
    /// </remarks>
    private static void Write(
        string entry,
        IRasterKey key,
        string digest,
        RasterDocument document,
        CancellationToken ct)
    {
        Directory.CreateDirectory(entry);

        var manifest = new StringBuilder();
        manifest.Append("{\n  \"schemaVersion\": ")
            .Append(ManifestSchemaVersion.ToString(CultureInfo.InvariantCulture))
            .Append(",\n  \"kind\": ").Append(JsonSerializer.Serialize(key.Kind))
            .Append(",\n  \"key\": ").Append(JsonSerializer.Serialize(digest))
            .Append(",\n  \"keyComponents\": ").Append(JsonSerializer.Serialize(key.Components))
            .Append(",\n  \"dpi\": ").Append(RasterConstants.Dpi.ToString(CultureInfo.InvariantCulture))
            .Append(",\n  \"pages\": [");

        for (int index = 0; index < document.PageCount; index++)
        {
            ct.ThrowIfCancellationRequested();

            RasterPage page = document.Pages[index];
            int number = index + 1;

            byte[] rgb = PdfRaster.EncodePng(page.WidthPx, page.HeightPx, page.Rgb, SKColorType.Rgb888x);
            byte[] gray = PdfRaster.EncodePng(page.WidthPx, page.HeightPx, page.Gray, SKColorType.Gray8);

            File.WriteAllBytes(Path.Combine(entry, RgbFileName(number)), rgb);
            File.WriteAllBytes(Path.Combine(entry, GrayFileName(number)), gray);

            manifest.Append(index == 0 ? "\n" : ",\n")
                .Append("    { \"page\": ").Append(number.ToString(CultureInfo.InvariantCulture))
                .Append(", \"widthPx\": ").Append(page.WidthPx.ToString(CultureInfo.InvariantCulture))
                .Append(", \"heightPx\": ").Append(page.HeightPx.ToString(CultureInfo.InvariantCulture))

                // Round-trippable, NOT "0.####". A media box is a double and four decimals is not
                // enough of one: A4's 595.2760009765625 pt comes back 595.276, so a page that hit
                // the cache and the identical page that missed it would disagree by 1e-6 pt and
                // report a NON-ZERO MediaBoxDelta for one document compared with itself. The
                // residual cannot flip a RUBRIC §3.3 N2 classification against a 0.5 pt floor, but
                // the step-5 sibling consumes the delta and `IsZero` is the question it asks first.
                .Append(", \"widthPt\": ").Append(page.WidthPt.ToString(CultureInfo.InvariantCulture))
                .Append(", \"heightPt\": ").Append(page.HeightPt.ToString(CultureInfo.InvariantCulture))

                // A digest per plane, because the extent alone does not identify a raster. A PNG
                // truncated after its IHDR still decodes to the declared size with blank trailing
                // rows, and one overwritten with different pixels at the same size decodes
                // perfectly — either would be served as a valid raster and produce a wrong SSIM
                // with no diagnostic at all. With the digest, any byte that moved is a miss.
                .Append(", \"rgbSha256\": \"").Append(Sha256(rgb)).Append('"')
                .Append(", \"graySha256\": \"").Append(Sha256(gray)).Append('"')
                .Append(" }");
        }

        manifest.Append("\n  ]\n}\n");

        // The manifest last, so a run interrupted mid-write leaves an entry TryRead treats as a
        // miss rather than one that names pages whose planes are not there yet.
        File.WriteAllText(Path.Combine(entry, ManifestFileName), manifest.ToString());
    }

    /// <summary>Whether a manifest page's recorded digest matches the bytes on disk.</summary>
    /// <param name="page">The manifest's page entry.</param>
    /// <param name="property">Which digest — <c>rgbSha256</c> or <c>graySha256</c>.</param>
    /// <param name="bytes">The plane as read.</param>
    /// <returns><see langword="false"/> when the digest is absent or disagrees.</returns>
    /// <remarks>
    /// An absent digest is a miss rather than a pass: entries written before this field existed
    /// carry no digest, and treating "no digest" as "nothing to check" would leave exactly the
    /// entries this guards against unchecked. The cache is a CI-artefact tree, so re-earning one is
    /// a rasterisation and not a loss.
    /// </remarks>
    private static bool Matches(JsonElement page, string property, byte[] bytes) =>
        page.TryGetProperty(property, out JsonElement recorded)
        && string.Equals(recorded.GetString(), Sha256(bytes), StringComparison.Ordinal);

    /// <summary>The 24-bit sRGB plane's file name for one 1-based page.</summary>
    /// <param name="page">The page number.</param>
    /// <returns>The file name.</returns>
    internal static string RgbFileName(int page) =>
        "page-" + page.ToString("0000", CultureInfo.InvariantCulture) + ".rgb.png";

    /// <summary>The 8-bit grayscale plane's file name for one 1-based page.</summary>
    /// <param name="page">The page number.</param>
    /// <returns>The file name.</returns>
    internal static string GrayFileName(int page) =>
        "page-" + page.ToString("0000", CultureInfo.InvariantCulture) + ".gray.png";
}
