using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §1.1. The sniff runs before any ZIP structure is read, so the answer a user gets for
/// a password-protected workbook is "remove the password", not "corrupt archive".
/// </summary>
public sealed class FileSnifferTests
{
    private static readonly byte[] CompoundFileHeader = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    [Fact]
    public void A_local_file_header_is_a_zip()
    {
        FileSniffer.Classify([0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x00, 0x00])
            .ShouldBe(ContainerFormat.Zip);
    }

    [Fact]
    public void The_empty_archive_marker_is_a_zip()
    {
        FileSniffer.Classify([0x50, 0x4B, 0x05, 0x06]).ShouldBe(ContainerFormat.Zip);
    }

    [Fact]
    public void A_compound_file_is_recognised()
    {
        FileSniffer.Classify(CompoundFileHeader).ShouldBe(ContainerFormat.CompoundFile);
    }

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 })]
    [InlineData(new byte[] { 0x00 })]
    [InlineData(new byte[0])]
    public void Anything_else_is_unknown(byte[] prefix)
    {
        FileSniffer.Classify(prefix).ShouldBe(ContainerFormat.Unknown);
    }

    [Fact]
    public void Leading_garbage_before_a_zip_signature_is_not_tolerated()
    {
        // FS-01 §1.1 rule 1 is explicit: a self-extracting archive with a workbook inside it
        // is not a workbook. Accepting an offset here would mean two parsers could disagree
        // about where the archive starts.
        byte[] selfExtracting = [0x4D, 0x5A, 0x90, 0x00, 0x50, 0x4B, 0x03, 0x04];

        FileSniffer.Classify(selfExtracting).ShouldBe(ContainerFormat.Unknown);
    }

    [Fact]
    public void A_zip_container_passes_the_gate_and_leaves_the_stream_rewound()
    {
        using var stream = new MemoryStream(HostileFixtures.BuildBenign());
        stream.Position = 17;

        Should.NotThrow(() => FileSniffer.RequireZipContainer(stream));
        stream.Position.ShouldBe(0);
    }

    [Fact]
    public void Random_bytes_are_W1001_and_exit_three()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("this is not a workbook at all"));

        InvalidContainerException exception =
            Should.Throw<InvalidContainerException>(() => FileSniffer.RequireZipContainer(stream));
        exception.Fault.Code.ShouldBe(ParseWarnings.NotAZipArchive);
        exception.Fault.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void An_encrypted_package_is_W1002_and_names_the_password()
    {
        using var stream = new MemoryStream(CompoundFile("EncryptedPackage"));

        InvalidContainerException exception =
            Should.Throw<InvalidContainerException>(() => FileSniffer.RequireZipContainer(stream));
        exception.Fault.Code.ShouldBe(ParseWarnings.OleCompoundFile);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("password-protected");
        exception.Message.ShouldContain("remove the password in Excel");
    }

    [Theory]
    [InlineData("Workbook")]
    [InlineData("Book")]
    public void A_legacy_binary_workbook_is_W1002_and_says_to_save_as_xlsx(string streamName)
    {
        using var stream = new MemoryStream(CompoundFile(streamName));

        Should.Throw<InvalidContainerException>(() => FileSniffer.RequireZipContainer(stream))
            .Message.ShouldContain("save as .xlsx");
    }

    [Fact]
    public void A_compound_file_that_is_neither_still_reports_W1002()
    {
        // FS-01 §1.1 names two refinements and requires W1002 for every CFB input, so the
        // third branch cannot be silence.
        using var stream = new MemoryStream(CompoundFile("SomeOtherStream"));

        InvalidContainerException exception =
            Should.Throw<InvalidContainerException>(() => FileSniffer.RequireZipContainer(stream));
        exception.Fault.Code.ShouldBe(ParseWarnings.OleCompoundFile);
        exception.Message.ShouldContain("not a recognised Excel compound file");
    }

    [Fact]
    public void The_compound_file_scan_leaves_the_stream_where_it_found_it()
    {
        using var stream = new MemoryStream(CompoundFile("Workbook"));
        stream.Position = 4;

        FileSniffer.DescribeCompoundFile(stream);

        stream.Position.ShouldBe(4);
    }

    private static byte[] CompoundFile(string streamName)
    {
        var bytes = new List<byte>(CompoundFileHeader);
        bytes.AddRange(new byte[504]);
        bytes.AddRange(Encoding.Unicode.GetBytes(streamName));
        bytes.AddRange(new byte[64]);
        return [.. bytes];
    }
}
