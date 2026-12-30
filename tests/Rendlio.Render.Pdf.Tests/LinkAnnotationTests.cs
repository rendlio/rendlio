using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §4.1's link areas, read out of the finished file, and <c>spec/fixtures/PDF/links</c>: three pages, a
/// web and a mail address, a jump forward and a jump back.
/// </summary>
public sealed class LinkAnnotationTests
{
    private const string Fixture = "PDF/links";

    [Theory]
    [InlineData(PdfProfile.Pdf17)]
    [InlineData(PdfProfile.PdfA2b)]
    public void Every_link_is_an_annotation_of_its_page(PdfProfile profile)
    {
        var file = new PdfFile(PdfEmission.Emit(Fixture, profile));
        PdfObject[] pages = [.. file.Objects.Where(static one => one.Type == "Page")];

        // The later one of two that overlap is written last, which puts it on top.
        string[] first = Annotations(file, pages[0]);
        Assert.Equal(4, first.Length);
        AssertArea(first[0], "[18 111 108 126]", @"/A<</Type/Action/S/URI/URI(https://shop.example/offer?no=12&lang=de#top)>>");
        AssertArea(first[1], "[18 95.75 108 110.75]", @"/A<</Type/Action/S/URI/URI(mailto:sales@shop.example?subject=Offer%20\(new\))>>");
        AssertArea(first[2], "[18 80.75 108 95.75]", $"/Dest[{pages[1].Number} 0 R/XYZ 36 145.5 null]");
        AssertArea(first[3], "[18 80.75 63 95.75]", "/A<</Type/Action/S/URI/URI(http://shop.example/)>>");

        AssertArea(
            Assert.Single(Annotations(file, pages[1])),
            "[36 130.5 126 145.5]",
            $"/Dest[{pages[0].Number} 0 R/XYZ 0 144 null]");

        Assert.DoesNotContain("/Annots", pages[2].Body, StringComparison.Ordinal);
    }

    [Fact]
    public void An_annotation_is_written_right_after_the_content_of_its_page()
    {
        // FS-07 §8.3: per page the page object, its content stream, its annotations.
        var file = new PdfFile(PdfEmission.Emit(Fixture));
        PdfObject page = file.Objects.First(static one => one.Type == "Page");

        Assert.Equal(
            [page.Number + 2, page.Number + 3, page.Number + 4, page.Number + 5],
            file.Objects.Where(static one => one.Type == "Annot").Take(4).Select(static one => one.Number));
    }

    [Fact]
    public void Links_paint_nothing()
    {
        DocumentIr document = PdfEmission.Input(Fixture);
        DocumentIr without = document with
        {
            IrVersion = IrJson.IrVersion,
            Pages = [.. document.Pages.Select(static page => page with { Links = null })],
        };

        Assert.Equal(ContentOf(without), ContentOf(document));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/x.txt")]
    [InlineData("shop.example")]
    [InlineData("https://shop.example/a b")]
    [InlineData("https://shop.example/\u00FC")]
    public void An_address_no_document_may_carry_is_refused_whoever_hands_it_over(string address)
    {
        DocumentIr document = PdfEmission.Input(Fixture);
        DocumentIr bad = document with
        {
            Pages = [document.Pages[0] with { Links = [new IrLink(new IrRect(0, 0, 10, 10), address)] }],
        };

        Assert.Throws<InvalidOperationException>(() => PdfEmission.Emit(bad));
    }

    [Fact]
    public void A_jump_to_a_page_that_is_not_there_is_refused()
    {
        DocumentIr document = PdfEmission.Input(Fixture);

        // The first page alone still leads to the second one.
        Assert.Throws<InvalidOperationException>(() => PdfEmission.Emit(document with { Pages = [document.Pages[0]] }));

        // What a selection of pages goes through takes it away.
        DocumentIr narrowed = IrLinks.WithPages(document, [0], out IReadOnlyList<int> lost);
        Assert.Equal([0], lost);
        Assert.Equal(3, Annotations(new PdfFile(PdfEmission.Emit(narrowed)), 0).Length);
    }

    [Fact]
    public void Playback_hands_over_the_links_of_a_page_after_its_ops()
    {
        DocumentIr document = PdfEmission.Input(Fixture);
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, PdfEmission.DeterministicMeta(document), PdfProfile.Pdf17, new Dictionary<int, PdfFontPayload>());

        Assert.Equal(document.Pages.SelectMany(static page => page.Links ?? []), recorder.Links);
        Assert.Equal(
            [
                nameof(IPdfEmitter.BeginPage),
                nameof(IPdfEmitter.FillRect),
                nameof(IPdfEmitter.FillRect),
                nameof(IPdfEmitter.Link),
                nameof(IPdfEmitter.Link),
                nameof(IPdfEmitter.Link),
                nameof(IPdfEmitter.Link),
                nameof(IPdfEmitter.EndPage),
            ],
            recorder.Calls.Skip(1).Take(8));
    }

    private static string ContentOf(DocumentIr document)
    {
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));
        IrPlayback.Play(document, emitter, PdfEmission.DeterministicMeta(document), PdfProfile.Pdf17, new Dictionary<int, PdfFontPayload>());
        return string.Join("\n", emitter.Pages);
    }

    private static string[] Annotations(PdfFile file, int page) =>
        Annotations(file, file.Objects.Where(static one => one.Type == "Page").ElementAt(page));

    /// <summary>The annotations a page names, in its order, without the white space between the tokens.</summary>
    private static string[] Annotations(PdfFile file, PdfObject page)
    {
        Match array = Regex.Match(page.Body, @"/Annots\s*\[([^\]]*)\]");
        Assert.True(array.Success, page.Body);
        return
        [
            .. Regex.Matches(array.Groups[1].Value, @"(\d+) 0 R").Select(reference => Regex.Replace(
                file.Object(int.Parse(reference.Groups[1].Value, CultureInfo.InvariantCulture)).Body,
                @"\s*([/\[\]<>])\s*",
                "$1")),
        ];
    }

    private static void AssertArea(string annotation, string rect, string leads)
    {
        Assert.Contains("/Type/Annot/Subtype/Link", annotation, StringComparison.Ordinal);
        Assert.Contains("/Rect" + rect, annotation, StringComparison.Ordinal);
        Assert.Contains("/Border[0 0 0]", annotation, StringComparison.Ordinal);

        // ISO 19005-2 §6.3.2: the Print flag and no other.
        Assert.Contains("/F 4", annotation, StringComparison.Ordinal);
        Assert.Contains(leads, annotation, StringComparison.Ordinal);
        Assert.NotEqual(annotation.Contains("/A<<", StringComparison.Ordinal), annotation.Contains("/Dest", StringComparison.Ordinal));
    }
}
