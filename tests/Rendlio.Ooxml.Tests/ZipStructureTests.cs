using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The two central-directory shapes FS-12 §3.1 step 6 singles out and nothing else exercises:
/// the data-descriptor carve-out, which exists so ordinary streaming-produced workbooks are not
/// refused, and the per-entry disk-start field, which is the other half of the multi-disk rule
/// in step 3 (the existing multi-disk test forges the end-of-central-directory record instead).
/// </summary>
public sealed class ZipStructureTests
{
    /// <summary>Where the first entry's local header states its CRC; the two sizes follow it.</summary>
    private const int LocalCrc = 14;

    /// <summary>The CRC and the two sizes.</summary>
    private const int StatedLength = 12;

    private static GuardedPackage Open(byte[] container, ResourceGovernor governor) =>
        GuardedPackage.Open(new MemoryStream(container, writable: false), governor);

    /// <summary>
    /// One part behind a data descriptor whose local header states, of the three values that follow
    /// the data, the ones asked for.
    /// </summary>
    private static byte[] StreamedStating(bool crc, bool compressedSize, bool uncompressedSize)
    {
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { UseDataDescriptor = true });
        int recorded = container.AsSpan().IndexOf("PK\u0001\u0002"u8) + 16;
        bool[] stated = [crc, compressedSize, uncompressedSize];
        for (int field = 0; field < stated.Length; field++)
        {
            if (stated[field])
            {
                container.AsSpan(recorded + (4 * field), 4).CopyTo(container.AsSpan(LocalCrc + (4 * field)));
            }
        }

        return container;
    }

    private static void ShouldBeMismatch(byte[] container, string what)
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        InvalidContainerException exception =
            Should.Throw<InvalidContainerException>(() => package.OpenPart(package.Parts[0]), what);
        exception.Fault.Code.ShouldBe(SecurityWarnings.LocalHeaderMismatch, what);
        exception.Fault.ExitCode.ShouldBe(3, what);
        exception.Message.ShouldContain("xl/workbook.xml");
    }

    [Fact]
    public void An_entry_written_with_a_data_descriptor_opens_and_reads_back()
    {
        // FS-12 §3.1 step 6's carve-out, from the consumer's side: every streaming ZIP producer
        // sets bit 3 and zeroes the local CRC and sizes, so if the cross-check compared those
        // three fields to the central record it would refuse a large share of real workbooks.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { UseDataDescriptor = true },
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", "<s/>", ZipMethod.Stored) with
            {
                UseDataDescriptor = true,
            });

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        package.Parts.Select(static p => p.Name).ShouldBe(["xl/workbook.xml", "xl/worksheets/sheet1.xml"]);

        using MemoryStream deflated = package.OpenPart(package.Parts[0]);
        Encoding.UTF8.GetString(deflated.ToArray()).ShouldBe("<w/>");

        using MemoryStream stored = package.OpenPart(package.Parts[1]);
        Encoding.UTF8.GetString(stored.ToArray()).ShouldBe("<s/>");
    }

    [Fact]
    public void A_data_descriptor_archive_reads_the_same_way_ZipArchive_reads_it()
    {
        // Parity on the identical bytes: the carve-out is only correct if Rendlio accepts what
        // the platform's own reader accepts.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { UseDataDescriptor = true });

        using var archive = new ZipArchive(new MemoryStream(container, writable: false), ZipArchiveMode.Read);
        archive.Entries.Select(static e => e.FullName).ShouldBe(["xl/workbook.xml"]);

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        using MemoryStream bytes = package.OpenPart(package.Parts[0]);
        Encoding.UTF8.GetString(bytes.ToArray()).ShouldBe("<w/>");
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    public void A_data_descriptor_entry_may_state_the_true_values_ahead_of_its_data_too(
        bool crc,
        bool compressedSize,
        bool uncompressedSize)
    {
        // All three is what EPPlus 4.5.3.3 writes for every part, and the uncompressed size alone what
        // 64667.xlsx and MalformedSSTCount.xlsx of Apache POI's own test files hold. Excel 16.0.20625
        // opens each of these five spellings (measured 2026-12-31).
        byte[] container = StreamedStating(crc, compressedSize, uncompressedSize);

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);
        using MemoryStream bytes = package.OpenPart(package.Parts[0]);

        Encoding.UTF8.GetString(bytes.ToArray()).ShouldBe("<w/>");
    }

    [Fact]
    public void A_data_descriptor_entry_that_states_anything_else_ahead_of_its_data_is_W8007()
    {
        // The other side of the carve-out: a header that says neither nothing nor what the directory
        // says is the overlap a differential-parsing trick lives in. Every byte of the three fields;
        // Excel refuses each field that is off by one (measured 2026-12-31).
        byte[] sound = StreamedStating(crc: true, compressedSize: true, uncompressedSize: true);

        for (int at = LocalCrc; at < LocalCrc + StatedLength; at++)
        {
            byte[] forged = [.. sound];
            forged[at] ^= 0x01;

            ShouldBeMismatch(forged, $"byte {at} of the local header");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_ZIP64_placeholder_ahead_of_a_data_descriptor_is_W8007(bool trueSizesInExtra)
    {
        // Apache POI writes this with Zip64Mode.AlwaysWithCompatibility, zeros in the extra field.
        // Excel 16.0.20625 opens neither the file POI 5.4.1 wrote so nor one whose extra field holds
        // the true sizes (measured 2026-12-31).
        byte[] sizes = new byte[20];
        BinaryPrimitives.WriteUInt16LittleEndian(sizes, 0x0001);
        BinaryPrimitives.WriteUInt16LittleEndian(sizes.AsSpan(2), 16);
        if (trueSizesInExtra)
        {
            BinaryPrimitives.WriteInt64LittleEndian(sizes.AsSpan(4), 4);
            BinaryPrimitives.WriteInt64LittleEndian(sizes.AsSpan(12), 4);
        }

        byte[] container = ZipBuilder.Build(ZipEntrySpec.Text("xl/workbook.xml", "<w/>", ZipMethod.Stored) with
        {
            UseDataDescriptor = true,
            LocalExtra = sizes,
        });
        container.AsSpan(LocalCrc + 4, 8).Fill(0xFF);

        ShouldBeMismatch(container, "the placeholders");
    }

    [Fact]
    public void An_entry_whose_data_descriptor_bit_disagrees_between_the_headers_is_W8007()
    {
        // The flags word itself is cross-checked, so a local header that claims a descriptor
        // while the central record does not (or the reverse) cannot slip through and have the
        // zero-fields branch chosen from the wrong record.
        byte[] honest = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { UseDataDescriptor = true });

        // Clear bit 3 in the local header's general-purpose word only (offset 6 of the first
        // local header, which starts the archive).
        byte[] forged = [.. honest];
        forged[6] = (byte)(forged[6] & ~0x08);

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(forged, governor);

        Should.Throw<InvalidContainerException>(() => package.OpenPart(package.Parts[0]))
            .Fault.Code.ShouldBe(SecurityWarnings.LocalHeaderMismatch);
    }

    [Theory]
    [InlineData("xl/workbook.xml", false, new[] { 1, 2, 11 })]
    [InlineData("xl/workbook.xml", true, new[] { 1, 2, 11 })]
    [InlineData("xl/märz.xml", false, new[] { 1, 2 })]
    public void The_two_headers_may_differ_in_the_bits_that_say_nothing_and_in_no_other(
        string part,
        bool inDirectory,
        int[] silent)
    {
        // In 56957.xlsx of Apache POI's own test files the directory sets bit 11, "the name is
        // UTF-8", for nine parts whose local headers do not. Excel 16.0.20625 opens it, and a
        // workbook whose headers differ in bit 11 or in bits 1 and 2, how hard the data was packed,
        // either way round (measured 2026-12-31). In a name beyond ASCII bit 11 decides which
        // letters the bytes are.
        //
        // One header is changed at a time: a check that looks from one side only lets the other pass.
        // Bits 0, 6 and 13 in the directory mean encryption, refused before any part is opened.
        byte[] sound = ZipBuilder.Build(ZipEntrySpec.Text(part, "<w/>"));
        int flags = inDirectory ? sound.AsSpan().IndexOf("PK\u0001\u0002"u8) + 8 : 6;

        for (int bit = 0; bit < 16; bit++)
        {
            if (inDirectory && bit is (0 or 6 or 13))
            {
                continue;
            }

            byte[] container = [.. sound];
            container[flags + (bit / 8)] ^= (byte)(1 << (bit % 8));

            using ResourceGovernor governor = GuardedRun.Governor();
            using GuardedPackage package = Open(container, governor);
            if (silent.Contains(bit))
            {
                using MemoryStream bytes = package.OpenPart(package.Parts[0]);
                Encoding.UTF8.GetString(bytes.ToArray()).ShouldBe("<w/>", $"bit {bit}");
            }
            else
            {
                Should.Throw<InvalidContainerException>(() => package.OpenPart(package.Parts[0]), $"bit {bit}")
                    .Fault.Code.ShouldBe(SecurityWarnings.LocalHeaderMismatch, $"bit {bit}");
            }
        }
    }

    [Fact]
    public void An_entry_whose_data_lives_on_another_disk_is_W8008_and_exit_three()
    {
        // FS-12 §3.1 step 3 refuses multi-disk archives. The end-of-central-directory record is
        // one place that shows up; the per-entry disk-start field is the other, and an entry
        // pointing at volume 2 is a local-header offset into a file that is not this one.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { ForgedCentralDiskStart = 2 });

        InvalidContainerException exception = Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        });

        exception.Fault.Code.ShouldBe(SecurityWarnings.UnsupportedZipFeature);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("multi-disk");
    }

    [Fact]
    public void A_disk_start_hidden_behind_the_ZIP64_placeholder_is_still_multi_disk()
    {
        // APPNOTE 4.5.3: a disk number past 65,534 is written as the 0xFFFF placeholder with the
        // true value in the entry's ZIP64 extra field. Reading the placeholder as "disk 0"
        // without consulting the extra field turns a refused multi-disk archive into an accepted
        // single-disk one — the same class of divergence FS-12 threat T3 names, and the reason
        // the walk is meant to own its own central-directory reader.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { Zip64DiskInExtra = 3 });

        InvalidContainerException exception = Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        });

        exception.Fault.Code.ShouldBe(SecurityWarnings.UnsupportedZipFeature);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("multi-disk");
    }

    [Fact]
    public void A_disk_start_placeholder_claiming_disk_zero_in_the_extra_field_is_still_refused()
    {
        // The archive that tells the two candidate readers apart. FS-12 3.1 step 3 is decided on
        // the disk-start field as stored, so the 0xFFFF placeholder is refused on its own; a
        // reader that instead "properly" resolves the placeholder from the extra field reads
        // disk 0 here and accepts. Both readers refuse the sibling test's disk 3, so that test
        // alone cannot hold the boundary -- without this one, teaching ReadZip64Extra the fourth
        // slot would reintroduce the fail-open with the whole suite still green.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { Zip64DiskInExtra = 0 });

        InvalidContainerException exception = Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        });

        exception.Fault.Code.ShouldBe(SecurityWarnings.UnsupportedZipFeature);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("multi-disk");
    }

    [Fact]
    public void An_archive_written_by_the_platform_zip_writer_opens_and_reads_back()
    {
        // Every other archive here is assembled field-by-field by ZipBuilder, which proves what
        // the walk refuses but never that it accepts what a real producer emits. FS-12 3.1's
        // refusals are meant to cost ordinary files nothing, and the multi-disk rule above is
        // the kind of tightening whose damage shows up only on genuinely-written archives.
        var raw = new MemoryStream();
        using (var archive = new ZipArchive(raw, ZipArchiveMode.Create, leaveOpen: true))
        {
            using Stream entry = archive.CreateEntry("xl/workbook.xml", CompressionLevel.Optimal).Open();
            entry.Write(Encoding.UTF8.GetBytes("<w/>"));
        }

        byte[] container = raw.ToArray();

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        package.Parts.Select(static p => p.Name).ShouldBe(["xl/workbook.xml"]);

        using MemoryStream bytes = package.OpenPart(package.Parts[0]);
        Encoding.UTF8.GetString(bytes.ToArray()).ShouldBe("<w/>");
    }
}
