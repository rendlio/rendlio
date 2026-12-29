using System.Globalization;

namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// The exact failure messages of docs/FEATURE-REGISTRY-TOOLING.md §7. These strings are
/// the contract: tests assert them verbatim, so a reworded message is a breaking change
/// to the spec, not a tidy-up. Every path is repo-relative with forward slashes.
/// </summary>
internal static class Message
{
    internal const string GeneratedFileRelativePath = "src/Rendlio.Report/Features.g.cs";

    private const string RegenerateHint = "run: dotnet run --project tools/gen-features";

    private static string L(int line) => line.ToString(CultureInfo.InvariantCulture);

    // ---- Structural (GEN001–GEN014) ----

    internal static string Gen001(string path, string osError) => $"GEN001: cannot read {path}: {osError}";

    internal static string Gen002(int line, string parserMessage) =>
        $"GEN002: spec/features.yaml:{L(line)}: invalid YAML: {parserMessage}";

    internal static string Gen003(string value) =>
        $"GEN003: spec/features.yaml: version {value} is unsupported (this tool implements version 1)";

    internal static string Gen004(int line, string label, string field) =>
        $"GEN004: spec/features.yaml:{L(line)}: entry '{label}' is missing required field '{field}'";

    internal static string Gen005(int line, string label, string field) =>
        $"GEN005: spec/features.yaml:{L(line)}: entry '{label}' has unknown field '{field}' "
        + "(allowed: id, area, title, milestone, fs, fixtures, scope)";

    internal static string Gen006(int line, string id) =>
        $"GEN006: spec/features.yaml:{L(line)}: id '{id}' is not F-<AREA>-<slug> "
        + "(AREA one of PARSE, STY, NUM, LAY, CF, CHT, IMG, TXT, PDF, PNG, REC, LIC, SEC; "
        + "slug kebab-case a-z0-9; max 64 chars)";

    internal static string Gen007(int line, string id, string area, string segment) =>
        $"GEN007: spec/features.yaml:{L(line)}: '{id}': area '{area}' contradicts the id's area segment '{segment}'";

    internal static string Gen008(int line, string id, string value) =>
        $"GEN008: spec/features.yaml:{L(line)}: '{id}': milestone '{value}' is not one of M1, M1S, M2, M4, M5, M6, OUT";

    internal static string Gen009(int line, string id, string value) =>
        $"GEN009: spec/features.yaml:{L(line)}: '{id}': fs '{value}' must match FS-NN (two digits)";

    internal static string Gen010(int line, string id, int firstLine) =>
        $"GEN010: spec/features.yaml:{L(line)}: duplicate id '{id}' (first defined at line {L(firstLine)})";

    internal static string Gen011(string idA, string idB, string identifier) =>
        $"GEN011: '{idA}' and '{idB}' both generate C# identifier '{identifier}' — rename one slug";

    internal static string Gen012(int line, string id) =>
        $"GEN012: spec/features.yaml:{L(line)}: '{id}': title must be non-empty, single-line and at most 120 characters";

    internal static string Gen013(int line, string id, string value) =>
        $"GEN013: spec/features.yaml:{L(line)}: '{id}': fixture '{value}' must be <AREA>/<kebab-name> "
        + "relative to spec/fixtures/";

    internal static string Gen014(int line, string id, string value) =>
        $"GEN014: spec/features.yaml:{L(line)}: '{id}': scope '{value}' is not one of engine, service";

    // ---- Freshness (GEN100–GEN101) ----

    internal static string Gen100() =>
        $"GEN100: {GeneratedFileRelativePath} is stale relative to spec/features.yaml — {RegenerateHint}";

    internal static string Gen101() => $"GEN101: {GeneratedFileRelativePath} not found — {RegenerateHint}";

    // ---- Registry cross-checks (REG001–REG017) ----

    internal static string Reg001(string path, int line, string id) =>
        $"REG001: {path}:{L(line)}: unknown feature id '{id}' — not in spec/features.yaml "
        + "(add the entry and regenerate, or fix the reference)";

    internal static string Reg002(string id, string milestone, string gate, string area) =>
        $"REG002: '{id}' (milestone {milestone}) needs at least one fixture at gate {gate} — "
        + $"create spec/fixtures/{area}/<name>/ and list it in the entry's fixtures field";

    internal static string Reg003(string id, string path) =>
        $"REG003: '{id}': listed fixture spec/fixtures/{path}/ does not exist";

    internal static string Reg004(string path, string fileName) =>
        $"REG004: spec/fixtures/{path}/ is missing {fileName}";

    /// <summary>
    /// Renders the alternatives of a REG004 input slot as `a`, `a or b`, `a, b or c` — every way
    /// to complete the directory, because any one of them would satisfy the check (§6.5). Derived
    /// from the list rather than written out, so a fifth fixture kind cannot leave the message
    /// naming four.
    /// </summary>
    /// <param name="fileNames">The accepted input filenames, in the order the message offers them.</param>
    /// <returns>The filename phrase REG004 reports as missing.</returns>
    internal static string Alternatives(IReadOnlyList<string> fileNames) => fileNames.Count switch
    {
        0 => string.Empty,
        1 => fileNames[0],
        _ => string.Join(", ", fileNames.Take(fileNames.Count - 1)) + " or " + fileNames[^1],
    };

    internal static string Reg005(string path, string gate) =>
        $"REG005: spec/fixtures/{path}/ has no expected.ir.json and is not referenced by any test under tests/ — "
        + $"gate {gate} requires an executable expectation";

    internal static string Reg006(string path) =>
        $"REG006: spec/fixtures/{path}/ is not listed by any entry in spec/features.yaml — "
        + "list it under a feature or delete it";

    internal static string Reg007(string fsFile, int line, string id) =>
        $"REG007: {fsFile}:{L(line)}: '{id}' appears in the registry table but not in spec/features.yaml";

    internal static string Reg008(string fsFile, string id, string fs) =>
        $"REG008: {fsFile}: '{id}' has fs: {fs} in spec/features.yaml but is missing from this module's registry table";

    internal static string Reg009(string fsFile, int line, string id, string tableValue, string yamlValue) =>
        $"REG009: {fsFile}:{L(line)}: '{id}': table milestone '{tableValue}' disagrees with spec/features.yaml "
        + $"'{yamlValue}'";

    internal static string Reg010(string fsFile, int line, string id, string tableValue, string yamlValue) =>
        $"REG010: {fsFile}:{L(line)}: '{id}': table title '{tableValue}' disagrees with spec/features.yaml "
        + $"'{yamlValue}' (module table wins — fix the yaml)";

    internal static string Reg011(string fsFile, int line, string id, string claimed, string actual) =>
        $"REG011: {fsFile}:{L(line)}: '{id}' is marked consumed (owned by {claimed}) but spec/features.yaml says "
        + $"fs: {actual}";

    internal static string Reg012(int line, string id, string area, string otherId) =>
        $"REG012: spec/features.yaml:{L(line)}: '{id}' is out of alphabetical order within area {area} "
        + $"(must precede '{otherId}')";

    internal static string Reg013(string directory) => $"REG013: spec/fixtures/{directory}/ is not a registry area, HARNESS or REAL";

    internal static string Reg014(string id, string fs) =>
        $"REG014: '{id}': fs '{fs}' has no matching file docs/FS/{fs}-*.md";

    internal static string Reg015(string area, int lineA, int lineB) =>
        $"REG015: spec/features.yaml: area {area} appears in more than one block (lines {L(lineA)} and {L(lineB)})";

    internal static string Reg016(string fsFile, int line, string headers) =>
        $"REG016: {fsFile}:{L(line)}: registry table needs columns id, title, milestone (found: {headers})";

    /// <summary>The probe whose population rule REG017 holds the committed readings to (§6.8).</summary>
    internal const string FlaggingProbeRelativePath = "tools/corpus-mirror/flagging-probe.ps1";

    internal static string Reg017(string reading, string ids) =>
        $"REG017: {reading}: measures {ids}, which spec/features.yaml now puts at M1 — "
        + $"{FlaggingProbeRelativePath} builds its population from the tags whose milestone is not M1, "
        + "so those rows have left it and this reading is not one this tree reproduces. Re-take it: "
        + "docs/FEATURE-REGISTRY-TOOLING.md §9a";

    // ---- Summaries (stdout) ----

    internal static string Wrote(int count) =>
        $"gen-features: wrote {GeneratedFileRelativePath} ({L(count)} ids)";

    internal static string UpToDate(int count) =>
        $"gen-features: {GeneratedFileRelativePath} up to date ({L(count)} ids)";

    internal static string Fresh(int count) =>
        $"gen-features: {GeneratedFileRelativePath} is fresh ({L(count)} ids)";

    internal static string Valid(int ids, int fixtures, string gate) =>
        $"gen-features: registry valid — {L(ids)} ids, {L(fixtures)} fixture directories, gate {gate}, 0 errors";

    internal static string Invalid(int errors) => $"gen-features: {L(errors)} error(s) — registry invalid";

    // ---- Usage errors (exit 3) ----

    internal static string UsageBadGate() => "usage: --gate must be one of G1, G2, G4, G5, G6 (or 'none')";

    internal static string UsageNoGate() => "usage: spec/gate.current not found and --gate not given";

    internal static string UsageNoRepoRoot(string cwd) =>
        $"usage: could not locate repo root (no spec/features.yaml above {cwd}) — pass --repo-root";

    internal static string UsageUnknownVerb(string verb) =>
        $"usage: unknown verb '{verb}' (expected generate, check or validate)";

    internal static string UsageMissingValue(string option) => $"usage: {option} requires a value";
}
