using System.Globalization;

namespace Rendlio.Playground.Worker.Cli;

/// <summary>
/// The argument vectors FS-16 §5 step 3 produces — and the only ones this worker ever produces.
/// </summary>
/// <remarks>
/// <para>These are rows C1, C2 and C4 of the CLI conformance matrix
/// (<c>apps/cli-conformance/CONFORMANCE.md</c> §1), which is the executable definition of this seam:
/// the same vectors are spelled there in <c>Invocations.cs</c> and executed against both the stub and
/// the real CLI. <b>Byte-exact</b> is not a figure of speech — swap day is proven by replacing one
/// binary in the image and re-running that suite, so a flag added, reordered or reworded here without
/// a matching FS-16 amendment breaks the proof.</para>
/// <para>Row C3 (thumbnails) is absent on purpose: step 5 is B2-05, and a vector nothing calls would
/// be a contract nothing checks.</para>
/// <para>Every value is a separate element. Nothing is quoted, escaped or joined into a command line
/// — <see cref="System.Diagnostics.ProcessStartInfo.ArgumentList"/> hands the vector to the OS as-is,
/// so a path containing a space or a quote is passed through rather than re-parsed.</para>
/// </remarks>
internal static class CliInvocation
{
    /// <summary>The FS-16 §5 step 3 <c>--timeout</c>: the engine's own wall-clock budget.</summary>
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The FS-16 §5 step 3 <c>--max-memory</c>, in megabytes: 3072, inside the container's 4 GiB.
    /// </summary>
    internal const int MaxMemoryMegabytes = 3072;

    /// <summary>The <c>convert</c> verb (FS-10 §2).</summary>
    internal const string ConvertVerb = "convert";

    /// <summary>The <c>diagnose</c> verb (FS-10 §3).</summary>
    internal const string DiagnoseVerb = "diagnose";

    /// <summary>The document a convert job writes.</summary>
    /// <remarks>
    /// Named from the mode and never from the input blob — see
    /// <see cref="Jobs.JobMessage.InputFileName"/>. <c>--format pdfa</c> changes the container's
    /// conformance level, not its extension, so a PDF/A job writes the same <c>out.pdf</c>.
    /// </remarks>
    internal const string OutputFileName = "out.pdf";

    /// <summary>The compatibility report both verbs write.</summary>
    internal const string ReportFileName = "report.json";

    /// <summary>
    /// Row C1/C2 — every convert job:
    /// <c>convert {in} -o {out} --deterministic --timeout 60 --max-memory 3072 --report {report}</c>,
    /// plus <c>--format pdfa</c> when the job asked for it.
    /// </summary>
    /// <param name="input">The downloaded workbook.</param>
    /// <param name="output">Where the document goes.</param>
    /// <param name="report">Where the compatibility report goes.</param>
    /// <param name="pdfa">
    /// Whether <c>options.pdfa</c> was set. FS-16 §5 step 3 and CONFORMANCE.md row C2 are explicit
    /// that this is <c>--format pdfa</c> appended to C1 — <b>there is no <c>--pdfa</c> flag.</b>
    /// </param>
    /// <param name="timeout">
    /// The <c>--timeout</c> value. <see cref="DefaultTimeout"/> in every deployed path; CONFORMANCE.md
    /// row T9 is the same vector with a shorter one, which is how the FS-16 §5 step 4 <c>W8109</c>
    /// discriminator is exercised without a minute-long test (see <see cref="WorkerSettings.CliTimeout"/>).
    /// </param>
    /// <returns>The argument vector.</returns>
    /// <exception cref="ArgumentNullException">Any path is <see langword="null"/>.</exception>
    internal static string[] Convert(string input, string output, string report, bool pdfa, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(report);

        string[] c1 =
        [
            ConvertVerb, input, "-o", output,
            "--deterministic",
            "--timeout", Seconds(timeout),
            "--max-memory", MaxMemoryMegabytes.ToString(CultureInfo.InvariantCulture),
            "--report", report,
        ];

        return pdfa ? [.. c1, "--format", "pdfa"] : c1;
    }

    /// <summary>
    /// Row C4 — diagnose jobs: <c>diagnose {in} --report {report}</c>.
    /// </summary>
    /// <remarks>
    /// No <c>-o</c>, and that is a contract rather than an omission: FS-10 §3 says diagnose never
    /// writes a document, and the stub refuses the flag with exit 3 (CONFORMANCE.md row T13). No
    /// <c>--timeout</c> or <c>--max-memory</c> either — FS-16 §5 quotes this line in full, and the
    /// worker's own hard kill is still the backstop.
    /// </remarks>
    /// <param name="input">The downloaded workbook.</param>
    /// <param name="report">Where the compatibility report goes.</param>
    /// <returns>The argument vector.</returns>
    /// <exception cref="ArgumentNullException">Either path is <see langword="null"/>.</exception>
    internal static string[] Diagnose(string input, string report)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(report);

        return [DiagnoseVerb, input, "--report", report];
    }

    private static string Seconds(TimeSpan value) =>
        ((int)value.TotalSeconds).ToString(CultureInfo.InvariantCulture);
}
