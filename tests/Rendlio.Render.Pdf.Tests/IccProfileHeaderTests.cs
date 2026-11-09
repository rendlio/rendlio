using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="IccProfileHeader"/> against synthetic profiles — the shapes the bundled asset is not
/// and therefore cannot pin.
/// </summary>
/// <remarks>
/// <para>
/// The load-bearing pair is <see cref="Component_count_and_alternate_space_follow_the_data_colour_space"/>
/// and <see cref="An_unsupported_data_colour_space_is_refused"/>. FS-07 §7 row 3's stream
/// dictionary carries <c>/N</c> and <c>/Alternate</c>, and the profile bundled today is RGB — so a
/// hardcoded <c>3</c> and a hardcoded <c>/DeviceRGB</c> would pass every assertion made against
/// the real asset, in both this assembly and the fixture's. Only a greyscale and a CMYK header can
/// tell the two implementations apart, and neither exists in this tree.
/// </para>
/// <para>
/// The headers below are built rather than committed: 132 bytes with four signatures and three
/// integers in them is less code than a fixture directory, and a committed one would be a
/// third-party binary under a licence nobody checked (FS-00 §5) for no gain.
/// </para>
/// </remarks>
public sealed class IccProfileHeaderTests
{
    [Fact]
    public void The_prefix_length_is_the_header_plus_the_tag_count()
    {
        // 128 + 4. Stated because every offset below is relative to it and an off-by-four would
        // read the tag count out of the reserved field, where it is always zero.
        Assert.Equal(132, IccProfileHeader.PrefixLength);
    }

    [Theory]
    [InlineData("GRAY", 1, "DeviceGray")]
    [InlineData("RGB ", 3, "DeviceRGB")]
    [InlineData("CMYK", 4, "DeviceCMYK")]
    public void Component_count_and_alternate_space_follow_the_data_colour_space(
        string space,
        int components,
        string alternate)
    {
        var header = IccProfileHeader.Parse(Profile(dataColourSpace: space));

        Assert.Equal(space, header.DataColourSpace);
        Assert.Equal(components, header.ComponentCount);
        Assert.Equal(alternate, header.AlternateColourSpace);
    }

    [Theory]
    [InlineData("Lab ")]
    [InlineData("XYZ ")]
    [InlineData("2CLR")]
    [InlineData("    ")]
    public void An_unsupported_data_colour_space_is_refused(string space)
    {
        // ISO 32000-1 §8.6.5.5 gives /N three legal values, so a profile in any other space has no
        // stream dictionary this emitter can write. Refused at parse rather than defaulted to 3.
        InvalidDataException thrown = Assert.Throws<InvalidDataException>(() => IccProfileHeader.Parse(Profile(dataColourSpace: space)));

        Assert.Contains(space, thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_profile_shorter_than_the_prefix_is_refused()
    {
        byte[] truncated = Profile()[..(IccProfileHeader.PrefixLength - 1)];

        InvalidDataException thrown = Assert.Throws<InvalidDataException>(() => IccProfileHeader.Parse(truncated));

        Assert.Contains("131", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_profile_without_the_acsp_signature_is_refused()
    {
        byte[] bytes = Profile();
        Encoding.ASCII.GetBytes("nope").CopyTo(bytes, 36);

        InvalidDataException thrown = Assert.Throws<InvalidDataException>(() => IccProfileHeader.Parse(bytes));

        Assert.Contains("acsp", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("nope", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_profile_whose_declared_size_is_not_its_length_is_refused()
    {
        // What a truncated or padded asset looks like, and the reason it cannot be tolerated: the
        // declared size is not what /Length is computed from, but a profile that disagrees with its
        // own header is one whose tag table points past its end.
        byte[] bytes = Profile();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0), (uint)bytes.Length + 8);

        InvalidDataException thrown = Assert.Throws<InvalidDataException>(() => IccProfileHeader.Parse(bytes));

        Assert.Contains("140", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("132", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_version_is_read_as_major_minor_bugfix()
    {
        // ICC.1 §7.2.4 packs minor and bugfix as BCD nibbles of one byte, so 0x04302000 is 4.3.0
        // and NOT 4.48.x. Both of the collection's sRGB profiles are covered: 0x02100000 is the
        // v2 one this assembly bundles, 0x04200000 the v4 one ADR-016 records as the swap path.
        Assert.Equal("2.1.0", IccProfileHeader.Parse(Profile(rawVersion: 0x02100000)).VersionText);
        Assert.Equal("4.2.0", IccProfileHeader.Parse(Profile(rawVersion: 0x04200000)).VersionText);
        Assert.Equal("4.3.0", IccProfileHeader.Parse(Profile(rawVersion: 0x04300000)).VersionText);
        Assert.Equal("2.4.1", IccProfileHeader.Parse(Profile(rawVersion: 0x02410000)).VersionText);
    }

    [Fact]
    public void The_class_the_pcs_and_the_tag_count_are_read_from_their_own_offsets()
    {
        // Four fields at four fixed offsets: a transposition would leave every one of them holding
        // a neighbour's signature, and 'mntr' vs 'XYZ ' is the pair that makes that visible.
        var header = IccProfileHeader.Parse(Profile(
            deviceClass: "prtr",
            profileConnectionSpace: "Lab ",
            tagCount: 9));

        Assert.Equal("prtr", header.DeviceClass);
        Assert.Equal("Lab ", header.ProfileConnectionSpace);
        Assert.Equal(9u, header.TagCount);
        Assert.Equal((uint)IccProfileHeader.PrefixLength, header.DeclaredSize);
    }

    /// <summary>
    /// A syntactically valid 132-byte ICC prefix. Everything not named is zero, which is what the
    /// reserved fields of a real header are.
    /// </summary>
    /// <param name="dataColourSpace">Bytes 16–19.</param>
    /// <param name="rawVersion">Bytes 8–11.</param>
    /// <param name="deviceClass">Bytes 12–15.</param>
    /// <param name="profileConnectionSpace">Bytes 20–23.</param>
    /// <param name="tagCount">Bytes 128–131.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Profile(
        string dataColourSpace = "RGB ",
        uint rawVersion = 0x02100000,
        string deviceClass = "mntr",
        string profileConnectionSpace = "XYZ ",
        uint tagCount = 0)
    {
        byte[] bytes = new byte[IccProfileHeader.PrefixLength];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0), (uint)bytes.Length);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), rawVersion);
        Encoding.ASCII.GetBytes(deviceClass).CopyTo(bytes, 12);
        Encoding.ASCII.GetBytes(dataColourSpace).CopyTo(bytes, 16);
        Encoding.ASCII.GetBytes(profileConnectionSpace).CopyTo(bytes, 20);
        Encoding.ASCII.GetBytes("acsp").CopyTo(bytes, 36);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(128), tagCount);
        return bytes;
    }
}
