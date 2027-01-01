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
/// <b>The steps, first hit wins.</b> Steps 1 (fonts directory), 2 (system fonts), 3 (bundled),
/// 4 (the FS-06 §3 metric-substitution table, behind <see cref="IMetricSubstitutionTable"/> and
/// defaulting to <see cref="MetricSubstitutionTable"/>'s eleven rows), 5b (the family-class
/// fallback, behind <see cref="IFamilyClassTable"/>) and 6 (last resort) are here in full. Step 5,
/// the chain for characters the font in use lacks, is <see cref="ResolveScriptFallback"/> and is
/// reached only from the shaping pipeline's re-resolution of an uncovered cluster range (FS-06 §6
/// step 4), never from <see cref="Resolve"/>.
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
    /// The detail carried by every <c>F-TXT-resolution</c> approximation — a substitution whose
    /// reason is <c>missing-default</c> or <c>fallback</c>, per FS-06 §3.1. Static, because FS-09 §6
    /// makes <c>detail</c> describe the rule that fired and not the occurrence — the requested and
    /// used families are in <c>fonts.substitutions[]</c>, which is where a reader looks for them.
    /// </summary>
    /// <remarks>
    /// One sentence for a family that is not there and for one that is there and lacks some characters
    /// (§6.4), because <see cref="ReportBuilder.Add"/> keeps one detail for a feature and a status: of two
    /// sentences a workbook with both cases would show whichever came first.
    /// </remarks>
    private const string SubstitutionDetail =
        "Text is drawn in another font family than the one requested, because that family was not available or "
        + "lacks some of the characters; the metrics differ, so advances, and the text widths and breaks derived "
        + "from them, move; fonts.substitutions[] names each requested/used pair and its reason.";

    /// <summary>
    /// The detail carried by every <c>F-TXT-resolution</c> <c>rendered</c> entry, from
    /// <em>both</em> of its writers — <see cref="Honoured"/>, where the requested family itself was
    /// found, and <see cref="ReportSubstitution"/>, where a <c>metric-substitute</c> row answered
    /// it (FS-06 §3.1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>One wording, because there is one aggregate.</b> <see cref="ReportBuilder.Add"/> keys on
    /// <c>(featureId, status)</c> and keeps the first non-null detail, so two writers with two
    /// wordings would give a workbook that took both paths one entry whose count sums them under a
    /// sentence describing whichever fired first — which FS-09 §6 (<c>detail</c> describes the rule
    /// that fired) and FS-09 §3 both forbid. The case is ordinary rather than exotic: a workbook
    /// naming a bundled family in one style record and Calibri in another takes both paths in one
    /// conversion.
    /// </para>
    /// <para>
    /// So the sentence states the rule the two paths <em>share</em>, which is a real one and is the
    /// whole of what this grade claims: resolution delivered the requested family's geometry. Which
    /// of the two happened, per family, is <c>fonts.substitutions[]</c>'s to say — FS-06 §1 hangs
    /// that row on <c>UsedFamily != Requested.Family</c>, so a faithful resolution contributes none
    /// and a substitution contributes one — and §3's own id, <c>F-TXT-metric-subst</c>, is recorded
    /// on the substitution path alone.
    /// </para>
    /// <para>
    /// <b>It stops at the family, because that is where the rule stops (FS-06 §3.1).</b> Each of the
    /// two paths is itself two: the family is answered, and then FS-06 §1's style-preference order
    /// picks a face of it, which is the <em>exact</em> face or the first available one. A regular
    /// face standing in for a bold request states different advances, so a sentence claiming the
    /// page is the request's <em>tout court</em> would be false on every downgraded occurrence — and
    /// would contradict the <c>F-TXT-synthetic-style</c> <c>approximated</c> entry
    /// <see cref="ReportStyleDowngrade"/> records for the same run, which FS-09 §6 forbids of one
    /// report. So the wording claims the family's geometry, names the id that carries the rest, and
    /// is true of all of its occurrences.
    /// </para>
    /// </remarks>
    private const string FaithfulResolutionDetail =
        "The font the workbook asks for was found, or one whose letters are as wide stands in its "
        + "place, so no width, line break or page moves for want of it and at most the shapes of "
        + "the letters differ. Where the family has no bold or italic face of its own, another "
        + "face of the family is used and " + Features.F_TXT_SyntheticStyle + " carries that "
        + "deviation. fonts.substitutions[] names any requested/used pair.";

    /// <summary>
    /// The detail carried by every <c>F-TXT-metric-subst</c> <c>approximated</c> occurrence. Static
    /// for the same reason <see cref="SubstitutionDetail"/> is: FS-09 §6 makes <c>detail</c>
    /// describe the rule that fired, and the two families are in <c>fonts.substitutions[]</c>.
    /// </summary>
    /// <remarks>
    /// The column-width clause is W5001's, word for word and hedged the same way, because the two
    /// sentences land in one report and a reader owed one rule cannot be handed two. It stopped
    /// saying widths drift on 2026-11-28: FS-03 OPEN-1's sweep measured Excel's own MDW for Aptos
    /// and Aptos Narrow, so those two rows keep Excel's column grid while the outlines change. It
    /// is hedged rather than flat for the reason W5001's is — four families reach this line, only
    /// two are in FS-03 §2.1's table, and this module sees a family and not a sheet.
    /// </remarks>
    private const string MetricSubstitutionDetail =
        "A bundled font whose letters are not as wide stands in the place of the font the workbook "
        + "asks for, so the letters differ from Excel's and lines may break elsewhere; "
        + "column widths follow Excel's own metrics for the requested font where they are known. "
        + "fonts.substitutions[] names each requested/used pair.";

    /// <summary>
    /// The detail carried by every <c>F-TXT-metric-subst</c> <c>rendered</c> entry — FS-06 §3's
    /// <c>metric-substitute</c> rows, which §3.1 grades on what they change rather than on the fact
    /// that they fired.
    /// </summary>
    /// <remarks>
    /// Bounded to the mapping for the reason <see cref="FaithfulResolutionDetail"/> is bounded to
    /// the family, and the case is reachable with the bundled set alone: §2 gives Selawik an upright
    /// weight pair and no italic, so an <em>italic</em> Segoe UI request takes a
    /// <c>metric-substitute</c> row and is then served by an upright Selawik. The advances that reach
    /// the page are not the request's, and what moved them was FS-06 §1's style-preference order and
    /// not §3's table.
    /// </remarks>
    private const string MetricCompatibleSubstitutionDetail =
        "A bundled font whose letters are as wide stands in the place of the font the workbook "
        + "asks for, so no width, line break or page moves and only the shapes of the letters "
        + "differ. Where it has no bold or italic face, another face of its own is used and "
        + Features.F_TXT_SyntheticStyle + " carries that deviation. fonts.substitutions[] names "
        + "each requested/used pair.";

    /// <summary>
    /// The opening of every <c>F-TXT-synthetic-style</c> detail; <see cref="SyntheticStyleDetail"/>
    /// completes it with what was actually synthesised.
    /// </summary>
    private const string SyntheticStyleDetailPrefix =
        "The font has no face of the requested style, so the nearest face it has was used and ";

    /// <summary>
    /// The tail of the detail for a downgrade with nothing to synthesise (FS-06 §14.3): the face
    /// carries an attribute the request did not ask for, and no renderer removes one.
    /// </summary>
    private const string SyntheticStyleNothingToSynthesise =
        "nothing was synthesised — the face carries a weight or slant the request did not ask for, and neither "
        + "is removable.";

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

    /// <summary>
    /// The same for a bold italic request, where Excel keeps what a face can give: the Bold one, slanted,
    /// before the Italic one, emboldened, and the Regular one last (measured, FS-06 §1).
    /// </summary>
    private static readonly (bool Bold, bool Italic)[] BoldItalicPreference =
    [
        (true, false),
        (false, true),
        (false, false),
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

    /// <summary>FS-06 §6.4's bundled families, per requested style.</summary>
    private readonly Dictionary<(bool Bold, bool Italic), IReadOnlyList<FallbackFamily>> _bundledFallbacks = [];

    /// <summary>The families of the user's fonts in FS-06 §10's order, per requested style and kind of font.</summary>
    private readonly Dictionary<(bool Bold, bool Italic, FontFamilyClass Kind), IReadOnlyList<FallbackFamily>> _ownFallbacks = [];

    /// <summary>What a face in use says of itself, by its digest: serif, sans, fixed pitch, or nothing.</summary>
    private readonly Dictionary<string, FontFamilyClass?> _kinds = new(StringComparer.Ordinal);

    /// <summary>
    /// The hops recorded at <see cref="_hopLocation"/>. Of one place only: a workbook may have a million
    /// cells with such letters, and the calls that draw one cell come one after the other.
    /// </summary>
    private readonly HashSet<(FontKey Requested, string Family)> _hops = [];

    private ReportLocation? _hopLocation;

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
    /// A resolver over the same sources that tells another accumulator what it finds: for text that is measured and may never
    /// be drawn.
    /// </summary>
    /// <param name="report">The other accumulator, of which the constructor asks the same.</param>
    /// <returns>A resolver with ids and a memory of its own. Files that this one has found are not looked for again.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    public FontResolver ReportingTo(ReportBuilder report)
    {
        lock (_gate)
        {
            return new FontResolver(_options, report)
            {
                _userDirectoryFaces = _userDirectoryFaces,
                _systemFaces = _systemFaces,
                _bundledFaces = _bundledFaces,
            };
        }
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
    /// <paramref name="key"/> carries no family, or none but whitespace. <c>FontKey</c> validates
    /// none of its members, and this is the public boundary that owns the check: FS-06 §1 matches
    /// families trimmed, so a request padded down to nothing can match nothing, and one carrying it
    /// is the producer's defect rather than a workbook that needs a fallback.
    /// </exception>
    /// <exception cref="FormatException">
    /// A bundled face could not be read, which means the assembly's embedded assets and
    /// <c>Assets/manifest.json</c> disagree. Faces from the scanned sources never reach the caller
    /// this way — an unreadable one is W5007 and a skip (FS-06 §1 step 1).
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A bundled face's embedded resource is missing, or the bundled set carries no Carlito Regular
    /// for step 6 to end at. The same broken build as the <see cref="FormatException"/> above, seen
    /// one layer earlier — nothing a caller can pass produces either.
    /// </exception>
    public ResolvedFont Resolve(FontKey key, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(location);

        if (string.IsNullOrWhiteSpace(key.Family))
        {
            throw new ArgumentException("A font request carries no family name.", nameof(key));
        }

        lock (_gate)
        {
            if (_memo.TryGetValue(key, out ResolvedFont? memoised))
            {
                return memoised;
            }

            // Trimmed once, here, and every step below sees only the trimmed spelling. FS-06 §1
            // matches trimmed, so the padding is not part of the family the workbook named: leaving
            // it on would put it in IR fonts[].family, which FS-08 §3 defines as "resolved family
            // actually used" — the one thing the matcher has just decided the family is not. Case
            // is left exactly as asked, because §1's reporting contract turns on
            // `UsedFamily != Requested.Family` and echoing the font's own spelling would make a
            // case difference read as a substitution.
            ResolvedFont resolved = ResolveUncached(key with { Family = key.Family.Trim() }, location);
            _memo.Add(key, resolved);
            return resolved;
        }
    }

    /// <summary>
    /// The face behind one <c>IrFontId</c> — the accessor FS-07 §11 names for the
    /// <c>fontId</c> lookup, so the PNG rasteriser can turn an IR <c>TextRun</c>'s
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
    /// Every face this run's sources offer, in FS-06 §1's own step and scan order — the table
    /// <c>rendlio sheets fonts list</c> prints (FS-10 §3).
    /// </summary>
    /// <returns>
    /// The listing: step 1's directories in the order they were given, then step 2's platform set
    /// when <c>--use-system-fonts</c> was passed, then step 3's bundled eight. Empty only if the
    /// bundled set is.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Enumeration, not resolution.</b> Nothing here answers a <see cref="FontKey"/>, so nothing
    /// here reports: no substitution, no W5008, no <c>fonts.substitutions[]</c> row. Steps 4–6 —
    /// the FS-06 §3 table, the script fallback and the last resort — are not enumerable at all,
    /// because each of them answers a request rather than offering faces; §3's table is a separate
    /// half of the printed output and comes from <see cref="MetricSubstitutionTable"/> directly.
    /// </para>
    /// <para>
    /// <b>The same sources, the same order, the same gates.</b> It walks the three memoised scans
    /// <see cref="Resolve"/> walks, behind the same two sandbox capabilities (FS-12 §16.1–2), so a
    /// face that appears here is a face a request could reach and a face that does not, could not.
    /// The one thing it does differently is the fsType gate: a restricted face is <em>listed</em>
    /// and flagged (<see cref="FontFaceListing.EmbeddingRestricted"/>) rather than omitted,
    /// because §3 makes this command a support tool — "run it and paste the output" — and a font
    /// silently missing from the table is the one answer that tool must not give. The gate itself
    /// is unchanged: the flag is the same <c>OS/2.fsType</c> bit, read on the same steps 1–2 and
    /// never on the bundled set, that makes <see cref="Select"/> skip the face.
    /// </para>
    /// <para>
    /// A file the scan cannot read is not here either — it never became a candidate — and it has
    /// already produced its W5007 through the same ledger a conversion uses.
    /// </para>
    /// </remarks>
    public IReadOnlyList<FontFaceListing> Inventory()
    {
        lock (_gate)
        {
            List<FontFaceListing> listing = [];

            // Step 1, and the sandbox capability rather than the option: RENDLIO_FONTS_DIR arrives
            // from the environment, so an option-level check alone would leave a route to a
            // non-bundled font open (FS-12 §16.1). Exactly the test ResolveUncached makes.
            if (_options.Sandbox.AllowsUserFontDirectories)
            {
                List(listing, UserDirectoryFaces(), FontSource.UserDir, StepRules.UserDirectory);
            }

            if (_options.UseSystemFonts && _options.Sandbox.AllowsSystemFonts)
            {
                List(listing, SystemFaces(), FontSource.System, StepRules.SystemFonts);
            }

            List(listing, BundledFaces(), FontSource.Bundled, StepRules.Bundled);
            return listing;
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

    /// <summary>
    /// FS-06 §1 step 5 — the fallback chain, reached only by FS-06 §6 step 4's re-resolution of a
    /// cluster range the resolved font's <c>cmap</c> does not cover.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The bundled set first, one family for the whole range.</b> The candidate set is coverage, not
    /// name: the bundled families in <c>Assets/manifest.json</c>'s own order, style-matched to the
    /// request, and the first that covers every character of the range. Without fonts of the user's that is
    /// the whole chain, and it ends at step 6's Carlito.
    /// </para>
    /// <para>
    /// <b>Then the fonts the user has given or allowed</b> (steps 1 and 2), and there the range is divided,
    /// as Excel divides it: a cluster stays with the font of the one before it as long as that has it, and
    /// where it has not, the first font of the order that has the cluster takes over. The order is
    /// <see cref="FallbackOrder"/>, then every other family in the order of the scan; step 1 as a whole
    /// comes before step 2. A range is divided and not given to one font as a whole because one character
    /// no font has would otherwise turn all of its neighbours into boxes. A private-use character is not
    /// looked for in these fonts: it is a sign of the font it was typed in, and in another one a random picture.
    /// </para>
    /// <para>
    /// <b>Not memoised.</b> <see cref="Resolve"/>'s memo answers a <see cref="FontKey"/>; this
    /// answers a key <em>and</em> a set of characters, and caching it under the key alone would
    /// hand the next range whichever font the first one happened to need. The ledger, the id
    /// sequence and the report are shared with <see cref="Resolve"/> — which is the point: a
    /// fallback that reported through a mechanism of its own would produce a second W5003 for a
    /// family that already has one.
    /// </para>
    /// <para>
    /// <b>What it reports.</b> When a face covers characters and its family is another than the one the
    /// request is drawn with, the characters really go to another font. That is a substitution and takes
    /// FS-06 §1's reporting contract through the same call <see cref="Resolve"/>'s step 6 uses: a
    /// <c>fonts.substitutions[]</c> row with reason <c>fallback</c>, one warning per conversion, and an
    /// <c>F-TXT-resolution</c> <c>approximated</c> occurrence. The warning is W5003 for a family nothing
    /// before the chain answered, and W5010 for one that is in use and lacks these characters: "not
    /// available" would be false of it.
    /// </para>
    /// <para>
    /// <b>Once for a cell, and only for one that is drawn.</b> The layout asks how wide a text is before it
    /// draws it, and some of what it asks about is never drawn (<see cref="TextShaper.Measure"/>). Nor is a
    /// cell that a repeated title band draws on every page another cell. <paramref name="report"/> is that
    /// answer; which font was chosen does not depend on it.
    /// </para>
    /// <para>
    /// <b>Nothing is reported where nothing went anywhere.</b> When no face covers the characters, step 6
    /// draws a box, and §6.7's W5004 says so; that the box is Carlito's is no substitution anybody could
    /// act on. When the covering family is the requested one, or the one its substitute already is, the
    /// text stays in the font the report names already.
    /// </para>
    /// <para>
    /// <b><c>fonts.missing[]</c> is the one part of that contract this does not always take.</b>
    /// §1 appends the family only for a font "resolved <em>only</em> by step 5/6", and a hop is per
    /// uncovered <em>range</em> rather than per request — so a family steps 1–4 already answered is
    /// in <c>fonts[]</c>, in use, and not missing however few clusters the chain had to re-resolve.
    /// <see cref="ResolvedBeforeStepFive"/> is that test, and it is why this method reads the memo.
    /// </para>
    /// </remarks>
    /// <param name="key">The family and style the workbook asked for, as <see cref="Resolve"/> received it.</param>
    /// <param name="clusters">
    /// The uncovered range, cluster by cluster: the Unicode scalar values of each. A face takes a cluster
    /// only by covering all of it.
    /// </param>
    /// <param name="location">Where the request came from.</param>
    /// <param name="report">Whether these characters are drawn now, and for the first time.</param>
    /// <returns>
    /// The faces to shape the range with, in the range's order, each with how many clusters are its own.
    /// Together they are all of the range; the chain ends at step 6, which takes what nothing covers.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> carries no family, or none but whitespace.</exception>
    /// <exception cref="InvalidOperationException">
    /// The bundled set carries no Carlito for step 6 to end at — a broken build, as in
    /// <see cref="Resolve"/>.
    /// </exception>
    internal IReadOnlyList<FallbackRun> ResolveScriptFallback(
        FontKey key,
        IReadOnlyList<IReadOnlyList<int>> clusters,
        ReportLocation location,
        bool report = true)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(clusters);
        ArgumentNullException.ThrowIfNull(location);

        if (string.IsNullOrWhiteSpace(key.Family))
        {
            throw new ArgumentException("A font request carries no family name.", nameof(key));
        }

        // Trimmed here for the same reason Resolve trims: FS-06 §1 matches trimmed, so the padding
        // is not part of the family the workbook named, and it must not reach IR fonts[].family.
        FontKey requested = key with { Family = key.Family.Trim() };

        lock (_gate)
        {
            // Both spellings of the key, because Resolve memoises under the key it was handed and trims
            // only inside; a caller that trimmed before one call and not the other would otherwise get an
            // answer that depends on padding.
            ResolvedFont? inUse = Memoised(key) ?? Memoised(requested);

            IReadOnlyList<FallbackFamily> bundled = BundledFallbacks(requested);
            int[] range = [.. clusters.SelectMany(static cluster => cluster)];

            // The chain asks each bundled family for the requested STYLE, so a family that
            // matched but lacks the face is FS-06 §1's style downgrade and §14 runs over it,
            // reported against the chosen family's name. ADR-018 made that reachable: Selawik
            // ships an upright weight pair and no italic, so an italic range this family DOES
            // cover is drawn sheared and says so. A family the search walks past says nothing at
            // all, because `Select` only carries the downgrade and `Create` — which a discarded
            // candidate never reaches — is what reports it.
            if (FirstCovering(bundled, range, location) is { } whole)
            {
                return [new FallbackRun(clusters.Count, FallbackTo(requested, whole, location, inUse, report))];
            }

            IReadOnlyList<FallbackFamily> own = OwnFallbacks(requested, inUse);
            if (own.Count == 0)
            {
                return [new FallbackRun(clusters.Count, FallbackTo(requested, null, location, inUse, report))];
            }

            List<(int Clusters, FallbackFamily? Family)> parts = [];
            foreach (IReadOnlyList<int> cluster in clusters)
            {
                FallbackFamily? before = parts.Count > 0 ? parts[^1].Family : null;
                FallbackFamily? family;
                if (cluster.Any(IsPrivateUse))
                {
                    family = FirstCovering(bundled, cluster, location);
                }
                else if (before is not null && before.Covers(cluster))
                {
                    family = before;
                }
                else
                {
                    family = FirstCovering(bundled, cluster, location) ?? FirstCovering(own, cluster, location);
                }

                if (parts.Count > 0 && ReferenceEquals(family, before))
                {
                    parts[^1] = (parts[^1].Clusters + 1, family);
                }
                else
                {
                    parts.Add((1, family));
                }
            }

            return [.. parts.Select(part =>
                new FallbackRun(part.Clusters, FallbackTo(requested, part.Family, location, inUse, report)))];
        }
    }

    /// <summary>Whether Unicode leaves a character's meaning to whoever made the font.</summary>
    private static bool IsPrivateUse(int codePoint) =>
        codePoint is (>= 0xE000 and <= 0xF8FF) or (>= 0xF_0000 and <= 0xF_FFFD) or (>= 0x10_0000 and <= 0x10_FFFD);

    /// <summary>
    /// The first family that has a glyph for every one of these characters and whose face can be used.
    /// </summary>
    /// <remarks>
    /// The scan knows what a face covers and not whether all of it can be read, nor whether its licence
    /// lets it into a document. Both are asked when a family is first needed, by the same
    /// <see cref="Select"/> every other step goes through: a face it refuses costs its W5007 or W5008 there,
    /// and whatever the family has beside it is asked again.
    /// </remarks>
    private FallbackFamily? FirstCovering(
        IReadOnlyList<FallbackFamily> families,
        IReadOnlyList<int> codePoints,
        ReportLocation location)
    {
        foreach (FallbackFamily family in families)
        {
            if (!family.Covers(codePoints))
            {
                continue;
            }

            if (!family.Settled)
            {
                family.Settle(Select(family.Faces, family.Key, location, family.Rules));
                if (!family.Covers(codePoints))
                {
                    continue;
                }
            }

            return family;
        }

        return null;
    }

    /// <summary>The bundled families as fallbacks for one style, in <c>Assets/manifest.json</c>'s order.</summary>
    private IReadOnlyList<FallbackFamily> BundledFallbacks(FontKey requested)
    {
        if (!_bundledFallbacks.TryGetValue((requested.Bold, requested.Italic), out IReadOnlyList<FallbackFamily>? families))
        {
            List<FallbackFamily> built = [];
            foreach (string name in BundledFamilies())
            {
                AddFallback(built, name, requested, FontSource.Bundled, BundledFaces(), StepRules.Bundled);
            }

            families = built;
            _bundledFallbacks.Add((requested.Bold, requested.Italic), families);
        }

        return families;
    }

    /// <summary>
    /// The families of the fonts the user has given or allowed, in the order they are asked for a letter
    /// the font in use does not have (FS-06 §10). Empty without such fonts, and in the sandbox.
    /// </summary>
    private IReadOnlyList<FallbackFamily> OwnFallbacks(FontKey requested, ResolvedFont? inUse)
    {
        bool directories = _options.Sandbox.AllowsUserFontDirectories && _options.FontDirectories.Count > 0;
        bool system = _options.UseSystemFonts && _options.Sandbox.AllowsSystemFonts;
        if (!directories && !system)
        {
            return [];
        }

        FontFamilyClass kind = KindOf(requested, inUse);
        if (_ownFallbacks.TryGetValue((requested.Bold, requested.Italic, kind), out IReadOnlyList<FallbackFamily>? families))
        {
            return families;
        }

        List<FallbackFamily> built = [];
        if (directories)
        {
            AddSource(FontSource.UserDir, UserDirectoryFaces(), StepRules.UserDirectory);
        }

        if (system)
        {
            AddSource(FontSource.System, SystemFaces(), StepRules.SystemFonts);
        }

        _ownFallbacks.Add((requested.Bold, requested.Italic, kind), built);
        return built;

        void AddSource(FontSource source, IReadOnlyList<FontCandidate> faces, StepRules rules)
        {
            HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
            foreach (string name in FallbackOrder.For(kind))
            {
                AddFallback(built, name, requested, source, faces, rules);
                seen.Add(name);
            }

            foreach (FontCandidate face in faces)
            {
                if (seen.Add(face.DisplayFamily))
                {
                    AddFallback(built, face.DisplayFamily, requested, source, faces, rules);
                }
            }
        }
    }

    /// <summary>Puts one family of one source at the end of a chain, if the source has it.</summary>
    private static void AddFallback(
        List<FallbackFamily> chain,
        string name,
        FontKey requested,
        FontSource source,
        IReadOnlyList<FontCandidate> faces,
        StepRules rules)
    {
        List<FontCandidate> matched = Matching(faces, name);
        if (matched.Count == 0)
        {
            return;
        }

        // A family whose every face forbids embedding stays in the chain, so that the search gets to it, is
        // refused, and the report says why a font that has the letter was not used.
        List<FontCandidate> allowed = rules.GateEmbedding
            ? matched.FindAll(static face => !face.Flags.EmbeddingRestricted)
            : matched;
        FontKey key = requested with { Family = name };
        FontCandidate likely = ChooseStyle(allowed.Count > 0 ? allowed : matched, key, rules, out bool downgraded);
        chain.Add(new FallbackFamily(key, source, faces, rules, new StepFace(likely, downgraded ? key : null)));
    }

    /// <summary>
    /// Which row of FS-06 §10's table a request takes: what the face in use says of itself, else what FS-06
    /// §1 step 5b's name table says of the family, else sans.
    /// </summary>
    private FontFamilyClass KindOf(FontKey requested, ResolvedFont? inUse)
    {
        FontFamilyClass? stated = null;
        if (inUse is not null && !_kinds.TryGetValue(inUse.SourceSha256, out stated))
        {
            stated = FamilyClassTable.ClassOf(SfntFaceFlags.Read(SfntFont.Read(inUse.FontBytes)));
            _kinds.Add(inUse.SourceSha256, stated);
        }

        return stated ?? _options.FamilyClasses.Classify(requested.Family) ?? FontFamilyClass.Sans;
    }

    /// <summary>
    /// FS-06 §1 step 6's face: Carlito at the requested style. All four are bundled (FS-06 §2), so the
    /// match is exact, <see cref="Select"/> finds no downgrade, and nothing is synthesised over it.
    /// </summary>
    /// <param name="requested">The request nothing else answered.</param>
    /// <param name="location">Where the request came from.</param>
    /// <returns>The face.</returns>
    /// <exception cref="InvalidOperationException">The bundled set carries no Carlito: a broken build.</exception>
    private StepFace LastResortFace(FontKey requested, ReportLocation location) =>
        Select(BundledFaces(), requested with { Family = LastResortFamily }, location, StepRules.Bundled)
        ?? throw new InvalidOperationException(
            $"The bundled set carries no '{LastResortFamily}' face, so FS-06 §1 step 6 has nothing to "
            + "end at. Assets/manifest.json and the embedded resources disagree.");

    /// <summary>
    /// Whether this conversion already answered the request with a face from steps 1–4 — the test
    /// behind the word <em>only</em> in FS-06 §1's "Fonts requested but resolved <b>only</b> by step
    /// 5/6 also append the family to <c>fonts.missing[]</c>".
    /// </summary>
    /// <remarks>
    /// <para>
    /// That word is load-bearing and it is what keeps <c>fonts.missing[]</c> worth reading. A §6.4
    /// hop happens per uncovered cluster range, not per request: a Carlito run whose text carries
    /// one character Carlito's <c>cmap</c> does not map hops that <em>range</em> to Caladea while
    /// Carlito stays the run's font, is in <c>fonts[]</c>, and is embedded. Appending Carlito to
    /// <c>fonts.missing[]</c> there would tell the user to install a font this engine bundles, and
    /// would put one family in both <c>fonts[]</c> and <c>fonts.missing[]</c> of the same report —
    /// the self-contradiction FS-00 §10 and FS-09 exist to prevent. The substitutions row and the
    /// warning beside it are a different question and still fire: §1 hangs those on
    /// <c>UsedFamily != Requested.Family</c>, and for that range the family really did change.
    /// </para>
    /// <para>
    /// Read off <see cref="FontSource"/>, which is the FS's own step vocabulary: steps 1–4 are
    /// <see cref="FontSource.UserDir"/>, <see cref="FontSource.System"/>,
    /// <see cref="FontSource.Bundled"/> and <see cref="FontSource.MetricSubstitute"/>. A step-4
    /// resolution is deliberately on that side — §3's metric-substitution table finds a face, and
    /// §1 names steps 5, 5b and 6 and not it. <see cref="FontSource.FamilyClass"/> is on the other
    /// side with them: step 5b answers a family nothing carried, which is exactly what
    /// <c>fonts.missing[]</c> is a list of.
    /// </para>
    /// <para>
    /// A request nothing resolved at all answers <see langword="false"/>, which is the conservative
    /// direction: with no evidence the family was available, it is reported missing.
    /// </para>
    /// </remarks>
    /// <param name="inUse">What this conversion resolved the request to, or <see langword="null"/>.</param>
    private static bool ResolvedBeforeStepFive(ResolvedFont? inUse) =>
        inUse is { Source: not (FontSource.ScriptFallback or FontSource.FamilyClass or FontSource.LastResort) };

    private ResolvedFont? Memoised(FontKey key) =>
        _memo.TryGetValue(key, out ResolvedFont? resolved) ? resolved : null;

    /// <summary>
    /// The bundled families in <c>Assets/manifest.json</c> order: Carlito, Caladea, Liberation Sans,
    /// Liberation Serif, Liberation Mono, Selawik, Gelasio.
    /// </summary>
    /// <remarks>
    /// <para>
    /// First-appearance order over the twenty-six faces rather than a second list of family names,
    /// so the chain FS-06 §6.4 names cannot drift from the set FS-06 §2 bundles. Ordinal comparison:
    /// the manifest's spellings are the fonts' own and are compared to each other, not to anything
    /// a workbook wrote.
    /// </para>
    /// <para>
    /// <b>This method is §6.4's chain, and ADR-018 widened what it can answer.</b> Until then the
    /// chain was Carlito → Caladea → last resort, neither of which draws Hebrew, so a right-to-left
    /// cell rendered <c>.notdef</c> and raised W5004; Liberation Sans covers Hebrew, so those cells
    /// now draw real glyphs — in logical order with <c>dir = ltr</c>, which is what §6.3's M1 rule
    /// says to do with them, and with W5005 and <c>F-TXT-rtl</c> <c>unsupported</c> unchanged beside
    /// them. Arabic, Thai and CJK are still uncovered by every bundled face; a font of the user's that has
    /// them is asked next.
    /// </para>
    /// </remarks>
    private static IEnumerable<string> BundledFamilies()
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            if (seen.Add(face.Family))
            {
                yield return face.Family;
            }
        }
    }

    /// <summary>
    /// Records a §6.4 hop and builds its <see cref="ResolvedFont"/>.
    /// </summary>
    /// <param name="requested">The request, trimmed.</param>
    /// <param name="covering">
    /// The family the chain landed on (step 5), or <see langword="null"/> when nothing has the characters
    /// and Carlito draws the boxes (step 6).
    /// </param>
    /// <param name="location">Where the request came from.</param>
    /// <param name="inUse">
    /// What the request itself resolved to in this conversion, or <see langword="null"/> when nothing
    /// has asked for it yet. It says whether the characters change fonts at all, and whether the
    /// requested family is reached <em>only</em> through this chain
    /// (<see cref="ResolvedBeforeStepFive"/>), which is when it is missing.
    /// </param>
    /// <param name="report">Whether the characters are drawn now, and for the first time.</param>
    private ResolvedFont FallbackTo(
        FontKey requested,
        FallbackFamily? covering,
        ReportLocation location,
        ResolvedFont? inUse,
        bool report)
    {
        StepFace face = covering?.Face ?? LastResortFace(requested, location);
        string chosenFamily = covering?.Key.Family ?? LastResortFamily;
        FontSource source = covering is null ? FontSource.LastResort : FontSource.ScriptFallback;

        // The letters may be in several places of the text. It is one cell whose characters went to that font.
        if (report && _hopLocation != location)
        {
            _hops.Clear();
            _hopLocation = location;
        }

        bool first = report && _hops.Add((requested, chosenFamily));
        if (first && covering is not null)
        {
            ReportOwnFont(covering.Source, location);
        }

        // Case-insensitively, because FS-06 §1 matches families that way and echoing the font's own
        // spelling back would make a case difference read as a substitution. When the family was
        // honoured the requested spelling is what reaches IR fonts[].family, exactly as `Honoured`
        // does for steps 1–3.
        bool honoured = StringComparer.OrdinalIgnoreCase.Equals(chosenFamily, requested.Family);
        if (honoured)
        {
            return Create(requested, face, source, requested.Family, substitutionReason: null, location, first);
        }

        // Step 6 is reached because no face has the characters, which is W5004's to say; and a range the
        // substitute in use covers after all has gone nowhere. Neither is a second substitution.
        if (first
            && (inUse is null
                || (source != FontSource.LastResort
                    && !StringComparer.OrdinalIgnoreCase.Equals(chosenFamily, inUse.UsedFamily))))
        {
            bool missing = !ResolvedBeforeStepFive(inUse);
            ReportSubstitution(requested, chosenFamily, FontSubstitutionReason.Fallback, location, missing, hop: !missing);
        }

        return Create(
            requested,
            face,
            source,
            chosenFamily,
            FontSubstitutionReason.Fallback.ToToken(),
            location,
            first);
    }

    private ResolvedFont ResolveUncached(FontKey key, ReportLocation location)
    {
        // Step 1 — the user fonts directories. Skipped entirely under the sandbox, from the policy
        // rather than from the options: RENDLIO_FONTS_DIR arrives from the environment, so an
        // option-level check alone would leave a route to a non-bundled font open (FS-12 §16.1).
        if (_options.Sandbox.AllowsUserFontDirectories
            && Select(UserDirectoryFaces(), key, location, StepRules.UserDirectory) is { } fromUserDirectory)
        {
            return Honoured(key, fromUserDirectory, FontSource.UserDir, location);
        }

        // Step 2 — the platform's fonts, only behind the opt-in flag and only outside the sandbox.
        if (_options.UseSystemFonts
            && _options.Sandbox.AllowsSystemFonts
            && Select(SystemFaces(), key, location, StepRules.SystemFonts) is { } fromSystem)
        {
            return Honoured(key, fromSystem, FontSource.System, location);
        }

        // Step 3 — the bundled set. No fsType gate: FS-06 §1 scopes it to steps 1–2, and §2's
        // twenty-six faces are OFL and installable.
        if (Select(BundledFaces(), key, location, StepRules.Bundled) is { } fromBundled)
        {
            return Honoured(key, fromBundled, FontSource.Bundled, location);
        }

        // Step 4 — the FS-06 §3 table, whose substitute is then matched through the bundled set by
        // the same family and style rules as any other request. "The same rules" includes the
        // style-preference order, and §2's bundled set now makes that reachable: Selawik ships an
        // upright weight pair and no italic, so an italic Segoe UI request takes an upright face
        // and reports its W5009 and its F-TXT-synthetic-style entry against the substitute's name
        // and not the requested one — "Style italic of 'Selawik' not available", with the
        // Segoe UI → Selawik row in fonts.substitutions[] beside it.
        if (_options.MetricSubstitutions.Map(key.Family) is { } substitution)
        {
            // FS-06 §3's "at the nearest weight" column. Two rows set it — Arial Black and
            // Segoe UI Semibold, both heavier named weights of a family the table already maps —
            // and it moves the style the substitute is matched at, never the family.
            var substituteKey = new FontKey(
                substitution.UsedFamily,
                key.Bold || substitution.SubstituteAtBold,
                key.Italic);
            StepRules rules = substitution.SubstituteAtBold ? StepRules.NearestWeight : StepRules.Bundled;
            if (Select(BundledFaces(), substituteKey, location, rules) is { } substitute)
            {
                ReportSubstitution(key, substitution.UsedFamily, substitution.Reason, location, missing: false);

                // FS-06 §3's own registry id, beside §1's, graded by §3.1's rule: the two
                // `metric-substitute` rows are `rendered` because the substitute states the same
                // advances and only the outlines differ, the four others `approximated` because
                // theirs differ and the geometry moves with them. Read off the reason rather than
                // off the family, so OPEN-1 moving Arial and Times to `metric-substitute` moves
                // their grade with them and nothing here is edited. Recorded here rather than
                // inside ReportSubstitution because that method also serves steps 5b and 6, where
                // §3's table decided nothing.
                FeatureStatus metricStatus = StatusFor(substitution.Reason);
                _report.Add(
                    Features.F_TXT_MetricSubst,
                    metricStatus,
                    location,
                    metricStatus == FeatureStatus.Rendered
                        ? MetricCompatibleSubstitutionDetail
                        : MetricSubstitutionDetail);

                return Create(
                    key,
                    substitute,
                    FontSource.MetricSubstitute,
                    substitution.UsedFamily,
                    substitution.Reason.ToToken(),
                    location);
            }
        }

        // Step 5 is the per-script fallback chain and is reached only by the shaping pipeline's
        // re-resolution of an uncovered cluster range (FS-06 §6 step 4), never from here.

        // Step 5b — the family-class fallback. Everything the four steps above declined lands
        // here, so this is where a request for a family nobody bundles is answered, and what it is
        // answered with is a face of the same KIND rather than the sans face by default. It is a
        // fallback and reports as one: reason `fallback`, W5003, and the family appended to
        // fonts.missing[] — the requested family really is not available and the user's remedy
        // really is to supply it through --fonts-dir.
        //
        // It asks for the requested STYLE inside the class's family, through the same `Select` as
        // every other step, so FS-06 §14 applies here exactly as it does to step 4's substitute
        // family: a class target lacking the face would be a reported downgrade with the missing
        // attribute synthesised over it. None of the three does — Carlito, Liberation Serif and
        // Liberation Mono each ship all four faces — so the flag is None for every 5b resolution
        // this bundled set can produce, which is a fact about §2 and not a second rule here.
        FontKey classKey = FamilyClassKey(key);
        if (Select(BundledFaces(), classKey, location, StepRules.Bundled) is { } classified)
        {
            ReportSubstitution(key, classKey.Family, FontSubstitutionReason.Fallback, location, missing: true);

            return Create(
                key,
                classified,
                FontSource.FamilyClass,
                classKey.Family,
                FontSubstitutionReason.Fallback.ToToken(),
                location);
        }

        // Step 6 — the last resort, reached from here only when step 5b's target family is absent
        // from the bundled set, which is a build that dropped an EmbeddedResource rather than a
        // workbook this engine cannot answer.
        return LastResort(key, location);
    }

    /// <summary>
    /// FS-06 §1 step 5b's classification, as the request it produces: the bundled family of the
    /// requested family's class, at the requested style.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The face's own <c>OS/2</c> fields are read first and the name table second, because a face
    /// carrying the requested family describes it better than any list of names can. That case is
    /// reachable through exactly one door — FS-06 §1's fsType gate refused every face of a family
    /// the scanned steps did carry — and those faces were opened, matched and rejected by this
    /// conversion's own sources, so reading two more fields off them adds no input to the answer.
    /// </para>
    /// <para>
    /// <b>Nothing here consults a source the options declined.</b> <see cref="UserDirectoryFaces"/>
    /// and <see cref="SystemFaces"/> are the same memoised scans steps 1 and 2 walked, behind the
    /// same sandbox and opt-in gates, so a family present on the machine but not admitted to this
    /// conversion classifies exactly as it would on a machine that never had it (FS-00 §3 R4).
    /// </para>
    /// </remarks>
    private FontKey FamilyClassKey(FontKey key)
    {
        FontFamilyClass? fromFace = null;
        foreach (FontCandidate face in ClassifiableFaces())
        {
            if (face.MatchesFamily(key.Family) && FamilyClassTable.ClassOf(face.Flags) is { } declared)
            {
                fromFace = declared;
                break;
            }
        }

        FontFamilyClass resolved =
            fromFace ?? _options.FamilyClasses.Classify(key.Family) ?? FontFamilyClass.Sans;

        return new FontKey(FamilyClassTable.TargetFamily(resolved), key.Bold, key.Italic);
    }

    /// <summary>
    /// The faces step 5b may read a class off: the scanned steps' own, in the scanned steps' own
    /// order, and only the ones this conversion was allowed to look at.
    /// </summary>
    private IEnumerable<FontCandidate> ClassifiableFaces()
    {
        if (_options.Sandbox.AllowsUserFontDirectories)
        {
            foreach (FontCandidate face in UserDirectoryFaces())
            {
                yield return face;
            }
        }

        if (_options.UseSystemFonts && _options.Sandbox.AllowsSystemFonts)
        {
            foreach (FontCandidate face in SystemFaces())
            {
                yield return face;
            }
        }

        // The bundled set is deliberately not walked. A bundled face carrying the requested family
        // would have answered at step 3, so nothing here could ever match it; walking it would be
        // a loop that cannot find anything.
    }

    /// <summary>FS-06 §1 step 6 — bundled Carlito at the requested style, the end of the chain.</summary>
    /// <remarks>
    /// No workbook reaches this method: every request the four scanned steps decline is answered by
    /// the family-class fallback, and <see cref="ResolveUncached"/> calls this one only when 5b's own
    /// target family is missing from the bundled set, which is a broken build. Step 6 itself is
    /// reached by §6.4's chain over a range no bundled face covers; <see cref="ResolveScriptFallback"/>
    /// takes the same <see cref="LastResortFace"/> and decides <c>fonts.missing[]</c> for itself.
    /// </remarks>
    /// <param name="key">The request nothing else answered.</param>
    /// <param name="location">Where the request came from.</param>
    /// <returns>The resolution.</returns>
    private ResolvedFont LastResort(FontKey key, ReportLocation location)
    {
        StepFace face = LastResortFace(key, location);
        ReportSubstitution(key, LastResortFamily, FontSubstitutionReason.Fallback, location, missing: true);
        return Create(
            key,
            face,
            FontSource.LastResort,
            LastResortFamily,
            FontSubstitutionReason.Fallback.ToToken(),
            location);
    }

    /// <summary>
    /// FS-06 §1's family and style matching over one step's faces, with the fsType gate applied and
    /// reported, the style-preference order applied and carried, and the chosen face's bytes read.
    /// </summary>
    /// <param name="faces">The step's faces, in the step's own scan order.</param>
    /// <param name="key">The request this step is answering.</param>
    /// <param name="location">Where the request came from.</param>
    /// <param name="rules">The step's rules.</param>
    /// <returns>
    /// The face and the key it was matched against when the style-preference order fired, or
    /// <see langword="null"/> when this step has no face for the family. This is the <em>only</em>
    /// producer of a downgrade in the front, which is what keeps FS-06 §14 scoped to §1's style
    /// matching. The W5009 and the <c>F-TXT-synthetic-style</c> occurrence are raised by
    /// <see cref="Create"/>, because a candidate FS-06 §6.4's chain rejects for coverage never
    /// becomes a resolution and has nothing to report.
    /// </returns>
    private StepFace? Select(
        IReadOnlyList<FontCandidate> faces,
        FontKey key,
        ReportLocation location,
        StepRules rules)
    {
        List<FontCandidate> matched = Matching(faces, key.Family);

        // Reported here rather than during the scan: FS-06 §1 puts the gate inside resolution, and a
        // restricted font nobody asked for was not rejected for anything.
        bool anyRestricted = rules.GateEmbedding
            && matched.RemoveAll(static face => face.Flags.EmbeddingRestricted) > 0;

        if (anyRestricted && _ledger.ShouldEmit(TextWarnings.EmbeddingRestricted, key.Family))
        {
            _report.Warn(TextWarnings.EmbeddingRestricted, WarningSeverity.Warn, [key.Family], location);
        }

        while (matched.Count > 0)
        {
            FontCandidate chosen = ChooseStyle(matched, key, rules, out bool downgraded);

            if (!Materialise(chosen, rules))
            {
                // The scan read this file and it cannot be read now: it went away, or stopped being
                // an sfnt, since. FS-06 §1 step 1's rule for a file it cannot read applies wherever
                // the failure lands — W5007 and skip — and whatever else the family offers is still
                // in `matched`, so the style order gets another answer rather than the step losing
                // a family it does carry.
                matched.Remove(chosen);
                continue;
            }

            // The downgrade travels with the face and is reported by `Create`, where the face is
            // committed to a resolution: FS-06 §6.4's chain asks a bundled family for the requested
            // style and may then reject the face it got for coverage, and a W5009 or an
            // F-TXT-synthetic-style occurrence for a face that draws nothing is a report about ink
            // the page does not carry. Carried as the KEY this step matched rather than a flag,
            // because the report names the style asked of THIS family — FS-06 §3's "at the nearest
            // weight" rows ask a substitute for a bold the request did not.
            return new StepFace(chosen, downgraded ? key : null);
        }

        return null;
    }

    /// <summary>
    /// FS-06 §1's family matching over one step's faces: those that have the name as their ID 1, then those
    /// that have it as their ID 16 alone, each in the step's own scan order.
    /// </summary>
    /// <remarks>
    /// The order is what keeps "Yu Gothic" from being Yu Gothic Light, whose file comes first in the folder:
    /// <see cref="FontCandidate.IsNamed"/>.
    /// </remarks>
    private static List<FontCandidate> Matching(IReadOnlyList<FontCandidate> faces, string family)
    {
        List<FontCandidate> named = [];
        List<FontCandidate> grouped = [];
        foreach (FontCandidate face in faces)
        {
            if (face.IsNamed(family))
            {
                named.Add(face);
            }
            else if (face.MatchesFamily(family))
            {
                grouped.Add(face);
            }
        }

        named.AddRange(grouped);
        return named;
    }

    /// <summary>
    /// FS-06 §1's style matching over the faces of one matched family: the exact face, or the
    /// preference order's first available.
    /// </summary>
    /// <param name="matched">The family's faces, in the step's own order. Never empty.</param>
    /// <param name="key">The request.</param>
    /// <param name="rules">The step's rules, which say whether the bold is the request's own.</param>
    /// <param name="downgraded">Whether the answer is the preference order's rather than exact.</param>
    /// <returns>The face.</returns>
    private static FontCandidate ChooseStyle(
        List<FontCandidate> matched,
        FontKey key,
        StepRules rules,
        out bool downgraded)
    {
        downgraded = false;
        if (FirstWithStyle(matched, key.Bold, key.Italic) is { } exact)
        {
            return exact;
        }

        downgraded = true;
        bool boldItalic = key is { Bold: true, Italic: true } && !rules.BoldForNamedWeight;
        foreach ((bool bold, bool italic) in boldItalic ? BoldItalicPreference : StylePreference)
        {
            if (FirstWithStyle(matched, bold, italic) is { } preferred)
            {
                return preferred;
            }
        }

        // Unreachable while a face's style is two booleans: either order names every style that is not the
        // exact one and `matched` is non-empty. Stated rather than left to fall off the end, so a third style bit
        // would resolve to a reported downgrade instead of silently to nothing.
        return matched[0];
    }

    /// <summary>
    /// Reads the bytes of the face a step just chose, and answers whether they are usable.
    /// </summary>
    /// <remarks>
    /// This is where a scanned file is read for the second and last time — the scan itself keeps no
    /// bytes (<see cref="FontCandidate"/>), so a fonts directory or a platform font set costs one
    /// file's bytes at a time rather than all of them at once.
    /// </remarks>
    /// <param name="face">The chosen face.</param>
    /// <param name="rules">The step's rules, which say what an unreadable face is worth reporting.</param>
    /// <returns>Whether the face can be used.</returns>
    private bool Materialise(FontCandidate face, StepRules rules)
    {
        try
        {
            // Only a face from the machine is examined. A bundled one is pinned by its digest.
            face.Materialise(examine: rules.SkipUnreadable);
            return true;
        }
        catch (Exception failure) when (rules.SkipUnreadable
            && failure is IOException
                or UnauthorizedAccessException
                or NotSupportedException
                or SfntFormatException)
        {
            ReportUnreadable(face.Name, rules.ReportUnreadable);
            return false;
        }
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

    private void ReportStyleDowngrade(
        FontKey key,
        FontCandidate used,
        SyntheticStyle synthetic,
        ReportLocation location)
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

        // This is the point where FS-06 §14's renderer is asked to run, and since RE-1150 it does:
        // the back-ends embolden and shear the outlines of the face chosen just above. Still
        // `approximated` per FS-09 §3 — the text IS rendered, and it is rendered with a documented
        // deviation, because a stroked outline is not the weight a type designer drew and a shear
        // is not an italic. What changed is which deviation the detail names; the entry, its status
        // and its cadence are what they were.
        _report.Add(
            Features.F_TXT_SyntheticStyle,
            FeatureStatus.Approximated,
            location,
            SyntheticStyleDetail(synthetic));
    }

    /// <summary>
    /// What FS-06 §14 synthesises for a downgrade: the attribute the request asked for that the
    /// chosen face does not carry.
    /// </summary>
    /// <remarks>
    /// The one rule behind <see cref="StepFace.Synthetic"/>, and <see cref="Create"/> evaluates it
    /// once and hands that value to both consumers — the occurrence's detail and
    /// <see cref="ResolvedFont.Synthetic"/>. One evaluation rather than one per consumer, so the
    /// detail a user reads and the flags the back-ends act on are the same value and not two
    /// spellings of one rule;
    /// <c>FontResolverSyntheticStyleTests.The_reported_detail_and_the_resolved_flag_are_one_rule</c>
    /// holds them to each other over every request/face pair anyway, because the detail is prose
    /// and prose can be wrong about the flag it was built from.
    /// </remarks>
    /// <param name="key">The key the step asked its family for.</param>
    /// <param name="used">The chosen face's style flags.</param>
    /// <returns>The flags.</returns>
    private static SyntheticStyle SynthesisedOver(FontKey key, SfntFaceFlags used) =>
        (key.Bold && !used.Bold ? SyntheticStyle.Bold : SyntheticStyle.None)
        | (key.Italic && !used.Italic ? SyntheticStyle.Oblique : SyntheticStyle.None);

    /// <summary>The detail of one <c>F-TXT-synthetic-style</c> occurrence (FS-09 §6).</summary>
    /// <param name="synthetic">What the back-ends will synthesise for this face.</param>
    /// <returns>The detail.</returns>
    private static string SyntheticStyleDetail(SyntheticStyle synthetic) =>
        SyntheticStyleDetailPrefix + synthetic switch
        {
            SyntheticStyle.Bold => "bold was synthesised by emboldening its outlines.",
            SyntheticStyle.Oblique => "italic was synthesised by shearing its outlines.",
            SyntheticStyle.Bold | SyntheticStyle.Oblique =>
                "bold and italic were synthesised by emboldening and shearing its outlines.",
            _ => SyntheticStyleNothingToSynthesise,
        };

    private void ReportSubstitution(
        FontKey key,
        string usedFamily,
        FontSubstitutionReason reason,
        ReportLocation location,
        bool missing,
        bool hop = false)
    {
        _report.AddFontSubstitution(new FontSubstitution(key.Family, usedFamily, reason));

        if (missing)
        {
            // FS-06 §1: "Fonts requested but resolved only by step 5/6 also append the family to
            // fonts.missing[]" — a metric substitute was found, a last resort was not.
            _report.AddMissingFont(key.Family);
        }

        // §6.4's hop out of a family that is in use says so in its own words.
        string code = hop ? TextWarnings.CharactersFromAnotherFont : WarningFor(reason);
        string subject = hop
            ? FontWarningLedger.HopSubject(key.Family, usedFamily)
            : FontWarningLedger.SubstitutionSubject(key.Family, reason);
        if (_ledger.ShouldEmit(code, subject))
        {
            _report.Warn(code, SeverityFor(reason), [key.Family, usedFamily], location);
        }

        // FS-06 §3.1: the pipeline's own id is graded by what the substitution changed, not by the
        // fact that one happened. A metric-compatible substitute leaves every advance — and so
        // every width, break and page — where the requested family would have put it, so the
        // occurrence states what resolution did and claims no deviation; every other reason moves
        // the geometry and claims one. Steps 5, 5b and 6 all reach here with `fallback`, which is
        // why this stays `approximated` for a family §3's table never answered — 5b sorts by family
        // class, and a class says nothing about advances.
        //
        // The detail is selected from the status rather than from a second reading of the reason,
        // so the two cannot disagree: a later narrowing of §3.1 edits StatusFor alone and the
        // wording follows it.
        FeatureStatus status = StatusFor(reason);
        _report.Add(
            Features.F_TXT_Resolution,
            status,
            location,
            status == FeatureStatus.Rendered ? FaithfulResolutionDetail : SubstitutionDetail);
    }

    /// <summary>
    /// The compat status FS-06 §3.1 gives an occurrence produced by each substitution reason.
    /// </summary>
    /// <param name="reason">Why the requested family was not used.</param>
    /// <returns>
    /// <see cref="FeatureStatus.Rendered"/> when the substitute is metric-compatible with the
    /// request, <see cref="FeatureStatus.Approximated"/> otherwise.
    /// </returns>
    private static FeatureStatus StatusFor(FontSubstitutionReason reason) =>
        reason == FontSubstitutionReason.MetricSubstitute
            ? FeatureStatus.Rendered
            : FeatureStatus.Approximated;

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

    /// <summary>
    /// The faithful path: the requested family was found, in the step that found it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It records, rather than staying silent. FS-09 §6 and <c>docs/FEATURE-REGISTRY-TOOLING.md</c>
    /// §6 step 6 make <c>rendered</c> the entry a decision that went the FS's way owes, and
    /// <c>--diagnose</c> is where an operator reads whether their <c>--fonts-dir</c> or
    /// <c>--use-system-fonts</c> was the source of a face — the whole visible surface of both
    /// features. FS-09 §3's convert-mode filter drops <c>rendered</c>, so a conversion report is
    /// unchanged by this, and the memo bounds it to one occurrence per distinct
    /// <see cref="FontKey"/>.
    /// </para>
    /// <para>
    /// <c>F-TXT-resolution</c> is <c>rendered</c> here even when the style-preference order fired:
    /// FS-06 §1 says the family was honoured and the reason stays null, so nothing was substituted,
    /// and the deviation the downgrade does carry is <c>F-TXT-synthetic-style</c>'s entry in
    /// <see cref="ReportStyleDowngrade"/>. That is also why the <c>detail</c> below claims the
    /// <em>family's</em> geometry and no more — this method serves the downgraded resolution and
    /// the exact one alike, and a sentence true of only the second would contradict the entry
    /// recorded beside it. <c>F-TXT-bundled</c> is deliberately not recorded for a
    /// step-3 hit: that id belongs to FS-06 §2's own change, which owns its registry line and its
    /// fixture.
    /// </para>
    /// </remarks>
    private ResolvedFont Honoured(
        FontKey key,
        StepFace face,
        FontSource source,
        ReportLocation location)
    {
        // One of the two writers of the (F-TXT-resolution, rendered) aggregate, which is why it
        // passes the shared wording rather than nothing — see FaithfulResolutionDetail's remarks:
        // ReportBuilder keeps the first non-null detail for a key, so two writers must agree.
        _report.Add(Features.F_TXT_Resolution, FeatureStatus.Rendered, location, FaithfulResolutionDetail);

        ReportOwnFont(source, location);

        // The family was honoured, so UsedFamily is the requested spelling: FS-06 §1's reporting
        // contract turns on `UsedFamily != Requested.Family`, and echoing the font's own name-table
        // spelling would make a case difference read as a substitution. Trimmed, because `Resolve`
        // trimmed the request before any of this ran.
        return Create(key, face, source, key.Family, substitutionReason: null, location);
    }

    /// <summary>Records that a font of the user's was used, and which of the two options it came by.</summary>
    /// <param name="source">The step the face is from. The bundled set is nobody's option and records nothing.</param>
    /// <param name="location">Where.</param>
    private void ReportOwnFont(FontSource source, ReportLocation location)
    {
        if (source == FontSource.UserDir)
        {
            _report.Add(Features.F_TXT_FontsDir, FeatureStatus.Rendered, location);
        }
        else if (source == FontSource.System)
        {
            _report.Add(Features.F_TXT_SystemFonts, FeatureStatus.Rendered, location);
        }
    }

    private ResolvedFont Create(
        FontKey key,
        StepFace chosen,
        FontSource source,
        string usedFamily,
        string? substitutionReason,
        ReportLocation location,
        bool report = true)
    {
        (FontCandidate face, FontKey? downgraded) = chosen;
        SyntheticStyle synthetic = chosen.Synthetic;

        // Every caller of this method is committing the face to a resolution, and this is the only
        // method they all go through — which is why FS-06 §1's style downgrade is reported HERE and
        // not where `Select` decided it. §6.4's chain asks each bundled family for the requested
        // style before it asks whether that family covers the range, so a family it then walks past
        // — Selawik, asked for an italic it does not ship, over a range it does not cover — would
        // otherwise leave a W5009 and an `approximated` occurrence behind for a face that draws
        // nothing. The report belongs to the face the page carries (FS-00 §10, FS-09 §6).
        if (report && downgraded is { } asked)
        {
            ReportStyleDowngrade(asked, face, synthetic, location);
        }

        // A face is distinct by the tuple IrFont carries AND by what FS-06 §14 synthesises over it,
        // so one id means one fonts[] row and one way of drawing it: two families that both fall
        // back to Carlito Regular share an id and are embedded once, and two spellings of one
        // requested family do not, because the IR records the family that will be drawn.
        //
        // The §14 flags are part of the identity because a style downgrade sends TWO requests to
        // ONE face — `Sans` and `Sans bold` over a family whose only face is Regular — and they are
        // not drawn the same: one is emboldened and the other is not. Without them both requests
        // take the first id, `_faces` keeps whichever resolved first, and every back-end asking by
        // id is told the page needs nothing synthesised. They come from the step that chose the
        // face — and are reported at the top of this method, out of the same value — so a face
        // nothing is synthesised over is identified exactly as it was before §14 existed (RE-1150).
        //
        // Every ResolvedFont from one face shares that face's byte array, because the candidate
        // read its file once — at the moment the first resolution chose it — and held what it read.
        // Within a conversion that is what the memo means anyway; across conversions nothing is
        // shared, because a resolver holds its own scans and BundledFontFace.ReadBytes hands out a
        // fresh array per call.
        var identity = new FaceIdentity(
            usedFamily,
            face.Flags.Bold,
            face.Flags.Italic,
            face.Sha256,
            synthetic);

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
                face.Sha256,
                synthetic);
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
            face.Sha256,
            synthetic);

        _fontIds.Add(identity, resolved.IrFontId);
        _faces.Add(resolved);
        return resolved;
    }

    /// <summary>One step's faces, appended to the listing in that step's own scan order.</summary>
    private static void List(
        List<FontFaceListing> listing,
        IReadOnlyList<FontCandidate> faces,
        FontSource source,
        StepRules rules)
    {
        foreach (FontCandidate face in faces)
        {
            listing.Add(new FontFaceListing(
                face.DisplayFamily,
                face.Flags.Bold,
                face.Flags.Italic,
                source,
                face.Location,
                rules.GateEmbedding && face.Flags.EmbeddingRestricted));
        }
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
            // No catch, here or in StepRules.Bundled: a bundled face that cannot be read is a
            // broken build, not a user's file, and W5007 would tell the user about a fonts
            // directory they never named.
            faces.Add(FontCandidate.Read(face.ResourceName, face.ReadBytes));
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
                handles.Add(new FontFileHandle(
                    Path.GetFileName(path),
                    file,
                    () => File.ReadAllBytes(file)));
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

    /// <summary>
    /// Reads one source's files far enough to know what each one is (FS-06 §1 step 1). A collection gives a
    /// candidate for each of its fonts.
    /// </summary>
    /// <remarks>
    /// None of their bytes survive this — see <see cref="FontCandidate"/> for why, and
    /// <see cref="Materialise"/> for where the chosen face's are read.
    /// </remarks>
    /// <param name="handles">The source's files, already in the step's order.</param>
    /// <param name="reportUnreadable">Whether a file this source cannot offer is worth a W5007.</param>
    /// <returns>The candidates, in the same order.</returns>
    private List<FontCandidate> Scan(IEnumerable<FontFileHandle> handles, bool reportUnreadable)
    {
        List<FontCandidate> faces = [];

        foreach (FontFileHandle handle in handles)
        {
            try
            {
                faces.AddRange(FontCandidate.ReadFile(handle, name => ReportUnreadable(name, reportUnreadable)));
            }
            catch (Exception failure) when (failure is IOException
                or UnauthorizedAccessException
                or NotSupportedException
                or SfntFormatException)
            {
                ReportUnreadable(handle.Name, reportUnreadable);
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
    /// about a directory they did not name. Deduplicated on the file name through the same ledger
    /// as every other repeatable FS-06 §1 warning, because a file is read twice — once by the scan
    /// and once by the resolution that chose it — and one file that cannot be read is one fact
    /// however many of those reads found it. No location: the file is a fact about the run, not
    /// about the cell whose resolution happened to reach it.
    /// </remarks>
    private void ReportUnreadable(string name, bool reportUnreadable)
    {
        if (reportUnreadable && _ledger.ShouldEmit(TextWarnings.FontFileUnreadable, name))
        {
            _report.Warn(TextWarnings.FontFileUnreadable, WarningSeverity.Warn, [name]);
        }
    }

    /// <summary>
    /// One FS-06 §1 step's answer: the face it chose, and — when the step's own style matching could
    /// not give the request the face it asked for — the key it was asked for, which is what FS-06
    /// §14 is synthesised from and what the W5009 beside it names.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The two travel together because a step is the only thing that knows both.</b> §14's flags
    /// are decided by <see cref="ChooseStyle"/>'s downgrade and are <em>not</em> recoverable from
    /// the resolution afterwards: FS-06 §3's "at the nearest weight" rows ask a substitute for a bold
    /// the request did not carry. Paired here, a caller cannot hand
    /// one step's face to another step's flags, and a step that downgraded nothing carries
    /// <see cref="SyntheticStyle.None"/> by construction.
    /// </para>
    /// <para>
    /// <b><see cref="Synthetic"/> is computed from <see cref="Downgraded"/> rather than stored
    /// beside it</b>, so the flags the back-ends act on and the fact that a downgrade happened
    /// cannot disagree: there is one stored fact and one rule over it, and
    /// <see cref="Create"/> hands the same value to <see cref="ReportStyleDowngrade"/> and to
    /// <see cref="ResolvedFont.Synthetic"/>.
    /// </para>
    /// </remarks>
    /// <param name="Face">The face, with its bytes read.</param>
    /// <param name="Downgraded">
    /// The key this step matched, when the style-preference order answered in place of an exact
    /// match; <see langword="null"/> when the face is the one the step asked for. It is the key the
    /// STEP asked for and not the workbook's request — FS-06 §3's "at the nearest weight" rows ask
    /// a substitute family for a bold the request did not, and the W5009 names what was asked.
    /// </param>
    private readonly record struct StepFace(FontCandidate Face, FontKey? Downgraded)
    {
        /// <summary>What FS-06 §14 synthesises over <see cref="Face"/> — <c>None</c> unless this step downgraded.</summary>
        internal SyntheticStyle Synthetic =>
            Downgraded is { } asked ? SynthesisedOver(asked, Face.Flags) : SyntheticStyle.None;
    }

    /// <summary>One stretch of a range the font in use does not cover, and the face that draws it.</summary>
    /// <param name="Clusters">How many clusters of the range it is, from where the one before it ended.</param>
    /// <param name="Font">The face.</param>
    internal readonly record struct FallbackRun(int Clusters, ResolvedFont Font);

    /// <summary>
    /// One family of FS-06 §6.4's chain at one style: which of its faces draws, and what that one covers.
    /// </summary>
    /// <param name="key">The family, at the style the request asks for.</param>
    /// <param name="source">The step the family is from.</param>
    /// <param name="faces">All faces of that step, which <see cref="Select"/> looks through once more.</param>
    /// <param name="rules">That step's rules.</param>
    /// <param name="likely">The face the scan promises. Nobody has read all of it yet.</param>
    private sealed class FallbackFamily(
        FontKey key,
        FontSource source,
        IReadOnlyList<FontCandidate> faces,
        StepRules rules,
        StepFace likely)
    {
        private bool _refused;

        internal FontKey Key { get; } = key;

        internal FontSource Source { get; } = source;

        internal IReadOnlyList<FontCandidate> Faces { get; } = faces;

        internal StepRules Rules { get; } = rules;

        internal StepFace Face { get; private set; } = likely;

        /// <summary>Whether <see cref="Face"/> is what <see cref="Select"/> chose, and can be drawn with.</summary>
        internal bool Settled { get; private set; }

        /// <summary>Whether the family has a glyph for every one of these characters.</summary>
        internal bool Covers(IReadOnlyList<int> codePoints) => !_refused && Face.Face.Covers(codePoints);

        /// <summary>Takes what <see cref="Select"/> answered: a face, or nothing, which ends the family here.</summary>
        internal void Settle(StepFace? chosen)
        {
            Settled = true;
            _refused = chosen is null;
            Face = chosen ?? Face;
        }
    }

    /// <summary>
    /// What makes two resolutions the same face, and therefore the same <c>IrFontId</c>: the tuple
    /// <c>IrFont</c> carries beside its id (FS-08 §3), and what FS-06 §14 synthesises over it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="Synthetic"/> is here because the other four do not separate a downgrade from
    /// the request it downgraded to.</b> A family whose only face is Regular answers both
    /// <c>Sans</c> and <c>Sans bold</c> with that face, so the two agree on family, weight, slant
    /// and digest and differ only in what FS-06 §14 draws over them — one emboldened, one not. One
    /// id for both would make the page draw them alike, and the flags are a per-font handoff on
    /// both FS-07 seams, so nothing downstream could tell them apart again.
    /// </para>
    /// <para>
    /// It costs a second <c>fonts[]</c> row and a second embedded subset for a workbook that asks
    /// one family for a face it does not ship. That is the honest count: FS-08 §3's rows are what
    /// FS-07 draws with, and these two are drawn differently.
    /// </para>
    /// </remarks>
    private readonly record struct FaceIdentity(
        string Family,
        bool Bold,
        bool Italic,
        string Sha256,
        SyntheticStyle Synthetic);

    /// <summary>
    /// The two things FS-06 §1 decides per step rather than per request: whether the fsType gate
    /// applies, and what a face the step cannot read is worth.
    /// </summary>
    /// <param name="GateEmbedding">
    /// Whether <c>OS/2.fsType</c> is read. FS-06 §1 scopes the gate to steps 1–2; §2's bundled
    /// faces are OFL and always eligible.
    /// </param>
    /// <param name="SkipUnreadable">
    /// Whether a face that cannot be read is skipped. False for the bundled set, where it means the
    /// assembly's assets and <c>Assets/manifest.json</c> disagree and the exception is the honest
    /// answer.
    /// </param>
    /// <param name="ReportUnreadable">Whether skipping it is a W5007.</param>
    /// <param name="BoldForNamedWeight">
    /// Whether the bold the step asks for stands for a named weight, and is not the workbook's own. Then a
    /// family without a BoldItalic face answers an italic with its Regular one, slanted and emboldened, which
    /// is nearer in width than its Bold one (measured, FS-06 §3).
    /// </param>
    private readonly record struct StepRules(
        bool GateEmbedding,
        bool SkipUnreadable,
        bool ReportUnreadable,
        bool BoldForNamedWeight = false)
    {
        /// <summary>Step 1: gated, and a file it cannot read is W5007 and a skip.</summary>
        internal static StepRules UserDirectory { get; } = new(true, SkipUnreadable: true, ReportUnreadable: true);

        /// <summary>Step 2: gated, and a face the platform will not open is skipped in silence.</summary>
        internal static StepRules SystemFonts { get; } = new(true, SkipUnreadable: true, ReportUnreadable: false);

        /// <summary>Step 3: no gate, and nothing to skip — a bundled face that will not read throws.</summary>
        internal static StepRules Bundled { get; } = new(false, SkipUnreadable: false, ReportUnreadable: false);

        /// <summary>Step 4 for §3's rows "at the nearest weight", over the bundled set.</summary>
        internal static StepRules NearestWeight { get; } = Bundled with { BoldForNamedWeight = true };
    }
}
