using Rendlio.Report;

namespace Rendlio.Text;

/// <summary>
/// The once-per-conversion rule behind FS-06 §1's warning cadence: "emits the matching W5xxx once
/// per (requested family, reason) pair per conversion".
/// </summary>
/// <remarks>
/// <para>
/// A keyed set rather than a rule per code, and one instance per <see cref="FontResolver"/>, so
/// every FS-06 §1 warning that can repeat is deduplicated by the same mechanism. A workbook whose
/// Normal style names a missing family produces one warning, not one per cell — and a second
/// mechanism added later for a second code would produce two answers to one question.
/// </para>
/// <para>
/// The subject is supplied by the call site rather than derived here, because what "the same
/// warning" means differs by code and each of those is a decision FS-06 makes: W5001, W5002 and
/// W5003 dedupe on (family, reason) as the FS states; W5009 dedupes on (family, requested style),
/// because its message names the style and two styles of one family are two different sentences;
/// W5008 dedupes on the family alone, which is all its message carries; W5007 dedupes on the file
/// name, because a file is read twice — once to learn what it is, once by the resolution that chose
/// it — and one file that cannot be read is one fact however many of those reads found it.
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
}
