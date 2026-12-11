using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §1.8 rules 1, 2 and 4: the sniff, the macro exclusion, the sample and the handle grammar.
/// </summary>
/// <remarks>
/// <para>Everything here runs over a temporary directory built from bytes this file composes.
/// §1.8's real population is third-party workbooks with no redistribution licence, so a fixture of
/// one would be the licensing incident the section exists to avoid — the arrangement
/// <c>tools/zoo-sweep.Tests</c> already uses over the same populations, and for the same
/// reason.</para>
/// <para>The containers are written with <see cref="ZipArchive"/> because what the sniff reads is a
/// real ZIP's entry names, and a hand-rolled byte string carrying the marker would pass a search
/// that a real container might not. The sniff does not walk the archive — that is §1.8 rule 1's own
/// decision — so this suite is what proves the literal search finds what a walk would.</para>
/// </remarks>
public sealed class BatteryPopulationTests
{
    /// <summary>FS-12 §3.1 step 1's cap, as every caller in the verb passes it.</summary>
    private const long Cap = 524_288_000L;

    [Fact]
    public void A_macro_free_spreadsheet_package_is_the_only_class_that_is_in_scope()
    {
        using var directory = new TempDirectory();

        Package(directory, "workbook", ["xl/workbook.xml"]);

        Classify(directory, "workbook").ShouldBe(BatteryFileClass.InScope);
    }

    [Fact]
    public void A_macro_enabled_package_is_excluded_rather_than_labelled()
    {
        // FS-13 §1.8 rule 1, and it is §2.1's amendment made structural: the rig condition is
        // "macro-free by container inspection", so a package carrying a macro project never becomes
        // a candidate at all — there is no in-scope row for it to sit in and be filtered out of
        // later.
        using var directory = new TempDirectory();

        Package(directory, "macro", ["xl/workbook.xml", "xl/vbaProject.bin"]);

        Classify(directory, "macro").ShouldBe(BatteryFileClass.MacroEnabled);
    }

    [Fact]
    public void The_macro_marker_is_found_wherever_it_lies_in_the_container()
    {
        // The sniff streams the file in chunks and carries an overlap between them, so a marker
        // straddling a boundary has to be found. Without the overlap the class of a file would
        // depend on the offset the marker happened to land at — and a macro-enabled package read as
        // macro-free is a file handed to the rig that §2.1's amendment does not admit.
        using var directory = new TempDirectory();

        Package(
            directory,
            "padded",
            ["xl/workbook.xml", "xl/vbaProject.bin"],
            padding: 300 * 1024);

        Classify(directory, "padded").ShouldBe(BatteryFileClass.MacroEnabled);
    }

    [Theory]
    [InlineData("docx", new[] { "word/document.xml" })]
    [InlineData("empty-zip", new string[0])]
    public void A_zip_with_no_workbook_part_is_counted_and_never_opened(string name, string[] entries)
    {
        // The expectation is a string rather than the enum: a public theory method may not take an
        // internal parameter type, and widening BatteryFileClass so a test could name it would make
        // a census vocabulary part of a surface nothing consumes.
        using var directory = new TempDirectory();

        Package(directory, name, entries);

        Classify(directory, name).ToString().ShouldBe(nameof(BatteryFileClass.ZipNonSpreadsheet));
    }

    [Fact]
    public void An_ole2_container_is_the_xls_family_and_is_out_of_scope()
    {
        using var directory = new TempDirectory();

        // The compound-file magic, then enough bytes that nothing else about the file is read.
        Write(directory, "book", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00, 0x00]);

        Classify(directory, "book").ShouldBe(BatteryFileClass.Ole2);
    }

    [Fact]
    public void Neither_magic_is_an_unknown_binary_and_a_file_too_short_to_hold_one_says_so()
    {
        using var directory = new TempDirectory();

        Write(directory, "noise", [0x7F, 0x45, 0x4C, 0x46, 0x02, 0x01, 0x01, 0x00, 0x00]);
        Write(directory, "stub", [0x50, 0x4B]);

        Classify(directory, "noise").ShouldBe(BatteryFileClass.UnknownBinary);
        Classify(directory, "stub").ShouldBe(BatteryFileClass.TooShort);
    }

    [Fact]
    public void A_file_past_the_size_cap_is_refused_unread()
    {
        // FS-12 §3.1 step 1 refuses after one stat call and before the file is opened, and §1.8's
        // census does the same. Driven by lowering the cap rather than by writing half a gigabyte:
        // what is under test is that the length decides before the bytes are read, and a cap of ten
        // bytes proves that as well as a cap of five hundred megabytes would.
        using var directory = new TempDirectory();

        Package(directory, "big", ["xl/workbook.xml"]);

        BatteryPopulation.Classify(Path.Combine(directory.Path, "big"), maxFileSizeBytes: 10)
            .ShouldBe(BatteryFileClass.Oversize);
    }

    [Fact]
    public void A_file_that_is_not_there_is_a_fact_about_the_machine()
    {
        using var directory = new TempDirectory();

        BatteryPopulation.Classify(Path.Combine(directory.Path, "absent"), Cap)
            .ShouldBe(BatteryFileClass.Unreadable);
    }

    [Fact]
    public void The_walk_is_recursive_and_ordinal()
    {
        // Directory enumeration order is unspecified and the two operating systems this repo gates
        // on do not agree on it, so the handle a file gets would otherwise be a property of the
        // host. Ordinal and not the OS collation: 'B' sorts before 'a' by bytes and after it by
        // most collations, which is what the names below are chosen to show.
        using var directory = new TempDirectory();

        foreach (string relativePath in new[] { "z/a", "B", "a", "z/B" })
        {
            string absolute = Path.Combine(
                directory.Path,
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            File.WriteAllBytes(absolute, [0x00]);
        }

        BatteryPopulation.Enumerate(directory.Path)
            .ShouldBe(["B", "a", "z/B", "z/a"], ignoreOrder: false);
    }

    [Fact]
    public void The_sample_is_the_n_smallest_selection_keys_and_is_a_stated_vector()
    {
        // A pure function's vector. The five names and the seed are fixed here, the expected answer
        // is computed in this file from FS-13 §1.8 rule 2's own definition — SHA-256 over
        // seed + "\n" + relativePath, ordered by the digest's bytes — and the two are compared. A
        // test that called the implementation twice would agree with a wrong implementation.
        string[] population = ["alpha/one", "alpha/two", "beta/three", "beta/four", "gamma/five"];

        string[] expected =
        [
            .. population
                .OrderBy(path => Key("seed-1", path), ByteOrder.Instance)
                .ThenBy(path => path, StringComparer.Ordinal)
                .Take(3)
                .Order(StringComparer.Ordinal),
        ];

        BatteryPopulation.Sample(population, "seed-1", 3).ShouldBe(expected, ignoreOrder: false);

        // And the answer is not the ordinal-first three, which is what a selection that forgot to
        // hash would produce — the one wrong implementation this row has to be able to see.
        expected.ShouldNotBe([.. population.Order(StringComparer.Ordinal).Take(3)]);
    }

    [Fact]
    public void Two_seeds_over_one_population_select_different_files()
    {
        string[] population =
            [.. Enumerable.Range(0, 40).Select(index => "f/" + index.ToString("00", CultureInfo.InvariantCulture))];

        IReadOnlyList<string> first = BatteryPopulation.Sample(population, "a", 5);
        IReadOnlyList<string> second = BatteryPopulation.Sample(population, "b", 5);

        first.Order(StringComparer.Ordinal).ShouldNotBe(second.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_seed_and_the_path_cannot_run_together()
    {
        // The newline in rule 2's key is a separator and not decoration: without it, seed "ab" over
        // path "c" and seed "a" over path "bc" hash the same bytes, so two runs that named different
        // seeds could select the same files and a reader could not tell which run a ledger came
        // from.
        Key("ab", "c").ShouldNotBe(Key("a", "bc"));
    }

    [Fact]
    public void The_sample_is_ordered_ordinally_because_that_is_the_order_handles_are_minted_in()
    {
        string[] population = ["z", "a", "m", "b"];

        IReadOnlyList<string> sampled = BatteryPopulation.Sample(population, "s", 4);

        sampled.ShouldBe([.. population.Order(StringComparer.Ordinal)], ignoreOrder: false);
    }

    [Fact]
    public void A_sample_larger_than_the_population_takes_the_whole_of_it()
    {
        BatteryPopulation.Sample(["a", "b"], "s", 9).Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(1, "BAT-0001")]
    [InlineData(42, "BAT-0042")]
    [InlineData(9999, "BAT-9999")]
    public void A_handle_is_a_position_four_digits_wide(int position, string expected) =>
        BatteryPopulation.Handle(position).ShouldBe(expected);

    [Theory]
    [InlineData(0)]
    [InlineData(10000)]
    public void A_position_outside_the_grammar_throws_rather_than_minting_a_handle(int position) =>
        Should.Throw<ArgumentOutOfRangeException>(() => BatteryPopulation.Handle(position));

    [Fact]
    public void A_battery_handle_is_not_a_corpus_id()
    {
        // FS-13 §1.8 rule 4 in one assertion, and it is the rule the whole section rests on: a
        // handle is a position in one run's ledger, so §1.3 rule 1's grammar must go on refusing it.
        // Teaching IsWellFormedId about BAT- would make a handle an id everywhere — `validate` would
        // admit a corpus entry called BAT-0001, and a handle could be written into
        // spec/corpus-baseline.json.
        CorpusValidator.IsWellFormedId("BAT-0001").ShouldBeFalse();
        CorpusValidator.IsWellFormedId("PUB-0001").ShouldBeTrue();

        BatteryPopulation.IsHandle("BAT-0001").ShouldBeTrue();
        BatteryPopulation.IsHandle("PUB-0001").ShouldBeFalse();
        BatteryPopulation.IsHandle("BAT-001").ShouldBeFalse();
        BatteryPopulation.IsHandle("BAT-000a").ShouldBeFalse();
        BatteryPopulation.IsHandle("bat-0001").ShouldBeFalse();
    }

    [Fact]
    public void An_oracle_sidecar_reads_under_the_handle_grammar_and_not_under_the_corpus_one()
    {
        // The reader `oracle-runner battery-export` writes for and `harness battery --score` reads
        // back. The same bytes are a sidecar under one grammar and not under the other, which is the
        // whole point of the parameter: nothing else in the tree passes anything but the corpus
        // grammar.
        string json = new OracleRecord(
            "BAT-0007",
            TestCorpus.Hash([1]),
            "16.0.19029.20144",
            "MEC",
            new DateTimeOffset(2026, 3, 14, 9, 0, 0, TimeSpan.Zero),
            "synthetic-rig",
            TestCorpus.Hash([2]),
            TestCorpus.Hash([3]),
            TestCorpus.Hash([4])).ToJson();

        OracleRecord.TryRead(json, OracleIdGrammar.BatteryHandle, out OracleRecord? record, out string? reason)
            .ShouldBeTrue(reason);
        record.ShouldNotBeNull().CorpusId.ShouldBe("BAT-0007");

        OracleRecord.TryRead(json, out _, out string? refused).ShouldBeFalse();
        refused.ShouldNotBeNull().ShouldContain("^(PUB|CNF)");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\":1}")]
    [InlineData("{\"schemaVersion\":1,\"dataset\":\"t\",\"dir\":\"d\",\"runId\":\"abc\"}")]
    public void A_document_that_parses_but_declares_nothing_is_not_a_plan(string json)
    {
        // "Will not parse" is not the whole of "is not a plan". Each of these is well-formed JSON,
        // so the deserialiser returns a record whose non-nullable members are null — and a null
        // that reached `BatteryLeakGuard` would be dereferenced there, turning the caller's own
        // "is not a plan document" diagnostic into a NullReferenceException and exit 2 on a stack
        // trace. The third row is the one a laxer check would let through: four members present and
        // the seed and the two lists absent.
        BatteryDocuments.ReadPlan(json).ShouldBeNull();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\":1,\"runId\":\"abc\"}")]
    public void A_document_that_parses_but_declares_nothing_is_not_an_export(string json) =>
        BatteryDocuments.ReadExport(json).ShouldBeNull();

    [Fact]
    public void The_documents_this_tool_writes_still_read_back()
    {
        // The other half, and the half that keeps the two rows above from passing by refusing
        // everything: a plan and an export this tool rendered are read back as themselves.
        //
        // Compared as rendered bytes rather than by record equality, which on these two would be a
        // reference comparison of the list members — `Render` -> `Read` -> `Render` is the property
        // a reader of a stored document actually depends on, and it sees every member.
        string plan = BatteryDocuments.Render(
            new BatteryPlanDocument(1, "synthetic", "d:/population", "abcdef012345", 9, [], 4, 1, 2, "7", []));

        BatteryDocuments.Render(BatteryDocuments.ReadPlan(plan).ShouldNotBeNull()).ShouldBe(plan);

        string export = BatteryDocuments.Render(
            new BatteryExportDocument(1, "abcdef012345", "16.0.19029.20144-MEC", 1, 0, 0, null, []));

        BatteryDocuments.Render(BatteryDocuments.ReadExport(export).ShouldNotBeNull()).ShouldBe(export);
    }

    /// <summary>
    /// The chunk the sniff streams a container in, as <c>BatteryPopulation</c> spells it.
    /// </summary>
    /// <remarks>
    /// Restated here because the production constant is private, and restated rather than widened:
    /// this is a test's knowledge of an implementation detail, not a second definition of one. If
    /// that constant moves, this row stops straddling a boundary — so the offsets below are chosen
    /// so the theory cannot then pass silently: <see cref="Straddle"/> asserts both a macro-enabled
    /// and a macro-free container at every one of them, and the pair can only agree if the search
    /// ran over the bytes at all.
    /// </remarks>
    private const int SniffChunkBytes = 64 * 1024;

    /// <summary>The longer of the two entry-name markers — <c>xl/vbaProject.bin</c>.</summary>
    private const int LongestMarker = 17;

    [Theory]

    // Every straddle: one byte of the marker in the first chunk, then two, and so on to sixteen.
    [InlineData(SniffChunkBytes - 1)]
    [InlineData(SniffChunkBytes - 2)]
    [InlineData(SniffChunkBytes - 8)]
    [InlineData(SniffChunkBytes - LongestMarker + 2)]
    [InlineData(SniffChunkBytes - LongestMarker + 1)]

    // The two neighbours that do not straddle, so a pass here is not a pass for want of a boundary.
    [InlineData(SniffChunkBytes - LongestMarker)]
    [InlineData(SniffChunkBytes)]
    public void A_macro_marker_lying_across_the_sniffs_chunk_boundary_is_still_found(int offset)
    {
        // The overlap carried between chunks is one byte short of the longest marker, and an
        // off-by-one there makes the CLASS OF A FILE depend on the offset the marker landed at. The
        // consequence is not a miscount: a macro-enabled package read as macro-free is a file handed
        // to the rig that FS-13 §2.1's amendment does not admit, which is the one condition of that
        // amendment this census is solely responsible for.
        //
        // Hand-rolled bytes and not a ZipArchive, which is the opposite of what the rows above do
        // and for a reason they do not have: what is measured here is the STREAMING, so the marker
        // has to sit at a byte offset this test chose, and no compressor lets a caller choose one.
        // Those rows are what keep the literal search honest against a container a real writer
        // produced; this one is what keeps it honest across a buffer boundary.
        using var directory = new TempDirectory();

        Straddle(directory, "macro", offset, macros: true);
        Straddle(directory, "clean", offset, macros: false);

        Classify(directory, "macro").ShouldBe(
            BatteryFileClass.MacroEnabled,
            "the macro marker begins at byte " + offset.ToString(CultureInfo.InvariantCulture));

        // The control, and it is what makes the row above mean something: the two files differ only
        // in the seventeen bytes at that offset, so a sniff that answered MacroEnabled for anything
        // would fail here instead.
        Classify(directory, "clean").ShouldBe(BatteryFileClass.InScope);
    }

    [Theory]
    [InlineData("", "does not open with the header")]
    [InlineData("handle\trelativePath\tsha256\tclass\tscreen\tcode", null)]
    [InlineData("BAT-0001\ta\tb\tInScope\tParseOk\t-", "does not open with the header")]
    [InlineData("\tBAT-0001\ta\tb\tInScope\tParseOk\t-", null)]
    [InlineData("\tBAT-0001\ta\tb\tInScope\tParseOk", "has 5 columns, not 6")]
    [InlineData("\tBAT-0001\ta\tb\tInScope\tParseOk\t-\textra", "has 7 columns, not 6")]
    [InlineData("\tPUB-0001\ta\tb\tInScope\tParseOk\t-", "where a BAT-nnnn handle belongs")]
    [InlineData("\tBAT-001\ta\tb\tInScope\tParseOk\t-", "where a BAT-nnnn handle belongs")]
    [InlineData("\tBAT-0001\ta\tb\tSpreadsheet\tParseOk\t-", "census does not declare")]
    [InlineData("\tBAT-0001\ta\tb\tinscope\tParseOk\t-", "census does not declare")]
    public void The_ledger_reader_refuses_a_file_a_consumer_would_read_short(
        string body,
        string? expected)
    {
        // Every consumer of a ledger keys on a column POSITION — the export runner reads the class
        // and the screen verdict to decide what desktop Excel may be handed, and the scorer reads
        // the handle and the relative path — so a file with a column missing has to be refused
        // rather than read short. A leading tab in a row above is the header line: the case is
        // written as "<header><row>" and the header is prepended below.
        string text = body.StartsWith('\t')
            ? string.Join('\t', BatteryLedger.Columns) + "\n" + body[1..] + "\n"
            : body;

        bool read = BatteryLedger.TryRead(
            text,
            out IReadOnlyList<BatteryLedgerRow>? rows,
            out string? reason);

        if (expected is null)
        {
            // The two rows that keep this theory from passing by refusing everything handed to it:
            // the header alone is a ledger of no rows, and the header with one well-formed row is a
            // ledger of one — read back to the last cell, where the dash is an absent code.
            read.ShouldBeTrue(reason);
            reason.ShouldBeNull();

            if (!body.StartsWith('\t'))
            {
                rows.ShouldNotBeNull().ShouldBeEmpty();
                return;
            }

            BatteryLedgerRow row = rows.ShouldNotBeNull().ShouldHaveSingleItem();
            row.Handle.ShouldBe("BAT-0001");
            row.Class.ShouldBe(BatteryFileClass.InScope);
            row.ParsedCleanly.ShouldBeTrue();
            row.Code.ShouldBeNull();
            BatteryLedger.Render(rows).ShouldBe(text);
            return;
        }

        read.ShouldBeFalse();
        rows.ShouldBeNull();
        reason.ShouldNotBeNull().ShouldContain(expected);
    }

    /// <summary>
    /// A ZIP-magic container whose <c>xl/vbaProject.bin</c> marker begins at a chosen byte offset.
    /// </summary>
    /// <param name="directory">Where it goes.</param>
    /// <param name="name">Its file name.</param>
    /// <param name="offset">Where the macro marker begins, or where the filler stands instead.</param>
    /// <param name="macros">Whether to write the marker at all.</param>
    /// <remarks>
    /// The filler is a fixed arithmetic sequence in <c>0x80..0xBF</c> — no ASCII letters, so it can
    /// carry neither marker by accident — and it is arithmetic rather than random because this
    /// project's rule is that two runs write identical bytes.
    /// </remarks>
    private static void Straddle(TempDirectory directory, string name, int offset, bool macros)
    {
        byte[] bytes = new byte[offset + LongestMarker + 64];
        for (int index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)(0x80 + (index % 0x40));
        }

        // The two magics the sniff reads first: "PK" makes it a ZIP, and the workbook part name
        // makes it a spreadsheet package. Both sit in the first chunk whatever the offset is.
        bytes[0] = (byte)'P';
        bytes[1] = (byte)'K';
        Encoding.UTF8.GetBytes("xl/workbook.xml").CopyTo(bytes, 8);

        if (macros)
        {
            byte[] marker = Encoding.UTF8.GetBytes("xl/vbaProject.bin");
            marker.Length.ShouldBe(LongestMarker);
            marker.CopyTo(bytes, offset);
        }

        Write(directory, name, bytes);
    }

    /// <summary>FS-13 §1.8 rule 2's key, composed here from the FS's own definition.</summary>
    private static byte[] Key(string seed, string relativePath) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(seed + "\n" + relativePath));

    private static BatteryFileClass Classify(TempDirectory directory, string name) =>
        BatteryPopulation.Classify(Path.Combine(directory.Path, name), Cap);

    private static void Write(TempDirectory directory, string name, byte[] bytes) =>
        File.WriteAllBytes(Path.Combine(directory.Path, name), bytes);

    /// <summary>A real ZIP container with the named entries, optionally padded past a chunk.</summary>
    /// <param name="directory">Where it goes.</param>
    /// <param name="name">Its file name — no extension, as the population's files have none.</param>
    /// <param name="entries">The entry names, written empty.</param>
    /// <param name="padding">
    /// Bytes of an incompressible leading entry, so the markers in the central directory land past
    /// the sniff's first chunk.
    /// </param>
    private static void Package(
        TempDirectory directory,
        string name,
        string[] entries,
        int padding = 0)
    {
        using var stream = new FileStream(Path.Combine(directory.Path, name), FileMode.Create);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

        if (padding > 0)
        {
            // Stored rather than deflated, and pseudo-random rather than zeros: a run of zeros
            // deflates to nothing and the entry names would stay inside the first chunk. The
            // sequence is a fixed arithmetic one — no `Random`, because this project's own rule is
            // that two runs write identical bytes.
            ZipArchiveEntry entry = archive.CreateEntry("pad", CompressionLevel.NoCompression);
            using Stream writer = entry.Open();
            byte[] bytes = new byte[padding];
            for (int index = 0; index < bytes.Length; index++)
            {
                bytes[index] = (byte)((index * 37) % 251);
            }

            writer.Write(bytes);
        }

        foreach (string entryName in entries)
        {
            archive.CreateEntry(entryName);
        }
    }

    /// <summary>Orders two digests by their bytes — FS-13 §1.8 rule 2's own comparison.</summary>
    private sealed class ByteOrder : IComparer<byte[]>
    {
        internal static ByteOrder Instance { get; } = new();

        public int Compare(byte[]? x, byte[]? y) =>
            x is null || y is null ? 0 : x.AsSpan().SequenceCompareTo(y.AsSpan());
    }
}
