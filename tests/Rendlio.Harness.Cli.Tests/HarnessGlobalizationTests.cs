using System.Text;
using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §3 step 5a's first rule — "normalise: Unicode NFC" — does something in a real
/// <c>harness score</c> run.
/// </summary>
/// <remarks>
/// <para><strong>Why this needs its own suite.</strong> The normalisation lives in
/// <c>tests/Rendlio.Harness.Pipeline</c>, and <c>InvariantGlobalization</c> "only takes effect for
/// executables" (<c>Directory.Build.props</c>) — so the library the code is in cannot carry the
/// setting that decides whether the code works. Two hosts run it: this repo's step-5 suites, whose
/// project opts out, and the <c>harness</c> binary FS-13 §7 gives "Steps 1-6" to, whose project has
/// to opt out separately. Nothing about the first tells you anything about the second, which is the
/// trap: measured 2026-11-21, with the binary's opt-out missing every step-5 test was green while
/// <c>harness.runtimeconfig.json</c> carried <c>System.Globalization.Invariant: true</c>.</para>
/// <para><strong>What being invariant would cost.</strong> <see cref="string.Normalize()"/> returns
/// its input unchanged and <see cref="string.IsNormalized()"/> answers true for everything, so a
/// decomposed <c>e</c>+U+0301 in one document and a composed U+00E9 in the other stay two different
/// tokens. FS-13 §3 step 5c classifies that as <c>C-TEXT-MISSING</c> and <c>C-TEXT-EXTRA</c> — two
/// CRITICALs, band D, over a word both documents spell the same way.</para>
/// <para>Asserted from this suite for <c>PdfReaderReachabilityTests</c>' reason: it reaches the tool
/// through the tool's own <c>ProjectReference</c>, so a claim about what the binary's graph and
/// configuration do has to be made from inside them. <c>oracle-runner</c> is deliberately not
/// covered — it references the same library but runs FS-13 §2.2's export, reaching no §3 step code,
/// so ICU would be a cost with nothing behind it.</para>
/// </remarks>
public sealed class HarnessGlobalizationTests
{
    /// <summary>The project whose runtimeconfig decides it, relative to the repo root.</summary>
    private const string Project = "tests/Rendlio.Harness.Cli/Rendlio.Harness.Cli.csproj";

    /// <summary>The opt-out, as MSBuild spells it.</summary>
    private const string OptOut = "<InvariantGlobalization>false</InvariantGlobalization>";

    /// <summary>
    /// The <c>harness</c> project opts out of globalization-invariant mode.
    /// </summary>
    /// <remarks>
    /// Read off the project file rather than off a built <c>runtimeconfig.json</c>, because the
    /// output path is a function of the configuration and the platform and this claim is not: the
    /// line either is in the committed project or it is not. Deleting it is what this row exists to
    /// catch, and a deletion reddens here whatever the build wrote.
    /// </remarks>
    [Fact]
    public void The_harness_binary_opts_out_of_invariant_globalization()
    {
        string csproj = File.ReadAllText(Path.Combine(HarnessRepoPaths.Root, Project));

        // Self-check: a renamed or moved project would otherwise make the assertion below read an
        // empty string and pass over nothing.
        csproj.ShouldContain("<AssemblyName>harness</AssemblyName>");

        csproj.ShouldContain(
            OptOut,
            customMessage: Project + " must keep " + OptOut + ". Without it the binary FS-13 §7 gives "
                + "\"Steps 1-6\" to runs step 5a's NFC as a no-op, and two documents that spell a word "
                + "identically score two CRITICALs. The step-5 suites cannot see it: their own host "
                + "opts out.");
    }

    /// <summary>
    /// NFC composes in the host this suite runs in, so the opt-out above is a claim about something
    /// real.
    /// </summary>
    /// <remarks>
    /// The row above pins a line of XML; this one pins what that line buys, and the two fail for
    /// different reasons. A runtime whose ICU could not compose would leave the first green and this
    /// one red — which is the honest outcome on a machine with no ICU at all, and a fact about the
    /// machine rather than about the tree.
    /// </remarks>
    [Fact]
    public void Nfc_composes_in_this_host()
    {
        // "e" + U+0301 COMBINING ACUTE, written as escapes: the two literals differ by a
        // combining mark that is invisible in a diff, and an editor that normalised this file
        // would silently make the assertion below compare a string with itself.
        const string Decomposed = "e\u0301";
        const string Composed = "\u00e9";

        Decomposed.Normalize(NormalizationForm.FormC).ShouldBe(Composed);
        Decomposed.IsNormalized(NormalizationForm.FormC).ShouldBeFalse(
            "under invariant globalization IsNormalized answers true for every string, which is the "
                + "shape this whole check exists to rule out");
    }

    /// <summary>
    /// The built <c>harness.runtimeconfig.json</c>, where this suite can find it, says the same.
    /// </summary>
    /// <remarks>
    /// The end of the chain the other two rows argue about: the project property, then what MSBuild
    /// wrote from it. This suite's output directory holds the tool's own runtimeconfig because it
    /// references the tool, so the file is read where it lands rather than by guessing a
    /// configuration-shaped path. Skipped rather than failed when it is absent — its absence is a
    /// statement about a build layout, and the committed property above is the durable claim.
    /// </remarks>
    [Fact]
    public void The_built_runtimeconfig_carries_the_opt_out()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "harness.runtimeconfig.json");
        if (!File.Exists(path))
        {
            return;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));

        if (!document.RootElement.GetProperty("runtimeOptions").TryGetProperty("configProperties", out JsonElement properties)
            || !properties.TryGetProperty("System.Globalization.Invariant", out JsonElement invariant))
        {
            return;
        }

        invariant.GetBoolean().ShouldBeFalse(
            "harness.runtimeconfig.json is what the runtime reads; " + Project + " sets the property "
                + "it is written from.");
    }
}
