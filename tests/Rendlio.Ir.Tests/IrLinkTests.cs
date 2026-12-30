namespace Rendlio.Ir.Tests;

/// <summary>
/// FS-08 §3.3's links: what of them is written and read, which ones are refused, and what becomes of a jump when
/// a document keeps only some of its pages.
/// </summary>
public class IrLinkTests
{
    private static readonly IrRect Area = new(12.0, 24.5, 90.0, 15.0);

    [Fact]
    public void A_document_without_links_is_the_1_0_it_always_was()
    {
        DocumentIr document = IrFixtures.RoundtripMinimal();
        DocumentIr empty = document with { Pages = [document.Pages[0] with { Links = [] }] };

        Assert.Equal("1.0", IrLinks.VersionOf(document.Pages));
        Assert.Equal(IrJson.Write(document), IrJson.Write(empty));
        Assert.DoesNotContain("links", IrJson.Write(document), StringComparison.Ordinal);
    }

    [Fact]
    public void Links_are_written_after_the_ops_and_read_back()
    {
        DocumentIr document = WithLinks(
            new IrLink(Area, "https://shop.example/"),
            new IrLink(Area, Target: new IrDestination(0, 0.0, 24.499999999999996)));
        string json = IrJson.Write(document);

        Assert.StartsWith("{\n  \"irVersion\": \"1.1\",\n", json, StringComparison.Ordinal);
        Assert.EndsWith(
            """
                  "links": [
                    {
                      "rect": {
                        "x": 12,
                        "y": 24.5,
                        "w": 90,
                        "h": 15
                      },
                      "uri": "https://shop.example/"
                    },
                    {
                      "rect": {
                        "x": 12,
                        "y": 24.5,
                        "w": 90,
                        "h": 15
                      },
                      "target": {
                        "page": 0,
                        "xPt": 0,
                        "yPt": 24.5
                      }
                    }
                  ]
                }
              ]
            }

            """.ReplaceLineEndings("\n"),
            json,
            StringComparison.Ordinal);
        Assert.Equal(json, IrJson.Write(IrJson.Read(json)));
        Assert.True(IrValidator.Validate(IrJson.Read(json)).IsValid);
    }

    [Theory]
    [InlineData("\"uri\": \"https://shop.example/\"", "\"url\": \"https://shop.example/\"")]
    [InlineData("\"uri\": \"https://shop.example/\"", "\"uri\": 5")]
    [InlineData("\"uri\": \"https://shop.example/\"", "\"target\": {\"page\": 0, \"xPt\": 0}")]
    [InlineData("\"uri\": \"https://shop.example/\"", "\"target\": {\"page\": 0, \"xPt\": 0, \"yPt\": 0, \"zoom\": 1}")]
    public void The_reader_refuses_what_is_no_link(string written, string instead)
    {
        string json = IrJson.Write(WithLinks(new IrLink(Area, "https://shop.example/")));

        Assert.Throws<IrFormatException>(() => IrJson.Read(json.Replace(written, instead, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("https://shop.example/", true)]
    [InlineData("HTTP://shop.example", true)]
    [InlineData("mailto:sales@shop.example", true)]
    [InlineData("ftp://shop.example/", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("shop.example", false)]
    [InlineData("", false)]
    [InlineData(" https://shop.example/", false)]
    [InlineData("https://shop.example/a b", false)]
    [InlineData("https://shop.example/\n", false)]
    [InlineData("https://shop.example/ü", false)]
    public void Only_web_and_mail_addresses_in_visible_ASCII_may_stand_in_a_document(string address, bool valid)
    {
        Assert.Equal(valid, IrLinkUri.IsValid(address));

        IrValidationResult result = IrValidator.Validate(WithLinks(new IrLink(Area, address)));
        Assert.Equal(
            valid ? [] : [(IrValidationErrorCode.InvalidLinkUri, "pages[0].links[0].uri")],
            result.Errors.Select(static error => (error.Code, error.Path)));
    }

    [Fact]
    public void An_address_is_no_longer_than_a_string_of_a_PDF_A_file()
    {
        string longest = "https://".PadRight(IrLinkUri.MaxLength, 'a');

        Assert.True(IrLinkUri.IsValid(longest));
        Assert.False(IrLinkUri.IsValid(longest + "a"));
    }

    [Fact]
    public void The_validator_wants_one_target_that_is_there()
    {
        Assert.Equal(IrValidationErrorCode.LinkWithoutOneTarget, Single(new IrLink(Area)));
        Assert.Equal(
            IrValidationErrorCode.LinkWithoutOneTarget,
            Single(new IrLink(Area, "https://shop.example/", new IrDestination(0, 0, 0))));
        Assert.Equal(IrValidationErrorCode.UnknownLinkPage, Single(new IrLink(Area, Target: new IrDestination(1, 0, 0))));
        Assert.Equal(IrValidationErrorCode.UnknownLinkPage, Single(new IrLink(Area, Target: new IrDestination(-1, 0, 0))));
        Assert.Equal(IrValidationErrorCode.NonFiniteValue, Single(new IrLink(Area, Target: new IrDestination(0, double.NaN, 0))));
        Assert.Equal(IrValidationErrorCode.NegativeLength, Single(new IrLink(Area with { W = -1.0 }, "https://shop.example/")));

        static IrValidationErrorCode Single(IrLink link) => Assert.Single(IrValidator.Validate(WithLinks(link)).Errors).Code;
    }

    [Fact]
    public void The_version_has_to_be_the_one_the_pages_call_for()
    {
        DocumentIr linked = WithLinks(new IrLink(Area, "https://shop.example/"));

        Assert.Equal(
            IrValidationErrorCode.UnsupportedIrVersion,
            Assert.Single(IrValidator.Validate(linked with { IrVersion = "1.0" }).Errors).Code);
        Assert.Equal(
            IrValidationErrorCode.UnsupportedIrVersion,
            Assert.Single(IrValidator.Validate(IrFixtures.RoundtripMinimal() with { IrVersion = "1.1" }).Errors).Code);
    }

    [Fact]
    public void A_document_of_some_pages_keeps_the_jumps_between_them()
    {
        DocumentIr minimal = IrFixtures.RoundtripMinimal();
        IrPage page = minimal.Pages[0];
        DocumentIr document = minimal with
        {
            IrVersion = IrJson.IrVersionWithLinks,
            Pages =
            [
                page,
                page with { Links = [To(3), To(0), new IrLink(Area, "https://shop.example/")] },
                page,
                page with { Links = [To(0)] },
            ],
        };

        DocumentIr kept = IrLinks.WithPages(document, [1, 3], out IReadOnlyList<int> lost);

        Assert.Equal([1, 3], lost);
        Assert.Equal([To(1), new IrLink(Area, "https://shop.example/")], kept.Pages[0].Links!);
        Assert.Null(kept.Pages[1].Links);
        Assert.Equal("1.1", kept.IrVersion);
        Assert.True(IrValidator.Validate(kept).IsValid);

        // Nothing is left to click, so nothing of 1.1 is either.
        kept = IrLinks.WithPages(document, [3], out lost);
        Assert.Equal([3], lost);
        Assert.Equal("1.0", kept.IrVersion);

        static IrLink To(int page) => new(Area, Target: new IrDestination(page, 0.0, 50.0));
    }

    private static DocumentIr WithLinks(params IrLink[] links)
    {
        DocumentIr minimal = IrFixtures.RoundtripMinimal();
        return minimal with
        {
            IrVersion = IrJson.IrVersionWithLinks,
            Pages = [minimal.Pages[0] with { Links = links }],
        };
    }
}
