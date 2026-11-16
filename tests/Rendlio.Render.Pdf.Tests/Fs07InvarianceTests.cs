using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8's guarantee restated over the inputs that vary between hosts and callers without being
/// part of the display list: the host's culture, the offset a clock reading arrives with, and the
/// text of the title. None of them may move a byte, and none of them may make the emitter refuse a
/// document it would otherwise write.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these are separate rows from the double-run gate.</b> Two emissions in one process share
/// one culture and one title, so byte identity between them says nothing about either; and the
/// committed digest is taken on hosts whose culture formats numbers the invariant way, so a
/// culture-dependent spelling would move the digest only on a machine nobody pins on. The rows here
/// put the varying input into the same process as the pin and compare against it directly.
/// </para>
/// <para>
/// <b>The hostile culture is the assembly's standing one</b>, <see cref="HostileCulture"/>: a clone
/// of the invariant culture with comma decimals, dot groups and unusual signs, self-checked so that
/// a green here cannot be a culture that never arrived. It moves number formatting only — a date
/// written with an all-numeric format string is inert under it — which is why the date row below
/// varies the clock's offset rather than the culture.
/// </para>
/// </remarks>
public class Fs07InvarianceTests
{
    /// <summary>The two-page fixture every row here starts from.</summary>
    private const string Fixture = "PDF/deterministic-double-run";

    /// <summary>
    /// ISO 216 A4 in points, fractional on both sides. The fixture's own pages are whole numbers of
    /// points, which no decimal separator can touch, so they cannot show whether the page box is
    /// formatted by the host or by the specification.
    /// </summary>
    private const double A4WidthPt = 595.276;

    /// <summary>The other A4 side; see <see cref="A4WidthPt"/>.</summary>
    private const double A4HeightPt = 841.89;

    /// <summary>The fixtures, discovered the way the double-run gate discovers them.</summary>
    public static TheoryData<string> Fixtures
    {
        get
        {
            TheoryData<string> data = [];
            foreach (string fixture in PdfEmission.DiscoverFixtures())
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    [Fact]
    public void An_A4_document_under_a_comma_decimal_culture_is_byte_identical_to_the_invariant_emission()
    {
        // The content stream's numbers are PdfContentWriter's and are already held to FS-07 §8 under
        // this culture by ClipNestingFixtureTests. What no row held is everything PdfSharp
        // serialises around the streams — the page box above all — and the fixture's whole-number
        // page sides would have let a culture-dependent /MediaBox pass unseen. A4 is an ordinary
        // page size with a fractional part on both sides, so it is the input that would come out
        // with a comma if anything on that route let the host decide.
        DocumentIr document = A4(PdfEmission.Input(Fixture));
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        byte[] invariant = PdfEmission.Emit(document, meta, deterministic: true);
        byte[] hostile = [];
        HostileCulture.Run(() => hostile = PdfEmission.Emit(document, meta, deterministic: true));

        Assert.Equal(invariant, hostile);

        // And the fractional sides reached the file as dot-decimal text, so the identity above is
        // the FS-00 §6 spelling and not two spellings that happened to agree. The exact digit count
        // after the point is PdfSharp's to choose; the dot and the leading digits are not.
        var file = new PdfFile(invariant);
        IReadOnlyList<PdfObject> pages = [.. file.Objects.Where(o => string.Equals(o.Type, "Page", StringComparison.Ordinal))];
        Assert.Equal(document.Pages.Count, pages.Count);
        Assert.All(pages, page => Assert.Matches(@"/MediaBox\[0 0 595\.27[0-9]* 841\.89?[0-9]*\]", page.Body));

        // The flip prefix is written from the same height by PdfContentWriter, so a page box and a
        // content stream that disagreed about the page's height would show here as two spellings.
        PdfObject first = file.Objects.First(o => o.HasStream && o.Type is null);
        Assert.StartsWith("1 0 0 -1 0 841.89 cm", PdfStreams.InflateToText(PdfStreams.StreamBytes(file, first)), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_fixture_emitted_under_a_comma_decimal_culture_matches_its_committed_digest(string fixtureId)
    {
        // The cross-platform pin, re-taken under a culture that would spell every fractional
        // operand with a comma if anything on the route let the host decide. The Windows run and the
        // Ubuntu run that assert this digest both run under the invariant culture, so without this
        // row a culture-dependent byte would be invisible to the gate and visible only on a
        // user's machine — the one place FS-07 §8 cannot afford it.
        string? pinned = PdfEmission.PinnedDigest(fixtureId);
        Assert.True(
            pinned is not null,
            fixtureId + " has no " + PdfEmission.DigestFileName + "; Fs07DoubleRunGateTests says how to add one.");

        string digest = string.Empty;
        HostileCulture.Run(() => digest = PdfEmission.Sha256(PdfEmission.Emit(fixtureId)));

        Assert.Equal(pinned, digest);
    }

    [Fact]
    public void The_dates_are_written_from_the_instant_and_not_from_the_offset_they_arrived_with()
    {
        // FS-07 §8.1 is a statement about an instant. PdfDocMeta carries DateTimeOffset, so a caller
        // in another zone can hand over the pinned instant spelled with its own offset, and the
        // document has to be the deterministic one byte for byte — not one whose DocInfo names the
        // same moment in another spelling. PdfDates.Format is tested for this on its own; this is
        // the row that says the emitter routes both dates through it and through nothing else.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);
        PdfDocMeta offset = meta with
        {
            CreationDate = new DateTimeOffset(2000, 1, 1, 1, 0, 0, TimeSpan.FromHours(1)),
            ModDate = new DateTimeOffset(1999, 12, 31, 19, 0, 0, TimeSpan.FromHours(-5)),
        };

        Assert.Equal(
            PdfEmission.Emit(document, meta, deterministic: true),
            PdfEmission.Emit(document, offset, deterministic: true));
    }

    [Theory]
    [InlineData("endobj")]
    [InlineData("endstream")]
    [InlineData("stream")]
    [InlineData("trailer")]
    [InlineData("startxref")]
    [InlineData("xref")]
    [InlineData("%%EOF")]
    [InlineData("7 0 obj")]
    [InlineData("/Metadata 3 0 R")]
    [InlineData("Quarterly report - endobj codes, appendix B")]
    public void A_title_that_spells_a_PDF_keyword_is_emitted_and_reproduces(string title)
    {
        // FS-07 §9 makes /Title caller-controlled — IrMeta.Title verbatim or the input filename stem
        // — and PdfSharp writes it twice: escaped into DocInfo's literal string, and raw into the
        // packet's dc:title inside the metadata object, where the emitter escapes it after the save
        // (Fs07DeterminismTests measures both). None of the titles below carries an XML
        // metacharacter, so the escape is a no-op on every one of them and what is under test here
        // is the PDF-structure reading alone. The emitter reads its own saved bytes back to reach
        // that object, so the words a PDF reader steers by are exactly the titles a reader could
        // mistake for structure. Every
        // one of them is a legal title — a workbook named `endobj.xlsx` included — and the answer to
        // each has to be the answer for any other title: written, both ids set, reproducible.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = title };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(2, emitter.UuidsReplaced);
        Assert.Equal(pdf, PdfEmission.Emit(document, meta, deterministic: true));

        // Read off the whole file rather than through PdfFile: a title spelling `endobj` is also a
        // title the test oracle's own object reader would stop at, and this row is about the
        // emitter. None of these titles carries a character PdfSharp escapes in a literal string,
        // and none carries one above U+00FF: measured on the built emitter, a title with an em dash
        // in it comes out of DocInfo as a UTF-16BE hex string (`/Title<FEFF0051...2014...>`), which
        // the literal-string pattern below would never see — the embedded-word row was first
        // written with one and red on that pattern alone, after the emitter had stopped refusing
        // the title. A_title_outside_ASCII_reproduces_and_reaches_the_packet_as_UTF_8 is the row
        // for a non-ASCII title, and it reads the packet rather than DocInfo for that reason.
        string text = Encoding.Latin1.GetString(pdf);
        Assert.Matches(@"/Title\s*\(" + Regex.Escape(title) + @"\)", text);

        string uuid = "uuid:" + PdfDocumentId.Uuid(meta.DocumentId);
        Assert.Contains("<xmpMM:DocumentID>" + uuid + "</xmpMM:DocumentID>", text, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>" + uuid + "</xmpMM:InstanceID>", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_title_outside_ASCII_reproduces_and_reaches_the_packet_as_UTF_8()
    {
        // `Umsätze.xlsx` is an ordinary input, and the two copies PdfSharp writes of its stem take
        // two encodings: DocInfo's literal string in PDF's own, the packet's dc:title in UTF-8. The
        // §A.4 rewrite searches that packet as ISO-8859-1 text, one byte to one character, so a
        // multi-byte title ahead of the ids must neither shift the anchors nor be mistaken for one.
        const string Title = "Übersicht Q3 – Umsätze in €";
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = Title };

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(document, meta, deterministic: true, emitter);

        Assert.Equal(2, emitter.UuidsReplaced);
        Assert.Equal(pdf, PdfEmission.Emit(document, meta, deterministic: true));

        var file = new PdfFile(pdf);
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);

        // The packet is UTF-8 and the oracle decodes ISO-8859-1, so the title reads back as one
        // Latin-1 character per UTF-8 byte — which is the measurement, pinned: the day PdfSharp
        // writes the packet in another encoding, the rewrite's byte arithmetic needs re-reading.
        Assert.Contains(Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(Title)), packet.Body, StringComparison.Ordinal);

        string uuid = "uuid:" + PdfDocumentId.Uuid(meta.DocumentId);
        Assert.Contains("<xmpMM:DocumentID>" + uuid + "</xmpMM:DocumentID>", packet.Body, StringComparison.Ordinal);
        Assert.Contains("<xmpMM:InstanceID>" + uuid + "</xmpMM:InstanceID>", packet.Body, StringComparison.Ordinal);
    }

    /// <summary>The fixture's pages at A4, ops unchanged.</summary>
    /// <param name="document">The fixture's display list.</param>
    /// <returns>The same document over A4 pages.</returns>
    private static DocumentIr A4(DocumentIr document) => document with
    {
        Pages = [.. document.Pages.Select(page => page with { WidthPt = A4WidthPt, HeightPt = A4HeightPt })],
    };
}
