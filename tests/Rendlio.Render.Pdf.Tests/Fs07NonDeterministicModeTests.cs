using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8.6: non-deterministic mode differs <b>only</b> in real UTC timestamps and a
/// crypto-random <c>DocumentId</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Tested as an equivalence, because that is what the clause is.</b> "Differs only in" is a
/// statement about the <em>whole</em> file: any other difference — an object order that moved, a
/// stream that compressed differently, a producer string that grew a build stamp — is a second
/// divergence, and a test that only checked the dates and the ids would pass over every one of
/// them. So both documents are emitted from one display list and the byte difference between them
/// is located and attributed. That assertion is what stops a second divergence appearing later
/// without anyone noticing.
/// </para>
/// <para>
/// <b>Both values come from the boundary, and this file is the boundary.</b> §8.6 says the clock and
/// the entropy are injected, never engine code, and FS-00 §9's RENDLIO002 makes the point
/// structurally: nothing under <c>src/Rendlio.*</c> may name <c>DateTime.Now</c>,
/// <c>System.Random</c> or <c>Guid.NewGuid</c>. The two values below are a real UTC timestamp and
/// <see cref="RandomNumberGenerator"/> output, produced here in a test project — which is where the
/// injection has to be visible if it is real.
/// </para>
/// <para>
/// <b>Why the timestamp is not <c>DateTimeOffset.UtcNow</c>.</b> A test whose input is the current
/// second cannot say which bytes moved because the clock advanced and which moved because the
/// emitter changed; and the difference regions have to be located by comparing two files, so both
/// runs need the same non-deterministic values. The clock is therefore <em>stubbed as a real
/// clock would read</em> — a whole second, in UTC, well away from §8.1's pinned instant — and
/// <see cref="A_real_clock_reading_is_what_the_stub_stands_in_for"/> is the row that ties the stub
/// to an actual reading.
/// </para>
/// </remarks>
public class Fs07NonDeterministicModeTests
{
    /// <summary>The two-page fixture, so the comparison runs over more than one content stream.</summary>
    private const string Fixture = "PDF/deterministic-double-run";

    /// <summary>
    /// What an injected clock reads in the non-deterministic arm: a fixed instant that is not
    /// §8.1's, so a difference at the dates is visible and reproducible.
    /// </summary>
    private static DateTimeOffset InjectedClock => new(2026, 9, 2, 17, 24, 5, TimeSpan.Zero);

    [Fact]
    public void The_mode_bit_alone_changes_nothing_the_emitter_writes()
    {
        // The strongest form of §8.6, and the reason it can be stated so simply: this emitter's
        // determinism is a property of its inputs, so handing over one PdfDocMeta and flipping only
        // IrMeta.Deterministic must produce the same file. A flag that had quietly grown a second
        // behaviour — a build stamp, a different filter, an extra object "because we can afford to
        // be non-deterministic here" — is exactly the second divergence this file exists to catch,
        // and it would not show up in the region comparison below because it would be in BOTH arms.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        Assert.Equal(
            PdfEmission.Emit(document, meta, deterministic: true),
            PdfEmission.Emit(document, meta, deterministic: false));
    }

    [Fact]
    public void The_difference_between_the_two_modes_is_confined_to_the_dates_and_the_ids()
    {
        // The equivalence. Both files are emitted from one display list; the only inputs that differ
        // are §8.6's two. Every byte range in which they disagree then has to fall inside one of the
        // four places those two values are written — DocInfo's two dates, the trailer's /ID pair,
        // and the packet's two XMP ids — and any range outside them is a divergence §8.6 forbids.
        DocumentIr document = PdfEmission.Input(Fixture);

        byte[] deterministic = PdfEmission.Emit(document, PdfEmission.DeterministicMeta(document), true);
        byte[] real = PdfEmission.Emit(document, NonDeterministicMeta(document), true);

        // Equal length first: a length change would shift every range and make the attribution below
        // meaningless. It holds because a PDF date and a hex /ID entry are fixed-width for these
        // inputs, which is what makes the comparison possible at all.
        Assert.Equal(deterministic.Length, real.Length);

        var expected = new PdfFile(deterministic);
        List<(int Start, int End)> allowed = AllowedRegions(expected);
        List<(int Start, int End)> differing = DifferingRuns(deterministic, real);

        Assert.NotEmpty(differing);
        foreach ((int start, int end) in differing)
        {
            Assert.True(
                allowed.Any(region => start >= region.Start && end <= region.End),
                Unattributed(deterministic, real, start, end, allowed));
        }
    }

    [Fact]
    public void Each_of_the_four_id_and_date_regions_actually_moves()
    {
        // The other half of the equivalence, and the one that stops it passing vacuously. The test
        // above says nothing outside the four regions moved; without this one it would also pass over
        // an emitter that ignored the injected values entirely and produced two identical files.
        DocumentIr document = PdfEmission.Input(Fixture);

        var deterministic = new PdfFile(PdfEmission.Emit(document, PdfEmission.DeterministicMeta(document), true));
        var real = new PdfFile(PdfEmission.Emit(document, NonDeterministicMeta(document), true));

        Assert.NotEqual(
            PdfFile.LiteralString(deterministic.Info.Body, "/CreationDate"),
            PdfFile.LiteralString(real.Info.Body, "/CreationDate"));
        Assert.NotEqual(
            PdfFile.LiteralString(deterministic.Info.Body, "/ModDate"),
            PdfFile.LiteralString(real.Info.Body, "/ModDate"));
        Assert.NotEqual(deterministic.DocumentIds[0], real.DocumentIds[0]);

        // And the packet's ids follow the id, as §8.2's last sentence requires: "in non-deterministic
        // mode both follow the random DocumentId of item 6 and are equal for the same reason".
        PdfObject packet = Assert.IsType<PdfObject>(real.XmpMetadata);
        string uuid = "uuid:" + PdfDocumentId.Uuid(Convert.FromHexString(real.DocumentIds[0]));
        Assert.Contains("xmpMM:DocumentID>" + uuid, packet.Body, StringComparison.Ordinal);
        Assert.Contains("xmpMM:InstanceID>" + uuid, packet.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_crypto_random_document_id_is_what_the_other_mode_hands_over()
    {
        // §8.6's second value, from the source §8.6 names, exercised rather than described: two
        // draws differ, and each is the length PdfDocMeta requires. RandomNumberGenerator is a
        // boundary API and this project is not in RENDLIO002's scope; the engine's own copy of this
        // call would be a build error, which is the analyzer doing its job rather than an
        // inconvenience.
        byte[] first = RandomNumberGenerator.GetBytes(PdfDocMeta.DocumentIdLength);
        byte[] second = RandomNumberGenerator.GetBytes(PdfDocMeta.DocumentIdLength);

        Assert.Equal(PdfDocMeta.DocumentIdLength, first.Length);
        Assert.NotEqual(first, second);

        // And a document built on one of them is emittable — the id is opaque to the emitter, which
        // is the property that makes §8.6's "differs only in" achievable in the first place.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { DocumentId = first };

        Assert.NotEmpty(PdfEmission.Emit(document, meta, deterministic: false));
    }

    [Fact]
    public void The_XMP_packet_echoes_the_DocInfo_dates()
    {
        // Found by the equivalence above failing, and worth its own row because it is a FS-07 §7
        // row 2 finding rather than a §8 one: "DocInfo <-> XMP consistency (Title, Producer,
        // Creator, dates) — both generated from one PdfDocMeta". PdfSharp's self-generated packet
        // reads the DATES back out of the DocInfo entries this emitter wrote, so that half of row 2
        // holds by construction and the PDF/A child inherits it rather than having to build it.
        //
        // ADR-001 Addendum A §A.5 is explicit that the packet's CONTENT is still criterion 1's
        // territory — this row says nothing about /Producer, which arm 4 measured as never ours, or
        // about the absent pdfaid. It says the dates agree, and it will redden if they stop.
        DocumentIr document = PdfEmission.Input(Fixture);

        var file = new PdfFile(PdfEmission.Emit(document, NonDeterministicMeta(document), true));
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);
        string iso = Iso8601(InjectedClock);

        Assert.Contains("<xmp:CreateDate>" + iso, packet.Body, StringComparison.Ordinal);
        Assert.Contains("<xmp:ModifyDate>" + iso, packet.Body, StringComparison.Ordinal);
        Assert.Equal(PdfDates.Format(InjectedClock), PdfFile.LiteralString(file.Info.Body, "/CreationDate"));

        // TWO date entries and not three, which is a measurement and not a reading of the XMP
        // specification: xmp:MetadataDate is a standard property and PdfSharp 6.2's packet does not
        // write one. Asserted rather than described, because AllowedRegions below names the date
        // spellings §8.6 permits a difference in — a third timestamp appearing in a package bump
        // would be a fifth spelling nobody had named, and this is the row that would say so first.
        Assert.Contains("<xmp:CreatorTool>", packet.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("MetadataDate", packet.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_real_clock_reading_is_what_the_stub_stands_in_for()
    {
        // The stub above is a fixed instant so that two runs can be compared; this is the row that
        // says a real reading is the same shape and would land in the same bytes. A real clock is
        // read here, in a test project, and only its FORM is asserted — nothing about the value,
        // which is why this row cannot flake.
        string real = PdfDates.Format(DateTimeOffset.UtcNow);

        Assert.Equal(PdfDates.DeterministicText.Length, real.Length);
        Assert.StartsWith("D:", real, StringComparison.Ordinal);
        Assert.EndsWith("Z", real, StringComparison.Ordinal);
        Assert.NotEqual(PdfDates.DeterministicText, real);
    }

    /// <summary>
    /// §8.6's metadata: the injected clock in both dates and a fixed stand-in for a crypto-random
    /// id, so the comparison can run twice and see the same difference.
    /// </summary>
    /// <param name="document">The fixture's display list.</param>
    /// <returns>The metadata.</returns>
    private static PdfDocMeta NonDeterministicMeta(DocumentIr document) =>
        PdfEmission.DeterministicMeta(document) with
        {
            CreationDate = InjectedClock,
            ModDate = InjectedClock,

            // A crypto-random draw is what ships (see the test above); a fixed value is what a
            // two-file comparison needs. It shares no byte with the deterministic arm's id, so every
            // /ID and UUID position is expected to move.
            DocumentId = [.. Enumerable.Range(0, PdfDocMeta.DocumentIdLength).Select(i => (byte)(0xA5 ^ i))],
        };

    /// <summary>
    /// The byte ranges §8.6 permits a difference in — the value spans themselves, located by
    /// searching the deterministic file for the exact text each of §8.6's two values is written
    /// with.
    /// </summary>
    /// <param name="file">The deterministic file, whose offsets both files share.</param>
    /// <returns>The permitted ranges, as half-open offsets into the file.</returns>
    /// <remarks>
    /// <para>
    /// <b>Value spans and not whole objects, because a whole object would hide a divergence.</b>
    /// Permitting all of DocInfo would permit a <c>/Producer</c> that grew a build stamp; permitting
    /// all of the trailer would permit a changed <c>/Size</c>. Searching for the value's own text
    /// instead makes the permission exactly as wide as the value: every one of these spans is a
    /// place §8.6's clock or §8.6's id was written, and nothing else is permitted at all.
    /// </para>
    /// <para>
    /// <b>Four spellings, and the fourth is a measured finding rather than a guess.</b> The two
    /// obvious ones are DocInfo's PDF date and the trailer's <c>/ID</c> hex. The third is the XMP
    /// <c>uuid:</c> literal. The fourth was found by this test failing: PdfSharp's own XMP packet
    /// carries <c>xmp:CreateDate</c> and <c>xmp:ModifyDate</c> as ISO-8601 timestamps <em>read back
    /// out of the DocInfo entries we wrote</em> — so DocInfo and XMP agree about the dates by
    /// construction, which is FS-07 §7 row 2's requirement met for free and is recorded in
    /// <see cref="The_XMP_packet_echoes_the_DocInfo_dates"/>. They are timestamps, so they are inside
    /// what §8.6 permits; they had to be named for the permission to reach them. <b>Two entries and
    /// not three</b>: the packet writes no <c>xmp:MetadataDate</c>, which is why the ISO-8601 needle
    /// below is bounded at two occurrences rather than three — the count is measured off the produced
    /// file, and <see cref="The_XMP_packet_echoes_the_DocInfo_dates"/> asserts the absence that makes
    /// it two.
    /// </para>
    /// </remarks>
    private static List<(int Start, int End)> AllowedRegions(PdfFile file)
    {
        string text = System.Text.Encoding.Latin1.GetString(file.Bytes);
        List<(int Start, int End)> regions = [];

        // The two values, in every spelling the file writes them in. The counts are asserted so the
        // permission cannot silently become empty — a needle that stopped matching would make the
        // caller's loop pass over nothing.
        Add(PdfDates.DeterministicText, atLeast: 2);
        Add(Iso8601(PdfDates.DeterministicInstant), atLeast: 2);
        Add(Convert.ToHexString(ExpectedDocumentId()), atLeast: 2);
        Add("uuid:" + PdfDocumentId.Uuid(ExpectedDocumentId()), atLeast: 2);

        return regions;

        void Add(string needle, int atLeast)
        {
            int found = 0;
            int at = 0;
            while ((at = text.IndexOf(needle, at, StringComparison.Ordinal)) >= 0)
            {
                regions.Add((at, at + needle.Length));
                found++;
                at += needle.Length;
            }

            Assert.True(
                found >= atLeast,
                $"'{needle}' occurs {found.ToString(CultureInfo.InvariantCulture)} times in the "
                + $"deterministic emission, and at least {atLeast.ToString(CultureInfo.InvariantCulture)} "
                + "were expected. §8.6's permitted regions are located by searching for the values "
                + "themselves, so a spelling that stopped matching would widen nothing and quietly "
                + "narrow the comparison instead.");
        }
    }

    /// <summary>The deterministic arm's document id, which both arms' region search is keyed on.</summary>
    /// <returns>The 16 bytes.</returns>
    private static byte[] ExpectedDocumentId() =>
        PdfEmission.DocumentIdFrom(PdfEmission.Input(Fixture));

    /// <summary>One instant in the ISO-8601 form XMP writes it in.</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>e.g. <c>2000-01-01T00:00:00Z</c>.</returns>
    private static string Iso8601(DateTimeOffset instant) => instant
        .ToUniversalTime()
        .ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    /// <summary>The maximal runs of differing bytes between two equal-length buffers.</summary>
    /// <param name="left">One buffer.</param>
    /// <param name="right">The other.</param>
    /// <returns>Half-open ranges.</returns>
    private static List<(int Start, int End)> DifferingRuns(byte[] left, byte[] right)
    {
        List<(int Start, int End)> runs = [];
        int at = 0;

        while (at < left.Length)
        {
            if (left[at] == right[at])
            {
                at++;
                continue;
            }

            int start = at;
            while (at < left.Length && left[at] != right[at])
            {
                at++;
            }

            runs.Add((start, at));
        }

        return runs;
    }

    /// <summary>The message a divergence outside §8.6's two values fails with.</summary>
    /// <param name="deterministic">The deterministic file.</param>
    /// <param name="real">The non-deterministic file.</param>
    /// <param name="start">Where the run starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="allowed">The permitted regions.</param>
    /// <returns>The message.</returns>
    private static string Unattributed(
        byte[] deterministic,
        byte[] real,
        int start,
        int end,
        List<(int Start, int End)> allowed)
    {
        string Window(byte[] bytes) => System.Text.Encoding.Latin1
            .GetString(bytes, Math.Max(0, start - 24), Math.Min(bytes.Length, end + 24) - Math.Max(0, start - 24))
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
             FS-07 §8.6 says non-deterministic mode differs ONLY in real UTC timestamps and a
             crypto-random DocumentId, and these two documents also differ at bytes {start}..{end},
             outside every region those two values are written in.

             That is a SECOND divergence between the modes, and it is the thing this test exists to
             refuse: it means something in the emission is reading state the display list does not
             carry, so a document is no longer a function of its inputs.

             deterministic: {Window(deterministic)}
             real clock:    {Window(real)}
             permitted:     {string.Join(", ", allowed.Select(r => $"{r.Start}..{r.End}"))}
             """);
    }
}
