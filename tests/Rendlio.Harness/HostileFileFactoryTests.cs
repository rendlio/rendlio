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

    // Every fixture that is an archive: the committed ones and the generated ones alike. Only
    // the raw pair (not-a-zip, encrypted-cfb) is deliberately not a container.
    public static TheoryData<string> ContainerFixtures =>
        new([.. HostileFileFactory.ZipFixtures, .. HostileFileFactory.GeneratedFixtures]);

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
        // For a committed fixture the committed file is the oracle, so a generator that varied
        // between runs would make the provenance assertions in SecFixtureTests unfalsifiable
        // rather than green. For a generated one there is no committed oracle at all, so this
        // is the only place its determinism is established.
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
        // Three kinds, and which one a fixture belongs to decides what is asserted about it:
        // a committed zip is compared to the tree by entry shape, a committed raw file byte for
        // byte, and a generated one is produced at test run and never committed at all. A
        // fixture in two lists, or in none, would quietly get the wrong treatment.
        IReadOnlyList<string>[] lists =
        [
            HostileFileFactory.ZipFixtures,
            HostileFileFactory.RawFixtures,
            HostileFileFactory.GeneratedFixtures,
        ];

        HostileFileFactory.All.Count.ShouldBe(lists.Sum(static list => list.Count));
        HostileFileFactory.All.Distinct(StringComparer.Ordinal).Count().ShouldBe(HostileFileFactory.All.Count);
        HostileFileFactory.CommittedFixtures.ShouldBe(
            HostileFileFactory.All.Except(HostileFileFactory.GeneratedFixtures, StringComparer.Ordinal));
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
    public void The_longest_stream_name_a_directory_entry_holds_is_the_boundary()
    {
        // MS-CFB §2.6.1 gives the name a 64-byte UTF-16LE field and requires it NUL-terminated,
        // so 31 characters is the most that fits. One more would still be written — over the
        // fields that follow the name — and the result would be a compound file that is not the
        // thing the fixture says it is, which is why the builder refuses rather than truncates.
        string longest = new('x', HostileFileFactory.MaxCompoundFileStreamName);
        byte[] file = HostileFileFactory.BuildCompoundFile(longest);
        int nameEnd = HostileFileFactory.CompoundFileHeaderLength + (2 * longest.Length);

        Encoding.Unicode.GetString(file, HostileFileFactory.CompoundFileHeaderLength, 2 * longest.Length)
            .ShouldBe(longest);
        file[nameEnd].ShouldBe((byte)0);
        file[nameEnd + 1].ShouldBe((byte)0);

        Should.Throw<ArgumentOutOfRangeException>(() => HostileFileFactory.BuildCompoundFile(longest + "x"));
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
    [Fact]
    public void Write_mode_replaces_an_input_that_is_already_there()
    {
        // FixtureRegeneration's RENDLIO_WRITE_FIXTURES=1 path writes over the committed files,
        // and the byte-identity of those files is proved by re-running it and finding no diff.
        // A Write that declined to overwrite would make that regeneration a no-op, which would
        // leave the proof passing without ever having compared anything.
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-");
        try
        {
            string input = Path.Combine(temp.FullName, HostileFileFactory.InputFileName);
            File.WriteAllBytes(input, [0xDE, 0xAD]);

            HostileFileFactory.Write(temp.FullName, HostileFileFactory.NotAZip);

            File.ReadAllBytes(input).ShouldBe(HostileFileFactory.Build(HostileFileFactory.NotAZip));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
