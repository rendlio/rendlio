namespace Rendlio.CliConformance.Tests;

/// <summary>
/// FS-09 §4's "Result status &amp; exit-code derivation (normative)", as a table. This is what
/// CONFORMANCE.md §1 standing assertion 2 means by "<c>result.status</c> matches the FS-09 §4 ladder
/// for that code".
/// </summary>
/// <remarks>
/// <para>The ladder is a chain of <c>elif</c>s over six mutually exclusive conditions, so status
/// and exit code are in bijection and one lookup settles the assertion:</para>
/// <code>
/// if internal bug                          → error / 5
/// elif resource limit hit                  → resource-limit / 4   (outputs deleted)
/// elif input invalid (not xlsx, encrypted) → invalid-input / 3
/// elif any feature status == unsupported   → unsupported-content / 2
/// elif any warn/error warning
///      OR any approximated                 → warnings / 1
/// else                                     → success / 0
/// </code>
/// <para>Held centrally rather than per row because assertion 2 is a <em>standing</em> assertion:
/// each §2 row asserts the status its own class produces, which pins the pair the row cares about
/// and leaves every other pairing free. A report claiming <c>warnings</c> beside exit 4 would
/// satisfy the schema (both values are in range), satisfy the row that never looked, and tell the
/// worker's exit-code mapping (FS-16 §5 step 4) one thing while telling a human another.</para>
/// <para>"<c>diagnose</c> mode uses the same ladder", so this is not conditioned on the verb.</para>
/// </remarks>
internal static class Fs09Ladder
{
    private static readonly Dictionary<int, string> StatusByExitCode = new()
    {
        [0] = "success",
        [1] = "warnings",
        [2] = "unsupported-content",
        [3] = "invalid-input",
        [4] = "resource-limit",
        [5] = "error",
    };

    /// <summary>The ladder, exit code to status.</summary>
    internal static IReadOnlyDictionary<int, string> StatusByCode => StatusByExitCode;

    /// <summary>The one status FS-09 §4 derives for an exit code.</summary>
    /// <param name="exitCode">The process exit code, 0–5.</param>
    /// <returns>The status the report must carry.</returns>
    internal static string StatusFor(int exitCode)
    {
        StatusByExitCode.ContainsKey(exitCode).ShouldBeTrue(
            $"The binary exited {exitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)}, "
            + "which is not one of the six codes FS-10 §4 defines — so FS-09 §4 derives no status "
            + "for it, and the exit code itself is the contract violation.");

        return StatusByExitCode[exitCode];
    }
}
