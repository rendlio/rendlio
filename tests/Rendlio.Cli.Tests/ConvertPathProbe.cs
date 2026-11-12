namespace Rendlio.Cli.Tests;

/// <summary>
/// Whether this build's <c>convert</c> path writes a document — the one fact every <b>pending</b> row
/// in the CLI fixture READMEs rests on — measured on the binary rather than inferred from the tree.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a run and not a census.</b> The four pending-row guards (<c>CliExitCodeLadderTests</c>,
/// <c>CliStdinStdoutFixtureTests</c>, <c>ConvertDeterminismLimitsTests</c>,
/// <c>CliPagesFixtureTests</c>) used to sweep <c>src/Rendlio.Layout</c> for a type implementing
/// <c>ILayoutEngine</c> and <c>src/Rendlio.Render.Pdf</c> for one implementing <c>IPdfEmitter</c>.
/// The first sweep went stale the day FS-03 §6's pagination landed (RE-616):
/// <c>Rendlio.Layout.LayoutEngine</c> implements the seam — §4–§6 over every sheet and §12's layer 1
/// on every page — while nothing under <c>src/Rendlio.Cli</c> or <c>src/Rendlio.Engine</c> composes
/// it, so <c>convert</c> still writes nothing and every pending row stayed pending. A census of a
/// source directory answers "does a stage exist somewhere in the tree"; the rows ask "does
/// <c>convert</c> produce a document". The two had come apart once before, when the PNG rasteriser
/// landed against <c>PNG/cli-pages</c>'s guard without moving a row, and that guard's own remark
/// records the repair as a narrowing of the census. Narrowing it again would only move the next
/// collision to whichever directory the composition lands in.
/// </para>
/// <para>
/// <b>What it measures.</b> <c>sheets convert</c> is run in process over a workbook this engine
/// accepts, and what comes back is read: FS-10 §4 row 3's exit code, FS-10 §2's "not available in
/// this build" wording, and no file at the destination. That is the same observation
/// <c>CliExitCodeLadderTests.An_accepted_input_still_refuses_because_this_build_writes_no_document</c>
/// makes; here it is the predicate. It flips on exactly the change that makes a pending row
/// assertable — the convert path writing a document — whichever project the composition lands in and
/// whatever its types are called, and a file landing in a directory cannot move it.
/// </para>
/// <para>
/// <b>The consequence to know.</b> A stage landing without being wired — this one, or an
/// <c>IPdfEmitter</c> implementation — no longer reds the guards, because it changes nothing about
/// the rows. The READMEs therefore ground their pending status in the refusal, and name the stages
/// only as the reason for it as of the revision that wrote them. A refusal of an accepted workbook
/// for some <em>other</em> reason also reads as <see langword="false"/> here, deliberately: it is a
/// change to the convert path the pending rows' authors have to read too.
/// </para>
/// </remarks>
internal static class ConvertPathProbe
{
    /// <summary>FS-10 §4 row 3 — where FS-10 §2's not-in-this-build refusal lands.</summary>
    private const int InvalidInput = 3;

    /// <summary>FS-10 §2's wording for a surface a build does not carry.</summary>
    private const string NotInThisBuild = "not available in this build";

    /// <summary>
    /// A workbook this engine accepts — the one the exit-code ladder's own in-process row converts
    /// for the same purpose.
    /// </summary>
    private const string AcceptedWorkbook = "PARSE/workbook-sheets";

    /// <summary>
    /// <see langword="true"/> while <c>convert</c> reads and accepts a workbook and then refuses with
    /// FS-10 §2's wording and writes nothing; <see langword="false"/> the day it produces a document,
    /// or refuses an accepted workbook for any other reason.
    /// </summary>
    /// <returns>Whether the convert path still writes no document.</returns>
    internal static bool ConvertWritesNoDocument()
    {
        // A directory of its own, so "wrote nothing" is a statement about an empty directory and
        // not about one name somebody remembered to check — the ladder's LadderOutput, in one method.
        string directory = Directory.CreateTempSubdirectory("rendlio-pending-").FullName;
        try
        {
            string output = Path.Combine(directory, "out.pdf");
            var run = CliRun.Of(
                "sheets",
                CliGrammar.Convert,
                CliTestPaths.FixtureInput(AcceptedWorkbook),
                CliGrammar.ShortOutputOption,
                output);

            return run.ExitCode == InvalidInput
                && run.Diagnostics.Contains(NotInThisBuild, StringComparison.Ordinal)
                && !File.Exists(output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
