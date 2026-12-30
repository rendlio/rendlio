using System.Security.Cryptography;
using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §11: the deterministic glyph-subsetting contract FS-07 consumes. One resolved face and one
/// document's glyph usage in, one <see cref="FontSubset"/> out — subset bytes, the §11.5 tag, the
/// retained gid set, the <c>gid → unicode string</c> map, and the <c>gid → advance</c> map with the
/// face's <c>unitsPerEm</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where this sits.</b> FS-06 §1 resolves the faces (<see cref="FontResolver"/>), §6 shapes runs
/// against them (<see cref="TextShaper"/>) and accumulates the gids and cluster maps into its own
/// <see cref="TextShaper.Usage"/>, and this type turns the pair into the per-font handoff FS-07 §1's
/// <c>IPdfEmitter.EmbedFont</c> takes. It emits no PDF objects: the embedded font stream, the
/// <c>ToUnicode</c> CMap, the <c>CIDSet</c> and the <c>.notdef</c> outline rule are FS-07 §4/§7 and
/// stay there.
/// </para>
/// <para>
/// <b>Usage, in the order FS-07 §1 plays it.</b> The union is the shaper's, filled as it draws
/// (FS-06 §11.1, OPEN-18); one subsetter at the end, walked in <c>IrFontId</c> order:
/// </para>
/// <code>
/// using var shaper = new TextShaper(resolver, report);
/// // … LAYOUT shapes the workbook through this shaper; nothing here has to collect anything.
///
/// IReadOnlyList&lt;IrFont&gt; fonts = resolver.ToIrFonts();
/// var subsetter = new FontSubsetter(resolver, report);
/// foreach (FontSubset subset in subsetter.SubsetAll(shaper.Usage, location))
/// {
///     emitter.EmbedFont(
///         fonts[subset.IrFontId], subset.SubsetBytes, subset.SubsetTag, subset.UsedGids,
///         subset.GidToUnicode, subset.GidToAdvance, subset.UnitsPerEm, subset.GlyphCount,
///         subset.Synthetic, subset.Descriptor);
/// }
/// </code>
/// <para>
/// <b>Not a union the host assembles</b>, which is what this sample used to show and what FS-06
/// OPEN-18 settles against. A host walking its own <c>ShapedCell</c>s has to remember every other
/// shape the document produced too — §11's header and footer segments come back from
/// <see cref="TextShaper.Shape"/> and §9's stacked cells from
/// <see cref="TextShaper.ShapeVertical"/> — and the one it forgets is not visible at this seam: the
/// subset is simply short of a gid the page selects, and FS-07's embedding step is where that
/// surfaces. Reading <see cref="TextShaper.Usage"/> costs the host nothing and cannot be incomplete.
/// A <see cref="GlyphUsage"/> built and fed by hand is still accepted here, because the accumulator
/// is worth having on its own; it is not the route a conversion takes.
/// </para>
/// <para>
/// <b>Determinism is the product feature here.</b> The tag is content-derived from the font's own
/// digest and the retained gid list and never random (RENDLIO002); the bytes are written by
/// <see cref="SfntSubsetWriter"/>, which reads nothing but the input bytes. Two emissions of one
/// document produce identical bytes and an identical tag, and so do win-x64 and linux-x64 —
/// <c>spec/fixtures/TXT/subset-determinism</c> pins both halves against the same constants
/// (FS-07 §8; ADR-001 swap criterion 3).
/// </para>
/// <para>
/// <b>Thread safety.</b> Stateless beyond the resolver and report it is given, both of which take
/// their own locks, so an instance may be used from several threads. Nothing is cached: a subset is
/// produced once per font per conversion, at the end, so a cache would hold megabytes to save a
/// call that is never made twice.
/// </para>
/// </remarks>
public sealed class FontSubsetter
{
    /// <summary>Letters in FS-06 §11.5's tag.</summary>
    internal const int TagLength = 6;

    /// <summary>The alphabet size FS-06 §11.5's formula reduces each digest byte modulo.</summary>
    private const int TagAlphabetSize = 26;

    /// <summary>Bytes in a SHA-256 digest — the width FS-06 §11.5's first operand is pinned to.</summary>
    private const int Sha256Length = 32;

    private readonly FontResolver _fonts;
    private readonly ReportBuilder _report;

    /// <summary>
    /// Creates a subsetter for one conversion.
    /// </summary>
    /// <param name="fonts">
    /// The conversion's font resolver (FS-06 §1). Its <c>Faces</c> list, in <c>IrFontId</c> order,
    /// is what <see cref="SubsetAll"/> walks — the same list FS-08 §3's <c>fonts[]</c> is built
    /// from, so a subset and an IR font record can never disagree about which face an id names.
    /// </param>
    /// <param name="report">
    /// The run's accumulator. Every subset records <c>F-TXT-subset</c> as <c>rendered</c> at the
    /// moment it is produced (FS-09 §6).
    /// </param>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    public FontSubsetter(FontResolver fonts, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(report);
        _fonts = fonts;
        _report = report;
    }

    /// <summary>
    /// Subsets every resolved face, in <c>IrFontId</c> order (FS-06 §11.1).
    /// </summary>
    /// <remarks>
    /// Index-aligned with <c>FontResolver.ToIrFonts()</c>, which is FS-08 §3's <c>fonts[]</c>: entry
    /// <c>i</c> of the result is the subset of <c>fonts[i]</c>, and its
    /// <see cref="FontSubset.IrFontId"/> is <c>i</c>. That is what makes FS-07 §1's playback rule —
    /// "<c>EmbedFont</c> for every <c>DocumentIr.fonts[]</c> entry in array order" — a walk of this
    /// list. A face nothing painted is included with gid 0 alone rather than skipped, because
    /// FS-07 embeds per <c>fonts[]</c> entry and a gap would shift every id after it.
    /// </remarks>
    /// <param name="usage">The document's accumulated glyph usage.</param>
    /// <param name="location">
    /// Where the report should say the subsetting happened. Subsetting is a whole-document step, so
    /// the caller that owns the document owns the location; this front never invents one (FS-09 §2
    /// admits a sheet-less location for a workbook-wide finding).
    /// </param>
    /// <returns>The per-font handoffs, in <c>IrFontId</c> order.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">
    /// <para>
    /// A resolved face cannot be read as an sfnt, carries neither outline flavour's tables, lacks a
    /// table FS-06 §11.2 retains, or does not define a gid a shaped run named.
    /// </para>
    /// <para>
    /// <b>This refusal lands late.</b> Subsetting is the last thing FS-06 does, so a face that
    /// resolved, measured an MDW and shaped a whole workbook can still be refused here — and by a
    /// stricter reading of its own <c>cmap</c> than resolution used, because
    /// <c>SfntCharacterMap.Mappings</c> walks a whole subtable where a lookup only had to answer
    /// for the code points it was asked about. FS-06 §11 states no fallback for it and this front
    /// invents none, so the throw carries no <c>ReportBuilder</c> entry: the caller owns what a
    /// conversion that has otherwise finished does about it (FS-12's error path).
    /// </para>
    /// </exception>
    public IReadOnlyList<FontSubset> SubsetAll(GlyphUsage usage, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(usage);
        ArgumentNullException.ThrowIfNull(location);

        IReadOnlyList<ResolvedFont> faces = _fonts.Faces;
        var subsets = new List<FontSubset>(faces.Count);
        foreach (ResolvedFont face in faces)
        {
            subsets.Add(Subset(face, usage, location));
        }

        return subsets;
    }

    /// <summary>
    /// Subsets one resolved face over the document's glyph usage (FS-06 §11).
    /// </summary>
    /// <param name="font">The face, as FS-06 §1 resolved it.</param>
    /// <param name="usage">The document's accumulated glyph usage.</param>
    /// <param name="location">Where the report should say the subsetting happened.</param>
    /// <returns>The handoff FS-07 §1's <c>EmbedFont</c> takes.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="font"/> carries no font bytes, or a <c>SourceSha256</c> that is not 64
    /// lowercase hex digits — FS-06 §11.5's first operand is the 32 digest bytes that spelling
    /// stands for, so a face that cannot supply them cannot be tagged.
    /// </exception>
    /// <exception cref="FormatException">
    /// The face cannot be read as an sfnt, carries neither outline flavour's tables, lacks a table
    /// FS-06 §11.2 retains, or does not define a gid a shaped run named.
    /// </exception>
    public FontSubset Subset(ResolvedFont font, GlyphUsage usage, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(usage);
        ArgumentNullException.ThrowIfNull(location);

        IReadOnlyList<ushort> retained = usage.RetainedGids(font.IrFontId);
        IReadOnlyDictionary<ushort, string> gidToUnicode = usage.GidToUnicode(font.IrFontId);
        if (usage.DrawsPlaceholder(font.IrFontId) && SilentGlyph(font.FontBytes, retained) is { } silent)
        {
            retained = [.. retained.Append(silent).Order()];
            gidToUnicode = new SortedDictionary<ushort, string>(gidToUnicode.ToDictionary()) { [silent] = " " };
        }

        return Subset(font, retained, gidToUnicode, location);
    }

    /// <summary>
    /// FS-06 §11.1's silent glyph, for a face that draws boxes: FS-07 §4 shows it to nobody and hangs the
    /// text of a box on it.
    /// </summary>
    /// <remarks>
    /// A glyph the document does not draw, because it reads as a space and one that is drawn has a text of
    /// its own: readers that do not know <c>/ActualText</c> would put that letter, or that digit, where the
    /// box is. With ink, because pdfium passes over a glyph without, and with a width, because Xpdf puts
    /// one without in the wrong place.
    /// </remarks>
    /// <param name="fontBytes">The whole face.</param>
    /// <param name="drawn">The gids the document drew.</param>
    /// <returns>
    /// The letter l, which is small in most faces, or the first glyph that will do; <see langword="null"/>
    /// for a face without one.
    /// </returns>
    private static ushort? SilentGlyph(byte[] fontBytes, IReadOnlyList<ushort> drawn)
    {
        if (GlyphOutlineSource.Read(fontBytes) is not { } outlines)
        {
            return null;
        }

        var face = SfntFont.Read(fontBytes);
        var metrics = SfntHorizontalMetrics.Read(face);
        var taken = new HashSet<ushort>(drawn) { 0 };
        ushort letter = SfntCharacterMap.Read(face).GlyphId('l');
        if (WillDo(letter))
        {
            return letter;
        }

        for (int gid = 1; gid < outlines.GlyphCount; gid++)
        {
            if (WillDo((ushort)gid))
            {
                return (ushort)gid;
            }
        }

        return null;

        bool WillDo(ushort gid) =>
            !taken.Contains(gid)
            && metrics.AdvanceWidth(gid) > 0
            && outlines.Outline(gid, outlines.UnitsPerEm) is { Count: > 0 };
    }

    /// <summary>
    /// Subsets one face over a retained gid set and a gid map supplied directly, rather than through
    /// a <see cref="GlyphUsage"/>.
    /// </summary>
    /// <remarks>
    /// The core the public overload delegates to. Internal because the accumulator is the only thing
    /// in this project that knows what FS-06 §11.1's union is, so a public route around it would be
    /// a second answer to "which gids did this document use"; the suites reach it to subset synthetic
    /// faces that no shaper can produce runs against.
    /// </remarks>
    /// <param name="font">The face, as FS-06 §1 resolved it.</param>
    /// <param name="retained">FS-06 §11.5's retained gid set, ascending.</param>
    /// <param name="gidToUnicode">FS-06 §11.6's map, ascending by gid.</param>
    /// <param name="location">Where the report should say the subsetting happened.</param>
    /// <returns>The handoff FS-07 §1's <c>EmbedFont</c> takes.</returns>
    internal FontSubset Subset(
        ResolvedFont font,
        IReadOnlyList<ushort> retained,
        IReadOnlyDictionary<ushort, string> gidToUnicode,
        ReportLocation location)
    {
        if (font.FontBytes.Length == 0)
        {
            throw new ArgumentException(
                "The resolved face carries no font bytes, so there is nothing to subset.",
                nameof(font));
        }

        // The digest is decoded before the table surgery runs: both are functions of this face
        // alone, so the order is invisible in the result, and a boundary that has already found the
        // input invalid should say so rather than subset a font first.
        byte[] digest = DigestBytes(font.SourceSha256, nameof(font));
        byte[] subsetBytes = SfntSubsetWriter.Write(font.FontBytes, retained);
        string tag = SubsetTag(digest, retained);
        var subset = SfntFont.Read(subsetBytes);
        var metrics = SfntHorizontalMetrics.Read(subset);

        // FS-09 §6, at the moment of decision: a subset that was produced is a rendered occurrence
        // of F-TXT-subset. Nothing here is an approximation — FS-06 §11.3's size cost is a stated
        // choice of the contract rather than a deviation from faithful rendering, so it carries no
        // warning and FS-06's W5xxx table has no code for one.
        _report.Add(Features.F_TXT_Subset, FeatureStatus.Rendered, location);

        return new FontSubset(
            font.IrFontId,
            subsetBytes,
            tag,
            retained,
            gidToUnicode,
            Advances(metrics, retained),
            metrics.UnitsPerEm,
            metrics.GlyphCount,
            font.Synthetic,
            SfntDescriptor.Read(subset, font.FontBytes));
    }

    /// <summary>
    /// FS-06 §11.6's <c>gid → advance</c> map: one design-unit advance per retained gid, ascending.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read from the <em>subset's</em> <c>hmtx</c>, which is what makes the number FS-07 puts in a
    /// <c>/W</c> array and the number inside the font file it describes provably one number. §11.2
    /// copies <c>hmtx</c> verbatim and §11.3 keeps original glyph ids, so it is also the source
    /// face's advance; reading it here is the reading that survives whichever of those two rules
    /// moves.
    /// </para>
    /// <para>
    /// Total rather than sparse: <c>hmtx</c> defines an advance for every glyph the face declares —
    /// past <c>hhea.numberOfHMetrics</c> the trailing-advance run repeats the last one — so there is
    /// no retained gid without an answer, and FS-07 never has to fall back on <c>/DW</c> for a glyph
    /// the document draws. <see cref="SortedDictionary{TKey, TValue}"/> for the ascending
    /// enumeration FS-06 §11.6 promises (FS-00 §3 R4), the shape <c>GlyphUsage</c> already hands the
    /// unicode map over in.
    /// </para>
    /// </remarks>
    /// <param name="metrics">The subset's horizontal metrics.</param>
    /// <param name="retained">The retained gid set, ascending.</param>
    /// <returns>The map, ascending by gid.</returns>
    private static SortedDictionary<ushort, ushort> Advances(
        SfntHorizontalMetrics metrics,
        IReadOnlyList<ushort> retained)
    {
        var advances = new SortedDictionary<ushort, ushort>();
        foreach (ushort gid in retained)
        {
            advances[gid] = metrics.AdvanceWidth(gid);
        }

        return advances;
    }

    /// <summary>
    /// FS-06 §11.5's formula, verbatim:
    /// <c>tag = concat over i in 0..5 of char('A' + SHA256(sourceSha256Bytes ∥
    /// sortedGidListBigEndian)[i] mod 26)</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Both operands are pinned by §11.5 itself and are not re-decided here.</b>
    /// <paramref name="sourceSha256Bytes"/> is the 32 raw digest bytes, <em>not</em> the UTF-8 of
    /// <c>ResolvedFont.SourceSha256</c>'s hex text; <paramref name="retainedGids"/> is the retained
    /// gid set — the used gids plus the always-retained gid 0 of §11.1 — ascending, each gid two
    /// bytes big-endian. Each of the three foreclosed readings produces a different six-letter tag
    /// from the same font and the same glyphs, which is why the clause fixes them: a tag derived two
    /// ways is two tags, and FS-07 receives it rather than deriving it.
    /// </para>
    /// <para>
    /// Content-derived and never random (RENDLIO002). The digest is the only randomness-shaped thing
    /// in the expression and it is a function of the font file's bytes.
    /// </para>
    /// </remarks>
    /// <param name="sourceSha256Bytes">The 32 raw digest bytes of the source font file.</param>
    /// <param name="retainedGids">The retained gid set, ascending.</param>
    /// <returns>The six-letter tag, drawn from <c>A</c>–<c>Z</c>.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="sourceSha256Bytes"/> is not 32 bytes long.</exception>
    internal static string SubsetTag(byte[] sourceSha256Bytes, IReadOnlyList<ushort> retainedGids)
    {
        ArgumentNullException.ThrowIfNull(sourceSha256Bytes);
        ArgumentNullException.ThrowIfNull(retainedGids);
        if (sourceSha256Bytes.Length != Sha256Length)
        {
            throw new ArgumentException(
                $"FS-06 §11.5's first operand is the {Sha256Length} raw digest bytes; this one is "
                + $"{sourceSha256Bytes.Length}.",
                nameof(sourceSha256Bytes));
        }

        byte[] message = new byte[Sha256Length + (retainedGids.Count * sizeof(ushort))];
        sourceSha256Bytes.CopyTo(message, 0);
        for (int index = 0; index < retainedGids.Count; index++)
        {
            int at = Sha256Length + (index * sizeof(ushort));
            message[at] = (byte)(retainedGids[index] >> 8);
            message[at + 1] = (byte)(retainedGids[index] & 0xFF);
        }

        Span<byte> hash = stackalloc byte[Sha256Length];
        SHA256.HashData(message, hash);

        Span<char> tag = stackalloc char[TagLength];
        for (int index = 0; index < TagLength; index++)
        {
            tag[index] = (char)('A' + (hash[index] % TagAlphabetSize));
        }

        return new string(tag);
    }

    /// <summary>
    /// The 32 digest bytes a <c>ResolvedFont.SourceSha256</c> spells.
    /// </summary>
    /// <remarks>
    /// FS-06 §1 defines that member as the lowercase hex of the font file's SHA-256, and FS-08 §3
    /// carries the same string into the IR. Parsed rather than recomputed, so the tag's first
    /// operand and the IR's <c>fonts[].sourceSha256</c> are provably the same digest: hashing the
    /// bytes again here would put a second answer to one question in the pipeline.
    /// </remarks>
    /// <param name="sourceSha256">The lowercase-hex digest.</param>
    /// <param name="parameterName">The public parameter to blame.</param>
    /// <returns>The digest bytes.</returns>
    /// <exception cref="ArgumentException">The string is not 64 lowercase hex digits.</exception>
    private static byte[] DigestBytes(string sourceSha256, string parameterName)
    {
        if (sourceSha256 is null || sourceSha256.Length != Sha256Length * 2)
        {
            throw new ArgumentException(
                $"ResolvedFont.SourceSha256 must be the {Sha256Length * 2} lowercase hex digits of a "
                + "SHA-256 digest; FS-06 §11.5 hashes the bytes it spells.",
                parameterName);
        }

        foreach (char character in sourceSha256)
        {
            if (character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))
            {
                throw new ArgumentException(
                    $"ResolvedFont.SourceSha256 carries '{character}', which is not a lowercase hex "
                    + "digit. FS-06 §1 states the member as lowercase hex and FS-08 §3 carries that "
                    + "spelling into the IR, so an uppercase or malformed digest is a producer "
                    + "defect rather than a spelling to accept.",
                    parameterName);
            }
        }

        return Convert.FromHexString(sourceSha256);
    }
}
