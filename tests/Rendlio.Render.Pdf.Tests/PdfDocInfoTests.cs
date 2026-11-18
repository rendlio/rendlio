using System.Text;
using System.Xml.Linq;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §9's DocInfo half: <see cref="PdfDocInfo"/>'s two stated contracts, the never-emitted row
/// over both halves of a produced document, and §7 row 2 over the one value whose two spellings in
/// the file genuinely differ.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a Producer other than §9's is emitted here.</b> Every fixture carries
/// <c>Rendlio Sheets 0.0.0</c>, which contains none of the three characters ISO 32000-1 §7.3.4.2
/// makes <see cref="PdfDocInfo.ProducerLiteral"/> escape and nothing outside the repertoire it
/// refuses — so both of that method's branches are unreachable from every committed input, and a
/// suite that only ever emits fixtures asserts neither. <see cref="PdfDocMeta.Producer"/> is a
/// member of the record ADR-001 §2 keeps writable at the seam, so the values below are reachable;
/// <c>Fs07PdfA2bChecklistTests</c> is where §9's own value is read off the produced documents.
/// </para>
/// <para>
/// <b>The escaped rows are also the only place the two escapers have to disagree.</b> A
/// parenthesis is escaped in a PDF literal string and is ordinary text in XML, so DocInfo and the
/// packet spell such a Producer differently and §7 row 2's "consistency" has to mean the decoded
/// value — which is the reading <c>Fs07PdfA2bChecklistTests.DocInfoText</c>'s remarks state for
/// <c>/Title</c> and which nothing had yet exercised on a value the emitter escapes itself.
/// </para>
/// </remarks>
public sealed class PdfDocInfoTests
{
    /// <summary>The fixture these rows are emitted over — no fonts, no alpha, no title.</summary>
    private const string Fixture = SpecFixtures.A2bVeraPdf;

    /// <summary>The <c>pdf:Producer</c> element of the XMP packet.</summary>
    private static readonly XName PdfProducer = XName.Get("Producer", "http://ns.adobe.com/pdf/1.3/");

    /// <summary>
    /// The three elements ADR-001 §A.5 measured PdfSharp's packet emitting empty, which FS-07 §9's
    /// never-emitted row makes absent — the packet-side spelling of
    /// <see cref="PdfDocInfo.NeverEmitted"/>'s three DocInfo keys.
    /// </summary>
    private static readonly (string Element, string Namespace)[] NeverEmittedElements =
    [
        ("creator", "http://purl.org/dc/elements/1.1/"),
        ("description", "http://purl.org/dc/elements/1.1/"),
        ("Keywords", "http://ns.adobe.com/pdf/1.3/"),
    ];

    /// <summary>The fixtures, discovered exactly as the checklist and the double-run gate discover them.</summary>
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

    /// <summary>Every fixture under both of FS-07 §7's profiles.</summary>
    public static TheoryData<string, PdfProfile> FixturesInBothProfiles
    {
        get
        {
            TheoryData<string, PdfProfile> data = [];
            foreach (string fixture in PdfEmission.DiscoverFixtures())
            {
                data.Add(fixture, PdfProfile.Pdf17);
                data.Add(fixture, PdfProfile.PdfA2b);
            }

            return data;
        }
    }

    /// <summary>Producer values outside printable ASCII, with the code point the refusal names.</summary>
    /// <remarks>
    /// The four are the four reasons a value leaves the repertoire: a C0 control, the DEL character
    /// one past <c>~</c>, a Latin-1 letter that a byte-oriented writer would happily truncate, and a
    /// character above U+00FF that needs the UTF-16BE spelling ISO 32000-1 §7.9.2.2 defines and this
    /// front does not have.
    /// </remarks>
    public static TheoryData<string, string> ProducersOutsidePrintableAscii
    {
        get
        {
            const char Bell = (char)0x07;
            const char Delete = (char)0x7F;

            return new TheoryData<string, string>
            {
                { "Rendlio Sheets 1.0" + Bell, "U+0007" },
                { "Rendlio Sheets 1.0" + Delete, "U+007F" },
                { "Rendlio Sheets 1.0-café", "U+00E9" },
                { "Rendlio Sheets 1.0 — rc", "U+2014" },
            };
        }
    }

    [Fact]
    public void The_section_9_value_needs_no_escape_and_gets_none()
    {
        // The happy path, stated against the value FS-07 §9 actually fixes: a product name and a
        // semantic version are parentheses-free, so the literal is the value between two brackets
        // and every byte of it is ASCII.
        byte[] literal = PdfDocInfo.ProducerLiteral(PdfEmission.Producer);

        Assert.Equal("(" + PdfEmission.Producer + ")", Encoding.ASCII.GetString(literal));
        Assert.All(literal, static value => Assert.InRange(value, (byte)0x20, (byte)0x7E));
    }

    [Theory]
    [InlineData("Rendlio Sheets 1.0 (build 42)", "(Rendlio Sheets 1.0 \\(build 42\\))")]
    [InlineData("Rendlio Sheets 1.0)", "(Rendlio Sheets 1.0\\))")]
    [InlineData("Rendlio Sheets 1.0 \\ 42", "(Rendlio Sheets 1.0 \\\\ 42)")]
    [InlineData("()\\", "(\\(\\)\\\\)")]
    public void The_three_characters_ISO_32000_1_needs_escaped_are_escaped(string producer, string expected)
    {
        // ISO 32000-1 §7.3.4.2's three, and the writer's own remarks say the rule is a property of
        // the writer rather than of the one string it is used on today — so this is the row that
        // makes that true rather than merely stated. An unbalanced `)` is its own row because it is
        // the one a reader stops at: unescaped, it would close the literal early and leave the rest
        // of the value as dictionary syntax.
        Assert.Equal(expected, Encoding.ASCII.GetString(PdfDocInfo.ProducerLiteral(producer)));
    }

    [Theory]
    [MemberData(nameof(ProducersOutsidePrintableAscii))]
    public void A_Producer_outside_printable_ASCII_is_refused_and_the_message_names_the_code_point(
        string producer,
        string codePoint)
    {
        // The other branch, and the one the alternative would hide: a writer that encoded such a
        // value would need ISO 32000-1 §7.9.2.2's second spelling of a text string, and
        // PdfDocInfo's remarks decline to grow one. Refusing is FS-00 §10 — the deviation is
        // reported at the moment of decision rather than resolved silently.
        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => PdfDocInfo.ProducerLiteral(producer));

        Assert.Contains(codePoint, thrown.Message, StringComparison.Ordinal);
        Assert.Contains("outside printable ASCII", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("Rendlio Sheets <semver>", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_Producer_is_refused_by_the_argument_check_rather_than_written_as_an_empty_literal()
    {
        // FS-07 §9 has no "omit Producer" case — Title is the only row with one — so a null here is
        // a caller error, and `()` would be a document claiming an empty producer.
        ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(
            () => PdfDocInfo.ProducerLiteral(null!));

        Assert.Equal("producer", thrown.ParamName);
    }

    [Theory]
    [InlineData("Rendlio Sheets 1.0", false)]
    [InlineData("Rendlio Sheets 1.0.0-rc.1+build.42", true)]
    [InlineData("Rendlio Sheets 1.0 (build 42)", true)]
    [InlineData("Rendlio Sheets 1.0 \\ 42", true)]
    public void A_Producer_of_another_length_is_spliced_in_and_the_file_still_describes_itself(
        string producer,
        bool longer)
    {
        // PdfBytes.ReplaceRange moves every xref entry after the value it replaced and rewrites
        // `startxref`, and until this row every emission replaced the Producer with a value of
        // exactly its own length — so the arithmetic ran with a delta of zero on every fixture and
        // both directions of it were unexercised. `longer` is asserted rather than assumed so a
        // future edit to §9's pinned value cannot quietly leave all four rows on one side.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        byte[] baseline = Emit(document, meta);
        byte[] pdf = Emit(document, meta with { Producer = producer });

        Assert.Equal(longer, pdf.Length > baseline.Length);

        // ADR-001 Addendum A arm 6's check, over the file this test produced: every in-use entry's
        // offset lands on its own `N 0 obj` header. The emitter runs it too, so this is the
        // corroboration that the bytes handed back are the bytes it checked.
        PdfBytes.RefuseAnXrefThatNoLongerDescribesTheFile(pdf);

        // And a second reader walks it: PdfFile reads the table itself and resolves every object
        // through it, so an entry pointing one byte past its header surfaces here rather than in a
        // validator's log.
        var file = new PdfFile(pdf);
        Assert.NotEmpty(file.Objects);

        // Byte-for-byte reproducible, which is FS-07 §8 over an input the fixtures do not carry.
        Assert.Equal(pdf, Emit(document, meta with { Producer = producer }));
    }

    [Theory]
    [InlineData("Rendlio Sheets 1.0")]
    [InlineData("Rendlio Sheets 1.0.0-rc.1+build.42")]
    [InlineData("Rendlio Sheets 1.0 (build 42)")]
    [InlineData("Rendlio Sheets 1.0 \\ 42")]
    public void Row_2_holds_over_a_Producer_the_two_halves_of_the_file_spell_differently(string producer)
    {
        // FS-07 §7 row 2 requires DocInfo and XMP to agree on Producer. On every fixture the two
        // spellings are identical, so the row passes on a comparison of two copies of one string;
        // on the rows below the DocInfo copy is escaped by PdfDocInfo and the packet copy is not
        // (XML needs no escape for a parenthesis or a backslash), and what has to match is the
        // decoded value. Both sides are read by something other than the writer — a regex over the
        // literal's syntax, and XDocument over the packet.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Producer = producer };

        var file = new PdfFile(Emit(document, meta));

        string literal = Assert.IsType<string>(PdfFile.LiteralString(file.Info.Body, PdfDocInfo.ProducerKey));
        Assert.Equal(producer, UnescapeLiteral(literal));

        Assert.Equal(producer, XDocument.Parse(Packet(file)).Descendants(PdfProducer).Single().Value);
    }

    [Theory]
    [MemberData(nameof(FixturesInBothProfiles))]
    public void FS_07_9s_never_emitted_row_holds_in_DocInfo(string fixtureId, PdfProfile profile)
    {
        // "Subject, Keywords, Author — never emitted. Assert their absence; an empty string is not
        // absence." PdfDocInfo.NeverEmitted is that list as data and its remarks call it "for the
        // assertion that walks a produced file"; this is that assertion. Read over the DocInfo
        // dictionary rather than over the whole file, because /Keywords inside a Flate stream is
        // arithmetic rather than evidence — the same reading Fs07PdfA2bChecklistTests' row 8 makes.
        var file = new PdfFile(PdfEmission.Emit(fixtureId, profile));
        string docInfo = file.Info.Dictionary;

        foreach (string key in PdfDocInfo.NeverEmitted)
        {
            Assert.DoesNotContain(key, docInfo, StringComparison.Ordinal);
        }

        // The control: the reader is looking at a DocInfo dictionary that does carry the rows §9
        // says to emit, so the absences above are absences rather than an empty read.
        Assert.Contains(PdfDocInfo.ProducerKey, docInfo, StringComparison.Ordinal);
        Assert.Contains("/Creator", docInfo, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void FS_07_9s_never_emitted_row_holds_in_the_packet(string fixtureId)
    {
        // The packet half, and the one ADR-001 §A.5 named: PdfSharp's packet carried an empty
        // `pdf:Keywords`, an empty `dc:creator` and an empty `dc:description`, and an empty element
        // IS emitted. Replacing the packet met that by construction — this is the assertion that
        // says so, over every fixture, in the profile the checklist reads.
        //
        // Asserted on the parsed tree rather than on the text: an element absent from the tree is
        // the claim, and a text search for `dc:creator` would also answer "absent" for a packet
        // that carried it under a different prefix bound to the same namespace.
        var file = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));
        var parsed = XDocument.Parse(Packet(file));

        foreach ((string element, string ns) in NeverEmittedElements)
        {
            Assert.Empty(parsed.Descendants(XName.Get(element, ns)));
        }

        // The control: this packet does carry the element §9 puts beside the three, so an empty
        // descendant set is a fact about the packet rather than about the reader.
        Assert.Single(parsed.Descendants(PdfProducer));
    }

    [Fact]
    public void An_empty_Title_is_emitted_by_both_halves_because_an_empty_string_is_not_absence()
    {
        // FS-07 §9's Title row has exactly one omission case — the IR carries none — and its
        // never-emitted row draws the line this test is on: an empty string is a value, so a
        // document whose IR carries one gets an empty entry in DocInfo and an empty `dc:title` in
        // the packet. What row 2 forbids is the two halves landing in DIFFERENT arms, which is what
        // this asserts; whether an empty title should reach the emitter at all is FS-08 §3's, above
        // this seam.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = string.Empty };

        var file = new PdfFile(Emit(document, meta));
        var parsed = XDocument.Parse(Packet(file));

        var dcTitle = XName.Get("title", "http://purl.org/dc/elements/1.1/");
        Assert.Equal(string.Empty, Assert.Single(parsed.Descendants(dcTitle)).Value);
        Assert.Equal(string.Empty, PdfFile.LiteralString(file.Info.Body, "/Title"));
    }

    /// <summary>Emits one document under <see cref="PdfProfile.PdfA2b"/> with metadata the caller chose.</summary>
    /// <param name="document">The display list.</param>
    /// <param name="meta">The metadata.</param>
    /// <returns>The PDF bytes.</returns>
    private static byte[] Emit(DocumentIr document, PdfDocMeta meta) => PdfEmission.Emit(
        document,
        meta,
        deterministic: true,
        PdfProfile.PdfA2b,
        PdfEmission.PayloadsFor(Fixture, document));

    /// <summary>The XMP packet of one produced document, as text.</summary>
    /// <param name="file">The document.</param>
    /// <returns>The packet.</returns>
    private static string Packet(PdfFile file) => Encoding.UTF8.GetString(
        PdfStreams.StreamBytes(file, Assert.IsType<PdfObject>(file.XmpMetadata)));

    /// <summary>
    /// Reverses ISO 32000-1 §7.3.4.2's backslash escape, which is the only one
    /// <see cref="PdfDocInfo.ProducerLiteral"/> emits.
    /// </summary>
    /// <param name="literal">The literal string's body, brackets excluded.</param>
    /// <returns>The value it spells.</returns>
    private static string UnescapeLiteral(string literal)
    {
        var value = new StringBuilder(literal.Length);
        for (int index = 0; index < literal.Length; index++)
        {
            // A backslash escapes the byte after it and no other sequence is written, so the next
            // character is taken verbatim rather than looked up in §7.3.4.2's table — an escape
            // this front does not emit reaching here would be a defect in the writer, and copying
            // the byte keeps this reader from being a second implementation of one.
            if (literal[index] == '\\' && index + 1 < literal.Length)
            {
                index++;
            }

            value.Append(literal[index]);
        }

        return value.ToString();
    }
}
