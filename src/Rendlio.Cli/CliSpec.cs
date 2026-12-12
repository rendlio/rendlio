using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// The FS-10 §8 machine-readable CLI spec — <c>cli-spec.json</c> — rendered from
/// <see cref="CliGrammar"/>, so the file describing the surface and the parser accepting it are
/// one model and cannot drift apart.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it operationalizes.</b> FS-10 §9, quoted in full because every reader of this file who
/// changes a row is about to test it: "From first public release: flags are never repurposed;
/// removals go through one minor version of deprecation warnings; exit-code meanings never change;
/// report/IR schema versioning per FS-09/FS-08." The committed snapshot at
/// <c>spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json</c> is that promise as bytes: a flag
/// renamed, a default moved, a help line reworded or an exit code re-described changes the
/// rendering, and the snapshot test reddens until the change is made deliberately — FS-10 §2 first,
/// this model second, the snapshot last, in one reviewed change.
/// </para>
/// <para>
/// <b>Shape.</b> FS-10 §8 fixes the head of the document — <c>schemaVersion</c>, <c>binary</c>,
/// the <c>family</c> block and <c>version</c> — and the rest is the schema FS-17 §8.2 (the docs
/// site's contract, in the ops repository) declares normative for both this build and its
/// generator: <c>globalOptions</c>, <c>environmentVariables</c>, <c>exitCodes</c> and one entry
/// per command with <c>arguments</c>, <c>options</c> and <c>examples</c>, every option carrying
/// the same nine fields. Keys are written in that schema's order, which is why they are not
/// ordinal-sorted like FS-10 §7.1's form: §8's own block puts <c>product</c> before
/// <c>commandPrefix</c>, and the site's generator reads the file by key, not by position.
/// </para>
/// <para>
/// <b>Deterministic.</b> The rendering is a pure function of the grammar and the version string:
/// no clock, no environment, no path, no host culture. LF line endings whatever the host writes,
/// two-space indentation, a final newline, UTF-8 without a BOM, and ASCII throughout — every
/// string in the grammar is ASCII already (<see cref="CliOption.Help"/>) and the encoder escapes
/// anything that is not. <c>SOURCE_DATE_EPOCH</c> does not reach it: the release date is the
/// release-date stamp (<c>Directory.Build.props</c>) and is not in this file. The one value that is the build's rather than the grammar's
/// is <c>version</c>, which is why <see cref="Render(string)"/> takes it as an argument — the
/// snapshot test renders with the committed file's own version, so a release build stamped with a
/// tag (<c>-p:Version</c>) compares the surface and not the number.
/// </para>
/// <para>
/// <b>Emitted by the build, not by the binary.</b> FS-10 §1's grammar is closed — five commands
/// and <c>rendlio --version</c> — so the executable has no flag that prints this; it is written
/// beside the binary by <c>tools/cli-spec</c>, whose build runs after this project's. The
/// executable ships the generator because the generator <em>is</em> the grammar, read once more.
/// </para>
/// <para>
/// <b>Two fields of FS-17's schema are empty by FS-10's own text.</b> <c>globalOptions</c>: §1
/// gives no option that every command accepts — <c>rendlio --version</c> is valid without the
/// product segment and nowhere else, and it is rendered as the <c>version</c> command's example.
/// Every other command's <c>examples</c> carries the invocations FS-10 spells for it, and
/// <c>diagnose</c>'s is empty because §3 spells only its grammar.
/// </para>
/// </remarks>
public static class CliSpec
{
    /// <summary>FS-10 §8's <c>schemaVersion</c>. Bumped only with FS-17 §8.2.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The artifact's name, beside the binary and in the snapshot fixture.</summary>
    public const string FileName = "cli-spec.json";

    /// <summary>
    /// FS-10 §9, verbatim. Quoted here and in the snapshot test's failure message, so that the
    /// developer who reddened the snapshot reads the promise before "fixing" the test.
    /// </summary>
    public const string StabilityPromise =
        "From first public release: flags are never repurposed; removals go through one minor "
        + "version of deprecation warnings; exit-code meanings never change; report/IR schema "
        + "versioning per FS-09/FS-08.";

    // Relaxed rather than JavaScriptEncoder.Default, which FS-10 §7.1 names for the report: that
    // encoder exists for a JSON the playground renders into HTML, and it would turn every
    // apostrophe and angle bracket in this file's help lines into \uXXXX escapes. Nothing embeds
    // this file in HTML — the docs site parses it and escapes for markdown itself — and every
    // string is ASCII by construction, so the relaxed encoder changes nothing but readability of a
    // file whose regeneration is meant to be reviewed as a diff.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The spec for this build, as text: LF line endings and a final newline.</summary>
    /// <returns>The JSON document.</returns>
    /// <exception cref="InvalidOperationException">See <see cref="RendlioBuild.Version"/>.</exception>
    public static string Render() => Render(RendlioBuild.Version);

    /// <summary>The spec for a stated version, as text: LF line endings and a final newline.</summary>
    /// <param name="version">The semver the document reports as its own.</param>
    /// <returns>The JSON document.</returns>
    /// <exception cref="ArgumentException"><paramref name="version"/> is null or blank.</exception>
    public static string Render(string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        return Document(version).ToJsonString(JsonOptions) + "\n";
    }

    /// <summary>The spec for this build, as the bytes the build writes: UTF-8, no BOM.</summary>
    /// <returns>The bytes.</returns>
    /// <exception cref="InvalidOperationException">See <see cref="RendlioBuild.Version"/>.</exception>
    public static byte[] Utf8Bytes() => Utf8NoBom.GetBytes(Render());

    /// <summary>The spec for a stated version, as bytes: UTF-8, no BOM.</summary>
    /// <param name="version">The semver the document reports as its own.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ArgumentException"><paramref name="version"/> is null or blank.</exception>
    public static byte[] Utf8Bytes(string version) => Utf8NoBom.GetBytes(Render(version));

    private static JsonObject Document(string version) => new()
    {
        ["schemaVersion"] = SchemaVersion,
        ["binary"] = CliGrammar.Binary,
        ["family"] = new JsonObject
        {
            ["product"] = CliGrammar.ProductSegment,
            ["commandPrefix"] = $"{CliGrammar.Binary} {CliGrammar.ProductSegment}",
        },
        ["version"] = version,
        ["globalOptions"] = new JsonArray(),
        ["environmentVariables"] = new JsonArray(
            [.. CliEnvironment.Names.Select(static name => (JsonNode?)new JsonObject
            {
                ["name"] = name,
                ["description"] = CliEnvironment.Describe(name),
            })]),
        ["exitCodes"] = new JsonArray(
            [.. Enum.GetValues<ReportStatus>()
                .OrderBy(static status => status.ToExitCode())
                .Select(static status => (JsonNode?)new JsonObject
                {
                    ["code"] = status.ToExitCode(),
                    ["meaning"] = Meaning(status),
                })]),
        ["commands"] = new JsonArray([.. CliGrammar.CommandTable.Select(static command => (JsonNode?)Command(command))]),
    };

    private static JsonObject Command(CliCommand command) => new()
    {
        ["name"] = command.Name,
        ["summary"] = command.Help,
        ["arguments"] = new JsonArray(
            [.. command.PositionalArguments.Select(static argument => (JsonNode?)new JsonObject
            {
                ["name"] = argument.Name,
                ["valueHint"] = argument.ValueHint,
                ["required"] = argument.Required,
                ["description"] = argument.Help,
            })]),
        ["options"] = new JsonArray(
            [.. CliGrammar.OptionTableFor(command.Name).Select(static option => (JsonNode?)Option(option))]),
        ["examples"] = new JsonArray(
            [.. command.Examples.Select(static example => (JsonNode?)new JsonObject
            {
                ["command"] = example.Command,
                ["description"] = example.Help,
            })]),
    };

    // The nine fields FS-17 §8.2 gives an option, in its order, every one present on every row:
    // "not in force" is an explicit null, never an omitted key, so two rows are diffable and a
    // consumer never has to distinguish absent from unset.
    private static JsonObject Option(CliOption option) => new()
    {
        ["long"] = option.Name,
        ["short"] = option.ShortName,
        ["valueHint"] = option.ValueHint,
        ["envVar"] = option.EnvironmentVariable,
        ["default"] = option.Default,
        ["required"] = option.Required,
        ["repeatable"] = option.Repeatable,
        ["milestone"] = option.Milestone,
        ["description"] = option.Help,
    };

    /// <summary>
    /// The Meaning column of FS-10 §4's exit-code table, one cell per status, verbatim.
    /// </summary>
    /// <remarks>
    /// Held against the table by <c>CliSpecModelContractTests</c>. The codes themselves are
    /// <see cref="ReportStatusLadder.ToExitCode"/>'s and are not restated here — a second mapping
    /// would be a second answer to what a run "was" (FS-09 §4).
    /// </remarks>
    private static string Meaning(ReportStatus status) => status switch
    {
        ReportStatus.Success => "clean",
        ReportStatus.Warnings => "rendered with warnings",
        ReportStatus.UnsupportedContent => "unsupported content",
        ReportStatus.InvalidInput => "invalid input / invalid usage",
        ReportStatus.ResourceLimit => "resource limit",
        ReportStatus.Error => "internal error",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
