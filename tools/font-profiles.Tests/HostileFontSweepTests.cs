using System.Buffers.Binary;
using System.Globalization;

namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// <see cref="OpenTypeNames"/>'s stated contract, asked of every structural field the reader
/// dereferences rather than of the shapes somebody thought of: a truncated or hostile file is a
/// finding, never an exception.
/// </summary>
/// <remarks>
/// <para><strong>Why a sweep and not more cases.</strong> The defect that made this worth writing was
/// real, and it was found by reading: a <c>ttcf</c> font offset in <c>[0x7FFFFFF4, 0x7FFFFFFF]</c>
/// survives the cast to <c>int</c> as a positive number and then wraps NEGATIVE when the header
/// length is added, so a guard written in <c>int</c> passes and the read four lines down throws.
/// <c>OpenTypeNamesTests</c> now pins that one field with the six values that reach it. Every other
/// number in these two tables is read the same way out of the same kind of file, and inspection
/// does not scale to all of them — so each is swept across the values that hurt, and both file
/// shapes across every truncation, with the assertion being only that an answer comes back.</para>
/// <para><strong>Deterministic by construction.</strong> A fixed table of boundary values over files
/// <see cref="SfntBuilder"/> writes, not a random fuzzer: a sweep that generated its own inputs
/// would find a different defect on every run and none of them twice, which is not a gate.</para>
/// <para>Each sweep asserts the shape of its own control first. A mutation applied at the wrong
/// offset still "passes" — it just stops testing the field it names — so the byte layout every
/// theory row indexes into is pinned before the first mutation is written.</para>
/// </remarks>
public sealed class HostileFontSweepTests
{
    /// <summary>Length of the single font every 16- and 32-bit row below indexes into.</summary>
    private const int FontLength = 60;

    /// <summary>Length of the two-member collection the collection rows index into.</summary>
    private const int CollectionLength = 176;

    /// <summary>A single font whose only table is <c>name</c>, declaring one family.</summary>
    private static byte[] Font() => SfntBuilder.Font(SfntBuilder.Windows(16, "Carlito"));

    /// <summary>A two-member collection, the shape the CJK half of <c>ofl-only</c> is made of.</summary>
    private static byte[] Collection() => SfntBuilder.Collection(
        [SfntBuilder.Windows(16, "Noto Sans CJK JP")],
        [SfntBuilder.Windows(16, "Noto Sans CJK KR")]);

    [Theory]
    [InlineData("numFonts", 8)]
    [InlineData("the first member's font offset", 12)]
    [InlineData("the second member's font offset", 16)]
    public void Every_hostile_value_of_a_collection_header_field_is_a_finding(string field, int at)
    {
        byte[] whole = Collection();
        whole.Length.ShouldBe(CollectionLength, "the collection's layout moved; the offsets below index into it");
        OpenTypeNames.Read(whole).Families.ShouldBe(
            ["Noto Sans CJK JP", "Noto Sans CJK KR"],
            "the control must be a collection this reader reads, or the sweep asserts nothing");

        foreach (uint value in HostileU32(whole.Length))
        {
            Answered(WithU32(whole, at, value), field + " = " + Hex(value));
        }
    }

    [Theory]
    [InlineData("the name table's offset", 20)]
    [InlineData("the name table's length", 24)]
    public void Every_hostile_value_of_a_thirty_two_bit_font_field_is_a_finding(string field, int at)
    {
        byte[] whole = Sound();

        foreach (uint value in HostileU32(whole.Length))
        {
            Answered(WithU32(whole, at, value), field + " = " + Hex(value));
        }
    }

    /// <summary>
    /// The 16-bit half. These cannot overflow an <c>int</c>, and they are swept anyway: a
    /// <c>count</c> of <c>0xFFFF</c> asks the record loop for 786,420 bytes of a table that is 50
    /// bytes long, and a record's string offset is added to a storage offset before either is
    /// compared against anything.
    /// </summary>
    [Theory]
    [InlineData("numTables", 4)]
    [InlineData("the name table's record count", 30)]
    [InlineData("the name table's string storage offset", 32)]
    [InlineData("the first record's string length", 42)]
    [InlineData("the first record's string offset", 44)]
    public void Every_hostile_value_of_a_sixteen_bit_font_field_is_a_finding(string field, int at)
    {
        byte[] whole = Sound();

        foreach (int value in HostileU16)
        {
            byte[] mutated = [.. whole];
            BinaryPrimitives.WriteUInt16BigEndian(mutated.AsSpan(at), (ushort)value);
            Answered(mutated, field + " = " + Hex((uint)value));
        }
    }

    [Fact]
    public void Every_truncation_of_a_font_is_a_finding_rather_than_an_exception()
    {
        byte[] whole = Sound();

        for (int length = 0; length < whole.Length; length++)
        {
            string what = "truncated to " + length.ToString(CultureInfo.InvariantCulture) + " bytes";
            Answered(whole[..length], what).Ok.ShouldBeFalse(
                "a font whose own name table runs past the end of the file is not readable: " + what);
        }
    }

    [Fact]
    public void Every_truncation_of_a_collection_is_a_finding_rather_than_an_exception()
    {
        byte[] whole = Collection();
        whole.Length.ShouldBe(CollectionLength);
        OpenTypeNames.Read(whole).Ok.ShouldBeTrue("the control must read before its truncations are judged");

        for (int length = 0; length < whole.Length; length++)
        {
            string what = "truncated to " + length.ToString(CultureInfo.InvariantCulture) + " bytes";
            Answered(whole[..length], what).Ok.ShouldBeFalse(
                "a collection missing a member it declares is not the collection: " + what);
        }
    }

    /// <summary>
    /// The bytes every 16- and 32-bit row mutates, with their layout pinned: sfnt header 12, one
    /// table record 16, then a <c>name</c> table of 6 + 12 + one 7-character UTF-16BE string.
    /// </summary>
    private static byte[] Sound()
    {
        byte[] whole = Font();

        whole.Length.ShouldBe(FontLength, "the font's layout moved; the offsets below index into it");
        OpenTypeNames.Read(whole).Families.ShouldBe(
            ["Carlito"],
            "the control must be a font this reader reads, or the sweep asserts nothing");

        return whole;
    }

    /// <summary>Reads a file meant to be malformed and demands an answer rather than a throw.</summary>
    /// <param name="bytes">The mutated file.</param>
    /// <param name="what">How the failure names this case.</param>
    /// <returns>The result, so a caller can say more about it.</returns>
    private static OpenTypeNames.Result Answered(byte[] bytes, string what)
    {
        OpenTypeNames.Result result = Should.NotThrow(() => OpenTypeNames.Read(bytes), what);

        if (result.Ok)
        {
            // A hostile file is allowed to still name a family — what it may not do is name an
            // empty one, which is what a slice taken at the wrong place would produce.
            result.Families.ShouldNotBeEmpty(what);
            result.Families.ShouldAllBe(family => family.Length > 0, what);
        }
        else
        {
            result.Error.ShouldNotBeNullOrWhiteSpace(what);
            result.Families.ShouldBeEmpty(what);
        }

        return result;
    }

    private static byte[] WithU32(byte[] whole, int at, uint value)
    {
        byte[] mutated = [.. whole];
        BinaryPrimitives.WriteUInt32BigEndian(mutated.AsSpan(at), value);
        return mutated;
    }

    private static string Hex(uint value) => "0x" + value.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>
    /// The 32-bit values worth reading a structural field as. The three runs are the two sides of
    /// <c>int.MaxValue</c> and the top of the range: the first is where a widened comparison is the
    /// only thing between the guard and a negative offset, the second is where a <c>uint32</c>
    /// narrows negative, and the third is where it narrows to a small negative number.
    /// </summary>
    /// <param name="fileLength">The file's length, so the boundaries either side of it are swept too.</param>
    /// <returns>The values.</returns>
    private static List<uint> HostileU32(int fileLength)
    {
        var values = new List<uint>
        {
            0, 1, 2, 6, 11, 12, 13, 20, 27, 28, 0x0000_FFFF, 0x00FF_FFFF, 0x7F00_0000,
        };

        // Counted rather than compared: a `for (uint at = 0xFFFFFFF0; at <= 0xFFFFFFFF; at++)`
        // wraps to zero at the top of the range and never terminates.
        for (int i = 0; i < 16; i++)
        {
            values.Add(0x7FFF_FFF0u + (uint)i);
            values.Add(0x8000_0000u + (uint)i);
            values.Add(0xFFFF_FFF0u + (uint)i);
        }

        values.Add((uint)Math.Max(0, fileLength - 1));
        values.Add((uint)fileLength);
        values.Add((uint)(fileLength + 1));
        return values;
    }

    private static IReadOnlyList<int> HostileU16 =>
        [0, 1, 2, 3, 5, 6, 7, 12, 46, 50, 0x7FFF, 0x8000, 0xFFFE, 0xFFFF];
}
