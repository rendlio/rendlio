using System.Buffers.Binary;
using System.IO.Compression;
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
    public void No_scale_fixture_is_also_a_committed_fixture()
    {
        // The two groups are what tells the committed fixtures apart from the generated ones, and
        // CommittedFixtures is what FixtureRegeneration's write mode walks: one that leaked into it
        // would put 66 MiB into spec/fixtures/ the next time somebody regenerated. It would also
        // fail SecFixtureTests' "every generated fixture is committed" — after writing the file.
        HostileFileFactory.All.Intersect(HostileFileFactory.ScaleFixtures, StringComparer.Ordinal)
            .ShouldBeEmpty();
        HostileFileFactory.ScaleFixtures.Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBe(HostileFileFactory.ScaleFixtures.Count);
    }

    [Fact]
    public void Every_scale_fixture_is_built_from_its_id()
    {
        // At a legible scale: Build() produces the FS-12 §Fixtures sizes, and 66 MiB per call is
        // not what this test is about. ScaleFixtureTests asserts the full-scale quantities.
        HostileFileFactory.BuildSharedStringsExplosion(10).ShouldNotBeEmpty();
        HostileFileFactory.BuildStylesOverflow(10).ShouldNotBeEmpty();
        HostileFileFactory.BuildMergeExplosion(10).ShouldNotBeEmpty();
        HostileFileFactory.BuildCellsCap(10, 10).ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(1, "A")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(702, "ZZ")]
    [InlineData(703, "AAA")]
    [InlineData(HostileFileFactory.GridColumns, "XFD")]
    public void A_column_number_names_the_column_the_grid_calls_it(int column, string name)
    {
        // The cells-cap fixture's used range is only 60,014,592 cells if XFD really is column
        // 16,384; an off-by-one here would put the fixture under the 50M cap with every other
        // assertion still green. The boundaries are where bijective base-26 goes wrong.
        HostileFileFactory.ColumnName(column).ShouldBe(name);
    }

    [Fact]
    public void A_column_number_outside_the_grid_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => HostileFileFactory.ColumnName(0));
        Should.Throw<ArgumentOutOfRangeException>(
            () => HostileFileFactory.ColumnName(HostileFileFactory.GridColumns + 1));
    }

    [Fact]
    public void Write_mode_refuses_a_scale_fixture()
    {
        // FS-12 §Fixtures: a scale fixture's directory carries gen.json *instead of* input.xlsx.
        // Writing one would put 66 MiB into spec/fixtures/ and quietly turn it into the committed
        // kind. FixtureRegeneration walks All and so cannot reach this, which is exactly why the
        // refusal belongs on the writer rather than on that one caller.
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-");
        try
        {
            Should.Throw<ArgumentOutOfRangeException>(
                () => HostileFileFactory.Write(temp.FullName, HostileFileFactory.CellsCap));

            temp.EnumerateFileSystemInfos().ShouldBeEmpty();
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_scale_beyond_what_the_generator_can_write_is_refused()
    {
        // The shared-string index is fixed-width, and the buffer estimate is a product of that
        // width: past seven digits both claims quietly stop holding, so the builder refuses
        // rather than producing a part whose README no longer describes it.
        Should.Throw<ArgumentOutOfRangeException>(
            () => HostileFileFactory.BuildSharedStringsExplosion(HostileFileFactory.MaxGeneratedSharedStrings + 1));

        // One range per row, and a sheet cannot have more rows than the grid.
        Should.Throw<ArgumentOutOfRangeException>(
            () => HostileFileFactory.BuildMergeExplosion(HostileFileFactory.GridRows + 1));

        // Below two, the far corner of the used range would be A1 itself.
        Should.Throw<ArgumentOutOfRangeException>(() => HostileFileFactory.BuildCellsCap(1, 10));
        Should.Throw<ArgumentOutOfRangeException>(() => HostileFileFactory.BuildCellsCap(10, 1));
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
    public void The_widest_dense_sheet_a_single_letter_column_reference_holds_is_the_boundary()
    {
        // BuildDenseRows names its columns with one letter, so column 27 would be referenced as
        // "[" — a part that still parses as XML and is no longer a worksheet. The failure would
        // surface wherever that fixture is eventually opened rather than here, which is why the
        // writer refuses instead of emitting it. Same rule as the compound-file name above.
        string widest = WorksheetOf(HostileFileFactory.BuildDenseRows(1, HostileFileFactory.MaxDenseColumns));

        widest.ShouldContain("""<c r="Z1" t="inlineStr"><is><t>Z1</t></is></c>""");
        widest.ShouldNotContain("[");

        Should.Throw<ArgumentOutOfRangeException>(
            () => HostileFileFactory.BuildDenseRows(1, HostileFileFactory.MaxDenseColumns + 1));
    }

    [Fact]
    public void A_dense_sheet_is_the_rectangle_it_was_asked_for()
    {
        // The generator's whole contract: rows × columns cells, each carrying its own reference as
        // text so that the bytes are a function of the arguments and nothing else. SEC/cancel's
        // committed input is this rectangle, and SecAbortFixtureTests divides the part's length by
        // the cell count to argue about the million-row fixture's size — an off-by-one row here
        // would make that argument quietly wrong rather than fail it.
        string sheet = WorksheetOf(
            HostileFileFactory.BuildDenseRows(HostileFileFactory.CancelRows, HostileFileFactory.CancelColumns));

        Occurrences(sheet, "<row r=").ShouldBe(HostileFileFactory.CancelRows);
        Occurrences(sheet, "t=\"inlineStr\"")
            .ShouldBe(HostileFileFactory.CancelRows * HostileFileFactory.CancelColumns);
        sheet.ShouldContain("""<c r="A1" t="inlineStr"><is><t>A1</t></is></c>""");
        sheet.ShouldContain("""<c r="E200" t="inlineStr"><is><t>E200</t></is></c>""");
    }

    [Fact]
    public void A_dense_sheet_checks_its_dimensions()
    {
        // Zero is the documented floor, not an error: an empty sheetData is still a workbook, and
        // it is what the degenerate end of a size sweep asks for.
        Should.NotThrow(() => HostileFileFactory.BuildDenseRows(0, 0));

        Should.Throw<ArgumentOutOfRangeException>(() => HostileFileFactory.BuildDenseRows(-1, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => HostileFileFactory.BuildDenseRows(1, -1));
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

    /// <summary>The worksheet part of a package this generator built.</summary>
    /// <param name="container">The container bytes.</param>
    /// <returns>The part's XML.</returns>
    private static string WorksheetOf(byte[] container)
    {
        using var file = new MemoryStream(container);
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        using var reader = new StreamReader(entry);
        return reader.ReadToEnd();
    }

    /// <summary>Non-overlapping occurrences of <paramref name="value"/> in <paramref name="text"/>.</summary>
    /// <param name="text">The text to search.</param>
    /// <param name="value">What to count.</param>
    /// <returns>How many times it occurs.</returns>
    private static int Occurrences(string text, string value)
    {
        int count = 0;
        int at = text.IndexOf(value, StringComparison.Ordinal);
        while (at >= 0)
        {
            count++;
            at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
