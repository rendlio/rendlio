namespace Rendlio.Text;

/// <summary>
/// One break unit of a logical string — the text between two consecutive UAX&#160;#14 line-break
/// opportunities, and the smallest piece FS-03 §8.5's greedy fill may place on a line.
/// </summary>
/// <remarks>
/// <para>
/// The offsets are UTF-16 indices into the string handed to <see cref="LineBreaker.Segment"/> and
/// into no other. That is the difference from <see cref="GraphemeCluster"/>, whose offsets are into
/// the <em>filtered</em> text (FS-06 §6.1), and it is deliberate: §8.5 breaks the cell's logical
/// string and shapes each resulting line afterwards (its step 3), so the string this front is asked
/// about is the one the caller still holds. Filtering first would move every index past a dropped
/// C0 control and would change the answer as well as the offsets — U+0009 is <c>BA</c>, a break
/// opportunity, and the U+0020 §6.1 replaces it with is <c>SP</c>.
/// </para>
/// <para>
/// The units of one string abut and tile it, so the string is the concatenation of them.
/// </para>
/// </remarks>
/// <param name="Start">Index of the unit's first code unit.</param>
/// <param name="Length">The unit's length in code units; never zero.</param>
/// <param name="Mandatory">
/// Whether the break at the unit's <em>end</em> is a hard line break — the unit ends with
/// <c>BK</c>, <c>CR</c>, <c>LF</c> or <c>NL</c> and UAX&#160;#14's LB4/LB5 require the break rather
/// than merely allowing it. The end of the text is not reported this way: LB3's break there is a
/// position rather than a character, and every caller already knows the string ended.
/// </param>
public readonly record struct LineBreakUnit(int Start, int Length, bool Mandatory);

/// <summary>
/// UAX&#160;#14, the Unicode line breaking algorithm: where a line <em>may</em> be broken.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this front decides and what it does not.</b> FS-06 §12 classifies the opportunities;
/// the layout of a shape or a chart decides which of them it takes, because only that knows the width of
/// the line and the shaped advance of a candidate prefix. So this API answers one question — "where
/// could this string be broken, in order?" — and answers it for every string, with no width, no
/// font and no cell in its signature. <see cref="DictionaryScripts"/> answers the one question a
/// caller cannot ask of that output: which of the opportunities are missing because the annex left
/// them to a dictionary, which is the deviation §12 obliges the consumer to report.
/// </para>
/// <para>
/// <b>Mandatory breaks are reported, and FS-03 §8.5 step 1 keeps its own LF split.</b> The two are
/// not a duplication with one of them redundant. The algorithm cannot leave hard breaks out: LB4,
/// LB5 and LB6 are in the annex's own non-tailorable section, and the soft opportunities around a
/// hard break are computed from it — suppressing them here would silently answer a different
/// question at those positions. Reporting them also makes the API total, so a caller that has not
/// pre-split gets the right answer instead of a wrong one. §8.5 step 1 stays because it is the FS's
/// rule and not this front's to move, and the two agree on U+000A by construction. They are not the
/// same set: U+000B, U+000C, U+0085, U+2028 and U+2029 are hard breaks to UAX&#160;#14 and are not
/// U+000A, so a caller that splits on LF alone and then asks this front still sees them here.
/// </para>
/// <para>
/// <b>Numbers follow the annex's Example 7 tailoring, not its default LB25.</b> UAX&#160;#14 §8.2
/// Example 7 replaces LB25 with five regular-expression rules and tailors LB13 alongside them, and
/// Unicode's own conformance data — <c>LineBreakTest.txt</c>, whose header says so outright — is
/// generated under that tailoring. Two reasons to take it, in this order. It is the only executable
/// oracle that exists for this algorithm, so implementing anything else would make "UAX&#160;#14
/// conformant" a claim nothing in the tree could check; and it is the better rule for a spreadsheet,
/// where the default LB25's pair list is the annex's own stated approximation of the number pattern
/// and this is the pattern itself — <c>$(12.35)</c> and <c>2,1234</c> stay whole. It is not Excel's
/// rule for a cell, which has one of its own (FS-03 §8.5 step 2).
/// </para>
/// <para>
/// <b>Determinism.</b> Every input is the string and <see cref="LineBreakProperty"/>'s committed
/// tables — no network, no clock, no host locale, no ICU break iterator (FS-00 §3 R4,
/// RENDLIO001/002). The tailorings the annex leaves to a locale are not reachable from here,
/// which is the point: two boxes must break one cell in one place.
/// </para>
/// </remarks>
public static class LineBreaker
{
    /// <summary>
    /// Splits one logical string into break units, in text order.
    /// </summary>
    /// <remarks>
    /// Every code unit of <paramref name="text"/> lands in exactly one unit and the units abut, so
    /// the string is the concatenation of them — including an unpaired surrogate, which UAX&#160;#14
    /// classifies (as <c>SG</c>, which LB1 resolves to <c>AL</c>) rather than refusing. A unit may
    /// be wider than any line; FS-03 §8.5 step 2 places such a unit alone and lets it overflow.
    /// </remarks>
    /// <param name="text">The logical string of one cell, or of one hard-break segment of it.</param>
    /// <returns>The units, ascending and contiguous; empty when the text is.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    public static IReadOnlyList<LineBreakUnit> Segment(string text) => [.. Units(text)];

    /// <summary>
    /// The units of <see cref="Segment"/>, each worked out when it is asked for: who wants the first lines of a text
    /// alone reads no more of it than they hold, and one character beyond.
    /// </summary>
    /// <param name="text">The logical string of one cell, or of one hard-break segment of it.</param>
    /// <param name="checkpoint">
    /// Called after every ten thousand characters that are read, so that a host can end a long text by throwing
    /// (FS-12 §6), or <see langword="null"/>. A unit can be as long as the text, so whoever asks for the next one
    /// does not know how long it takes.
    /// </param>
    /// <returns>The units, ascending and contiguous; empty when the text is.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    public static IEnumerable<LineBreakUnit> Units(string text, Action? checkpoint = null)
    {
        ArgumentNullException.ThrowIfNull(text);

        return Divide(text, checkpoint);
    }

    private static IEnumerable<LineBreakUnit> Divide(string text, Action? checkpoint)
    {
        using IEnumerator<Cluster> clusters = Fold(text, checkpoint).GetEnumerator();
        if (!clusters.MoveNext())
        {
            yield break;
        }

        Cluster? twoBefore = null;
        Cluster before = clusters.Current;
        Cluster? next = Next(clusters);
        Cluster? lastNonSpace = null;
        LineBreakClass? beforeLastNonSpace = null;
        var state = State.Start(before);
        int start = 0;
        while (next is { } after)
        {
            if (before.Class != LineBreakClass.SP)
            {
                (lastNonSpace, beforeLastNonSpace) = (before, twoBefore?.Class);
            }

            next = Next(clusters);
            Break decision = Decide(new Place(twoBefore, before, after, next, lastNonSpace, beforeLastNonSpace), state);
            if (decision != Break.Prohibited)
            {
                yield return new LineBreakUnit(start, after.Start - start, decision == Break.Mandatory);
                start = after.Start;
            }

            state = state.Advance(after);
            (twoBefore, before) = (before, after);
        }

        yield return new LineBreakUnit(start, text.Length - start, IsHardBreak(before.Class));
    }

    private static Cluster? Next(IEnumerator<Cluster> clusters) => clusters.MoveNext() ? clusters.Current : null;

    /// <summary>
    /// The scripts in one string whose line breaking UAX&#160;#14 leaves to a dictionary, in the
    /// order they first appear.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>What this is for.</b> The annex gives Thai, Lao, Khmer, Burmese and their neighbours class
    /// <c>SA</c> and leaves their breaking to a dictionary. This engine has none and will not read
    /// the host's (FS-00 §3 R4), so LB1's stated default applies — <c>SA</c> becomes <c>AL</c> or
    /// <c>CM</c> — and <see cref="Segment"/> therefore offers <em>no</em> opportunity inside a run
    /// of one of them: a line of such a cell ends at a space or a hyphen, and a run longer than the line is cut
    /// where the line is full (FS-03 §8.5 step 2).
    /// </para>
    /// <para>
    /// That is a documented deviation from correct breaking and FS-06 §12 does not let it be a
    /// silent one (FS-00 §10). The entry belongs at the point of use, because a report entry needs
    /// a location and this front is handed a bare string: <b>the consumer records
    /// <c>F-TXT-linebreak</c> as <c>approximated</c></b>, with a <c>detail</c> naming the script,
    /// for a cell that needed a soft break and whose text this method answers non-empty for, unless Excel cuts
    /// that script where the line is full too (Burmese, Tai Le and New Tai Lue; FS-06 OPEN-16). Both
    /// halves are required, and the first is <em>needed</em> rather than <em>taken</em>: a Thai
    /// cell that fitted its column needed no break and was rendered faithfully, so there is
    /// nothing to report about it, while one whose run is wider than its column needed a break and
    /// got none — which is the deviation itself, and the cell the entry exists for. FS-03 §8.5
    /// states the trigger in step 2's own terms.
    /// </para>
    /// <para>
    /// <b>Why the names come from here.</b> The class the caller can see has already been resolved,
    /// so nothing in <see cref="Segment"/>'s output distinguishes a Thai letter from any other
    /// letter; the pre-LB1 extent lives beside the table in <see cref="LineBreakProperty"/> and the
    /// names are the UCD's own <c>Script</c> values, read from the file the same derivation pinned.
    /// Burmese therefore names itself <c>Myanmar</c>. A string may carry more than one — a cell
    /// holding Thai and Khmer is ordinary in a glossary — so the answer is a list rather than the
    /// first one found, and a <c>detail</c> that named only one of them would be a report entry
    /// that was true and incomplete.
    /// </para>
    /// <para>
    /// <b>Determinism.</b> Committed tables and a binary search, like everything else here: no
    /// locale, no ICU, no host script data (FS-00 §3 R4, RENDLIO001/002).
    /// </para>
    /// </remarks>
    /// <param name="text">The logical string of one cell, or of one hard-break segment of it.</param>
    /// <returns>
    /// The distinct UCD <c>Script</c> values of the <c>SA</c>-derived characters in
    /// <paramref name="text"/>, in first-appearance order; empty when it carries none, which is the
    /// ordinary case.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    public static IReadOnlyList<string> DictionaryScripts(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        List<string> scripts = [];
        int index = 0;
        while (index < text.Length)
        {
            int codePoint = text[index];
            int length = 1;
            if (char.IsHighSurrogate(text[index])
                && index + 1 < text.Length
                && char.IsLowSurrogate(text[index + 1]))
            {
                codePoint = char.ConvertToUtf32(text[index], text[index + 1]);
                length = 2;
            }

            string? script = LineBreakProperty.DictionaryScript(codePoint);
            if (script is not null && !scripts.Contains(script, StringComparer.Ordinal))
            {
                scripts.Add(script);
            }

            index += length;
        }

        return scripts;
    }

    /// <summary>
    /// One character together with the <c>CM</c>/<c>ZWJ</c> chain LB9 folds into it — the unit the
    /// pair rules are actually written about.
    /// </summary>
    /// <param name="Start">Index of the cluster's first code unit.</param>
    /// <param name="Class">
    /// The class the rules see: the base character's, or <c>AL</c> for a combining mark LB9 could
    /// not attach and LB10 therefore resolves.
    /// </param>
    /// <param name="BaseCodePoint">
    /// The base character itself, which four rules need beyond its class — LB15a and LB15b ask
    /// whether a <c>QU</c> is initial or final punctuation, LB28a names U+25CC outright, and LB30/
    /// LB30b ask about East_Asian_Width and Extended_Pictographic.
    /// </param>
    /// <param name="EndsWithZeroWidthJoiner">
    /// Whether the cluster's <em>last</em> code point is U+200D, which is what LB8a prohibits a
    /// break after. It is asked of the last code point rather than of the base because LB8a is
    /// stated before LB9 folds the chain, so a joiner that ended up inside a cluster still holds
    /// the following character to it.
    /// </param>
    private readonly record struct Cluster(
        int Start,
        LineBreakClass Class,
        int BaseCodePoint,
        bool EndsWithZeroWidthJoiner);

    private enum Break
    {
        /// <summary>No break here (a rule written <c>×</c>).</summary>
        Prohibited,

        /// <summary>A break opportunity (a rule written <c>÷</c>, and LB31's default).</summary>
        Allowed,

        /// <summary>A required break (a rule written <c>!</c>) — LB4 and LB5.</summary>
        Mandatory,
    }

    /// <summary>
    /// Applies LB9 and LB10 once, in a single forward pass: <c>X (CM | ZWJ)*</c> becomes one
    /// cluster of class <c>X</c>, and a mark that could not attach becomes <c>AL</c>.
    /// </summary>
    /// <remarks>
    /// Folding here rather than inside the rules is what makes the three lookback rules
    /// (LB21a, LB28a's third form, LB30a's parity) countable: they are written about characters,
    /// and after this pass one cluster is one character in the annex's sense.
    /// </remarks>
    private static IEnumerable<Cluster> Fold(string text, Action? checkpoint)
    {
        Cluster? open = null;
        int read = 0;
        int index = 0;
        while (index < text.Length)
        {
            if (++read == TextShaper.CheckpointInterval)
            {
                read = 0;
                checkpoint?.Invoke();
            }

            int codePoint = text[index];
            int length = 1;
            if (char.IsHighSurrogate(text[index])
                && index + 1 < text.Length
                && char.IsLowSurrogate(text[index + 1]))
            {
                codePoint = char.ConvertToUtf32(text[index], text[index + 1]);
                length = 2;
            }

            LineBreakClass combining = LineBreakProperty.Of(codePoint);
            bool isMark = combining is LineBreakClass.CM or LineBreakClass.ZWJ;
            if (isMark && open is { } carrier && CanCarryMarks(carrier.Class))
            {
                open = carrier with { EndsWithZeroWidthJoiner = combining == LineBreakClass.ZWJ };
            }
            else
            {
                if (open is { } complete)
                {
                    yield return complete;
                }

                open = new Cluster(
                    index,
                    isMark ? LineBreakClass.AL : combining,
                    codePoint,
                    combining == LineBreakClass.ZWJ);
            }

            index += length;
        }

        if (open is { } last)
        {
            yield return last;
        }
    }

    /// <summary>LB9's <c>X</c>: any class but the six a combining mark may not attach to.</summary>
    private static bool CanCarryMarks(LineBreakClass cls) =>
        cls is not (LineBreakClass.BK
            or LineBreakClass.CR
            or LineBreakClass.LF
            or LineBreakClass.NL
            or LineBreakClass.SP
            or LineBreakClass.ZW);

    /// <summary>
    /// One place a line may end at, with the characters the rules look at around it. No more of the text than that is
    /// kept, however long it is.
    /// </summary>
    /// <param name="TwoBefore">The cluster before <paramref name="Before"/>, or <c>null</c> at the start of the text.</param>
    /// <param name="Before">The cluster the line would end with.</param>
    /// <param name="After">The cluster the next line would begin with.</param>
    /// <param name="Next">The cluster behind <paramref name="After"/>, or <c>null</c> at the end of the text.</param>
    /// <param name="LastNonSpace">
    /// The last cluster up to <paramref name="Before"/> that is no <c>SP</c>, or <c>null</c>. Five rules are written
    /// <c>… SP* ×</c> (LB8, LB14, LB15a, LB16, LB17) and each needs the character on the far side of a run of spaces.
    /// Carried along rather than scanned back per position, so a cell padded with a long run of spaces stays linear.
    /// </param>
    /// <param name="BeforeLastNonSpace">The class of the cluster before that one, or <c>null</c> at the start of the text.</param>
    private readonly record struct Place(
        Cluster? TwoBefore,
        Cluster Before,
        Cluster After,
        Cluster? Next,
        Cluster? LastNonSpace,
        LineBreakClass? BeforeLastNonSpace);

    /// <summary>
    /// The running lookback three rules need: LB30a's regional-indicator parity and LB25's
    /// number pattern, both of which are about how the text arrived at this position rather than
    /// about the pair standing at it.
    /// </summary>
    /// <param name="RegionalIndicators">
    /// How many <c>RI</c> clusters run up to and including the previous one — LB30a breaks only
    /// between pairs, so the parity of this is the whole rule.
    /// </param>
    /// <param name="InNumber">
    /// Whether the previous cluster is inside Example 7's <c>NU (NU | SY | IS)*</c>.
    /// </param>
    /// <param name="AfterNumberClose">
    /// Whether the previous cluster is the <c>(CL | CP)</c> that closed such a run — the optional
    /// group in Example 7's last rule.
    /// </param>
    private readonly record struct State(int RegionalIndicators, bool InNumber, bool AfterNumberClose)
    {
        internal static State Start(Cluster first) => default(State).Advance(first);

        internal State Advance(Cluster cluster)
        {
            int regional = cluster.Class == LineBreakClass.RI ? RegionalIndicators + 1 : 0;

            return cluster.Class switch
            {
                LineBreakClass.NU => new State(regional, InNumber: true, AfterNumberClose: false),
                LineBreakClass.SY or LineBreakClass.IS when InNumber =>
                    new State(regional, InNumber: true, AfterNumberClose: false),
                LineBreakClass.CL or LineBreakClass.CP when InNumber =>
                    new State(regional, InNumber: false, AfterNumberClose: true),
                _ => new State(regional, InNumber: false, AfterNumberClose: false),
            };
        }
    }

    private static bool IsHardBreak(LineBreakClass cls) =>
        cls is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL;

    /// <summary>LB28a's <c>(AK | ◌ | AS)</c>.</summary>
    private static bool IsAksara(Cluster cluster) =>
        cluster.Class is LineBreakClass.AK or LineBreakClass.AS
        || cluster.BaseCodePoint == LineBreakProperty.DottedCircle;

    /// <summary>LB28a's <c>(AK | ◌)</c>, which is the narrower of that rule's two operands.</summary>
    private static bool IsAksaraLetter(Cluster cluster) =>
        cluster.Class == LineBreakClass.AK
        || cluster.BaseCodePoint == LineBreakProperty.DottedCircle;

    /// <summary>
    /// Whether a line may break at <paramref name="place"/>, by the first of UAX&#160;#14's
    /// rules that matches there.
    /// </summary>
    /// <remarks>
    /// The rules are in the annex's order and each is labelled with its number, because the order
    /// is the algorithm: several pairs are named by two rules that disagree, and the earlier one
    /// wins. LB1 was applied when <see cref="LineBreakProperty"/>'s table was derived, LB2 is the
    /// loop starting behind the first cluster, LB3 is the final unit <see cref="Units"/> always closes, and LB9/LB10
    /// are <see cref="Fold"/>. Everything else is here, in one place, so a rule cannot be half
    /// implemented in two.
    /// </remarks>
    private static Break Decide(in Place place, State state)
    {
        Cluster before = place.Before;
        Cluster after = place.After;
        LineBreakClass acrossSpaces = place.LastNonSpace?.Class ?? LineBreakClass.AL;

        // LB4 — BK !
        if (before.Class == LineBreakClass.BK)
        {
            return Break.Mandatory;
        }

        // LB5 — CR × LF, then CR ! / LF ! / NL !
        if (before.Class == LineBreakClass.CR && after.Class == LineBreakClass.LF)
        {
            return Break.Prohibited;
        }

        if (IsHardBreak(before.Class))
        {
            return Break.Mandatory;
        }

        // LB6 — × ( BK | CR | LF | NL )
        if (IsHardBreak(after.Class))
        {
            return Break.Prohibited;
        }

        // LB7 — × SP, × ZW
        if (after.Class is LineBreakClass.SP or LineBreakClass.ZW)
        {
            return Break.Prohibited;
        }

        // LB8 — ZW SP* ÷
        if (acrossSpaces == LineBreakClass.ZW)
        {
            return Break.Allowed;
        }

        // LB8a — ZWJ ×
        if (before.EndsWithZeroWidthJoiner)
        {
            return Break.Prohibited;
        }

        // LB11 — × WJ, WJ ×
        if (after.Class == LineBreakClass.WJ || before.Class == LineBreakClass.WJ)
        {
            return Break.Prohibited;
        }

        // LB12 — GL ×
        if (before.Class == LineBreakClass.GL)
        {
            return Break.Prohibited;
        }

        // LB12a — [^SP BA HY] × GL
        if (after.Class == LineBreakClass.GL
            && before.Class is not (LineBreakClass.SP or LineBreakClass.BA or LineBreakClass.HY))
        {
            return Break.Prohibited;
        }

        // LB13, in Example 7's tailored form — × EX, and [^NU] × ( CL | CP | IS | SY ).
        if (after.Class == LineBreakClass.EX)
        {
            return Break.Prohibited;
        }

        if (after.Class is LineBreakClass.CL
                or LineBreakClass.CP
                or LineBreakClass.IS
                or LineBreakClass.SY
            && before.Class != LineBreakClass.NU)
        {
            return Break.Prohibited;
        }

        // LB14 — OP SP* ×
        if (acrossSpaces == LineBreakClass.OP)
        {
            return Break.Prohibited;
        }

        // LB15a — (sot | BK | CR | LF | NL | OP | QU | GL | SP | ZW) [\p{Pi}&QU] SP* ×
        if (acrossSpaces == LineBreakClass.QU
            && place.LastNonSpace is { } quotation
            && LineBreakProperty.IsInitialQuotation(quotation.BaseCodePoint)
            && (place.BeforeLastNonSpace is not { } opening || OpensQuotation(opening)))
        {
            return Break.Prohibited;
        }

        // LB15b — × [\p{Pf}&QU] ( SP | GL | WJ | CL | QU | CP | EX | IS | SY | BK | CR | LF | NL | ZW | eot )
        if (after.Class == LineBreakClass.QU
            && LineBreakProperty.IsFinalQuotation(after.BaseCodePoint)
            && (place.Next is not { } closing || ClosesQuotation(closing.Class)))
        {
            return Break.Prohibited;
        }

        // LB16 — ( CL | CP ) SP* × NS
        if (acrossSpaces is LineBreakClass.CL or LineBreakClass.CP && after.Class == LineBreakClass.NS)
        {
            return Break.Prohibited;
        }

        // LB17 — B2 SP* × B2
        if (acrossSpaces == LineBreakClass.B2 && after.Class == LineBreakClass.B2)
        {
            return Break.Prohibited;
        }

        // LB18 — SP ÷
        if (before.Class == LineBreakClass.SP)
        {
            return Break.Allowed;
        }

        // LB19 — × QU, QU ×
        if (after.Class == LineBreakClass.QU || before.Class == LineBreakClass.QU)
        {
            return Break.Prohibited;
        }

        // LB20 — ÷ CB, CB ÷
        if (after.Class == LineBreakClass.CB || before.Class == LineBreakClass.CB)
        {
            return Break.Allowed;
        }

        // LB21 — × BA, × HY, × NS, BB ×
        if (after.Class is LineBreakClass.BA or LineBreakClass.HY or LineBreakClass.NS
            || before.Class == LineBreakClass.BB)
        {
            return Break.Prohibited;
        }

        // LB21a — HL (HY | BA) ×
        if (before.Class is LineBreakClass.HY or LineBreakClass.BA
            && place.TwoBefore?.Class == LineBreakClass.HL)
        {
            return Break.Prohibited;
        }

        // LB21b — SY × HL
        if (before.Class == LineBreakClass.SY && after.Class == LineBreakClass.HL)
        {
            return Break.Prohibited;
        }

        // LB22 — × IN
        if (after.Class == LineBreakClass.IN)
        {
            return Break.Prohibited;
        }

        // LB23 — (AL | HL) × NU, NU × (AL | HL)
        if (IsAlphabetic(before.Class) && after.Class == LineBreakClass.NU)
        {
            return Break.Prohibited;
        }

        if (before.Class == LineBreakClass.NU && IsAlphabetic(after.Class))
        {
            return Break.Prohibited;
        }

        // LB23a — PR × (ID | EB | EM), (ID | EB | EM) × PO
        if (before.Class == LineBreakClass.PR && IsIdeographic(after.Class))
        {
            return Break.Prohibited;
        }

        if (IsIdeographic(before.Class) && after.Class == LineBreakClass.PO)
        {
            return Break.Prohibited;
        }

        // LB24 — (PR | PO) × (AL | HL), (AL | HL) × (PR | PO)
        if (IsAffix(before.Class) && IsAlphabetic(after.Class))
        {
            return Break.Prohibited;
        }

        if (IsAlphabetic(before.Class) && IsAffix(after.Class))
        {
            return Break.Prohibited;
        }

        // LB25, in Example 7's tailored form — the number pattern itself rather than the annex's
        // pair-list approximation of it. See the type's remarks for why this tailoring is taken.
        //   (PR | PO) × ( OP | HY )? NU
        if (IsAffix(before.Class)
            && (after.Class == LineBreakClass.NU
                || (after.Class is LineBreakClass.OP or LineBreakClass.HY
                    && place.Next?.Class == LineBreakClass.NU)))
        {
            return Break.Prohibited;
        }

        //   ( OP | HY ) × NU
        if (before.Class is LineBreakClass.OP or LineBreakClass.HY && after.Class == LineBreakClass.NU)
        {
            return Break.Prohibited;
        }

        //   NU (NU | SY | IS)* × (NU | SY | IS | CL | CP), which subsumes NU × (NU | SY | IS)
        if (state.InNumber
            && after.Class is LineBreakClass.NU
                or LineBreakClass.SY
                or LineBreakClass.IS
                or LineBreakClass.CL
                or LineBreakClass.CP)
        {
            return Break.Prohibited;
        }

        //   NU (NU | SY | IS)* (CL | CP)? × (PR | PO)
        if ((state.InNumber || state.AfterNumberClose) && IsAffix(after.Class))
        {
            return Break.Prohibited;
        }

        // LB26 — JL × (JL | JV | H2 | H3), (JV | H2) × (JV | JT), (JT | H3) × JT
        if (before.Class == LineBreakClass.JL
            && after.Class is LineBreakClass.JL
                or LineBreakClass.JV
                or LineBreakClass.H2
                or LineBreakClass.H3)
        {
            return Break.Prohibited;
        }

        if (before.Class is LineBreakClass.JV or LineBreakClass.H2
            && after.Class is LineBreakClass.JV or LineBreakClass.JT)
        {
            return Break.Prohibited;
        }

        if (before.Class is LineBreakClass.JT or LineBreakClass.H3 && after.Class == LineBreakClass.JT)
        {
            return Break.Prohibited;
        }

        // LB27 — (JL | JV | JT | H2 | H3) × PO, PR × (JL | JV | JT | H2 | H3)
        if (IsKoreanSyllable(before.Class) && after.Class == LineBreakClass.PO)
        {
            return Break.Prohibited;
        }

        if (before.Class == LineBreakClass.PR && IsKoreanSyllable(after.Class))
        {
            return Break.Prohibited;
        }

        // LB28 — (AL | HL) × (AL | HL)
        if (IsAlphabetic(before.Class) && IsAlphabetic(after.Class))
        {
            return Break.Prohibited;
        }

        // LB28a — AP × (AK | ◌ | AS)
        if (before.Class == LineBreakClass.AP && IsAksara(after))
        {
            return Break.Prohibited;
        }

        //         (AK | ◌ | AS) × (VF | VI)
        if (IsAksara(before) && after.Class is LineBreakClass.VF or LineBreakClass.VI)
        {
            return Break.Prohibited;
        }

        //         (AK | ◌ | AS) VI × (AK | ◌)
        if (before.Class == LineBreakClass.VI
            && place.TwoBefore is { } aksara
            && IsAksara(aksara)
            && IsAksaraLetter(after))
        {
            return Break.Prohibited;
        }

        //         (AK | ◌ | AS) × (AK | ◌ | AS) VF
        if (IsAksara(before)
            && IsAksara(after)
            && place.Next?.Class == LineBreakClass.VF)
        {
            return Break.Prohibited;
        }

        // LB29 — IS × (AL | HL)
        if (before.Class == LineBreakClass.IS && IsAlphabetic(after.Class))
        {
            return Break.Prohibited;
        }

        // LB30 — (AL | HL | NU) × [OP - East Asian], [CP - East Asian] × (AL | HL | NU)
        if ((IsAlphabetic(before.Class) || before.Class == LineBreakClass.NU)
            && after.Class == LineBreakClass.OP
            && !LineBreakProperty.IsEastAsianOpenOrClose(after.BaseCodePoint))
        {
            return Break.Prohibited;
        }

        if (before.Class == LineBreakClass.CP
            && !LineBreakProperty.IsEastAsianOpenOrClose(before.BaseCodePoint)
            && (IsAlphabetic(after.Class) || after.Class == LineBreakClass.NU))
        {
            return Break.Prohibited;
        }

        // LB30a — break between two regional indicators only when an even number precedes.
        if (after.Class == LineBreakClass.RI && state.RegionalIndicators % 2 == 1)
        {
            return Break.Prohibited;
        }

        // LB30b — EB × EM, [\p{Extended_Pictographic}&\p{Cn}] × EM
        if (after.Class == LineBreakClass.EM
            && (before.Class == LineBreakClass.EB
                || LineBreakProperty.IsUnassignedPictographic(before.BaseCodePoint)))
        {
            return Break.Prohibited;
        }

        // LB31 — ALL ÷
        return Break.Allowed;
    }

    private static bool IsAlphabetic(LineBreakClass cls) =>
        cls is LineBreakClass.AL or LineBreakClass.HL;

    private static bool IsAffix(LineBreakClass cls) =>
        cls is LineBreakClass.PR or LineBreakClass.PO;

    private static bool IsIdeographic(LineBreakClass cls) =>
        cls is LineBreakClass.ID or LineBreakClass.EB or LineBreakClass.EM;

    private static bool IsKoreanSyllable(LineBreakClass cls) =>
        cls is LineBreakClass.JL
            or LineBreakClass.JV
            or LineBreakClass.JT
            or LineBreakClass.H2
            or LineBreakClass.H3;

    /// <summary>The classes LB15a admits before an initial quotation mark.</summary>
    private static bool OpensQuotation(LineBreakClass cls) =>
        cls is LineBreakClass.BK
            or LineBreakClass.CR
            or LineBreakClass.LF
            or LineBreakClass.NL
            or LineBreakClass.OP
            or LineBreakClass.QU
            or LineBreakClass.GL
            or LineBreakClass.SP
            or LineBreakClass.ZW;

    /// <summary>The classes LB15b admits after a final quotation mark.</summary>
    private static bool ClosesQuotation(LineBreakClass cls) =>
        cls is LineBreakClass.SP
            or LineBreakClass.GL
            or LineBreakClass.WJ
            or LineBreakClass.CL
            or LineBreakClass.QU
            or LineBreakClass.CP
            or LineBreakClass.EX
            or LineBreakClass.IS
            or LineBreakClass.SY
            or LineBreakClass.BK
            or LineBreakClass.CR
            or LineBreakClass.LF
            or LineBreakClass.NL
            or LineBreakClass.ZW;
}
