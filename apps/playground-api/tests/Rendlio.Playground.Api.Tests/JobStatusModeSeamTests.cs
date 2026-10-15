using System.Net;
using System.Text.Json;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// How the <c>mode</c> discriminator is read out of <c>status.json</c>, asserted where getting it
/// wrong would show: the body a <c>done</c> job answers with.
/// </summary>
/// <remarks>
/// <para><b>Why this is its own class.</b> <see cref="JobStatusDocumentTests"/> pins what
/// <c>JobStatusDocument.Parse</c> returns; the leak FS-16 §3.4 forbids happens one layer further
/// out, when a mode that was not understood becomes a convert body carrying <c>resultUrl</c> and
/// <c>thumbnails</c> for a workbook somebody asked us to look at rather than to render. So the
/// assertions here are on the response.</para>
/// <para><b>Two spellings, two different rules, and both of them matter.</b> The reader is
/// <see cref="JsonSerializerDefaults.Web"/>, which matches member NAMES case-insensitively and
/// VALUES exactly. Both halves fail safe, and neither is obvious from reading the type — the name
/// half because a worker serialising with a different options object still has its
/// <c>diagnose</c> honoured, and the value half because an unrecognised spelling is refused rather
/// than defaulted. This class is what would notice either of them changing: turning off
/// case-insensitive names would silently drop a <c>"Mode"</c> member and publish a diagnose job's
/// rendering.</para>
/// </remarks>
public sealed class JobStatusModeSeamTests
{
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    private static readonly DateTimeOffset Now = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("""{"Status":"done","Mode":"diagnose","Thumbnails":4}""")]
    [InlineData("""{"STATUS":"done","MODE":"diagnose","THUMBNAILS":4}""")]
    [InlineData("""{"status":"done","Mode":"diagnose","thumbnails":4}""")]
    public async Task A_worker_writing_its_members_in_another_case_still_has_its_diagnose_honoured(string record)
    {
        // The worker is a separate service written against the README's table, and the table names
        // the members in camelCase. A worker that serialises with default (PascalCase) options is
        // still writing that document — and the direction of the failure is what makes this worth a
        // test rather than a shrug: an unmatched `Mode` member does not fail, it defaults to
        // convert, and a diagnose job answers with a rendering of the visitor's workbook.
        //
        // The third row is the one that isolates it. There, `status` binds either way, so a reader
        // that stopped matching names case-insensitively would not refuse the record — it would
        // serve it, as a convert job, with the visitor's PDF attached.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(record, minter);

        using HttpResponseMessage response = await GetAsync(server);
        string json = await response.Content.ReadAsStringAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "reportUrl"]);

        // Never minted, not merely dropped — the record's thumbnail count is deliberately non-zero.
        json.ShouldNotContain("out.pdf", Case.Insensitive);
        json.ShouldNotContain("thumb-", Case.Insensitive);
        minter.Grants.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("Diagnose")]
    [InlineData("DIAGNOSE")]
    [InlineData("Convert")]
    [InlineData(" diagnose")]
    [InlineData("diagnose ")]
    public async Task A_mode_spelled_outside_the_contract_is_refused_rather_than_read_as_convert(string mode)
    {
        // Values are matched exactly, and the two capitalised diagnose spellings are why that has to
        // stay true in the refusing direction. `Convert` is in the list for the same reason from the
        // other side: it is the harmless one, and if it were quietly accepted the switch would have
        // grown a case-insensitive comparison — which would then also accept `Diagnose`, and the day
        // a worker wrote something else the default would be a leak instead of a 500.
        await using PlaygroundServer server = await StartAsync(
            $$"""{"status":"done","mode":"{{mode}}","thumbnails":2}""",
            new RecordingSasMinter());

        using HttpResponseMessage response = await GetAsync(server);
        string json = await response.Content.ReadAsStringAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError, mode);
        json.ShouldNotContain("out.pdf", Case.Insensitive);
        json.ShouldNotContain("thumb-", Case.Insensitive);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("error");
    }

    private static Task<PlaygroundServer> StartAsync(string record, RecordingSasMinter minter) =>
        PlaygroundServer.StartWithJobsAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, record),
            minter,
            new StubTimeProvider(Now));

    private static Task<HttpResponseMessage> GetAsync(PlaygroundServer server) =>
        server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + JobIdentifier, UriKind.Relative));
}
