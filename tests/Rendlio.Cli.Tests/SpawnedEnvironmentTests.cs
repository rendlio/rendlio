using Rendlio.Licensing;

namespace Rendlio.Cli.Tests;

/// <summary>
/// What a spawned row inherits from the shell that started the test host, and what
/// <see cref="CliBinary"/> takes away from it before the child runs.
/// </summary>
/// <remarks>
/// <para>
/// FS-00 §2 makes <c>RENDLIO_*</c> a family contract — a name under that prefix means the same
/// thing in every Rendlio binary — so every variable in it is something the CLI under test may
/// read. A developer with, say, <c>RENDLIO_TIMEOUT</c> exported would get exit 3 out of rows that
/// have nothing to do with timeouts: a suite reporting on a shell rather than on a contract. The conformance suite's <c>CliUnderTest</c> strips the same
/// family for the same reason.
/// </para>
/// <para>
/// The rows below cannot export a variable to make the point. <c>Environment.SetEnvironmentVariable</c>
/// sets it for every test sharing this process — the trap <c>CliRun</c>'s own remarks describe for
/// <c>RENDLIO_SANDBOX</c> — so they hand it to <see cref="CliBinary.Spawn"/> through its
/// <c>inherited</c> parameter instead, which puts it exactly where an exported one would be: in the
/// child's environment, before the scrub.
/// </para>
/// </remarks>
public sealed class SpawnedEnvironmentTests
{
    /// <summary>FS-12 §5's timeout override, spelled as <c>DiagnoseCommandTests</c> spells it.</summary>
    private const string TimeoutVariable = "RENDLIO_TIMEOUT";

    /// <summary>
    /// One invocation that reads the FS-10 §7 variables and the FS-12 §5 overrides and touches nothing on disk:
    /// the input is not there, so whichever of the three diagnostics it ends at, no document is
    /// written. The same command line as <c>CliProcessContractTests</c>' convert row, for that
    /// reason.
    /// </summary>
    private static readonly string[] Invocation =
        ["sheets", CliGrammar.Convert, "in.xlsx", CliGrammar.ShortOutputOption, "out.pdf"];

    /// <summary>
    /// A licence path that is not there. Any value would serve — FS-15 §4 records that no licence
    /// this build trusts has ever been minted, so every one of them lands
    /// <see cref="LicenseOutcomeKind.Invalid"/> — and a path under the repo that cannot exist keeps
    /// the row independent of whatever is on the box running it.
    /// </summary>
    private static readonly string MissingLicence =
        Path.Combine(CliTestPaths.Root, "no", "such", "Rendlio.Sheets.license");

    /// <summary>
    /// The invocation with nothing exported: the answer every row here has to match. Spawned once,
    /// because two rows ask for it.
    /// </summary>
    private static readonly Lazy<BinaryRun> CleanRun = new(() => CliBinary.Spawn(Invocation));

    /// <summary>
    /// A variable of the family, a value, and a fragment of what the child prints when it reads
    /// that value. Two, from opposite halves of the CLI on purpose: an FS-10 §7 variable the option
    /// before the input is opened, and an FS-12 §5 override the option reader parses.
    /// </summary>
    public static TheoryData<string, string, string> Variables { get; } = new()
    {
        { LicenseProbe.EnvironmentVariable, MissingLicence, "[W9002]" },
        { TimeoutVariable, "abc", "RENDLIO_TIMEOUT is set to 'abc'" },
    };

    [Theory]
    [MemberData(nameof(Variables))]
    public void An_exported_engine_variable_does_not_reach_a_spawned_row(
        string variable,
        string value,
        string marker)
    {
        // First, that the value is not inert: handed to the child the ordinary way it changes what
        // the child prints. Without this half, the assertion after it would pass for a variable the
        // CLI ignores — a row that pins nothing and reads as though it pins the contract.
        BinaryRun named = CliBinary.Spawn(Invocation, Requested(variable, value));

        named.Diagnostics.ShouldContain(
            marker,
            Case.Sensitive,
            $"'{variable}' no longer changes this invocation, so this row can no longer show "
            + "whether a child inherited it. Pick a variable and value that do.");

        BinaryRun exported = CliBinary.Spawn(Invocation, inherited: Exported(variable, value));

        exported.Diagnostics.ShouldBe(
            CleanRun.Value.Diagnostics,
            $"a shell with '{variable}' exported changed what this row saw. Every RENDLIO_* "
            + "variable is one the CLI may read, and a spawned row has to answer for the binary "
            + "rather than for the machine it ran on — CliBinary removes the family from the child "
            + "for that reason.");

        exported.ExitCode.ShouldBe(
            CleanRun.Value.ExitCode,
            $"'{variable}' exported changed the exit code, which is what a pipeline reads.");
    }

    [Fact]
    public void A_row_that_sets_one_outranks_the_shell_that_started_the_host()
    {
        // The scrub sits between the two, so the row's value survives it and the shell's does not.
        // Moved after the caller's dictionary it would take both, and every row that names its own
        // variable would quietly become a row that names none — still green wherever the default
        // happens to give the same answer.
        BinaryRun run = CliBinary.Spawn(
            Invocation,
            Requested(TimeoutVariable, "abc"),
            inherited: Exported(TimeoutVariable, "45"));

        run.Diagnostics.ShouldContain(
            "RENDLIO_TIMEOUT is set to 'abc'",
            Case.Sensitive,
            "the row asked for 'abc' and the shell for '45'; the child read neither, so the row's "
            + "own variable was removed along with the inherited one.");
    }

    [Fact]
    public void A_lower_cased_engine_variable_goes_with_the_family()
    {
        // The scrub matches case-insensitively where CliUnderTest's otherwise identical filter
        // matches Ordinal, and this is the row that answers for the difference. A Windows
        // environment block is case-insensitive, so a lower-cased name exported there IS the
        // variable the child reads; on Unix it is a different name no Rendlio binary reads. Which
        // of the two this box is, is not assumed — it is measured, by handing the child the
        // lower-cased name the ordinary way and seeing whether it answers to it.
        string lowerCased = LicenseProbe.EnvironmentVariable.ToLowerInvariant();

        BinaryRun named = CliBinary.Spawn(Invocation, Requested(lowerCased, MissingLicence));
        bool readByThisPlatform = named.Diagnostics.Contains("[W9002]", StringComparison.Ordinal);

        BinaryRun exported = CliBinary.Spawn(Invocation, inherited: Exported(lowerCased, MissingLicence));

        exported.Diagnostics.ShouldBe(
            CleanRun.Value.Diagnostics,
            readByThisPlatform
                ? $"the child answered to '{lowerCased}' when this row handed it over, so on this "
                  + $"platform it is '{LicenseProbe.EnvironmentVariable}' and an inherited one has "
                  + "to leave with the rest of the family. A case-sensitive prefix filter matches "
                  + "the upper-cased spelling only and leaves this one in the child."
                : $"'{lowerCased}' is a name this platform's binary does not read, so nothing done "
                  + "with it may change what this row sees — and the scrub removing it anyway is "
                  + "what keeps the two platforms answering alike.");

        exported.ExitCode.ShouldBe(
            CleanRun.Value.ExitCode,
            $"'{lowerCased}' exported changed the exit code, which is what a pipeline reads.");
    }

    /// <summary>A one-variable environment for a row that names its own value.</summary>
    /// <param name="variable">The name.</param>
    /// <param name="value">The value.</param>
    /// <returns>The environment to pass as the caller's own.</returns>
    private static Dictionary<string, string?> Requested(string variable, string value) =>
        new(StringComparer.Ordinal) { [variable] = value };

    /// <summary>The same one variable, as the shell that started this host would have left it.</summary>
    /// <param name="variable">The name.</param>
    /// <param name="value">The value.</param>
    /// <returns>The environment to pass as inherited.</returns>
    private static Dictionary<string, string> Exported(string variable, string value) =>
        new(StringComparer.Ordinal) { [variable] = value };
}
