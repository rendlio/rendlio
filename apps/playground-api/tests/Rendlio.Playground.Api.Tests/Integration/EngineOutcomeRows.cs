using System.Text.Json;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// FS-16 §13 <c>play-renamed-zip</c>: "<c>.docx</c> bytes renamed <c>.xlsx</c> | passes magic check
/// (ZIP) but engine exits 3 → status <c>failed/invalid_input</c>".
/// </summary>
/// <remarks>
/// The row is about the SEAM between two checks that look alike and are not. FS-16 §3.1 step 7 reads
/// four bytes and is satisfied; the engine opens the container and is not. Only an end-to-end row can
/// state that, because either half alone is consistent with the other having refused.
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.RenamedZip)]
public sealed class PlayRenamedZipTests(ServiceEmulator emulator)
{
    [ServiceFact]
    public async Task Play_renamed_zip_passes_the_magic_check_and_fails_in_the_engine()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        // Accepted, which is half the row: the API must NOT be the thing that refuses this.
        string jobId = await stack.SubmitAsync(StubCliBinary.RenamedWordPackage(), "renamed.xlsx");

        using JsonDocument failed = await stack.AwaitTerminalAsync(jobId);

        failed.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        failed.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe(JobErrorCodes.InvalidInput);

        // §3.2: "present only when done". A failed job that carried a result URL would hand a caller
        // a link to a document that does not exist.
        failed.RootElement.TryGetProperty("resultUrl", out _).ShouldBeFalse();
        failed.RootElement.TryGetProperty("reportUrl", out _).ShouldBeFalse();

        stack.Metrics.EngineExits.ShouldContain(3, "FS-10 §4: a ZIP that is not a workbook is exit 3");
        stack.Metrics.Conversions.ShouldContain(JobErrorCodes.InvalidInput);
    }

    [ServiceFact]
    public async Task Play_renamed_zip_writes_no_document_for_a_job_that_failed()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.RenamedWordPackage(), "renamed.xlsx");

        using (JsonDocument failed = await stack.AwaitTerminalAsync(jobId))
        {
            failed.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        }

        (await ServiceEmulator.ExistsAsync(JobBlobs.ResultsContainer, JobBlobs.Result(jobId)))
            .ShouldBeFalse("FS-16 §5 step 6 uploads artefacts only on the done path");
    }
}

/// <summary>
/// FS-16 §13 <c>play-xlsm-with-vba</c>: ".xlsm containing vbaProject.bin | accepted; report lists VBA
/// feature as <c>unsupported</c>; exit 2 path → <c>done</c>".
/// </summary>
/// <remarks>
/// <para><b>The feature status is one named constant, on purpose.</b> FS-16 §13 expects the VBA
/// feature as <c>unsupported</c> (which the FS-09 §4 ladder turns into exit 2), and FS-09 §3
/// classifies a VBA project as <c>skipped</c> (which would not). That conflict is
/// <c>docs/rfc/0001-vba-status-fs16-vs-fs09.md</c> and CONFORMANCE.md's OPEN-A, and it is not this
/// suite's to settle. So the row follows FS-16's current wording, the expectation lives in
/// <see cref="ExpectedVbaStatus"/>, and the day the RFC lands this is a one-line edit rather than a
/// search — while <c>done</c>, which is what the row is really about for the WORKER, holds either
/// way.</para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.XlsmWithVba)]
public sealed class PlayXlsmWithVbaTests(ServiceEmulator emulator)
{
    /// <summary>The compat-report feature id the CLI emits for a VBA project.</summary>
    internal const string VbaFeatureId = "F-PARSE-macros";

    /// <summary>
    /// The <c>status</c> FS-16 §13 expects on that feature, pending <c>docs/rfc/0001</c>.
    /// </summary>
    internal const string ExpectedVbaStatus = "unsupported";

    [ServiceFact]
    public async Task Play_xlsm_with_vba_is_accepted_and_reaches_done()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.MacroWorkbook(), "macros.xlsm");

        using JsonDocument done = await stack.AwaitTerminalAsync(jobId);

        // The claim that survives whichever way the RFC goes: a macro-bearing workbook is converted
        // and the caller gets a document, rather than being refused for carrying macros.
        done.RootElement.GetProperty("status").GetString().ShouldBe(
            JobStatusWire.Done,
            "FS-16 §5 step 4 maps 0, 1 and 2 alike to done");

        (await ServiceEmulator.ExistsAsync(JobBlobs.ResultsContainer, JobBlobs.Result(jobId)))
            .ShouldBeTrue();
    }

    [ServiceFact]
    public async Task Play_xlsm_with_vba_the_report_lists_the_vba_feature_at_the_status_FS_16_expects()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.MacroWorkbook(), "macros.xlsm");

        using (JsonDocument done = await stack.AwaitTerminalAsync(jobId))
        {
            done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }

        byte[] report = (await ServiceEmulator.ReadAsync(
            JobBlobs.ResultsContainer,
            JobBlobs.Report(jobId))).ShouldNotBeNull();

        using var parsed = JsonDocument.Parse(report);

        JsonElement vba = parsed.RootElement.GetProperty("features").EnumerateArray()
            .SingleOrDefault(feature => feature.GetProperty("id").GetString() == VbaFeatureId);

        vba.ValueKind.ShouldBe(
            JsonValueKind.Object,
            $"the report should carry exactly one {VbaFeatureId} entry for a workbook that has one");

        vba.GetProperty("status").GetString().ShouldBe(ExpectedVbaStatus);
        vba.GetProperty("count").GetInt32().ShouldBeGreaterThanOrEqualTo(1);

        // The other half of "exit 2 path": the mapping is only exercised if the engine really took it.
        stack.Metrics.EngineExits.ShouldContain(2);
    }
}
