using System.Net;
using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The gallery renders from a cold cache: fetch the document, then fetch every asset it names, with
/// nothing warm and nothing stored.
/// </summary>
/// <remarks>
/// <para>The acceptance criterion, executed against a stand-in origin. A brand-new
/// <see cref="HttpClient"/> per request, over a loopback server that stores nothing — so what the
/// row proves is that a first-time visitor gets every byte of the gallery, which is exactly what
/// "renders from a cold cache" means and exactly what a missing or misnamed asset breaks.</para>
/// <para><b>The one substitution, and why it is honest.</b> The document is generated with the base
/// it would really ship with — an absolute <c>https</c> origin, because that is what the service
/// accepts for <c>PLAY_SAMPLES_BASE_URL</c> and a document generated with anything else would not
/// be the document under test. The loopback server cannot answer on that origin, so each URL is
/// fetched by its PATH against the local one; the row that keeps that substitution truthful is the
/// first assertion below, which requires the URL to be the base plus that path and nothing
/// else.</para>
/// </remarks>
[Collection(SharedGalleryDefinition.Name)]
public sealed class ColdCacheRenderTests(GeneratedGallery gallery)
{
    [Fact]
    public async Task Every_asset_the_gallery_names_is_served_whole_from_a_cold_cache()
    {
        using var server = LocalAssetServer.Start(gallery.Root);

        // The document first, exactly as the island fetches it: one GET, no credential, no prior
        // request of any kind.
        (HttpResponseMessage response, byte[] body) document =
            await FetchAsync(server, "/" + Path.GetFileName(gallery.Outcome.GalleryPath!));

        using (document.response)
        {
            document.response.StatusCode.ShouldBe(HttpStatusCode.OK);
            document.response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");
            CacheHeader(document.response).ShouldBe(LocalAssetServer.CacheControl);
        }

        using var served = JsonDocument.Parse(document.body);
        var assetBase = new Uri(GeneratedGallery.AssetBase);

        int fetched = 0;
        foreach (JsonElement sample in served.RootElement.GetProperty("samples").EnumerateArray())
        {
            foreach ((string member, string expectedType) in new[]
            {
                ("thumbnailUrl", "image/png"),
                ("resultUrl", "application/pdf"),
                ("reportUrl", "application/json"),
            })
            {
                var url = new Uri(sample.GetProperty(member).GetString().ShouldNotBeNull());

                // What keeps the loopback substitution honest: the shipped URL is the configured
                // base plus this path, so fetching the path against another origin fetches the same
                // asset the document names.
                assetBase.MakeRelativeUri(url).ToString().ShouldNotStartWith("..");
                new Uri(assetBase, url.AbsolutePath[assetBase.AbsolutePath.Length..]).ShouldBe(url);

                (HttpResponseMessage response, byte[] body) asset =
                    await FetchAsync(server, url.AbsolutePath[assetBase.AbsolutePath.Length..].Insert(0, "/"));

                using (asset.response)
                {
                    asset.response.StatusCode.ShouldBe(HttpStatusCode.OK, url.ToString());
                    asset.response.Content.Headers.ContentType?.MediaType.ShouldBe(expectedType, url.ToString());
                    CacheHeader(asset.response).ShouldBe(LocalAssetServer.CacheControl);
                }

                // Whole, not merely present: a truncated PDF or a half-written thumbnail answers
                // 200 and renders as a broken tile.
                string onDisk = gallery.Asset(url.AbsolutePath[assetBase.AbsolutePath.Length..]);
                asset.body.ShouldBe(File.ReadAllBytes(onDisk), url + " was not served whole");
                fetched++;
            }
        }

        fetched.ShouldBe(SampleSet.All.Count * 3);
        server.Served.ShouldBe(fetched + 1, "the server answered a different number of requests");
    }

    [Fact]
    public async Task An_asset_the_gallery_does_not_name_is_not_served()
    {
        // The row above only means something if the server can say no. Without this, a stand-in
        // that answered 200 to everything would make every fetch above pass without reading a file.
        using var server = LocalAssetServer.Start(gallery.Root);

        (HttpResponseMessage response, byte[] _) missing = await FetchAsync(server, "/invoice-3p/thumb-99.png");

        using (missing.response)
        {
            missing.response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
    }

    /// <summary>
    /// One request on a client that has never made another. A fresh handler per call, so nothing a
    /// previous response carried — a connection, a cached entry, a cookie — can be what makes the
    /// next one succeed.
    /// </summary>
    private static async Task<(HttpResponseMessage Response, byte[] Body)> FetchAsync(
        LocalAssetServer server,
        string path)
    {
        using var handler = new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };

        HttpResponseMessage response = await client.GetAsync(new Uri(server.Origin, path));
        return (response, await response.Content.ReadAsByteArrayAsync());
    }

    private static string CacheHeader(HttpResponseMessage response) =>
        string.Join(", ", response.Headers.GetValues("Cache-Control"));
}
