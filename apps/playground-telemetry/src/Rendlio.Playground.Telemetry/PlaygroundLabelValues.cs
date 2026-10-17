using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Rendlio.Playground.Telemetry;

/// <summary>
/// The shape every label value that is <b>not</b> a constant of this assembly has to have before it
/// reaches an instrument.
/// </summary>
/// <remarks>
/// <para>Three of the FS-16 §9 labels take a value from outside this code — <c>feature_id</c> and
/// <c>code</c> come out of the <c>report.json</c> a child process wrote, and <c>template</c> comes
/// from whatever the jobs service was asked to send. §9 is explicit that "Cardinality is bounded:
/// <c>feature_id</c> by the registry (spec/features.yaml), <c>code</c> by the W-code tables", and a
/// bound is only a bound if something enforces it: an unbounded label is a metrics cost incident and
/// a dashboard nobody can read, and — worse — it is the shape a leak takes when a string that turned
/// out to be content is passed to a label by mistake.</para>
/// <para>The two report patterns are <c>schemas/compat-report.v1.schema.json</c>'s own, character for
/// character. That is deliberate and it is not a guess: the schema is the contract the CLI writes to,
/// so a value the schema would reject cannot have come from a conforming report, and one it accepts
/// is by construction a registry-shaped id or a W-code. <c>MetricPrivacyTests</c> holds the patterns
/// against the schema file, and <c>FeatureRegistryShapeTests</c> holds them against every id in
/// <c>spec/features.yaml</c>.</para>
/// <para><b>A value that fails is dropped, never coerced.</b> There is no "unknown" bucket: an
/// invented label value would be a series a dashboard shows and nobody can explain, and coercing is
/// exactly the silent approximation this codebase refuses. The drop is logged by
/// <see cref="PlaygroundMeter"/> with the metric name and the reason — never the value, which is the
/// one thing that might be content.</para>
/// </remarks>
public static partial class PlaygroundLabelValues
{
    /// <summary>
    /// The longest a <c>feature_id</c> or a <c>template</c> may be. Cheap rejection before the
    /// pattern runs, and a bound on what a single label can cost even when it matches.
    /// </summary>
    public const int MaxLabelLength = 64;

    /// <summary>
    /// How many distinct <c>feature_id</c> values one process will ever publish.
    /// </summary>
    /// <remarks>
    /// The registry holds 219 ids today, so this is comfortably above the real ceiling and well
    /// below the point where a series count matters. It exists because the pattern below bounds the
    /// SHAPE of an id and not the NUMBER of them: a CLI bug that appended a job id to a registry id
    /// would still match, and §9's "cardinality is bounded" would stop being true one conversion at
    /// a time. See <see cref="CardinalityGuard"/>.
    /// </remarks>
    public const int MaxDistinctFeatureIds = 1024;

    /// <summary>
    /// How many distinct <c>template</c> values one process will ever publish.
    /// </summary>
    /// <remarks>
    /// <b>[OPEN]</b> — the quoted FS-16 §9 gives <c>template</c> no enumeration, unlike every other
    /// label in the table, so there is no roster to check a value against and inventing one would be
    /// inventing part of the contract. The documented fallback is the pair of bounds §9 does imply:
    /// the identifier shape below, and this cap. Recorded in <c>apps/playground-telemetry/README.md</c>.
    /// </remarks>
    public const int MaxDistinctEmailTemplates = 64;

    /// <summary>Whether a value is a registry-shaped feature id.</summary>
    /// <param name="value">The <c>features[].id</c> read out of a report.</param>
    /// <returns><see langword="true"/> when it matches the compat-report schema's own pattern.</returns>
    public static bool IsFeatureId([NotNullWhen(true)] string? value) =>
        value is { Length: > 0 and <= MaxLabelLength } && FeatureIdPattern().IsMatch(value);

    /// <summary>Whether a value is a W-code.</summary>
    /// <param name="value">The <c>warnings[].code</c> read out of a report.</param>
    /// <returns><see langword="true"/> when it matches <c>^W[0-9]{4}$</c>.</returns>
    /// <remarks>
    /// FS-09 §2 scopes <c>W0xxx</c>–<c>W8xxx</c> to this engine and reserves <c>W9xxx</c> for
    /// family-shared codes; the pattern admits both, as the compat-report schema does.
    /// </remarks>
    public static bool IsWarningCode([NotNullWhen(true)] string? value) =>
        value is { Length: 5 } && WarningCodePattern().IsMatch(value);

    /// <summary>Whether a value is usable as an email <c>template</c> label.</summary>
    /// <param name="value">The template identifier the jobs service was asked to send.</param>
    /// <returns><see langword="true"/> for a short lowercase kebab-case identifier.</returns>
    public static bool IsEmailTemplate([NotNullWhen(true)] string? value) =>
        value is { Length: > 0 and <= MaxLabelLength } && EmailTemplatePattern().IsMatch(value);

    /// <summary>
    /// <c>schemas/compat-report.v1.schema.json</c>, <c>features[].id</c> — copied verbatim.
    /// </summary>
    [GeneratedRegex(
        "^F-(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC)-[a-z0-9-]+$",
        RegexOptions.CultureInvariant)]
    private static partial Regex FeatureIdPattern();

    /// <summary>
    /// <c>schemas/compat-report.v1.schema.json</c>, <c>warnings[].code</c> — copied verbatim.
    /// </summary>
    [GeneratedRegex("^W[0-9]{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex WarningCodePattern();

    /// <summary>
    /// A lowercase kebab-case identifier: what a mail template is named, and nothing that could
    /// carry an address, a subject line or a file name.
    /// </summary>
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailTemplatePattern();
}
