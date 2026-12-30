using System.Security.Cryptography;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The one reading of an input that comes before the run's governor: what it says of the input, and the two
/// bounds it has (FS-09 §2, FS-10 OPEN-17, FS-12 §5).
/// </summary>
public sealed class InputIdentityTests
{
    private const int Piece = 81_920;

    [Fact]
    public void A_file_and_a_stream_of_the_same_bytes_are_the_same_input_but_for_the_name()
    {
        using var directory = new OutputDirectory();
        byte[] bytes = Bytes(200_000);
        File.WriteAllBytes(directory.PathTo("invoice.xlsx"), bytes);
        using var copy = new MemoryStream();

        InputInfo file = InputIdentity.OfFile(directory.PathTo("invoice.xlsx"), largest: 200_000);
        InputInfo stream = InputIdentity.OfStream(new MemoryStream(bytes), largest: 200_000, copy);

        file.ShouldBe(new InputInfo(Digest(bytes), 200_000, "invoice.xlsx"));
        stream.ShouldBe(new InputInfo(Digest(bytes), 200_000, FileName: null));
        copy.ToArray().ShouldBe(bytes);
    }

    [Fact]
    public void Nothing_is_read_past_one_byte_above_the_limit()
    {
        using var directory = new OutputDirectory();
        byte[] bytes = Bytes(200_000);
        File.WriteAllBytes(directory.PathTo("large.xlsx"), bytes);
        using var input = new MemoryStream(bytes);
        using var copy = new MemoryStream();

        InputInfo stream = InputIdentity.OfStream(input, largest: 100_000, copy);
        InputInfo file = InputIdentity.OfFile(directory.PathTo("large.xlsx"), largest: 100_000);

        input.Position.ShouldBe(100_001);
        copy.ToArray().ShouldBe(bytes[..100_001]);
        stream.ShouldBe(new InputInfo(Digest(bytes[..100_001]), 100_001, FileName: null));

        // The size of a file is known without reading it, and the message of the size limit names it.
        file.ShouldBe(new InputInfo(Digest(bytes[..100_001]), 200_000, "large.xlsx"));
    }

    [Fact]
    public void A_symbolic_link_has_the_size_of_the_file_it_leads_to()
    {
        using var directory = new OutputDirectory();
        byte[] bytes = Bytes(1_000);
        File.WriteAllBytes(directory.PathTo("invoice.xlsx"), bytes);
        try
        {
            File.CreateSymbolicLink(directory.PathTo("link.xlsx"), directory.PathTo("invoice.xlsx"));
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            // Windows gives this right to administrators and to developer mode.
            return;
        }

        InputIdentity.OfFile(directory.PathTo("link.xlsx"), largest: 1_000)
            .ShouldBe(new InputInfo(Digest(bytes), 1_000, "link.xlsx"));
    }

    [Fact]
    public void The_largest_limit_there_is_does_not_wrap_round()
    {
        using var copy = new MemoryStream();

        InputIdentity.OfStream(new MemoryStream(Bytes(10)), long.MaxValue, copy).SizeBytes.ShouldBe(10);
    }

    [Fact]
    public void The_token_is_asked_at_every_piece()
    {
        using var directory = new OutputDirectory();
        File.WriteAllBytes(directory.PathTo("invoice.xlsx"), Bytes(10));
        using var cancellation = new CancellationTokenSource();
        using var input = new CancelsAtTheThirdRead(Bytes(10 * Piece), cancellation);
        using var copy = new MemoryStream();

        Should.Throw<OperationCanceledException>(
            () => InputIdentity.OfStream(input, long.MaxValue, copy, cancellation.Token));

        input.Reads.ShouldBe(3);
        copy.Length.ShouldBe(3 * Piece);
        Should.Throw<OperationCanceledException>(
            () => InputIdentity.OfFile(directory.PathTo("invoice.xlsx"), long.MaxValue, cancellation.Token));
    }

    private static byte[] Bytes(int count) => [.. Enumerable.Range(0, count).Select(static at => (byte)(at % 251))];

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private sealed class CancelsAtTheThirdRead(byte[] bytes, CancellationTokenSource cancellation) : MemoryStream(bytes)
    {
        internal int Reads { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (++Reads == 3)
            {
                cancellation.Cancel();
            }

            return base.Read(buffer, offset, count);
        }
    }
}
