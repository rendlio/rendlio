using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The surface as a deployed artefact: which routes exist at all, what an error that nobody wrote a
/// handler for looks like, and the port the ingress is pointed at.
/// </summary>
/// <remarks>
/// The individual fixture suites assert the responses. This one asserts the things a response
/// cannot: the routing table read out of the built application, the base-URL and path-grammar
/// discipline that makes <c>api.rendlio.com</c> reusable across the suite, and the listen address a
/// Bicep <c>targetPort</c> has to agree with.
/// </remarks>
public sealed class ApiContractTests
{
    [Fact]
    public void The_route_table_is_exactly_the_four_routes_this_work_item_lands()
    {
        // Read from the built app, not from a list restated here: an endpoint added without a
        // thought about the grammar below has to come through this test first. B2-08/09/10 extend
        // the list deliberately.
        string[] routes = [.. MappedRoutes().Select(route => route.Method + " " + route.Path).Order(StringComparer.Ordinal)];

        routes.ShouldBe(
        [
            "GET /health",
            "GET /v1/samples",
            "POST /v1/conversions",
            "POST /v1/diagnose",
        ]);
    }

    [Fact]
    public void Every_public_route_is_under_v1_and_the_probe_is_not()
    {
        // /v1/* is the versioned public grammar on api.rendlio.com — the ONE hosted-API base for
        // the whole suite. A probe under /v1/ would become part of that contract; a public route
        // outside it would be an unversioned API.
        foreach ((string method, string path) in MappedRoutes())
        {
            path.ShouldStartWith("/");
            if (path == "/health")
            {
                continue;
            }

            path.StartsWith("/v1/", StringComparison.Ordinal)
                .ShouldBeTrue($"{method} {path} is public API and must be versioned");
        }
    }

    [Fact]
    public void No_path_carries_an_engine_or_product_token()
    {
        // FAMILY-CONTRACTS: api.rendlio.com is the suite's base, so a path naming this engine
        // would stop being reusable the moment a second product shipped behind it. Bare URLs
        // belong to the flagship.
        string[] tokens = ["rendlio", "sheet", "excel", "xlsx", "xlsm", "pdf", "png", "engine"];

        foreach ((string method, string path) in MappedRoutes())
        {
            foreach (string token in tokens)
            {
                path.Contains(token, StringComparison.OrdinalIgnoreCase)
                    .ShouldBeFalse($"{method} {path} carries the token '{token}'");
            }
        }
    }

    [Fact]
    public void The_default_listen_address_is_the_bicep_seeds_target_port()
    {
        // ACA routes ingress to targetPort 8080. A mismatch here is an ingress that answers
        // nothing, and nothing else in the repo would catch it — the Bicep lives in Rendlio/ops.
        PlaygroundApiHost.DefaultUrls.ShouldBe("http://0.0.0.0:8080");
    }

    [Fact]
    public async Task An_unmatched_path_still_answers_in_the_envelope()
    {
        // FS-16 §3 promises JSON errors. ASP.NET Core's own 404 has no body at all, which is not
        // the envelope — a client parsing the promised shape would get a parse error instead of a
        // code it could switch on.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/nothing-here", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["error"]);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("not_found");
    }

    [Fact]
    public async Task The_wrong_method_on_a_real_path_still_answers_in_the_envelope()
    {
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await server.Client.PostAsync(
            new Uri("/v1/samples", UriKind.Relative), content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("method_not_allowed");
        body.RootElement.TryGetProperty("killSwitch", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task An_error_response_says_nothing_about_the_request_that_caused_it()
    {
        // Lane rule: nothing content-derived leaves this service. An error message that echoed the
        // requested path would echo whatever a caller chose to put in it.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await server.Client.GetAsync(
            new Uri("/v1/a-caller-chose-this-word", UriKind.Relative));
        string json = await response.Content.ReadAsStringAsync();

        json.ShouldNotContain("a-caller-chose-this-word", Case.Insensitive);
    }

    private static IEnumerable<(string Method, string Path)> MappedRoutes()
    {
        using WebApplication app = PlaygroundApiHost.Build([]);

        return
        [
            .. ((IEndpointRouteBuilder)app).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .SelectMany(endpoint =>
                    (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"])
                        .Select(method => (method, "/" + endpoint.RoutePattern.RawText?.TrimStart('/')))),
        ];
    }
}
