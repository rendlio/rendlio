using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §11.1's input, accumulated over a whole document: which gids each <c>IrFontId</c> used,
/// and the <c>gid → unicode string</c> map §11.6 hands FS-07, built from the §6.6 cluster maps.
/// </summary>
/// <remarks>
/// <para>
/// <b>The whole document, not the cell.</b> FS-06 §11.1 subsets "per <c>IrFontId</c>, over the
/// union of gids used in the whole document", so the union has to outlive every shaping call: one
/// instance is created per conversion, every <see cref="ShapedCell"/>, <see cref="ShapedLine"/> or
/// <see cref="ShapedVerticalText"/> FS-06 §6 produces <em>for drawing</em> is added to it, and
/// FS-07's embedding step reads it once at the end. Subsetting per cell would embed one face many
/// times over; subsetting per sheet would do it once per sheet. Both are visible in the output as
/// size, and both would move the §11.5 tag, which is the front's determinism metric.
/// </para>
/// <para>
/// <b>Who does the adding is settled, and it is not the caller</b> — FS-06 OPEN-18. The instance
/// the conversion subsets from is <see cref="TextShaper.Usage"/>, which the shaper writes into as it
/// returns each drawn result, so a layout stage cannot forget to. Its remarks carry the reasoning;
/// this type stays usable on its own because the accumulation rule is worth stating once, in the
/// place FS-07 reads it from.
/// </para>
/// <para>
/// <b>Gid 0 is in every retained set.</b> FS-06 §11.1 retains it always, so
/// <see cref="RetainedGids"/> reports it for a face whose glyphs were never drawn as readily as for
/// one whose were. That is also what makes a face resolved but never painted still subsettable —
/// FS-07 §1 calls <c>EmbedFont</c> for every <c>DocumentIr.fonts[]</c> entry, and every resolved
/// face is one.
/// </para>
/// <para>
/// <b>Determinism.</b> Gids come back ascending and the map enumerates ascending by gid, so nothing
/// downstream depends on the order cells were added in. The one place where the order of arrival
/// could have mattered — two clusters reaching one gid with different strings — is settled by a
/// content-derived rule rather than by first-seen (FS-06 OPEN-14), so two documents with the same
/// text in a different sheet order produce the same map (FS-00 §3 R4).
/// </para>
/// <para>
/// <b>Thread safety.</b> Every member takes one lock, for the reason <see cref="TextShaper"/>'s do:
/// a conversion that shapes sheets in parallel would otherwise be mutating one accumulator from
/// several threads, and the union it produced would depend on the interleaving.
/// </para>
/// </remarks>
public sealed class GlyphUsage
{
    /// <summary>The gid FS-06 §11.1 retains in every subset — <c>.notdef</c>.</summary>
    private const ushort AlwaysRetainedGid = 0;

    private readonly object _gate = new();
    private readonly SortedDictionary<int, FaceUsage> _faces = [];

    /// <summary>
    /// Every <c>IrFontId</c> this accumulator has seen, ascending.
    /// </summary>
    /// <remarks>
    /// A face reaches this list by having had a glyph drawn in it. A face that FS-06 §1 resolved and
    /// nothing ever painted is absent, which is why <see cref="RetainedGids"/> answers for an id
    /// that is not here rather than refusing: FS-07 embeds per <c>fonts[]</c> entry, and that list
    /// is the resolver's, not this one's.
    /// </remarks>
    public IReadOnlyList<int> FontIds
    {
        get
        {
            lock (_gate)
            {
                return [.. _faces.Keys];
            }
        }
    }

    /// <summary>
    /// Adds every glyph of one shaped cell (FS-06 §6), across all of its visual line segments.
    /// </summary>
    /// <param name="cell">The shaped cell.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cell"/> is <see langword="null"/>.</exception>
    public void Add(ShapedCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        lock (_gate)
        {
            foreach (ShapedLine line in cell.Lines)
            {
                AddLine(line);
            }
        }
    }

    /// <summary>
    /// Adds every glyph of one shaped visual line segment (FS-06 §6).
    /// </summary>
    /// <param name="line">The shaped segment.</param>
    /// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
    public void Add(ShapedLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        lock (_gate)
        {
            AddLine(line);
        }
    }

    /// <summary>
    /// Adds every glyph of one vertical stack (FS-06 §9), across all of its grapheme clusters.
    /// </summary>
    /// <remarks>
    /// §9's stack is one cell, like <see cref="Add(ShapedCell)"/>'s, and each of its clusters was
    /// shaped through the same §6.2–§6.7 pipeline as a horizontal segment — so this is that method's
    /// body over <see cref="ShapedVerticalText.Lines"/>, and a stacked cell and a wrapped one
    /// contribute to the union the same way. The ops' §9 placement is not read: the union is gids
    /// and cluster strings, and neither moves when a cluster does.
    /// </remarks>
    /// <param name="text">The stacked cell.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public void Add(ShapedVerticalText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (_gate)
        {
            foreach (ShapedLine line in text.Lines)
            {
                AddLine(line);
            }
        }
    }

    /// <summary>
    /// FS-06 §11.5's retained gid set for one face: the gids it used, plus the always-retained
    /// gid 0, ascending and without repeats.
    /// </summary>
    /// <param name="irFontId">The face's <c>IrFontId</c> (FS-08 §3).</param>
    /// <returns>
    /// The retained set. <c>[0]</c> for a face nothing drew in — including one this accumulator has
    /// never seen.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="irFontId"/> is negative.</exception>
    public IReadOnlyList<ushort> RetainedGids(int irFontId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(irFontId);
        lock (_gate)
        {
            if (!_faces.TryGetValue(irFontId, out FaceUsage? face))
            {
                return [AlwaysRetainedGid];
            }

            return [.. face.Gids];
        }
    }

    /// <summary>Whether gid 0 was drawn in a face, and is not only kept because it always is.</summary>
    /// <param name="irFontId">The face's <c>IrFontId</c> (FS-08 §3).</param>
    /// <returns>Whether some text of the document is a box in this face.</returns>
    internal bool DrawsPlaceholder(int irFontId)
    {
        lock (_gate)
        {
            return _faces.TryGetValue(irFontId, out FaceUsage? face) && face.DrawsPlaceholder;
        }
    }

    /// <summary>
    /// FS-06 §11.6's <c>gid → unicode string</c> map for one face, ascending by gid.
    /// </summary>
    /// <remarks>
    /// A snapshot, not a view: FS-07's embedding step reads it while nothing else is adding, but a
    /// live dictionary handed out of a lock is one a later cell could mutate underneath the caller.
    /// </remarks>
    /// <param name="irFontId">The face's <c>IrFontId</c> (FS-08 §3).</param>
    /// <returns>The map; empty for a face nothing drew in.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="irFontId"/> is negative.</exception>
    public IReadOnlyDictionary<ushort, string> GidToUnicode(int irFontId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(irFontId);
        lock (_gate)
        {
            if (!_faces.TryGetValue(irFontId, out FaceUsage? face))
            {
                return new SortedDictionary<ushort, string>();
            }

            return new SortedDictionary<ushort, string>(face.Unicode);
        }
    }

    /// <summary>Accumulates one segment. The caller holds <see cref="_gate"/>.</summary>
    /// <param name="line">The shaped segment.</param>
    private void AddLine(ShapedLine line)
    {
        foreach (ShapedRun run in line.Runs)
        {
            int fontId = run.Font.IrFontId;
            if (!_faces.TryGetValue(fontId, out FaceUsage? face))
            {
                face = new FaceUsage();
                _faces.Add(fontId, face);
            }

            foreach (IrGlyph glyph in run.Op.Glyphs)
            {
                face.Gids.Add(glyph.Gid);
                face.DrawsPlaceholder |= glyph.Gid == AlwaysRetainedGid;
            }

            foreach (ShapedCluster cluster in run.Clusters)
            {
                // FS-06 §11.6: the whole cluster string, to its lead glyph. The cluster map is
                // indexed against the run's own text and glyph list, which is what makes this
                // ligature-safe without this type knowing what a ligature is.
                ushort lead = run.Op.Glyphs[cluster.FirstGlyph].Gid;
                string text = run.Text.Substring(cluster.TextStart, cluster.TextLength);
                face.Record(lead, text);
            }
        }
    }

    /// <summary>One face's accumulated usage.</summary>
    private sealed class FaceUsage
    {
        /// <summary>
        /// The gids drawn in this face, plus the gid FS-06 §11.1 always retains. Seeded with it so
        /// that the retained set is complete however few glyphs the document turns out to use.
        /// </summary>
        internal SortedSet<ushort> Gids { get; } = [AlwaysRetainedGid];

        /// <summary>Whether gid 0 was drawn.</summary>
        internal bool DrawsPlaceholder { get; set; }

        /// <summary>The lead-glyph map, ascending by gid.</summary>
        internal SortedDictionary<ushort, string> Unicode { get; } = [];

        /// <summary>Whether gid 0 has stood in for more than one string.</summary>
        private bool _placeholderSaysNothing;

        /// <summary>
        /// Records one cluster's string against its lead glyph, keeping the better of two answers
        /// when a gid has already been recorded.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>FS-06 OPEN-14.</b> §11.6 states the rule per cluster, and over a whole document two
        /// clusters can reach one gid with different strings — §6.4's own example is Carlito drawing
        /// <c>e</c>+U+0301 as the same composed glyph U+00E9 maps to, so <c>"é"</c> and
        /// <c>"é"</c> both lead to it. The tiebreak is shortest-then-ordinal rather than
        /// first-seen because it has to be a property of the strings and not of the order cells were
        /// shaped in: a document whose sheets were visited the other way round must produce the same
        /// <c>ToUnicode</c> CMap (FS-00 §3 R4).
        /// </para>
        /// <para>
        /// <b>Determinism is the whole of the reason: shortest is not the better extraction in
        /// general.</b> Carlito's <c>fi</c> ligature is the counterexample, and it is reachable.
        /// Gid 67 is led by the one-character cluster U+FB01, which the face's <c>cmap</c> maps
        /// straight to it, and by the two-character cluster <c>f</c>+<c>i</c>, which <c>GSUB</c>
        /// reaches. Nothing in this pipeline normalises — FS-06 §6.1's filter touches C0 alone — so
        /// a workbook that spells it both ways keeps the presentation form, and FS-07 §7 then
        /// extracts <c>"ﬁ"</c> from text a reader typed as two letters, which is what §11.6's
        /// ligature-safety exists to prevent. No monotone length rule is right for both cases:
        /// longest-wins would take <c>f</c>+<c>i</c> here and the decomposed spelling above. Which
        /// string is the better answer is exactly what OPEN-14 leaves open; that the answer may not
        /// depend on sheet order is what is settled.
        /// </para>
        /// </remarks>
        /// <param name="lead">The cluster's lead glyph.</param>
        /// <param name="text">The cluster's whole string.</param>
        internal void Record(ushort lead, string text)
        {
            if (text.Length == 0)
            {
                // A gid whose ToUnicode entry says nothing is worse than one that says something
                // partial, and shortest-wins gives an empty string every gid it is offered. Not
                // reachable today — TextShaper.ClustersOf clamps an out-of-range HarfBuzz cluster
                // to the run's end, which is the only shape a zero-length cluster arrives in — so
                // this keeps the invariant local to the rule that depends on it.
                return;
            }

            if (lead == AlwaysRetainedGid && _placeholderSaysNothing)
            {
                return;
            }

            if (!Unicode.TryGetValue(lead, out string? existing))
            {
                Unicode.Add(lead, text);
                return;
            }

            if (lead == AlwaysRetainedGid && existing != text)
            {
                // Gid 0 is the box every character without a glyph is drawn as. While it stands for
                // one character its entry is true; for a second one no entry is, and choosing one
                // would make a reader copy a Thai sentence as one letter repeated (FS-06 §11.6). What
                // the text really says is then on the page itself: FS-07 §4's /ActualText.
                Unicode.Remove(lead);
                _placeholderSaysNothing = true;
                return;
            }

            if (text.Length < existing.Length
                || (text.Length == existing.Length
                    && string.CompareOrdinal(text, existing) < 0))
            {
                Unicode[lead] = text;
            }
        }
    }
}
