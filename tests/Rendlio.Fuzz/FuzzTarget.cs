using System.Globalization;
using Rendlio.Ooxml;

namespace Rendlio.Fuzz;

/// <summary>
/// One row of the FS-12 §14.1 target table, bound to the engine code path it drives and to the
/// set of exceptions that path is allowed to raise.
/// </summary>
/// <remarks>
/// <para>A target's contract is <em>not</em> "does not throw". The guards refuse hostile input by
/// throwing, and that refusal is the specified behaviour (FS-12 §1.4, §5). The contract is
/// "throws nothing the FS does not declare": each target names its own tolerated exception types,
/// everything else escapes and AFL records a crash. Widening a target's declared set narrows what
/// the fuzzer can find, so it is a review decision, not an implementation detail.</para>
/// <para>The declared set is deliberately stated per target rather than shared: the ZIP walk
/// parses no XML, so an <see cref="System.Xml.XmlException"/> out of <c>OoxmlPackage</c> is a
/// finding even though it is ordinary behaviour for the part-bytes targets.</para>
/// </remarks>
internal sealed class FuzzTarget
{
    private readonly Action<Stream, ResourceLimits> _exercise;
    private readonly Func<Exception, bool> _isDeclaredRefusal;

    /// <summary>Creates a target.</summary>
    /// <param name="name">The harness/AFL name — see <see cref="Name"/>.</param>
    /// <param name="specName">The FS-12 §14.1 row this implements — see <see cref="SpecName"/>.</param>
    /// <param name="summary">One line for <c>--list</c>.</param>
    /// <param name="exercise">Feeds the input to the real code path, reading it to completion.</param>
    /// <param name="isDeclaredRefusal">Whether an exception is a refusal the FS declares.</param>
    internal FuzzTarget(
        string name,
        string specName,
        string summary,
        Action<Stream, ResourceLimits> exercise,
        Func<Exception, bool> isDeclaredRefusal)
    {
        Name = name;
        SpecName = specName;
        Summary = summary;
        _exercise = exercise;
        _isDeclaredRefusal = isDeclaredRefusal;
    }

    /// <summary>
    /// The name on the command line, in <c>.github/workflows/fuzz-nightly.yml</c>'s matrix, and on
    /// the seed directory <c>spec/fuzz-seeds/&lt;Name&gt;/</c>. All three must agree exactly; the
    /// workflow passes its matrix value through verbatim.
    /// </summary>
    internal string Name { get; }

    /// <summary>The FS-12 §14.1 target name (<c>fuzz-zip</c>, <c>fuzz-xml-workbook</c>, …).</summary>
    internal string SpecName { get; }

    /// <summary>What the target drives, for <c>--list</c>.</summary>
    internal string Summary { get; }

    /// <summary>
    /// Whether this target declares <paramref name="ex"/> — the predicate <see cref="Run"/> absorbs
    /// on, exposed so a target's declared set is assertable rather than only observable.
    /// </summary>
    /// <remarks>
    /// A declared set can otherwise only be probed through an input that reaches it, and for a
    /// target whose set is EMPTY there is no such input by construction — the whole claim is that
    /// nothing is absorbed. <c>NumberFormatParserTargetTests</c> is where that matters: FS-02
    /// answers hostile input by returning, so <c>fuzz-numfmt</c> declares nothing, and without this
    /// the difference between "declares nothing" and "declares something no seed happens to reach"
    /// is invisible to the suite.
    /// </remarks>
    /// <param name="ex">The exception to classify.</param>
    /// <returns>Whether the FS declares it for this target.</returns>
    internal bool Declares(Exception ex) => _isDeclaredRefusal(ex);

    /// <summary>
    /// Runs one fuzzing iteration. Declared refusals return normally; anything else propagates,
    /// which is how AFL is told the input crashed.
    /// </summary>
    /// <param name="input">The input bytes; the caller keeps ownership.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    internal void Run(Stream input, ResourceLimits limits)
    {
        using MemoryStream buffered = Buffer(input);
        try
        {
            _exercise(buffered, limits);
        }
        catch (Exception ex) when (_isDeclaredRefusal(ex))
        {
        }
    }

    /// <summary>
    /// Runs one input once and describes the outcome, for the reproduction command
    /// (<c>dotnet Rendlio.Fuzz.dll &lt;Target&gt; &lt;file&gt;</c>). An undeclared exception is
    /// deliberately left to propagate out of the process: the runtime's own unhandled-exception
    /// trace is the managed stack the nightly triage step captures.
    /// </summary>
    /// <param name="input">The input bytes; the caller keeps ownership.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    /// <returns>A one-line outcome for stdout.</returns>
    internal string Replay(Stream input, ResourceLimits limits)
    {
        using MemoryStream buffered = Buffer(input);

        // Read before the call: the XML guard owns and closes the stream it is handed
        // (XmlReaderSettings.CloseInput, FS-12 §4), so Length is gone by the time it returns.
        long length = buffered.Length;

        try
        {
            _exercise(buffered, limits);
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}: completed — {1} input byte(s), no refusal.",
                Name,
                length);
        }
        catch (Exception ex) when (_isDeclaredRefusal(ex))
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}: refused as declared — {1}: {2}",
                Name,
                ex.GetType().Name,
                ex.Message);
        }
    }

    /// <summary>
    /// Copies the input into memory. Both guarded entry points need a seekable stream — the ZIP
    /// walk reads by central-directory offset (FS-12 §3.1 step 6) and the XML guard rewinds to
    /// the prolog to tell W8009 from FS-01's W1004 (§4.1) — and AFL delivers its input on stdin,
    /// which seeks nowhere. Without the copy the DOCTYPE classification path would be dead code
    /// under the fuzzer, which is exactly the path the XXE seed exists to reach.
    /// </summary>
    /// <param name="input">The input stream.</param>
    /// <returns>A rewound, seekable copy.</returns>
    private static MemoryStream Buffer(Stream input)
    {
        var buffered = new MemoryStream();
        try
        {
            input.CopyTo(buffered);
            buffered.Position = 0;
            return buffered;
        }
        catch
        {
            buffered.Dispose();
            throw;
        }
    }
}
