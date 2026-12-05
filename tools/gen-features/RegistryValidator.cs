using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// The cross-checks of docs/FEATURE-REGISTRY-TOOLING.md §6 (REG001–REG017). Runs only
/// once the structural invariants are clean (§6.1), reports every finding rather than
/// failing fast, and never touches anything outside the repo tree it was pointed at.
/// </summary>
internal sealed class RegistryValidator
{
    /// <summary>The escape-hatch token: a line carrying it is exempt from the reference scan (§6.4).</summary>
    internal const string IgnoreToken = "registry:ignore";

    private const string FixturesRoot = "spec/fixtures";

    // Six fixture kinds, one required-file rule each (§6.5). A workbook fixture's input is
    // input.xlsx; an IR fixture's input IS its IR (FS-08 §Fixtures, resolving FS-08 OPEN-3), so
    // expected.ir.json takes that slot; a generated fixture's input is the gen.json that
    // reproduces it (FS-12 §Fixtures); an emitter fixture's input is a hand-authored display list
    // it plays back, so input.ir.json takes that slot (FS-07 §1, §10); the CLI spec snapshot's slot
    // holds the cli-spec.json the build emits (FS-10 §8), a golden like an IR fixture's. README.md
    // build emits (FS-10 §8), a golden like an IR fixture's. README.md is required of all six.
    private const string ReadmeFile = "README.md";

    /// <summary>
    /// The one CLI-spec snapshot fixture — FS-10's Fixtures table row <c>CLI/spec-snapshot</c>,
    /// under the <c>CLI/&lt;name&gt;</c> → <c>PARSE/cli-&lt;name&gt;</c> mapping that table records.
    /// </summary>
    internal const string CliSpecSnapshotFixture = "PARSE/cli-spec-snapshot";

    /// <summary>The golden that fixture's slot holds: FS-10 §8's artifact, by its own name.</summary>
    internal const string CliSpecFile = "cli-spec.json";

    private const string WorkbookInputFile = "input.xlsx";

    private const string IrInputFile = "expected.ir.json";

    private const string GeneratedInputFile = "gen.json";

    private const string EmitterInputFile = "input.ir.json";

    /// <summary>
    /// A codes-and-values fixture's document (FS-02 §Fixtures' second shape): the rows a fixture
    /// asserts when its subject is a format code and the value it prints rather than a file.
    /// </summary>
    /// <remarks>
    /// File-keyed and area-agnostic, for the reason <c>gen.json</c> and <c>input.ir.json</c> are:
    /// no area owns the shape. FS-02 §16.4's two regional-profile fixtures are the whole of it
    /// today — a profile, a code and a value, with no workbook because a committed one would need
    /// an <c>spec/excel-verdicts.json</c> verdict and a verdict needs the FS-13 §2 rig. It is an
    /// alternative rather than an exemption, exactly as the other two are: a directory with none of
    /// the four is still REG004, and the finding names all four.
    /// </remarks>
    private const string CodesAndValuesFile = "expected.json";

    private const string LicenceInputFile = "input.license";

    /// <summary>The input slot outside <c>IR/</c>, in the order REG004 offers the alternatives.</summary>
    private static readonly string[] AreaInputFiles =
        [WorkbookInputFile, GeneratedInputFile, EmitterInputFile, CodesAndValuesFile];

    /// <summary>The milestone that takes an id out of the flagging probe's population (§6.8).</summary>
    private const string ReleaseUnderTest = "M1";

    /// <summary>
    /// The committed flagging readings REG017 holds to the registry (§6.8) — the same three
    /// <c>tests/Rendlio.Harness/CorpusMeasurementLimitTests</c> names <c>CurrentReadings</c>, and
    /// deliberately not <c>gap-batch-2-flagging.json</c>, which is the superseded 2026-10-30 artifact
    /// kept as it was taken. Two copies of one list, held together by a census in
    /// <c>tools/gen-features.Tests/RealRepositoryTests</c>: this tool cannot reference a test
    /// assembly, and a reading named on one side alone is exactly the drift REG017 exists to stop.
    /// </summary>
    internal static readonly string[] CorpusReadings =
    [
        "docs/internal/corpus-intake/absence-convert-crosscheck.json",
        "docs/internal/corpus-intake/mirror-360-flagging.json",
        "docs/internal/corpus-intake/poi-batch-1-flagging.json",
    ];

    private readonly string _repoRoot;
    private readonly Registry _registry;
    private readonly string _gate;
    private readonly List<Finding> _findings = [];

    internal RegistryValidator(string repoRoot, Registry registry, string gate)
    {
        _repoRoot = repoRoot;
        _registry = registry;
        _gate = gate;
    }

    /// <summary>Number of fixture directories discovered under spec/fixtures/ (reported in the summary line).</summary>
    internal int FixtureDirectoryCount { get; private set; }

    internal IReadOnlyList<Finding> Validate()
    {
        CheckOrdering();
        CheckFsDocsExist();
        CheckReferences();
        CheckFixtures();
        CheckFsModuleTables();
        CheckCorpusReadings();
        return _findings;
    }

    // ---- REG017: the committed corpus readings still measure what this registry says they do ----

    /// <summary>
    /// Holds each committed reading to the probe's own population rule: <em>O(f)</em> is every
    /// sidecar tag whose milestone is not <see cref="ReleaseUnderTest"/>, so promoting a measured id
    /// takes its rows out of the population and the artifact on disk stops being one this tree can
    /// reproduce. The promotion is legitimate — the obligation it carries is to re-take the reading
    /// (§9a), and this says so at the registry edit rather than twenty minutes later in the harness.
    /// </summary>
    /// <remarks>
    /// <para><strong>Absent is silent, on purpose.</strong> Every other test in the suite drives the
    /// tool against a temp tree that has no <c>docs/internal/</c> at all, and the readings are not a
    /// thing a registry edit can be asked to create. What holds their existence and their shape is
    /// the harness census that reads them; this is a cross-check on the registry, and it asks the one
    /// question a registry edit can answer wrongly.</para>
    /// <para><strong>Shape-tolerant for the same reason.</strong> Only <c>rows[]</c> and the
    /// <c>featureId</c> of each row's tags — or of the row itself, which is the shape of the
    /// <c>convert</c> cross-check — are read; anything else in the artifact is ignored, and a reading
    /// that grows a field is not this check's business. A reading that is not JSON at all is not
    /// tolerated: it reaches the tool's unexpected-exception handler (exit 4), which is louder than
    /// a skip and cannot be reached by editing the registry.</para>
    /// </remarks>
    private void CheckCorpusReadings()
    {
        var promotedIds = _registry.Entries
            .Where(static e => string.Equals(e.Milestone, ReleaseUnderTest, StringComparison.Ordinal))
            .Select(static e => e.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (string reading in CorpusReadings)
        {
            string absolute = RepoLocator.Absolute(_repoRoot, reading);
            if (!File.Exists(absolute))
            {
                continue;
            }

            string[] promoted =
            [
                .. MeasuredIds(absolute)
                    .Where(promotedIds.Contains)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];

            if (promoted.Length > 0)
            {
                _findings.Add(Finding.AtFile(
                    "REG017",
                    reading,
                    Message.Reg017(reading, string.Join(", ", promoted))));
            }
        }
    }

    private static List<string> MeasuredIds(string absolutePath)
    {
        var ids = new List<string>();
        using var document = JsonDocument.Parse(File.ReadAllBytes(absolutePath));
        if (!document.RootElement.TryGetProperty("rows", out JsonElement rows)
            || rows.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }

        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            bool tagged = row.TryGetProperty("tags", out JsonElement tags) && tags.ValueKind == JsonValueKind.Array;
            foreach (JsonElement carrier in tagged ? tags.EnumerateArray() : Single(row))
            {
                if (carrier.ValueKind == JsonValueKind.Object
                    && carrier.TryGetProperty("featureId", out JsonElement id)
                    && id.ValueKind == JsonValueKind.String
                    && id.GetString() is { Length: > 0 } value)
                {
                    ids.Add(value);
                }
            }
        }

        return ids;
    }

    private static IEnumerable<JsonElement> Single(JsonElement element)
    {
        yield return element;
    }

    // ---- REG012 / REG015: ordering invariants (I12) ----

    private void CheckOrdering()
    {
        var blockStart = new Dictionary<string, int>(StringComparer.Ordinal);
        string? previousArea = null;
        RegistryEntry? previousEntry = null;

        foreach (RegistryEntry entry in _registry.Entries)
        {
            bool newBlock = !string.Equals(entry.Area, previousArea, StringComparison.Ordinal);
            if (newBlock)
            {
                if (blockStart.TryGetValue(entry.Area, out int firstLine))
                {
                    _findings.Add(Finding.AtFile(
                        "REG015",
                        RepoLocator.RegistryRelativePath,
                        Message.Reg015(entry.Area, firstLine, entry.Line)));
                }
                else
                {
                    blockStart.Add(entry.Area, entry.Line);
                }
            }
            else if (previousEntry is not null && string.CompareOrdinal(entry.Id, previousEntry.Id) < 0)
            {
                _findings.Add(new Finding(
                    "REG012",
                    RepoLocator.RegistryRelativePath,
                    entry.Line,
                    Message.Reg012(entry.Line, entry.Id, entry.Area, previousEntry.Id)));
            }

            previousArea = entry.Area;
            previousEntry = entry;
        }
    }

    // ---- REG014: the owning FS module exists ----

    private void CheckFsDocsExist()
    {
        string fsDirectory = RepoLocator.Absolute(_repoRoot, "docs/FS");
        var known = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (RegistryEntry entry in _registry.Entries)
        {
            if (!known.TryGetValue(entry.Fs, out bool exists))
            {
                exists = Directory.Exists(fsDirectory)
                    && Directory.EnumerateFiles(fsDirectory, entry.Fs + "-*.md").Any();
                known.Add(entry.Fs, exists);
            }

            // Service-scoped rows may point at FS-16/17/18, which stay in the ops repo.
            if (!exists && entry.IsEngineScoped)
            {
                _findings.Add(Finding.AtFile(
                    "REG014",
                    RepoLocator.RegistryRelativePath,
                    Message.Reg014(entry.Id, entry.Fs)));
            }
        }
    }

    // ---- REG001: every id referenced anywhere in the repo is registered ----

    private void CheckReferences()
    {
        var registered = _registry.Entries.Select(static e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string file in ScanFiles())
        {
            string relative = RepoLocator.Relative(_repoRoot, file);
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Contains(IgnoreToken, StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (Match match in RegistryAreas.FeatureIdReference().Matches(line))
                {
                    if (!registered.Contains(match.Value))
                    {
                        _findings.Add(new Finding(
                            "REG001",
                            relative,
                            i + 1,
                            Message.Reg001(relative, i + 1, match.Value)));
                    }
                }
            }
        }
    }

    private IEnumerable<string> ScanFiles()
    {
        foreach ((string root, string pattern) in new[]
        {
            ("src", "*.cs"),
            ("tests", "*.cs"),
            ("docs", "*.md"),
            ("spec", "*.md"),
            ("spec", "*.json"),
            ("spec", "*.yaml"),
        })
        {
            string directory = RepoLocator.Absolute(_repoRoot, root);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories))
            {
                string relative = RepoLocator.Relative(_repoRoot, file);
                if (relative.EndsWith(".g.cs", StringComparison.Ordinal)
                    || string.Equals(relative, RepoLocator.RegistryRelativePath, StringComparison.Ordinal)
                    || relative.StartsWith("tools/gen-features/", StringComparison.Ordinal)
                    || relative.StartsWith("tools/gen-features.Tests/", StringComparison.Ordinal))
                {
                    continue;
                }

                yield return file;
            }
        }
    }

    // ---- REG002–REG006, REG013: fixture coverage and quality ----

    private void CheckFixtures()
    {
        string fixturesRoot = RepoLocator.Absolute(_repoRoot, FixturesRoot);
        var listed = new Dictionary<string, List<RegistryEntry>>(StringComparer.Ordinal);
        foreach (RegistryEntry entry in _registry.Entries.Where(static e => e.IsEngineScoped))
        {
            if (entry.Fixtures.Count == 0 && Gate.RequiresFixture(entry.Milestone, _gate))
            {
                _findings.Add(Finding.AtFile(
                    "REG002",
                    RepoLocator.RegistryRelativePath,
                    Message.Reg002(entry.Id, entry.Milestone, _gate, entry.Area)));
            }

            foreach (string fixture in entry.Fixtures)
            {
                if (!listed.TryGetValue(fixture, out List<RegistryEntry>? owners))
                {
                    owners = [];
                    listed.Add(fixture, owners);
                }

                owners.Add(entry);

                if (!Directory.Exists(Path.Combine(fixturesRoot, fixture.Replace('/', Path.DirectorySeparatorChar))))
                {
                    _findings.Add(Finding.AtFile(
                        "REG003",
                        RepoLocator.RegistryRelativePath,
                        Message.Reg003(entry.Id, fixture)));
                }
            }
        }

        if (!Directory.Exists(fixturesRoot))
        {
            return;
        }

        IReadOnlyList<string> testLines = ReadTestLines();
        foreach (string areaDirectory in Directory.EnumerateDirectories(fixturesRoot).OrderBy(static d => d, StringComparer.Ordinal))
        {
            string area = Path.GetFileName(areaDirectory);
            if (string.Equals(area, RegistryAreas.HarnessDirectory, StringComparison.Ordinal))
            {
                continue;
            }

            if (!RegistryAreas.FixtureDirectorySet.Contains(area))
            {
                _findings.Add(Finding.AtFile("REG013", FixturesRoot, Message.Reg013(area)));
                continue;
            }

            foreach (string fixtureDirectory in Directory.EnumerateDirectories(areaDirectory).OrderBy(static d => d, StringComparer.Ordinal))
            {
                CheckFixtureDirectory(area + "/" + Path.GetFileName(fixtureDirectory), fixtureDirectory, listed, testLines);
            }
        }
    }

    private void CheckFixtureDirectory(
        string fixture,
        string absolutePath,
        Dictionary<string, List<RegistryEntry>> listed,
        IReadOnlyList<string> testLines)
    {
        FixtureDirectoryCount++;
        CheckFixtureKind(fixture, absolutePath);

        if (!listed.TryGetValue(fixture, out List<RegistryEntry>? owners))
        {
            _findings.Add(Finding.AtFile("REG006", FixturesRoot + "/" + fixture, Message.Reg006(fixture)));
            return;
        }

        bool gateRequired = owners.Any(o => Gate.RequiresFixture(o.Milestone, _gate));
        if (!gateRequired
            || File.Exists(Path.Combine(absolutePath, IrInputFile))
            || testLines.Any(line => ReferencesFixture(line, fixture)))
        {
            return;
        }

        _findings.Add(Finding.AtFile("REG005", FixturesRoot + "/" + fixture, Message.Reg005(fixture, _gate)));
    }

    // REG004 (§6.5). Every kind owes a README; what the kind decides is the *input* slot.
    private void CheckFixtureKind(string fixture, string absolutePath)
    {
        if (!File.Exists(Path.Combine(absolutePath, ReadmeFile)))
        {
            AddIncompleteFixture(fixture, ReadmeFile);
        }

        if (fixture.StartsWith(RegistryAreas.IrDirectory + "/", StringComparison.Ordinal))
        {
            if (!File.Exists(Path.Combine(absolutePath, IrInputFile)))
            {
                AddIncompleteFixture(fixture, IrInputFile);
            }

            return;
        }

        // The CLI spec snapshot (FS-10 §8) is one directory, and its slot holds a golden the way
        // an IR/ fixture's does: the cli-spec.json the build emits beside the binary, held
        // byte-for-byte by tests/Rendlio.Cli.Tests. There is no workbook because the fixture's
        // input is the grammar the binary was built from, and no file could stand in for that.
        // Keyed on the exact directory rather than on the file or the area: FS-10 §8 defines one
        // artifact and FS-10's Fixtures table names its one directory, and admitting the file
        // anywhere under PARSE/ would let a workbook fixture that lost its input.xlsx be
        // "completed" with a stray copy — a blanket exemption.
        if (string.Equals(fixture, CliSpecSnapshotFixture, StringComparison.Ordinal))
        {
            if (!File.Exists(Path.Combine(absolutePath, CliSpecFile)))
            {
                AddIncompleteFixture(fixture, CliSpecFile);
            }

            return;
        }

        // Three kinds declare themselves by the file they carry where a workbook fixture carries
        // input.xlsx: gen.json for a generated fixture (FS-12 §Fixtures — an input too large or
        // too dangerous to commit, produced at test run instead), input.ir.json for an emitter
        // fixture (FS-07 §1, §10 — an input that is a hand-authored display list, because the
        // emitters play back a DocumentIr and land before any producer of one), and input.license
        // for a licence vector (FS-15 §15 — an input that is the licence text itself). Keying on
        // the file rather than on an area keeps each carve-out from being blanket, exactly as the
        // IR kind's is not: a directory with none of them is still incomplete, and the finding
        // names every way to complete it.
        //
        // The licence slot alone is keyed on the file AND the area, which is the one asymmetry
        // here worth stating. gen.json and input.ir.json are area-agnostic because any area might
        // need a fixture too large to commit, or a display list to play back; a licence is the
        // subject of LIC and of nowhere else, so input.license outside LIC/ would let, say, a
        // PARSE fixture that had lost its workbook be "completed" with a licence file. LIC/ cannot
        // be a reserved directory in the way IR/ is either — FS-15 §15 puts watermark workbook
        // fixtures there too — so within it the licence text is a fourth alternative rather than
        // an exemption, and the finding names all four.
        bool licenceArea = fixture.StartsWith(RegistryAreas.LicenceArea + "/", StringComparison.Ordinal);
        string[] accepted = licenceArea ? [.. AreaInputFiles, LicenceInputFile] : AreaInputFiles;
        if (!accepted.Any(input => File.Exists(Path.Combine(absolutePath, input))))
        {
            AddIncompleteFixture(fixture, Message.Alternatives(accepted));
        }
    }

    private void AddIncompleteFixture(string fixture, string missing) =>
        _findings.Add(Finding.AtFile("REG004", FixturesRoot + "/" + fixture, Message.Reg004(fixture, missing)));

    // Anchored so that a fixture whose name is a prefix of another's ("PARSE/report" vs
    // "PARSE/report-locations-truncate") is not counted as covered by the longer one's test.
    private static bool ReferencesFixture(string line, string fixture)
    {
        int at = line.IndexOf(fixture, StringComparison.Ordinal);
        while (at >= 0)
        {
            int after = at + fixture.Length;
            if (after >= line.Length || !IsPathCharacter(line[after]))
            {
                return true;
            }

            at = line.IndexOf(fixture, after, StringComparison.Ordinal);
        }

        return false;
    }

    private static bool IsPathCharacter(char value) => char.IsAsciiLetterOrDigit(value) || value is '-' or '_';

    private List<string> ReadTestLines()
    {
        string tests = RepoLocator.Absolute(_repoRoot, "tests");
        if (!Directory.Exists(tests))
        {
            return [];
        }

        var lines = new List<string>();
        foreach (string file in Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories))
        {
            foreach (string line in File.ReadAllLines(file))
            {
                if (!line.Contains(IgnoreToken, StringComparison.Ordinal))
                {
                    lines.Add(line);
                }
            }
        }

        return lines;
    }

    // ---- REG007–REG011, REG016: FS module tables agree with the yaml ----

    private void CheckFsModuleTables()
    {
        string fsDirectory = RepoLocator.Absolute(_repoRoot, "docs/FS");
        if (!Directory.Exists(fsDirectory))
        {
            return;
        }

        var byId = _registry.Entries.ToDictionary(static e => e.Id, StringComparer.Ordinal);
        var ownedInTables = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (string file in Directory.EnumerateFiles(fsDirectory, "FS-*.md").OrderBy(static f => f, StringComparer.Ordinal))
        {
            string relative = RepoLocator.Relative(_repoRoot, file);
            string module = Path.GetFileName(file)[..5];
            FsModuleTable.Parsed parsed = FsModuleTable.Parse(relative, File.ReadAllLines(file));
            _findings.AddRange(parsed.Findings);

            foreach (FsTableRow row in parsed.Rows)
            {
                if (!byId.TryGetValue(row.Id, out RegistryEntry? entry))
                {
                    _findings.Add(new Finding("REG007", relative, row.Line, Message.Reg007(relative, row.Line, row.Id)));
                    continue;
                }

                if (!string.Equals(
                        FsModuleTable.MilestoneToken(row.Milestone),
                        entry.Milestone,
                        StringComparison.Ordinal))
                {
                    _findings.Add(new Finding(
                        "REG009",
                        relative,
                        row.Line,
                        Message.Reg009(relative, row.Line, row.Id, row.Milestone, entry.Milestone)));
                }

                if (row.IsConsumed)
                {
                    if (!string.Equals(row.ConsumedOwner, entry.Fs, StringComparison.OrdinalIgnoreCase))
                    {
                        _findings.Add(new Finding(
                            "REG011",
                            relative,
                            row.Line,
                            Message.Reg011(relative, row.Line, row.Id, row.ConsumedOwner!, entry.Fs)));
                    }

                    continue;
                }

                if (!ownedInTables.TryGetValue(module, out HashSet<string>? owned))
                {
                    owned = new HashSet<string>(StringComparer.Ordinal);
                    ownedInTables.Add(module, owned);
                }

                owned.Add(row.Id);

                if (!FsModuleTable.TitlesMatch(row.Title, entry.Title))
                {
                    _findings.Add(new Finding(
                        "REG010",
                        relative,
                        row.Line,
                        Message.Reg010(relative, row.Line, row.Id, row.Title, entry.Title)));
                }
            }
        }

        CheckOwnedRowsPresent(fsDirectory, ownedInTables);
    }

    private void CheckOwnedRowsPresent(string fsDirectory, Dictionary<string, HashSet<string>> ownedInTables)
    {
        var moduleFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(fsDirectory, "FS-*.md"))
        {
            moduleFiles[Path.GetFileName(file)[..5]] = RepoLocator.Relative(_repoRoot, file);
        }

        foreach (RegistryEntry entry in _registry.Entries.Where(static e => e.IsEngineScoped))
        {
            if (!moduleFiles.TryGetValue(entry.Fs, out string? relative))
            {
                // REG014 already reported the missing module.
                continue;
            }

            if (ownedInTables.TryGetValue(entry.Fs, out HashSet<string>? owned) && owned.Contains(entry.Id))
            {
                continue;
            }

            _findings.Add(Finding.AtFile("REG008", relative, Message.Reg008(relative, entry.Id, entry.Fs)));
        }
    }
}
