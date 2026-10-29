using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rendlio.Harness.Cli;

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
/// <remarks>
/// <para><strong>Nine fields, and the last two are additions.</strong> §2.2's sketch lists seven. The
/// other two are required elsewhere in the same section chain — §2.5 hashes the font list "into each
/// <c>oracle.json</c>", §2.1 records "a hash of the resolved palette in each <c>oracle.json</c>
/// sidecar" — and were simply never folded into the sketch. They are folded in now, in the FS, in the
/// change that first writes one.</para>
/// <para><strong>The shape is closed.</strong> An undeclared key is a rejection, the same rule the
/// <c>meta.yaml</c> reader applies: every field here is cross-checked against something (the sidecar's
/// hash, the config's pin, the registration record), so a sidecar carrying <c>exportedAt</c> is a
/// sidecar whose timestamp nothing reads.</para>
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
    string ResolvedPaletteHash)
{
    /// <summary>The suffix a sidecar's file name carries, after the corpus id (§2.2 rule 3).</summary>
    internal const string FileSuffix = ".oracle.json";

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
    /// Reads a sidecar, rejecting anything that is not exactly the nine declared fields with values
    /// of the documented shapes.
    /// </summary>
    /// <param name="json">The file's text.</param>
    /// <param name="record">The parsed sidecar, or null.</param>
    /// <param name="reason">Why it was rejected, in one clause, or null.</param>
    /// <returns><see langword="true"/> when the text is a sidecar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is null.</exception>
    internal static bool TryRead(string json, out OracleRecord? record, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(json);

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
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (!Fields.Contains(property.Name, StringComparer.Ordinal))
                {
                    reason = "declares '" + property.Name + "', which is not one of "
                        + string.Join(", ", Fields);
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

            return Build(values, out record, out reason);
        }
    }

    /// <summary>
    /// The sidecar's canonical bytes: the nine fields in the declared order, two-space indent, LF, no
    /// BOM, one trailing newline.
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

    private static bool Build(
        Dictionary<string, string> values,
        out OracleRecord? record,
        out string? reason)
    {
        record = null;
        reason = null;

        // The corpus id's grammar is FS-13 §1.3 rule 1's, and `validate` already owns it — read from
        // there rather than restated here, so a sidecar and an oracle record can never disagree
        // about what an id is.
        if (!CorpusValidator.IsWellFormedId(values["corpusId"]))
        {
            reason = "has a 'corpusId' of '" + values["corpusId"]
                + "', which is not ^(PUB|CNF)-\\d{4}$";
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
            values["resolvedPaletteHash"]);
        return true;
    }
}
