namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §1.4's four size bands, at their boundaries.
/// </summary>
/// <remarks>
/// The table is written as inclusive upper bounds ("≤ 256 KiB", "&gt; 256 KiB and ≤ 2 MiB"), so every
/// boundary belongs to the smaller class and each one is one byte wide. KiB and MiB, so powers of
/// 1024 — a table read as 256,000 bytes would put a range of real workbooks in the wrong band and
/// nothing but a boundary test would say so.
/// </remarks>
public sealed class SizeClassTests
{
    // The band arrives as its FS-13 §1.4 spelling rather than as the enum: a public xUnit theory
    // method cannot take an internal parameter type, and making the enum public to satisfy a test
    // would widen the tool's surface for the test's convenience.
    [Theory]
    [InlineData(0, "S")]
    [InlineData(1, "S")]
    [InlineData(262_144, "S")]
    [InlineData(262_145, "M")]
    [InlineData(2_097_152, "M")]
    [InlineData(2_097_153, "L")]
    [InlineData(16_777_216, "L")]
    [InlineData(16_777_217, "XL")]
    [InlineData(1_000_000_000, "XL")]
    public void Every_boundary_belongs_to_the_smaller_band(long bytes, string expected)
    {
        SizeClasses.Classify(bytes).ShouldBe(Enum.Parse<SizeClass>(expected));
    }

    [Fact]
    public void The_bounds_are_the_binary_multiples_the_fs_writes()
    {
        SizeClasses.SmallMaxBytes.ShouldBe(256L * 1024);
        SizeClasses.MediumMaxBytes.ShouldBe(2L * 1024 * 1024);
        SizeClasses.LargeMaxBytes.ShouldBe(16L * 1024 * 1024);
    }

    [Fact]
    public void The_four_bands_are_the_four_the_fs_declares_in_the_order_it_declares_them()
    {
        Enum.GetValues<SizeClass>().ShouldBe([SizeClass.S, SizeClass.M, SizeClass.L, SizeClass.XL]);
    }

    [Fact]
    public void A_negative_length_is_a_programming_error_and_not_a_band()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => SizeClasses.Classify(-1));
    }
}
