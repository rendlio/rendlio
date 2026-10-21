using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// What the seam puts into the child process, and what it deliberately keeps out of it.
/// </summary>
/// <remarks>
/// <para><see cref="CliRunner"/> makes two promises about the environment a conversion runs in, and
/// both are load-bearing rather than tidy. It <b>strips</b> every inherited <c>RENDLIO_*</c> and
/// <c>PLAY_*</c> variable, so a developer or a runner with one exported cannot produce a gallery
/// that differs from the one CI produces. It then <b>sets</b> <c>RENDLIO_SANDBOX=1</c>, because that is the
/// environment every worker-shaped invocation runs in (<c>CONFORMANCE.md</c> §1). Neither is
/// observable from the documents, so neither is covered by any other row here: the gallery of a run
/// that inherited the wrong environment looks exactly like the gallery of one that did not.</para>
/// <para><b>The stub leg only, and stated rather than assumed.</b> Both rows read the report's
/// <c>options</c> echo or a stub test hook, and FS-10 §7 leaves <c>options</c> free-form — so what
/// a real binary puts there is its business and not a contract this suite may hold it to. Against
/// <c>CLI_UNDER_TEST_KIND=real</c> the rows return, the same way
/// <c>PlaceholderMarkingTests.Claiming_the_real_engine_against_the_stub_is_refused</c> does.</para>
/// </remarks>
[Collection(SharedGalleryDefinition.Name)]
public sealed class CliSeamTests(GeneratedGallery gallery)
{
    /// <summary>
    /// The stub's slow-work hook (<c>apps/stub-cli/Program.cs</c>, documented in
    /// <c>CONFORMANCE.md</c>): it sleeps, and the sleep lands in the report's <c>timings.totalMs</c>.
    /// </summary>
    /// <remarks>
    /// Chosen over <c>PLAY_STUB_EXIT</c>, which is the hook that would prove the point most
    /// directly, because this row has to set a variable in a process whose other test classes are
    /// running conversions of their own concurrently. A leaked <c>PLAY_STUB_EXIT</c> would REDDEN
    /// somebody else's row — that is the whole reason the variable is worth stripping. A leaked
    /// sleep costs a concurrent conversion three seconds and changes no assertion in this assembly:
    /// <c>timings</c> is the one member the determinism rows already except, and nothing else reads
    /// it. So the row can be decisive without being able to make another one flaky.
    /// </remarks>
    private const string SleepVariable = "PLAY_STUB_SLEEP_MS";

    /// <summary>How long the hook is asked to sleep for.</summary>
    private const int SleepMilliseconds = 3000;

    /// <summary>
    /// The band the two measurements are separated by. A stub conversion is tens of milliseconds
    /// and a hooked one is at least three seconds, so half of the sleep is a threshold neither a
    /// loaded machine nor a coarse timer can walk across.
    /// </summary>
    private const int ThresholdMilliseconds = SleepMilliseconds / 2;

    [Fact]
    public void An_inherited_lane_variable_never_reaches_the_binary_under_test()
    {
        if (!string.Equals(LaneFiles.CliKind, CliKinds.StubName, StringComparison.Ordinal))
        {
            return;
        }

        using var scratch = ScratchDirectory.For("seam-environment");
        string? previous = Environment.GetEnvironmentVariable(SleepVariable);

        long inherited;
        long[] scrubbed;
        try
        {
            Environment.SetEnvironmentVariable(
                SleepVariable,
                SleepMilliseconds.ToString(CultureInfo.InvariantCulture));

            // The control FIRST, and it is what makes the row non-vacuous: an ordinary child
            // process of this one — same binary, same C1 vector, environment inherited — really
            // does behave differently because of the variable. Without it, "the generated reports
            // are fast" would be satisfied by a variable that never did anything.
            inherited = InheritedRunTotalMs(scratch.Child("inherited"));
            scrubbed = GeneratedTotalsMs(scratch.Child("out"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SleepVariable, previous);
        }

        inherited.ShouldBeGreaterThan(
            ThresholdMilliseconds,
            $"a child that inherited this process's environment ignored {SleepVariable}, so this "
            + "row proves nothing about stripping it");

        foreach (long total in scrubbed)
        {
            total.ShouldBeLessThan(
                ThresholdMilliseconds,
                $"{SleepVariable} was exported in this process and reached the conversion anyway. "
                + "CliRunner strips the RENDLIO_* and PLAY_* families precisely so an inherited "
                + "variable cannot change what a released gallery was converted with — and the one "
                + "that matters is a licence, which would take W9001 off every sample.");
        }

        scrubbed.Length.ShouldBe(SampleSet.All.Count);
    }

    [Fact]
    public void Every_conversion_ran_sandboxed_and_deterministic()
    {
        if (!string.Equals(LaneFiles.CliKind, CliKinds.StubName, StringComparison.Ordinal))
        {
            return;
        }

        // SourceParityTests holds the C1 vector to the conformance matrix as TEXT; this is the
        // other half — the flags reached the binary and it acted on them. `--deterministic` is
        // FS-00 §3 R4 and the reason two runs agree at all; RENDLIO_SANDBOX=1 is the environment
        // CONFORMANCE.md §1 says every worker-shaped invocation runs in, and it is set by the
        // runner rather than passed on the command line, so nothing else here would notice it
        // going missing.
        using JsonDocument document = gallery.Document();

        int reports = 0;
        foreach (JsonElement sample in document.RootElement.GetProperty("samples").EnumerateArray())
        {
            string path = gallery.Asset(sample.GetProperty("reportPath").GetString()!);
            using var report = JsonDocument.Parse(File.ReadAllBytes(path));
            JsonElement options = report.RootElement.GetProperty("options");

            options.GetProperty("deterministic").GetBoolean().ShouldBeTrue(
                $"'{path}' says the conversion was not deterministic, so C1 lost --deterministic");
            options.GetProperty("sandbox").GetBoolean().ShouldBeTrue(
                $"'{path}' says the conversion was not sandboxed, so RENDLIO_SANDBOX=1 did not "
                + "reach the child");
            reports++;
        }

        reports.ShouldBe(SampleSet.All.Count);
    }

    /// <summary>
    /// Converts one sample in a child process that inherits this one's environment, and reports
    /// what the CLI measured. Deliberately NOT through <see cref="CliRunner"/>: this is the
    /// behaviour the runner exists to prevent.
    /// </summary>
    /// <param name="directory">Where the child writes.</param>
    /// <returns><c>timings.totalMs</c> from the report it wrote.</returns>
    private static long InheritedRunTotalMs(string directory)
    {
        Directory.CreateDirectory(directory);

        SampleSet.Sample sample = SampleSet.All[0];
        string report = Path.Combine(directory, SampleGeneration.ReportFileName);
        var startInfo = new ProcessStartInfo(LaneFiles.CliUnderTest)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (string argument in Invocations.C1(
            Path.Combine(LaneFiles.Fixtures, sample.FixtureFileName),
            Path.Combine(directory, SampleGeneration.ResultFileName),
            report))
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo).ShouldNotBeNull();
        string errors = process.StandardError.ReadToEnd();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        File.Exists(report).ShouldBeTrue($"the control run wrote no report.{Environment.NewLine}{errors}");
        return TotalMs(report);
    }

    /// <summary>Generates a gallery and reports what each conversion measured.</summary>
    /// <param name="output">Where the gallery is written.</param>
    /// <returns>One <c>timings.totalMs</c> per sample, in gallery order.</returns>
    private static long[] GeneratedTotalsMs(string output)
    {
        SampleGeneration.Run(
            new SampleGeneration.Request(
                LaneFiles.CliUnderTest,
                CliKind.Stub,
                LaneFiles.Fixtures,
                LaneFiles.ReportSchema,
                output,
                AssetBase: null),
            TextWriter.Null);

        return
        [
            .. SampleSet.All.Select(sample =>
                TotalMs(Path.Combine(output, sample.Id, SampleGeneration.ReportFileName))),
        ];
    }

    private static long TotalMs(string report)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(report));
        return document.RootElement.GetProperty("timings").GetProperty("totalMs").GetInt64();
    }
}
