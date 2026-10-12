using System.Globalization;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The paragraph CONFORMANCE.md §2 calls "Stub sandbox/limit fidelity notes (T8/T14 surface,
/// written down so no deviation is silent)", executed. Nothing else in the repo reads it.
/// </summary>
/// <remarks>
/// <para>The paragraph makes three claims about the binary that no §2 row reaches: the forced
/// exit-4 path's W8110 message is the FS-12 §14 byte template with the cap taken from
/// <c>--max-memory</c>; the "simulated" marker stays on stderr and out of the report; and under
/// <c>RENDLIO_SANDBOX=1</c> both <c>--fonts-dir</c> and <c>--use-system-fonts</c> are refused with
/// the W8112 wording and exit 3. Row T8 asserts only <c>status</c>, and T14 only that the
/// acknowledgement line appears — so today every one of those sentences could stop being true
/// with the whole repo still green, and the next reader would take the paragraph at its word.
/// "Written down so no deviation is silent" is the claim; a test is what makes it one.</para>
/// <para>Stub-only, so each row carries <see cref="StubOnlyFactAttribute"/> or
/// <see cref="StubOnlyTheoryAttribute"/> and skips against the real CLI with §2's own paragraph as
/// the named reason, rather than passing vacuously. The in-body guards stay as the backstop for a
/// row that forgets the attribute: the hook row through <see cref="CliUnderTest.StubOnlyHook"/>, the
/// behaviour rows through <see cref="CliUnderTest.RequireStubBinary"/>. FS-12 §16 is the real
/// CLI's authority for the same ground, via the engine's own SEC-sandbox-options fixture, and
/// whether it spends exit 3 or a warning there is the engine's call to make — not something this
/// seam should pre-empt.</para>
/// <para>Every stderr assertion is an ASCII substring, for the reason
/// <see cref="CliUnderTest.Run"/> documents: the published apphost writes stderr in the console OEM
/// code page on Windows, so the § of "FS-12 §16" and the arrow of the FS-10 §6 summary line do
/// not survive the round trip. Measured, not assumed.</para>
/// <para>One test here has a different subject: the environment scrub in
/// <see cref="CliUnderTest.Run"/> is a claim about the <em>suite</em> rather than about either
/// binary, but the only channel that makes an inherited variable's arrival observable is the stub's
/// own <c>RENDLIO_SANDBOX</c> acknowledgement — unpinned for the real CLI, so the same ground as
/// the notes above, and the same rostered reason. It lives in this class rather than beside the
/// scrub because it exports a variable into the test process, and xUnit runs a class's tests
/// sequentially: sharing a class with the one other invocation that passes <c>sandbox: false</c>
/// is what keeps the export from racing it. Every other row sets <c>RENDLIO_SANDBOX=1</c> itself
/// after the scrub, so the export cannot change what they see. A future <c>sandbox: false</c>
/// invocation belongs in this class for that reason.</para>
/// </remarks>
public sealed class StubFidelityTests
{
    /// <summary>The cap C1 passes, in MB — <c>--max-memory 3072</c>.</summary>
    private const int C1MaxMemoryMb = 3072;

    /// <summary>FS-12 §14 states the cap in bytes, so the template multiplies by this.</summary>
    private const long BytesPerMegabyte = 1048576;

    /// <summary>
    /// The engine variable CONFORMANCE.md §1 sets on every row, and the one inherited name whose
    /// arrival in the child is observable.
    /// </summary>
    private const string SandboxVariable = "RENDLIO_SANDBOX";

    [StubOnlyFact(RealLegGaps.StubFidelityNotes)]
    [Trait("Row", "fidelity")]
    public void The_forced_resource_limit_reports_W8110_with_the_FS12_byte_template()
    {
        using var scratch = ScratchDirectory.ForRow("fidelity-w8110");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
            CliUnderTest.StubOnlyHook("PLAY_STUB_EXIT", "4"));

        run.ExitCode.ShouldBe(4, run.StdErr);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");

        // "the FS-12 §14 normative byte template (\"Memory use exceeded the {max}-byte cap\",
        // cap = --max-memory MB x 1048576)". The cap is the load-bearing half: a template that
        // ignored --max-memory would still read as a memory error to a human and still tell a
        // machine consumer the wrong number.
        report.WarningCodes.ShouldContain("W8110");

        long expectedCap = C1MaxMemoryMb * BytesPerMegabyte;
        report.WarningMessage("W8110").ShouldBe(
            $"Memory use exceeded the {expectedCap.ToString(CultureInfo.InvariantCulture)}-byte cap",
            "CONFORMANCE.md §2 pins this message to the FS-12 §14 byte template, with the cap taken "
            + "from --max-memory.");

        // "the \"simulated\" marker goes to stderr, never into the report message". The report is
        // what the worker stores and a user may read; a hook name leaking into it would document
        // the test harness in a product artefact.
        report.Json.ShouldNotContain("simulat", Case.Insensitive);
        report.Json.ShouldNotContain("PLAY_STUB", Case.Insensitive);
        run.StdErr.ShouldContain("simulated", Case.Insensitive);
    }

    /// <summary>
    /// The sandbox refuses both font options, with the W8112 wording and exit 3.
    /// </summary>
    /// <param name="option">The option under test.</param>
    /// <param name="value">Its value, or <see langword="null"/> for the valueless flag.</param>
    [StubOnlyTheory(RealLegGaps.StubFidelityNotes)]
    [Trait("Row", "fidelity")]
    [InlineData("--fonts-dir", "fonts")]
    [InlineData("--use-system-fonts", null)]
    public void The_sandbox_refuses_the_font_options_with_the_W8112_wording(
        string option,
        string? value)
    {
        CliUnderTest.RequireStubBinary($"Refusing '{option}' under RENDLIO_SANDBOX=1");

        using var scratch = ScratchDirectory.ForRow($"fidelity-sandbox{option}");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        string[] arguments =
        [
            .. Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
            option,
            .. value is null ? Array.Empty<string>() : [scratch.File(value)],
        ];

        CliUnderTest.Result run = CliUnderTest.Run(arguments);

        // "the stub rejects BOTH --fonts-dir and --use-system-fonts with the W8112 wording, exit 3".
        run.ExitCode.ShouldBe(3, run.StdErr);
        run.StdErr.ShouldContain("W8112", Case.Sensitive);
        run.StdErr.ShouldContain(option, Case.Sensitive);
        run.StdErr.ShouldContain("sandbox", Case.Insensitive);
        run.StdOut.ShouldBeEmpty("FS-10 §1: human text is on stderr.");

        // Refused before any pipeline ran, so this is the T13 class: no document, no report.
        File.Exists(output).ShouldBeFalse("FS-10 §4: exit 3 writes no output.");
        File.Exists(reportPath).ShouldBeFalse(
            "The option is refused before input processing, so there is nothing to report on.");
    }

    [StubOnlyFact(RealLegGaps.StubFidelityNotes)]
    [Trait("Row", "fidelity")]
    public void The_sandbox_acknowledgement_is_caused_by_the_env_var_and_not_a_constant()
    {
        CliUnderTest.RequireStubBinary("The RENDLIO_SANDBOX=1 acknowledgement line");

        using var scratch = ScratchDirectory.ForRow("fidelity-sandbox-unset");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        // Row T14 asserts the acknowledgement appears, but CliUnderTest.Run sets the variable on
        // every row — so a binary that printed the line and echoed `sandbox: true` unconditionally
        // would satisfy T14 completely. The control run is what makes T14 mean anything.
        CliUnderTest.Result run = CliUnderTest.Run(
            Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
            sandbox: false);

        // The run is otherwise the T1 run: the variable governs sandbox semantics, not success.
        run.ExitCode.ShouldBe(1, run.StdErr);
        run.StdErr.ShouldNotContain("RENDLIO_SANDBOX", Case.Sensitive);

        var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
        report.Option("sandbox").GetBoolean().ShouldBeFalse(
            "options echoes the effective values (FS-10 §7), and the sandbox was not requested.");
    }

    [StubOnlyFact(RealLegGaps.StubFidelityNotes)]
    [Trait("Row", "fidelity")]
    public void An_inherited_engine_variable_does_not_reach_the_binary_under_test()
    {
        CliUnderTest.RequireStubBinary("The child-environment scrub");

        using var scratch = ScratchDirectory.ForRow("fidelity-inherited-env");
        string output = scratch.File("out.pdf");
        string reportPath = scratch.File("report.json");

        // The test above is this one's control run, and the difference between them is the whole
        // subject: it proves the acknowledgement is caused by the variable, and this proves the
        // variable is caused by the suite. CliUnderTest.Run strips every inherited RENDLIO_* and
        // PLAY_* name from the child before each invocation, and its remarks say why — "a developer
        // with RENDLIO_SANDBOX or PLAY_STUB_EXIT exported would get different exit codes from the
        // same fixture, and the suite would be reporting on their shell rather than on the
        // contract". Nothing held it to that. A scrub that silently stopped working would leave
        // this suite green on the machine that has none of those variables set, which is CI, and
        // arbitrary on the machine that has one, which is somebody's laptop on swap day.
        string? inherited = Environment.GetEnvironmentVariable(SandboxVariable);
        Environment.SetEnvironmentVariable(SandboxVariable, "1");
        try
        {
            CliUnderTest.Result run = CliUnderTest.Run(
                Invocations.C1(RepoPaths.Fixture(Fixtures.Valid), output, reportPath),
                sandbox: false);

            run.ExitCode.ShouldBe(1, run.StdErr);
            run.StdErr.ShouldNotContain(
                SandboxVariable,
                Case.Sensitive,
                $"{SandboxVariable} was exported into the test process and the binary under test "
                + "acknowledged it, so CliUnderTest.Run's environment scrub did not happen. Every "
                + "row in this suite would then depend on the shell that started it.");

            var report = CompatReport.ReadAndAssertStandingAssertions(reportPath, run, "convert");
            report.Option("sandbox").GetBoolean().ShouldBeFalse(
                $"The run did not ask for the sandbox, and an inherited {SandboxVariable} is not "
                + "the run asking for it.");
        }
        finally
        {
            // Restored, not cleared: a developer who really has it exported keeps it.
            Environment.SetEnvironmentVariable(SandboxVariable, inherited);
        }
    }
}
