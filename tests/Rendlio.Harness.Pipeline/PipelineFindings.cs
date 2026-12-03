namespace Rendlio.Harness.Pipeline;

/// <summary>FS-13 §3.1's <c>Severity</c> enum — RUBRIC §3's three bands.</summary>
internal enum FindingSeverity
{
    /// <summary>RUBRIC §3.1. One is enough to put a file in band D.</summary>
    Critical,

    /// <summary>RUBRIC §3.2. Three put a file in band C.</summary>
    Major,

    /// <summary>RUBRIC §3.3. Unlimited, and never moves a band (RUBRIC §6).</summary>
    Minor,
}

/// <summary>
/// FS-13 §3.1's closed set of finding codes, with the RUBRIC §3 severity each one carries.
/// </summary>
/// <remarks>
/// <para><strong>All nineteen are here before all nineteen are reachable</strong>, for the reason
/// <c>tests/Rendlio.Harness.Cli/Hrn.cs</c> gives about the Warning-codes table: the set is the
/// contract, not a by-product of whichever step happens to emit a row. FS-13 calls it a closed set
/// in so many words and RUBRIC §3 fixes each code's severity, so a step that lands later finds its
/// code already written and cannot invent a nineteenth spelling of a difference the rubric already
/// named. <c>PipelineFindingsTests</c> reads FS-13's own <c>Finding codes (closed set …)</c>
/// sentence and RUBRIC §3's three tables and holds both against this file.</para>
/// <para><strong>Severity is the rubric's, not the code prefix's.</strong> The <c>C-</c>/<c>M-</c>/
/// <c>N-</c> prefixes agree with RUBRIC §3 today and reading severity off them would work — which
/// is exactly why it is not done: the prefix is a naming convention and the severity is a signed
/// rule, and the day they disagree the rubric wins. Every entry below cites the rule that gives it
/// its severity.</para>
/// </remarks>
internal static class FindingCodes
{
    /// <summary>RUBRIC §3.1 C6 — the candidate engine produced no PDF.</summary>
    internal const string RenderFail = "C-RENDER-FAIL";

    /// <summary>
    /// How a step-1 <c>C-RENDER-FAIL</c> detail opens, up to the exit code itself.
    /// </summary>
    /// <remarks>
    /// <para>A constant because two places read it. <see cref="DiffPipeline"/> composes the detail
    /// here; FS-13 §1.8's aggregate splits its <c>C-RENDER-FAIL</c> count <em>by engine exit code</em>
    /// and has nowhere else to get one — §3.1's <c>Finding</c> record carries a code, a page, a
    /// detail and a region, and the exit code is in the detail because that is the only field it
    /// fits. Spelled twice, the split would go silently empty the day the sentence was reworded, and
    /// an aggregate reporting "no render failures" over a population that is mostly render failures
    /// is the one shape of wrong number nobody checks.</para>
    /// <para>It does not cover step 2's arm, which names a document that would not rasterise and
    /// states no exit code — there is none, the engine having returned. §1.8's aggregate counts that
    /// arm separately and says so rather than attributing it to an exit code it invented.</para>
    /// </remarks>
    internal const string RenderFailExitPrefix = "the candidate engine exited ";

    /// <summary>RUBRIC §3.1 C1 — oracle and candidate page counts differ.</summary>
    internal const string PageCount = "C-PAGE-COUNT";

    /// <summary>
    /// RUBRIC §3.1 C1 — oracle and candidate page counts differ for one sheet.
    /// </summary>
    /// <remarks>
    /// C1 and not a rule of its own: its condition is "page count mismatch between oracle and
    /// candidate" and this is that mismatch read per sheet, so the severity, the threshold and the
    /// band all come from the rule already there. What the second code buys is the one thing the
    /// first cannot say — <em>which</em> sheet — which is why a document total of 22 against 28
    /// could be reported for a year without anybody knowing that two sheets of twenty diverged.
    /// </remarks>
    internal const string SheetPageCount = "C-SHEET-PAGE-COUNT";

    /// <summary>RUBRIC §3.1 C2 — a numeric token wrong or missing.</summary>
    internal const string TextNum = "C-TEXT-NUM";

    /// <summary>RUBRIC §3.1 C3 — non-numeric text missing.</summary>
    internal const string TextMissing = "C-TEXT-MISSING";

    /// <summary>RUBRIC §3.1 C3 — non-numeric text spurious.</summary>
    internal const string TextExtra = "C-TEXT-EXTRA";

    /// <summary>RUBRIC §3.1 C4 — a garbled glyph run.</summary>
    internal const string Garbled = "C-GARBLED";

    /// <summary>RUBRIC §3.1 C5 — content on a different page index than the oracle.</summary>
    internal const string PageBreak = "C-PAGE-BREAK";

    /// <summary>RUBRIC §3.2 M6 — per-page SSIM below the floor.</summary>
    internal const string SsimFloor = "M-SSIM-FLOOR";

    /// <summary>RUBRIC §3.2 M1 — drift above 4.0 pt on a shared edge grid line.</summary>
    internal const string EdgeDrift = "M-EDGE-DRIFT";

    /// <summary>RUBRIC §3.2 M2 — row heights changing content flow.</summary>
    internal const string RowFlow = "M-ROW-FLOW";

    /// <summary>RUBRIC §3.2 M3 — chart structural error.</summary>
    internal const string ChartStruct = "M-CHART-STRUCT";

    /// <summary>RUBRIC §3.2 M4 — missing or wrong conditional-formatting visual.</summary>
    internal const string CfVisual = "M-CF-VISUAL";

    /// <summary>RUBRIC §3.2 M5 — font substitution changing line count.</summary>
    internal const string FontLines = "M-FONT-LINES";

    /// <summary>RUBRIC §3.2 M7 — colour error above 5.0 over a probed region.</summary>
    internal const string Colour = "M-COLOUR";

    /// <summary>RUBRIC §3.3 N1 — anti-aliasing or hairline differences.</summary>
    internal const string AntiAliasing = "N-AA";

    /// <summary>RUBRIC §3.3 N2 — edge drift in (0.5, 4.0] pt.</summary>
    internal const string Drift = "N-DRIFT";

    /// <summary>RUBRIC §3.3 N3 — colour error at or below 5.0 with a visible pixel diff.</summary>
    internal const string MinorColour = "N-COLOUR";

    /// <summary>RUBRIC §3.3 N4 — kerning differences that change no line break.</summary>
    internal const string Kerning = "N-KERN";

    /// <summary>The closed set, in the order FS-13 §3.1 lists it.</summary>
    internal static IReadOnlyList<string> All { get; } =
    [
        RenderFail,
        PageCount,
        SheetPageCount,
        TextNum,
        TextMissing,
        TextExtra,
        Garbled,
        PageBreak,
        SsimFloor,
        EdgeDrift,
        RowFlow,
        ChartStruct,
        CfVisual,
        FontLines,
        Colour,
        AntiAliasing,
        Drift,
        MinorColour,
        Kerning,
    ];

    /// <summary>The severity RUBRIC §3 gives each code.</summary>
    internal static IReadOnlyDictionary<string, FindingSeverity> Severities { get; } =
        new Dictionary<string, FindingSeverity>(StringComparer.Ordinal)
        {
            [RenderFail] = FindingSeverity.Critical,
            [PageCount] = FindingSeverity.Critical,
            [SheetPageCount] = FindingSeverity.Critical,
            [TextNum] = FindingSeverity.Critical,
            [TextMissing] = FindingSeverity.Critical,
            [TextExtra] = FindingSeverity.Critical,
            [Garbled] = FindingSeverity.Critical,
            [PageBreak] = FindingSeverity.Critical,
            [SsimFloor] = FindingSeverity.Major,
            [EdgeDrift] = FindingSeverity.Major,
            [RowFlow] = FindingSeverity.Major,
            [ChartStruct] = FindingSeverity.Major,
            [CfVisual] = FindingSeverity.Major,
            [FontLines] = FindingSeverity.Major,
            [Colour] = FindingSeverity.Major,
            [AntiAliasing] = FindingSeverity.Minor,
            [Drift] = FindingSeverity.Minor,
            [MinorColour] = FindingSeverity.Minor,
            [Kerning] = FindingSeverity.Minor,
        };

    /// <summary>The severity of one code.</summary>
    /// <param name="code">A member of <see cref="All"/>.</param>
    /// <returns>Its RUBRIC §3 severity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The code is not in FS-13 §3.1's closed set.</exception>
    internal static FindingSeverity SeverityOf(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        return Severities.TryGetValue(code, out FindingSeverity severity)
            ? severity
            : throw new ArgumentOutOfRangeException(
                nameof(code),
                code,
                "Not a member of FS-13 §3.1's closed finding-code set. A new code is an edit to "
                    + "that sentence and to RUBRIC §3 first — the set is closed there, not here.");
    }
}

/// <summary>
/// One finding, in FS-13 §3.1's <c>Finding</c> shape minus the region.
/// </summary>
/// <param name="Code">A member of <see cref="FindingCodes.All"/>.</param>
/// <param name="Page">The 1-based page, or null for a finding about the whole file.</param>
/// <param name="Detail">
/// What was measured, in one clause. FS-13 §3.1 makes this a free-text field and RUBRIC §1.3
/// requires every cited finding to be reproducible from the stored rasters, so it carries the
/// numbers rather than a restatement of the code.
/// </param>
/// <remarks>
/// <para>FS-13 §3.1's record also carries <c>Severity</c>, and it is <em>derived</em> here —
/// <see cref="FindingCodes.SeverityOf"/> — because RUBRIC §3 fixes one severity per code and a
/// constructor that took both would admit a <c>C-PAGE-COUNT</c> recorded as MINOR, which is a band
/// nobody could reproduce from the rubric. <see cref="ScoreDocument"/> (step 6) composes §3.1's
/// record from these.</para>
/// <para><strong><see cref="Region"/> is init-only and defaults to null</strong>, the shape
/// <see cref="DiffPipelineState.Pairs"/> already uses: a finding from steps 1–3 or step 5 is about a
/// token, a page or a whole file and has no rectangle, while every finding step 6 derives from a
/// step-4 measurement carries the region it was measured over. FS-13 §3.1's chart/CF attribution is
/// stated in terms of that rectangle — "a finding whose <c>Region</c> intersects a chart probe box
/// is chart-attributed" — so a finding that dropped it could not be attributed at all.</para>
/// </remarks>
internal sealed record PipelineFinding(string Code, int? Page, string Detail)
{
    /// <summary>The severity RUBRIC §3 gives <see cref="Code"/>.</summary>
    internal FindingSeverity Severity => FindingCodes.SeverityOf(Code);

    /// <summary>
    /// Where the finding was measured, in points on a top-left origin — or null for a finding that
    /// is not about a rectangle.
    /// </summary>
    /// <value>The probed region, or null.</value>
    internal RectPt? Region { get; init; }
}

/// <summary>
/// RUBRIC §6's verdict band and §5's acceptance, computed from a finding list.
/// </summary>
/// <param name="Band">The band letter: <c>A</c>, <c>B</c>, <c>C</c> or <c>D</c>.</param>
/// <param name="Criticals">How many CRITICAL findings the file carries.</param>
/// <param name="Majors">How many MAJOR findings.</param>
/// <param name="Minors">How many MINOR findings.</param>
/// <param name="Acceptable">RUBRIC §5: zero CRITICAL and at most two MAJOR.</param>
internal sealed record RubricVerdict(char Band, int Criticals, int Majors, int Minors, bool Acceptable)
{
    /// <summary>
    /// Computes the band and acceptance of a file result.
    /// </summary>
    /// <param name="findings">Every finding recorded for the file.</param>
    /// <returns>The verdict.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="findings"/> is null.</exception>
    /// <remarks>
    /// Derived, never asserted. RUBRIC §6 is a function of the two counts and §5 of the same two,
    /// so a verdict that could be set independently of the findings would be a band no reader could
    /// reproduce from the evidence RUBRIC §1.3 requires. The committed fixture fragments state a
    /// band, and <c>HarnessFixtureManifestTests</c> already recomputes it from their code sets for
    /// the same reason — this is the run-time half of that rule.
    /// </remarks>
    internal static RubricVerdict From(IEnumerable<PipelineFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);

        int criticals = 0;
        int majors = 0;
        int minors = 0;

        foreach (PipelineFinding finding in findings)
        {
            switch (finding.Severity)
            {
                case FindingSeverity.Critical:
                    criticals++;
                    break;
                case FindingSeverity.Major:
                    majors++;
                    break;
                default:
                    minors++;
                    break;
            }
        }

        // RUBRIC §6's four rows, read top to bottom in reverse: D is ≥ 1 CRITICAL, C is 0 CRITICAL
        // with ≥ 3 MAJOR, B is 0 CRITICAL with 1-2 MAJOR, A is 0 and 0. The 3 is not a threshold of
        // its own — it is one past §5's acceptable limit, which is why it is spelled that way rather
        // than as a second constant that could move independently of the one §5 fixes.
        char band = criticals > 0
            ? 'D'
            : majors > RubricThresholds.AcceptableMajors ? 'C' : majors > 0 ? 'B' : 'A';

        return new RubricVerdict(
            band,
            criticals,
            majors,
            minors,
            criticals == 0 && majors <= RubricThresholds.AcceptableMajors);
    }
}
