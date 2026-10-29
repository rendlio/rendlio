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
