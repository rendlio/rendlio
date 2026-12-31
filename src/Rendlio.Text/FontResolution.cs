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

    /// <summary>
    /// Step 5 — the chain of FS-06 §6 step 4 for letters the font in use does not have: the bundled families,
    /// then the fonts the user has given or allowed. Reason <c>fallback</c>.
    /// </summary>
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
/// <param name="FontBytes">
/// The complete font file, as read from its source. Not yet subsetted (FS-06 §11). A font out of a
/// collection (<c>.ttc</c>) is a file of its own here, with that one font in it (FS-06 §1).
/// </param>
/// <param name="SourceSha256">
/// Lowercase hex SHA-256 of <paramref name="FontBytes"/> — becomes IR <c>fonts[].sourceSha256</c>
/// (FS-08 §3), and one of the two operands of FS-06 §11.5's subset tag.
/// </param>
/// <param name="Synthetic">
/// <para>
/// What the two FS-07 back-ends synthesise when they draw this face (FS-06 §14), as decided by the
/// resolution that produced it.
/// </para>
/// <para>
/// <b>Carried, not derived — and that is FS-06 §14's scope rather than a style choice.</b> The
/// obvious spelling is <c>Requested.Bold &amp;&amp; !UsedBold</c>, and it is wrong: it fires on
/// every step whose face was never asked to match the request's style. FS-06 §1 step 6 is defined
/// as "bundled Carlito Regular" and asks for exactly that key, so a bold request that reaches it
/// gets an <em>exact</em> match against a Regular face and no W5009 — the weight went missing in a
/// family substitution the report already names, not in a style downgrade. Derived, this property
/// would have both back-ends embolden that page with nothing in <c>features[]</c> or
/// <c>warnings[]</c> to show for it, which is the silent approximation FS-00 §10 forbids. So the
/// value comes from FS-06 §1's style matching — the decision the W5009 and the
/// <c>F-TXT-synthetic-style</c> occurrence beside it describe — and is
/// <see cref="SyntheticStyle.None"/> everywhere that matching did not run.
/// </para>
/// <para>
/// A downgrade the other way round is <c>None</c> too, and is still a downgrade: a request for the
/// regular face of a family whose only face is bold reports W5009 and
/// <c>F-TXT-synthetic-style</c> <c>approximated</c> like any other, because the text is drawn in a
/// weight it did not ask for — but nothing un-emboldens an outline and neither back-end tries
/// (FS-06 §14.3), so there is nothing here for them to do.
/// </para>
/// <para>
/// It is a property of the resolution and therefore of the IR font id, because FS-06 §1 puts it
/// into the face identity an id is assigned per: two requests that reach one face and need
/// different ink — <c>Sans</c> and <c>Sans bold</c> over a family whose only face is Regular — are
/// two ids, not one. That is what lets both handoffs carry it once per font rather than once per
/// run without losing a request that shared a face with another.
/// </para>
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
    string SourceSha256,
    SyntheticStyle Synthetic);
