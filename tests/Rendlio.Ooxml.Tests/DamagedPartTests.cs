using System.Buffers.Binary;
using System.Text;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-12 §3.1 step 8: every part is held against its checksum and against the file's second record
/// of it. What differs is named (W8015) and the run goes on, whether or not the part is one the
/// conversion reads.
/// </summary>
public sealed class DamagedPartTests
{
    /// <summary>Where the first entry's local header keeps the version it needs (APPNOTE 4.3.7).</summary>
    private const int FirstLocalVersion = 4;

    /// <summary>Where the first entry's local header keeps its time stamp (APPNOTE 4.3.7).</summary>
    private const int FirstLocalTime = 10;

    /// <summary>Where the first entry's local header keeps its CRC-32.</summary>
    private const int FirstLocalCrc = 14;

    private static readonly byte[] Written = Encoding.UTF8.GetBytes("<v>1234567</v>");
    private static readonly byte[] Damaged = Encoding.UTF8.GetBytes("<v>9234567</v>");

    /// <summary>An entry whose headers state the checksum of what its author wrote.</summary>
    private static ZipEntrySpec DamagedEntry(string name) =>
        new(name, Written, ZipMethod.Stored) { RawPayload = Damaged };

    [Fact]
    public void The_checksum_is_the_published_one_however_the_bytes_are_cut()
    {
        // The check value every CRC-32 is published with, over a run that is not a whole number of
        // eight-byte steps, and the same answer from every way of cutting it in two.
        byte[] digits = Encoding.ASCII.GetBytes("123456789");
        byte[] thrice = [.. digits, .. digits, .. digits];

        Crc32.Of(digits).ShouldBe(0xCBF4_3926u);
        Crc32.Of([]).ShouldBe(0u);
        Crc32.Of(thrice).ShouldBe(ZipBuilder.Crc32(thrice));
        for (int cut = 0; cut <= thrice.Length; cut++)
        {
            Crc32.Append(Crc32.Of(thrice.AsSpan(0, cut)), thrice.AsSpan(cut)).ShouldBe(Crc32.Of(thrice));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sound_file_is_not_remarked_on(bool compressed)
    {
        ZipMethod method = compressed ? ZipMethod.Deflate : ZipMethod.Stored;
        byte[] container = ZipBuilder.Build(
            new ZipEntrySpec("read.xml", Written, method),
            new ZipEntrySpec("streamed.xml", Written, method, UseDataDescriptor: true),
            new ZipEntrySpec("unread.bin", Written, method, UseDataDescriptor: true));

        Run(container, "read.xml", "streamed.xml").ShouldBeEmpty();
    }

    [Fact]
    public void A_part_with_a_wrong_checksum_is_handed_over_and_named_once()
    {
        // workbook.xml is opened twice in every run, for its root element and then for its sheets.
        byte[] container = ZipBuilder.Build(DamagedEntry("xl/workbook.xml"));
        var report = new ReportBuilder(GuardedRun.Messages);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);

        using MemoryStream first = package.OpenPart(package.Parts[0], report);
        using MemoryStream second = package.OpenPart(package.Parts[0], report);
        package.CheckUnreadParts(report);

        first.ToArray().ShouldBe(Damaged);
        second.ToArray().ShouldBe(Damaged);
        ReportWarning warning = Warnings(report).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe(
            "Damaged part 'xl/workbook.xml': its content does not match its checksum; what is printed "
                + "from it may be wrong.");
    }

    [Fact]
    public void A_damaged_part_nobody_reads_is_named_too_and_said_not_to_be_printed()
    {
        // Each of the three ways a part that a conversion reads would end the run (W8007, W8014) or
        // be named as printed. Here nothing is printed from it, so nothing ends.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("read.xml", "<a/>"),
            DamagedEntry("content.bin"),
            new ZipEntrySpec("stream.bin", Written) { RawPayload = [0xFF, 0xFF, 0xFF, 0xFF] },
            new ZipEntrySpec("header.bin", Written) { ForgedLocalCrc = 0xDEAD_BEEF });

        Run(container, "read.xml").Select(static warning => warning.Message).ShouldBe(
        [
            "Damaged part 'content.bin': its content does not match its checksum; nothing is printed from it.",
            "Damaged part 'header.bin': its content cannot be read; nothing is printed from it.",
            "Damaged part 'stream.bin': its content cannot be read; nothing is printed from it.",
        ]);
    }

    [Fact]
    public void A_time_stamp_the_two_headers_state_differently_is_named_and_the_content_is_not_doubted()
    {
        byte[] container = ZipBuilder.Build(ZipEntrySpec.Text("read.xml", "<a/>"));
        container[FirstLocalTime] ^= 0x01;

        Run(container, "read.xml").ShouldHaveSingleItem().Message.ShouldBe(
            "Damaged part 'read.xml': the file's record of it is damaged; its content is intact.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_local_header_that_uses_ZIP64_states_the_version_ZIP64_needs(bool read)
    {
        // A sound file. minizip writes it for every workbook that libxlsxwriter saves with its
        // use_zip64 option: ZIP64 sizes and version 4.5 in the local header, and in the directory,
        // which needs no ZIP64 below 4 GB, the plain sizes and version 2.0 (APPNOTE 4.4.3.2).
        byte[] container = ZipBuilder.Build(Zip64Entry("read.xml"));
        container[FirstLocalVersion] = 45;

        Run(container, read ? ["read.xml"] : []).ShouldBeEmpty();
    }

    [Fact]
    public void A_version_that_nothing_in_the_header_explains_is_named()
    {
        // The other half of the rule above: no ZIP64 sizes, no 4.5; and with them, 4.5 alone.
        byte[] ordinary = ZipBuilder.Build(ZipEntrySpec.Text("read.xml", "<a/>"));
        ordinary[FirstLocalVersion] = 45;
        byte[] zip64 = ZipBuilder.Build(Zip64Entry("read.xml"));
        zip64[FirstLocalVersion] = 44;

        foreach (byte[] damaged in new[] { ordinary, zip64 })
        {
            Run(damaged, "read.xml").ShouldHaveSingleItem().Message.ShouldBe(
                "Damaged part 'read.xml': the file's record of it is damaged; its content is intact.");
        }
    }

    [Fact]
    public void A_damaged_data_descriptor_is_named()
    {
        // The descriptor follows the payload, and the central directory follows the descriptor: the
        // byte before the first central record is the last of the stated uncompressed size.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("read.xml", "<a/>") with { UseDataDescriptor = true });
        int directory = container.AsSpan().IndexOf("PK\u0001\u0002"u8);
        container[directory - 1] ^= 0x01;

        Run(container, "read.xml").ShouldHaveSingleItem().Message
            .ShouldEndWith("the file's record of it is damaged; its content is intact.");
    }

    [Fact]
    public void The_padding_Excel_writes_is_held_to_its_zeros()
    {
        // About 1,800 bytes of a small workbook that Excel saved are this field, a quarter of the
        // file. Its bytes 0 to 7 are the field's header, its signature and the size it began with;
        // that size is the one thing in it that says nothing about whether it is whole.
        const int startsAt = 30 + 8;
        byte[] sound = ZipBuilder.Build(
            ZipEntrySpec.Text("read.xml", "<a/>") with { LocalExtra = ZipEntrySpec.ExcelPadding(64) });

        Run(sound, "read.xml").ShouldBeEmpty();
        foreach (int at in new[] { 2, 4, 5, 8, 40, 67 })
        {
            byte[] damaged = [.. sound];
            damaged[startsAt + at] ^= 0x80;

            Run(damaged, "read.xml").ShouldHaveSingleItem().Message.ShouldBe(
                "Damaged part 'read.xml': the file's record of it is damaged; its content is intact.",
                $"byte {at} of the padding");
        }
    }

    [Fact]
    public void What_another_producer_writes_into_an_extra_field_is_its_own_business()
    {
        // Two fields seen in the wild, the UNIX time stamp and owner, and three bytes that are no
        // field at all, as a tool leaves them that aligns the data behind the header.
        byte[] extra =
        [
            0x55, 0x54, 0x05, 0x00, 0x03, 0x11, 0x22, 0x33, 0x44,
            0x75, 0x78, 0x02, 0x00, 0x01, 0x04,
            0x00, 0x00, 0x00,
        ];

        Run(ZipBuilder.Build(ZipEntrySpec.Text("read.xml", "<a/>") with { LocalExtra = extra }), "read.xml")
            .ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Every_spelling_of_a_data_descriptor_the_format_allows_is_sound(bool signature, bool wideSizes)
    {
        // APPNOTE 4.3.9: the signature is optional and the sizes are 4 or 8 bytes long.
        Run(WithDescriptor(Written, signature, wideSizes), "read.xml").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("<a/>")]
    [InlineData("")]
    public void A_streamed_part_with_ZIP64_sizes_states_the_version_ZIP64_needs(string content)
    {
        // A sound file, and a common one: fastexcel and the streaming workbook of Apache POI write
        // every file so, unless told otherwise. Version 4.5 in the local header, 8-byte sizes behind
        // the data, and version 2.0 in the directory, which needs no ZIP64 below 4 GB. The empty part
        // is the one whose 8-byte sizes can be read as 4-byte ones.
        byte[] container = WithDescriptor(Encoding.UTF8.GetBytes(content), signature: true, wideSizes: true);
        container[FirstLocalVersion] = 45;

        Run(container, "read.xml").ShouldBeEmpty();
        Run(container).ShouldBeEmpty();
    }

    [Fact]
    public void A_streamed_part_that_states_its_checksum_and_sizes_ahead_of_the_data_too_is_sound()
    {
        // What EPPlus 4.5.3.3 writes for every part: nothing to name, whether the part is read or not.
        byte[] container = WithDescriptor(Written, signature: true, wideSizes: false);
        int recorded = container.AsSpan().IndexOf("PK\u0001\u0002"u8) + 16;
        container.AsSpan(recorded, 12).CopyTo(container.AsSpan(FirstLocalCrc));

        Run(container, "read.xml").ShouldBeEmpty();
        Run(container).ShouldBeEmpty();
    }

    [Fact]
    public void A_streamed_part_with_ordinary_sizes_does_not_explain_another_version()
    {
        byte[] container = WithDescriptor(Written, signature: true, wideSizes: false);
        container[FirstLocalVersion] = 45;

        Run(container, "read.xml").ShouldHaveSingleItem().Message
            .ShouldEndWith("the file's record of it is damaged; its content is intact.");
    }

    [Fact]
    public void Parts_nobody_reads_are_checked_up_to_the_total_limit_and_the_rest_are_counted()
    {
        // The limit bounds this pass and does not refuse: a workbook whose pivot caches are large
        // prints, and the report says that they were left out.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("read.xml", "<a/>"),
            new ZipEntrySpec("small.bin", Written),
            new ZipEntrySpec("large.bin", new byte[1000]),
            DamagedEntry("after.bin"));

        IReadOnlyList<ReportWarning> warnings = Run(
            container,
            ResourceLimits.Defaults with { MaxUncompressedTotal = 100 },
            "read.xml");

        warnings.Select(static warning => warning.Code).ShouldBe(["W8015", "W8016"]);
        warnings[0].Message.ShouldContain("after.bin");
        warnings[1].Severity.ShouldBe(WarningSeverity.Warn);
        warnings[1].Message.ShouldBe(
            "Not checked for damage: 1 of the parts that nothing is printed from; together they exceed "
                + "100 bytes (RENDLIO_MAX_UNCOMPRESSED_TOTAL)");
    }

    [Fact]
    public void A_stated_size_that_the_file_contradicts_is_damage_and_not_a_large_part()
    {
        // The top byte of the central directory's uncompressed size: 14 bytes become four billion.
        // The local header still says 14, so this is not a part too large to be checked.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("read.xml", "<a/>"),
            new ZipEntrySpec("unread.bin", Written));
        int second = container.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        container[second + 27] = 0x7F;

        Run(container, "read.xml").ShouldHaveSingleItem().Message.ShouldBe(
            "Damaged part 'unread.bin': its content cannot be read; nothing is printed from it.");
    }

    [Fact]
    public void A_part_nobody_reads_is_not_charged_to_the_run()
    {
        // FS-12 §3.1 "on demand": the counters bound what a run keeps, and this pass keeps nothing.
        // The bomb of SEC/ratio-bomb, undeclared, is sound data that nothing prints.
        byte[] bomb = new byte[HostileFileFactory.RatioBombBytes];
        byte[] container = ZipBuilder.Build(ZipEntrySpec.Text("read.xml", "<a/>"), new ZipEntrySpec("bomb.bin", bomb));
        var report = new ReportBuilder(GuardedRun.Messages);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);
        package.OpenPart(package.Parts[0], report).Dispose();
        long before = package.TotalUncompressedBytes;

        package.CheckUnreadParts(report);

        package.TotalUncompressedBytes.ShouldBe(before);
        Warnings(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_header_that_contradicts_the_directory_still_refuses_a_part_that_is_read()
    {
        // Step 6 is unchanged, and Excel does not open such a workbook either.
        byte[] container = ZipBuilder.Build(ZipEntrySpec.Text("read.xml", "<a/>"));
        container[FirstLocalCrc] ^= 0x01;

        Should.Throw<InvalidContainerException>(() => Run(container, "read.xml"))
            .Fault.Code.ShouldBe(SecurityWarnings.LocalHeaderMismatch);
    }

    /// <summary>An entry whose two sizes stand in a ZIP64 extra field of its local header alone.</summary>
    private static ZipEntrySpec Zip64Entry(string name)
    {
        byte[] sizes = new byte[20];
        BinaryPrimitives.WriteUInt16LittleEndian(sizes, 0x0001);
        BinaryPrimitives.WriteUInt16LittleEndian(sizes.AsSpan(2), 16);
        BinaryPrimitives.WriteInt64LittleEndian(sizes.AsSpan(4), Written.Length);
        BinaryPrimitives.WriteInt64LittleEndian(sizes.AsSpan(12), Written.Length);

        return new ZipEntrySpec(name, Written, ZipMethod.Stored)
        {
            ForgedLocalCompressedSize = uint.MaxValue,
            ForgedLocalUncompressedSize = uint.MaxValue,
            LocalExtra = sizes,
        };
    }

    /// <summary>One stored part, <c>read.xml</c>, with a data descriptor spelled as asked.</summary>
    private static byte[] WithDescriptor(byte[] content, bool signature, bool wideSizes)
    {
        byte[] container = ZipBuilder.Build(
            new ZipEntrySpec("read.xml", content, ZipMethod.Stored, UseDataDescriptor: true));
        int directory = container.AsSpan().IndexOf("PK\u0001\u0002"u8);
        const int written = 16;

        List<byte> descriptor = signature ? [.. "PK\u0007\u0008"u8] : [];
        descriptor.AddRange(BitConverter.GetBytes(Crc32.Of(content)));
        for (int size = 0; size < 2; size++)
        {
            descriptor.AddRange(wideSizes
                ? BitConverter.GetBytes((long)content.Length)
                : BitConverter.GetBytes(content.Length));
        }

        byte[] respelled = [.. container[..(directory - written)], .. descriptor, .. container[directory..]];
        int end = respelled.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        BinaryPrimitives.WriteInt32LittleEndian(
            respelled.AsSpan(end + 16),
            directory - written + descriptor.Count);
        return respelled;
    }

    private static IReadOnlyList<ReportWarning> Run(byte[] container, params string[] read) =>
        Run(container, ResourceLimits.Defaults, read);

    /// <summary>Opens the named parts, then checks the rest: what a conversion does.</summary>
    private static IReadOnlyList<ReportWarning> Run(byte[] container, ResourceLimits limits, params string[] read)
    {
        var report = new ReportBuilder(GuardedRun.Messages);
        using ResourceGovernor governor = GuardedRun.Governor(limits);
        using var package = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);
        foreach (string name in read)
        {
            package.TryGetPart(name, out OpcPart? part).ShouldBeTrue(name);
            package.OpenPart(part.ShouldNotBeNull(), report).Dispose();
        }

        package.CheckUnreadParts(report);
        return Warnings(report);
    }

    private static IReadOnlyList<ReportWarning> Warnings(ReportBuilder report) =>
        report.Build(GuardedRun.Envelope([], TerminalCondition.None)).Warnings;
}
