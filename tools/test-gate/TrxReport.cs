using System.Globalization;
using System.Xml;

namespace Rendlio.Tools.TestGate;

/// <summary>
/// One TRX file reduced to what the gate decides on.
/// </summary>
/// <param name="File">The file, named the way findings name it (repo-relative where possible).</param>
/// <param name="Outcome">
/// <c>ResultSummary/@outcome</c>, verbatim. <c>Completed</c> is the only value that means the run
/// finished; <c>Failed</c> is what an aborted host leaves behind even when every counter is clean.
/// </param>
/// <param name="Assembly">
/// The assembly the results came from, or <see langword="null"/> when the run reported no result at
/// all and so attributes to nothing.
/// </param>
/// <param name="OutputDirectory">
/// The directory the assembly ran out of, verbatim — normally the TFM, because output is always
/// <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/</c> (pinned repo-wide by <c>Directory.Build.props</c>'s
/// <c>Platform</c> assignment, FS-00 §5). Kept raw rather than validated away so a finding about a
/// differently-shaped path can name what it actually saw.
/// </param>
/// <param name="Executed">
/// <c>Counters/@executed</c> — how many tests actually ran. This, not <c>total</c>, is what the
/// manifest floors: a test that stops running is a test that stopped covering something, whether it
/// was lost to a crash or to a <c>Skip</c>.
/// </param>
/// <param name="Failed"><c>Counters/@failed</c>.</param>
/// <param name="FailedTests">The first of the failed tests, at most <see cref="NamedFailures"/>.</param>
internal sealed record TrxReport(
    string File,
    string Outcome,
    string? Assembly,
    string? OutputDirectory,
    int Executed,
    int Failed,
    IReadOnlyList<FailedTest> FailedTests)
{
    /// <summary>How many failed tests a finding names before it only counts them.</summary>
    internal const int NamedFailures = 10;

    /// <summary>The only <c>ResultSummary/@outcome</c> that means the run finished.</summary>
    internal const string CompletedOutcome = "Completed";

    /// <summary>Whether the run this file describes reached its end.</summary>
    internal bool Completed => string.Equals(Outcome, CompletedOutcome, StringComparison.Ordinal);

    /// <summary>
    /// The crash signature: the run did not complete, and no failing test explains why.
    /// </summary>
    /// <remarks>
    /// <c>outcome="Failed"</c> alone does not mean a crash — VSTest writes it for an ordinary
    /// failing run too, measured on this repo's own suite. What a crashed host leaves is the
    /// combination: an outcome saying the run did not finish over counters that say nothing went
    /// wrong. A run that both failed a test and crashed is caught by its failures instead; it is
    /// red either way, and the gate's job is that a lost assembly can never read green.
    /// </remarks>
    internal bool AbortedWithCleanCounters => !Completed && Failed == 0;

    /// <summary>
    /// The target framework the assembly ran under, or <see langword="null"/> when
    /// <see cref="OutputDirectory"/> is not one.
    /// </summary>
    /// <remarks>
    /// A run out of anything but a TFM directory — a RID-scoped <c>dotnet test -r &lt;rid&gt;</c>
    /// leaves <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/&lt;rid&gt;/</c> — is not the run the manifest
    /// describes, and there is no row it could honestly be matched to. Both commands treat that as a
    /// finding rather than guessing (<c>TRN011</c>), instead of dropping it and calling the result
    /// complete.
    /// </remarks>
    internal string? Framework =>
        OutputDirectory is not null && OutputDirectory.StartsWith("net", StringComparison.Ordinal)
            ? OutputDirectory
            : null;

    /// <summary>Whether this file can become a manifest row at all.</summary>
    /// <remarks>
    /// The single answer both <c>check</c> and <c>update</c> use. It was two filters that had to
    /// agree and did not: <c>update</c> screened only a null assembly while the row-builder also
    /// dropped a null framework, so a report in that shape was discarded in silence and the run
    /// recorded as clean.
    /// </remarks>
    internal bool NamesARow => Assembly is not null && Framework is not null;

    /// <summary>How a finding names the assembly this file covers.</summary>
    internal string Subject => Assembly is null ? File : Assembly + " (" + (OutputDirectory ?? "?") + ")";
}

/// <summary>One failed test, as a finding names it.</summary>
/// <param name="Name">The test, with its arguments.</param>
/// <param name="Reason">The first line of its message, or empty when it left none.</param>
internal sealed record FailedTest(string Name, string Reason);

/// <summary>
/// Reads the facts <see cref="TrxReport"/> holds out of a TRX file.
/// </summary>
/// <remarks>
/// <para>Streamed with <see cref="XmlReader"/> rather than loaded into an <c>XDocument</c>. A TRX
/// carries one element per test result, so this repo's largest is several megabytes for a single
/// assembly; the gate reads two dozen of them and needs four attributes out of each.</para>
/// <para>The element order VSTest writes — <c>Results</c>, <c>TestDefinitions</c>, then
/// <c>ResultSummary</c> — means one forward pass sees the assembly before the outcome. Nothing here
/// depends on that order holding; the pass keeps the first <c>codeBase</c> it meets and the last
/// <c>ResultSummary</c> it meets.</para>
/// </remarks>
internal static class TrxReader
{
    /// <summary>What one read produced: a report, or the reason there is none.</summary>
    /// <param name="Report">The reduced file, or null when it could not be read.</param>
    /// <param name="Error">Why it could not be read, or null on success.</param>
    internal sealed record Result(TrxReport? Report, string? Error);

    private static readonly XmlReaderSettings Settings = new()
    {
        // A results file is machine-written, but this tool is a gate: it must not be the component
        // that resolves an external entity or expands one. Both are refused outright.
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreWhitespace = true,
        IgnoreProcessingInstructions = true,
    };

    /// <summary>Reads one TRX file.</summary>
    /// <param name="absolutePath">The file to read.</param>
    /// <param name="displayPath">How findings should name it.</param>
    /// <returns>The report, or the error that stopped it.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Read(string absolutePath, string displayPath)
    {
        ArgumentNullException.ThrowIfNull(absolutePath);
        ArgumentNullException.ThrowIfNull(displayPath);

        string? codeBase = null;
        string? outcome = null;
        int executed = 0;
        int failed = 0;
        var failedTests = new List<FailedTest>();

        // The failed test whose message has not been met yet.
        string? unexplained = null;

        try
        {
            using var reader = XmlReader.Create(absolutePath, Settings);
            while (reader.Read())
            {
                if (reader.NodeType is not XmlNodeType.Element)
                {
                    continue;
                }

                switch (reader.LocalName)
                {
                    case "UnitTestResult":
                        Name(failedTests, unexplained, string.Empty);
                        unexplained = string.Equals(reader.GetAttribute("outcome"), "Failed", StringComparison.Ordinal)
                            ? reader.GetAttribute("testName") ?? "?"
                            : null;
                        break;
                    case "Message" when unexplained is not null:
                        Name(failedTests, unexplained, FirstLine(reader));
                        unexplained = null;
                        break;
                    case "TestMethod":
                        codeBase ??= reader.GetAttribute("codeBase");
                        break;
                    case "ResultSummary":
                        outcome = reader.GetAttribute("outcome");
                        break;
                    case "Counters":
                        executed = Integer(reader.GetAttribute("executed"));
                        failed = Integer(reader.GetAttribute("failed"));
                        break;
                    default:
                        break;
                }
            }
        }
        catch (XmlException ex)
        {
            return new Result(null, Message.UnreadableTrx(displayPath, ex.Message));
        }
        catch (IOException ex)
        {
            return new Result(null, Message.UnreadableTrx(displayPath, ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new Result(null, Message.UnreadableTrx(displayPath, ex.Message));
        }

        Name(failedTests, unexplained, string.Empty);

        if (outcome is null)
        {
            // No ResultSummary at all. Not a crash signature — a crashed run still writes one — so
            // this is either not a TRX or one truncated by whatever killed the writer. Neither can
            // be read as evidence that anything ran.
            return new Result(null, Message.UnreadableTrx(displayPath, "no <ResultSummary> element"));
        }

        return new Result(
            new TrxReport(
                displayPath, outcome, AssemblyName(codeBase), OutputDirectory(codeBase), executed, failed, failedTests),
            null);
    }

    /// <summary>Keeps a failed test, as long as a finding still names it.</summary>
    /// <param name="failedTests">The failed tests so far.</param>
    /// <param name="name">The test, or null when there is none to keep.</param>
    /// <param name="reason">The first line of its message.</param>
    private static void Name(List<FailedTest> failedTests, string? name, string reason)
    {
        if (name is not null && failedTests.Count < TrxReport.NamedFailures)
        {
            failedTests.Add(new FailedTest(name, reason));
        }
    }

    /// <summary>The first line with text on it of the element the reader stands on.</summary>
    /// <param name="reader">
    /// The reader, on the element. It is left inside the element, so the loop goes on from there.
    /// </param>
    /// <returns>The line without the space around it, or empty.</returns>
    private static string FirstLine(XmlReader reader)
    {
        string text = !reader.IsEmptyElement && reader.Read() && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA
            ? reader.Value
            : string.Empty;
        return text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
    }

    /// <summary>The assembly a <c>codeBase</c> names, without its extension.</summary>
    /// <param name="codeBase">The recorded path, or null when no result was reported.</param>
    /// <returns>The assembly name, or null.</returns>
    private static string? AssemblyName(string? codeBase) =>
        codeBase is null ? null : Path.GetFileNameWithoutExtension(codeBase.Replace('\\', '/'));

    /// <summary>
    /// The directory an assembly ran out of, verbatim. Whether that is a target framework is
    /// <see cref="TrxReport.Framework"/>'s business — this keeps what the file said, so a finding
    /// can name it.
    /// </summary>
    /// <param name="codeBase">The recorded path, or null.</param>
    /// <returns>The directory name, or null.</returns>
    private static string? OutputDirectory(string? codeBase) =>
        codeBase is null ? null : Path.GetFileName(Path.GetDirectoryName(codeBase.Replace('\\', '/')));

    /// <summary>A counter attribute, or zero when it is absent or not a number.</summary>
    /// <param name="value">The attribute text.</param>
    /// <returns>The count.</returns>
    private static int Integer(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;
}
