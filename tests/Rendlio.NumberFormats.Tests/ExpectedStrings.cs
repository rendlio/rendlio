using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// <c>expected-strings.json</c> v1 — the assertion format for the whole <c>NUM</c> fixture area.
/// </summary>
/// <remarks>
/// <para>Every <c>spec/fixtures/NUM/&lt;id&gt;/</c> carries <c>input.xlsx</c>, <c>README.md</c> and
/// an <c>expected-strings.json</c> in this shape; <see cref="ExpectedStringsFixtureTests"/> is the
/// one driver that runs them all, so a later child of the FS-02 front adds a fixture directory and
/// its JSON and nothing else. The top-level <c>engineCulture</c>, <c>date1904</c> and
/// <c>palette</c> are defaults a case may override.</para>
/// <para><b>Two tiers, told apart by one field.</b> A case with an <c>expect.segments</c> array is
/// asserted end to end: the driver compiles, formats, and compares the segments, the value class,
/// the colour override and the hash eligibility. A case without one is <em>compile tier</em> — it
/// asserts the warnings the code produces and nothing about rendering, which is what lets a
/// grammar fixture land before the section kind it falls back from is implemented. The later child
/// that implements the rendering extends the same case with its <c>segments</c>; the format does not
/// change.</para>
/// <para><b><c>warnings</c> is the exact multiset</b> of W21xx codes the case must produce, across
/// <see cref="CompiledFormat.Diagnostics"/> and <see cref="FormatResult.Diagnostics"/> together. An
/// empty array means the case must be silent. The JSON shape is deliberately independent of how the
/// diagnostics travel: FS-02 §1 has them returned in the result, and had it instead handed the
/// module a report accumulator, only the driver's collection step would differ.</para>
/// </remarks>
internal sealed record ExpectedStringsFile
{
    /// <summary>The engine culture every case uses unless it names its own.</summary>
    [JsonPropertyName("engineCulture")]
    public string EngineCulture { get; init; } = CultureSpec.EnUs.Bcp47;

    /// <summary>The workbook date system every case uses unless it names its own.</summary>
    [JsonPropertyName("date1904")]
    public bool Date1904 { get; init; }

    /// <summary>
    /// The 56-entry legacy palette as <c>#RRGGBBAA</c> strings, or null for FS-01 §6.7.1's defaults.
    /// </summary>
    [JsonPropertyName("palette")]
    public string[]? Palette { get; init; }

    /// <summary>The cases.</summary>
    [JsonPropertyName("cases")]
    public ExpectedStringsCase[] Cases { get; init; } = [];
}

/// <summary>One case of an <c>expected-strings.json</c>.</summary>
internal sealed record ExpectedStringsCase
{
    /// <summary>The FS-02 §18 row this case reproduces, or null when it is not one of them.</summary>
    [JsonPropertyName("row")]
    public int? Row { get; init; }

    /// <summary>
    /// The cell of <c>input.xlsx</c> this case is bound to, as <c>Sheet1!A1</c>, or null. The
    /// binding exists for the later end-to-end tier that reads the code out of the workbook; adding
    /// that tier must not change this format.
    /// </summary>
    [JsonPropertyName("cell")]
    public string? Cell { get; init; }

    /// <summary>The cell value.</summary>
    [JsonPropertyName("value")]
    public ExpectedStringsValue Value { get; init; } = new();

    /// <summary>The format code, exactly as a workbook would carry it.</summary>
    [JsonPropertyName("formatCode")]
    public string FormatCode { get; init; } = string.Empty;

    /// <summary>The engine culture for this case, or null for the file's default.</summary>
    [JsonPropertyName("culture")]
    public string? Culture { get; init; }

    /// <summary>The date system for this case, or null for the file's default.</summary>
    [JsonPropertyName("date1904")]
    public bool? Date1904 { get; init; }

    /// <summary>What the case must produce.</summary>
    [JsonPropertyName("expect")]
    public ExpectedStringsExpectation Expect { get; init; } = new();
}

/// <summary>A case's cell value.</summary>
internal sealed record ExpectedStringsValue
{
    /// <summary><c>number</c>, <c>text</c>, <c>boolean</c>, <c>error</c> or <c>blank</c>.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "blank";

    /// <summary>The numeric value, for <c>number</c>.</summary>
    [JsonPropertyName("number")]
    public double? Number { get; init; }

    /// <summary>
    /// The text, for <c>text</c> — and for an <c>error</c> of kind <c>Unknown</c>, whose source
    /// literal FS-02 §13 renders.
    /// </summary>
    [JsonPropertyName("text")]
    public string? Text { get; init; }

    /// <summary>The boolean, for <c>boolean</c>.</summary>
    [JsonPropertyName("value")]
    public bool? Value { get; init; }

    /// <summary>The <see cref="ExcelError"/> name, for <c>error</c>.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; init; }
}

/// <summary>What a case must produce.</summary>
internal sealed record ExpectedStringsExpectation
{
    /// <summary>
    /// The display segments in canonical form, or null for a compile-tier case. Each entry names
    /// exactly one of <c>text</c>, <c>fill</c> or <c>skip</c>.
    /// </summary>
    [JsonPropertyName("segments")]
    public ExpectedStringsSegment[]? Segments { get; init; }

    /// <summary>The <see cref="ValueClass"/> name, or null to leave it unasserted.</summary>
    [JsonPropertyName("class")]
    public string? Class { get; init; }

    /// <summary>
    /// The colour override as <c>#RRGGBBAA</c>. Absent leaves it unasserted; JSON <c>null</c>
    /// asserts that there is none.
    /// </summary>
    [JsonPropertyName("colorOverride")]
    public string? ColorOverride { get; init; }

    /// <summary>Whether §17's too-narrow rule may hash the cell, or null to leave it unasserted.</summary>
    [JsonPropertyName("numericHashEligible")]
    public bool? NumericHashEligible { get; init; }

    /// <summary>The exact multiset of W21xx codes the case must produce. Empty means silent.</summary>
    [JsonPropertyName("warnings")]
    public string[] Warnings { get; init; } = [];

    /// <summary>
    /// The exact feature entries the case's diagnostics must produce once FS-02 §1's reporting seam
    /// has mapped them (<see cref="Fs02ReportAdapter"/>), ordered as FS-09 §6 orders them — by id,
    /// then status. Absent means <b>none</b>: a case that states nothing here must record no feature
    /// occurrence at all.
    /// </summary>
    /// <remarks>
    /// Exhaustive rather than opt-in, deliberately. Most W21xx paths carry
    /// <see cref="FormatDiagnostic.Status"/> <see langword="null"/> and grade no feature, so for
    /// almost every case the right answer is "absent" — and stating it by omission is what makes a
    /// case that silently <em>gained</em> an <c>unsupported</c> occurrence fail. That miss is exactly
    /// what a corpus gate scoring "every file carrying unsupported content reports it" cannot afford
    /// to have modelled as unasserted.
    /// </remarks>
    [JsonPropertyName("features")]
    public ExpectedStringsFeature[]? Features { get; init; }

    /// <summary>Whether the JSON stated a <c>colorOverride</c> key at all.</summary>
    /// <remarks>
    /// <see cref="ColorOverride"/> cannot tell "absent" from "null" on its own, and the difference
    /// matters: absent leaves the colour unasserted, <c>null</c> asserts there is none. The raw
    /// document is consulted for the key's presence, which is why the driver keeps this flag rather
    /// than a nullable-of-nullable.
    /// </remarks>
    public bool ColorOverrideStated { get; init; }
}

/// <summary>One expected display segment.</summary>
internal sealed record ExpectedStringsSegment
{
    /// <summary>An <see cref="OutText"/>'s characters.</summary>
    [JsonPropertyName("text")]
    public string? Text { get; init; }

    /// <summary>An <see cref="OutFill"/>'s character.</summary>
    [JsonPropertyName("fill")]
    public string? Fill { get; init; }

    /// <summary>An <see cref="OutSkip"/>'s character.</summary>
    [JsonPropertyName("skip")]
    public string? Skip { get; init; }
}

/// <summary>
/// One expected feature entry of a case's report — FS-09 §2's <c>(id, status, count)</c> aggregate,
/// reached through FS-02 §1's reporting seam.
/// </summary>
internal sealed record ExpectedStringsFeature
{
    /// <summary>The registered feature id, e.g. <c>F-NUM-cjk-era</c>.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>The <c>FeatureStatus</c> name, e.g. <c>Unsupported</c>.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>How many occurrences the case records under that (id, status).</summary>
    [JsonPropertyName("count")]
    public int Count { get; init; }
}

/// <summary>Reads and interprets an <c>expected-strings.json</c>.</summary>
internal static class ExpectedStrings
{
    /// <summary>The file every <c>NUM</c> fixture directory carries.</summary>
    internal const string FileName = "expected-strings.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        // A key this format does not define is a typo, and a typo that reads as an absent field is
        // an assertion silently not made — the one failure mode a fixture format cannot afford.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
    };

    /// <summary>Loads a fixture's cases.</summary>
    /// <param name="fixture">The fixture id, e.g. <c>NUM/invalid-formats</c>.</param>
    /// <returns>The parsed file.</returns>
    internal static ExpectedStringsFile Load(string fixture)
    {
        string path = Path.Combine(RepoPaths.Fixture(fixture), FileName);
        string text = File.ReadAllText(path);
        ExpectedStringsFile file = JsonSerializer.Deserialize<ExpectedStringsFile>(text, Options)
            ?? throw new InvalidOperationException($"'{path}' deserialised to null.");

        // System.Text.Json cannot report which keys a case stated, and the colorOverride key's
        // presence is part of the format's meaning, so the document is walked once for that.
        using var document = JsonDocument.Parse(text);
        JsonElement[] cases = [.. document.RootElement.GetProperty("cases").EnumerateArray()];
        cases.Length.ShouldBe(file.Cases.Length);
        for (int index = 0; index < cases.Length; index++)
        {
            bool stated = cases[index].TryGetProperty("expect", out JsonElement expect)
                && expect.TryGetProperty("colorOverride", out _);
            file.Cases[index] = file.Cases[index] with
            {
                Expect = file.Cases[index].Expect with { ColorOverrideStated = stated },
            };
        }

        return file;
    }

    /// <summary>
    /// Resolves a BCP-47 tag to a <see cref="CultureSpec"/>. Only the tags the module's snapshot
    /// carries can be resolved; a fixture naming another one fails with the reason rather than
    /// silently rendering in en-US.
    /// </summary>
    /// <param name="tag">The BCP-47 tag.</param>
    /// <returns>The culture.</returns>
    internal static CultureSpec Culture(string tag) =>
        CultureData.TryGet(tag, out CultureSpec culture)
            ? culture
            : throw new InvalidOperationException(
                $"Culture '{tag}' is not in FS-02 §15 rule 4's 27-culture snapshot. A fixture may "
                + "only name a culture the engine itself can resolve; another is an FS-02 §15.4 edit "
                + "and a regeneration of src/Rendlio.NumberFormats/CultureData.g.cs, never a change "
                + "to this resolver.");

    /// <summary>Builds the case's cell value.</summary>
    /// <param name="value">The JSON value.</param>
    /// <returns>The cell value.</returns>
    internal static CellValue Cell(ExpectedStringsValue value) => value.Kind switch
    {
        "number" => CellValue.ForNumber(
            value.Number ?? throw Missing(value.Kind, "number")),
        "text" => CellValue.ForText(value.Text ?? throw Missing(value.Kind, "text")),
        "boolean" => CellValue.ForBoolean(value.Value ?? throw Missing(value.Kind, "value")),
        "error" => CellValue.ForError(
            Enum.Parse<ExcelError>(value.Error ?? throw Missing(value.Kind, "error"), ignoreCase: false),
            value.Text),
        "blank" => CellValue.Blank,
        _ => throw new InvalidOperationException(
            $"'{value.Kind}' is not one of number, text, boolean, error, blank."),
    };

    /// <summary>Renders a segment list the way the JSON spells it, for a readable failure.</summary>
    /// <param name="segments">The segments.</param>
    /// <returns>The rendering.</returns>
    internal static string Describe(IEnumerable<OutSegment> segments) =>
        string.Join(
            " ",
            segments.Select(static segment => segment switch
            {
                OutText text => "text(" + text.Text + ")",
                OutFill fill => "fill(" + fill.Ch + ")",
                OutSkip skip => "skip(" + skip.Ch + ")",
                _ => segment.ToString() ?? "?",
            }));

    /// <summary>Renders the expected segment list the same way.</summary>
    /// <param name="segments">The JSON segments.</param>
    /// <returns>The rendering.</returns>
    internal static string Describe(IEnumerable<ExpectedStringsSegment> segments) =>
        string.Join(" ", segments.Select(static segment => segment switch
        {
            { Text: not null } => "text(" + segment.Text + ")",
            { Fill: not null } => "fill(" + segment.Fill + ")",
            { Skip: not null } => "skip(" + segment.Skip + ")",
            _ => "?",
        }));

    /// <summary>Parses a <c>#RRGGBBAA</c> colour.</summary>
    /// <param name="text">The colour.</param>
    /// <returns>The value.</returns>
    internal static uint Color(string text)
    {
        text.Length.ShouldBe(9, text);
        text[0].ShouldBe('#', text);
        return uint.Parse(text[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    private static InvalidOperationException Missing(string kind, string field) =>
        new($"A '{kind}' value needs a '{field}' field.");
}
