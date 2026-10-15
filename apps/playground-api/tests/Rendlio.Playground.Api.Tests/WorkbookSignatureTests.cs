using Rendlio.Playground.Api.Conversions;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §3.1 step 7: the first bytes, and what each of them means.
/// </summary>
public sealed class WorkbookSignatureTests
{
    [Fact]
    public void The_two_magics_are_the_byte_sequences_FS_16_writes_out()
    {
        // §3.1 gives both in hex, and they are the whole of the rung — a transposed byte here would
        // refuse every real workbook, or accept every file, with nothing else to catch it.
        WorkbookSignatures.ZipMagic.ToArray().ShouldBe([0x50, 0x4B, 0x03, 0x04]);
        WorkbookSignatures.CompoundFileMagic.ToArray()
            .ShouldBe([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]);

        WorkbookSignatures.PrefixLength.ShouldBe(WorkbookSignatures.CompoundFileMagic.Length);
    }

    [Fact]
    public void A_zip_local_file_header_is_a_workbook()
    {
        WorkbookSignatures.Identify([0x50, 0x4B, 0x03, 0x04, 0x14, 0x00])
            .ShouldBe(WorkbookSignature.Zip);
    }

    [Fact]
    public void Exactly_four_bytes_of_zip_magic_is_enough()
    {
        // §3.1 asks about the first FOUR bytes, so a file that is nothing else must still identify.
        WorkbookSignatures.Identify([0x50, 0x4B, 0x03, 0x04]).ShouldBe(WorkbookSignature.Zip);
    }

    [Fact]
    public void The_cfb_header_is_the_encrypted_case()
    {
        WorkbookSignatures.Identify([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00])
            .ShouldBe(WorkbookSignature.CompoundFile);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x50 })]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03 })]
    [InlineData(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A })]
    public void A_file_shorter_than_a_prefix_cannot_match_it(byte[] content)
    {
        // Empty and truncated uploads are 415, which is what a file that is not a workbook gets
        // whatever the reason — and, importantly, never an index out of range.
        WorkbookSignatures.Identify(content).ShouldBe(WorkbookSignature.Unknown);
    }

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 })]
    [InlineData(new byte[] { 0x50, 0x4B, 0x05, 0x06 })]
    [InlineData(new byte[] { 0x50, 0x4B, 0x07, 0x08 })]
    [InlineData(new byte[] { 0x00, 0x50, 0x4B, 0x03, 0x04 })]
    public void Anything_else_is_unknown(byte[] content)
    {
        // The two other ZIP magics are here on purpose: §3.1 names the local-file header alone, and
        // neither an empty archive (PK\x05\x06) nor a spanned one (PK\x07\x08) is what Excel writes.
        // The last row is the magic at the wrong OFFSET — a prefix test, not a search.
        WorkbookSignatures.Identify(content).ShouldBe(WorkbookSignature.Unknown);
    }

    [Fact]
    public void The_encrypted_arm_wins_when_both_are_somehow_asked()
    {
        // The two prefixes cannot both match today; the order is asserted so that a signature added
        // to either list later cannot make "encrypted" the arm that loses — which would send a
        // password-protected workbook down the conversion path with a 202 the user could do nothing
        // about.
        byte[] cfb = [.. WorkbookSignatures.CompoundFileMagic];

        WorkbookSignatures.Identify(cfb).ShouldBe(WorkbookSignature.CompoundFile);
        WorkbookSignatures.Identify(cfb.AsSpan(0, 4)).ShouldBe(WorkbookSignature.Unknown);
    }
}
