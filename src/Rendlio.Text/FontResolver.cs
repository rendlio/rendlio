using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §1's font resolution pipeline, for one conversion: a <see cref="FontKey"/> in, a
/// <see cref="ResolvedFont"/> out, memoised, with every substitution recorded at the moment it is
/// decided.
/// </summary>
/// <remarks>
/// <para>
/// <b>One instance per conversion.</b> The memo, the once-per-conversion warning cadence and the
/// dense <c>IrFontId</c> sequence are all per-conversion facts (FS-06 §1, FS-08 §3), so a shared
/// instance would leak one workbook's ids and warnings into the next.
/// </para>
/// <para>
/// <b>The six steps, first hit wins.</b> Steps 1 (fonts directory), 2 (system fonts), 3 (bundled)
/// and 6 (last resort) are here in full. Step 4 is the FS-06 §3 metric-substitution table behind
/// <see cref="IMetricSubstitutionTable"/>, which is empty until that table lands — so today a
/// family with no face in steps 1–3 falls through to step 6, which reports honestly (W5003,
/// a <c>fonts.substitutions[]</c> row and a <c>fonts.missing[]</c> entry) but names the last-resort
/// face rather than the metric-compatible one. Step 5, the per-script fallback chain, is reached
/// only from the shaping pipeline's re-resolution path (FS-06 §6 step 4) and belongs to that
/// change; nothing here can produce <see cref="FontSource.ScriptFallback"/>.
/// </para>
/// <para>
/// <b>Determinism.</b> Every source is walked in a stated order — FS-06 §1 step 1's
/// ordinal-case-insensitive filename sort for the scanned steps, the manifest's own order for the
/// bundled set — and nothing here reads the clock, the environment or a random source. Two runs
/// over the same directory and the same sequence of keys therefore produce the same faces, in the
/// same order, with the same ids (FS-00 §3 R4).
/// </para>
/// <para>
/// <b>Thread safety.</b> Every public member takes one lock, for the reason
/// <see cref="ReportBuilder"/> does: layout may resolve fonts from several sheets at once, and an
/// unsynchronised memo would hand two threads two different faces for one key — and, worse, two
/// <c>IrFontId</c>s for one face. Contention is irrelevant beside the work between calls, and the
/// first call for a font is the one that reads it from disk.
/// </para>
/// </remarks>
public sealed class FontResolver
{
    /// <summary>The family FS-06 §1 step 6 ends at, and §2 bundles: Carlito Regular.</summary>
    public const string LastResortFamily = "Carlito";

    /// <summary>IR <c>fonts[].weight</c> for a non-bold face (FS-08 §3).</summary>
    private const int RegularWeight = 400;

    /// <summary>IR <c>fonts[].weight</c> for a bold face (FS-08 §3).</summary>
    private const int BoldWeight = 700;

    /// <summary>
    /// The detail carried by every <c>F-TXT-resolution</c> approximation. Static, because FS-09 §6
    /// makes <c>detail</c> describe the rule that fired and not the occurrence — the requested and
    /// used families are in <c>fonts.substitutions[]</c>, which is where a reader looks for them.
    /// </summary>
    private const string SubstitutionDetail =
        "A requested font family was not available and resolution substituted another; "
        + "fonts.substitutions[] names each requested/used pair and its reason (FS-06 §1).";

    /// <summary>The detail carried by every <c>F-TXT-synthetic-style</c> occurrence.</summary>
    private const string SyntheticStyleDetail =
        "The requested style face was absent from a family that was otherwise matched, so an "
        + "available face of the same family was used. Synthetic bold and oblique are never "
        + "generated (FS-06 §1, §Scope).";

    /// <summary>
    /// FS-06 §1's style preference when the family matched but the exact face did not:
    /// Regular, Bold, Italic, BoldItalic, first available.
    /// </summary>
    private static readonly (bool Bold, bool Italic)[] StylePreference =
    [
        (false, false),
        (true, false),
        (false, true),
        (true, true),
    ];

    /// <summary>The three file extensions FS-06 §1 step 1 scans for.</summary>
    private static readonly string[] FontExtensions = [".ttf", ".otf", ".ttc"];

    private readonly object _gate = new();
    private readonly FontResolverOptions _options;
    private readonly ReportBuilder _report;
    private readonly FontWarningLedger _ledger = new();
    private readonly Dictionary<FontKey, ResolvedFont> _memo = [];
    private readonly Dictionary<FaceIdentity, int> _fontIds = [];
    private readonly List<ResolvedFont> _faces = [];

    private IReadOnlyList<FontCandidate>? _userDirectoryFaces;
    private IReadOnlyList<FontCandidate>? _systemFaces;
    private IReadOnlyList<FontCandidate>? _bundledFaces;

    /// <summary>
    /// Creates a resolver for one conversion.
    /// </summary>
    /// <param name="options">What this conversion may reach (FS-06 §1, FS-12 §16).</param>
    /// <param name="report">
    /// The run's accumulator. Its message table must carry <see cref="TextWarnings.Messages"/>, or
    /// the first W5xxx throws.
    /// </param>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    public FontResolver(FontResolverOptions options, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(report);
        _options = options;
        _report = report;
    }

    /// <summary>
    /// Every distinct face resolved so far, in <c>IrFontId</c> order — the IR's <c>fonts[]</c>
    /// (FS-08 §3).
    /// </summary>
    /// <remarks>
    /// A snapshot, not a view: resolution keeps appending, and a caller iterating the live list
    /// while another sheet resolves a new family would be iterating a list being mutated.
    /// </remarks>
    public IReadOnlyList<ResolvedFont> Faces
    {
        get
        {
            lock (_gate)
            {
                return [.. _faces];
            }
        }
    }

    /// <summary>
    /// Resolves one font request (FS-06 §1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Memoised: the same <paramref name="key"/> returns the very same instance, and the warnings
    /// and report entries a resolution produces are recorded once, on the first call for that key.
    /// A workbook whose every cell asks for the same missing family therefore produces one W5003
    /// and one <c>fonts.substitutions[]</c> row, which is FS-06 §1's cadence.
    /// </para>
    /// <para>
    /// <paramref name="location"/> is where the report should say the resolution happened —
    /// resolution is triggered per cell once layout exists, so the caller has one and this front
    /// never invents it. It reaches the feature entries and the located warnings; the fonts
    /// directory scan's own W5007s carry no location, because a file that could not be read is a
    /// fact about the run and not about the cell whose resolution happened to trigger the scan.
    /// </para>
    /// </remarks>
    /// <param name="key">The family and style the workbook asked for (FS-01 §6).</param>
    /// <param name="location">Where the request came from.</param>
    /// <returns>The resolved font.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="key"/> or <paramref name="location"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="key"/> carries no family. <c>FontKey</c> validates none of its members, and
    /// this is the public boundary that owns the check: an empty family can match nothing, so a
    /// request carrying one is the producer's defect rather than a workbook that needs a fallback.
    /// </exception>
    /// <exception cref="FormatException">
    /// A bundled face could not be read, which means the assembly's embedded assets and
    /// <c>Assets/manifest.json</c> disagree. Faces from the scanned sources never reach the caller
    /// this way — an unreadable one is W5007 and a skip (FS-06 §1 step 1).
    /// </exception>
    public ResolvedFont Resolve(FontKey key, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(location);

        if (string.IsNullOrEmpty(key.Family))
        {
            throw new ArgumentException("A font request carries no family name.", nameof(key));
        }

        lock (_gate)
        {
            if (_memo.TryGetValue(key, out ResolvedFont? memoised))
            {
                return memoised;
            }

            ResolvedFont resolved = ResolveUncached(key, location);
            _memo.Add(key, resolved);
            return resolved;
        }
    }

    /// <summary>
    /// The face behind one <c>IrFontId</c> — the accessor FS-07 §11 calls
    /// <c>typefaceFromFontId</c>, so the PNG rasteriser can turn an IR <c>TextRun</c>'s
    /// <c>fontId</c> back into bytes to build an <c>SKTypeface</c> from.
    /// </summary>
    /// <remarks>
    /// The instance returned is the first resolution that produced the face, so its
    /// <see cref="ResolvedFont.Requested"/> is whichever key asked for it first. Everything the
    /// accessor exists for — <see cref="ResolvedFont.FontBytes"/>,
    /// <see cref="ResolvedFont.SourceSha256"/> and the used family and style — is a property of the
    /// face and is the same for every key that resolves to it.
    /// </remarks>
    /// <param name="irFontId">The id, as it appears in IR <c>fonts[].id</c> and <c>TextRun.fontId</c>.</param>
    /// <returns>The face.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// No face carries that id yet. Ids are dense and assigned in first-use order, so this means
    /// the caller is ahead of resolution rather than that the id is wrong.
    /// </exception>
    public ResolvedFont GetFace(int irFontId)
    {
        lock (_gate)
        {
            if (irFontId < 0 || irFontId >= _faces.Count)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(irFontId),
                    irFontId,
                    $"Resolution has assigned {_faces.Count} font id(s) so far.");
            }

            return _faces[irFontId];
        }
    }

    /// <summary>
    /// Every resolved face as an IR font record, in id order — the IR's <c>fonts[]</c> (FS-08 §3).
    /// </summary>
    /// <returns>The records.</returns>
    public IReadOnlyList<IrFont> ToIrFonts()
    {
        lock (_gate)
        {
            return [.. _faces.Select(ToIrFont)];
        }
    }

    /// <summary>
    /// Maps one resolved face onto its IR font record (FS-08 §3).
    /// </summary>
    /// <remarks>
    /// The IR types are frozen at 1.0, so this populates <c>IrFont</c> and never changes it. The
    /// family is the <em>used</em> one, because <c>fonts[]</c> describes what will be drawn and
    /// embedded; what was asked for lives in the compat report's <c>fonts.substitutions[]</c>.
    /// Weight is 400 or 700 because FS-06 §1 resolves a face by two booleans — there is no third
    /// weight for it to carry, and inventing one would put a number in the IR that no font table
    /// was read for.
    /// </remarks>
    /// <param name="font">The resolved face.</param>
    /// <returns>The IR record.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    public static IrFont ToIrFont(ResolvedFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        return new IrFont(
            font.IrFontId,
            font.UsedFamily,
            font.UsedBold ? BoldWeight : RegularWeight,
            font.UsedItalic,
            font.SourceSha256);
    }

    private ResolvedFont ResolveUncached(FontKey key, ReportLocation location)
    {
        // Step 1 — the user fonts directories. Skipped entirely under the sandbox, from the policy
        // rather than from the options: RENDLIO_FONTS_DIR arrives from the environment, so an
        // option-level check alone would leave a route to a non-bundled font open (FS-12 §16.1).
        if (_options.Sandbox.AllowsUserFontDirectories
            && Select(UserDirectoryFaces(), key, location, gateEmbedding: true) is { } fromUserDirectory)
        {
            return Honoured(key, fromUserDirectory, FontSource.UserDir);
        }

        // Step 2 — the platform's fonts, only behind the opt-in flag and only outside the sandbox.
        if (_options.UseSystemFonts
            && _options.Sandbox.AllowsSystemFonts
            && Select(SystemFaces(), key, location, gateEmbedding: true) is { } fromSystem)
        {
            return Honoured(key, fromSystem, FontSource.System);
        }

        // Step 3 — the bundled set. No fsType gate: FS-06 §1 scopes it to steps 1–2, and §2's eight
        // faces are OFL and installable.
        if (Select(BundledFaces(), key, location, gateEmbedding: false) is { } fromBundled)
        {
            return Honoured(key, fromBundled, FontSource.Bundled);
        }

        // Step 4 — the FS-06 §3 table, whose substitute is then matched through the bundled set by
        // the same family and style rules as any other request.
        if (_options.MetricSubstitutions.Map(key.Family) is { } substitution)
        {
            var substituteKey = new FontKey(substitution.UsedFamily, key.Bold, key.Italic);
            if (Select(BundledFaces(), substituteKey, location, gateEmbedding: false) is { } substitute)
            {
                ReportSubstitution(key, substitution.UsedFamily, substitution.Reason, location, missing: false);
                return Create(
                    key,
                    substitute,
                    FontSource.MetricSubstitute,
                    substitution.UsedFamily,
                    substitution.Reason.ToToken());
            }
        }

        // Step 5 is the per-script fallback chain and is reached only by the shaping pipeline's
        // re-resolution of an uncovered cluster range (FS-06 §6 step 4), never from here.
        return LastResort(key, location);
    }

    private ResolvedFont LastResort(FontKey key, ReportLocation location)
    {
        var carlitoRegular = new FontKey(LastResortFamily, Bold: false, Italic: false);
        FontCandidate face = Select(BundledFaces(), carlitoRegular, location, gateEmbedding: false)
            ?? throw new InvalidOperationException(
                $"The bundled set carries no '{LastResortFamily}' Regular face, so FS-06 §1 step 6 "
                + "has nothing to end at. Assets/manifest.json and the embedded resources disagree.");

        ReportSubstitution(key, LastResortFamily, FontSubstitutionReason.Fallback, location, missing: true);
        return Create(
            key,
            face,
            FontSource.LastResort,
            LastResortFamily,
            FontSubstitutionReason.Fallback.ToToken());
    }

    /// <summary>
    /// FS-06 §1's family and style matching over one step's faces, with the fsType gate and the
    /// style-preference order applied and reported where they fire.
    /// </summary>
    private FontCandidate? Select(
        IReadOnlyList<FontCandidate> faces,
        FontKey key,
        ReportLocation location,
        bool gateEmbedding)
    {
        List<FontCandidate> matched = [];
        bool anyRestricted = false;

        foreach (FontCandidate face in faces)
        {
            if (!face.MatchesFamily(key.Family))
            {
                continue;
            }

            if (gateEmbedding && face.Flags.EmbeddingRestricted)
            {
                // Reported here rather than during the scan: FS-06 §1 puts the gate inside
                // resolution, and a restricted font nobody asked for was not rejected for anything.
                anyRestricted = true;
                continue;
            }

            matched.Add(face);
        }

        if (anyRestricted && _ledger.ShouldEmit(TextWarnings.EmbeddingRestricted, key.Family))
        {
            _report.Warn(TextWarnings.EmbeddingRestricted, WarningSeverity.Warn, [key.Family], location);
        }

        if (matched.Count == 0)
        {
            return null;
        }

        FontCandidate? exact = FirstWithStyle(matched, key.Bold, key.Italic);
        if (exact is not null)
        {
            return exact;
        }

        foreach ((bool bold, bool italic) in StylePreference)
        {
            FontCandidate? preferred = FirstWithStyle(matched, bold, italic);
            if (preferred is null)
            {
                continue;
            }

            ReportStyleDowngrade(key, preferred, location);
            return preferred;
        }

        // Unreachable while a face's style is two booleans: the four preferences exhaust them and
        // `matched` is non-empty. Stated rather than left to fall off the end, so a third style bit
        // would resolve to a reported downgrade instead of silently to nothing.
        ReportStyleDowngrade(key, matched[0], location);
        return matched[0];
    }

    private static FontCandidate? FirstWithStyle(List<FontCandidate> faces, bool bold, bool italic)
    {
        foreach (FontCandidate face in faces)
        {
            if (face.Flags.Bold == bold && face.Flags.Italic == italic)
            {
                return face;
            }
        }

        return null;
    }

    private void ReportStyleDowngrade(FontKey key, FontCandidate used, ReportLocation location)
    {
        string requested = TextWarnings.DescribeStyle(key.Bold, key.Italic);

        if (_ledger.ShouldEmit(
            TextWarnings.StyleFaceMissing,
            FontWarningLedger.StyleSubject(key.Family, requested)))
        {
            _report.Warn(
                TextWarnings.StyleFaceMissing,
                WarningSeverity.Info,
                [requested, key.Family, TextWarnings.DescribeStyle(used.Flags.Bold, used.Flags.Italic)],
                location);
        }

        // Recorded even though nothing was synthesised — because nothing was. FS-00 §7 makes
        // detection of forever-OUT content mandatory, and this is the one point in the engine where
        // a synthetic-bold or synthetic-oblique renderer would have been asked to run.
        // `approximated` per FS-09 §3: the text IS rendered, with a documented deviation (the wrong
        // weight or slant), which is that status's definition — `unsupported` is for content that
        // is "present in the file, not rendered".
        _report.Add(
            Features.F_TXT_SyntheticStyle,
            FeatureStatus.Approximated,
            location,
            SyntheticStyleDetail);
    }

    private void ReportSubstitution(
        FontKey key,
        string usedFamily,
        FontSubstitutionReason reason,
        ReportLocation location,
        bool missing)
    {
        _report.AddFontSubstitution(new FontSubstitution(key.Family, usedFamily, reason));

        if (missing)
        {
            // FS-06 §1: "Fonts requested but resolved only by step 5/6 also append the family to
            // fonts.missing[]" — a metric substitute was found, a last resort was not.
            _report.AddMissingFont(key.Family);
        }

        string code = WarningFor(reason);
        if (_ledger.ShouldEmit(code, FontWarningLedger.SubstitutionSubject(key.Family, reason)))
        {
            _report.Warn(code, SeverityFor(reason), [key.Family, usedFamily], location);
        }

        _report.Add(Features.F_TXT_Resolution, FeatureStatus.Approximated, location, SubstitutionDetail);
    }

    /// <summary>The code FS-06's warning table pairs with each substitution reason.</summary>
    private static string WarningFor(FontSubstitutionReason reason) => reason switch
    {
        FontSubstitutionReason.MetricSubstitute => TextWarnings.MetricCompatibleSubstitution,
        FontSubstitutionReason.MissingDefault => TextWarnings.NoMetricCompatibleSubstitute,
        FontSubstitutionReason.Fallback => TextWarnings.FontNotAvailable,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };

    /// <summary>The severity FS-06's warning table gives each of those codes.</summary>
    private static WarningSeverity SeverityFor(FontSubstitutionReason reason) =>
        reason == FontSubstitutionReason.MetricSubstitute ? WarningSeverity.Info : WarningSeverity.Warn;

    private ResolvedFont Honoured(FontKey key, FontCandidate face, FontSource source) =>
        // The family was honoured, so UsedFamily is the requested spelling verbatim: FS-06 §1's
        // reporting contract turns on `UsedFamily != Requested.Family`, and echoing the font's own
        // name-table spelling would make a case difference read as a substitution.
        Create(key, face, source, key.Family, substitutionReason: null);

    private ResolvedFont Create(
        FontKey key,
        FontCandidate face,
        FontSource source,
        string usedFamily,
        string? substitutionReason)
    {
        // A face is distinct by exactly the tuple IrFont carries, so one id means one fonts[] row:
        // two families that both fall back to Carlito Regular share an id and are embedded once,
        // and two spellings of one requested family do not, because the IR records the family that
        // will be drawn.
        //
        // Every ResolvedFont from one face shares that face's byte array, because the scan that
        // produced it read the file once. Within a conversion that is what the memo means anyway;
        // across conversions nothing is shared, because a resolver holds its own scans and
        // BundledFontFace.ReadBytes hands out a fresh array per call.
        var identity = new FaceIdentity(usedFamily, face.Flags.Bold, face.Flags.Italic, face.Sha256);

        if (_fontIds.TryGetValue(identity, out int existing))
        {
            return new ResolvedFont(
                existing,
                key,
                usedFamily,
                face.Flags.Bold,
                face.Flags.Italic,
                source,
                substitutionReason,
                face.Bytes,
                face.Sha256);
        }

        var resolved = new ResolvedFont(
            _faces.Count,
            key,
            usedFamily,
            face.Flags.Bold,
            face.Flags.Italic,
            source,
            substitutionReason,
            face.Bytes,
            face.Sha256);

        _fontIds.Add(identity, resolved.IrFontId);
        _faces.Add(resolved);
        return resolved;
    }

    private IReadOnlyList<FontCandidate> UserDirectoryFaces() =>
        _userDirectoryFaces ??= Scan(UserDirectoryHandles(), reportUnreadable: true);

    private IReadOnlyList<FontCandidate> SystemFaces() =>
        _systemFaces ??= Scan(Sorted(_options.SystemFonts.Enumerate()), reportUnreadable: false);

    private IReadOnlyList<FontCandidate> BundledFaces()
    {
        if (_bundledFaces is not null)
        {
            return _bundledFaces;
        }

        // In the manifest's own order, which BundledFonts documents as part of the contract — not
        // re-sorted, because that order is already a stated one and FS-06 §1 step 1's sort is
        // stated for the directory scan it exists to make deterministic.
        List<FontCandidate> faces = [];
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            // No catch: a bundled face that cannot be read is a broken build, not a user's file, and
            // W5007 would tell the user about a fonts directory they never named.
            faces.Add(FontCandidate.Read(face.ResourceName, face.ReadBytes()));
        }

        _bundledFaces = faces;
        return faces;
    }

    /// <summary>
    /// FS-06 §1 step 1's scan: every <c>.ttf</c>/<c>.otf</c>/<c>.ttc</c> directly under each
    /// configured directory, each directory sorted on its own.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Sorted per directory rather than across all of them, so the caller's directory order is the
    /// precedence between directories — which is what a repeatable <c>--fonts-dir</c> means. Within
    /// one directory the order is the FS's: ordinal-case-insensitive by file name, then ordinal, so
    /// two names differing only in case — which a case-sensitive filesystem allows and Windows does
    /// not — resolve in the same order on both (docs/DEVELOPMENT.md §6 row 2). Enumeration order
    /// is never relied on.
    /// </para>
    /// <para>
    /// A directory that does not exist contributes nothing. Whether to tell the user about a
    /// <c>--fonts-dir</c> that names nothing is FS-10's question about its own flag, and answering
    /// it here would answer it for <c>RENDLIO_FONTS_DIR</c> too.
    /// </para>
    /// </remarks>
    private IEnumerable<FontFileHandle> UserDirectoryHandles()
    {
        foreach (string directory in _options.FontDirectories)
        {
            foreach (FontFileHandle handle in Sorted(FontFilesIn(directory)))
            {
                yield return handle;
            }
        }
    }

    /// <summary>
    /// The font files directly under one directory, or none when it cannot be listed.
    /// </summary>
    /// <remarks>
    /// <see cref="Directory.Exists"/> already answers <see langword="false"/> for a directory the
    /// process may not read — it swallows the access failure — so the enumeration is guarded the
    /// same way rather than differently: a directory that cannot be listed contributes nothing, and
    /// a conversion is not ended by a path the caller supplied. What is left for the guard to catch
    /// is the race between the two, and an I/O failure part-way through a listing.
    /// </remarks>
    private static List<FontFileHandle> FontFilesIn(string directory)
    {
        List<FontFileHandle> handles = [];
        if (!Directory.Exists(directory))
        {
            return handles;
        }

        try
        {
            foreach (string path in Directory.EnumerateFiles(directory))
            {
                if (!IsFontFile(path))
                {
                    continue;
                }

                string file = path;
                handles.Add(new FontFileHandle(Path.GetFileName(path), () => File.ReadAllBytes(file)));
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Whatever was already listed stands: a directory half-read is still more than none,
            // and the files in it are the ones FS-06 §1 step 1's sort then orders.
        }

        return handles;
    }

    /// <summary>
    /// Whether the file name carries one of FS-06 §1 step 1's three extensions.
    /// </summary>
    /// <remarks>
    /// Case-insensitively: a case-sensitive filesystem happily holds <c>Font.TTF</c>, and a scan
    /// that matched only the lowercase spelling would find the user's font on Windows and not on
    /// Linux (docs/DEVELOPMENT.md §6 row 2).
    /// </remarks>
    private static bool IsFontFile(string path)
    {
        string extension = Path.GetExtension(path);
        foreach (string candidate in FontExtensions)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(extension, candidate))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<FontFileHandle> Sorted(IEnumerable<FontFileHandle> handles) =>
        handles
            .OrderBy(static handle => handle.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static handle => handle.Name, StringComparer.Ordinal);

    private List<FontCandidate> Scan(IEnumerable<FontFileHandle> handles, bool reportUnreadable)
    {
        List<FontCandidate> faces = [];

        foreach (FontFileHandle handle in handles)
        {
            byte[] bytes;
            try
            {
                bytes = handle.Read();
            }
            catch (Exception failure) when (failure is IOException
                or UnauthorizedAccessException
                or NotSupportedException)
            {
                ReportUnreadable(handle, reportUnreadable);
                continue;
            }

            try
            {
                faces.Add(FontCandidate.Read(handle.Name, bytes));
            }
            catch (SfntFormatException)
            {
                // Includes a `.ttc` collection: FS-06 OPEN-7 has to settle which face of a
                // collection resolution uses before one can be read, and until it does the reader
                // refuses the header rather than defaulting to face 0. So a collection in a fonts
                // directory is reported as unreadable and skipped — the documented fallback, not a
                // guess about which face was meant.
                ReportUnreadable(handle, reportUnreadable);
            }
        }

        return faces;
    }

    /// <summary>
    /// W5007 for a file in a fonts directory, and silence for a platform face.
    /// </summary>
    /// <remarks>
    /// FS-06 §1 gives step 1 the code and step 2 none, and W5007's message says "in fonts
    /// directory" in so many words — so reporting a platform face through it would tell the user
    /// about a directory they did not name. The scan is memoised, so each file is visited once and
    /// warns at most once. No location: the file is a fact about the run, not about the cell whose
    /// resolution happened to trigger the scan.
    /// </remarks>
    private void ReportUnreadable(FontFileHandle handle, bool reportUnreadable)
    {
        if (reportUnreadable)
        {
            _report.Warn(TextWarnings.FontFileUnreadable, WarningSeverity.Warn, [handle.Name]);
        }
    }

    /// <summary>
    /// What makes two resolutions the same face, and therefore the same <c>IrFontId</c>: exactly
    /// the tuple <c>IrFont</c> carries beside its id (FS-08 §3).
    /// </summary>
    private readonly record struct FaceIdentity(string Family, bool Bold, bool Italic, string Sha256);
}
