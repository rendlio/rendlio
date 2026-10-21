using System.Text;
using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// What a run produces: FS-16 §3.3's shape exactly, assets that are what they claim to be, and a
/// report that is publishable.
/// </summary>
/// <remarks>
/// The wire shape is the contract B1 mocked from the FS text (FS-17 Open decision 1), so a seventh
/// member — a <c>product</c> field above all — is rejected gold-plating and a missing one breaks
/// the island. Everything here is asserted on the bytes the generator wrote, not on the objects it
/// wrote them from.
/// </remarks>
[Collection(SharedGalleryDefinition.Name)]
public sealed class GalleryShapeTests(GeneratedGallery gallery)
{
    private static readonly string[] EntryMembers =
        ["id", "title", "description", "thumbnailUrl", "resultUrl", "reportUrl"];

    private static readonly string[] DocumentMembers =
        ["id", "title", "description", "thumbnailPath", "resultPath", "reportPath"];

    [Fact]
    public void The_gallery_carries_one_entry_per_sample_in_declaration_order()
    {
        using JsonDocument body = gallery.Gallery();

        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["samples"]);
        body.RootElement.GetProperty("samples")
            .EnumerateArray()
            .Select(sample => sample.GetProperty("id").GetString())
            .ShouldBe([.. SampleSet.All.Select(sample => sample.Id)]);
    }

    [Fact]
    public void Every_entry_carries_exactly_the_six_members_FS_16_names_in_that_order()
    {
        using JsonDocument body = gallery.Gallery();

        foreach (JsonElement sample in body.RootElement.GetProperty("samples").EnumerateArray())
        {
            sample.EnumerateObject().Select(property => property.Name).ShouldBe(
                EntryMembers,
                "FS-16 §3.3 fixes the entry's members and their order");
            sample.TryGetProperty("product", out _).ShouldBeFalse(
                "a product field on a sample is rejected gold-plating, not an omission");
        }
    }

    [Fact]
    public void The_host_free_document_is_the_same_entries_with_paths_instead_of_urls()
    {
        // The two documents come out of one run, and this is what says they cannot disagree: the
        // committed form is what the service embeds and resolves against PLAY_SAMPLES_BASE_URL, so
        // a path that did not resolve to the URL beside it would make the endpoint serve a
        // different gallery from the static document.
        using JsonDocument served = gallery.Gallery();
        using JsonDocument document = gallery.Document();

        document.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["samples"]);

        JsonElement[] urls = [.. served.RootElement.GetProperty("samples").EnumerateArray()];
        JsonElement[] paths = [.. document.RootElement.GetProperty("samples").EnumerateArray()];
        paths.Length.ShouldBe(urls.Length);

        var assetBase = new Uri(GeneratedGallery.AssetBase);
        for (int index = 0; index < urls.Length; index++)
        {
            paths[index].EnumerateObject().Select(property => property.Name).ShouldBe(DocumentMembers);

            foreach (string member in new[] { "id", "title", "description" })
            {
                paths[index].GetProperty(member).GetString().ShouldBe(urls[index].GetProperty(member).GetString());
            }

            foreach ((string path, string url) in new[]
            {
                ("thumbnailPath", "thumbnailUrl"),
                ("resultPath", "resultUrl"),
                ("reportPath", "reportUrl"),
            })
            {
                new Uri(assetBase, paths[index].GetProperty(path).GetString()!).AbsoluteUri
                    .ShouldBe(urls[index].GetProperty(url).GetString());
            }
        }
    }

    [Fact]
    public void The_host_free_document_names_no_host_of_its_own()
    {
        // FS-16 §3.3 does not say where the samples container is published, so the document the
        // service embeds carries paths and the origin comes from PLAY_SAMPLES_BASE_URL. A host that
        // crept into it would be infrastructure invented in the repository — and would silently
        // outrank the setting. The playground-api suite asserts the same property of the committed
        // copy; this asserts it of what would replace that copy.
        string document = gallery.DocumentText;

        document.ShouldNotContain("https://", Case.Sensitive);
        document.ShouldNotContain("http://", Case.Sensitive);
    }

    [Fact]
    public void Every_url_is_absolute_https_and_under_the_configured_base()
    {
        using JsonDocument body = gallery.Gallery();

        foreach (JsonElement sample in body.RootElement.GetProperty("samples").EnumerateArray())
        {
            foreach (string member in new[] { "thumbnailUrl", "resultUrl", "reportUrl" })
            {
                string url = sample.GetProperty(member).GetString().ShouldNotBeNull();

                Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed).ShouldBeTrue(url + " is not absolute");
                parsed!.Scheme.ShouldBe(Uri.UriSchemeHttps);
                url.ShouldStartWith(GeneratedGallery.AssetBase);
                parsed.AbsoluteUri.ShouldBe(url, "a URL that needed escaping is a document defect");
            }
        }
    }

    [Fact]
    public void Every_asset_the_gallery_names_was_actually_written()
    {
        // A document naming an asset that is not in the tree publishes a broken gallery, and the
        // break only shows on the public site.
        using JsonDocument document = gallery.Document();

        int assets = 0;
        foreach (JsonElement sample in document.RootElement.GetProperty("samples").EnumerateArray())
        {
            foreach (string member in new[] { "thumbnailPath", "resultPath", "reportPath" })
            {
                string path = sample.GetProperty(member).GetString().ShouldNotBeNull();
                File.Exists(gallery.Asset(path)).ShouldBeTrue($"'{path}' is named but was not written");
                new FileInfo(gallery.Asset(path)).Length.ShouldBeGreaterThan(0, path + " is empty");
                assets++;
            }
        }

        assets.ShouldBe(SampleSet.All.Count * 3);
    }

    [Fact]
    public void Every_result_is_a_pdf_and_every_thumbnail_is_a_png()
    {
        // Magic numbers, because a gallery is served to browsers by content type and a mislabelled
        // asset is a broken preview rather than an error anybody sees in CI.
        using JsonDocument document = gallery.Document();

        foreach (JsonElement sample in document.RootElement.GetProperty("samples").EnumerateArray())
        {
            string result = gallery.Asset(sample.GetProperty("resultPath").GetString()!);
            Encoding.ASCII.GetString(File.ReadAllBytes(result), 0, 5).ShouldBe("%PDF-");

            string thumbnail = gallery.Asset(sample.GetProperty("thumbnailPath").GetString()!);
            File.ReadAllBytes(thumbnail).Take(8).ShouldBe(
                [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
                thumbnail + " has no PNG signature");
        }
    }

    [Fact]
    public void Every_report_validates_against_schema_v1_and_carries_the_watermark_warning()
    {
        // The generator refuses a report that fails either of these, so a green run has already
        // asserted it once. Asserted again here on the FILES, because the acceptance criterion is
        // about what gets published rather than about what the generator checked on the way past —
        // and because this is the row that fails if the refusal is ever weakened.
        using var schema = JsonDocument.Parse(File.ReadAllBytes(LaneFiles.ReportSchema));
        using JsonDocument document = gallery.Document();

        int reports = 0;
        foreach (JsonElement sample in document.RootElement.GetProperty("samples").EnumerateArray())
        {
            string path = gallery.Asset(sample.GetProperty("reportPath").GetString()!);
            using var report = JsonDocument.Parse(File.ReadAllBytes(path));

            string.Join("; ", JsonSchemaValidator.Validate(schema.RootElement, report.RootElement))
                .ShouldBeEmpty($"'{path}' does not validate against schemas/compat-report.v1.schema.json");

            report.RootElement.GetProperty("warnings")
                .EnumerateArray()
                .Select(warning => warning.GetProperty("code").GetString())
                .ShouldContain(
                    CompatReport.WatermarkWarningCode,
                    $"'{path}' reports no {CompatReport.WatermarkWarningCode}. Every playground "
                    + "conversion runs in evaluation watermark mode (FS-16 §1, FS-15 §9).");

            report.RootElement.GetProperty("mode").GetString().ShouldBe("convert");
            reports++;
        }

        reports.ShouldBe(SampleSet.All.Count);
    }

    [Fact]
    public void No_report_carries_the_caller_filename_field()
    {
        // FS-16 §3.1 step 10 keeps input.fileName absent for privacy. These inputs are ours and
        // carry no private name, so the reason here is different and just as real: the field is
        // schema-optional, the reports are served verbatim from a public container, and a gallery
        // is the one place a filename would be published without anybody deciding to.
        using JsonDocument document = gallery.Document();

        foreach (JsonElement sample in document.RootElement.GetProperty("samples").EnumerateArray())
        {
            string path = gallery.Asset(sample.GetProperty("reportPath").GetString()!);
            using var report = JsonDocument.Parse(File.ReadAllBytes(path));

            report.RootElement.GetProperty("input").TryGetProperty("fileName", out _).ShouldBeFalse(path);
        }
    }

    [Fact]
    public void The_generated_documents_member_names_are_the_ones_the_service_deserializes()
    {
        // THE SWAP-DAY SEAM, and the one the rest of this file cannot reach. Everything above
        // compares the generated document against this lane's own DocumentMembers literal, which
        // says nothing about the consumer: `SampleGallery` reads the document with
        // JsonSerializerDefaults.Web, and an unmapped member is IGNORED — so a member renamed on
        // either side deserializes to null, Resolve throws Malformed, and the API fails to BOOT on
        // the surface its own header calls the one least able to break. Swap day is when that would
        // first be observed, in ops, on the kill-switch fallback.
        //
        // Pinned through the committed document rather than through the type. That is not a weaker
        // check: the playground-api suite loads and parses its own committed copy, so that file is
        // already held to `SampleEntry`, and this row holds the generator to that file — the chain
        // closes. Going at the type directly would need a ProjectReference into
        // Rendlio.Playground.Api, which drags its ASP.NET and Azure graph into this project's lock
        // file and fires DEP008 on every one of those projects-only rows, in the engine's gate. The
        // cheap route is the correct one here.
        using var committed = JsonDocument.Parse(File.ReadAllBytes(LaneFiles.ServedDocument));
        using JsonDocument document = gallery.Document();

        string[] served =
        [
            .. committed.RootElement.GetProperty("samples")
                .EnumerateArray()
                .First()
                .EnumerateObject()
                .Select(property => property.Name)
                .Order(StringComparer.Ordinal),
        ];

        // Self-check: an empty set equals an empty set, and the committed document is a file this
        // lane does not own — a moved or emptied one must fail here rather than pass vacuously.
        served.Length.ShouldBe(
            DocumentMembers.Length,
            $"'{LaneFiles.ServedDocument}' has {served.Length} member(s) per entry: "
            + string.Join(", ", served));

        foreach (JsonElement sample in document.RootElement.GetProperty("samples").EnumerateArray())
        {
            string[] generated =
                [.. sample.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];

            generated.ShouldBe(
                served,
                "the generated document's member names are not the ones the committed document "
                + "carries, and the committed document is what SampleGallery deserializes. A "
                + "member that does not map is ignored rather than refused, so this would land "
                + "as a failed boot at swap day rather than as a failure here.");
        }

        // The wrapper too, for the same reason: `samples` is the only member `SampleDocument` maps,
        // and a renamed one deserializes to null, which the loader reports as "it lists no samples".
        //
        // `_comment` is dropped from the committed side rather than expected on the generated one.
        // It is the JSON-comment convention that file uses to explain itself to a reader, it is
        // unmapped and therefore ignored on load, and a GENERATED document has nothing to explain —
        // the generator's reasons live in its source, not in its output.
        string[] wrapper =
        [
            .. committed.RootElement.EnumerateObject()
                .Select(property => property.Name)
                .Where(name => !name.StartsWith('_')),
        ];

        wrapper.ShouldBe(["samples"], "the committed document's wrapper is no longer just `samples`");
        document.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(wrapper);
    }

    [Fact]
    public void The_document_ends_in_a_newline_and_carries_no_byte_order_mark()
    {
        // Swap day replaces a file in a repository whose format gate forbids a BOM and requires a
        // final newline, so the generator has to write one that would pass it.
        byte[] bytes = File.ReadAllBytes(gallery.Outcome.DocumentPath);

        bytes.Take(3).ShouldNotBe([0xEF, 0xBB, 0xBF], "the document carries a UTF-8 byte-order mark");
        bytes[^1].ShouldBe((byte)'\n', "the document does not end in a newline");
        Encoding.UTF8.GetString(bytes).ShouldNotContain("\r\n", Case.Sensitive);
    }
}
