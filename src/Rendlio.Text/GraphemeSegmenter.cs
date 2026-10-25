using System.Globalization;

namespace Rendlio.Text;

/// <summary>
/// One grapheme cluster of a run's text — where FS-06 §9 cuts before anything is shaped.
/// </summary>
/// <remarks>
/// The offsets are UTF-16 indices into the <em>filtered</em> text (FS-06 §6.1,
/// <see cref="TextFilter"/>), for the reason <see cref="ScriptSpan"/>'s are: that is the string the
/// shaper shapes and the string IR <c>text.unicode</c> carries, so a stage indexing the stored one
/// would name characters no glyph came from.
/// </remarks>
/// <param name="Start">Index of the cluster's first code unit.</param>
/// <param name="Length">The cluster's length in code units; never zero.</param>
internal readonly record struct GraphemeCluster(int Start, int Length);

/// <summary>
/// FS-06 §9's first step — "split the text into grapheme clusters" — over one run of text.
/// </summary>
/// <remarks>
/// <para>
/// <b>The unit is UAX&#160;#29's <em>extended</em> grapheme cluster.</b> "Grapheme cluster" is
/// Unicode's term and UAX&#160;#29 defines two of them; the annex's own recommendation is that
/// implementations use the extended form, and the legacy form exists to describe what pre-2010
/// implementations did. So the extended form is the reading, and it is the one that keeps
/// <c>e</c>&#160;+&#160;U+0301 whole, keeps a Hangul syllable's jamo together, and keeps an emoji
/// ZWJ sequence in one piece.
/// </para>
/// <para>
/// <b>Why the framework, when <see cref="BidiClass"/> committed its table and
/// <see cref="ScriptItemizer"/> takes its property from HarfBuzz.</b> Those two chose as they did
/// because no route to the property they needed was both available and pinned. Here one is, and it
/// was measured rather than assumed:
/// </para>
/// <list type="bullet">
/// <item>
/// <b>It is not ICU.</b> <see cref="StringInfo"/>'s text-element methods have implemented
/// UAX&#160;#29 against tables compiled into the runtime since .NET&#160;5; <c>ICU</c> answers none
/// of it. Run under <c>DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1</c> — globalization-invariant mode,
/// where the ICU break iterators are not loaded at all — the segmentation is unchanged, including
/// the emoji ZWJ sequence and the regional-indicator pair that only a real UAX&#160;#29
/// implementation gets right. That is the measurement; docs/DEVELOPMENT.md §6 row 3's warning is
/// about the ICU-backed comparison, casing and sorting APIs, and this is not one of them.
/// </item>
/// <item>
/// <b>Windows and Linux agree.</b> The same ten sequences segment identically on this box and in
/// <c>mcr.microsoft.com/dotnet/sdk:10.0</c>, taken with the project's own
/// <c>tools/linux-gate/linux-gate.ps1 -Probe</c> — the first hard rule pointed at the platform
/// instead of at Excel. <c>GraphemeSegmenterTests</c> is the standing form of that census, so a
/// runtime whose table moved reddens a suite rather than moving a golden.
/// </item>
/// <item>
/// <b>HarfBuzz cannot answer it.</b> Its clusters are an <em>output</em> of shaping and merge
/// wherever a ligature consumed several characters or a mark attached to a base — both font-driven.
/// In the bundled Carlito, <c>f</c>&#160;+&#160;<c>i</c> comes back as one cluster, which is exactly
/// the boundary §9 requires to exist: "shape each cluster in isolation (no cross-cluster
/// ligatures/kerning)". Segmentation has to precede shaping, so the thing shaping produced cannot be
/// its input.
/// </item>
/// <item>
/// <b>A second copy of the tables would add drift, not an oracle.</b> Transcribing
/// <c>GraphemeBreakProperty.txt</c> into this file would put a hand-copied UAX&#160;#29
/// implementation next to the runtime's already-pinned one, and the census above would then be
/// checking this repo against itself. <see cref="BidiClass"/> committed its ranges because the
/// alternative was host ICU; here the alternative is a runtime table that ships with the SDK
/// <c>global.json</c> pins.
/// </item>
/// </list>
/// <para>
/// <b>Determinism.</b> The answer is a function of the pinned runtime and the text, and of nothing
/// else — no network, no clock, no host locale, no host ICU (FS-00 §3 R4, RENDLIO001/002). It does
/// not read <see cref="CultureInfo.CurrentCulture"/>: grapheme cluster boundaries are a property of
/// the text under UAX&#160;#29 and the annex states no tailoring here, which
/// <c>VerticalStackTests</c> holds it to under the same two cultures §6's suites use.
/// </para>
/// </remarks>
internal static class GraphemeSegmenter
{
    /// <summary>
    /// Splits one run's filtered text into grapheme clusters, in text order.
    /// </summary>
    /// <remarks>
    /// Every code unit of <paramref name="text"/> lands in exactly one cluster and the clusters
    /// abut, so the run's text is the concatenation of them — including an unpaired surrogate,
    /// which is a cluster of its own rather than an error. FS-06 §9 stacks whatever the cell holds,
    /// and a cluster that no font can draw is §6.7's <c>.notdef</c> count, not this stage's refusal.
    /// </remarks>
    /// <param name="text">The filtered text of one styled run (FS-06 §6.1).</param>
    /// <returns>The clusters, ascending and contiguous; empty when the text is.</returns>
    internal static List<GraphemeCluster> Segment(string text)
    {
        List<GraphemeCluster> clusters = [];
        int index = 0;
        while (index < text.Length)
        {
            int length = StringInfo.GetNextTextElementLength(text, index);
            clusters.Add(new GraphemeCluster(index, length));
            index += length;
        }

        return clusters;
    }
}
