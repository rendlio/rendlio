using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// The FS-06 warning table: every code the module owns, with the wording FS-06 publishes for it.
/// FS-06 owns W5001–W5099 (fonts and text) of the shared ranges FS-00 §8 partitions.
/// </summary>
/// <remarks>
/// <para>Registered exactly once, and complete — all nine rows of FS-06's table, including the
/// five this front does not yet emit. <see cref="WarningMessageTable.Create"/> throws on a
/// duplicate code and <see cref="WarningMessageTable.Combine"/> throws rather than picking a
/// winner, so a second FS-06 table carrying any of these rows would be a hard failure at
/// composition. Later children of this front therefore <em>emit</em> these codes; they do not
/// re-register them. The same shape, and the same reason, as
/// <c>Rendlio.Ooxml.ParseWarnings</c>.</para>
/// <para>Templates are the FS text verbatim. The only mechanical change is the placeholder
/// spelling: FS-06 writes named holes (<c>{requested}</c>, <c>{used}</c>) and
/// <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so they become positional in
/// FS order — the <c>Rendlio.NumberFormats</c> precedent.</para>
/// <para>The in-module <see cref="WarningMessageTable"/> form rather than the data-only one
/// <c>Rendlio.NumberFormats</c> uses: that form exists because a leaf library may not reference
/// <c>Rendlio.Report</c> (FS-00 §4), and this project does reference it — FS-06 §1's reporting
/// contract records substitutions through <c>ReportBuilder</c> at the moment of decision.</para>
/// </remarks>
public static class TextWarnings
{
    /// <summary>
    /// A requested family has no metric-compatible open substitute; widths and breaks will drift
    /// (FS-06 §1 step 4, §3's <c>missing-default</c> rows).
    /// </summary>
    public const string NoMetricCompatibleSubstitute = "W5001";

    /// <summary>A requested family was replaced by a metric-compatible one (FS-06 §3).</summary>
    public const string MetricCompatibleSubstitution = "W5002";

    /// <summary>
    /// A requested family was not available and a fallback was used — FS-06 §1 steps 5 and 6, and
    /// §3's Arial/Times rows.
    /// </summary>
    public const string FontNotAvailable = "W5003";

    /// <summary>Characters with no glyph in any font of the chain (FS-06 §6 step 7).</summary>
    public const string MissingGlyphs = "W5004";

    /// <summary>Right-to-left text rendered in logical order at M1 (FS-06 §6.3).</summary>
    public const string RightToLeftDetected = "W5005";

    /// <summary>CJK text with no covering font (FS-06 §10).</summary>
    public const string CjkTextDetected = "W5006";

    /// <summary>A file in the fonts directory could not be read as a font (FS-06 §1 step 1).</summary>
    public const string FontFileUnreadable = "W5007";

    /// <summary>A font whose <c>OS/2.fsType</c> forbids embedding was rejected (FS-06 §1).</summary>
    public const string EmbeddingRestricted = "W5008";

    /// <summary>
    /// The family matched but the exact style face was absent, so the preference order chose
    /// another face of the same family (FS-06 §1).
    /// </summary>
    public const string StyleFaceMissing = "W5009";

    /// <summary>
    /// W5009's first argument for a bold request. FS-06 spells the hole <c>{bold/italic}</c> —
    /// the style that was asked for and is missing — and the four spellings a
    /// <see cref="FontKey"/> can produce are named here rather than composed at the call site, so
    /// the message reads the same wherever the style-preference order fires.
    /// </summary>
    public const string BoldStyle = "bold";

    /// <summary>W5009's first argument for an italic request.</summary>
    public const string ItalicStyle = "italic";

    /// <summary>W5009's first argument for a bold-italic request.</summary>
    public const string BoldItalicStyle = "bold italic";

    /// <summary>
    /// W5009's first argument for a regular request — reachable when a family ships only slanted
    /// or emboldened faces, which the preference order then picks from.
    /// </summary>
    public const string RegularStyle = "regular";

    /// <summary>The FS-06 warning-code table, verbatim (FS-06 "Warning codes").</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(
            NoMetricCompatibleSubstitute,
            "Font '{0}' has no metric-compatible substitute; used '{1}'. Column widths and line "
            + "breaks may drift from Excel."),
        new(MetricCompatibleSubstitution, "Font '{0}' substituted by metric-compatible '{1}'."),
        new(FontNotAvailable, "Font '{0}' not available; fell back to '{1}'."),
        new(
            MissingGlyphs,
            "{0} character(s) in {1} have no glyph in any available font; rendered as placeholder."),
        new(
            RightToLeftDetected,
            "Right-to-left text detected in {0}; rendered left-to-right (RTL support arrives in a "
            + "later release)."),
        new(
            CjkTextDetected,
            "CJK text detected in {0} with no covering font; supply one via --fonts-dir (e.g. Noto "
            + "Sans CJK)."),
        new(FontFileUnreadable, "Font file '{0}' in fonts directory could not be read; ignored."),
        new(EmbeddingRestricted, "Font '{0}' forbids embedding (fsType); not used."),
        new(StyleFaceMissing, "Style {0} of '{1}' not available; used '{2}'."),
    ]);

    /// <summary>
    /// W5009's first argument for one requested style — the <c>{bold/italic}</c> hole.
    /// </summary>
    /// <param name="bold">Whether the request asked for bold.</param>
    /// <param name="italic">Whether the request asked for italic.</param>
    /// <returns>One of the four style spellings.</returns>
    public static string DescribeStyle(bool bold, bool italic) => (bold, italic) switch
    {
        (true, true) => BoldItalicStyle,
        (true, false) => BoldStyle,
        (false, true) => ItalicStyle,
        (false, false) => RegularStyle,
    };
}
