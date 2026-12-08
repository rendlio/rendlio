using System.Text.Json;
using Rendlio.Playground.Api.Samples;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The FS-16 §3.3 gallery: the committed document, and what loading it produces.
/// </summary>
public sealed class SampleGalleryTests
{
    private static readonly Uri AssetBase = new(PlaygroundSettings.DefaultSamplesBaseUrl);

    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);

    [Fact]
    public void The_embedded_document_loads_and_is_not_empty()
    {
        // Load() reads the resource the project file embeds. If the LogicalName and the constant
        // ever drift apart, this is where it shows — and the gallery is the kill-switch fallback,
        // so "it throws at startup" would take the fallback down with it.
        SampleGalleryResponse gallery = SampleGallery.Load(AssetBase);

        gallery.Samples.ShouldNotBeEmpty();
    }

    [Fact]
    public void Every_entry_carries_exactly_the_six_fields_FS_16_names()
    {
        // The wire shape is the contract B1 mocked from the FS text (FS-17 Open decision 1). A
        // seventh field — a product field above all — is rejected gold-plating, and a missing one
        // breaks the island.
        using JsonDocument body = Wire(SampleGallery.Load(AssetBase));

        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["samples"]);

        foreach (JsonElement sample in body.RootElement.GetProperty("samples").EnumerateArray())
        {
            sample.EnumerateObject().Select(property => property.Name).ShouldBe(
                ["id", "title", "description", "thumbnailUrl", "resultUrl", "reportUrl"],
                "FS-16 §3.3 fixes the entry's members and their order");
            sample.TryGetProperty("product", out _).ShouldBeFalse(
                "a product field on a sample is rejected gold-plating, not an omission");
        }
    }

    [Fact]
    public void Every_url_resolves_to_an_absolute_https_address_under_the_configured_base()
    {
        // The `play-samples-gallery` row asks that "sample URLs resolve". Resolution is checked
        // structurally and offline: this suite reaches no cloud endpoint (apps-ci.yml header), and
        // the assets themselves only exist once B2-17 has run.
        SampleGalleryResponse gallery = SampleGallery.Load(AssetBase);

        foreach (GallerySample sample in gallery.Samples)
        {
            foreach (string url in new[] { sample.ThumbnailUrl, sample.ResultUrl, sample.ReportUrl })
            {
                Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed).ShouldBeTrue(url + " is not an absolute URL");
                parsed!.Scheme.ShouldBe(Uri.UriSchemeHttps);
                url.ShouldStartWith(AssetBase.AbsoluteUri);
                parsed.AbsoluteUri.ShouldBe(url, "a URL that needed escaping is a document defect");
            }
        }
    }

    [Fact]
    public void Ids_are_unique_url_safe_slugs()
    {
        SampleGalleryResponse gallery = SampleGallery.Load(AssetBase);

        string[] ids = [.. gallery.Samples.Select(sample => sample.Id)];

        ids.Distinct(StringComparer.Ordinal).Count().ShouldBe(ids.Length);
        foreach (string id in ids)
        {
            id.ShouldNotBeNullOrWhiteSpace();
            id.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-')
                .ShouldBeTrue(id + " is not a lowercase slug");
        }
    }

    [Fact]
    public void The_committed_document_is_real_engine_output_and_carries_no_placeholder_marker()
    {
        // The tripwire fired on 2026-12-04, deliberately: the committed document now describes
        // conversions the real engine made (its own _comment says which build and which vectors),
        // so the marker's return would mean a stub-built gallery was committed over real output —
        // the reverse of the mistake the old assertion guarded against.
        SampleGalleryResponse gallery = SampleGallery.Load(AssetBase);

        gallery.Samples.ShouldNotBeEmpty();
        foreach (GallerySample sample in gallery.Samples)
        {
            sample.Description.ShouldNotContain("PLACEHOLDER", Case.Sensitive);
        }
    }

    [Fact]
    public void The_document_names_no_host_of_its_own()
    {
        // FS-16 §3.3 does not say where the samples container is published, so the committed file
        // carries paths and the origin comes from PLAY_SAMPLES_BASE_URL. A host that crept into the
        // file would be infrastructure invented in the repo — and would silently outrank the
        // setting.
        string document = LaneFiles.ReadText(LaneFiles.SamplesDocumentRelativePath);

        document.ShouldNotContain("https://", Case.Sensitive);
        document.ShouldNotContain("http://", Case.Sensitive);
    }

    [Theory]
    [InlineData("{}", "it lists no samples")]
    [InlineData("{\"samples\":[]}", "it lists no samples")]
    [InlineData("{\"samples\":[{\"title\":\"t\"}]}", "no id")]
    [InlineData("{\"samples\":[{\"id\":\"Invoice\"}]}", "not a lowercase slug")]
    [InlineData("{\"samples\":[{\"id\":\"a\",\"title\":\"\"}]}", "no title")]
    [InlineData("{\"samples\":[{\"id\":\"a\",\"title\":\"t\",\"description\":\" \"}]}", "no description")]
    public void A_malformed_document_is_refused_with_the_reason(string document, string expected)
    {
        Should.Throw<InvalidOperationException>(() => SampleGallery.Parse(document, AssetBase))
            .Message.ShouldContain(expected);
    }

    [Fact]
    public void A_duplicate_id_is_refused()
    {
        const string Document = """
            {"samples":[
              {"id":"a","title":"t","description":"d","thumbnailPath":"a/t.png","resultPath":"a/r.pdf","reportPath":"a/r.json"},
              {"id":"a","title":"t","description":"d","thumbnailPath":"a/t.png","resultPath":"a/r.pdf","reportPath":"a/r.json"}
            ]}
            """;

        Should.Throw<InvalidOperationException>(() => SampleGallery.Parse(Document, AssetBase))
            .Message.ShouldContain("appears twice");
    }

    [Theory]
    [InlineData("https://elsewhere.example/t.png", "is absolute")]
    [InlineData("/a/t.png", "relative path")]
    [InlineData("../../secrets/t.png", "relative path")]
    [InlineData("a/../../t.png", "relative path")]
    // Uri normalises a backslash to '/' in an http(s) path, so this one resolves to the base's ROOT
    // and gets past both the absolute check and the '..' check. The base-prefix assertion catches it.
    [InlineData("\\\\t.png", "outside")]
    [InlineData("%2e%2e/%2e%2e/t.png", "outside")]
    public void An_asset_path_that_escapes_the_configured_base_is_refused(string path, string expected)
    {
        // The base is the trust boundary: an absolute value would let the document choose its own
        // origin, and a climbing path would point outside the samples container.
        string document = $$"""
            {"samples":[{"id":"a","title":"t","description":"d","thumbnailPath":"{{path}}","resultPath":"a/r.pdf","reportPath":"a/r.json"}]}
            """;

        Should.Throw<InvalidOperationException>(() => SampleGallery.Parse(document, AssetBase))
            .Message.ShouldContain(expected);
    }

    [Fact]
    public void Not_json_is_refused_as_not_json()
    {
        Should.Throw<InvalidOperationException>(() => SampleGallery.Parse("not json", AssetBase))
            .Message.ShouldContain("not valid JSON");
    }

    [Fact]
    public void The_asset_base_is_appended_to_rather_than_replaced()
    {
        // Uri(Uri, string) replaces the last segment of a base that does not end in '/', which
        // would drop the container from every URL. PlaygroundSettings refuses such a base; this
        // pins the behaviour that makes the refusal necessary.
        const string Document = """
            {"samples":[{"id":"a","title":"t","description":"d","thumbnailPath":"a/t.png","resultPath":"a/r.pdf","reportPath":"a/r.json"}]}
            """;

        SampleGalleryResponse gallery = SampleGallery.Parse(Document, new Uri("https://example.test/samples/"));

        gallery.Samples.Single().ThumbnailUrl.ShouldBe("https://example.test/samples/a/t.png");
    }

    private static JsonDocument Wire(SampleGalleryResponse gallery) =>
        JsonDocument.Parse(JsonSerializer.Serialize(gallery, WebDefaults));
}
