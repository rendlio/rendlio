using System.Globalization;
using System.Text;
using System.Text.Json;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The rig machine's user locale, as FS-13 §2.1 registers it and every v2 sidecar carries it.
/// </summary>
/// <param name="ShortDate">The short-date pattern (<c>sShortDate</c>).</param>
/// <param name="LongDate">The long-date pattern (<c>sLongDate</c>).</param>
/// <param name="ShortTime">The short-time pattern (<c>sShortTime</c>).</param>
/// <param name="DateSeparator">The date separator (<c>sDate</c>).</param>
/// <param name="TimeSeparator">The time separator (<c>sTime</c>).</param>
/// <param name="ListSeparator">The list separator (<c>sList</c>).</param>
/// <param name="CurrencySymbol">The currency symbol (<c>sCurrency</c>).</param>
/// <param name="DecimalSeparator">The decimal separator (<c>sDecimal</c>).</param>
/// <param name="GroupSeparator">The digit-group separator (<c>sThousand</c>).</param>
/// <param name="Lcid">The locale id (<c>Locale</c>), eight hex digits as the registry writes it.</param>
/// <remarks>
/// <para><strong>Why a baseline carries it at all.</strong> FS-02 §16.3 composes built-in number
/// format ids 14–17 and 20–22 out of the machine's short-date and short-time patterns, and 5–8, 42
/// and 44 out of its currency — so two machines with the same Excel build, the same fonts and the
/// same theme still export different digits for the same cell. That is the same class of
/// machine-dependence §2.1 already registers fonts and the resolved palette for, and it had no row.
/// A score that compared a <c>9-11-26</c> oracle against a <c>9/11/26</c> candidate would report a
/// numeric-token CRITICAL about the rig's Control Panel.</para>
/// <para><strong>Recorded, not resolved.</strong> Nothing here decides what the candidate should do
/// with the values; the sidecar's job is that the reading exists and is attributable. A rule that
/// consumed them would belong to FS-02, whose §16.3 owns the composition.</para>
/// </remarks>
internal sealed record OracleRegionalSettings(
    string ShortDate,
    string LongDate,
    string ShortTime,
    string DateSeparator,
    string TimeSeparator,
    string ListSeparator,
    string CurrencySymbol,
    string DecimalSeparator,
    string GroupSeparator,
    string Lcid)
{
    /// <summary>The keys the <c>regional</c> object declares, in the order they are written.</summary>
    internal static readonly string[] Fields =
    [
        "shortDate",
        "longDate",
        "shortTime",
        "dateSeparator",
        "timeSeparator",
        "listSeparator",
        "currencySymbol",
        "decimalSeparator",
        "groupSeparator",
        "lcid",
    ];

    /// <summary>This record's values, in <see cref="Fields"/> order.</summary>
    internal IReadOnlyList<string> Values =>
    [
        ShortDate,
        LongDate,
        ShortTime,
        DateSeparator,
        TimeSeparator,
        ListSeparator,
        CurrencySymbol,
        DecimalSeparator,
        GroupSeparator,
        Lcid,
    ];

    /// <summary>Builds one from a field-keyed map.</summary>
    /// <param name="values">Every member of <see cref="Fields"/>, mapped to its value.</param>
    /// <returns>The record.</returns>
    internal static OracleRegionalSettings From(IReadOnlyDictionary<string, string> values) =>
        new(
            values[Fields[0]],
            values[Fields[1]],
            values[Fields[2]],
            values[Fields[3]],
            values[Fields[4]],
            values[Fields[5]],
            values[Fields[6]],
            values[Fields[7]],
            values[Fields[8]],
            values[Fields[9]]);
}

/// <summary>
/// Which strings may stand in a sidecar's <c>corpusId</c>, and how to say so when one may not.
/// </summary>
/// <param name="Admits">Whether a candidate is a well-formed id under this grammar.</param>
/// <param name="Description">The grammar as a refusal names it, e.g. <c>^(PUB|CNF)-\d{4}$</c>.</param>
/// <remarks>
/// <para><strong>A parameter and not a widened id grammar.</strong> FS-13 §1.8 mints
/// <c>BAT-nnnn</c> handles for its own oracle exports, and the sidecar the runner writes beside one
/// carries the handle in <c>corpusId</c> — there is no other field for it, and §2.2 rule 3's shape is
/// closed. Teaching <see cref="CorpusValidator.IsWellFormedId"/> about <c>BAT-</c> instead would make
/// a handle an id everywhere: <c>validate</c> would accept a corpus entry called <c>BAT-0001</c>, the
/// confidential guard's id scan would change shape, and a battery handle could be written into
/// <c>spec/corpus-baseline.json</c>. §1.8 says a handle is a position and not an id, and one reader
/// taking the grammar as an argument is how that survives contact with a shared sidecar format.</para>
/// <para>The description travels with the predicate so a refusal names the grammar it was held to.
/// A reader told only "not admitted" sends whoever reads the diagnostic looking for a rule.</para>
/// </remarks>
internal sealed record OracleIdGrammar(Func<string, bool> Admits, string Description)
{
    /// <summary>FS-13 §1.3 rule 1's grammar — every corpus sidecar in both tiers.</summary>
    internal static OracleIdGrammar Corpus { get; } =
        new(CorpusValidator.IsWellFormedId, @"^(PUB|CNF)-\d{4}$");

    /// <summary>FS-13 §1.8's handle grammar — battery exports, and nothing else in the tree.</summary>
    internal static OracleIdGrammar BatteryHandle { get; } =
        new(BatteryPopulation.IsHandle, @"^BAT-\d{4}$");
}

/// <summary>
/// One <c>&lt;id&gt;.oracle.json</c> sidecar — FS-13 §2.2 rule 3, plus the two hash fields §2.5 and
/// §2.1 require of the runner and the §2.2 sketch predates.
/// </summary>
/// <param name="CorpusId">The corpus id the export was produced from.</param>
/// <param name="Sha256OfInput">SHA-256 of the <c>workbook.xlsx</c> bytes, as <c>meta.yaml</c> records it.</param>
/// <param name="ExcelBuild">
/// <c>Application.Build</c>, cross-checked against registry <c>ProductReleaseIds</c> /
/// <c>VersionToReport</c> before the export ran (§2.2 rule 3).
/// </param>
/// <param name="Channel">The update channel code (§2.3).</param>
/// <param name="ExportedAtUtc">When the export finished, UTC, to the second.</param>
/// <param name="Machine">The rig, as <c>docs/ops/oracle-rig.md</c> §1 registers it.</param>
/// <param name="Sha256OfPdf">SHA-256 of the exported PDF bytes.</param>
/// <param name="FontListHash">
/// <see cref="OracleHashes.FontList"/> over the rig's installed families (§2.5). The oracle is always
/// desktop Excel with the stock Microsoft font set, so a font install is a re-baseline event — and
/// this is what makes it a detectable one.
/// </param>
/// <param name="ResolvedPaletteHash">
/// <see cref="OracleHashes.ResolvedPalette"/> over the live system colours (§2.1). Cross-checkable
/// against FS-01 §6.7.2's 14 pinned <c>sysClr</c> constants, which is how a desktop-theme drift
/// becomes a cross-check failure rather than a silent re-baseline.
/// </param>
/// <param name="SheetPages">
/// Per-sheet page counts read over COM at export, or <see langword="null"/> for a v1 sidecar
/// (FS-13 §2.2 rule 3, amended 2026-11-27). Null and empty are different claims: null is a sidecar
/// that carries no per-sheet reading, and an empty list is a workbook Excel reported no worksheet
/// for.
/// </param>
/// <param name="Regional">
/// The rig machine's user locale at export, or <see langword="null"/> for a v1 sidecar (FS-13 §2.1).
/// </param>
/// <param name="Day">
/// The rig's local calendar day at export, or <see langword="null"/> for a sidecar written before the
/// member existed. The candidate is rendered with this day as its <c>--reference-date</c>, so a
/// header's date field and a rule about "today" are asked about one day on both sides.
/// </param>
/// <param name="StoredValues">
/// Whether Excel was held to the values stored in the workbook instead of recalculating it, which is
/// what a workbook whose cells read the clock or draw random numbers gets (<c>ClockFormulas</c>).
/// </param>
/// <remarks>
/// <para><strong>Nine fields, and the last two are additions.</strong> §2.2's sketch lists seven. The
/// other two are required elsewhere in the same section chain — §2.5 hashes the font list "into each
/// <c>oracle.json</c>", §2.1 records "a hash of the resolved palette in each <c>oracle.json</c>
/// sidecar" — and were simply never folded into the sketch. They are folded in now, in the FS, in the
/// change that first writes one.</para>
/// <para><strong>Eleven since the v2 amendment, and the two new ones are optional.</strong> §2.2
/// rule 3's amendment of 2026-11-27 adds <c>sheetPages</c> and <c>regional</c>; a sidecar carrying
/// neither is a v1 and is still read, because the rig has exported nothing yet and a reader that
/// refused a v1 would be refusing a file that cannot exist. What a v1 costs is stated where it is
/// paid: FS-13 §3 step 3 makes no per-sheet comparison for one, rather than a comparison against
/// nothing.</para>
/// <para><strong>The shape is closed.</strong> An undeclared key is a rejection, the same rule the
/// <c>meta.yaml</c> reader applies: every field here is cross-checked against something (the sidecar's
/// hash, the config's pin, the registration record), so a sidecar carrying <c>exportedAt</c> is a
/// sidecar whose timestamp nothing reads. That holds inside the two new members too — an
/// undeclared key of <c>regional</c>, or of a <c>sheetPages</c> row, is the same rejection.</para>
/// </remarks>
internal sealed record OracleRecord(
    string CorpusId,
    string Sha256OfInput,
    string ExcelBuild,
    string Channel,
    DateTimeOffset ExportedAtUtc,
    string Machine,
    string Sha256OfPdf,
    string FontListHash,
    string ResolvedPaletteHash,
    IReadOnlyList<OracleSheetPages>? SheetPages = null,
    OracleRegionalSettings? Regional = null,
    DateOnly? Day = null,
    bool StoredValues = false)
{
    /// <summary>The member naming the calendar day Excel's own clock showed (§2.2 rule 4).</summary>
    internal const string DayField = "day";

    /// <summary>The member saying Excel printed stored values and recalculated nothing (§2.2 rule 4).</summary>
    internal const string StoredValuesField = "storedValues";

    /// <summary>The <c>day</c> format, ISO 8601.</summary>
    internal const string DayFormat = "yyyy-MM-dd";

    /// <summary>The <c>sheetPages</c> member of a v2 sidecar (§2.2 rule 3).</summary>
    internal const string SheetPagesField = "sheetPages";

    /// <summary>The <c>regional</c> member of a v2 sidecar (§2.1).</summary>
    internal const string RegionalField = "regional";

    /// <summary>The keys one <c>sheetPages</c> row declares, in the order they are written.</summary>
    internal static readonly string[] SheetFields = ["name", "visible", "pages"];

    /// <summary>The suffix a sidecar's file name carries, after the corpus id (§2.2 rule 3).</summary>
    internal const string FileSuffix = ".oracle.json";

    /// <summary>
    /// The suffix of the one-line note the runner leaves for a workbook Excel would not export: the
    /// reason Excel gave. It stands where the pair would have stood, so the file is not asked for again
    /// under this build and a table can say why it has no number. Delete it to ask again.
    /// </summary>
    internal const string RefusedSuffix = ".refused.txt";

    /// <summary>
    /// What the note says when Excel opened the workbook and printed nothing. That is an answer about
    /// the workbook and not a failure, so a run compares it like any other.
    /// </summary>
    internal const string PrintsNothing = "Excel finds nothing to print in this workbook.";

    /// <summary>The suffix the exported PDF carries, after the corpus id (§1.2).</summary>
    internal const string PdfSuffix = ".pdf";

    /// <summary>
    /// The timestamp format. Seconds, <c>Z</c>, no fractional part: a sidecar is a record of which
    /// build produced which bytes, and sub-second precision would be the one field in it that could
    /// never be reproduced.
    /// </summary>
    internal const string TimestampFormat = "yyyy-MM-ddTHH:mm:ssZ";

    /// <summary>The keys the file declares, in the order they are written.</summary>
    internal static readonly string[] Fields =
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
    ];

    /// <summary>The §2.3 baseline this export belongs to.</summary>
    internal OracleBaseline Baseline => new(ExcelBuild, Channel);

    /// <summary>The sidecar's file name, <c>&lt;id&gt;.oracle.json</c>.</summary>
    internal string FileName => CorpusId + FileSuffix;

    /// <summary>The exported PDF's file name, <c>&lt;id&gt;.pdf</c>.</summary>
    internal string PdfFileName => CorpusId + PdfSuffix;

    /// <summary>
    /// Reads a sidecar, rejecting anything that is not the nine declared string fields — plus, for a
    /// v2, the two declared structured ones — with values of the documented shapes.
    /// </summary>
    /// <param name="json">The file's text.</param>
    /// <param name="record">The parsed sidecar, or null.</param>
    /// <param name="reason">Why it was rejected, in one clause, or null.</param>
    /// <returns><see langword="true"/> when the text is a sidecar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    internal static bool TryRead(string json, out OracleRecord? record, out string? reason) =>
        TryRead(json, OracleIdGrammar.Corpus, out record, out reason);

    /// <summary>
    /// Reads a sidecar whose <c>corpusId</c> is held to a stated grammar.
    /// </summary>
    /// <param name="json">The file's text.</param>
    /// <param name="grammar">
    /// What counts as an id here. The default overload passes <see cref="OracleIdGrammar.Corpus"/>;
    /// FS-13 §1.8's battery reader passes <see cref="OracleIdGrammar.BatteryHandle"/>, and nothing
    /// else in the tree passes anything.
    /// </param>
    /// <param name="record">The parsed sidecar, or null.</param>
    /// <param name="reason">Why it was rejected, in one clause, or null.</param>
    /// <returns><see langword="true"/> when the text is a sidecar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> or the grammar is null.</exception>
    /// <remarks>
    /// Everything but the one field is unchanged: the same closed key set, the same hash, build,
    /// channel, timestamp and machine rules, and the same two optional v2 members.
    /// </remarks>
    internal static bool TryRead(
        string json,
        OracleIdGrammar grammar,
        out OracleRecord? record,
        out string? reason)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(grammar);

        record = null;
        reason = null;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            reason = "is not JSON — " + ex.Message;
            return false;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                reason = "is not a JSON object";
                return false;
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            List<OracleSheetPages>? sheets = null;
            OracleRegionalSettings? regional = null;
            DateOnly? day = null;
            bool storedValues = false;

            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, DayField, StringComparison.Ordinal))
                {
                    if (property.Value.ValueKind != JsonValueKind.String
                        || !DateOnly.TryParseExact(
                            property.Value.GetString(),
                            DayFormat,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out DateOnly parsed))
                    {
                        reason = "has a '" + DayField + "' that is not a " + DayFormat + " date";
                        return false;
                    }

                    day = parsed;
                    continue;
                }

                if (string.Equals(property.Name, StoredValuesField, StringComparison.Ordinal))
                {
                    if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        reason = "has a '" + StoredValuesField + "' that is not true or false";
                        return false;
                    }

                    storedValues = property.Value.GetBoolean();
                    continue;
                }

                if (string.Equals(property.Name, SheetPagesField, StringComparison.Ordinal))
                {
                    if (!TryReadSheetPages(property.Value, out sheets, out reason))
                    {
                        return false;
                    }

                    continue;
                }

                if (string.Equals(property.Name, RegionalField, StringComparison.Ordinal))
                {
                    if (!TryReadRegional(property.Value, out regional, out reason))
                    {
                        return false;
                    }

                    continue;
                }

                if (!Fields.Contains(property.Name, StringComparer.Ordinal))
                {
                    reason = "declares '" + property.Name + "', which is not one of "
                        + string.Join(", ", Fields) + ", " + SheetPagesField + ", " + RegionalField
                        + ", " + DayField + ", " + StoredValuesField;
                    return false;
                }

                if (property.Value.ValueKind != JsonValueKind.String)
                {
                    reason = "has a '" + property.Name + "' that is not a string";
                    return false;
                }

                values[property.Name] = property.Value.GetString() ?? string.Empty;
            }

            foreach (string field in Fields)
            {
                if (!values.ContainsKey(field))
                {
                    reason = "declares no '" + field + "'";
                    return false;
                }
            }

            if (!Build(values, sheets, regional, grammar, out record, out reason))
            {
                return false;
            }

            record = record! with { Day = day, StoredValues = storedValues };
            return true;
        }
    }

    /// <summary>
    /// The sidecar's canonical bytes: the nine fields in the declared order, then whichever of the
    /// two v2 members this record carries, two-space indent, LF, no BOM, one trailing newline.
    /// </summary>
    /// <returns>The text to write.</returns>
    /// <remarks>
    /// Canonical because a sidecar is committed to nothing and compared to everything: a re-baseline
    /// diff (§2.4 step 3) reads two trees, and a run whose whitespace depended on the host would
    /// report every file as changed. Written through <see cref="Utf8JsonWriter"/> for the escaping and
    /// then line-normalised, rather than through the writer's own newline option, so the result does
    /// not depend on which framework version wrote it — a raw CR or LF cannot survive inside a JSON
    /// string value, so normalising the whole document only touches the separators.
    /// </remarks>
    internal string ToJson()
    {
        var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString(Fields[0], CorpusId);
            writer.WriteString(Fields[1], Sha256OfInput);
            writer.WriteString(Fields[2], ExcelBuild);
            writer.WriteString(Fields[3], Channel);
            writer.WriteString(Fields[4], Timestamp(ExportedAtUtc));
            writer.WriteString(Fields[5], Machine);
            writer.WriteString(Fields[6], Sha256OfPdf);
            writer.WriteString(Fields[7], FontListHash);
            writer.WriteString(Fields[8], ResolvedPaletteHash);

            // Omitted rather than written null for a v1: the reader tells the two versions apart by
            // the member being there, and `"sheetPages": null` is a v2 sidecar that lost its
            // reading rather than a v1 that never took one.
            if (SheetPages is { } sheetPages)
            {
                writer.WriteStartArray(SheetPagesField);
                foreach (OracleSheetPages sheet in sheetPages)
                {
                    writer.WriteStartObject();
                    writer.WriteString(SheetFields[0], sheet.Name);
                    writer.WriteBoolean(SheetFields[1], sheet.Visible);
                    writer.WriteNumber(SheetFields[2], sheet.Pages);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            if (Regional is { } regional)
            {
                writer.WriteStartObject(RegionalField);
                for (int index = 0; index < OracleRegionalSettings.Fields.Length; index++)
                {
                    writer.WriteString(OracleRegionalSettings.Fields[index], regional.Values[index]);
                }

                writer.WriteEndObject();
            }

            if (Day is { } day)
            {
                writer.WriteString(DayField, day.ToString(DayFormat, CultureInfo.InvariantCulture));
                writer.WriteBoolean(StoredValuesField, StoredValues);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray())
                .Replace("\r\n", "\n", StringComparison.Ordinal)
            + "\n";
    }

    /// <summary>The <see cref="TimestampFormat"/> rendering of an instant, in UTC.</summary>
    /// <param name="instant">The instant, in any offset.</param>
    /// <returns>The timestamp as a sidecar writes it.</returns>
    internal static string Timestamp(DateTimeOffset instant) =>
        instant.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);

    /// <summary>Reads a v2 sidecar's <c>sheetPages</c> array.</summary>
    /// <param name="element">The member's value.</param>
    /// <param name="sheets">The rows in the file's order, or null.</param>
    /// <param name="reason">Why it was rejected, in one clause, or null.</param>
    /// <returns><see langword="true"/> when the value is a well-formed array.</returns>
    private static bool TryReadSheetPages(
        JsonElement element,
        out List<OracleSheetPages>? sheets,
        out string? reason)
    {
        sheets = null;
        reason = null;

        if (element.ValueKind != JsonValueKind.Array)
        {
            reason = "has a '" + SheetPagesField + "' that is not an array";
            return false;
        }

        var rows = new List<OracleSheetPages>();
        foreach (JsonElement entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                reason = "has a '" + SheetPagesField + "' entry that is not an object";
                return false;
            }

            string? name = null;
            bool? visible = null;
            int? pages = null;

            foreach (JsonProperty property in entry.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "name" when property.Value.ValueKind == JsonValueKind.String:
                        name = property.Value.GetString();
                        break;
                    case "visible" when property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                        visible = property.Value.GetBoolean();
                        break;
                    case "pages" when property.Value.ValueKind == JsonValueKind.Number
                        && property.Value.TryGetInt32(out int count) && count >= 0:
                        pages = count;
                        break;
                    default:
                        reason = "has a '" + SheetPagesField + "' entry whose '" + property.Name
                            + "' is not one of " + string.Join(", ", SheetFields)
                            + " with the documented shape";
                        return false;
                }
            }

            if (name is null || visible is null || pages is null)
            {
                reason = "has a '" + SheetPagesField + "' entry that does not declare all of "
                    + string.Join(", ", SheetFields);
                return false;
            }

            rows.Add(new OracleSheetPages(name, visible.Value, pages.Value));
        }

        sheets = rows;
        return true;
    }

    /// <summary>Reads a v2 sidecar's <c>regional</c> object.</summary>
    /// <param name="element">The member's value.</param>
    /// <param name="regional">The settings, or null.</param>
    /// <param name="reason">Why it was rejected, in one clause, or null.</param>
    /// <returns><see langword="true"/> when the value is a well-formed object.</returns>
    /// <remarks>
    /// Every one of the ten is required once the member is there at all, for the reason FS-13 §2.2
    /// gives about a partial font list: a subset is not a weaker record of this machine, it is a
    /// record of a different one. A value may be the empty string — a locale whose
    /// <c>sThousand</c> is empty is a real locale — but the key may not be missing.
    /// </remarks>
    private static bool TryReadRegional(
        JsonElement element,
        out OracleRegionalSettings? regional,
        out string? reason)
    {
        regional = null;
        reason = null;

        if (element.ValueKind != JsonValueKind.Object)
        {
            reason = "has a '" + RegionalField + "' that is not an object";
            return false;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!OracleRegionalSettings.Fields.Contains(property.Name, StringComparer.Ordinal))
            {
                reason = "has a '" + RegionalField + "." + property.Name + "', which is not one of "
                    + string.Join(", ", OracleRegionalSettings.Fields);
                return false;
            }

            if (property.Value.ValueKind != JsonValueKind.String)
            {
                reason = "has a '" + RegionalField + "." + property.Name + "' that is not a string";
                return false;
            }

            values[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        foreach (string field in OracleRegionalSettings.Fields)
        {
            if (!values.ContainsKey(field))
            {
                reason = "declares no '" + RegionalField + "." + field + "'";
                return false;
            }
        }

        regional = OracleRegionalSettings.From(values);
        return true;
    }

    private static bool Build(
        Dictionary<string, string> values,
        IReadOnlyList<OracleSheetPages>? sheets,
        OracleRegionalSettings? regional,
        OracleIdGrammar grammar,
        out OracleRecord? record,
        out string? reason)
    {
        record = null;
        reason = null;

        // The corpus id's grammar is FS-13 §1.3 rule 1's, and `validate` already owns it — read from
        // there rather than restated here, so a sidecar and an oracle record can never disagree
        // about what an id is. The caller chooses which grammar: FS-13 §1.8's battery sidecars
        // carry a handle, which is deliberately not an id.
        if (!grammar.Admits(values["corpusId"]))
        {
            reason = "has a 'corpusId' of '" + values["corpusId"]
                + "', which is not " + grammar.Description;
            return false;
        }

        foreach (string field in (string[])["sha256OfInput", "sha256OfPdf", "fontListHash", "resolvedPaletteHash"])
        {
            if (!OracleHashes.IsHash(values[field]))
            {
                reason = "has a '" + field + "' of '" + values[field]
                    + "', which is not a lower-case hex SHA-256";
                return false;
            }
        }

        if (!OracleBaseline.IsBuild(values["excelBuild"]))
        {
            reason = "has an 'excelBuild' of '" + values["excelBuild"]
                + "', which is not a build number (FS-13 §2.3)";
            return false;
        }

        if (!OracleBaseline.IsChannel(values["channel"]))
        {
            reason = "has a 'channel' of '" + values["channel"]
                + "', which is not a channel code (FS-13 §2.3)";
            return false;
        }

        if (!DateTimeOffset.TryParseExact(
                values["exportedAtUtc"],
                TimestampFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out DateTimeOffset exportedAt))
        {
            reason = "has an 'exportedAtUtc' of '" + values["exportedAtUtc"] + "', not "
                + TimestampFormat;
            return false;
        }

        if (values["machine"].Trim().Length == 0)
        {
            reason = "names no 'machine', so the export cannot be tied to a registered rig "
                + "(docs/ops/oracle-rig.md §1)";
            return false;
        }

        record = new OracleRecord(
            values["corpusId"],
            values["sha256OfInput"],
            values["excelBuild"],
            values["channel"],
            exportedAt,
            values["machine"],
            values["sha256OfPdf"],
            values["fontListHash"],
            values["resolvedPaletteHash"],
            sheets,
            regional);
        return true;
    }
}
