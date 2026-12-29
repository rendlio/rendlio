using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>FS-13 §3.1's <c>TextDiffKind</c>, verbatim.</summary>
internal enum TextDiffKind
{
    /// <summary>A numeric token that is wrong, missing or spurious (RUBRIC §3.1 C2).</summary>
    NumericMismatch,

    /// <summary>A non-numeric token the oracle has and the candidate has not (C3).</summary>
    MissingToken,

    /// <summary>A non-numeric token the candidate has and the oracle has not (C3).</summary>
    ExtraToken,

    /// <summary>A candidate token that is mostly U+FFFD or private-use (C4).</summary>
    GarbledRun,

    /// <summary>A token the candidate put on a different page than the oracle (C5).</summary>
    PageBreakMoved,
}

/// <summary>
/// One token-level difference between the two text layers — FS-13 §3.1's <c>TextDiff</c>.
/// </summary>
/// <param name="Page">The 1-based page the difference is attributed to.</param>
/// <param name="Kind">Which of §3.1's five kinds it is.</param>
/// <param name="OracleText">The oracle's token, or null where the oracle has none.</param>
/// <param name="CandidateText">The candidate's token, or null where the candidate has none.</param>
/// <param name="OracleBox">
/// Where the oracle's token sits, or null where there is no oracle token to locate. A spurious
/// candidate token has no oracle box by construction: nothing in the oracle is there.
/// </param>
internal sealed record TextDiff(
    int Page,
    TextDiffKind Kind,
    string? OracleText,
    string? CandidateText,
    RectPt? OracleBox);

/// <summary>
/// One entry of FS-09 §2's <c>fonts.substitutions</c>, as step 5e reads it.
/// </summary>
/// <param name="Requested">The family the workbook asked for.</param>
/// <param name="Used">The family the engine drew with.</param>
/// <param name="Reason">The engine's own reason code.</param>
internal sealed record FontSubstitution(string Requested, string Used, string Reason);

/// <summary>
/// What FS-13 §3 step 5 measured — the run state's step-5 half, which step 6 emits from.
/// </summary>
/// <param name="Oracle">The oracle's normalised extraction (step 5a).</param>
/// <param name="Candidate">The candidate's.</param>
/// <param name="Alignments">One entry per compared page (step 5b).</param>
/// <param name="TextDiffs">FS-13 §3.1's <c>TextDiffs</c>, page-major.</param>
/// <param name="Edges">Every shared edge grid line measured, page-major (step 5e).</param>
/// <param name="Findings">The RUBRIC findings steps 5c, 5d and 5e produced.</param>
/// <param name="Diagnostics">Every HRN entry, at the moment of decision.</param>
/// <param name="OracleExtractionPath">Where the oracle extraction was stored, or null.</param>
/// <param name="CandidateExtractionPath">Where the candidate extraction was stored, or null.</param>
internal sealed record TextLayerDiffResult(
    DocumentText Oracle,
    DocumentText Candidate,
    IReadOnlyList<PageAlignment> Alignments,
    IReadOnlyList<TextDiff> TextDiffs,
    IReadOnlyList<SharedEdge> Edges,
    IReadOnlyList<PipelineFinding> Findings,
    IReadOnlyList<HarnessDiagnostic> Diagnostics,
    string? OracleExtractionPath,
    string? CandidateExtractionPath);

/// <summary>
/// FS-13 §3 step 5 — the text-layer diff: extract and normalise (5a), align (5b), classify (5c),
/// reconcile across page breaks (5d), and measure drift from the matched pairs (5e).
/// </summary>
/// <remarks>
/// <para><strong>Order of operations, and why 5d runs before 5c.</strong> The FS writes the
/// classification first and then says "reclassify those pairs"; this runs the reconciliation first
/// and classifies what is left. The outcome is the same set of findings and the code is one pass
/// rather than a pass and an undo — but it matters that it is the same set: a token moved across a
/// page break must not leave a <c>C-TEXT-MISSING</c> behind it, and
/// <c>spec/fixtures/HARNESS/harness-pagebreak-shift</c> forbids exactly that.</para>
/// <para><strong>One observation, one finding.</strong> RUBRIC §11 rule 1. A gap between two
/// matched pairs is read as substitutions first and leftovers second, so an amount typed wrong is
/// one <c>C-TEXT-NUM</c> rather than a missing token beside a spurious one; a candidate token that
/// is mostly replacement characters is one <c>C-GARBLED</c> rather than the generic pair FS-13
/// §Fixtures row 5 forbids; and a page whose worst edge drift is past 4.0 pt is one
/// <c>M-EDGE-DRIFT</c> rather than a MAJOR and a MINOR.</para>
/// <para><strong>A numeric token routes to <c>C-TEXT-NUM</c> on any non-match.</strong> FS-13 §3
/// step 5c says "any numeric-token mismatch", and RUBRIC §3.1 C2 says "wrong or missing" — so a
/// numeric token that is spurious rather than missing is still C2's, not C3's. The alternative
/// reading would put a hallucinated number under the same code as a hallucinated word, which is
/// the distinction the two codes exist to keep.</para>
/// <para><strong>What is page-level rather than region-level, and why.</strong> Two of the rules
/// this step owns are written against a region: 5c's "empty extraction where the oracle has text in
/// the same region", and 5e's "wrapped line count per region differs". Regions are step 4's — its
/// text masks, chart frames and CF ranges — and step 4 has landed, but it is not upstream of this:
/// <see cref="RegionAnalysis.Run"/> takes a finished <see cref="DiffPipelineState"/> and its text
/// masks are built from the oracle extraction step 5 is the reader of, so it necessarily runs after
/// the classification that would consume it. Both rules are therefore evaluated over the page, which
/// is the coarsest honest reading and never invents a boundary: a candidate page that extracts
/// nothing at all is the empty-extraction case under any region decomposition, and a page whose
/// matched tokens occupy a different number of lines has some region that wrapped differently.
/// Narrowing them means interleaving the two steps — an FS-13 §3 edit, tracked as RE-1057.</para>
/// <para><strong>M5 is more specific than M2, and takes the observation.</strong> A changed line
/// count is <c>M-ROW-FLOW</c> (RUBRIC M2) and, where the compat report records a font substitution,
/// also <c>M-FONT-LINES</c> (M5). Both are MAJOR, so RUBRIC §11 rule 1 does not order them by
/// severity; M5 names a cause and M2 does not, so a substituted font takes the finding and the
/// generic code is not also emitted for the same page.</para>
/// <para><strong>M2's own first clause is unobservable under an LCS, and that is not a gap.</strong>
/// Matched tokens cannot change relative vertical order within a page — <see cref="Flow"/> carries
/// the argument — and a candidate that swapped two rows comes out of step 5c as a CRITICAL pair
/// instead, which is what RUBRIC §11 rule 1 asks for.</para>
/// </remarks>
internal static class TextLayerDiff
{
    /// <summary>
    /// Runs step 5 over two documents.
    /// </summary>
    /// <param name="corpusId">The file's FS-13 §1.3 id, or a fixture id, for the diagnostics.</param>
    /// <param name="oraclePdf">The oracle PDF's bytes.</param>
    /// <param name="candidatePdf">The candidate PDF's bytes.</param>
    /// <param name="mediaBoxDeltas">Step 2's per-page media-box deltas, which 5e's page edges take.</param>
    /// <param name="substitutions">
    /// FS-09 §2's <c>fonts.substitutions</c> from step 1's compat report. Empty where step 1 was
    /// skipped or wrote no report, which is every prepared pair.
    /// </param>
    /// <param name="store">Where to persist the extraction (RUBRIC §1.3), or null not to.</param>
    /// <param name="ct">Cancellation, observed per page in every phase that loops over pages.</param>
    /// <returns>The step's measurements.</returns>
    /// <exception cref="ArgumentNullException">Any argument other than <paramref name="store"/> is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static TextLayerDiffResult Run(
        string corpusId,
        byte[] oraclePdf,
        byte[] candidatePdf,
        IReadOnlyList<MediaBoxDelta> mediaBoxDeltas,
        IReadOnlyList<FontSubstitution> substitutions,
        TextExtractionStore? store = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(corpusId);
        ArgumentNullException.ThrowIfNull(oraclePdf);
        ArgumentNullException.ThrowIfNull(candidatePdf);
        ArgumentNullException.ThrowIfNull(mediaBoxDeltas);
        ArgumentNullException.ThrowIfNull(substitutions);
        ct.ThrowIfCancellationRequested();

        // ---- 5a: extraction and normalisation ---------------------------------------------------
        DocumentText oracle = TextLayer.Extract(oraclePdf, ct);
        DocumentText candidate = TextLayer.Extract(candidatePdf, ct);

        List<HarnessDiagnostic> diagnostics = [];
        Refused(diagnostics, corpusId, "oracle", oracle);
        Refused(diagnostics, corpusId, "candidate", candidate);
        Note(diagnostics, corpusId, "oracle", oracle);
        Note(diagnostics, corpusId, "candidate", candidate);

        // Step 3 has already made the two counts equal; the minimum is what makes that a fact this
        // loop does not depend on rather than an assumption it would index past. A document the
        // reader refused has no pages at all (FS-13 OPEN-22), and the file is then not measured on
        // either side: comparing a real text layer against an empty one would report every token of
        // the other as missing, which is the reader's limit written down as a CRITICAL about the
        // engine.
        int pages = oracle.Readable && candidate.Readable
            ? Math.Min(oracle.PageCount, candidate.PageCount)
            : 0;

        // ---- 5b: per-page longest common subsequence ---------------------------------------------
        var alignments = new List<PageAlignment>(pages);
        var gaps = new List<List<Gap>>(pages);

        for (int index = 0; index < pages; index++)
        {
            ct.ThrowIfCancellationRequested();

            PageText left = oracle.Pages[index];
            PageText right = candidate.Pages[index];

            PageAlignment listed = TokenAlignment.Align(left.Page, left.Texts, right.Texts, ct);
            PageAlignment alignment = WordMatching.Complete(left, right, listed);
            alignments.Add(alignment);

            if (!alignment.Measured)
            {
                diagnostics.Add(Hrn.AlignmentBound(
                    corpusId,
                    left.Page,
                    left.Tokens.Count,
                    right.Tokens.Count));
                gaps.Add([]);
                continue;
            }

            gaps.Add(Gaps(listed, alignment, left.Tokens.Count, right.Tokens.Count));
        }

        // ---- 5d: cross-page reconciliation --------------------------------------------------------
        // Ahead of 5c, so a moved token is never also a missing one. The pairs it takes out of the
        // gaps are the only ones it takes: everything else falls through to the classification.
        List<Moved> moved = Reconcile(oracle, candidate, gaps, ct);

        // ---- 5c and 5e, page by page ---------------------------------------------------------------
        List<TextDiff> diffs = [];
        List<SharedEdge> edges = [];
        List<PipelineFinding> findings = [];
        bool anyLineCountChanged = false;
        int measuredPages = 0;

        for (int index = 0; index < pages; index++)
        {
            ct.ThrowIfCancellationRequested();

            PageText left = oracle.Pages[index];
            PageText right = candidate.Pages[index];
            PageAlignment alignment = alignments[index];

            if (!alignment.Measured)
            {
                continue;
            }

            measuredPages++;

            foreach (Moved pair in moved
                .Where(entry => entry.OraclePage == left.Page)
                .OrderBy(static entry => entry.OracleIndex))
            {
                NormalisedToken source = left.Tokens[pair.OracleIndex];
                NormalisedToken destination = candidate.Pages[pair.CandidatePage - 1].Tokens[pair.CandidateIndex];

                diffs.Add(new TextDiff(
                    left.Page,
                    TextDiffKind.PageBreakMoved,
                    source.Text,
                    destination.Text,
                    source.Box));
                findings.Add(new PipelineFinding(
                    FindingCodes.PageBreak,
                    left.Page,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"'{source.Text}' is on page {pair.OraclePage} in the oracle and page "
                            + $"{pair.CandidatePage} in the candidate")));
            }

            Classify(left, right, gaps[index], diffs, findings);

            IReadOnlyList<SharedEdge> pageEdges = EdgeDrift.Edges(
                left.Page,
                left.Tokens,
                right.Tokens,
                alignment.Matches,
                mediaBoxDeltas.FirstOrDefault(delta => delta.Page == left.Page));

            edges.AddRange(pageEdges);

            if (EdgeDrift.Classify(pageEdges) is { } drift)
            {
                findings.Add(new PipelineFinding(
                    drift.Code,
                    left.Page,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"max edge drift {drift.Edge.DriftPt:0.###} pt on the {drift.Edge.Name}, "
                            + $"median over {drift.Edge.MatchedPairs} matched pair(s) of a "
                            + $"{drift.Edge.Words}-word cluster")));
            }

            anyLineCountChanged |= Flow(left, right, alignment, substitutions, findings);
        }

        // RUBRIC §3.3 N4: "font substitution with identical line counts". One finding for the file,
        // because a substitution is a property of the render and not of a page.
        if (substitutions.Count > 0 && !anyLineCountChanged && measuredPages > 0)
        {
            findings.Add(new PipelineFinding(
                FindingCodes.Kerning,
                null,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{substitutions.Count} font substitution(s) recorded and no page's line count "
                        + $"changed: {Describe(substitutions)}")));
        }

        return new TextLayerDiffResult(
            oracle,
            candidate,
            alignments,
            diffs,
            edges,
            findings,
            diagnostics,
            store?.Write(corpusId, oracleSide: true, oracle),
            store?.Write(corpusId, oracleSide: false, candidate));
    }

    /// <summary>An <c>HRN015</c> for a document whose text layer the reader refused.</summary>
    /// <param name="diagnostics">The run's diagnostics.</param>
    /// <param name="corpusId">The file.</param>
    /// <param name="side">Which document: <c>oracle</c> or <c>candidate</c>.</param>
    /// <param name="text">That document's extraction.</param>
    private static void Refused(List<HarnessDiagnostic> diagnostics, string corpusId, string side, DocumentText text)
    {
        if (text.Unreadable is { } reason)
        {
            diagnostics.Add(Hrn.TextExtraction(corpusId, side + ": " + reason));
        }
    }

    /// <summary>An <c>HRN014</c> per page whose extraction order FS-13 OPEN-3 has not decided.</summary>
    /// <param name="diagnostics">The run's diagnostics.</param>
    /// <param name="corpusId">The file.</param>
    /// <param name="side">Which document: <c>oracle</c> or <c>candidate</c>.</param>
    /// <param name="text">That document's extraction.</param>
    private static void Note(List<HarnessDiagnostic> diagnostics, string corpusId, string side, DocumentText text)
    {
        foreach (TextOrderAnomaly anomaly in text.Anomalies)
        {
            // The Open row's id is in the message rather than only in this file: the operator who
            // reads the warning is the one who needs to know that the rule behind it is undecided,
            // and FS-13 OPEN-3 is where that is written down.
            diagnostics.Add(Hrn.TextOrder(
                corpusId,
                anomaly.Page,
                side + ": " + anomaly.Reason + " (ordering rule undecided, FS-13 OPEN-3)"));
        }
    }

    /// <summary>FS-13 §3 step 5c, over what the reconciliation left in one page's gaps.</summary>
    /// <param name="oracle">The oracle page.</param>
    /// <param name="candidate">The candidate page.</param>
    /// <param name="gaps">The page's gaps, already stripped of the reconciled pairs.</param>
    /// <param name="diffs">The run's text diffs, appended to.</param>
    /// <param name="findings">The run's findings, appended to.</param>
    /// <remarks>
    /// The empty-extraction arm comes first and takes the whole page: FS-13 §3 step 5c makes "an
    /// empty extraction where the oracle has text" a <c>C-GARBLED</c>, and reporting the page's
    /// tokens one by one as missing instead would bury the one thing a maintainer can act on — that
    /// the candidate's text layer is not there — under a hundred CRITICALs that all say the same
    /// thing.
    /// </remarks>
    private static void Classify(
        PageText oracle,
        PageText candidate,
        List<Gap> gaps,
        List<TextDiff> diffs,
        List<PipelineFinding> findings)
    {
        if (candidate.Tokens.Count == 0 && oracle.Tokens.Count > 0)
        {
            findings.Add(new PipelineFinding(
                FindingCodes.Garbled,
                oracle.Page,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"the candidate page extracts no text at all where the oracle has "
                        + $"{oracle.Tokens.Count} token(s)")));
            return;
        }

        foreach (Gap gap in gaps)
        {
            int substituted = Math.Min(gap.Oracle.Count, gap.Candidate.Count);

            for (int at = 0; at < substituted; at++)
            {
                Changed(oracle.Tokens[gap.Oracle[at]], candidate.Tokens[gap.Candidate[at]], diffs, findings);
            }

            for (int at = substituted; at < gap.Oracle.Count; at++)
            {
                Removed(oracle.Tokens[gap.Oracle[at]], diffs, findings);
            }

            for (int at = substituted; at < gap.Candidate.Count; at++)
            {
                Added(oracle.Page, candidate.Tokens[gap.Candidate[at]], diffs, findings);
            }
        }
    }

    /// <summary>A token the candidate drew differently.</summary>
    /// <param name="oracle">The oracle's token.</param>
    /// <param name="candidate">The candidate's.</param>
    /// <param name="diffs">The run's text diffs.</param>
    /// <param name="findings">The run's findings.</param>
    private static void Changed(
        NormalisedToken oracle,
        NormalisedToken candidate,
        List<TextDiff> diffs,
        List<PipelineFinding> findings)
    {
        (TextDiffKind kind, string code) = TextNormalisation.IsGarbled(candidate.Text)
            ? (TextDiffKind.GarbledRun, FindingCodes.Garbled)
            : oracle.IsNumeric || candidate.IsNumeric
                ? (TextDiffKind.NumericMismatch, FindingCodes.TextNum)

                // A changed non-numeric token is one observation, so it is one finding and not a
                // C-TEXT-MISSING beside a C-TEXT-EXTRA (RUBRIC §11 rule 1). The oracle's word is the
                // one that is not there, so C3's missing arm is the honest half of the pair, and the
                // detail carries what the candidate put in its place.
                : (TextDiffKind.MissingToken, FindingCodes.TextMissing);

        diffs.Add(new TextDiff(oracle.Page, kind, oracle.Text, candidate.Text, oracle.Box));
        findings.Add(new PipelineFinding(
            code,
            oracle.Page,
            string.Create(
                CultureInfo.InvariantCulture,
                $"oracle '{oracle.Text}' reads '{candidate.Text}' in the candidate, at "
                    + $"({oracle.LeftPt:0.###}, {oracle.BaselineTopPt:0.###}) pt")));
    }

    /// <summary>A token the oracle has and the candidate has not.</summary>
    /// <param name="oracle">The oracle's token.</param>
    /// <param name="diffs">The run's text diffs.</param>
    /// <param name="findings">The run's findings.</param>
    private static void Removed(NormalisedToken oracle, List<TextDiff> diffs, List<PipelineFinding> findings)
    {
        bool numeric = oracle.IsNumeric;

        diffs.Add(new TextDiff(
            oracle.Page,
            numeric ? TextDiffKind.NumericMismatch : TextDiffKind.MissingToken,
            oracle.Text,
            null,
            oracle.Box));
        findings.Add(new PipelineFinding(
            numeric ? FindingCodes.TextNum : FindingCodes.TextMissing,
            oracle.Page,
            string.Create(
                CultureInfo.InvariantCulture,
                $"oracle '{oracle.Text}' is not in the candidate, at ({oracle.LeftPt:0.###}, {oracle.BaselineTopPt:0.###}) pt")));
    }

    /// <summary>A token the candidate has and the oracle has not.</summary>
    /// <param name="page">The page, taken from the oracle side so both sides report one number.</param>
    /// <param name="candidate">The candidate's token.</param>
    /// <param name="diffs">The run's text diffs.</param>
    /// <param name="findings">The run's findings.</param>
    private static void Added(
        int page,
        NormalisedToken candidate,
        List<TextDiff> diffs,
        List<PipelineFinding> findings)
    {
        (TextDiffKind kind, string code) = TextNormalisation.IsGarbled(candidate.Text)
            ? (TextDiffKind.GarbledRun, FindingCodes.Garbled)
            : candidate.IsNumeric
                ? (TextDiffKind.NumericMismatch, FindingCodes.TextNum)
                : (TextDiffKind.ExtraToken, FindingCodes.TextExtra);

        diffs.Add(new TextDiff(page, kind, null, candidate.Text, null));
        findings.Add(new PipelineFinding(
            code,
            page,
            string.Create(
                CultureInfo.InvariantCulture,
                $"candidate '{candidate.Text}' at ({candidate.LeftPt:0.###}, "
                    + $"{candidate.BaselineTopPt:0.###}) pt is not in the oracle")));
    }

    /// <summary>
    /// FS-13 §3 step 5e's flow rules over one page: <c>M-ROW-FLOW</c>, <c>M-FONT-LINES</c>.
    /// </summary>
    /// <param name="oracle">The oracle page.</param>
    /// <param name="candidate">The candidate page.</param>
    /// <param name="alignment">The page's alignment.</param>
    /// <param name="substitutions">The compat report's font substitutions.</param>
    /// <param name="findings">The run's findings.</param>
    /// <returns>Whether the page's matched tokens occupy a different number of lines.</returns>
    /// <remarks>
    /// <para><strong>RUBRIC M2's first clause is not measured here, and cannot be.</strong> "Matched
    /// tokens change relative vertical order within a page" is unobservable through step 5b's
    /// alignment: step 5a orders a page's tokens line-major, and a longest common subsequence is
    /// increasing in both index sequences, so the matched pairs' oracle lines and candidate lines
    /// are both non-decreasing by construction. A check for an inversion could never fire.</para>
    /// <para><strong>And the observation is not lost — it is reported higher.</strong> A candidate
    /// that swapped two rows produces, under the same alignment, a deletion and an insertion for
    /// each token that moved: <c>C-TEXT-MISSING</c> and <c>C-TEXT-EXTRA</c>, both CRITICAL, against
    /// M2's MAJOR. RUBRIC §11 rule 1 asks for the highest severity where several rules match one
    /// observation, and that is what comes out. What is left for M2 is its second clause, which is
    /// a difference in how many lines the <em>matched</em> tokens occupy — a real reflow, with the
    /// content intact.</para>
    /// </remarks>
    private static bool Flow(
        PageText oracle,
        PageText candidate,
        PageAlignment alignment,
        IReadOnlyList<FontSubstitution> substitutions,
        List<PipelineFinding> findings)
    {
        if (alignment.Matches.Count == 0)
        {
            return false;
        }

        int oracleLines = alignment.Matches.Select(match => oracle.Tokens[match.Oracle].Line).Distinct().Count();
        int candidateLines = alignment.Matches.Select(match => candidate.Tokens[match.Candidate].Line).Distinct().Count();
        if (oracleLines == candidateLines)
        {
            return false;
        }

        findings.Add(substitutions.Count > 0
            ? new PipelineFinding(
                FindingCodes.FontLines,
                oracle.Page,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"the matched tokens occupy {oracleLines} line(s) in the oracle and "
                        + $"{candidateLines} in the candidate, with {substitutions.Count} font "
                        + $"substitution(s) recorded: {Describe(substitutions)}"))
            : new PipelineFinding(
                FindingCodes.RowFlow,
                oracle.Page,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"the matched tokens occupy {oracleLines} line(s) in the oracle and "
                        + $"{candidateLines} in the candidate")));

        return true;
    }

    /// <summary>The substitutions on one line, for a finding's detail.</summary>
    /// <param name="substitutions">The compat report's entries.</param>
    /// <returns>Each as <c>requested to used</c>, comma-separated.</returns>
    private static string Describe(IReadOnlyList<FontSubstitution> substitutions) =>
        string.Join(", ", substitutions.Select(static entry => entry.Requested + " -> " + entry.Used));

    /// <summary>
    /// FS-13 §3 step 5d, over every adjacent page pair, in both directions.
    /// </summary>
    /// <param name="oracle">The oracle's extraction.</param>
    /// <param name="candidate">The candidate's.</param>
    /// <param name="gaps">Each page's gaps; the reconciled indices are removed from these.</param>
    /// <param name="ct">Cancellation, observed once per page pair.</param>
    /// <returns>The reconciled pairs, page-major.</returns>
    /// <remarks>
    /// <para><strong>Suffix against prefix, not first against first.</strong> Content that falls off
    /// the end of page N arrives at the head of page N+1 in the same order, and it is the
    /// <em>trailing</em> part of page N's tail gap — a token genuinely deleted just before it is
    /// still in that gap and is not part of the move. Pairing the two gaps from their first entries
    /// would find nothing at all in that case; pairing the tail's longest suffix against the head's
    /// prefix finds exactly the run that moved.</para>
    /// <para><strong>Both directions, because the FS says "or vice versa".</strong> A candidate that
    /// fits one more row on page N than the oracle did moves content <em>backwards</em>: extra at
    /// the tail of page N, missing at the head of page N+1. It is the same fault and takes the same
    /// code.</para>
    /// <para><strong>The finding is attributed to the oracle's page.</strong> FS-13 §3.1's
    /// <c>Finding</c> carries one <c>int? Page</c> and step 5d does not say which of the two it is.
    /// The oracle's is the page the content belongs on, which is what a reader of the finding is
    /// looking for; the candidate's page is in the detail, so neither is lost.</para>
    /// </remarks>
    private static List<Moved> Reconcile(
        DocumentText oracle,
        DocumentText candidate,
        List<List<Gap>> gaps,
        CancellationToken ct)
    {
        List<Moved> moved = [];

        for (int index = 0; index + 1 < gaps.Count; index++)
        {
            ct.ThrowIfCancellationRequested();

            Gap? tail = gaps[index].FirstOrDefault(static gap => gap.Tail);
            Gap? head = gaps[index + 1].FirstOrDefault(static gap => gap.Head);
            if (tail is null || head is null)
            {
                continue;
            }

            int forward = Match(
                tail.Oracle,
                oracle.Pages[index].Tokens,
                head.Candidate,
                candidate.Pages[index + 1].Tokens);

            for (int at = 0; at < forward; at++)
            {
                moved.Add(new Moved(
                    oracle.Pages[index].Page,
                    tail.Oracle[tail.Oracle.Count - forward + at],
                    candidate.Pages[index + 1].Page,
                    head.Candidate[at]));
            }

            int backward = Match(
                tail.Candidate,
                candidate.Pages[index].Tokens,
                head.Oracle,
                oracle.Pages[index + 1].Tokens);

            for (int at = 0; at < backward; at++)
            {
                moved.Add(new Moved(
                    oracle.Pages[index + 1].Page,
                    head.Oracle[at],
                    candidate.Pages[index].Page,
                    tail.Candidate[tail.Candidate.Count - backward + at]));
            }

            tail.Oracle.RemoveRange(tail.Oracle.Count - forward, forward);
            head.Candidate.RemoveRange(0, forward);
            tail.Candidate.RemoveRange(tail.Candidate.Count - backward, backward);
            head.Oracle.RemoveRange(0, backward);
        }

        return moved;
    }

    /// <summary>
    /// The longest run that is a suffix of one gap and a prefix of the other, by token text.
    /// </summary>
    /// <param name="tail">Indices at the tail of the earlier page.</param>
    /// <param name="tailTokens">That page's tokens.</param>
    /// <param name="head">Indices at the head of the later page.</param>
    /// <param name="headTokens">That page's tokens.</param>
    /// <returns>How many tokens moved.</returns>
    private static int Match(
        List<int> tail,
        IReadOnlyList<NormalisedToken> tailTokens,
        List<int> head,
        IReadOnlyList<NormalisedToken> headTokens)
    {
        for (int length = Math.Min(tail.Count, head.Count); length > 0; length--)
        {
            bool same = true;
            for (int at = 0; at < length && same; at++)
            {
                same = string.Equals(
                    tailTokens[tail[tail.Count - length + at]].Text,
                    headTokens[head[at]].Text,
                    StringComparison.Ordinal);
            }

            if (same)
            {
                return length;
            }
        }

        return 0;
    }

    /// <summary>The gaps between one page's matched pairs, in order.</summary>
    /// <param name="alignment">The page's alignment.</param>
    /// <param name="completed">The same alignment with the pairs <see cref="WordMatching"/> added.</param>
    /// <param name="oracleTokens">How many tokens the oracle page has.</param>
    /// <param name="candidateTokens">How many the candidate page has.</param>
    /// <returns>One entry per non-empty gap; the first carries <c>Head</c> and the last <c>Tail</c>.</returns>
    private static List<Gap> Gaps(
        PageAlignment alignment,
        PageAlignment completed,
        int oracleTokens,
        int candidateTokens)
    {
        var missing = completed.OracleOnly.ToHashSet();
        var extra = completed.CandidateOnly.ToHashSet();
        List<Gap> gaps = [];
        int oracle = 0;
        int candidate = 0;
        bool head = true;

        foreach (TokenMatch match in alignment.Matches)
        {
            Add(gaps, oracle, match.Oracle, candidate, match.Candidate, head, tail: false);
            head = false;
            oracle = match.Oracle + 1;
            candidate = match.Candidate + 1;
        }

        Add(gaps, oracle, oracleTokens, candidate, candidateTokens, head, tail: true);

        // A word that was found after all is in no gap.
        foreach (Gap gap in gaps)
        {
            gap.Oracle.RemoveAll(token => !missing.Contains(token));
            gap.Candidate.RemoveAll(token => !extra.Contains(token));
        }

        gaps.RemoveAll(static gap => gap.Oracle.Count == 0 && gap.Candidate.Count == 0);
        return gaps;
    }

    /// <summary>Appends one gap when it holds anything.</summary>
    /// <param name="gaps">The page's gaps.</param>
    /// <param name="oracleFrom">First unmatched oracle index.</param>
    /// <param name="oracleTo">One past the last.</param>
    /// <param name="candidateFrom">First unmatched candidate index.</param>
    /// <param name="candidateTo">One past the last.</param>
    /// <param name="head">Whether this gap precedes the page's first matched pair.</param>
    /// <param name="tail">Whether it follows the last.</param>
    private static void Add(
        List<Gap> gaps,
        int oracleFrom,
        int oracleTo,
        int candidateFrom,
        int candidateTo,
        bool head,
        bool tail)
    {
        if (oracleTo <= oracleFrom && candidateTo <= candidateFrom)
        {
            return;
        }

        gaps.Add(new Gap(
            head,
            tail,
            [.. Enumerable.Range(oracleFrom, Math.Max(0, oracleTo - oracleFrom))],
            [.. Enumerable.Range(candidateFrom, Math.Max(0, candidateTo - candidateFrom))]));
    }

    /// <summary>One run of unmatched tokens between two matched pairs, or at a page's ends.</summary>
    /// <param name="head">Whether the gap precedes the page's first matched pair.</param>
    /// <param name="tail">Whether it follows the last.</param>
    /// <param name="oracle">The unmatched oracle indices, ascending.</param>
    /// <param name="candidate">The unmatched candidate indices, ascending.</param>
    /// <remarks>
    /// Mutable by design: step 5d removes the pairs it reconciles before step 5c sees the rest, and
    /// the two lists are the only state that carries between them.
    /// </remarks>
    private sealed class Gap(bool head, bool tail, List<int> oracle, List<int> candidate)
    {
        /// <summary>Whether the gap precedes the page's first matched pair.</summary>
        internal bool Head { get; } = head;

        /// <summary>Whether the gap follows the page's last matched pair.</summary>
        internal bool Tail { get; } = tail;

        /// <summary>The unmatched oracle indices, ascending.</summary>
        internal List<int> Oracle { get; } = oracle;

        /// <summary>The unmatched candidate indices, ascending.</summary>
        internal List<int> Candidate { get; } = candidate;
    }

    /// <summary>One token step 5d reclassified.</summary>
    /// <param name="OraclePage">
    /// The page the oracle drew it on — which is also the page the finding is attributed to.
    /// </param>
    /// <param name="OracleIndex">Its index in that page's oracle token sequence.</param>
    /// <param name="CandidatePage">The page the candidate drew it on.</param>
    /// <param name="CandidateIndex">Its index in that page's candidate token sequence.</param>
    private sealed record Moved(
        int OraclePage,
        int OracleIndex,
        int CandidatePage,
        int CandidateIndex);
}
