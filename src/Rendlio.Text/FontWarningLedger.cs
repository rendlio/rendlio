using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// The repeat-suppression rule behind every FS-06 warning cadence that is wider than one call —
/// §1's "once per (requested family, reason) pair per conversion", and §10's "once per sheet".
/// </summary>
/// <remarks>
/// <para>
/// A keyed set rather than a rule per code, so every FS-06 warning that can repeat is deduplicated
/// by the same mechanism. A workbook whose Normal style names a missing family produces one
/// warning, not one per cell — and a second mechanism added later for a second code would produce
/// two answers to one question.
/// </para>
/// <para>
/// One instance per stage that owns a cadence — <see cref="FontResolver"/> for §1's codes,
/// <see cref="TextShaper"/> for §10's — because both are per-conversion objects and the codes do
/// not overlap. Sharing one instance across the two would couple their lifetimes for nothing;
/// splitting one stage's codes across two would not.
/// </para>
/// <para>
/// The subject is supplied by the call site rather than derived here, because what "the same
/// warning" means differs by code and each of those is a decision FS-06 makes: W5001, W5002 and
/// W5003 dedupe on (family, reason) as the FS states; W5009 dedupes on (family, requested style),
/// because its message names the style and two styles of one family are two different sentences;
/// W5008 dedupes on the family alone, which is all its message carries; W5007 dedupes on the file
/// name, because a file is read twice — once to learn what it is, once by the resolution that chose
/// it — and one file that cannot be read is one fact however many of those reads found it; W5006
/// dedupes on the sheet, which is the cadence FS-06 §10 states for it; W5010 dedupes on the pair of
/// families it names, because characters that went from one family to two others are two facts.
/// </para>
/// </remarks>
internal sealed class FontWarningLedger
{
    /// <summary>
    /// Separates the parts of a composite subject. U+0000 because no font family, and no style
    /// spelling, can contain it — so two subjects can never collide by concatenation.
    /// </summary>
    private const char SubjectSeparator = '\0';

    private readonly HashSet<(string Code, string Subject)> _emitted = [];

    /// <summary>
    /// Whether this (code, subject) pair has not been seen yet, recording it if so.
    /// </summary>
    /// <param name="code">The warning code from <see cref="TextWarnings"/>.</param>
    /// <param name="subject">What the warning is about — see the type's remarks.</param>
    /// <returns><see langword="true"/> the first time, <see langword="false"/> afterwards.</returns>
    internal bool ShouldEmit(string code, string subject) => _emitted.Add((code, subject));

    /// <summary>
    /// FS-06 §1's substitution-class subject: the (requested family, reason) pair.
    /// </summary>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <param name="reason">Why the requested family was not used.</param>
    /// <returns>The subject.</returns>
    internal static string SubstitutionSubject(string requestedFamily, FontSubstitutionReason reason) =>
        requestedFamily + SubjectSeparator + reason.ToToken();

    /// <summary>
    /// W5009's subject: the family and the style that was asked for and is missing.
    /// </summary>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <param name="requestedStyle">The style spelling from <see cref="TextWarnings.DescribeStyle"/>.</param>
    /// <returns>The subject.</returns>
    internal static string StyleSubject(string requestedFamily, string requestedStyle) =>
        requestedFamily + SubjectSeparator + requestedStyle;

    /// <summary>W5010's subject: the family that was asked for and the one that draws the rest.</summary>
    /// <param name="requestedFamily">The family the workbook asked for.</param>
    /// <param name="usedFamily">The family the characters are drawn with.</param>
    /// <returns>The subject.</returns>
    internal static string HopSubject(string requestedFamily, string usedFamily) =>
        requestedFamily + SubjectSeparator + usedFamily;

    /// <summary>
    /// FS-06 §10's subject: the sheet W5006 is emitted once for.
    /// </summary>
    /// <remarks>
    /// A location with no sheet at all — <see cref="ReportLocation"/> requires only that one of its
    /// three components is present — gets a single subject of its own, so such findings collapse to
    /// one W5006 for the conversion. That is "once per sheet" read where there is no sheet to count,
    /// and it is deterministic; the alternative, a warning per unsheeted location, would make the
    /// cadence depend on how the caller spelled a place. The sentinel starts with U+0000, which no
    /// sheet name can contain, so it can never be a sheet's own subject.
    /// </remarks>
    /// <param name="sheet">The sheet name from the finding's location, or <see langword="null"/>.</param>
    /// <returns>The subject.</returns>
    internal static string SheetSubject(string? sheet) => sheet ?? SubjectSeparator + "no-sheet";
}
