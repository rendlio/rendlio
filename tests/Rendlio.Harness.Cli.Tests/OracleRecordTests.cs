using System.Text.Json;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The <c>&lt;id&gt;.oracle.json</c> sidecar of FS-13 §2.2 rule 3, and the two hash fields §2.5 and
/// §2.1 require of the runner.
/// </summary>
/// <remarks>
/// A sidecar is the only thing tying an oracle PDF to the build, the machine and the workbook that
/// produced it. Every rejection below is a shape that would otherwise be recorded as a baseline and
/// then scored against — which is worse than no baseline, because a number would be published from
/// it.
/// </remarks>
public sealed class OracleRecordTests
{
    private const string Hash1 = "3f5a1e2b4c6d8f0a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f607182";
    private const string Hash2 = "aa11bb22cc33dd44ee55ff66007788990011223344556677889900aabbccddee";
    private const string FontHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string PaletteHash = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    [Fact]
    public void The_nine_fields_are_the_FS_seven_plus_the_two_hashes_in_that_order()
    {
        // FS-13 §2.2 rule 3 lists seven; §2.5 and §2.1 each require an eighth and a ninth "in each
        // oracle.json" without the sketch having been updated. This PR folds both into the FS, and
        // this is the assertion that the code and that edit agree.
        OracleRecord.Fields.ShouldBe(
            [
                "corpusId",
                "sha256OfInput",
                "excelBuild",
                "channel",
                "exportedAtUtc",
                "machine",
                "sha256OfPdf",
                "fontListHash",
                "resolvedPaletteHash",
            ],
            ignoreOrder: false);
    }

    [Fact]
    public void A_record_round_trips_through_its_canonical_text()
    {
        OracleRecord written = Sample();

        OracleRecord.TryRead(written.ToJson(), out OracleRecord? read, out string? reason)
            .ShouldBeTrue(reason);
        read.ShouldBe(written);
    }

    [Fact]
    public void The_canonical_text_is_LF_two_space_indented_and_ends_in_a_newline()
    {
        // A sidecar is compared to nothing and diffed against everything: §2.4 step 3 reads two
        // whole trees oracle-vs-oracle. Bytes that depended on which OS wrote them would report
        // every file as changed. docs/DEVELOPMENT.md §6 checklist row 6 is this exact class.
        string json = Sample().ToJson();

        json.ShouldNotContain("\r");
        json.ShouldEndWith("}\n");
        json.Split('\n')[1].ShouldStartWith("  \"corpusId\"");
    }

    [Fact]
    public void The_fields_are_written_in_the_declared_order()
    {
        string json = Sample().ToJson();

        int[] offsets = [.. OracleRecord.Fields.Select(field => json.IndexOf('"' + field + '"', StringComparison.Ordinal))];

        offsets.ShouldAllBe(offset => offset >= 0);
        offsets.ShouldBe([.. offsets.Order()], ignoreOrder: false);
    }

    [Fact]
    public void The_timestamp_is_seconds_precision_utc()
    {
        // Sub-second precision would be the one field in a sidecar that could never be reproduced,
        // and it buys nothing: what the field answers is "which run produced this".
        OracleRecord.Timestamp(new DateTimeOffset(2026, 8, 29, 12, 34, 56, 789, TimeSpan.Zero))
            .ShouldBe("2026-08-29T12:34:56Z");

        OracleRecord.Timestamp(new DateTimeOffset(2026, 8, 29, 14, 34, 56, TimeSpan.FromHours(2)))
            .ShouldBe("2026-08-29T12:34:56Z", "an offset is normalised rather than recorded");
    }

    [Fact]
    public void The_file_names_are_the_corpus_id_plus_the_FS_suffixes()
    {
        OracleRecord record = Sample();

        record.FileName.ShouldBe("PUB-0113.oracle.json");
        record.PdfFileName.ShouldBe("PUB-0113.pdf");
        record.Baseline.Directory.ShouldBe("16.0.19029.20144-MEC");
    }

    [Fact]
    public void An_undeclared_key_is_a_rejection()
    {
        // The same closed-shape rule the meta.yaml reader applies. Every field here is cross-checked
        // against something, so a sidecar carrying `exportedAt` is a sidecar whose timestamp nothing
        // reads — and it would read as a valid baseline.
        string json = Sample().ToJson().Replace("\n}", ",\n  \"exportedAt\": \"2026-08-29\"\n}", StringComparison.Ordinal);

        OracleRecord.TryRead(json, out OracleRecord? record, out string? reason).ShouldBeFalse();
        record.ShouldBeNull();
        reason.ShouldNotBeNull();
        reason!.ShouldContain("exportedAt");
    }

    [Theory]
    [InlineData("corpusId")]
    [InlineData("sha256OfInput")]
    [InlineData("excelBuild")]
    [InlineData("channel")]
    [InlineData("exportedAtUtc")]
    [InlineData("machine")]
    [InlineData("sha256OfPdf")]
    [InlineData("fontListHash")]
    [InlineData("resolvedPaletteHash")]
    public void Every_field_is_required(string field)
    {
        using var document = JsonDocument.Parse(Sample().ToJson());
        var remaining = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (!string.Equals(property.Name, field, StringComparison.Ordinal))
            {
                remaining[property.Name] = property.Value.GetString()!;
            }
        }

        OracleRecord.TryRead(Json(remaining), out _, out string? reason).ShouldBeFalse(field);
        reason.ShouldNotBeNull();
        reason!.ShouldContain(field);
    }

    [Theory]
    [InlineData("corpusId", "PUB-113", "^(PUB|CNF)")]
    [InlineData("corpusId", "pub-0113", "^(PUB|CNF)")]
    [InlineData("sha256OfInput", "3F5A1E2B", "lower-case hex")]
    [InlineData("sha256OfPdf", "not-a-hash", "lower-case hex")]
    [InlineData("fontListHash", "", "lower-case hex")]
    [InlineData("resolvedPaletteHash", "3f5a1e2b4c6d8f0a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718", "lower-case hex")]
    [InlineData("excelBuild", "16", "build number")]
    [InlineData("excelBuild", "16.0.19029.20144-MEC", "build number")]
    [InlineData("channel", "M.E.C", "channel code")]
    [InlineData("exportedAtUtc", "2026-08-29 12:34:56", "yyyy-MM-ddTHH:mm:ssZ")]
    [InlineData("exportedAtUtc", "2026-08-29T12:34:56.789Z", "yyyy-MM-ddTHH:mm:ssZ")]
    [InlineData("machine", "   ", "registered rig")]
    public void A_field_of_the_wrong_shape_is_a_rejection_naming_it(
        string field,
        string value,
        string expected)
    {
        Dictionary<string, string> values = SampleValues();
        values[field] = value;

        OracleRecord.TryRead(Json(values), out OracleRecord? record, out string? reason).ShouldBeFalse();
        record.ShouldBeNull();
        reason.ShouldNotBeNull();
        reason!.ShouldContain(expected);
        reason.ShouldContain(field);
    }

    [Theory]
    [InlineData("", "is not JSON")]
    [InlineData("[]", "is not a JSON object")]
    [InlineData("\"a string\"", "is not a JSON object")]
    [InlineData("{ \"corpusId\": 3 }", "not a string")]
    public void Anything_that_is_not_a_sidecar_is_a_rejection_rather_than_an_exception(
        string json,
        string expected)
    {
        // A malformed sidecar is data under review, not a broken tool: it has to become a finding
        // that names the file, which an exception out of a scan over a whole tree would not.
        OracleRecord.TryRead(json, out OracleRecord? record, out string? reason).ShouldBeFalse();
        record.ShouldBeNull();
        reason.ShouldNotBeNull();
        reason!.ShouldContain(expected);
    }

    [Fact]
    public void Reading_a_null_text_throws_rather_than_reporting_a_bad_sidecar()
    {
        Should.Throw<ArgumentNullException>(() => OracleRecord.TryRead(null!, out _, out _));
    }

    [Fact]
    public void A_v2_record_round_trips_through_its_canonical_text()
    {
        // The v1 round trip above cannot see either new member: both are optional, so a writer that
        // stopped emitting them — or a reader that stopped looking — produces exactly the record
        // that row asserts, and the rig would export v1s forever with nothing red.
        OracleRecord written = Sample() with
        {
            SheetPages = SampleSheets(),
            Regional = SampleRegional,
        };

        OracleRecord.TryRead(written.ToJson(), out OracleRecord? read, out string? reason)
            .ShouldBeTrue(reason);
        read.ShouldNotBeNull();

        // Member-wise, and deliberately NOT `read.ShouldBe(written)`: a record's generated equality
        // compares `SheetPages` through EqualityComparer<IReadOnlyList<…>>.Default, which is
        // reference equality, so two structurally identical v2 records are never equal. Nothing in
        // the tool compares two sidecars, so that is a trap for a later reader rather than a defect
        // — but an assertion written the other way fails here and reads as a broken round trip.
        read!.SheetPages.ShouldBe(SampleSheets(), ignoreOrder: false);
        read.Regional.ShouldBe(SampleRegional);
        (read with { SheetPages = null, Regional = null }).ShouldBe(Sample());
    }

    [Fact]
    public void The_two_v2_members_are_written_after_the_nine_and_in_the_declared_order()
    {
        // §2.4 step 3 diffs two whole oracle trees against each other, so where a member lands in
        // the bytes is part of the file's contract and not a formatting preference.
        string json = (Sample() with { SheetPages = SampleSheets(), Regional = SampleRegional })
            .ToJson();

        int ninth = json.IndexOf('"' + OracleRecord.Fields[^1] + '"', StringComparison.Ordinal);
        int sheets = json.IndexOf('"' + OracleRecord.SheetPagesField + '"', StringComparison.Ordinal);
        int regional = json.IndexOf('"' + OracleRecord.RegionalField + '"', StringComparison.Ordinal);

        ninth.ShouldBeGreaterThan(-1);
        sheets.ShouldBeGreaterThan(ninth);
        regional.ShouldBeGreaterThan(sheets);

        int[] offsets =
        [
            .. OracleRegionalSettings.Fields.Select(field =>
                json.IndexOf('"' + field + '"', StringComparison.Ordinal)),
        ];

        offsets.ShouldAllBe(offset => offset >= 0);
        offsets.ShouldBe([.. offsets.Order()], ignoreOrder: false);
    }

    [Fact]
    public void An_empty_sheet_pages_array_is_a_v2_that_listed_no_worksheet()
    {
        // Null and empty are different claims and the reader has to keep them apart: null is a
        // sidecar that took no per-sheet reading at all, empty is a reading that found no
        // worksheet. Collapsed into one, `harness pagecount` would report a v1 as a file whose
        // sheets all agreed — which is the failure the verb's v1 arm exists to prevent.
        OracleRecord.TryRead(With("\"sheetPages\": []"), out OracleRecord? record, out string? reason)
            .ShouldBeTrue(reason);

        record.ShouldNotBeNull();
        record!.SheetPages.ShouldNotBeNull().ShouldBeEmpty();
        record.Regional.ShouldBeNull("this sidecar declares no regional block, which is legal");
    }

    [Theory]
    [InlineData("\"sheetPages\": 3", "is not an array")]
    [InlineData("\"sheetPages\": [\"Summary\"]", "entry that is not an object")]
    [InlineData(
        "\"sheetPages\": [{ \"name\": \"S\", \"visible\": true, \"pages\": 2, \"hidden\": false }]",
        "whose 'hidden' is")]
    [InlineData("\"sheetPages\": [{ \"name\": 1, \"visible\": true, \"pages\": 2 }]", "whose 'name' is")]
    [InlineData(
        "\"sheetPages\": [{ \"name\": \"S\", \"visible\": \"yes\", \"pages\": 2 }]",
        "whose 'visible' is")]
    [InlineData(
        "\"sheetPages\": [{ \"name\": \"S\", \"visible\": true, \"pages\": \"2\" }]",
        "whose 'pages' is")]
    [InlineData(
        "\"sheetPages\": [{ \"name\": \"S\", \"visible\": true, \"pages\": -1 }]",
        "whose 'pages' is")]
    [InlineData(
        "\"sheetPages\": [{ \"name\": \"S\", \"visible\": true, \"pages\": 1.5 }]",
        "whose 'pages' is")]
    [InlineData("\"sheetPages\": [{ \"name\": \"S\", \"visible\": true }]", "does not declare all of")]
    public void A_malformed_sheet_pages_member_is_a_rejection_naming_what_is_wrong(
        string member,
        string expected)
    {
        // FS-13 §2.2 rule 3's closed shape holds INSIDE the new member, and these are the branches
        // that enforce it. Nothing else in the tree reaches one: every sidecar any other suite reads
        // was written by ToJson, so a reader that accepted whatever it was handed would be green
        // everywhere — and the file it accepted would register as a baseline and be scored against.
        //
        // The expected fragment names the offending KEY rather than the list of legal ones, which
        // every rejection message repeats: a row asserting "pages" would pass on the message about
        // `name`.
        OracleRecord.TryRead(With(member), out OracleRecord? record, out string? reason)
            .ShouldBeFalse(member);

        record.ShouldBeNull();
        reason.ShouldNotBeNull();
        reason!.ShouldContain(expected);
    }

    [Theory]
    [MemberData(nameof(MalformedRegional))]
    public void A_malformed_regional_member_is_a_rejection_naming_what_is_wrong(
        string member,
        string expected)
    {
        // The same closed shape, one store over. A locale value may be the EMPTY STRING — a locale
        // whose sThousand is empty is a real locale — so "required" here means the key, never the
        // value, and no row below asserts otherwise.
        OracleRecord.TryRead(With(member), out OracleRecord? record, out string? reason)
            .ShouldBeFalse(member);

        record.ShouldBeNull();
        reason.ShouldNotBeNull();
        reason!.ShouldContain(expected);
    }

    /// <summary>Every shape of <c>regional</c> the reader refuses, with the clause it refuses in.</summary>
    /// <returns>The member's raw JSON and the fragment its rejection has to carry.</returns>
    public static TheoryData<string, string> MalformedRegional()
    {
        var data = new TheoryData<string, string>();

        data.Add("\"regional\": \"en-US\"", "is not an object");
        data.Add("\"regional\": {}", "declares no 'regional.shortDate'");
        data.Add(RegionalMember(key: "lcid"), "declares no 'regional.lcid'");
        data.Add(RegionalMember(key: "groupSeparator"), "declares no 'regional.groupSeparator'");
        data.Add(RegionalMember("shortDate", "3"), "'regional.shortDate' that is not a string");
        data.Add(RegionalMember("lcid", "1033"), "'regional.lcid' that is not a string");
        data.Add(
            RegionalMember().Replace(" }", ", \"lang\": \"en-GB\" }", StringComparison.Ordinal),
            "'regional.lang', which is not one of");

        return data;
    }

    [Fact]
    public void The_committed_v2_fixture_sidecar_is_one_this_reader_accepts()
    {
        // spec/fixtures/HARNESS/harness-sheet-pagecount/oracle.json is the tree's only v2 sidecar,
        // and the suite that drives it reads `sheetPages` with a hand-rolled JsonDocument traversal
        // — so nothing held the committed BYTES against the code that will parse them on the rig.
        // A fixture the production reader rejects proves nothing about the rule it is committed for.
        OracleRecord.TryRead(File.ReadAllText(SheetPageCountFixture), out OracleRecord? record, out string? reason)
            .ShouldBeTrue(reason);

        record.ShouldNotBeNull();
        record!.SheetPages.ShouldNotBeNull()
            .Select(sheet => sheet.Name)
            .ShouldBe(["Summary", "Detail", "Scratch"], ignoreOrder: false);
        record.SheetPages!.Single(sheet => !sheet.Visible).Name.ShouldBe("Scratch");

        // And the regional block survives the read whole: the ten keys are what docs/ops/oracle-rig
        // §1 is filled from, and a reader that dropped one would make that cross-check compare nine.
        record.Regional.ShouldNotBeNull().Values.Count.ShouldBe(OracleRegionalSettings.Fields.Length);
        record.Regional!.ShortDate.ShouldBe("M-d-yy");
        record.Regional.Lcid.ShouldBe("00000409");
    }

    /// <summary>The committed v2 sidecar of FS-13 §Fixtures' <c>harness-sheet-pagecount</c> row.</summary>
    private static string SheetPageCountFixture { get; } = Path.Combine(
        TestCorpus.RepoRoot,
        "spec",
        "fixtures",
        "HARNESS",
        "harness-sheet-pagecount",
        "oracle.json");

    /// <summary>The nine-field sidecar with one raw member appended — a v2's text, well formed or not.</summary>
    /// <param name="rawMember">The member, as it is written inside the object.</param>
    /// <returns>The whole document.</returns>
    private static string With(string rawMember) =>
        Sample().ToJson().Replace("\n}", ",\n  " + rawMember + "\n}", StringComparison.Ordinal);

    /// <summary>
    /// The ten-key <c>regional</c> member, with one key dropped or given a raw JSON value.
    /// </summary>
    /// <param name="key">The key to drop or override, or null for the well-formed member.</param>
    /// <param name="rawValue">The raw JSON to give <paramref name="key"/>, or null to drop it.</param>
    /// <returns>The member, as it is written inside the object.</returns>
    /// <remarks>
    /// Built from <see cref="OracleRegionalSettings.Fields"/> rather than from a literal, so a
    /// field added to the block arrives in every row here without an edit — and a row asserting
    /// "declares no 'regional.x'" keeps meaning what it says.
    /// </remarks>
    private static string RegionalMember(string? key = null, string? rawValue = null)
    {
        IEnumerable<string> members = OracleRegionalSettings.Fields
            .Where(field => rawValue is not null || !string.Equals(field, key, StringComparison.Ordinal))
            .Select(field => "\"" + field + "\": "
                + (rawValue is not null && string.Equals(field, key, StringComparison.Ordinal)
                    ? rawValue
                    : "\"x\""));

        return "\"" + OracleRecord.RegionalField + "\": { " + string.Join(", ", members) + " }";
    }

    /// <summary>A rig's per-sheet reading: one visible sheet and one hidden one.</summary>
    /// <returns>The rows, in <c>Worksheets</c> order.</returns>
    private static IReadOnlyList<OracleSheetPages> SampleSheets() =>
    [
        new OracleSheetPages("Summary", Visible: true, Pages: 2),
        new OracleSheetPages("Scratch", Visible: false, Pages: 9),
    ];

    /// <summary>A registered rig's user locale, in the shape a v2 sidecar carries it.</summary>
    private static OracleRegionalSettings SampleRegional { get; } = new(
        "M-d-yy",
        "dddd, MMMM d, yyyy",
        "h:mm tt",
        "-",
        ":",
        ",",
        "$",
        ".",
        ",",
        "00000409");

    private static OracleRecord Sample() => new(
        "PUB-0113",
        Hash1,
        "16.0.19029.20144",
        "MEC",
        new DateTimeOffset(2026, 8, 29, 12, 34, 56, TimeSpan.Zero),
        "RIG-01",
        Hash2,
        FontHash,
        PaletteHash);

    private static Dictionary<string, string> SampleValues() => new(StringComparer.Ordinal)
    {
        ["corpusId"] = "PUB-0113",
        ["sha256OfInput"] = Hash1,
        ["excelBuild"] = "16.0.19029.20144",
        ["channel"] = "MEC",
        ["exportedAtUtc"] = "2026-08-29T12:34:56Z",
        ["machine"] = "RIG-01",
        ["sha256OfPdf"] = Hash2,
        ["fontListHash"] = FontHash,
        ["resolvedPaletteHash"] = PaletteHash,
    };

    private static string Json(Dictionary<string, string> values) =>
        "{"
            + string.Join(
                ",",
                values.Select(pair => "\"" + pair.Key + "\":" + JsonSerializer.Serialize(pair.Value)))
            + "}";
}
