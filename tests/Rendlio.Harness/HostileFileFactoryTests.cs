using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// Self-tests for the hostile-input generator. They assert what the generator owes its callers
/// and nothing about the engine — a fixture's outcome is asserted against the committed bytes in
/// <c>tests/Rendlio.Ooxml.Tests/SecFixtureTests.cs</c>, which is where it belongs. What is left
/// here is the property those assertions depend on and cannot themselves check: that one fixture
/// id always produces one set of bytes.
/// </summary>
public sealed class HostileFileFactoryTests
{
    private const uint LocalFileHeaderSignature = 0x0403_4B50;

    private static readonly byte[] LocalFileHeaderMagic = [0x50, 0x4B, 0x03, 0x04];

    private static readonly byte[] EmptyArchiveMagic = [0x50, 0x4B, 0x05, 0x06];

    public static TheoryData<string> AllFixtures => new(HostileFileFactory.All);

    public static TheoryData<string> ContainerFixtures => new(HostileFileFactory.ZipFixtures);

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_is_built_from_its_id(string fixture)
    {
        HostileFileFactory.Build(fixture).ShouldNotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Building_a_fixture_twice_gives_the_same_bytes(string fixture)
    {
        // The committed file is the oracle, so a generator that varied between runs would make
        // the provenance assertions in SecFixtureTests unfalsifiable rather than green.
        HostileFileFactory.Build(fixture).ShouldBe(HostileFileFactory.Build(fixture), fixture);
    }

    [Theory]
    [MemberData(nameof(ContainerFixtures))]
    public void Every_container_fixture_opens_with_a_local_file_header(string fixture)
    {
        byte[] container = HostileFileFactory.Build(fixture);

        BinaryPrimitives.ReadUInt32LittleEndian(container).ShouldBe(LocalFileHeaderSignature, fixture);
    }

    [Fact]
    public void The_fixture_lists_are_disjoint_and_All_is_their_union()
    {
        HostileFileFactory.ZipFixtures.Intersect(HostileFileFactory.RawFixtures, StringComparer.Ordinal)
            .ShouldBeEmpty();
        HostileFileFactory.All.Count.ShouldBe(
            HostileFileFactory.ZipFixtures.Count + HostileFileFactory.RawFixtures.Count);
        HostileFileFactory.All.Distinct(StringComparer.Ordinal).Count().ShouldBe(HostileFileFactory.All.Count);
    }

    [Fact]
    public void An_unknown_fixture_id_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => HostileFileFactory.Build("SEC/no-such-fixture"));
    }

    [Fact]
    public void The_not_a_zip_fixture_carries_no_container_signature()
    {
        // FS-01 §1.1 classifies on the first eight bytes, so "random bytes" is only the right
        // fixture for W1001 while those eight bytes are neither a PK signature nor CFB magic.
        // The noise is deterministic, so this is a property of the fixture, not of a lucky run.
        byte[] noise = HostileFileFactory.Build(HostileFileFactory.NotAZip);

        noise.Length.ShouldBe(HostileFileFactory.NotAZipBytes);
        noise.AsSpan(0, 4).SequenceEqual(LocalFileHeaderMagic).ShouldBeFalse();
        noise.AsSpan(0, 4).SequenceEqual(EmptyArchiveMagic).ShouldBeFalse();
        noise.AsSpan(0, HostileFileFactory.CompoundFileSignature.Length)
            .SequenceEqual(HostileFileFactory.CompoundFileSignature)
            .ShouldBeFalse();
    }

    [Fact]
    public void The_compound_file_builder_writes_the_signature_and_the_stream_name()
    {
        const string Stream = HostileFileFactory.EncryptedPackageStream;
        byte[] file = HostileFileFactory.BuildCompoundFile(Stream);

        file.Length.ShouldBe(
            HostileFileFactory.CompoundFileHeaderLength + HostileFileFactory.CompoundFileDirectoryEntryLength);
        file.AsSpan(0, HostileFileFactory.CompoundFileSignature.Length)
            .SequenceEqual(HostileFileFactory.CompoundFileSignature)
            .ShouldBeTrue();

        // MS-CFB §2.6.1: the name sits UTF-16LE at the head of the directory entry.
        Encoding.Unicode.GetString(file, HostileFileFactory.CompoundFileHeaderLength, 2 * Stream.Length)
            .ShouldBe(Stream);
    }

    [Fact]
    public void Write_mode_creates_the_directory_and_names_the_input_file()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-");
        try
        {
            string directory = Path.Combine(temp.FullName, "duplicate-part");
            HostileFileFactory.Write(directory, HostileFileFactory.DuplicatePart);

            string input = Path.Combine(directory, HostileFileFactory.InputFileName);
            File.Exists(input).ShouldBeTrue();
            File.ReadAllBytes(input).ShouldBe(HostileFileFactory.Build(HostileFileFactory.DuplicatePart));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
