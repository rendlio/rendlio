using System.Net;
using System.Reflection;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// The guard around the promote gate's deployed leg: the seam is the one the acceptance criterion
/// names, a mistyped base is refused rather than ignored, and the rows that carry that leg are the
/// rows the ledger says carry it.
/// </summary>
/// <remarks>
/// <para>Nothing here needs an emulator OR a base URL, which is the point — these are the assertions
/// that have to hold on BOTH legs and on a machine with neither. Same argument, same shape, as
/// <see cref="FixtureLedgerTests"/> and <c>AzuriteGuardTests</c>.</para>
/// <para><b>It carries the suite trait, and the reason it used to give for not carrying one was
/// wrong.</b> That reason was "<see cref="FixtureLedgerTests"/> would object to a class that claimed
/// a row it does not run" — but the ledger's objections are all keyed on the ROW trait
/// (<c>ClaimingTypes</c>), and this class carries none. What the trait actually decides is whether
/// the promote gate runs this file at all: the gate selects on <c>Suite=integration</c> and nothing
/// else, so without it the guard around the gate is the one thing the gate never runs.</para>
/// </remarks>
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
public sealed class StagingLegTests
{
    /// <summary>The rows FS-16 §13 leaves reachable without a credential.</summary>
    /// <remarks>
    /// Held against the attribute in both directions below, so "which rows the promote gate's
    /// deployed leg actually asks" cannot become a thing only the prose claims.
    /// </remarks>
    private static readonly string[] DeployedRows =
    [
        PlaygroundFixtures.SamplesGallery,
        PlaygroundFixtures.Oversized11Mb,
        PlaygroundFixtures.TurnstileInvalid,
    ];

    [Fact]
    public void The_seam_is_the_variable_the_acceptance_criterion_names()
    {
        // Spelled out rather than referenced, because the value of this constant is that an ops
        // runbook and this suite agree on one string. A rename here is a rename there.
        StagingLeg.BaseUrlVariable.ShouldBe("PLAY_IT_BASE_URL");
    }

    [Theory]
    [InlineData("api-staging.rendlio.com")]
    [InlineData("ftp://api-staging.rendlio.com")]
    [InlineData("https://api-staging.rendlio.com/v1")]
    [InlineData("https://api-staging.rendlio.com/?x=1")]
    [InlineData("https://user:pass@api-staging.rendlio.com")]

    // A ROOTED POSIX PATH, and it is here for a platform reason rather than a plausibility one.
    // `Uri.TryCreate("/v1", UriKind.Absolute, out _)` is FALSE on Windows and TRUE on Unix, where a
    // rooted path parses as an implicit `file:` URI — the exact divergence `tools/linux-gate` was
    // built after (a refusal branch keyed on it rode three pushes to main). This value must be
    // refused on BOTH, and it is: the Windows leg fails the parse, the Unix leg parses it and then
    // fails the scheme check. Without this case that equivalence is a claim rather than a test.
    [InlineData("/v1/conversions")]
    public void A_base_that_is_not_a_bare_http_authority_is_refused(string configured)
    {
        // Refused and not ignored: a promote gate that fell back to the in-process leg because
        // somebody typed the hostname wrong would report green over the deployed question never
        // being asked. The user-information case is also the one that could carry a credential into
        // a variable this lane promises is secrets-free.
        Should.Throw<InvalidOperationException>(() => StagingLeg.ReadFor(configured))
            .Message.ShouldContain(StagingLeg.BaseUrlVariable, Case.Sensitive);
    }

    [Theory]
    [InlineData("https://api-staging.rendlio.com")]
    [InlineData("https://api-staging.rendlio.com/")]
    [InlineData("  https://api-staging.rendlio.com  ")]
    [InlineData("http://127.0.0.1:8080")]
    public void A_bare_http_authority_is_accepted_and_trimmed(string configured)
    {
        Uri parsed = StagingLeg.ReadFor(configured).ShouldNotBeNull();
        parsed.AbsolutePath.ShouldBe("/");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_unset_or_blank_base_is_the_in_process_leg(string? configured)
    {
        // Blank rather than absent has to mean the same thing: a workflow that sets the variable
        // from an empty secret or an unresolved expression would otherwise fail the whole gate
        // instead of running it in process.
        StagingLeg.ReadFor(configured).ShouldBeNull();
    }

    [Fact]
    public void The_in_process_skip_says_what_would_make_the_row_run()
    {
        // A skip that only said "not on this leg" would leave a reader of a promote-gate result with
        // thirty-odd skipped rows and no idea whether that was the design or a hole.
        string reason = StagingLeg.SkipReasonFor(isDeployed: true).ShouldNotBeNull();

        reason.ShouldContain(StagingLeg.BaseUrlVariable, Case.Sensitive);
        reason.ShouldContain("DEPLOYED leg", Case.Sensitive);
        reason.ShouldContain("Unset", Case.Sensitive);

        StagingLeg.SkipReasonFor(isDeployed: false).ShouldBeNull();
    }

    [Fact]
    public void The_live_decision_is_the_same_rule_the_guard_pins()
    {
        // SkipReasonFor is separated from InProcessSkipReason so the rule can be asserted without
        // mutating a process-global environment variable that xUnit's parallel classes would race
        // on. This is what stops the two spellings drifting.
        StagingLeg.InProcessSkipReason.ShouldBe(StagingLeg.SkipReasonFor(StagingLeg.IsConfigured));
    }

    /// <remarks>
    /// The probe's three response-shaped refusals — a status, a body that is not JSON, a body that is
    /// somebody else's — measured at the transport rather than left as a code path nobody has run. The
    /// fourth, nothing behind the base at all, is the <c>[Fact]</c> below. No base URL is needed and
    /// none is used: <see cref="StagingLeg.ProbeAsync"/> takes the client, which is what lets these be
    /// asserted on either leg and on a machine with neither.
    /// </remarks>
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{}", "it answered 404")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}", "it answered 503")]

    // A 200 that is not a health document at all: an ingress error page, a login page that resolved,
    // a CDN's own answer. ROUND 2 [Low] — the parse below this branch was unguarded, so the one case
    // the probe's message was written for surfaced a raw JsonException instead of the message.
    [InlineData(HttpStatusCode.OK, "<html><body>502 Bad Gateway</body></html>", "not JSON")]
    [InlineData(HttpStatusCode.OK, "", "not JSON")]

    // Somebody else's health document, which is the shape a copy-pasted hostname takes — a shared
    // ingress answering /health for whichever service is in front.
    [InlineData(HttpStatusCode.OK, "{\"service\":\"another-service\",\"status\":\"ok\"}", "names 'another-service'")]
    [InlineData(HttpStatusCode.OK, "{\"status\":\"ok\"}", "names ''")]
    public async Task A_health_route_that_is_not_this_service_fails_saying_which(
        HttpStatusCode status,
        string body,
        string expected)
    {
        using var handler = new StubHealthHandler(status, body);
        using HttpClient client = handler.CreateClient();

        InvalidOperationException failure =
            await Should.ThrowAsync<InvalidOperationException>(() => StagingLeg.ProbeAsync(client));

        // The sentence an operator has to be able to act on: what is wrong, which variable named the
        // thing that is wrong, and what unsets it.
        failure.Message.ShouldContain("did not answer its health route", Case.Sensitive);
        failure.Message.ShouldContain(expected, Case.Sensitive);
        failure.Message.ShouldContain(StagingLeg.BaseUrlVariable, Case.Sensitive);

        handler.Asked.ShouldBe([Endpoints.HealthEndpoint.Path]);
    }

    [Fact]
    public async Task A_base_with_nothing_behind_it_fails_at_the_probe_and_not_at_the_first_row()
    {
        // The fourth branch, and the one a promote gate meets most often: a staging revision that is
        // not running, or a hostname that resolves to nothing. Without the probe this arrives as a
        // connection failure attributed to whichever row xUnit happened to schedule first.
        using var handler = new StubHealthHandler(HttpStatusCode.OK, "{}")
        {
            Fails = new HttpRequestException("connection refused"),
        };
        using HttpClient client = handler.CreateClient();

        InvalidOperationException failure =
            await Should.ThrowAsync<InvalidOperationException>(() => StagingLeg.ProbeAsync(client));

        failure.Message.ShouldContain("did not answer its health route", Case.Sensitive);
        failure.Message.ShouldContain(StagingLeg.BaseUrlVariable, Case.Sensitive);

        // The transport's own failure is kept as the cause rather than swallowed for a tidier
        // message: "connection refused" and "no such host" are different problems for the operator.
        failure.InnerException.ShouldBeOfType<HttpRequestException>();
    }

    [Fact]
    public async Task The_probe_accepts_the_health_document_this_service_emits()
    {
        // Composed from the service's own constant rather than typed out, so a renamed service name
        // cannot leave this passing while the probe refuses every real deployment.
        using var handler = new StubHealthHandler(
            HttpStatusCode.OK,
            $"{{\"service\":\"{Endpoints.HealthEndpoint.ServiceName}\",\"status\":\"ok\",\"version\":\"1.2.3\"}}");
        using HttpClient client = handler.CreateClient();

        await StagingLeg.ProbeAsync(client);

        handler.Asked.ShouldBe([Endpoints.HealthEndpoint.Path]);
    }

    [Fact]
    public void Exactly_the_rows_the_ledger_names_carry_the_deployed_leg()
    {
        // Both directions. A row that quietly acquired a [DeployedFact] would be asserting against a
        // deployed service something a caller without a credential cannot actually reach; a row that
        // quietly lost one would shrink the promote gate's deployed leg with nothing saying so.
        Type[] carryingTypes =
        [
            .. typeof(PlaygroundFixtures).Assembly.GetTypes().Where(HasDeployedFact),
        ];

        // ROUND 2 [Low]: the mapping below is class → ALL of that class's row traits, so a class
        // claiming two rows and holding one [DeployedFact] would report the deployed leg for both
        // while running it for one. Every class here claims exactly one row — which is what makes
        // the mapping exact rather than only exact today.
        string[] ambiguous =
        [
            .. carryingTypes
                .Select(type => (type.Name, Rows: RowsOf(type)))
                .Where(claim => claim.Rows.Length != 1)
                .Select(claim => $"{claim.Name} claims {claim.Rows.Length} rows")
                .Order(StringComparer.Ordinal),
        ];

        ambiguous.ShouldBeEmpty(
            "a class holding a [DeployedFact] must claim exactly one FS-16 §13 row, because which "
            + "rows the promote gate's deployed leg asks is read off the class rather than off the "
            + "method");

        string[] carrying =
        [
            .. carryingTypes
                .SelectMany(RowsOf)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        carrying.ShouldBe([.. DeployedRows.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void Every_deployed_row_is_one_FS_16_section_13_lists()
    {
        DeployedRows.ShouldAllBe(row => PlaygroundFixtures.All.Contains(row, StringComparer.Ordinal));
    }

    [Fact]
    public void The_lane_README_does_not_document_this_variable()
    {
        // The one hazard of taking the acceptance criterion's spelling. PLAY_* is the deployed
        // service's namespace, and LaneDocumentationTests holds that README to exactly the keys the
        // service reads — so documenting this one there would fail that test with a message about
        // settings rather than about this decision. It belongs in the suite's own fixtures README,
        // and this is what keeps it there.
        LaneFiles.ReadText(LaneFiles.ReadmeRelativePath)
            .ShouldNotContain(
                StagingLeg.BaseUrlVariable,
                Case.Sensitive,
                $"{StagingLeg.BaseUrlVariable} is the SUITE's variable and not one the service reads. "
                + "LaneDocumentationTests requires every PLAY_* name in the lane README to be a "
                + "setting PlaygroundSettings actually reads, so documenting it there turns this "
                + "deliberate choice into a confusing failure. Integration/fixtures/README.md is "
                + "where it is documented.");
    }

    [Fact]
    public void The_fixtures_README_documents_the_variable_and_the_rows_it_selects()
    {
        // The other half: a seam nobody can find is a seam nobody uses, and this is the file an
        // operator wiring the promote gate reads.
        //
        // ROUND 2 [Medium]: this looked for each row's backticked id over the WHOLE file, which the
        // `## The rows` table satisfies for all fifteen — so the "and the rows it selects" half of
        // the name asserted nothing at all, and would have passed unchanged had the section below
        // named the wrong three rows or none of them. Scoped to the promote gate's own section, and
        // counted in both directions, both halves of the name now bite.
        string section = PlaygroundFixtures
            .SectionOf(PlaygroundFixtures.SuiteReadme(), PlaygroundFixtures.PromoteGateHeading)
            .ShouldNotBeNull(
                $"the fixtures README has no '{PlaygroundFixtures.PromoteGateHeading}' section, "
                + "which is where an operator wiring the promote gate reads what its two legs are");

        section.ShouldContain(StagingLeg.BaseUrlVariable, Case.Sensitive);

        foreach (string row in DeployedRows)
        {
            PlaygroundFixtures.MentionsOf(section, row).ShouldBe(
                1,
                $"{row} carries the deployed leg, and this section is where that is written down "
                + "for a human — backticked, which is what both README counts look for");
        }

        // And the other twelve are not named there in ANY form, backticked or bare. A section that
        // named a row the attribute does not carry would document a reach the gate has not got,
        // which is the same drift as a missing one pointing the other way.
        foreach (string row in PlaygroundFixtures.All.Except(DeployedRows, StringComparer.Ordinal))
        {
            section.ShouldNotContain(
                row,
                Case.Sensitive,
                $"{row} does not carry the deployed leg — a caller with no credential cannot reach "
                + $"it — so naming it under '{PlaygroundFixtures.PromoteGateHeading}' would claim a "
                + "reach the promote gate has not got");
        }
    }

    private static bool HasDeployedFact(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Any(method => method.GetCustomAttribute<DeployedFactAttribute>(inherit: true) is not null);

    private static string[] RowsOf(Type type) =>
    [
        .. type.GetCustomAttributesData()
            .Where(attribute => attribute.AttributeType == typeof(TraitAttribute)
                && attribute.ConstructorArguments.Count == 2
                && (attribute.ConstructorArguments[0].Value as string) == PlaygroundFixtures.RowTraitName)
            .Select(attribute => attribute.ConstructorArguments[1].Value as string ?? string.Empty),
    ];

    /// <summary>
    /// A transport answering <c>/health</c> with one fixed response, recording what was asked.
    /// </summary>
    /// <param name="status">The status to answer with.</param>
    /// <param name="body">The body to answer with, JSON or otherwise.</param>
    /// <remarks>
    /// Substituted at the transport and not by faking the probe, for the same reason
    /// <c>StubSiteVerifyHandler</c> is: the branch under test reads a status, a body and a member of
    /// that body, and a fake that returned a verdict would exercise none of them. No media type is
    /// set, deliberately — the probe must decide on the bytes, because an ingress error page arrives
    /// labelled however that ingress feels like labelling it.
    /// </remarks>
    private sealed class StubHealthHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        /// <summary>Every path this handler was asked for, in order.</summary>
        internal List<string> Asked { get; } = [];

        /// <summary>When set, every request fails at the transport instead of answering.</summary>
        internal Exception? Fails { get; init; }

        /// <summary>A client bound the way <see cref="StagingLeg.CreateClient"/> binds one.</summary>
        /// <returns>The client. The caller owns it.</returns>
        internal HttpClient CreateClient() =>
            new(this, disposeHandler: false) { BaseAddress = new Uri("https://api-staging.rendlio.com") };

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            Asked.Add(request.RequestUri?.AbsolutePath ?? "(none)");

            // Yielded rather than answered on the calling thread: a probe that only ever met a
            // synchronous handler would not be exercising the continuation a real socket forces.
            await Task.Yield();

            return Fails is null ? Answer() : throw Fails;
        }

        /// <summary>The one response this handler was built to give. The caller owns it.</summary>
        private HttpResponseMessage Answer() => new(status) { Content = new StringContent(body) };
    }
}
