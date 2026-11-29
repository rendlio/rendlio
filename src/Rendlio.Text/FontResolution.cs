using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// The font a conversion asks for: the key FS-01 §6 style resolution produces, and the key
/// FS-06 §1 resolves (FS-06 §1).
/// </summary>
/// <remarks>
/// <para>
/// The family is carried exactly as the workbook spelled it — never trimmed, never case-folded
/// here. FS-06 §1 puts both normalisations in the matcher ("Unicode case-fold, trimmed", against
/// OpenType <c>name</c> IDs 16 then 1), which is the only place that can also decide what a match
/// means; a key that had already been folded would make <c>ResolvedFont.Requested.Family</c> —
/// the string the compat report shows the user under
/// <c>fonts.substitutions[].requested</c> — a name they never wrote.
/// </para>
/// <para>
/// Resolution is memoised per conversion in a <see cref="Dictionary{TKey,TValue}"/> keyed by this
/// record (FS-06 §1), so its compiler-generated equality and hash code are load-bearing: all three
/// members are value types or strings, and strings compare ordinally, which is what makes two runs
/// over the same workbook memoise identically.
/// </para>
/// </remarks>
/// <param name="Family">The requested family, verbatim from the style record.</param>
/// <param name="Bold">True when the style asks for the bold face.</param>
/// <param name="Italic">True when the style asks for the italic face.</param>
public sealed record FontKey(string Family, bool Bold, bool Italic);

/// <summary>
/// Which step of the FS-06 §1 resolution order produced a <see cref="ResolvedFont"/>. Declared in
/// that order, so the numeric values read as "how far down the chain we had to go".
/// </summary>
public enum FontSource
{
    /// <summary>
    /// Step 1 — a face from <c>--fonts-dir</c> / <c>RENDLIO_FONTS_DIR</c>. Skipped entirely under
    /// the sandbox (FS-12 §16.1, §12.4).
    /// </summary>
    UserDir,

    /// <summary>
    /// Step 2 — a face from the platform's font set, reachable only with
    /// <c>--use-system-fonts</c>. Off by default because machine state must not leak into output
    /// (FS-06 §1), and refused under the sandbox (FS-12 §16.2).
    /// </summary>
    System,

    /// <summary>Step 3 — one of the twenty-six faces in <see cref="BundledFonts"/> (FS-06 §2).</summary>
    Bundled,

    /// <summary>
    /// Step 4 — the FS-06 §3 metric-substitution table. Carries reason
    /// <c>metric-substitute</c>, or <c>missing-default</c> for the Aptos rows, which have no
    /// metric-compatible open substitute at all.
    /// </summary>
    MetricSubstitute,

    /// <summary>Step 5 — the per-script fallback chain of FS-06 §6 step 5. Reason <c>fallback</c>.</summary>
    ScriptFallback,

    /// <summary>
    /// Step 5b — FS-06 §1's family-class fallback: a family with no §3 row and no face is sorted
    /// into serif, monospace or sans and answered with the bundled face of that kind. Reason
    /// <c>fallback</c>, W5003, and the family in <c>fonts.missing[]</c> — it substitutes nothing,
    /// it falls back to something of the right shape.
    /// </summary>
    FamilyClass,

    /// <summary>
    /// Step 6 — bundled Carlito Regular, the end of the chain. Reason <c>fallback</c>; characters
    /// with no glyph even here render <c>.notdef</c> and raise W5004.
    /// </summary>
    LastResort,
}

/// <summary>
/// One resolved font: what was asked for, what was actually used, and how honestly the two are
/// related (FS-06 §1). Every instance whose <see cref="UsedFamily"/> differs from
/// <c>Requested.Family</c> is also a <c>fonts.substitutions[]</c> row in the compat report and a
/// W5xxx warning — FS-06 §1's reporting contract, and FS-00 §10's no-silent-approximation rule.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="FontBytes"/> is a mutable array, so the compiler-generated
/// <see cref="object.Equals(object?)"/> compares it by reference, not by content. Two resolutions
/// of the same face are equal only if they were handed the same array instance. Compare
/// <see cref="SourceSha256"/> instead when the question is "are these the same font bytes" — that
/// is what the digest is for, and it is the value that reaches the IR.
/// </para>
/// <para>
/// The record does not validate its members. The resolver that produces them (FS-06 §1, a later
/// child of this front) is the public boundary and owns that check; this type is the shape FS-06 §1
/// declares, in the same relationship to it that <c>Rendlio.Ir.IrFont</c> has to FS-08 §3.
/// </para>
/// </remarks>
/// <param name="IrFontId">
/// Dense, 0-based, assigned in first-use order — becomes IR <c>fonts[].id</c> (FS-08 §3).
/// </param>
/// <param name="Requested">The key this resolution answered, family spelled as the workbook spelled it.</param>
/// <param name="UsedFamily">The family actually used. Equal to <c>Requested.Family</c> when nothing was substituted.</param>
/// <param name="UsedBold">Whether the face actually used is bold. May differ from the request when W5009 fired.</param>
/// <param name="UsedItalic">Whether the face actually used is italic. May differ from the request when W5009 fired.</param>
/// <param name="Source">Which FS-06 §1 step produced the face.</param>
/// <param name="SubstitutionReason">
/// <see langword="null"/> when the family was honoured, otherwise exactly one of
/// <c>"metric-substitute"</c>, <c>"fallback"</c> or <c>"missing-default"</c> — the three spellings
/// FS-06 §1's reporting contract admits in <c>fonts.substitutions[].reason</c>. A style-only
/// downgrade (W5009) leaves this <see langword="null"/>: the family was honoured.
/// </param>
/// <param name="FontBytes">The complete font file, as read from its source. Not yet subsetted (FS-06 §11).</param>
/// <param name="SourceSha256">
/// Lowercase hex SHA-256 of <paramref name="FontBytes"/> — becomes IR <c>fonts[].sourceSha256</c>
/// (FS-08 §3), and one of the two operands of FS-06 §11.5's subset tag.
/// </param>
public sealed record ResolvedFont(
    int IrFontId,
    FontKey Requested,
    string UsedFamily,
    bool UsedBold,
    bool UsedItalic,
    FontSource Source,
    string? SubstitutionReason,
    byte[] FontBytes,
    string SourceSha256)
{
    /// <summary>
    /// What the back-ends synthesise when they draw this face, because the request asked for it
    /// and the face does not carry it (FS-06 §1, §14).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Derived rather than stored, so the answer cannot come to disagree with the two pairs of
    /// booleans it is about: an attribute is synthesised exactly when it was requested and the
    /// chosen face lacks it. The converse never is — a request for the regular face served by the
    /// only face a family has, a bold one, still reports the FS-06 §1 downgrade and still carries
    /// <c>F-TXT-synthetic-style</c> as <c>approximated</c>, but nothing can un-embolden an
    /// outline and neither back-end tries (FS-06 §14.3).
    /// </para>
    /// <para>
    /// It is a property of the resolution and therefore of the IR font id, because FS-06 §1 puts
    /// it into the face identity an id is assigned per: two requests that reach one face and need
    /// different ink — <c>Sans</c> and <c>Sans bold</c> over a family whose only face is Regular —
    /// are two ids, not one. That is what lets both handoffs carry it once per font rather than
    /// once per run without losing a request that shared a face with another.
    /// </para>
    /// </remarks>
    public SyntheticStyle Synthetic =>
        (Requested.Bold && !UsedBold ? SyntheticStyle.Bold : SyntheticStyle.None)
        | (Requested.Italic && !UsedItalic ? SyntheticStyle.Oblique : SyntheticStyle.None);
}
