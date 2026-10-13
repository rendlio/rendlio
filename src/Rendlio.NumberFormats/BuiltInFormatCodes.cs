using System.Collections.Frozen;

namespace Rendlio.NumberFormats;

/// <summary>
/// Which step of FS-01 §6.3's ladder answered an effective <c>numFmtId</c>, and therefore what the
/// caller owes the compat report.
/// </summary>
public enum NumberFormatOrigin
{
    /// <summary>
    /// The workbook's own <c>numFmts</c> table (§6.3 step 1). Valid per ECMA-376 even when it
    /// redefines a built-in id, and silent — no warning, no occurrence.
    /// </summary>
    Custom,

    /// <summary>
    /// One of the 32 ids FS-02 §16 pins a code for (step 2). Nothing was substituted, so this step
    /// raises nothing; how the code itself renders is FS-02's to grade, not this ladder's.
    /// </summary>
    BuiltIn,

    /// <summary>
    /// A built-in id §16 gives a <b>fallback</b> code — the reserved CJK/Thai blocks and the four
    /// unpinned ids (FS-02 OPEN-12). The caller emits <b>W2103</b> once per distinct id per
    /// conversion and records <c>F-NUM-builtin</c> as <c>approximated</c> (§16).
    /// </summary>
    Approximated,

    /// <summary>
    /// No table names the id (step 3). The caller emits FS-01's <b>W2001</b> and
    /// <see cref="BuiltInFormatCodes.General"/> applies.
    /// </summary>
    Unknown,
}

/// <summary>
/// The outcome of FS-01 §6.3's effective-id resolution for one <c>numFmtId</c>.
/// </summary>
/// <param name="Id">The <c>numFmtId</c> that was resolved.</param>
/// <param name="Code">
/// The format code to compile. Never null and never empty: every arm of the ladder ends in a code,
/// the last two in <see cref="BuiltInFormatCodes.General"/> or
/// <see cref="BuiltInFormatCodes.ReservedDateFallback"/>.
/// </param>
/// <param name="Origin">Which step answered, and so which report entry the caller owes.</param>
public sealed record EffectiveNumberFormat(int Id, string Code, NumberFormatOrigin Origin);

/// <summary>
/// FS-02 §16's built-in <c>numFmtId</c> table (ECMA-376 §18.8.30) and FS-01 §6.3's effective-id
/// ladder over it.
/// </summary>
/// <remarks>
/// <para><b>What §16 pins and what it does not.</b> §16 declares itself "the complete index for the
/// id space 0–58": 32 ids carry a pinned code (<see cref="Pinned"/>), and every other id in 0–58 is
/// accounted for by one of its two fallback paragraphs — the reserved CJK/Thai blocks 23–36 and
/// 50–58, and the four ids 41–44 whose ECMA-376 rows this FS has no citable transcription of. Both
/// fallbacks take the same shape: <see cref="General"/> for the number ids, the
/// <see cref="ReservedDateFallback"/> for the date ids, <b>W2103</b>, and an <c>approximated</c>
/// occurrence of <c>F-NUM-builtin</c>. M5 replaces the reserved half with real CJK data.</para>
/// <para><b>Do not fill in 41–44's codes.</b> §16 gives them the reserved block's fallback and
/// tracks the transcription as FS-02 <b>OPEN-12</b>; writing them from memory is the error that
/// open decision exists to prevent, and a fixture asserting a code string for those four is wrong
/// however plausible the string looks. They are <see cref="NumberFormatOrigin.Approximated"/> here
/// for exactly that reason, not because anything claims they are CJK or accounting ids.</para>
/// <para><b>Why the ladder lives in this module.</b> The rule is FS-01 §6.3's — "custom table
/// first, then the FS-02 §16 built-in table, else W2001 + General" — but its second step is this
/// section's table, and <c>Rendlio.Model</c> may not reference this leaf library (FS-00 §4). Hosting
/// it here keeps one copy of §16's 32 code strings in the repo and lets both consumers reach it:
/// <c>Rendlio.Ooxml</c>'s style read, which is where FS-02 §5's carrier table puts the W2103 emitter
/// ("it fires at id → code resolution, which is upstream of <c>Compile</c>"), and the later layout
/// stage that compiles the code this returns. FS-01 owns the rule; FS-02 owns the table; neither
/// gets a second copy.</para>
/// <para><b>This module still reports nothing.</b> <see cref="Resolve"/> returns
/// <see cref="NumberFormatOrigin"/> and no <c>Rendlio.Report</c> type crosses the boundary, so
/// FS-02 §1's leaf-library contract holds — same shape as <c>ColorResolver</c> returning deviation
/// flags for <c>ColorReader</c> to map. W2103's reserved-id half is deliberately absent from
/// <c>DiagnosticKind</c> (§1, §5's carrier table): it fires before any <c>CompiledFormat</c> exists.
/// </para>
/// </remarks>
public static class BuiltInFormatCodes
{
    /// <summary>
    /// Id 0's code, and the fallback both §16's non-date branch and §6.3's step 3 substitute.
    /// </summary>
    public const string General = "General";

    /// <summary>
    /// The code §16 gives the reserved <b>date</b> ids 27–36 and 50–58 at M1 — "they are all date
    /// ids in the reserved CJK block" — which is also id 14's pinned code.
    /// </summary>
    /// <remarks>
    /// A documented fallback, not a claim about what those ids render as in any locale. The
    /// effective per-locale codes are <b>FS-01 OPEN-4</b>'s ("locale variants of 5–8/14/22/37–44
    /// (joint with FS-02) … encode FS-02 locale overlay table"), whose probe is <b>RE-34</b>'s, and
    /// §16's "M5 replaces this with real CJK data" is where that overlay lands. Not FS-02's OPEN-4,
    /// which is the <see cref="General"/> 11-character budget — see
    /// <see cref="Resolve"/>'s comment on the reserved arm.
    /// </remarks>
    public const string ReservedDateFallback = "m/d/yyyy";

    /// <summary>
    /// The 32 ids FS-02 §16 prints a code for, transcribed verbatim from that table.
    /// </summary>
    /// <remarks>
    /// The literal space before <c>;</c> in ids 37 and 38 is §16's own text and is load-bearing —
    /// FS-02 §17's skip/fill rules read it as content — so it must survive any reformatting of this
    /// list. Ids 39 and 40 carry no such space; the four are not uniform, whatever FS-01's
    /// fixture-table shorthand suggests.
    /// </remarks>
    public static IReadOnlyDictionary<int, string> Pinned { get; } = new Dictionary<int, string>
    {
        [0] = General,
        [1] = "0",
        [2] = "0.00",
        [3] = "#,##0",
        [4] = "#,##0.00",
        [5] = "$#,##0_);($#,##0)",
        [6] = "$#,##0_);[Red]($#,##0)",
        [7] = "$#,##0.00_);($#,##0.00)",
        [8] = "$#,##0.00_);[Red]($#,##0.00)",
        [9] = "0%",
        [10] = "0.00%",
        [11] = "0.00E+00",
        [12] = "# ?/?",
        [13] = "# ??/??",
        [14] = "m/d/yyyy",
        [15] = "d-mmm-yy",
        [16] = "d-mmm",
        [17] = "mmm-yy",
        [18] = "h:mm AM/PM",
        [19] = "h:mm:ss AM/PM",
        [20] = "h:mm",
        [21] = "h:mm:ss",
        [22] = "m/d/yy h:mm",
        [37] = "#,##0 ;(#,##0)",
        [38] = "#,##0 ;[Red](#,##0)",
        [39] = "#,##0.00;(#,##0.00)",
        [40] = "#,##0.00;[Red](#,##0.00)",
        [45] = "mm:ss",
        [46] = "[h]:mm:ss",
        [47] = "mmss.0",
        [48] = "##0.0E+0",
        [49] = "@",
    }.ToFrozenDictionary();

    /// <summary>
    /// Applies FS-01 §6.3's effective-id ladder: the workbook's own <c>numFmts</c> first, then
    /// FS-02 §16's built-in table, else <see cref="General"/>.
    /// </summary>
    /// <param name="customFormats">
    /// The workbook's <c>numFmts</c> as id → code (FS-01 §6.3), or <see langword="null"/> when it
    /// declared none. A custom entry <b>wins</b> over a built-in id it collides with, silently.
    /// </param>
    /// <param name="id">The <c>numFmtId</c> a cell format names.</param>
    /// <returns>
    /// The code to compile and the step that supplied it. <see cref="NumberFormatOrigin"/> says
    /// what the caller owes the report; this method records nothing itself.
    /// </returns>
    public static EffectiveNumberFormat Resolve(IReadOnlyDictionary<int, string>? customFormats, int id)
    {
        if (customFormats is not null && customFormats.TryGetValue(id, out string? custom))
        {
            return new EffectiveNumberFormat(id, custom, NumberFormatOrigin.Custom);
        }

        if (Pinned.TryGetValue(id, out string? pinned))
        {
            return new EffectiveNumberFormat(id, pinned, NumberFormatOrigin.BuiltIn);
        }

        // §16's two fallback paragraphs, over the ids its printed table leaves: the reserved CJK
        // date block 27–36 and 50–58 takes m/d/yyyy, and 23–26 plus the unpinned 41–44 take
        // General. Both are `approximated` + W2103; the split is which code is substituted, not
        // whether anything was.
        //
        // These two codes are §16's M1 fallback text, NOT the per-locale truth. What each reserved
        // id effectively renders as under a given locale is FS-01 OPEN-4's — "built-in numFmt ids
        // 23–36 and locale variants of 5–8/14/22/37–44 (joint with FS-02) … encode FS-02 locale
        // overlay table" — and RE-34 owns that probe; §16's own sentence "M5 replaces this with
        // real CJK data" is where the overlay lands. Until it does, substituting anything else here
        // would be guessing Excel behaviour, which this module's standing rules forbid.
        //
        // FS-01's OPEN-4, not FS-02's: both modules number one, RE-34 owns a probe for each, and
        // FS-02's is the General 11-character budget (see NumberFormatLimits, fixture
        // NUM/general-edge) with nothing to say about locales.
        return id switch
        {
            >= 23 and <= 26 or >= 41 and <= 44 =>
                new EffectiveNumberFormat(id, General, NumberFormatOrigin.Approximated),
            >= 27 and <= 36 or >= 50 and <= 58 =>
                new EffectiveNumberFormat(id, ReservedDateFallback, NumberFormatOrigin.Approximated),
            _ => new EffectiveNumberFormat(id, General, NumberFormatOrigin.Unknown),
        };
    }
}
