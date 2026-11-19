using Rendlio.Report;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The FS-07 warning table: every code this module owns, with the wording FS-07 publishes for it.
/// FS-00 §8 gives <c>W7xxx</c> — PDF and PNG output — to FS-07.
/// </summary>
/// <remarks>
/// <para><b>Registered exactly once, and complete</b> — every row of FS-07's "Warning codes"
/// section, including the ones a given change does not emit.
/// <see cref="WarningMessageTable.Create"/> throws on a duplicate code and
/// <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so a second FS-07
/// table carrying any of these rows would be a hard failure the moment the engine composed the two.
/// Later children of this front therefore <em>emit</em> these codes; they do not re-register them.
/// The same shape, and the same reason, as <c>Rendlio.Text.TextWarnings</c> and
/// <c>Rendlio.Ooxml.ParseWarnings</c>.</para>
/// <para><b>Who raises what.</b> W7001 is the §12 size budget, measured over the byte array
/// <c>EndDoc</c> returns; W7002 is the PDF/A-2b <c>.notdef</c> substitution of §7 row 5 and W7004
/// its documented fallback when the substitution has no <c>glyf</c> outline to draw (OPEN-19), both
/// through <see cref="PdfNotdefPlaceholders"/>; W7003 is an image transcode from §6's table. The
/// first three rows landed together before any of them had a caller, because the alternative is
/// three children each editing this one file — and because FS-09 §6 requires the wording to come
/// from a table rather than from a call site, which is only true of a table that is there before
/// the first call site is.</para>
/// <para><b>Templates are the FS text verbatim.</b> The only mechanical change is the placeholder
/// spelling: FS-07 writes named holes (<c>{sizeMB}</c>, <c>{count}</c>) and
/// <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so they become positional in FS
/// order — the <c>Rendlio.NumberFormats</c> precedent. <c>Fs07WarningTableTests</c> parses FS-07's
/// own table and compares, so a template edited on one side only reddens.</para>
/// </remarks>
public static class PdfWarnings
{
    /// <summary>
    /// The emitted PDF is larger than FS-07 §12's 50 MB budget. The file is still written — the
    /// budget is a report entry, never a refusal to emit.
    /// </summary>
    public const string OutputSizeBudgetExceeded = "W7001";

    /// <summary>
    /// Missing glyphs were drawn as placeholder outlines because PDF/A-2b forbids a
    /// <c>.notdef</c> reference (FS-07 §7 row 5, FS-06 §6 step 7).
    /// </summary>
    public const string NotdefSubstituted = "W7002";

    /// <summary>An image was re-encoded rather than passed through (FS-07 §6).</summary>
    public const string ImageTranscoded = "W7003";

    /// <summary>
    /// Missing glyphs were omitted under PDF/A-2b: the profile forbids referencing
    /// <c>.notdef</c> and their font's embedded subset is CFF-flavoured, so it carries no
    /// <c>glyf</c> outline to draw in its place (FS-07 §7 row 5, OPEN-19).
    /// </summary>
    public const string NotdefOutlineUnavailable = "W7004";

    /// <summary>The FS-07 warning-code table, verbatim (FS-07 "Warning codes").</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(
            OutputSizeBudgetExceeded,
            "Output PDF is {0} MB (budget 50 MB); consider --dpi/image-heavy input review."),
        new(
            NotdefSubstituted,
            "{0} missing glyph(s) drawn as placeholder boxes to satisfy PDF/A-2b (.notdef "
            + "forbidden)."),
        new(ImageTranscoded, "Image '{0}' transcoded ({1} → {2})."),
        new(
            NotdefOutlineUnavailable,
            "{0} missing glyph(s) omitted: PDF/A-2b forbids a .notdef reference and this font's "
            + "CFF outlines cannot be drawn as a placeholder; --format pdf shows them."),
    ]);
}
