using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// The FS-10 §7.1 canonical options form: one JSON object describing a run's effective options,
/// with two consumers that must never disagree — the <c>options</c> block of the FS-09 §2 report
/// envelope, and the byte string FS-07 §8.2 hashes with the input bytes to derive a
/// <c>--deterministic</c> document ID.
/// </summary>
/// <remarks>
/// <para>
/// §7.1 is the definition; this type is the only implementation of it. The rules it carries, and
/// which each member below applies rather than restates:
/// </para>
/// <list type="number">
/// <item>Every key is always present — <see cref="Keys"/> — so a report is diffable and a missing
/// key is a defect rather than a default.</item>
/// <item>Keys are ordinal-ascending. Not insertion order and not the §7.1 table's row order:
/// ordinal is what <see cref="CompatibilityReportSerializer"/> already applies to this object, and
/// one rule is what keeps the report's block and the hashed bytes the same value.</item>
/// <item>Numbers are decimal integers; no value in the form is fractional.</item>
/// <item>"Not in force" is JSON <c>null</c>, written rather than omitted.</item>
/// <item>Culture-free throughout — invariant formatting, ASCII digits, ordinal comparison — so the
/// form does not vary with the host's <c>CurrentCulture</c> (FS-00 §3 R4).</item>
/// </list>
/// <para>
/// Three classes of §2 option are excluded by §7.1 and so cannot appear here at all: stream
/// endpoints (the input and <c>-o</c>), diagnostic destinations (<c>--report</c>,
/// <c>--emit-ir</c>) and presentation (<c>--quiet</c>, <c>--verbose</c>, <c>--log-json</c>,
/// <c>NO_COLOR</c>). The last of those is the one worth remembering: a verbosity flag in the form
/// would move a deterministic run's document ID, so the same conversion would produce two
/// different PDFs depending on how loudly it was asked to report itself.
/// </para>
/// </remarks>
public static class CanonicalOptions
{
    /// <summary><c>--active-sheet</c>.</summary>
    public const string ActiveSheetKey = "activeSheet";

    /// <summary><c>--culture</c> / <c>RENDLIO_CULTURE</c>: the resolved BCP-47 tag.</summary>
    public const string CultureKey = "culture";

    /// <summary><c>--deterministic</c>.</summary>
    public const string DeterministicKey = "deterministic";

    /// <summary><c>--dpi</c>.</summary>
    public const string DpiKey = "dpi";

    /// <summary><c>--fonts-dir</c> / <c>RENDLIO_FONTS_DIR</c>, in FS-06 §1 resolution order.</summary>
    public const string FontsDirsKey = "fontsDirs";

    /// <summary><c>--format</c>.</summary>
    public const string FormatKey = "format";

    /// <summary>The FS-15 §12 licence outcome — never the licence or the licensee.</summary>
    public const string LicenseModeKey = "licenseMode";

    /// <summary><c>--max-memory</c> / <c>RENDLIO_MAX_MEMORY</c>, in bytes (§7.1's own note on why).</summary>
    public const string MaxMemoryBytesKey = "maxMemoryBytes";

    /// <summary><c>--pages</c>.</summary>
    public const string PagesKey = "pages";

    /// <summary><c>--png-pattern</c>.</summary>
    public const string PngPatternKey = "pngPattern";

    /// <summary><c>--range</c>, repeatable — the occurrences as typed, in the order typed.</summary>
    public const string RangesKey = "ranges";

    /// <summary><c>--recalculate</c> / <c>RENDLIO_RECALCULATE</c>.</summary>
    public const string RecalculateKey = "recalculate";

    /// <summary><c>--reference-date</c>.</summary>
    public const string ReferenceDateKey = "referenceDate";

    /// <summary><c>RENDLIO_SANDBOX</c> (FS-12 §16) — a mode, not a ceiling, hence a key.</summary>
    public const string SandboxKey = "sandbox";

    /// <summary><c>--sheets</c>.</summary>
    public const string SheetsKey = "sheets";

    /// <summary><c>--split-sheets</c>.</summary>
    public const string SplitSheetsKey = "splitSheets";

    /// <summary><c>--timeout</c> / <c>RENDLIO_TIMEOUT</c>, in whole seconds.</summary>
    public const string TimeoutSecondsKey = "timeoutSeconds";

    /// <summary>
    /// <c>--title</c> — the text the flag carried, never FS-07 §9's resolved Title.
    /// </summary>
    public const string TitleKey = "title";

    /// <summary><c>--use-system-fonts</c>.</summary>
    public const string UseSystemFontsKey = "useSystemFonts";

    /// <summary>
    /// Every key of the form, ordinal-ascending — the fixed key set of FS-10 §7.1.
    /// </summary>
    /// <remarks>
    /// Written in the order it is asserted in, so the declaration is itself readable as the
    /// contract; <c>CanonicalOptionsTests</c> checks that this list really is ordinal-ascending
    /// and that it is exactly what <see cref="From"/> emits, rather than trusting either.
    /// </remarks>
    public static IReadOnlyList<string> Keys { get; } =
    [
        ActiveSheetKey,
        CultureKey,
        DeterministicKey,
        DpiKey,
        FontsDirsKey,
        FormatKey,
        LicenseModeKey,
        MaxMemoryBytesKey,
        PagesKey,
        PngPatternKey,
        RangesKey,
        RecalculateKey,
        ReferenceDateKey,
        SandboxKey,
        SheetsKey,
        SplitSheetsKey,
        TimeoutSecondsKey,
        TitleKey,
        UseSystemFontsKey,
    ];

    // The report's own encoder, named rather than inherited. CompatibilityReportSerializer takes
    // the Utf8JsonWriter default, which is this, and the two forms have to escape identically or
    // §7.1's "the same object" claim is false for any string carrying `<`, `&` or a non-ASCII
    // character — a sheet name or a font directory, in other words. Naming it here makes the
    // coupling visible; CanonicalOptionsTests asserts the two agree on a string that exercises
    // every class the encoder treats specially, so a framework change to the escape set reddens a
    // test rather than silently moving every deterministic document ID.
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.Default,
    };

    /// <summary>UTF-8 without a BOM — the byte form of FS-10 §7.1 rule 6.</summary>
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Builds the canonical form for a run — the object FS-09 §2's <c>options</c> carries.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="limits">
    /// The run's limits registry. FS-12 §5 owns <c>--timeout</c> and <c>--max-memory</c>, so their
    /// effective values are read from the registry the governor actually enforces rather than from
    /// a second copy on <paramref name="options"/>.
    /// </param>
    /// <returns>The form, with every key of <see cref="Keys"/> present, in ordinal order.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="options"/> carries a format or recalculation mode that is not a declared
    /// value, so it has no FS-10 §2 token to echo.
    /// </exception>
    public static JsonObject From(ConvertOptions options, ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(limits);

        // Inserted in ordinal order so a reader of this method sees the emitted order, and
        // re-sorted on the way out regardless (see Write) so the order is a property of the form
        // and not of this initialiser.
        return new JsonObject
        {
            [ActiveSheetKey] = options.ActiveSheet,
            [CultureKey] = options.Culture,
            [DeterministicKey] = options.Deterministic,
            [DpiKey] = options.Dpi,
            [FontsDirsKey] = Strings(options.FontsDirs),
            [FormatKey] = options.Format.ToToken(),
            [LicenseModeKey] = options.LicenseMode,
            [MaxMemoryBytesKey] = limits.MaxMemoryBytes,
            [PagesKey] = options.Pages,
            [PngPatternKey] = options.PngPattern,

            // As typed and in the order typed, which is the one row of this form that is not
            // re-rendered from what it denotes. FS-03 §4.1 paginates a union's members in the order
            // listed, so the order IS the value here — where --pages' order is not, which is why
            // that row alone is re-rendered from its set.
            [RangesKey] = Strings(options.Ranges),
            [RecalculateKey] = options.Recalculate.ToToken(),
            [ReferenceDateKey] = options.ReferenceDate?.ToString(
                RendlioBuild.ReleaseDateFormat,
                CultureInfo.InvariantCulture),
            [SandboxKey] = options.Sandbox,
            [SheetsKey] = options.Sheets is null ? null : Strings(options.Sheets),
            [SplitSheetsKey] = options.SplitSheets,

            // Through the registry's own accessor rather than a second TimeSpan-to-seconds
            // conversion: FS-12 §5's row is whole seconds, and one converter cannot disagree
            // with itself about what the effective timeout was.
            [TimeoutSecondsKey] = limits.Value(LimitKind.Timeout),
            [TitleKey] = options.Title,
            [UseSystemFontsKey] = options.UseSystemFonts,
        };
    }

    /// <summary>
    /// Serializes a form to <c>canonicalizedOptionsJson</c> — FS-10 §7.1 rule 6's byte form, as
    /// text: keys ordinal-ascending, no insignificant whitespace, no trailing newline.
    /// </summary>
    /// <param name="form">A form from <see cref="From"/>.</param>
    /// <returns>The canonical text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="form"/> is null.</exception>
    public static string ToJson(JsonObject form) => Utf8.GetString(ToUtf8(form));

    /// <summary>
    /// Serializes a run's options straight to <c>canonicalizedOptionsJson</c>.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="limits">The run's limits registry.</param>
    /// <returns>The canonical text.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static string ToJson(ConvertOptions options, ResourceLimits limits) =>
        ToJson(From(options, limits));

    /// <summary>
    /// The bytes FS-07 §8.2 hashes after the input bytes: the canonical text as UTF-8 without a
    /// BOM.
    /// </summary>
    /// <param name="form">A form from <see cref="From"/>.</param>
    /// <returns>The canonical bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="form"/> is null.</exception>
    /// <remarks>
    /// A separate member rather than <c>Encoding.UTF8.GetBytes(ToJson(...))</c> at the call site,
    /// because <see cref="Encoding.UTF8"/> emits a preamble and a caller who reached for it would
    /// change every document ID by three bytes without anything failing.
    /// </remarks>
    public static byte[] ToUtf8(JsonObject form)
    {
        ArgumentNullException.ThrowIfNull(form);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            Write(writer, form);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// The bytes FS-07 §8.2 hashes, for a run's options.
    /// </summary>
    /// <param name="options">The run's effective options.</param>
    /// <param name="limits">The run's limits registry.</param>
    /// <returns>The canonical bytes.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static byte[] ToUtf8(ConvertOptions options, ResourceLimits limits) =>
        ToUtf8(From(options, limits));

    private static void Write(Utf8JsonWriter writer, JsonObject form)
    {
        writer.WriteStartObject();
        foreach (KeyValuePair<string, JsonNode?> property in
            form.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            writer.WritePropertyName(property.Key);
            if (property.Value is null)
            {
                writer.WriteNullValue();
            }
            else
            {
                property.Value.WriteTo(writer);
            }
        }

        writer.WriteEndObject();
    }

    private static JsonArray Strings(IEnumerable<string> values) =>
        new([.. values.Select(static value => (JsonNode?)value)]);
}
