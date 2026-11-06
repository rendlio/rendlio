using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// <c>ZipBuilder.BuildStored</c>'s contract, read back out of the bytes it writes.
/// </summary>
/// <remarks>
/// <para><b>Why the committed-fixture guard does not reach this.</b>
/// <c>CommittedWorkbookCompressionTests</c> reads the archives under <c>spec/</c>, so a
/// <c>BuildStored</c> that started deflating again is invisible to it until somebody regenerates
/// and commits — until then the committed bytes are still stored and it stays green. The
/// byte-comparison suites (<c>The_committed_bytes_are_what_the_generator_produces</c> and its
/// siblings) do red on that same run, but they red as "these bytes differ", which is the message a
/// content edit produces too; RE-719 exists because those are two different problems with two
/// different fixes. This is where a reintroduced compressor is named for what it is, on the run
/// that reintroduced it and with no regeneration in between.
/// </para>
/// <para><b>Both headers, because the guard reads one.</b> That one takes the method from the
/// central record — the field <see cref="ZipArchive"/> and desktop Excel act on. An entry whose
/// local record declared method 8 over a stored payload would satisfy it and still be an archive a
/// stricter reader tries to inflate, so both records are read here.
/// </para>
/// <para>Every archive is built in memory. Nothing here reads <c>spec/</c>: this states the
/// writer's contract, and the committed corpus is the other test's subject.</para>
/// </remarks>
public sealed class ZipBuilderStoredTests
{
    /// <summary>ZIP compression method 0 — the entry's bytes are its content (APPNOTE 4.4.5).</summary>
    private const ushort Stored = 0;

    /// <summary>ZIP compression method 8 — deflate, whose output is a property of the runtime.</summary>
    private const ushort Deflate = 8;

    /// <summary>
    /// Content deflate shrinks by three orders of magnitude, so a stored-for-deflated mix-up cannot
    /// hide in a size field or in a payload comparison.
    /// </summary>
    private static readonly byte[] Compressible = Encoding.UTF8.GetBytes(new string('a', 4096));

    [Fact]
    public void Both_headers_declare_stored_and_the_payload_is_the_content()
    {
        byte[] archive = ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", "<Types/>"),
            new ZipEntrySpec("xl/worksheets/sheet1.xml", Compressible));

        List<(string Name, ushort Method, byte[] Payload)> local = LocalRecords(archive);

        // The names first, so a walk that stopped after one record cannot satisfy the methods.
        local.Select(static record => record.Name)
            .ShouldBe(["[Content_Types].xml", "xl/worksheets/sheet1.xml"]);
        local.Select(static record => record.Method).ShouldBe([Stored, Stored]);
        CentralMethods(archive).ShouldBe([Stored, Stored]);

        // The payload is the content rather than a deflate stream of it, which is the property the
        // method field only claims: 4,096 bytes stayed 4,096, and they are the bytes that went in.
        local[1].Payload.ShouldBe(Compressible);
    }

    [Fact]
    public void An_entry_that_asked_for_deflate_is_stored_anyway()
    {
        // ZipEntrySpec defaults Method to Deflate, so "asked for deflate" and "said nothing" are
        // the same value and no guard here can tell them apart — refusing Deflate would refuse
        // every caller, so BuildStored coerces instead, which its remarks state. Pinned so that
        // stays a decision: an author who later makes it throw comes through this test first.
        var asked = new ZipEntrySpec("xl/worksheets/sheet1.xml", Compressible, ZipMethod.Deflate);

        LocalRecords(ZipBuilder.BuildStored(asked))
            .Select(static record => record.Method)
            .ShouldBe([Stored]);

        // The control arm. Build honours the same spec, so the assertion above is BuildStored
        // overriding the method rather than this writer never emitting method 8 at all.
        LocalRecords(ZipBuilder.Build(asked))
            .Select(static record => record.Method)
            .ShouldBe([Deflate]);
    }

    [Fact]
    public void A_raw_payload_is_refused_and_the_entry_is_named()
    {
        // A RawPayload's bytes describe a stream the headers do not, so storing would relabel it
        // rather than re-encode it: the archive would declare method 0 over a payload that is not
        // its content. SEC/undecodable-deflate is the shape that needs one, and it goes to Build
        // with its method set instead of coming through here.
        var raw = new ZipEntrySpec("xl/worksheets/sheet1.xml", Compressible, RawPayload: [1, 2, 3]);

        Should.Throw<ArgumentException>(() => ZipBuilder.BuildStored(raw))
            .Message.ShouldContain("xl/worksheets/sheet1.xml");
    }

    [Fact]
    public void A_forged_central_method_is_refused_and_the_entry_is_named()
    {
        // Unlike Method, this one is refusable: null is a real "said nothing", so a value is an
        // explicit statement about the field storing would leave the central record contradicting.
        // The local record would say 0 and the central one 8, and each reader would disagree with
        // every reader that trusts the other header.
        var forged = new ZipEntrySpec("xl/styles.xml", Compressible, ForgedCentralMethod: Deflate);

        Should.Throw<ArgumentException>(() => ZipBuilder.BuildStored(forged))
            .Message.ShouldContain("xl/styles.xml");
    }

    [Fact]
    public void The_framework_reader_opens_it_and_hands_the_content_back()
    {
        // Method 0 in both headers is a claim about two fields; this is the claim about the
        // container. A stored entry's compressed and uncompressed lengths are one number because
        // there is no compressor between them, and the reader every consumer of these fixtures
        // actually uses has to hand the content back unchanged.
        byte[] archive = ZipBuilder.BuildStored(
            ZipEntrySpec.Text("[Content_Types].xml", "<Types/>"),
            new ZipEntrySpec("xl/worksheets/sheet1.xml", Compressible));

        using var stream = new MemoryStream(archive);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

        zip.Entries.Select(static entry => entry.FullName)
            .ShouldBe(["[Content_Types].xml", "xl/worksheets/sheet1.xml"]);

        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            entry.CompressedLength.ShouldBe(entry.Length, entry.FullName);
        }

        using var content = new MemoryStream();
        using (Stream payload = zip.Entries[1].Open())
        {
            payload.CopyTo(content);
        }

        content.ToArray().ShouldBe(Compressible);
    }

    /// <summary>Every local file header in an archive, with its declared method and payload.</summary>
    /// <param name="archive">The archive bytes.</param>
    /// <returns>Entry name, compression method and on-disk payload, in write order.</returns>
    /// <remarks>
    /// APPNOTE 4.3.7: signature <c>PK\x03\x04</c>, method at +8, compressed size at +18 and the
    /// two variable-length fields at +26 and +28 that say where the payload starts. Read by hand
    /// because the local record is exactly the one <see cref="ZipArchive"/> does not expose — it
    /// reports what the central directory says — and it is the header a mismatch would hide in.
    /// The walk stops at the first non-signature, which is the central directory.
    /// </remarks>
    private static List<(string Name, ushort Method, byte[] Payload)> LocalRecords(byte[] archive)
    {
        var records = new List<(string Name, ushort Method, byte[] Payload)>();
        int offset = 0;

        while (offset + 30 <= archive.Length
            && BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(offset)) == 0x0403_4B50)
        {
            ushort method = BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(offset + 8));
            int compressed = (int)BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(offset + 18));
            ushort nameLength = BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(offset + 26));
            ushort extraLength = BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(offset + 28));
            int payload = offset + 30 + nameLength + extraLength;

            records.Add((
                Encoding.UTF8.GetString(archive, offset + 30, nameLength),
                method,
                archive[payload..(payload + compressed)]));

            offset = payload + compressed;
        }

        return records;
    }

    /// <summary>The method each central-directory record declares (APPNOTE 4.3.12).</summary>
    /// <param name="archive">The archive bytes.</param>
    /// <returns>One method per entry, in central-directory order.</returns>
    /// <remarks>
    /// The end-of-central-directory record is the last 22 bytes: this writer emits no archive
    /// comment, so it is taken by position rather than by a backwards search, and asserting the
    /// signature there is what makes that a reading rather than an assumption.
    /// </remarks>
    private static List<ushort> CentralMethods(byte[] archive)
    {
        int end = archive.Length - 22;
        BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(end))
            .ShouldBe(0x0605_4B50u, "the last 22 bytes are not an end-of-central-directory record");

        // APPNOTE 4.3.16: total entries at +10, the central directory's own offset at +16.
        int count = BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(end + 10));
        int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(end + 16));
        var methods = new List<ushort>();

        for (int remaining = count; remaining > 0; remaining--)
        {
            BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(offset))
                .ShouldBe(0x0201_4B50u, "the central directory is shorter than its own record count");

            methods.Add(BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(offset + 10)));

            ushort nameLength = BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(offset + 28));
            ushort extraLength = BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(offset + 30));
            ushort commentLength = BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan(offset + 32));
            offset += 46 + nameLength + extraLength + commentLength;
        }

        return methods;
    }
}
