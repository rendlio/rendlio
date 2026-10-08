using System.Globalization;

namespace Rendlio.Tools.GenCultures;

/// <summary>
/// Every line the tool prints. Kept in one place so the acceptance tests can assert the exact
/// wording, the way <c>tools/gen-features</c>' <c>Message</c> does.
/// </summary>
internal static class Message
{
    /// <summary>The <c>generate</c> summary when the file changed.</summary>
    /// <param name="cultures">How many cultures were written.</param>
    /// <param name="icu">The ICU version they came from.</param>
    /// <returns>The line.</returns>
    internal static string Wrote(int cultures, string icu) => string.Create(
        CultureInfo.InvariantCulture,
        $"gen-cultures: wrote {CultureDataFileGenerator.RelativePath} ({cultures} cultures, ICU {icu})");

    /// <summary>The <c>generate</c> summary when nothing changed.</summary>
    /// <param name="cultures">How many cultures were rendered.</param>
    /// <param name="icu">The ICU version they came from.</param>
    /// <returns>The line.</returns>
    internal static string UpToDate(int cultures, string icu) => string.Create(
        CultureInfo.InvariantCulture,
        $"gen-cultures: {CultureDataFileGenerator.RelativePath} up to date ({cultures} cultures, ICU {icu})");

    /// <summary>The repo root could not be found and none was given.</summary>
    /// <param name="searchedFrom">Where the walk started.</param>
    /// <returns>The line.</returns>
    internal static string UsageNoRepoRoot(string searchedFrom) => string.Create(
        CultureInfo.InvariantCulture,
        $"usage: could not locate repo root (no {RepoLocator.MarkerFileName} above {searchedFrom}) — pass --repo-root");

    /// <summary>An option was given without its value.</summary>
    /// <param name="option">The option.</param>
    /// <returns>The line.</returns>
    internal static string UsageMissingValue(string option) =>
        $"usage: {option} requires a value";

    /// <summary>An argument was neither a known verb nor a known option.</summary>
    /// <param name="token">What was written.</param>
    /// <returns>The line.</returns>
    internal static string UsageUnknownVerb(string token) =>
        $"usage: unknown argument '{token}' — expected: gen-cultures [generate] [--repo-root <path>]";
}
