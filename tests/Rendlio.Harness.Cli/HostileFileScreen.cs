using System.Globalization;
using System.Xml;
using Rendlio.Ooxml;

namespace Rendlio.Harness.Cli;

/// <summary>What FS-13 §1.5 step 2's screen concluded about one candidate file.</summary>
internal enum ScreenOutcome
{
    /// <summary>The guarded parse completed under the default limits.</summary>
    Clean,

    /// <summary>
    /// The container is structurally hostile or is not a workbook (FS-12's exit-3 class). Never
    /// admitted, and not a limits-fixture candidate either — a traversal name is refused outright.
    /// </summary>
    Structural,

    /// <summary>
    /// A quantitative limit was breached (FS-12's exit-4 class). Never admitted unannotated; a
    /// candidate for a <c>spec/fixtures/SEC/</c> limits fixture, which is the FS-12 front's call.
    /// </summary>
    LimitTrip,

    /// <summary>A part is not well-formed XML — FS-13 <c>OPEN-12</c>'s documented fallback.</summary>
    Unreadable,

    /// <summary>The bytes could not be read at all: the file is missing or the host refused it.</summary>
    Unavailable,
}

/// <summary>One screen verdict.</summary>
/// <param name="Outcome">What the guarded parse concluded.</param>
/// <param name="Code">
/// The engine warning code the guard raised (<c>W8005</c>, <c>W8013</c>, …), or null when there is
/// none. Recorded as data about what the engine did, never as a harness diagnostic code: the HRN
/// namespace is deliberately outside the engine's ranges (FS-13 §Warning codes) and nothing here
/// turns one into the other.
/// </param>
/// <param name="Detail">One clause naming what was refused, for the intake summary.</param>
internal sealed record ScreenResult(ScreenOutcome Outcome, string? Code, string Detail)
{
    /// <summary>Whether step 2 lets this file through.</summary>
    internal bool Admissible => Outcome == ScreenOutcome.Clean;
}

/// <summary>
/// FS-13 §1.5 step 2 — "run <c>Rendlio.Ooxml</c> guarded parse with default limits".
/// </summary>
/// <remarks>
/// <para><strong>The engine's own guards, not a second copy of them.</strong> The screen opens the
/// candidate through <see cref="GuardedPackage"/> under <see cref="ResourceLimits.Defaults"/>,
/// inflates every part under the FS-12 §3.1 step 5 counters, and drives every XML part through
/// <see cref="GuardedXml"/>. A screen with limits of its own would admit files the engine then
/// refuses, and refuse files the engine reads — and RENDLIO005 exists precisely so that a second
/// OOXML reader cannot be written. There is one reader; this calls it.</para>
/// <para><strong>Which reference this is, and which it is not.</strong> FS-13 §3 step 4 already has
/// the harness loading workbooks in-process through <c>Rendlio.Ooxml</c> for the chart and CF probe
/// regions, so the edge to that library is the FS's own. What stays out, for good, is the Excel-rig
/// cluster: no COM, no <c>Rendlio.Harness.OracleRunner</c>, no Excel specifics (see this project's
/// csproj).</para>
/// <para><strong>Why the whole package and not the header.</strong> Half the FS-12 threat table is
/// invisible until the bytes move: a ratio bomb, a per-entry bomb and the run-wide total are counted
/// while inflating, and a prohibited DOCTYPE is found by the XML reader. A screen that stopped at
/// the central directory would pass every one of them, and the corpus would carry a file that fails
/// the nightly run for a reason intake was supposed to have found. The cost is bounded by the same
/// limits the engine runs under, which is the point.</para>
/// <para><strong>The one clock in a harness run.</strong> <see cref="ResourceGovernor"/> measures
/// FS-12 §8's wall-clock deadline, so the screen is not the pure function the rest of this project
/// is. That is what "default limits" means — the deadline is one of them — and the verdict it can
/// produce is recorded like any other, under <see cref="ScreenOutcome.LimitTrip"/> with the code the
/// engine raised, rather than silently.</para>
/// </remarks>
internal static class HostileFileScreen
{
    /// <summary>Part-name suffixes read as XML, ASCII case-insensitively (ECMA-376 Part 2).</summary>
    private static readonly string[] XmlSuffixes = [".xml", ".rels"];

    /// <summary>Screens one candidate workbook.</summary>
    /// <param name="workbookPath">Absolute path of the file.</param>
    /// <returns>The verdict.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workbookPath"/> is null.</exception>
    internal static ScreenResult Run(string workbookPath)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);

        if (!File.Exists(workbookPath))
        {
            return new ScreenResult(ScreenOutcome.Unavailable, null, "the file is not there");
        }

        // The part the reader is on, so an OPEN-12 rejection can name it: XmlException is raised
        // inside the loop and the catch that reports it is outside.
        string? reading = null;

        try
        {
            using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
            using var package = GuardedPackage.Open(workbookPath, governor);

            foreach (OpcPart part in package.Parts)
            {
                using MemoryStream content = package.OpenPart(part);
                if (!IsXmlPart(part.Name))
                {
                    continue;
                }

                reading = part.Name;
                using XmlReader reader = GuardedXml.CreateReader(content, governor, part.Name);
                while (reader.Read())
                {
                    // Driven to the end for its side effects: the depth counter, the string-length
                    // cap and the DOCTYPE refusal all live in the read loop (FS-12 §4).
                }
            }

            return new ScreenResult(
                ScreenOutcome.Clean,
                null,
                "guarded parse clean over " + Parts(package.Parts.Count) + " under default limits");
        }
        catch (ResourceLimitException ex)
        {
            return new ScreenResult(ScreenOutcome.LimitTrip, ex.Fault.Code, Detail(ex));
        }
        catch (InvalidContainerException ex)
        {
            return new ScreenResult(ScreenOutcome.Structural, ex.Fault.Code, Detail(ex));
        }
        catch (XmlException ex)
        {
            // FS-13 OPEN-12's documented fallback. §1.5 step 2 names the guarded parse and its
            // limits, and says nothing about a part that is simply not well-formed. Not admitted:
            // the engine answers this input with invalid-input (FS-01 §1.4, exit 3), so a corpus
            // carrying it would score C-RENDER-FAIL on every run for ever — a permanent CRITICAL
            // attributed to the engine rather than to the file.
            return new ScreenResult(ScreenOutcome.Unreadable, null, Unreadable(reading, ex));
        }
        catch (IOException ex)
        {
            return new ScreenResult(ScreenOutcome.Unavailable, null, "cannot be read — " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ScreenResult(ScreenOutcome.Unavailable, null, "cannot be read — " + ex.Message);
        }
    }

    /// <summary>
    /// The recommendation a limit-tripping candidate carries into the intake summary.
    /// </summary>
    /// <param name="code">The engine warning code the guard raised.</param>
    /// <returns>One sentence, addressed to the FS-12 front.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is null.</exception>
    /// <remarks>
    /// A recommendation and not an action. FS-13 §1.5 step 2 offers two fates for a limit-tripper —
    /// rejected, or "deliberately kept as a limits fixture under <c>spec/fixtures/SEC/</c>" — and
    /// which one it gets is FS-12's call: a SEC fixture is an FS-12 §Fixtures row, a
    /// <c>spec/excel-verdicts.json</c> row and a README, none of which intake is entitled to author.
    /// What intake owes is that the choice is made rather than defaulted, which is why the file is
    /// never admitted in the meantime.
    /// </remarks>
    internal static string SecFixtureRecommendation(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        return "trips " + code + " under default limits: refuse it, or take it to the FS-12 front as a"
            + " candidate spec/fixtures/SEC/ limits fixture. Never admitted unannotated (FS-13 §1.5"
            + " step 2).";
    }

    /// <summary>
    /// OPEN-12's rejection detail, naming the part the reader was on — the FS row says the rejection
    /// names the part, and it is the half of the message an operator can act on.
    /// </summary>
    /// <remarks>
    /// <c>XmlException.Message</c> carries a line and a position and nothing else, and a corpus
    /// workbook has tens of parts, so "line 1, position 112" without a part name locates nothing. The
    /// name is recorded before the reader is built and neither <c>GuardedPackage.Open</c> nor
    /// <c>OpenPart</c> parses XML, so the unnamed arm is unreachable from this method as it stands;
    /// it is kept so that a throw arriving from anywhere else says "a part" rather than naming the
    /// last part that happened to read cleanly.
    /// </remarks>
    private static string Unreadable(string? partName, XmlException fault) =>
        (partName is null ? "a part" : "part '" + partName + "'")
            + " is not well-formed XML — " + fault.Message + " (FS-13 OPEN-12)";

    /// <summary>
    /// A guard's message without the code it already carries, since the code travels in
    /// <see cref="ScreenResult.Code"/> and the intake summary writes it itself.
    /// </summary>
    /// <remarks>
    /// <c>GuardFault.Format</c> puts <c>"{code}: "</c> in front of every message, so a summary line
    /// built from both reads "W8005: W8005: Invalid OPC part name …". Stripped rather than left off
    /// the line, because the structured field is what a consumer of the report keys on and the code
    /// has to be in exactly one of the two places.
    /// </remarks>
    private static string Detail(ContainerGuardException fault)
    {
        string prefix = fault.Fault.Code + ": ";
        return fault.Message.StartsWith(prefix, StringComparison.Ordinal)
            ? fault.Message[prefix.Length..]
            : fault.Message;
    }

    private static bool IsXmlPart(string partName) =>
        XmlSuffixes.Any(suffix => partName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    private static string Parts(int count) =>
        count == 1 ? "1 part" : count.ToString(CultureInfo.InvariantCulture) + " parts";
}
